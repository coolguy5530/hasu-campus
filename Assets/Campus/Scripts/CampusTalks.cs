using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The members met on the campus and what they say, from the campus data (tools/make_campus_npcs.py; the browser's
    /// src/campus/npcs.ts reads the same): data/campus/npcs.json gives The Buds' eight (where each stands, her standing
    /// motion, her own story lines there); data/campus/npcs-&lt;cid&gt;.json, where there is one for the member you walk as, gives the talks as real
    /// exchanges between you and her (docs/campus-roadmap.md M2), each line with who says it.
    ///
    /// Space: the files are in the browser's stage space (glTF's), so a spot (x, y, z) there is (−x, y, z) here and a
    /// facing of yaw degrees is −yaw.
    /// </summary>
    public class CampusTalks
    {
        public class Line
        {
            public string ja, en, motion;
            /// <summary>Who says it (a character id); 0: the member you're talking to.</summary>
            public int speaker;
            /// <summary>What the story has each walk character in the talk doing on it, by character id (M5; none: empty).</summary>
            public Dictionary<int, Cue> cues = NoCues;
            /// <summary>
            /// Its voice (M5b: a clip id, CampusVoice; null: none) and the part of the clip it plays (s; end -1: to the
            /// clip's end), where a recording is shared by several lines.
            /// </summary>
            public string voice;
            public float voiceStart, voiceEnd = -1;
        }

        static readonly Dictionary<int, Cue> NoCues = new Dictionary<int, Cue>();

        /// <summary>
        /// One character's story motion and expression on a line (make_campus_npcs.py line_cues): as the line's message
        /// appears, and her commands during it.
        /// </summary>
        public class Cue
        {
            /// <summary>Her motion (null: none given), its playType (MotionHandler.MotionPlayType: 0 in, 1 loop, 2 action).</summary>
            public string motion;
            public int playType = 2;
            /// <summary>Whether the motion starts on this line (else she's been in it since an earlier one: in its @l).</summary>
            public bool starts;
            /// <summary>The breathing layer's weight the command gave, or null (the game's 0.2).</summary>
            public float? breathing;
            /// <summary>A 即時再生's normalized time in its start state (a cut, no blend), or null for a 再生 (a blend).</summary>
            public float? normalizedTime;
            /// <summary>For a motion under way since an earlier line: how long since its command (s), where known.</summary>
            public float? elapsed;
            /// <summary>Her expression (an EmotionData emotion's name, or null) and its transition (s; null: the data's own).</summary>
            public string emotion;
            public float? emotionSec;
            /// <summary>Her EmotionData where it isn't her usual one (null: the usual).</summary>
            public string controller;
            public List<Event> events = new List<Event>();
        }

        /// <summary>A command during a line: a motion, an expression or a lip flap, `at` s after the line's start.</summary>
        public class Event
        {
            public float at;
            public bool isMotion, isLip;
            /// <summary>The motion's or the expression's name (a lip flap: null).</summary>
            public string name;
            public int playType = 2;
            public bool immediate;
            public float normalizedTime;
            /// <summary>An expression's transition (s), or -1 for the data's own; a lip flap's length (s).</summary>
            public float sec = -1;
            /// <summary>A lip flap's interval (s: CharaLipCommand's 0.125 where the command gave none).</summary>
            public float interval;
            /// <summary>A motion's breathing weight, where the command gave one.</summary>
            public float? breathing;
        }

        public class Talk
        {
            /// <summary>The part (an index into the file's parts) and its line number, for the reader's ?line=.</summary>
            public int part, line;
            /// <summary>The outdoor campus place it happens at in the story (make_campus_npcs.py PLACES), or null.</summary>
            public string at;
            public List<Line> lines;
        }

        public class Member
        {
            public int cid;
            /// <summary>Her name in English and as the story's message window writes it (花帆).</summary>
            public string name, ja, zone, idle;
            /// <summary>Where she stands and faces, in this project's space.</summary>
            public Vector3 at;
            public float yaw;
            public List<Talk> talks = new List<Talk>();
            /// <summary>The slugs her talks' parts index into (the file they came from).</summary>
            public string[] parts;
        }

        /// <summary>The reader on the site, where "Read this scene" goes.</summary>
        public const string ReaderBase = "https://coolguy5530.github.io/hasu-web-reader/";

        /// <summary>The Buds' eight, in npcs.json's order, with the talks for the member you walk as.</summary>
        public readonly List<Member> members = new List<Member>();
        /// <summary>The file the talks came from (npcs.json, or npcs-&lt;cid&gt;.json).</summary>
        public string source;
        readonly int player;
        readonly bool perPlayer;
        readonly Dictionary<(int, int), (List<Talk> meet, List<Talk> talks)> pairTalks = new Dictionary<(int, int), (List<Talk>, List<Talk>)>();
        readonly Dictionary<(int, int, string), int> pairCursors = new Dictionary<(int, int, string), int>();
        readonly Dictionary<int, JObject> pairFiles = new Dictionary<int, JObject>();

        /// <summary>Where the campus data is: HASU_CAMPUS_DATA, else this repo's data/campus (HasuPaths).</summary>
        public static string DataDir => HasuPaths.CampusData;

        CampusTalks(int player, bool perPlayer)
        {
            this.player = player;
            this.perPlayer = perPlayer;
        }

        /// <summary>The roster and the talks for walking as `player` (a character id); nobody without npcs.json.</summary>
        public static CampusTalks For(int player)
        {
            var roster = Path.Combine(DataDir, "npcs.json");
            var mine = Path.Combine(DataDir, $"npcs-{player}.json");
            var t = new CampusTalks(player, File.Exists(mine));
            if (!File.Exists(roster))
            {
                Debug.LogWarning($"[campus] no {roster}: nobody to meet");
                t.source = "nothing";
                return t;
            }
            var data = JObject.Parse(File.ReadAllText(roster));
            var parts = Parts(data);
            foreach (var n in data["npcs"])
            {
                var at = n["at"].Select(v => (float)v).ToArray();
                var m = new Member
                {
                    cid = (int)n["cid"], name = (string)n["name"], ja = (string)n["ja"], zone = (string)n["zone"], idle = (string)n["idle"],
                    at = new Vector3(-at[0], at[1], at[2]), yaw = -(float)n["yaw"], parts = parts, talks = Talks(n),
                };
                t.members.Add(m);
            }
            t.source = "npcs.json";
            if (t.perPlayer)
            {
                // her talks with you, matched to the roster by character id (anyone it leaves out keeps her own lines)
                var pair = JObject.Parse(File.ReadAllText(mine));
                var pairParts = Parts(pair);
                foreach (var n in pair["npcs"] ?? new JArray())
                {
                    var m = t.members.FirstOrDefault(x => x.cid == (int)n["cid"]);
                    var talks = m == null ? null : Talks(n);
                    if (talks == null || talks.Count == 0) continue;
                    m.talks = talks;
                    m.parts = pairParts;
                }
                t.source = Path.GetFileName(mine);
            }
            return t;
        }

        static string[] Parts(JObject data) => (data["parts"] ?? new JArray()).Select(p => (string)p[0]).ToArray();

        static List<Talk> Talks(JToken npc) =>
            (npc["talks"] ?? new JArray()).Select(t => new Talk
            {
                part = (int)t["p"], line = (int)t["l"], at = (string)t["at"],
                lines = t["lines"].Select(ParseLine).Where(l => l != null).ToList(),
            }).Where(t => t.lines.Count > 0).ToList();

        /// <summary>
        /// A line: [ja, en, motion] (npcs.ts CampusLine), with who says it (a character id) 4th, its cues 5th and its
        /// voice 6th where a file has them, or an object (ja, en, motion, speaker or cid, cues, voice).
        /// </summary>
        public static Line ParseLine(JToken l)
        {
            Line line = null;
            if (l is JArray a && a.Count > 0)
                line = new Line
                {
                    ja = (string)a[0], en = a.Count > 1 ? (string)a[1] : null, motion = a.Count > 2 ? (string)a[2] : null,
                    speaker = a.Count > 3 ? Speaker(a[3]) : 0, cues = a.Count > 4 ? Cues(a[4]) : NoCues,
                };
            else if (l is JObject o)
                line = new Line
                {
                    ja = (string)o["ja"], en = (string)o["en"], motion = (string)o["motion"],
                    speaker = Speaker(o["speaker"] ?? o["cid"]), cues = Cues(o["cues"]),
                };
            if (line != null) Voice(line, l is JArray v ? (v.Count > 5 ? v[5] : null) : l["voice"]);
            return line;
        }

        /// <summary>A line's voice: its clip id, or [id, start s, end s or null] (make_campus_npcs.py line_voice).</summary>
        static void Voice(Line line, JToken v)
        {
            if (v is JArray part && part.Count > 0)
            {
                line.voice = (string)part[0];
                line.voiceStart = part.Count > 1 ? (float?)part[1] ?? 0 : 0;
                line.voiceEnd = part.Count > 2 ? (float?)part[2] ?? -1 : -1;
            }
            else if (v != null && v.Type == JTokenType.String) line.voice = (string)v;
        }

        /// <summary>A line's cues ({cid: {m, p, s, t, b, n, e, et, ec, ev}}: make_campus_npcs.py line_cues).</summary>
        static Dictionary<int, Cue> Cues(JToken v)
        {
            if (!(v is JObject o) || !o.HasValues) return NoCues;
            var cues = new Dictionary<int, Cue>();
            foreach (var p in o.Properties())
            {
                if (!int.TryParse(p.Name, out var cid) || !(p.Value is JObject c)) continue;
                var cue = new Cue
                {
                    motion = (string)c["m"], playType = (int?)c["p"] ?? 2, starts = ((int?)c["s"] ?? 0) == 1,
                    breathing = (float?)c["b"], normalizedTime = (float?)c["n"], elapsed = (float?)c["t"],
                    emotion = (string)c["e"], emotionSec = (float?)c["et"], controller = (string)c["ec"],
                };
                foreach (var e in c["ev"] as JArray ?? new JArray())
                {
                    if (!(e is JArray x) || x.Count < 3) continue;
                    var ev = new Event { at = (float)x[0], isMotion = (string)x[1] == "m", isLip = (string)x[1] == "l" };
                    if (ev.isLip)
                    {
                        ev.sec = (float)x[2];
                        ev.interval = x.Count > 3 ? (float)x[3] : 0.125f;
                    }
                    else ev.name = (string)x[2];
                    if (ev.isMotion)
                    {
                        if (x.Count > 3) ev.playType = (int)x[3];
                        if (x.Count > 4) ev.immediate = (int)x[4] == 1;
                        if (x.Count > 5) ev.normalizedTime = (float)x[5];
                        if (x.Count > 6 && x[6].Type != JTokenType.Null) ev.breathing = (float)x[6];
                    }
                    else if (!ev.isLip && x.Count > 3) ev.sec = (float)x[3];
                    cue.events.Add(ev);
                }
                cues[cid] = cue;
            }
            return cues;
        }

        static int Speaker(JToken v) => v == null || v.Type == JTokenType.Null ? 0 : v.Type == JTokenType.Integer ? (int)v : int.TryParse((string)v, out var c) ? c : 0;

        public Member Of(int cid) => members.FirstOrDefault(m => m.cid == cid);

        /// <summary>The name the message window writes over a line (her own, or yours on your lines).</summary>
        public string NameOn(Member her, Line line) => line.speaker == 0 ? her.ja : Of(line.speaker)?.ja ?? her.ja;

        /// <summary>Which of her talks comes next: kept in PlayerPrefs (per pair with per-player talks), so coming back to her goes on.</summary>
        public Talk NextTalk(Member her)
        {
            if (her.talks.Count == 0) return null;
            var key = perPlayer ? $"campus.talk.{player}.{her.cid}" : $"campus.talk.{her.cid}";
            int i = PlayerPrefs.GetInt(key, 0) % her.talks.Count;
            PlayerPrefs.SetInt(key, (i + 1) % her.talks.Count);
            PlayerPrefs.Save();
            return her.talks[i];
        }

        /// <summary>The reader at a talk's first line (npcs.ts readerLink).</summary>
        public static string ReaderLink(Member her, Talk talk)
        {
            var slug = talk.part >= 0 && talk.part < her.parts.Length ? her.parts[talk.part] : null;
            return slug == null ? ReaderBase : $"{ReaderBase}?story={Uri.EscapeDataString(slug)}&line={talk.line}";
        }

        /// <summary>The Japanese display name for a line's speaker id, falling back to `fallbackCid`.</summary>
        public string SpeakerName(int speakerCid, int fallbackCid)
        {
            int id = speakerCid != 0 ? speakerCid : fallbackCid;
            return Of(id)?.ja ?? Of(fallbackCid)?.ja ?? "";
        }

        /// <summary>
        /// The next exchange the story has between two members for when they meet at campus place `place` (null: not at
        /// one), from data/campus/npcs-&lt;cid&gt;.json: one of their exchanges at that place ("meet", then their talks marked
        /// "at" it), cycling through them; else (`atPlace` false) one of their school exchanges from anywhere. Null if they
        /// have none.
        /// </summary>
        public Talk LoadPairExchange(int cidA, int cidB, string place, out bool atPlace)
        {
            atPlace = false;
            if (cidA <= 0 || cidB <= 0 || cidA == cidB) return null;
            var key = cidA < cidB ? (cidA, cidB) : (cidB, cidA);
            if (!pairTalks.TryGetValue(key, out var pools))
            {
                pools = ReadPairPool(key.Item1, key.Item2);
                if (pools.meet.Count == 0 && pools.talks.Count == 0) pools = ReadPairPool(key.Item2, key.Item1);
                pairTalks[key] = pools;
            }
            List<Talk> pool = null;
            if (place != null)
            {
                pool = pools.meet.Where(t => t.at == place).Concat(pools.talks.Where(t => t.at == place)).ToList();
                atPlace = pool.Count > 0;
            }
            if (!atPlace) pool = pools.talks.Count > 0 ? pools.talks : pools.meet;
            if (pool.Count == 0) return null;
            var cursor = (key.Item1, key.Item2, atPlace ? place : null);
            pairCursors.TryGetValue(cursor, out int idx);
            pairCursors[cursor] = (idx + 1) % pool.Count;
            return pool[idx % pool.Count];
        }

        (List<Talk> meet, List<Talk> talks) ReadPairPool(int fileCid, int partnerCid)
        {
            if (!pairFiles.TryGetValue(fileCid, out var json))
            {
                var path = Path.Combine(DataDir, $"npcs-{fileCid}.json");
                json = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : null;
                pairFiles[fileCid] = json;
            }
            var entry = json == null ? null : (json["npcs"] ?? new JArray()).FirstOrDefault(n => (int)n["cid"] == partnerCid);
            if (entry == null) return (new List<Talk>(), new List<Talk>());
            var meet = (entry["meet"] ?? new JArray()).Select(t => new Talk
            {
                part = (int)t["p"], line = (int)t["l"], at = (string)t["at"],
                lines = t["lines"].Select(ParseLine).Where(l => l != null).ToList(),
            }).Where(t => t.lines.Count > 0).ToList();
            return (meet, Talks(entry));
        }
    }
}

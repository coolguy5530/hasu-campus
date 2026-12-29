using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// A talk with the player, played as the story plays its lines (M5, #3; docs/campus-roadmap.md): each line's cues
    /// (CampusTalks.Cue, from the line's snapshot in the story) put the story's motion and expression on whoever in the
    /// talk is on the walk: her, and you where the talk is an exchange between you (npcs-&lt;cid&gt;.json).
    ///
    /// Motions (docs/story-reader.md, "Story motions"): a motion that starts on the line crossfades in over 0.5 s
    /// (CampusMember.Act: ModelHandler.Play's switch blend) from the state its playType picks (0 @i, 1 @l, 2 @a), with
    /// the breathing layer at the command's weight or the game's 0.2; a 即時再生 cuts to its normalized time. A motion she
    /// has been in since an earlier line (the talk's first line, or one after a line cut short) crossfades in where the
    /// game's skip seeks it (OnSkipAnimationCorrector: its command's time to the line's, through in → action → loop; its
    /// @l where that isn't known); one she's already in is left alone. A motion still loading starts when it's in. A
    /// line's own commands (ev) run at their times from when it's shown; Next before they've run leaves them to the next
    /// line, whose snapshot has them done (as the reader's skip does).
    ///
    /// Expressions: her face is the story's (StoryEmotion, a port of Tecotec.EmotionHandler) for the talk only, from
    /// what it shows as the talk starts; each line's expression transitions in as the command does (EmotionData's
    /// TransitionTime, 0.2 s, unless the command gives one).
    ///
    /// Neither the story nor the game says what happens after: when the talk ends she crossfades back to standing over
    /// the same 0.5 s and walks on after it (CampusMember: a story motion and a stride never show together), her face
    /// goes to NORMAL_TUUJO over its transition and the live face takes over (both composed: rows in
    /// docs/data-not-from-the-dump.md). The talk's motion bundles go once she's out of them.
    /// Seated members (Sachi at the council table) keep their seat: their cues are left out.
    ///
    /// Voices (M5b, #126): each line's voice (CampusVoice) plays as it's shown, the part of its clip the line has where a
    /// recording is shared, and stops at the next line or the talk's end (the reader's stopVoice). While it's audible
    /// the speaker's story face flaps its mouth (StoryEmotion.VoiceActive: the game's PlayABLip). A speaker the story
    /// doesn't show on a line (an off-screen voice: no expression, so no flap in the game) has the story face for the talk
    /// too, and flaps with the lip data of the emotion it's at (composed: a row in docs/data-not-from-the-dump.md). A
    /// line's [キャラ口パク開始] flaps a mouth without a voice, and stops where the line is left before its end
    /// (CloseABLip). The talk's voices load as it starts; a line whose voice is still loading starts it when it's in. The
    /// members' own chats on the living campus are a follow-up.
    ///
    /// Blush and tears (#128): each line's blush (FaceFlush, the game's FlushingController: _SecondaryColor.a on the face,
    /// which the game's shaders don't draw, so nothing shows, as in the game) and tears (the character's 3d_tears_&lt;cid&gt;
    /// prefab, StoryTears: TearsHandler's levels on its own Animator, told her expressions and blinks by her story face).
    /// The talk's first line applies them at once (its tears restarted at the line's levels, as the reader's jump does);
    /// a later line, read in order, as the game's commands would (a blush fades in, the tears' levels change). Her tears
    /// load as the talk starts and come on where they're in. When the talk ends her tears stop (StopCry: the holds fade
    /// over the controller's 0.5 s and the flows run out) and her blush goes back to the material's own (composed, with the
    /// rest of the talk's end: a row in docs/data-not-from-the-dump.md); the prefab goes once nothing of it shows.
    /// </summary>
    public class TalkStaging : MonoBehaviour
    {
        /// <summary>The breathing layer's weight when a motion command gives none (CharaMotionCommand, 0x1aff17c).</summary>
        public const float DefaultBreathing = 0.2f;

        class Clips { public AnimationClip i, a, l; }

        struct Request
        {
            public string motion;
            public int playType;
            public float? normalizedTime;
            /// <summary>Seconds into it (a motion under way since an earlier line), where there's no normalized time.</summary>
            public float from;
            public float breathing;
        }

        public CampusBootstrap boot;
        /// <summary>M5b: lines play their voices and the speaker's mouth flaps; off, they're silent (as before M5b).</summary>
        public bool speak = true;
        /// <summary>#128: lines show the story's blush and tears; off, the faces stay as before #128.</summary>
        public bool cry = true;
        /// <summary>How long a talk's tears may run out after it before they go anyway (s).</summary>
        public const float TearsLinger = 10;

        /// <summary>The story motions loaded, and how many talks (this one, and those whose fade-out hasn't ended) hold each.</summary>
        readonly Dictionary<string, Clips> clips = new Dictionary<string, Clips>();
        readonly Dictionary<string, int> holds = new Dictionary<string, int>();
        readonly HashSet<string> loading = new HashSet<string>();
        /// <summary>Everyone a talk has put in a story motion (their slots may hold its clips until they're forgotten).</summary>
        readonly HashSet<CampusMember> touched = new HashSet<CampusMember>();

        // the talk on now
        CampusTalks.Talk talk;
        readonly List<string> held = new List<string>();
        readonly Dictionary<int, CampusMember> cast = new Dictionary<int, CampusMember>();
        /// <summary>The motion each of the cast is in (or waiting for), and the expression her face was last given.</summary>
        readonly Dictionary<CampusMember, string> motionOf = new Dictionary<CampusMember, string>();
        readonly Dictionary<CampusMember, string> emotionOf = new Dictionary<CampusMember, string>();
        readonly Dictionary<CampusMember, Request> waiting = new Dictionary<CampusMember, Request>();
        readonly List<(float at, int cid, CampusTalks.Event ev)> timed = new List<(float, int, CampusTalks.Event)>();
        float lineClock;
        /// <summary>The talk's voices by id (null: missing), and the line's: its clip, speaker, clock (s since it started) and part.</summary>
        readonly Dictionary<string, AudioClip> voices = new Dictionary<string, AudioClip>();
        AudioSource voiceSource;
        CampusTalks.Line voiceLine;
        int herCid, begins;
        CampusMember voiceSpeaker;
        float voiceClock;
        bool voicePlaying;
        /// <summary>#128: the tears on (this talk's, or one's running out after it), those this talk wants, the levels of
        /// the line on now for each (applied as hers come in), and the blush on each face with the level its line gave.</summary>
        readonly Dictionary<CampusMember, StoryTears> tears = new Dictionary<CampusMember, StoryTears>();
        readonly HashSet<CampusMember> wantTears = new HashSet<CampusMember>();
        readonly Dictionary<CampusMember, (int store, int flow, string[] emotions)> tearsLatest = new Dictionary<CampusMember, (int, int, string[])>();
        readonly Dictionary<CampusMember, FaceFlush> flushes = new Dictionary<CampusMember, FaceFlush>();
        readonly Dictionary<CampusMember, float> blushOf = new Dictionary<CampusMember, float>();
        /// <summary>Whether the next line shown is the talk's first (a jump: blush and tears at once).</summary>
        bool firstLine;

        /// <summary>Whether a talk is being played.</summary>
        public bool Active => talk != null;
        /// <summary>The motions this talk holds, and those loaded now (for checks).</summary>
        public IReadOnlyList<string> Held => held;
        public bool Loaded(string motion) => clips.ContainsKey(motion);
        public bool Loading => loading.Count > 0;
        /// <summary>The voice on now (its id, or null) and how far in (s, in its clip).</summary>
        public string Voice => voicePlaying ? voiceLine.voice : null;
        public float VoiceTime => voicePlaying ? voiceLine.voiceStart + voiceClock : 0;
        /// <summary>Whether the voice on now is audible (CampusVoice's gate), this frame.</summary>
        public bool Audible { get; private set; }
        /// <summary>#128: her tears (null: none on her now) and her face's blush (null: never set), for checks.</summary>
        public StoryTears TearsOf(CampusMember member) => member != null && tears.TryGetValue(member, out var t) ? t : null;
        public FaceFlush FlushOf(CampusMember member) => member != null && flushes.TryGetValue(member, out var f) ? f : null;
        /// <summary>Whether a tears prefab is loading.</summary>
        public bool TearsLoading { get; private set; }
        int tearsLoads;

        /// <summary>
        /// A talk starts, before its first line is shown: its motions start loading and the faces of those in it go to the
        /// story's. `her` is the member talked to; you're in it where its cues name you.
        /// </summary>
        public void Begin(CampusBootstrap.Slot her, CampusTalks.Talk t)
        {
            if (Active) End();
            talk = t;
            herCid = her?.data.cid ?? 0;
            // (she who sits stays as she sits: her seat is fitted to her seated loop; Sachi's council-room line has no cues)
            if (her?.member != null && her != boot.Resident) cast[her.data.cid] = her.member;
            if (boot.Player != null) cast[boot.PlayerCid] = boot.Player;
            var cues = t.lines.SelectMany(l => l.cues).Where(c => cast.ContainsKey(c.Key)).ToList();
            foreach (var m in cues.SelectMany(c => c.Value.events.Where(e => e.isMotion).Select(e => e.name).Prepend(c.Value.motion))
                         .Where(m => !string.IsNullOrEmpty(m)).Distinct())
            {
                held.Add(m);
                holds[m] = holds.TryGetValue(m, out var n) ? n + 1 : 1;
                if (!clips.ContainsKey(m) && !loading.Contains(m)) StartCoroutine(Load(m));
            }
            // each face from the EmotionData of the first line she's on (a line naming another swaps it: OnLine)
            foreach (var (cid, cue) in cues.GroupBy(c => c.Key).Select(g => (g.Key, g.First().Value)))
                Face(cid, cue);
            // (and of whoever in it speaks a voiced line, cued or not: an off-screen voice in the story, composed: a row)
            if (speak)
                foreach (var cid in t.lines.Where(l => l.voice != null).Select(l => l.speaker == 0 ? herCid : l.speaker).Distinct())
                    if (cast.ContainsKey(cid) && !cues.Any(c => c.Key == cid)) Face(cid, new CampusTalks.Cue());
            // (a load that comes in after its talk, or after the same talk was ended and begun again, is let go)
            int begun = ++begins;
            foreach (var id in t.lines.Select(l => l.voice).Where(v => v != null && speak).Distinct())
                StartCoroutine(CampusVoice.Load(id, clip => { if (begins == begun && talk != null) voices[id] = clip; else if (clip != null) Destroy(clip); }));
            // (the tears of whoever in it cries: one still running out after the last talk is taken up again)
            firstLine = true;
            if (cry)
                foreach (var cid in cues.Where(c => c.Value.tearsStore > 0 || c.Value.events.Any(e => e.isTears)).Select(c => c.Key).Distinct())
                {
                    var member = cast[cid];
                    if (member == null || member.Seated) continue;
                    wantTears.Add(member);
                    if (tears.TryGetValue(member, out var on) && on != null)
                    {
                        if (member.StoryFace != null) member.StoryFace.Tears = on.Handler;
                    }
                    else if (BundleStore.Has($"3d_tears_{cid}")) StartCoroutine(LoadTears(member, cid, begun));
                    else Debug.LogWarning($"[campus] 3d_tears_{cid} isn't in the manifest (run tools/make_manifest.py again?): {member.name} cries without tears");
                }
            boot.Hud.LineShown += OnLine;
        }

        /// <summary>
        /// Her face the story's, from the EmotionData her cue names (else her usual one): kept where it already is, else
        /// loaded. Not where the costume lacks the data's shapes: there the live face goes on (logged).
        /// </summary>
        void Face(int cid, CampusTalks.Cue cue)
        {
            var member = cast[cid];
            if (member == null || member.Seated || member.Face == null) return;
            var controller = cue.controller ?? FaceRig.EmotionDataOf(cid);
            if (controller == null || (member.StoryFace != null && member.StoryFace.Controller == controller)) return;
            var story = StoryEmotion.Load(controller, member.Face);
            if (story == null) return;
            if (!story.Usable)
            {
                Debug.LogWarning($"[campus] {member.name}: her costume lacks {controller}'s shapes; her live face stays for the talk");
                return;
            }
            member.StartStoryFace(story);
            if (tears.TryGetValue(member, out var t) && t != null && wantTears.Contains(member)) story.Tears = t.Handler;
            emotionOf.Remove(member);
        }

        /// <summary>The talk's over: everyone back to standing and her live face; its motions go after the crossfade.</summary>
        public void End()
        {
            if (!Active) return;
            boot.Hud.LineShown -= OnLine;
            StopVoice();
            // (and a [キャラ口パク開始] still running, as leaving its line does)
            foreach (var m in cast.Values) if (m != null && m.StoryFace != null && m.StoryFace.ForcedLip) m.StoryFace.CloseABLip();
            if (voiceSource != null) voiceSource.clip = null;
            foreach (var clip in voices.Values) if (clip != null) Destroy(clip);
            voices.Clear();
            foreach (var m in cast.Values)
            {
                if (m == null) continue;
                if (motionOf.ContainsKey(m) && m.Acting) m.EndAct();
                if (m.StoryFace != null) m.StoryFace.Tears = null;
                m.EndStoryFace();
            }
            // (her tears stop and run out, her blush goes back: composed, a row)
            // (this talk's: those still running out after an earlier one have their release waiting already)
            var crying = tears.Where(kv => wantTears.Contains(kv.Key)).ToList();
            foreach (var kv in crying) if (kv.Value != null) kv.Value.Handler.StopCry();
            foreach (var f in flushes.Values) f?.Reset();
            flushes.Clear();
            blushOf.Clear();
            wantTears.Clear();
            tearsLatest.Clear();
            StartCoroutine(Release(held.ToList()));
            talk = null;
            held.Clear();
            cast.Clear();
            motionOf.Clear();
            emotionOf.Clear();
            waiting.Clear();
            timed.Clear();
            // (once the talk's gone: a release runs to its first wait at once, and gives way to a talk that wants them)
            foreach (var kv in crying) StartCoroutine(ReleaseTears(kv.Key, kv.Value));
        }

        void OnLine(int index)
        {
            if (talk == null || index < 0 || index >= talk.lines.Count) return;
            // (a [キャラ口パク開始] still running stops with its line: CharaLipCommand.DoSkip)
            foreach (var m in cast.Values) if (m != null && m.StoryFace != null && m.StoryFace.ForcedLip) m.StoryFace.CloseABLip();
            timed.Clear();
            lineClock = 0;
            StopVoice();
            var line = talk.lines[index];
            voiceLine = line.voice != null && speak ? line : null;
            // (who says it: 0 is her; a seated speaker isn't in the cast and keeps her live face, so no flap)
            voiceSpeaker = cast.TryGetValue(line.speaker == 0 ? herCid : line.speaker, out var speaker) ? speaker : null;
            StartVoice();
            // (a speaker the story never gave an expression, its voice off screen there, flaps with the lip data of the
            // emotion her face is at: composed, a row in docs/data-not-from-the-dump.md)
            if (voiceLine != null && voiceSpeaker?.StoryFace is StoryEmotion face && !face.CanFlap) face.TakeLipOfTarget();
            foreach (var kv in talk.lines[index].cues)
            {
                if (!cast.TryGetValue(kv.Key, out var member) || member == null || member.Seated) continue;
                var cue = kv.Value;
                if (cue.motion != null)
                {
                    float breathing = cue.breathing ?? DefaultBreathing;
                    if (cue.starts) Play(member, new Request { motion = cue.motion, playType = cue.playType, normalizedTime = cue.normalizedTime, breathing = breathing });
                    // one under way: where the game's skip seeks it (its command's time to the line's, through in → action
                    // → loop), else (not known) its @l
                    else if (!motionOf.TryGetValue(member, out var now) || now != cue.motion)
                        Play(member, cue.elapsed is float e
                            ? new Request { motion = cue.motion, playType = cue.playType, from = e, breathing = breathing }
                            : new Request { motion = cue.motion, playType = 1, breathing = breathing });
                }
                if (member.StoryFace != null || cue.controller != null) Face(kv.Key, cue);
                if (cue.emotion != null) Express(member, cue.emotion, cue.emotionSec ?? -1);
                // (only for one the line shows: a hidden one's cue has only her commands, and her blush and tears stay)
                if (cry && cue.shown) Cry(member, cue, firstLine);
                foreach (var ev in cue.events) timed.Add((ev.at, kv.Key, ev));
            }
            firstLine = false;
            timed.Sort((x, y) => x.at.CompareTo(y.at));
        }

        /// <summary>
        /// #128: a line's blush and tears on her: on the talk's first line at once (the reader's jump: the tears restarted
        /// at its levels), on a later one as its opening commands would play (a blush fades, the tears' levels change).
        /// </summary>
        void Cry(CampusMember member, CampusTalks.Cue cue, bool jump)
        {
            float was = blushOf.TryGetValue(member, out var b) ? b : 0;
            if (cue.blush != was)
            {
                if (Flush(member) is FaceFlush flush)
                {
                    if (jump) flush.Set(cue.blush);
                    else flush.Play(cue.blush, cue.blushFade);
                }
                blushOf[member] = cue.blush;
            }
            tearsLatest[member] = (cue.tearsStore, cue.tearsFlow, cue.tearsEmotions);
            if (!tears.TryGetValue(member, out var t) || t == null || !wantTears.Contains(member)) return;
            if (!jump) t.Handler.SetLevels(cue.tearsStore, cue.tearsFlow);
            else if (t.Handler.Store != cue.tearsStore || t.Handler.Flow != cue.tearsFlow) t.Restart(cue.tearsStore, cue.tearsFlow, cue.tearsEmotions);
        }

        /// <summary>Her face's blush (made once a talk first gives her one), or null where her costume has no face material for it.</summary>
        FaceFlush Flush(CampusMember member)
        {
            if (flushes.TryGetValue(member, out var f)) return f;
            f = new FaceFlush(member.gameObject);
            if (!f.Found)
            {
                Debug.LogWarning($"[campus] {member.name}: no face material with _EnableSecondaryTex; no blush");
                f = null;
            }
            flushes[member] = f;
            return f;
        }

        /// <summary>A [顔紅潮操作] during a line: FaceFlushPlay(level, fade).</summary>
        void Blush(CampusMember member, float level, float fade)
        {
            blushOf[member] = level;
            Flush(member)?.Play(level, fade);
        }

        /// <summary>A [涙再生] / [全涙停止] / [流涙停止] during a line: TearsHandler's levels, as the command sets them.</summary>
        void TearsCommand(CampusMember member, int store, int flow)
        {
            var emotions = tearsLatest.TryGetValue(member, out var l) ? l.emotions : new string[0];
            tearsLatest[member] = (store, flow, emotions);
            if (tears.TryGetValue(member, out var t) && t != null && wantTears.Contains(member)) t.Handler.Command(store, flow);
        }

        /// <summary>Her tears prefab, put on her once it's in (the line on now's levels restarted on it), unless the talk's gone.</summary>
        IEnumerator LoadTears(CampusMember member, int cid, int begun)
        {
            var name = $"3d_tears_{cid}";
            tearsLoads++;
            TearsLoading = true;
            AssetBundle b = null;
            yield return BundleStore.LoadGroup(name, x => b = x);
            TearsLoading = --tearsLoads > 0;
            var prefab = b == null ? null : b.LoadAsset<GameObject>(name) ?? b.GetAllAssetNames().Select(n => b.LoadAsset<GameObject>(n)).FirstOrDefault(g => g != null);
            if (prefab == null || member == null || begins != begun || talk == null || tears.ContainsKey(member))
            {
                if (prefab == null) Debug.LogWarning($"[campus] {name} didn't load (run tools/make_manifest.py again?)");
                // (what of the group did load: LoadGroup counts every bundle it reached, the main one failed or not)
                BundleStore.Release(name);
                yield break;
            }
            var t = StoryTears.Attach(prefab, name, member);
            if (t == null)
            {
                BundleStore.Release(name);
                yield break;
            }
            tears[member] = t;
            if (member.StoryFace != null) member.StoryFace.Tears = t.Handler;
            if (tearsLatest.TryGetValue(member, out var l) && l.store > 0) t.Restart(l.store, l.flow, l.emotions);
            // (else the expression her face is at, which its transitions told no tears yet)
            else if (member.StoryFace?.Target is string face) t.Handler.SetExpression(face, 1);
        }

        /// <summary>
        /// A talk's tears let go once nothing of them shows (the holds faded, the flows and drops run out; TearsLinger at
        /// most), unless a talk since wants them again; their bundles a frame after.
        /// </summary>
        IEnumerator ReleaseTears(CampusMember member, StoryTears t)
        {
            // (its name read now: she may be freed meanwhile, and the prefab with her)
            var name = ReferenceEquals(t, null) ? null : t.Prefab;
            for (float waited = 0; waited < TearsLinger && t != null && (t.MeshesShown > 0 || t.ParticlesAlive > 0); waited += Time.deltaTime)
            {
                if (Active && wantTears.Contains(member)) yield break;
                yield return null;
            }
            if (Active && wantTears.Contains(member)) yield break;
            if (!tears.TryGetValue(member, out var now) || now != t) yield break;
            tears.Remove(member);
            if (t != null) Destroy(t.gameObject);
            yield return null;
            if (name != null) BundleStore.Release(name);
        }

        void Update()
        {
            if (!Active) return;
            foreach (var f in flushes.Values) f?.Update(Time.deltaTime);
            UpdateVoice(Time.deltaTime);
            lineClock += Time.deltaTime;
            while (timed.Count > 0 && timed[0].at <= lineClock)
            {
                var (_, cid, ev) = timed[0];
                timed.RemoveAt(0);
                if (!cast.TryGetValue(cid, out var member) || member == null || member.Seated) continue;
                if (ev.isMotion)
                    Play(member, new Request
                    {
                        motion = ev.name, playType = ev.playType, normalizedTime = ev.immediate ? ev.normalizedTime : (float?)null,
                        breathing = ev.breathing ?? DefaultBreathing,
                    });
                else if (ev.isLip) member.StoryFace?.PlayABLip(ev.sec, ev.interval);
                else if (ev.isBlush) { if (cry) Blush(member, ev.level, ev.sec); }
                else if (ev.isTears) { if (cry) TearsCommand(member, ev.store, ev.flow); }
                else Express(member, ev.name, ev.sec);
            }
        }

        /// <summary>The line's voice from its start (its part's), once its clip is in.</summary>
        void StartVoice()
        {
            if (voiceLine == null || voicePlaying || !voices.TryGetValue(voiceLine.voice, out var clip) || clip == null) return;
            if (voiceLine.voiceStart >= clip.length) { voiceLine = null; return; }
            if (voiceSource == null)
            {
                CampusSound.EnsureListener();
                voiceSource = gameObject.AddComponent<AudioSource>();
                voiceSource.playOnAwake = false;
                voiceSource.spatialBlend = 0;
            }
            voiceSource.clip = clip;
            voiceSource.time = voiceLine.voiceStart;
            voiceSource.Play();
            // (the sound card's clock, not the game's: a hitch can't carry a shared recording into the next line's part)
            if (voiceLine.voiceEnd >= 0) voiceSource.SetScheduledEndTime(AudioSettings.dspTime + (voiceLine.voiceEnd - voiceLine.voiceStart));
            voiceClock = 0;
            voicePlaying = true;
        }

        void StopVoice()
        {
            if (voiceSource != null) voiceSource.Stop();
            voicePlaying = false;
            voiceLine = null;
            voiceSpeaker = null;
            Audible = false;
        }

        /// <summary>
        /// The voice on its own clock (the game's time, which a recording fixes): the speaker's mouth flaps while it's
        /// audible, and it stops at its part's end.
        /// </summary>
        void UpdateVoice(float dt)
        {
            if (voiceLine == null) return;
            if (!voicePlaying)
            {
                StartVoice();
                return;
            }
            // (the frame's level, at where the voice is now: the clip's end or the part's ends it)
            voiceClock += dt;
            var clip = voiceSource.clip;
            float at = voiceLine.voiceStart + voiceClock;
            float end = voiceLine.voiceEnd >= 0 ? Mathf.Min(voiceLine.voiceEnd, clip.length) : clip.length;
            if (at >= end)
            {
                StopVoice();
                return;
            }
            Audible = CampusVoice.Level(clip, at) > CampusVoice.AudibleLevel;
            if (Audible && voiceSpeaker != null) voiceSpeaker.StoryFace?.VoiceActive();
        }

        void Express(CampusMember member, string emotion, float sec)
        {
            if (member.StoryFace == null || (emotionOf.TryGetValue(member, out var now) && now == emotion)) return;
            emotionOf[member] = emotion;
            member.StoryFace.Play(emotion, true, sec);
        }

        void Play(CampusMember member, Request r)
        {
            motionOf[member] = r.motion;
            waiting.Remove(member);
            if (clips.TryGetValue(r.motion, out var c)) Act(member, c, r);
            else if (loading.Contains(r.motion)) waiting[member] = r;
        }

        void Act(CampusMember member, Clips c, Request r)
        {
            var i = r.playType == 0 ? c.i : null;
            var a = r.playType == 1 ? null : c.a;
            var first = i ?? a ?? c.l;
            if (first == null) return;
            double from = r.normalizedTime is float nt ? nt * first.length : r.from;
            member.Act(i, a, c.l, from, r.breathing, cut: r.normalizedTime.HasValue);
            touched.Add(member);
        }

        IEnumerator Load(string motion)
        {
            loading.Add(motion);
            AssetBundle b = null;
            yield return BundleStore.LoadGroup(motion, x => b = x);
            var (ci, ca, cl) = CampusMember.Clips(b, motion);
            var c = new Clips { i = ci, a = ca, l = cl };
            clips[motion] = c;
            loading.Remove(motion);
            if (c.a == null && c.l == null) Debug.LogWarning($"[campus] {motion} didn't load for a talk (run tools/make_manifest.py again?)");
            foreach (var w in waiting.Where(w => w.Value.motion == motion).ToList())
            {
                waiting.Remove(w.Key);
                if (w.Key != null) Act(w.Key, c, w.Value);
            }
        }

        /// <summary>A talk's motions let go once the crossfade back is over: those no talk holds now are forgotten and unloaded.</summary>
        IEnumerator Release(List<string> motions)
        {
            yield return new WaitForSeconds(CampusMember.ActBlend + 0.1f);
            foreach (var m in motions)
            {
                while (loading.Contains(m)) yield return null;
                if (holds.TryGetValue(m, out var n) && n > 1) { holds[m] = n - 1; continue; }
                holds.Remove(m);
                if (clips.TryGetValue(m, out var c))
                {
                    clips.Remove(m);
                    // (a talk started meanwhile may be crossfading out of it: forgotten once it has no weight left)
                    for (float t = 0; t < 3 && touched.Any(x => x != null && x.Shows(c.i, c.a, c.l)); t += Time.deltaTime) yield return null;
                    touched.RemoveWhere(x => x == null);
                    // (unless a talk since has loaded it again: the same clips, its own hold on the bundle)
                    if (!holds.ContainsKey(m)) foreach (var member in touched) member.Forget(c.i, c.a, c.l);
                }
                BundleStore.Release(m);
            }
        }
    }
}

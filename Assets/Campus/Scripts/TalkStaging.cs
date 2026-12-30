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
    /// (CloseABLip). The talk's voices load as it starts; a line whose voice is still loading starts it when it's in.
    ///
    /// Blush and tears (#128), in talks with you (the members' chats don't cry): each line's blush (FaceFlush, the
    /// game's FlushingController: _SecondaryColor.a on the face, which the game's shaders don't draw, so nothing shows, as
    /// in the game) and tears (the character's 3d_tears_&lt;cid&gt; prefab, StoryTears: TearsHandler's levels on its own Animator, told her expressions and blinks by her story face).
    /// The talk's first line applies them at once (its tears restarted at the line's levels, as the reader's jump does);
    /// a later line, read in order, as the game's commands would (a blush fades in, the tears' levels change). Her tears
    /// load as the talk starts and come on where they're in. When the talk ends her tears stop (StopCry: the holds fade
    /// over the controller's 0.5 s and the flows run out) and her blush goes back to the material's own (composed, with the
    /// rest of the talk's end: a row in docs/data-not-from-the-dump.md); the prefab goes once nothing of it shows.
    ///
    /// The members' own chats on the living campus (#127, BeginChat): CampusLiving stages each chat within the near LOD
    /// of you (its bundles load only there) the same way, on its own clock (the line's time, which CampusLiving holds at
    /// the line's start while its motions and, heard, its voice load). A chat staged partway through a line picks it up there: its motions that
    /// started on the line from that far in, its commands so far run at once. Only the chat whose overheard chip shows is
    /// heard (HearChat): its voices load then, and play at the speaker, louder as you near it; the others play silent,
    /// mouths still. The same composed rows apply, at the chat's end or when it leaves the near LOD.
    ///
    /// A motion the game describes as seated, walking, running or lying (in 3d/metadata/motions.json: make_campus_npcs.py's
    /// NOT_STANDING, the site's standingWords.ts) isn't played, in talks or chats: on the walk everyone stands, and a seated motion
    /// sits her on air. She stays in the motion she's in (or standing); her expression and voice go on (composed: a row).
    /// </summary>
    public class TalkStaging : MonoBehaviour
    {
        /// <summary>The breathing layer's weight when a motion command gives none (CharaMotionCommand, 0x1aff17c).</summary>
        public const float DefaultBreathing = 0.2f;
        /// <summary>The longest a chat's clock is held for its line's voice or motions to load (s): a load that hangs doesn't stop it.</summary>
        public const float ChatHoldLimit = 5f;

        class Clips { public AnimationClip i, a, l; }

        static HashSet<string> notStanding;
        // (seated, but not where someone else sits; walking, but not a step or two; running; lying: as the site's
        // src/campus/standingWords.ts on its beta-slice/campus-walk, hasu-web-reader #780, and make_campus_npcs.py's NOT_STANDING)
        static readonly System.Text.RegularExpressions.Regex NotStandingWords =
            new System.Text.RegularExpressions.Regex("着座|座る|座り|座ったまま|に座って(?!いる人|る人)|(?:^|[^一二])歩|走|駆け|寝|仰向け|うつ伏せ|うつぶせ");

        /// <summary>
        /// Whether a story motion can be played standing: not one the game's motion list describes as seated, walking,
        /// running or lying (the local store's 3d/metadata/motions.json; without it, every motion is, logged).
        /// </summary>
        public static bool Standing(string motion)
        {
            if (notStanding == null)
            {
                notStanding = new HashSet<string>();
                var file = System.IO.Path.Combine(AssetStore.Root, "3d", "metadata", "motions.json");
                try
                {
                    foreach (var m in Newtonsoft.Json.Linq.JArray.Parse(System.IO.File.ReadAllText(file)))
                        if ((string)m["description"] is string d && NotStandingWords.IsMatch(d)) notStanding.Add((string)m["id"]);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[campus] the motions' list {file} unreadable ({e.Message}): seated motions will play on the walk");
                }
            }
            return motion != null && !notStanding.Contains(motion);
        }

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

        /// <summary>The talk with you on now, and the members' chats staged now (by the pair's lower character id's slot).</summary>
        Stage talk;
        readonly Dictionary<CampusBootstrap.Slot, Stage> chats = new Dictionary<CampusBootstrap.Slot, Stage>();
        AudioSource talkVoice;
        /// <summary>How many talks with you have begun (a tears load that comes in after its talk is let go).</summary>
        int begins;
        /// <summary>#128: the tears on (this talk's, or one's running out after it), those this talk wants, the levels of
        /// the line on now for each (applied as hers come in), and the blush on each face with the level its line gave.</summary>
        readonly Dictionary<CampusMember, StoryTears> tears = new Dictionary<CampusMember, StoryTears>();
        readonly HashSet<CampusMember> wantTears = new HashSet<CampusMember>();
        readonly Dictionary<CampusMember, (int store, int flow, string[] emotions)> tearsLatest = new Dictionary<CampusMember, (int, int, string[])>();
        readonly Dictionary<CampusMember, FaceFlush> flushes = new Dictionary<CampusMember, FaceFlush>();
        readonly Dictionary<CampusMember, float> blushOf = new Dictionary<CampusMember, float>();

        /// <summary>Whether a talk is being played.</summary>
        public bool Active => talk != null;
        /// <summary>The motions this talk holds, and those loaded now (for checks).</summary>
        public IReadOnlyList<string> Held => talk != null ? talk.held : (IReadOnlyList<string>)new string[0];
        public bool Loaded(string motion) => clips.ContainsKey(motion);
        public bool Loading => loading.Count > 0;
        /// <summary>The voice on now (its id, or null) and how far in (s, in its clip).</summary>
        public string Voice => talk?.Voice;
        public float VoiceTime => talk?.VoiceTime ?? 0;
        /// <summary>Whether the voice on now is audible (CampusVoice's gate), this frame.</summary>
        public bool Audible => talk != null && talk.Audible;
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
            var cast = new Dictionary<int, CampusMember>();
            // (she who sits stays as she sits: her seat is fitted to her seated loop; Sachi's council-room line has no cues)
            if (her?.member != null && her != boot.Resident) cast[her.data.cid] = her.member;
            if (boot.Player != null) cast[boot.PlayerCid] = boot.Player;
            if (talkVoice == null)
            {
                talkVoice = gameObject.AddComponent<AudioSource>();
                talkVoice.playOnAwake = false;
                talkVoice.spatialBlend = 0;
            }
            talk = new Stage(this, t, her?.data.cid ?? 0, cast, talkVoice, chat: false);
            int begun = ++begins;
            // (the tears of whoever in it cries: one still running out after the last talk is taken up again)
            if (cry)
                foreach (var cid in t.lines.SelectMany(l => l.cues).Where(c => cast.ContainsKey(c.Key)).Where(c => c.Value.tearsStore > 0 || c.Value.events.Any(e => e.isTears)).Select(c => c.Key).Distinct())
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

        /// <summary>The talk's over: everyone back to standing and her live face; its motions go after the crossfade.</summary>
        public void End()
        {
            if (!Active) return;
            boot.Hud.LineShown -= OnLine;
            foreach (var m in talk.Cast) if (m != null && m.StoryFace != null) m.StoryFace.Tears = null;
            talk.End();
            // (her tears stop and run out, her blush goes back: composed, a row)
            // (this talk's: those still running out after an earlier one have their release waiting already)
            var crying = tears.Where(kv => wantTears.Contains(kv.Key)).ToList();
            foreach (var kv in crying) if (kv.Value != null) kv.Value.Handler.StopCry();
            foreach (var f in flushes.Values) f?.Reset();
            flushes.Clear();
            blushOf.Clear();
            wantTears.Clear();
            tearsLatest.Clear();
            talk = null;
            // (once the talk's gone: a release runs to its first wait at once, and gives way to a talk that wants them)
            foreach (var kv in crying) StartCoroutine(ReleaseTears(kv.Key, kv.Value));
        }

        void OnLine(int index) => talk?.OnLine(index, 0);

        // ------------------------------------------------------------------ the members' own chats (#127)

        /// <summary>Whether the chat keyed by `a` (the pair's lower character id) is staged, and how many are.</summary>
        public bool Staged(CampusBootstrap.Slot a) => a != null && chats.ContainsKey(a);
        public int ChatCount => chats.Count;
        /// <summary>The chats staged now, by their keys.</summary>
        public IReadOnlyCollection<CampusBootstrap.Slot> StagedChats => chats.Keys;
        /// <summary>The motions a staged chat holds (for checks).</summary>
        public IReadOnlyList<string> ChatHeld(CampusBootstrap.Slot a) => Staged(a) ? chats[a].held : (IReadOnlyList<string>)new string[0];
        /// <summary>A staged chat's voice on now (its id, or null), how far in (s, in its clip), its volume and whether it's audible.</summary>
        public string ChatVoice(CampusBootstrap.Slot a) => Staged(a) ? chats[a].Voice : null;
        public float ChatVoiceTime(CampusBootstrap.Slot a) => Staged(a) ? chats[a].VoiceTime : 0;
        public float ChatVolume(CampusBootstrap.Slot a) => Staged(a) ? chats[a].volume : 0;
        public bool ChatAudible(CampusBootstrap.Slot a) => Staged(a) && chats[a].Audible;
        /// <summary>A staged chat's voice source (where it's heard from), or null.</summary>
        public AudioSource ChatSource(CampusBootstrap.Slot a) => Staged(a) ? chats[a].Source : null;

        /// <summary>
        /// A chat between `a` and `b` (a the lower character id: its key) staged from line `line`, `clock` s into it: its
        /// motions and voices start loading and both faces go to the story's.
        /// </summary>
        public void BeginChat(CampusBootstrap.Slot a, CampusBootstrap.Slot b, CampusTalks.Talk t, int line, float clock)
        {
            if (a?.member == null || b?.member == null || t == null || line < 0 || line >= t.lines.Count) return;
            EndChat(a);
            var cast = new Dictionary<int, CampusMember> { [a.data.cid] = a.member, [b.data.cid] = b.member };
            var go = new GameObject($"chat voice {a.data.name} {b.data.name}");
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            // (positioned at whoever speaks; its loudness is ours, from how near you are: no roll-off of its own)
            source.spatialBlend = 1;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, AnimationCurve.Constant(0, 1, 1));
            source.volume = 0;
            var stage = new Stage(this, t, b.data.cid, cast, source, chat: true);
            chats[a] = stage;
            stage.OnLine(line, clock);
            Debug.Log($"[campus] staging {a.data.name} and {b.data.name}'s chat from line {line + 1} of {t.lines.Count}, {clock:F1} s in ({stage.held.Count} motions)");
        }

        /// <summary>A staged chat's line `line` (a new one is shown) and its clock (s since it was shown).</summary>
        public void ChatAt(CampusBootstrap.Slot a, int line, float clock)
        {
            if (!Staged(a)) return;
            var stage = chats[a];
            if (line != stage.line && line >= 0 && line < stage.talk.lines.Count) stage.OnLine(line, clock);
            stage.lineClock = clock;
        }

        /// <summary>Whether a staged chat's clock should wait: its line's voice or motions still loading (for at most ChatHoldLimit).</summary>
        public bool ChatHolding(CampusBootstrap.Slot a) => Staged(a) && chats[a].Holding;

        /// <summary>The one chat heard (null: none) at `volume` (0–1); the others silent.</summary>
        public void HearChat(CampusBootstrap.Slot a, float volume)
        {
            foreach (var kv in chats)
            {
                kv.Value.volume = kv.Key == a && speak ? Mathf.Clamp01(volume) : 0;
                // (a chat's voices load once it's heard: those no one hears aren't decoded)
                if (kv.Value.volume > 0) kv.Value.LoadVoices();
            }
        }

        /// <summary>A staged chat over (or out of the near LOD): both back to standing and their live faces.</summary>
        public void EndChat(CampusBootstrap.Slot a)
        {
            if (!Staged(a)) return;
            var stage = chats[a];
            chats.Remove(a);
            stage.End();
            if (stage.Source != null) Destroy(stage.Source.gameObject);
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
            float dt = Time.deltaTime;
            if (talk != null) foreach (var f in flushes.Values) f?.Update(dt);
            talk?.Update(dt);
            foreach (var stage in chats.Values) stage.Update(dt);
        }

        // ------------------------------------------------------------------ the motions, shared by every stage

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
            if (talk != null) talk.Loaded(motion, c);
            foreach (var stage in chats.Values.ToList()) stage.Loaded(motion, c);
        }

        void Hold(string motion)
        {
            holds[motion] = holds.TryGetValue(motion, out var n) ? n + 1 : 1;
            if (!clips.ContainsKey(motion) && !loading.Contains(motion)) StartCoroutine(Load(motion));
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

        /// <summary>One talk or chat being played: who's in it, what each is in, its line, clock and voice.</summary>
        class Stage
        {
            readonly TalkStaging owner;
            public readonly CampusTalks.Talk talk;
            /// <summary>A members' chat: its clock is CampusLiving's (lineClock), its voice heard at `volume` and from the speaker.</summary>
            readonly bool chat;
            public readonly List<string> held = new List<string>();
            readonly Dictionary<int, CampusMember> cast;
            /// <summary>Whether the next line shown is the talk's first (a jump: blush and tears at once).</summary>
            bool firstLine = true;
            public IEnumerable<CampusMember> Cast => cast.Values;
            /// <summary>The motion each of the cast is in (or waiting for), and the expression her face was last given.</summary>
            readonly Dictionary<CampusMember, string> motionOf = new Dictionary<CampusMember, string>();
            readonly Dictionary<CampusMember, string> emotionOf = new Dictionary<CampusMember, string>();
            readonly Dictionary<CampusMember, Request> waiting = new Dictionary<CampusMember, Request>();
            readonly List<(float at, int cid, CampusTalks.Event ev)> timed = new List<(float, int, CampusTalks.Event)>();
            readonly int herCid;
            /// <summary>The line shown (-1 before the first) and how long since (s).</summary>
            public int line = -1;
            public float lineClock;
            /// <summary>How long a chat's clock has been held on this line (s), and whether the line has begun (its loads in, or given up on).</summary>
            float heldFor;
            bool begun, voicesAsked;
            bool ended;
            /// <summary>The voices by id (null: missing), and the line's: its clip, speaker, clock (s since it started) and part.</summary>
            readonly Dictionary<string, AudioClip> voices = new Dictionary<string, AudioClip>();
            public readonly AudioSource Source;
            CampusTalks.Line voiceLine;
            CampusMember voiceSpeaker;
            float voiceClock;
            bool voicePlaying;
            /// <summary>How loud a chat is heard (0: not; a talk with you, always 1).</summary>
            public float volume = 1;

            public string Voice => voicePlaying ? voiceLine.voice : null;
            public float VoiceTime => voicePlaying ? voiceLine.voiceStart + voiceClock : 0;
            public bool Audible { get; private set; }
            /// <summary>
            /// Whether a chat's clock waits, at its line's start, for the line's motions and (heard) its voice to load; once it
            /// has begun, a command's motion still loading doesn't hold it (the voice is under way).
            /// </summary>
            public bool Holding => chat && !begun && heldFor < ChatHoldLimit && LoadPending;
            bool LoadPending => waiting.Count > 0 || (voicesAsked && voiceLine != null && !voicePlaying && !voices.ContainsKey(voiceLine.voice));

            public Stage(TalkStaging owner, CampusTalks.Talk t, int herCid, Dictionary<int, CampusMember> cast, AudioSource source, bool chat)
            {
                this.owner = owner;
                talk = t;
                this.herCid = herCid;
                this.cast = cast;
                Source = source;
                this.chat = chat;
                var cues = t.lines.SelectMany(l => l.cues).Where(c => cast.ContainsKey(c.Key)).ToList();
                foreach (var m in cues.SelectMany(c => c.Value.events.Where(e => e.isMotion).Select(e => e.name).Prepend(c.Value.motion))
                             .Where(m => !string.IsNullOrEmpty(m) && Standing(m)).Distinct())
                {
                    held.Add(m);
                    owner.Hold(m);
                }
                // each face from the EmotionData of the first line she's on (a line naming another swaps it: OnLine)
                foreach (var (cid, cue) in cues.GroupBy(c => c.Key).Select(g => (g.Key, g.First().Value)))
                    Face(cid, cue);
                // (and of whoever in it speaks a voiced line, cued or not: an off-screen voice in the story, composed: a row)
                if (owner.speak)
                    foreach (var cid in t.lines.Where(l => l.voice != null).Select(l => l.speaker == 0 ? herCid : l.speaker).Distinct())
                        if (cast.ContainsKey(cid) && !cues.Any(c => c.Key == cid)) Face(cid, new CampusTalks.Cue());
                if (owner.speak) CampusSound.EnsureListener();
                // (a chat's once it's heard: HearChat)
                if (!chat) LoadVoices();
            }

            /// <summary>The talk's voices start loading (once); a load that comes in after the talk has ended is let go.</summary>
            public void LoadVoices()
            {
                if (voicesAsked || ended || !owner.speak) return;
                voicesAsked = true;
                foreach (var id in talk.lines.Select(l => l.voice).Where(v => v != null).Distinct())
                    owner.StartCoroutine(CampusVoice.Load(id, clip => { if (!ended) voices[id] = clip; else if (clip != null) Object.Destroy(clip); }));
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
                if (controller == null) return;
                // (one still going back to her live face, from a chat or talk just over, is taken up again)
                if (member.StoryFace != null && member.StoryFace.Controller == controller)
                {
                    member.StartStoryFace(member.StoryFace);
                    return;
                }
                var story = StoryEmotion.Load(controller, member.Face);
                if (story == null) return;
                if (!story.Usable)
                {
                    Debug.LogWarning($"[campus] {member.name}: her costume lacks {controller}'s shapes; her live face stays for the talk");
                    return;
                }
                member.StartStoryFace(story);
                if (!chat && owner.tears.TryGetValue(member, out var t) && t != null && owner.wantTears.Contains(member)) story.Tears = t.Handler;
                emotionOf.Remove(member);
            }

            public void End()
            {
                ended = true;
                StopVoice();
                // (and a [キャラ口パク開始] still running, as leaving its line does)
                foreach (var m in cast.Values) if (m != null && m.StoryFace != null && m.StoryFace.ForcedLip) m.StoryFace.CloseABLip();
                if (Source != null) Source.clip = null;
                foreach (var clip in voices.Values) if (clip != null) Object.Destroy(clip);
                voices.Clear();
                foreach (var m in cast.Values)
                {
                    if (m == null) continue;
                    if (motionOf.ContainsKey(m) && m.Acting) m.EndAct();
                    m.EndStoryFace();
                }
                owner.StartCoroutine(owner.Release(held.ToList()));
                motionOf.Clear();
                emotionOf.Clear();
                waiting.Clear();
                timed.Clear();
            }

            /// <summary>Line `index` shown, `into` s ago (a chat staged partway through it; 0 as it's shown).</summary>
            public void OnLine(int index, float into)
            {
                if (index < 0 || index >= talk.lines.Count) return;
                line = index;
                heldFor = 0;
                begun = false;
                // (a [キャラ口パク開始] still running stops with its line: CharaLipCommand.DoSkip)
                foreach (var m in cast.Values) if (m != null && m.StoryFace != null && m.StoryFace.ForcedLip) m.StoryFace.CloseABLip();
                timed.Clear();
                lineClock = into;
                StopVoice();
                var l = talk.lines[index];
                voiceLine = l.voice != null && owner.speak ? l : null;
                // (who says it: 0 is her; a seated speaker isn't in the cast and keeps her live face, so no flap)
                voiceSpeaker = cast.TryGetValue(l.speaker == 0 ? herCid : l.speaker, out var speaker) ? speaker : null;
                StartVoice();
                // (a speaker the story never gave an expression, its voice off screen there, flaps with the lip data of the
                // emotion her face is at: composed, a row in docs/data-not-from-the-dump.md)
                if (voiceLine != null && voiceSpeaker?.StoryFace is StoryEmotion face && !face.CanFlap) face.TakeLipOfTarget();
                foreach (var kv in l.cues)
                {
                    if (!cast.TryGetValue(kv.Key, out var member) || member == null || member.Seated) continue;
                    var cue = kv.Value;
                    if (cue.motion != null)
                    {
                        float breathing = cue.breathing ?? DefaultBreathing;
                        if (cue.starts) Play(member, new Request { motion = cue.motion, playType = cue.playType, normalizedTime = cue.normalizedTime, from = into, breathing = breathing });
                        // one under way: where the game's skip seeks it (its command's time to the line's, through in → action
                        // → loop), else (not known) its @l
                        else if (!motionOf.TryGetValue(member, out var now) || now != cue.motion)
                            Play(member, cue.elapsed is float e
                                ? new Request { motion = cue.motion, playType = cue.playType, from = e + into, breathing = breathing }
                                : new Request { motion = cue.motion, playType = 1, breathing = breathing });
                    }
                    if (member.StoryFace != null || cue.controller != null) Face(kv.Key, cue);
                    if (cue.emotion != null) Express(member, cue.emotion, cue.emotionSec ?? -1);
                    // (only for one the line shows: a hidden one's cue has only her commands, and her blush and tears stay)
                    if (!chat && owner.cry && cue.shown) owner.Cry(member, cue, firstLine);
                    foreach (var ev in cue.events) timed.Add((ev.at, kv.Key, ev));
                }
                firstLine = false;
                timed.Sort((x, y) => x.at.CompareTo(y.at));
            }

            public void Update(float dt)
            {
                if (Holding) heldFor += dt;
                else begun = true;
                UpdateVoice(dt);
                // (a chat's clock is CampusLiving's, set each frame: ChatAt)
                if (!chat) lineClock += dt;
                while (timed.Count > 0 && timed[0].at <= lineClock)
                {
                    var (at, cid, ev) = timed[0];
                    timed.RemoveAt(0);
                    if (!cast.TryGetValue(cid, out var member) || member == null || member.Seated) continue;
                    // (how long ago it ran: a chat staged partway through its line runs what it missed at once, from there)
                    float late = lineClock - at;
                    if (ev.isMotion)
                        Play(member, new Request
                        {
                            motion = ev.name, playType = ev.playType, normalizedTime = ev.immediate ? ev.normalizedTime : (float?)null,
                            from = late, breathing = ev.breathing ?? DefaultBreathing,
                        });
                    else if (ev.isLip) { if (ev.sec > late) member.StoryFace?.PlayABLip(ev.sec - late, ev.interval); }
                    else if (ev.isBlush) { if (!chat && owner.cry) owner.Blush(member, ev.level, ev.sec); }
                    else if (ev.isTears) { if (!chat && owner.cry) owner.TearsCommand(member, ev.store, ev.flow); }
                    else Express(member, ev.name, ev.sec);
                }
            }

            /// <summary>The line's voice from its start (its part's; a chat's from where its clock is), once its clip is in.</summary>
            void StartVoice()
            {
                if (voiceLine == null || voicePlaying || !voices.TryGetValue(voiceLine.voice, out var clip) || clip == null) return;
                // (a chat's voice waits with its clock for the line's motions, at its start)
                if (Holding) return;
                float into = chat ? lineClock : 0;
                float end = voiceLine.voiceEnd >= 0 ? Mathf.Min(voiceLine.voiceEnd, clip.length) : clip.length;
                if (voiceLine.voiceStart + into >= end) { voiceLine = null; return; }
                Source.clip = clip;
                Source.time = voiceLine.voiceStart + into;
                if (chat) PlaceSource();
                Source.Play();
                // (the sound card's clock, not the game's: a hitch can't carry a shared recording into the next line's part)
                if (voiceLine.voiceEnd >= 0) Source.SetScheduledEndTime(AudioSettings.dspTime + (end - voiceLine.voiceStart - into));
                voiceClock = into;
                voicePlaying = true;
            }

            void StopVoice()
            {
                if (Source != null) Source.Stop();
                voicePlaying = false;
                voiceLine = null;
                voiceSpeaker = null;
                Audible = false;
            }

            /// <summary>A chat's voice where its speaker's head is.</summary>
            void PlaceSource()
            {
                var head = voiceSpeaker != null ? voiceSpeaker.Animator.GetBoneTransform(HumanBodyBones.Head) : null;
                if (head != null) Source.transform.position = head.position;
                else if (voiceSpeaker != null) Source.transform.position = voiceSpeaker.transform.position + Vector3.up * 1.4f;
            }

            /// <summary>
            /// The voice on its own clock (the game's time, which a recording fixes): the speaker's mouth flaps while it's
            /// audible (and, in a chat, heard), and it stops at its part's end.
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
                var clip = Source.clip;
                float at = voiceLine.voiceStart + voiceClock;
                float end = voiceLine.voiceEnd >= 0 ? Mathf.Min(voiceLine.voiceEnd, clip.length) : clip.length;
                if (at >= end)
                {
                    StopVoice();
                    return;
                }
                if (chat)
                {
                    Source.volume = volume;
                    PlaceSource();
                }
                Audible = volume > 0 && CampusVoice.Level(clip, at) > CampusVoice.AudibleLevel;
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
                // (a seated, walking or lying one isn't played: she stays as she is)
                if (!Standing(r.motion)) return;
                motionOf[member] = r.motion;
                waiting.Remove(member);
                if (owner.clips.TryGetValue(r.motion, out var c)) Act(member, c, r);
                else if (owner.loading.Contains(r.motion)) waiting[member] = r;
            }

            void Act(CampusMember member, Clips c, Request r)
            {
                var i = r.playType == 0 ? c.i : null;
                var a = r.playType == 1 ? null : c.a;
                var first = i ?? a ?? c.l;
                if (first == null) return;
                double from = r.normalizedTime is float nt ? nt * first.length : r.from;
                member.Act(i, a, c.l, from, r.breathing, cut: r.normalizedTime.HasValue);
                owner.touched.Add(member);
            }

            /// <summary>A motion's clips in: whoever was waiting for it goes into it.</summary>
            public void Loaded(string motion, Clips c)
            {
                foreach (var w in waiting.Where(w => w.Value.motion == motion).ToList())
                {
                    waiting.Remove(w.Key);
                    if (w.Key != null) Act(w.Key, c, w.Value);
                }
            }
        }
    }
}

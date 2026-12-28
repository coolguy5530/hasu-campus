using System.Collections;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// M5 (#3) in play mode: walking as Kaho, her first talk with Ginko at the gate (npcs-1031.json: 105-ep9-part8, line 9,
/// "ぎ、吟子ちゃん？") plays each line's story motion and expression on both of them. On the first line Kaho starts
/// mot_02_00550 from its @a (playType 2) with ADV_AWATERU, while Ginko, in mot_00_30081 since the line before, goes into
/// it 1.3 s in (where the game's skip seeks it) with ADV_COOL; on the second, 2 s in, Ginko's own commands start
/// mot_00_00270 and NORMAL_TUUJO-Close. After
/// the talk both go back to standing over the crossfade and their live faces draw again. A clip of it for the PR in
/// out/clips/talk-motion-ginko/ (with CAMPUS_TALK_BEFORE=1, the same talk without M5: talk-motion-ginko-before).
///
/// M5b (#126), GinkoTalkSpeaks: the same talk with its voices (Local/voice/, tools/make_talk_voices.py): Kaho's line
/// plays vo_adv_10500908_0888 (1.4 s) and Ginko's 0889 (5.6 s), each as its line is shown, and only the speaker's mouth
/// flaps (Face_.Mouth_A among her LipWeights, a pulse every LipInterval while the voice is audible), closing 0.2 s after
/// it. Bye during a voice stops it. Clips with the voices mixed in: talk-voice-ginko (the walk's camera) and
/// talk-voice-faces (close on whoever speaks); with CAMPUS_TALK_BEFORE=1, silent, as M5 left it (-before).
///   [CAMPUS_HUD_SHOTS=1] [CAMPUS_TALK_BEFORE=1] node tools/run_unity.mjs -runTests -testPlatform PlayMode \
///     -testFilter CampusTalkMotionTest -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"
/// </summary>
public class CampusTalkMotionTest : CampusPlayModeTest
{
    const int Kaho = 1031, Ginko = 1041;

    static void Log(string s) => Debug.Log("CAMPUS " + s);

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    static readonly HumanBodyBones[] PoseBones =
    {
        HumanBodyBones.Head, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
    };

    /// <summary>Her arms and head, in her own space (where she stands and faces).</summary>
    static Vector3[] Pose(CampusMember m) =>
        PoseBones.Select(b => m.transform.InverseTransformPoint(m.Animator.GetBoneTransform(b).position)).ToArray();

    static float Moved(Vector3[] a, Vector3[] b) => a.Zip(b, (x, y) => Vector3.Distance(x, y)).Sum();

    /// <summary>How far (0–100) her face is from an emotion's keys: the largest difference (but the mouth's while her voice flaps it: M5b).</summary>
    static float FaceOff(CampusMember m, string emotion) =>
        m.StoryFace.KeysOf(emotion).Where(k => !(m.StoryFace.LipSyncing && k.shape == m.StoryFace.LipShape))
            .Max(k => Mathf.Abs(m.Face.ShapeWeight(k.shape) - k.value));

    [UnityTest, Timeout(1800000)]
    public IEnumerator GinkoTalkPlaysTheStory()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        bool before = System.Environment.GetEnvironmentVariable("CAMPUS_TALK_BEFORE") == "1";
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Ginko}");
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        camGo.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.stageTalks = !before;
        CampusBootstrap.VirtualStick = Vector2.zero;
        yield return null;
        var ui = HudShots(boot);
        float waited = 0;
        while (boot.state == CampusBootstrap.State.Loading && waited < 900) { yield return null; waited += Time.unscaledDeltaTime; }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't load");
        Assert.AreEqual(Kaho, boot.PlayerCid);
        Assert.AreEqual($"npcs-{Kaho}.json", boot.Talks.source);
        var hud = boot.Hud;
        var cam = Camera.main;

        // up to Ginko, in front of her
        var slot = boot.Slots.First(s => s.data.cid == Ginko);
        yield return Until(() => slot.member != null, 3600, "Ginko wasn't built near the gate");
        var ginko = slot.member;
        var kaho = boot.Player;
        var spot = ginko.transform.position + ginko.transform.forward * 1.8f;
        kaho.PlaceAt(spot, Quaternion.LookRotation(ginko.transform.position - spot).eulerAngles.y);
        boot.Follow.yaw = kaho.transform.eulerAngles.y;
        yield return Frames(30);
        Assert.AreSame(slot, boot.Near, "Ginko isn't near enough to talk to");
        var kahoStanding = Pose(kaho);
        var ginkoStanding = Pose(ginko);
        var talk = boot.Talks.Of(Ginko).talks[0];
        Log($"the talk: {string.Join(" / ", talk.lines.Select(l => $"{l.speaker} {l.ja.Replace('\n', ' ')} [{string.Join(", ", l.cues.Select(c => $"{c.Key}: {c.Value.motion}{(c.Value.starts ? " starts" : "")} {c.Value.emotion} ev {c.Value.events.Count}"))}]"))}");

        var clip = ClipRecorder.Begin(before ? "talk-motion-ginko-before" : "talk-motion-ginko", cam, ui);
        yield return Frames(15);
        boot.StartTalk();
        Assert.AreSame(slot, boot.Talking, "the talk didn't start");
        Assert.AreEqual(talk, boot.Talks.Of(Ginko).talks[0]);
        if (!before)
        {
            Assert.IsTrue(boot.Staging.Active);
            Assert.IsNotNull(ginko.StoryFace, "Ginko's face isn't the story's");
            Assert.IsNotNull(kaho.StoryFace, "Kaho's face isn't the story's");
        }

        // line 1: Kaho starts mot_02_00550 (ADV_AWATERU); Ginko into mot_00_30081, 1.3 s in (ADV_COOL)
        int frames = 0;
        while (boot.Staging.Loading && frames < 600) { frames++; yield return null; }
        Log($"the talk's {boot.Staging.Held.Count} motions loaded after {frames} frames");
        yield return Frames(45);
        if (!before)
        {
            Log($"line 1: Kaho {kaho.ActClip} ({kaho.ActWeight:F2}), face {kaho.StoryFace.Target}; Ginko {ginko.ActClip} ({ginko.ActWeight:F2}), face {ginko.StoryFace.Target}; " +
                $"poses moved {Moved(kahoStanding, Pose(kaho)):F3} / {Moved(ginkoStanding, Pose(ginko)):F3} m");
            Assert.IsTrue(kaho.Acting, "Kaho isn't in her line's motion");
            StringAssert.StartsWith("m_02_00550@", kaho.ActClip);
            Assert.AreEqual(1, kaho.ActWeight, 1e-3f, "Kaho's crossfade didn't finish");
            Assert.Greater(Moved(kahoStanding, Pose(kaho)), 0.05f, "Kaho's pose didn't move from standing");
            Assert.IsTrue(ginko.Acting, "Ginko isn't in her motion");
            StringAssert.StartsWith("m_00_30081@", ginko.ActClip, "Ginko didn't go into the motion she's in by then");
            Assert.AreEqual(1.3f, boot.Talks.Of(Ginko).talks[0].lines[0].cues[Ginko].elapsed.Value, 1e-3f);
            Assert.AreEqual("ADV_AWATERU", kaho.StoryFace.Target);
            Assert.AreEqual("ADV_COOL", ginko.StoryFace.Target);
            Assert.Less(FaceOff(kaho, "ADV_AWATERU"), 1f, "Kaho's face isn't ADV_AWATERU's");
            Assert.Less(FaceOff(ginko, "ADV_COOL"), 1f, "Ginko's face isn't ADV_COOL's");
        }

        // line 2: Ginko's commands 2 s in
        hud.Next();
        Assert.AreEqual(1, hud.LineIndex);
        yield return Frames(45);
        if (!before)
        {
            StringAssert.StartsWith("m_00_30081@", ginko.ActClip, "Ginko's motion changed before its command");
            Assert.AreEqual("ADV_COOL", ginko.StoryFace.Target);
        }
        // (mot_00_00270 is 横に首を振る, a slow shake of the head: her head's facing, in her own space, from 2 to 4 s)
        var head = ginko.Animator.GetBoneTransform(HumanBodyBones.Head);
        var facing = new System.Collections.Generic.List<Vector3>();
        for (int f = 0; f < 75; f++)
        {
            if (f >= 15) facing.Add(ginko.transform.InverseTransformDirection(head.forward));
            yield return null;
            if (f == 44 && !before)
            {
                Log($"line 2, 3 s in: Ginko {ginko.ActClip}, face {ginko.StoryFace.Target}; Kaho {kaho.ActClip}");
                StringAssert.StartsWith("m_00_00270@", ginko.ActClip, "Ginko's motion command 2 s in didn't run");
                Assert.AreEqual("NORMAL_TUUJO-Close", ginko.StoryFace.Target);
                Assert.Less(FaceOff(ginko, "NORMAL_TUUJO-Close"), 1f, "Ginko's face isn't NORMAL_TUUJO-Close's");
                StringAssert.StartsWith("m_02_00550@", kaho.ActClip, "Kaho, out of the shot on this line, should be left as she was");
            }
        }
        float swing = facing.SelectMany(a => facing.Select(b => Vector3.Angle(a, b))).Max();
        Log($"Ginko's head swings {swing:F1}° over 2–4 s of line 2");
        if (!before) Assert.Greater(swing, 10f, "Ginko's head doesn't shake: her motion isn't driving her");
        while (hud.LineIndex < talk.lines.Count - 1) { hud.Next(); yield return Frames(45); }

        // the talk's over: back to standing over the crossfade, then the live faces
        boot.EndTalk();
        Assert.IsFalse(boot.Staging.Active);
        yield return Frames(19);
        if (!before)
        {
            Log($"0.63 s after: Kaho acting {kaho.Acting} ({kaho.ActWeight:F2}), story face {kaho.StoryFace != null}; Ginko {ginko.Acting} ({ginko.ActWeight:F2}), {ginko.StoryFace != null}");
            Assert.IsFalse(kaho.Acting);
            Assert.IsFalse(ginko.Acting);
            Assert.AreEqual(0, kaho.ActWeight, 1e-3f, "Kaho isn't back to standing");
            Assert.AreEqual(0, ginko.ActWeight, 1e-3f, "Ginko isn't back to standing");
            Assert.IsNull(kaho.StoryFace, "Kaho's live face isn't back");
            Assert.IsNull(ginko.StoryFace, "Ginko's live face isn't back");
            Log($"poses after: {Moved(kahoStanding, Pose(kaho)):F3} / {Moved(ginkoStanding, Pose(ginko)):F3} m from before the talk");
        }
        yield return Frames(30);
        clip.End();
        if (!before)
        {
            Assert.IsFalse(boot.Staging.Loaded("mot_02_00550"), "the talk's motions weren't let go");
        }
        CampusBootstrap.VirtualStick = null;
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator GinkoTalkSpeaks()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        bool before = System.Environment.GetEnvironmentVariable("CAMPUS_TALK_BEFORE") == "1";
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Ginko}");
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        camGo.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        CampusBootstrap.VirtualStick = Vector2.zero;
        yield return null;
        var ui = HudShots(boot);
        float waited = 0;
        while (boot.state == CampusBootstrap.State.Loading && waited < 900) { yield return null; waited += Time.unscaledDeltaTime; }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't load");
        boot.Staging.speak = !before;
        var slot = boot.Slots.First(s => s.data.cid == Ginko);
        yield return Until(() => slot.member != null, 3600, "Ginko wasn't built near the gate");
        var ginko = slot.member;
        var kaho = boot.Player;
        var spot = ginko.transform.position + ginko.transform.forward * 1.8f;
        kaho.PlaceAt(spot, Quaternion.LookRotation(ginko.transform.position - spot).eulerAngles.y);
        boot.Follow.yaw = kaho.transform.eulerAngles.y;
        yield return Frames(30);
        Assert.AreSame(slot, boot.Near, "Ginko isn't near enough to talk to");
        var talk = boot.Talks.Of(Ginko).talks[0];
        Assert.AreEqual(new[] { "vo_adv_10500908_0888_m1031_01@kaho", "vo_adv_10500908_0889_m1041_01@ginko" }, talk.lines.Select(l => l.voice).ToArray());
        if (!before && !System.IO.File.Exists(CampusVoice.PathOf(talk.lines[0].voice))) Assert.Inconclusive("No Local/voice: run tools/make_talk_voices.py");

        // close on whoever speaks: her face from 0.6 m in front
        var faceCam = new GameObject("Face camera").AddComponent<Camera>();
        faceCam.fieldOfView = 24;
        faceCam.nearClipPlane = 0.05f;
        CampusMember speaker = kaho;
        void Aim()
        {
            var head = speaker.Animator.GetBoneTransform(HumanBodyBones.Head);
            var at = head.position + speaker.transform.up * 0.07f;
            faceCam.transform.position = at + speaker.transform.forward * 0.6f;
            faceCam.transform.LookAt(at);
        }
        Aim();
        string name = before ? "talk-voice-{0}-before" : "talk-voice-{0}";
        var clip = ClipRecorder.Begin(string.Format(name, "ginko"), Camera.main, ui);
        var faces = ClipRecorder.Begin(string.Format(name, "faces"), faceCam);
        string playing = null;
        int startFrame = 0;
        float from = 0;
        // (each voice heard into the clips: from the frame it started to the one it stopped on)
        void Heard()
        {
            var now = boot.Staging.Voice;
            if (now == playing) return;
            if (playing != null)
            {
                float to = from + (clip.Frames - startFrame) / 30f;
                clip.Sound(CampusVoice.PathOf(playing), from, to, startFrame);
                faces.Sound(CampusVoice.PathOf(playing), from, to, startFrame);
            }
            playing = now;
            startFrame = clip.Frames;
            from = boot.Staging.VoiceTime;
        }
        IEnumerator Frame()
        {
            yield return null;
            Aim();
            Heard();
        }

        yield return Frames(15);
        boot.StartTalk();
        Assert.AreSame(slot, boot.Talking, "the talk didn't start");
        // (the first line is shown at once: its voice starts as soon as it's loaded)
        int frames = 0;
        while ((before ? boot.Staging.Loading : boot.Staging.Voice == null) && frames < 600) { frames++; yield return Frame(); }
        Log($"the first line's voice started after {frames} frames (motions loading: {boot.Staging.Loading})");

        for (int i = 0; i < talk.lines.Count; i++)
        {
            var line = talk.lines[i];
            bool last = i == talk.lines.Count - 1;
            if (i > 0) boot.Hud.Next();
            var mine = line.speaker == Kaho ? kaho : ginko;
            var other = mine == kaho ? ginko : kaho;
            speaker = mine;
            Aim();
            Heard();
            if (before)
            {
                for (int f = 0; f < 75; f++) yield return Frame();
                Assert.IsNull(boot.Staging.Voice, "a voice played with speak off");
                continue;
            }
            Assert.AreEqual(line.voice, boot.Staging.Voice, $"line {i + 1}'s voice didn't start as it was shown");
            var shape = mine.StoryFace.LipShape;
            Assert.AreEqual("Face_.Mouth_A", shape);
            var weights = mine.StoryFace.LipWeights;
            int audible = 0, flapping = 0, otherFlaps = 0, pulses = 0, n = 0, lastAudible = 0;
            float was = mine.Face.ShapeWeight(shape);
            var seen = new System.Collections.Generic.HashSet<float>();
            // the voice through to its end and 0.4 s on (the flap closes 0.2 s after its last pulse); the last line 3 s,
            // then Bye
            while (n < 600 && (last ? n < 90 : boot.Staging.Voice != null || n < lastAudible + 12))
            {
                yield return Frame();
                n++;
                if (boot.Staging.Audible) { audible++; lastAudible = n; }
                if (other.StoryFace != null && other.StoryFace.LipSyncing) otherFlaps++;
                if (!mine.StoryFace.LipSyncing) continue;
                flapping++;
                float w = mine.Face.ShapeWeight(shape);
                if (!Mathf.Approximately(w, was))
                {
                    pulses++;
                    seen.Add(w);
                    Assert.IsTrue(weights.Any(x => Mathf.Approximately(x, w)), $"Mouth_A {w} isn't one of the LipWeights");
                }
                was = w;
            }
            Log($"line {i + 1}: {line.voice} [{line.voiceStart}, {line.voiceEnd}] audible {audible / 30f:F2} s of {n / 30f:F2}, {mine.name}'s mouth flapping " +
                $"{flapping / 30f:F2} s in {pulses} pulses ({string.Join(", ", seen.OrderBy(x => x))}), {other.name}'s {otherFlaps} frames");
            Assert.Greater(audible, 10, "the voice was never audible");
            Assert.Greater(pulses, 4, "her mouth didn't flap");
            Assert.GreaterOrEqual(seen.Count, 2, "her mouth kept one weight");
            Assert.AreEqual(0, otherFlaps, "the one listening flapped her mouth");
            if (!last)
            {
                Assert.IsNull(boot.Staging.Voice, "the voice didn't end");
                Assert.IsFalse(mine.StoryFace.LipSyncing, "her mouth still flaps 0.4 s after her voice");
            }
            else Assert.IsNotNull(boot.Staging.Voice, "Ginko's 5.6 s voice ended within 3 s");
        }

        // Bye during Ginko's voice stops it at once; her mouth closes and her live face is back after the crossfade
        boot.EndTalk();
        Heard();
        Assert.IsNull(boot.Staging.Voice, "Bye didn't stop the voice");
        for (int f = 0; f < 19; f++) yield return Frame();
        Assert.IsNull(ginko.StoryFace, "Ginko's live face isn't back 0.63 s after Bye");
        for (int f = 0; f < 30; f++) yield return Frame();
        clip.End();
        faces.End();
        Object.Destroy(faceCam.gameObject);
        CampusBootstrap.VirtualStick = null;
    }

    protected override IEnumerator TearDownMore()
    {
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.path.StartsWith("Assets/school-resources")) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}

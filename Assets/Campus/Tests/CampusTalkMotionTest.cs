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
/// talk-voice-ginko-faces (close on whoever speaks); with CAMPUS_TALK_BEFORE=1, silent, as M5 left it (-before).
/// OffScreenVoicesFlap: a talk with Sayaka whose two lines are off-screen voices in the story (no expression, so the
/// game wouldn't flap): on the walk both mouths flap (composed: a row), talk-voice-sayaka(-faces).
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

    /// <summary>
    /// A step plays (hasu-web-reader #780's words, #781): walking as Kaho, her 17th talk with Rurino in the courtyard
    /// (npcs-1031.json: 105-ep3-part6). On its second line Kaho's commands step her right 1.0 s in (mot_00_41020,
    /// 一歩右に待機) and back 2.5 s in (mot_00_41021, 一歩右から原点に戻る), which the old words (歩 anywhere) left out:
    /// she stood in mot_00_30081 instead. A clip in out/clips/talk-step-rurino/ (with CAMPUS_TALK_BEFORE=1 and the old
    /// words put back by hand, no checks: talk-step-rurino-before).
    /// </summary>
    [UnityTest, Timeout(1800000)]
    public IEnumerator StepGesturePlays()
    {
        const int Rurino = 1033;
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        bool before = System.Environment.GetEnvironmentVariable("CAMPUS_TALK_BEFORE") == "1";
        PlayerPrefs.SetInt($"campus.talk.{Kaho}.{Rurino}", 16);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        camGo.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        // (the walk's talk view, over her shoulder: the story's cameras frame whoever speaks, and Rurino speaks this line)
        boot.storyCameras = false;
        CampusBootstrap.VirtualStick = Vector2.zero;
        yield return null;
        var ui = HudShots(boot);
        float waited = 0;
        while (boot.state == CampusBootstrap.State.Loading && waited < 900) { yield return null; waited += Time.unscaledDeltaTime; }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't load");
        Assert.AreEqual(Kaho, boot.PlayerCid);
        var hud = boot.Hud;
        var cam = Camera.main;

        // to the courtyard, then up to Rurino, in front of her
        var slot = boot.Slots.First(s => s.data.cid == Rurino);
        var kaho = boot.Player;
        kaho.PlaceAt(slot.spot + Vector3.forward * 3f, 180f);
        yield return Until(() => slot.member != null, 3600, "Rurino wasn't built in the courtyard");
        var rurino = slot.member;
        var spot = rurino.transform.position + rurino.transform.forward * 1.8f;
        kaho.PlaceAt(spot, Quaternion.LookRotation(rurino.transform.position - spot).eulerAngles.y);
        boot.Follow.yaw = kaho.transform.eulerAngles.y;
        yield return Frames(30);
        Assert.AreSame(slot, boot.Near, "Rurino isn't near enough to talk to");
        var talks = boot.Talks.Of(Rurino).talks;
        const string NotThatTalk = "the talk isn't 105-ep3-part6's (run tools/make_campus_npcs.py?)";
        Assert.Greater(talks.Count, 16, NotThatTalk);
        var talk = talks[16];
        Assert.Greater(talk.lines.Count, 1, NotThatTalk);
        Assert.IsTrue(talk.lines[1].cues.TryGetValue(Kaho, out var cue), NotThatTalk);
        Assert.AreEqual("mot_00_30081", cue.motion, NotThatTalk);
        Assert.IsTrue(TalkStaging.Standing("mot_00_41020") != before, before ? "the old words aren't back" : "a step doesn't count as standing");

        var clip = ClipRecorder.Begin(before ? "talk-step-rurino-before" : "talk-step-rurino", cam, ui);
        yield return Frames(15);
        boot.StartTalk();
        Assert.AreSame(slot, boot.Talking, "the talk didn't start");
        Assert.AreEqual(talk, boot.Talks.Of(Rurino).talks[16]);
        int frames = 0;
        while (boot.Staging.Loading && frames < 600) { frames++; yield return null; }
        yield return Frames(45);

        // line 2: the step right 1.0 s in, back 2.5 s in (0.5 s crossfades)
        hud.Next();
        Assert.AreEqual(1, hud.LineIndex);
        yield return Frames(48);
        Log($"line 2, 1.6 s in: Kaho {kaho.ActClip} ({kaho.ActWeight:F2})");
        if (!before) StringAssert.StartsWith("m_00_41020@", kaho.ActClip, "Kaho didn't step right");
        yield return Frames(45);
        Log($"line 2, 3.1 s in: Kaho {kaho.ActClip} ({kaho.ActWeight:F2})");
        if (!before) StringAssert.StartsWith("m_00_41021@", kaho.ActClip, "Kaho didn't step back");
        yield return Frames(60);
        boot.EndTalk();
        yield return Frames(30);
        clip.End();
        CampusBootstrap.VirtualStick = null;
    }

    /// <summary>
    /// A walking member talked to and left to walk on (the warp of 2026-12-28): a story motion and a stride never show
    /// together (CampusMember), so her hips stay over where she stands all along, as she stops for the talk, goes into
    /// its motions and, after Bye, crossfades back to standing and walks on. Blended with a stride, the walk's loop
    /// (4.2 m ahead of her, taken back only in the gaits alone) swung her metres out for the 0.5 s crossfade. A clip in
    /// out/clips/talk-walk-off/.
    /// </summary>
    [UnityTest, Timeout(1800000)]
    public IEnumerator WalkingMemberStaysOverHerFeet()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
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
        var slot = boot.Slots.First(s => s.data.cid == Ginko);
        yield return Until(() => slot.member != null && slot.hasAssignedSlot, 3600, "Ginko wasn't built near the gate");
        var ginko = slot.member;
        var kaho = boot.Player;
        var hips = ginko.Animator.GetBoneTransform(HumanBodyBones.Hips);
        // (how far her hips are from where she stands, across the ground)
        float Off()
        {
            var d = hips.position - ginko.transform.position;
            return new Vector2(d.x, d.z).magnitude;
        }

        // she sets off for a spot 6 m ahead; Kaho waits beside her way
        slot.goal = ginko.transform.position + ginko.transform.forward * 6;
        boot.Living.OnPlayerEndTalk(slot);
        Assert.AreEqual(CampusLiving.AgentState.Walking, slot.agentState, "Ginko didn't set off");
        var setOff = ginko.transform.position;
        var spot = setOff + ginko.transform.forward * 1.2f + ginko.transform.right * 1.4f;
        kaho.PlaceAt(spot, Quaternion.LookRotation(setOff - spot).eulerAngles.y);
        boot.Follow.yaw = kaho.transform.eulerAngles.y;
        var clip = ClipRecorder.Begin("talk-walk-off", Camera.main, ui);
        yield return Frames(30);
        float walked = Vector3.Distance(setOff, ginko.transform.position);
        Log($"Ginko walked {walked:F2} m in 1 s ({ginko.WalkSpeed:F2} m/s), hips {Off():F2} m off her");
        Assert.Greater(walked, 0.3f, "Ginko isn't walking");
        Assert.AreSame(slot, boot.Near, "Ginko isn't near enough to talk to");

        // talked to mid-stride: she stops, then goes into her line's motion
        boot.StartTalk();
        Assert.AreSame(slot, boot.Talking, "the talk didn't start");
        float startOff = 0;
        for (int f = 0; f < 75; f++) { yield return null; startOff = Mathf.Max(startOff, Off()); }
        Log($"talk start: Ginko {ginko.ActClip} ({ginko.ActWeight:F2}), hips at most {startOff:F2} m off her");
        Assert.AreEqual(1, ginko.ActWeight, 1e-3f, "Ginko isn't in her line's motion");
        var talk = boot.Talks.Of(Ginko).talks[0];
        while (boot.Hud.LineIndex < talk.lines.Count - 1) { boot.Hud.Next(); yield return Frames(30); }

        // Bye, with somewhere to go: back to standing over the crossfade, then she walks on
        var at = ginko.transform.position;
        var away = Vector3.ProjectOnPlane(at - kaho.transform.position, Vector3.up).normalized;
        slot.goal = at + away * 6;
        boot.EndTalk();
        float endOff = 0, crossfading = 0;
        int inMotion = 0;
        for (int f = 0; f < 60; f++)
        {
            yield return null;
            endOff = Mathf.Max(endOff, Off());
            if (ginko.ActWeight <= 0) continue;
            inMotion++;
            crossfading = Mathf.Max(crossfading, Vector3.Distance(at, ginko.transform.position));
        }
        for (int f = 0; f < 30; f++) yield return null;
        float on = Vector3.Distance(at, ginko.transform.position);
        clip.End();
        Log($"after Bye: hips at most {endOff:F2} m off her; {inMotion} frames in the story motion, moving {crossfading:F2} m meanwhile; walked on {on:F2} m in 3 s");
        Assert.Less(startOff, 0.4f, "her hips left her as she stopped for the talk");
        Assert.Less(endOff, 0.4f, "her hips left her as she walked on after the talk");
        Assert.Greater(inMotion, 0, "she wasn't in the talk's motion at Bye");
        Assert.Less(crossfading, 0.02f, "she walked on while the talk's motion crossfaded out");
        Assert.Greater(on, 0.5f, "she didn't walk on after the talk");
        CampusBootstrap.VirtualStick = null;
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator GinkoTalkSpeaks() => Speaks(Ginko, 0, "ginko", byeDuringLast: true, living: true,
        "vo_adv_10500908_0888_m1031_01@kaho", "vo_adv_10500908_0889_m1041_01@ginko");

    /// <summary>
    /// The composed piece (a row in docs/data-not-from-the-dump.md): Sayaka's talk 18 in the courtyard (103-ep12-part6,
    /// "がんばれー！" / "頑張ってくださーい！") has both lines off screen in the story, so neither has a cue or an
    /// expression and the game wouldn't flap either mouth. On the walk both get the story face and flap with
    /// NORMAL_TUUJO's lip data.
    /// </summary>
    [UnityTest, Timeout(1800000)]
    public IEnumerator OffScreenVoicesFlap() => Speaks(Sayaka, 18, "sayaka", byeDuringLast: false, living: false,
        "vo_adv_10301206_0434_m1031_01@kaho", "vo_adv_10301206_0435_m1032_01@sayaka");

    const int Sayaka = 1032;

    /// <summary>
    /// Walking as Kaho, her talk `index` with `her` (who the next talk is, set in PlayerPrefs) with its voices: each starts
    /// as its line is shown and only the speaker's mouth flaps, closing after; with byeDuringLast, Bye 3 s into the last
    /// line stops its voice; without living, the members stand at their spots (the courtyard's two stand 3.6 m apart, and
    /// on the living campus she'd walk off). Clips talk-voice-&lt;name&gt; (the walk's camera) and talk-voice-&lt;name&gt;-faces (close on
    /// whoever speaks), the voices mixed in; with CAMPUS_TALK_BEFORE=1, silent (-before).
    /// </summary>
    IEnumerator Speaks(int her, int index, string name, bool byeDuringLast, bool living, params string[] voices)
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        bool before = System.Environment.GetEnvironmentVariable("CAMPUS_TALK_BEFORE") == "1";
        PlayerPrefs.SetInt($"campus.talk.{Kaho}.{her}", index);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        camGo.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.enableLivingCampus = living;
        CampusBootstrap.VirtualStick = Vector2.zero;
        yield return null;
        var ui = HudShots(boot);
        float waited = 0;
        while (boot.state == CampusBootstrap.State.Loading && waited < 900) { yield return null; waited += Time.unscaledDeltaTime; }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't load");
        boot.Staging.speak = !before;
        var slot = boot.Slots.First(s => s.data.cid == her);
        var kaho = boot.Player;
        // (near her spot first, so she's built)
        kaho.PlaceAt(slot.spot + Vector3.forward * 3, 180);
        yield return Until(() => slot.member != null, 3600, $"{slot.data.name} wasn't built");
        var member = slot.member;
        var spot = member.transform.position + member.transform.forward * 1.8f;
        kaho.PlaceAt(spot, Quaternion.LookRotation(member.transform.position - spot).eulerAngles.y);
        boot.Follow.yaw = kaho.transform.eulerAngles.y;
        yield return Frames(30);
        Assert.AreSame(slot, boot.Near, $"{slot.data.name} isn't near enough to talk to");
        var talk = boot.Talks.Of(her).talks[index];
        Assert.AreEqual(voices, talk.lines.Select(l => l.voice).ToArray());
        if (!before && !System.IO.File.Exists(CampusVoice.PathOf(talk.lines[0].voice))) Assert.Inconclusive("No Local/voice: run tools/make_talk_voices.py");

        // close on whoever speaks: her face from 0.6 m in front
        var faceCam = new GameObject("Face camera").AddComponent<Camera>();
        faceCam.fieldOfView = 24;
        faceCam.nearClipPlane = 0.05f;
        CampusMember speaker = kaho;
        // (held still from Bye on: she walks off, and a camera 0.6 m in front of her would go through whoever's there)
        bool aiming = true;
        void Aim()
        {
            if (!aiming) return;
            var head = speaker.Animator.GetBoneTransform(HumanBodyBones.Head);
            var at = head.position + speaker.transform.up * 0.07f;
            faceCam.transform.position = at + speaker.transform.forward * 0.6f;
            faceCam.transform.LookAt(at);
        }
        Aim();
        string suffix = before ? "-before" : "";
        var clip = ClipRecorder.Begin($"talk-voice-{name}{suffix}", Camera.main, ui);
        var faces = ClipRecorder.Begin($"talk-voice-{name}-faces{suffix}", faceCam);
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
            bool bye = byeDuringLast && i == talk.lines.Count - 1;
            if (i > 0) boot.Hud.Next();
            var mine = line.speaker == Kaho ? kaho : member;
            var other = mine == kaho ? member : kaho;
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
            Assert.IsNotNull(mine.StoryFace, $"{mine.name}, speaking, hasn't the story face");
            var shape = mine.StoryFace.LipShape;
            Assert.AreEqual("Face_.Mouth_A", shape);
            var weights = mine.StoryFace.LipWeights;
            bool cued = talk.lines.Take(i + 1).Any(l => l.cues.TryGetValue(line.speaker, out var c) && (c.emotion != null || c.events.Any(e => !e.isMotion && !e.isLip && !e.isBlush && !e.isTears)));
            int audible = 0, flapping = 0, otherFlaps = 0, pulses = 0, n = 0, lastAudible = 0;
            float was = mine.Face.ShapeWeight(shape);
            var seen = new System.Collections.Generic.HashSet<float>();
            // the voice through to its end and 0.4 s on (the flap closes 0.2 s after its last pulse); with a Bye, 3 s
            while (n < 600 && (bye ? n < 90 : boot.Staging.Voice != null || n < lastAudible + 12))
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
            Log($"line {i + 1}: {line.voice} [{line.voiceStart}, {line.voiceEnd}]{(cued ? "" : " (off screen in the story: no expression)")} audible {audible / 30f:F2} s of {n / 30f:F2}, " +
                $"{mine.name}'s mouth flapping {flapping / 30f:F2} s in {pulses} pulses ({string.Join(", ", seen.OrderBy(x => x))}), {other.name}'s {otherFlaps} frames");
            Assert.Greater(audible, 10, "the voice was never audible");
            Assert.Greater(pulses, 3, "her mouth didn't flap");
            Assert.GreaterOrEqual(seen.Count, 2, "her mouth kept one weight");
            Assert.AreEqual(0, otherFlaps, "the one listening flapped her mouth");
            if (!bye)
            {
                Assert.IsNull(boot.Staging.Voice, "the voice didn't end");
                Assert.IsFalse(mine.StoryFace.LipSyncing, "her mouth still flaps 0.4 s after her voice");
            }
            else Assert.IsNotNull(boot.Staging.Voice, "the last voice ended within 3 s");
        }

        // Bye (during the last voice: it stops at once); her mouth closes and her live face is back after the crossfade
        boot.EndTalk();
        // (held still for a member, who walks off; on Kaho, the player, who stays where she is, it follows on)
        aiming = speaker == kaho;
        Heard();
        Assert.IsNull(boot.Staging.Voice, "Bye didn't stop the voice");
        for (int f = 0; f < 19; f++) yield return Frame();
        Assert.IsNull(member.StoryFace, $"{member.name}'s live face isn't back 0.63 s after Bye");
        for (int f = 0; f < 30; f++) yield return Frame();
        clip.End();
        faces.End();
        Object.Destroy(faceCam.gameObject);
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{her}");
        CampusBootstrap.VirtualStick = null;
    }

    protected override IEnumerator TearDownMore()
    {
        // (StepGesturePlays starts Kaho's talks with Rurino at the 17th: back to the first whatever happened, so the next
        // fixture doesn't begin partway)
        PlayerPrefs.DeleteKey("campus.talk.1031.1033");
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.path.StartsWith("Assets/school-resources")) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}

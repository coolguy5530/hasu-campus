using System.Collections;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// M13 (#15) in play mode, walking as Kaho: talks seen through the story's own cameras.
///
/// GinkoTalkThroughTheStoryCameras: her first talk with Ginko at the gate (npcs-1031.json: 105-ep9-part8, line 9). Line 1
/// is the story's two-shot from 3 m (camera (−1.15, 0.14, −11.3), yaw 330°, FOV 10°; Kaho at (−2.8, −8.8) facing 120°,
/// Ginko at (−2.25, −9.0) facing 300°), line 2 Ginko alone from the other side. The follow camera blends into line 1's shot
/// over 1 s; then the camera is that shot through the talk's transform (Ginko's story feet onto where she stands, turned
/// so Kaho stays on the side she came from, or the nearest turn that clears every line), Kaho has stepped to her story
/// place and both face their story yaws, the depth of field is up; Next cuts to line 2's shot; Bye blends back to the
/// follow camera behind Kaho, FOV 45°, the depth of field gone. Nothing drawn stands between the camera and a face on
/// either line: in December the gate is stage 38's own, whose light strings crossed Ginko's on line 2 when the turn saw
/// only the colliders (#164; CampusOccluders). Clip out/clips/talk-camera-ginko/ (with CAMPUS_CAMERA_BEFORE=1, the same
/// talk in the walk's own talk view: talk-camera-ginko-before; with CAMPUS_OCCLUDERS_OFF=1, the turn blind to the
/// occluders as before #164: talk-camera-ginko-occluders-off).
///
/// TalksPlayTheirCommands: Kosuzu's talk 0 (105-ep1-part91, line 5), whose first line cuts 5 s in (camera to (−0.35,
/// 0.29, −4.1), turned to 355°) as Kaho turns to 210°; then Ceras's talk 0 (the same part, line 123), whose first line opens
/// 8 s into a 10 s camera rise (OutQuad) that the game's skip seeks into: each where the line's clock puts it. Both at
/// the members' own spots (the living campus off). Clip talk-camera-commands.
///
/// WatchRurinoAndHimesChatThroughTheStoryCameras (#164): Rurino and Hime meet at the school front in the morning, Kaho 4.5 m
/// to their side; before the first line they close to the 0.6 m their story stands them at. The chip offers Q ("Watch");
/// Q blends the camera into the chat's story shots from the line it's on: the one nearer Kaho holds her place, the other
/// steps (barely, having closed) to her story place, Kaho stays (or steps aside) out of every shot, and each new line of
/// the chat's own clock cuts to its shot. Q again blends back, Kaho back where she stood; watching again, a step blends
/// back at once, Kaho walking on; watched to the chat's end, it blends back by itself. Clip chat-camera-rurino-hime (with
/// CAMPUS_CAMERA_BEFORE=1, the same chat with no Q to watch it: -before; CAMPUS_HUD_SHOTS=1 for the chip).
///   [CAMPUS_CAMERA_BEFORE=1] node tools/run_unity.mjs -runTests -testPlatform PlayMode \
///     -testFilter CampusStoryCameraTest -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"
/// </summary>
public class CampusStoryCameraTest : CampusPlayModeTest
{
    const int Kaho = 1031, Ginko = 1041, Kosuzu = 1042, Ceras = 1052, Rurino = 1033, Hime = 1043;

    static void Log(string s) => Debug.Log("CAMPUS " + s);

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    static bool Before => System.Environment.GetEnvironmentVariable("CAMPUS_CAMERA_BEFORE") == "1";

    static bool OccludersOff => System.Environment.GetEnvironmentVariable("CAMPUS_OCCLUDERS_OFF") == "1";

    /// <summary>
    /// Whether anything the colliders leave out that's drawn (CampusOccluders) stands between the camera and these heads
    /// (asked with the occluders seen, also where the test switched them off).
    /// </summary>
    static bool Occluded(Camera cam, string what, params CampusMember[] ms)
    {
        bool seen = CampusOccluders.Seen;
        CampusOccluders.Seen = true;
        try
        {
            bool any = false;
            foreach (var m in ms)
            {
                var head = m.Animator.GetBoneTransform(HumanBodyBones.Head).position;
                if (!(CampusOccluders.Before(head, cam.transform.position, TalkCamera.FaceRadius) is float d)) continue;
                Log($"{what}: something drawn {d:F2} m in front of {m.name}'s face, the camera {Vector3.Distance(cam.transform.position, head):F2} m from it");
                any = true;
            }
            return any;
        }
        finally { CampusOccluders.Seen = seen; }
    }

    /// <summary>The campus up, walking as Kaho, in front of `her` (1.8 m off her facing; 0: where she starts); the bootstrap.</summary>
    IEnumerator Up(int her, bool living, System.Action<CampusBootstrap> done)
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        camGo.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.enableLivingCampus = living;
        boot.storyCameras = !Before;
        CampusBootstrap.VirtualStick = Vector2.zero;
        yield return null;
        float waited = 0;
        while (boot.state == CampusBootstrap.State.Loading && waited < 900) { yield return null; waited += Time.unscaledDeltaTime; }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't load");
        Assert.AreEqual(Kaho, boot.PlayerCid);
        Assert.AreEqual($"npcs-{Kaho}.json", boot.Talks.source);
        if (her != 0) yield return Approach(boot, her);
        done(boot);
    }

    /// <summary>Kaho in front of `her` (1.6 m from her, on level floor), near enough to talk to.</summary>
    IEnumerator Approach(CampusBootstrap boot, int her)
    {
        var slot = boot.Slots.First(x => x.data.cid == her);
        var kaho = boot.Player;
        kaho.PlaceAt(slot.spot + Vector3.forward * 3, 180);
        yield return Until(() => slot.member != null, 3600, $"{slot.data.name} wasn't built");
        var member = slot.member;
        // (1.6 m from her, in front where that's level floor: Izumi's gym spot is on a step, the floor 1.1 m up in front)
        var at = member.transform.position;
        var spot = at + member.transform.forward * 1.6f;
        for (int a = 0; a < 360; a += 45)
        {
            var c = at + Quaternion.Euler(0, a, 0) * member.transform.forward * 1.6f;
            if (Physics.Raycast(c + Vector3.up, Vector3.down, out var hit, 2f) && Mathf.Abs(hit.point.y - at.y) < 0.2f) { spot = hit.point; break; }
        }
        kaho.PlaceAt(spot, Quaternion.LookRotation(Flat(at - spot)).eulerAngles.y);
        boot.Follow.yaw = kaho.transform.eulerAngles.y;
        yield return Frames(30);
        Assert.AreSame(slot, boot.Near, $"{slot.data.name} isn't near enough to talk to");
    }

    static float YawOff(CampusMember m, float yaw) => Mathf.Abs(Mathf.DeltaAngle(m.transform.eulerAngles.y, yaw));

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

    /// <summary>The camera is the story camera now through the talk's transform (where it isn't pulled in).</summary>
    static void OnTheShot(CampusBootstrap boot, Vector3 storyAnchor, Vector3 campusAnchor, string what)
    {
        var tc = boot.TalkCam;
        var cam = Camera.main;
        var want = TalkCamera.ToCampus(tc.StoryCamera.Position, storyAnchor, campusAnchor, tc.Turn);
        var wantRot = Quaternion.Euler(0, tc.Turn, 0) * tc.StoryCamera.Rotation;
        Log($"{what}: camera {cam.transform.position:F3} (want {want:F3}), {Quaternion.Angle(wantRot, cam.transform.rotation):F2}° off, FOV {cam.fieldOfView:F2}, pulled in {tc.PulledIn}, dof {tc.DofWeight:F2}");
        Assert.Less(Quaternion.Angle(wantRot, cam.transform.rotation), 0.1f, $"{what}: the camera isn't turned as the story's");
        if (tc.PulledIn)
        {
            Assert.Greater(cam.fieldOfView, tc.StoryCamera.Fov, $"{what}: pulled in without widening");
            return;
        }
        Assert.Less(Vector3.Distance(want, cam.transform.position), 0.01f, $"{what}: the camera isn't where the story's is");
        Assert.AreEqual(tc.StoryCamera.Fov, cam.fieldOfView, 1e-3f, $"{what}: not the story's FOV");
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator GinkoTalkThroughTheStoryCameras()
    {
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Ginko}");
        CampusBootstrap boot = null;
        yield return Up(Ginko, true, b => boot = b);
        var ui = HudShots(boot);
        var hud = boot.Hud;
        var cam = Camera.main;
        var slot = boot.Talking ?? boot.Near;
        var ginko = slot.member;
        var kaho = boot.Player;
        var talk = boot.Talks.Of(Ginko).talks[0];
        Assert.IsTrue(talk.lines.All(l => l.shot != null), "the talk's lines have no shots: run tools/make_campus_npcs.py");
        var s1 = talk.lines[0].shot;
        var s2 = talk.lines[1].shot;
        var storyGinko = s1.poses[Ginko];
        var storyKaho = s1.poses[Kaho];
        Assert.AreEqual(300, storyGinko.yaw, 1e-3f, "not the talk this test was written for");
        Assert.AreEqual(10, s1.fov);
        float followFov = cam.fieldOfView;
        int volumesBefore = cam.GetUniversalAdditionalCameraData().volumeLayerMask.value;
        Log($"{CampusOccluders.Count} places' occluders up{(OccludersOff ? " (not seen: CAMPUS_OCCLUDERS_OFF)" : "")}");
        Assert.IsTrue(CampusOccluders.IsUp("38_gate"), "no occluders at the gate (its light strings): run tools/make_collision.py");
        CampusOccluders.Seen = !OccludersOff;

        var clip = ClipRecorder.Begin(Before ? "talk-camera-ginko-before" : OccludersOff ? "talk-camera-ginko-occluders-off" : "talk-camera-ginko", cam, ui);
        yield return Frames(15);
        var ginkoAt = ginko.transform.position;
        boot.StartTalk();
        Assert.AreSame(slot, boot.Talking, "the talk didn't start");
        var tc = boot.TalkCam;
        if (!Before)
        {
            Assert.IsTrue(tc.Holds, "the story's cameras didn't take the talk");
            Assert.IsFalse(boot.Follow.enabled, "the follow camera still drives the view");
            Log($"turn {tc.Turn:F1}° (turned: {tc.Turned}), {tc.ClearLines} of {tc.Lines} lines clear, Kaho to {tc.YouAt}");
            Assert.AreEqual(tc.Lines, tc.ClearLines, "a line's shot doesn't see them at the chosen turn");
            // half way through the blend in: between the follow camera's FOV and the story's; the path never through a head
            float nearest = float.MaxValue;
            for (int f = 0; f < 15; f++)
            {
                yield return null;
                foreach (var m in new[] { kaho, ginko })
                    nearest = Mathf.Min(nearest, Vector3.Distance(cam.transform.position, m.Animator.GetBoneTransform(HumanBodyBones.Head).position));
            }
            Log($"0.5 s in: FOV {cam.fieldOfView:F1}, dof {tc.DofWeight:F2}");
            Assert.Less(cam.fieldOfView, followFov - 1);
            Assert.Greater(cam.fieldOfView, s1.fov + 1);
            Assert.Greater(tc.DofWeight, 0.1f);
            Assert.Less(tc.DofWeight, 0.9f);
            for (int f = 0; f < 30; f++)
            {
                yield return null;
                foreach (var m in new[] { kaho, ginko })
                    nearest = Mathf.Min(nearest, Vector3.Distance(cam.transform.position, m.Animator.GetBoneTransform(HumanBodyBones.Head).position));
            }
            Log($"the blend in came within {nearest:F2} m of a head");
            Assert.Greater(nearest, 0.6f, "the blend in passed through one of them");

            // line 1: the story's two-shot through the transform; Kaho at her story place; both at their story yaws
            OnTheShot(boot, storyGinko.at, ginkoAt, "line 1");
            Assert.Less(Vector3.Distance(Flat(ginkoAt), Flat(ginko.transform.position)), 0.02f, "Ginko moved");
            var kahoWant = TalkCamera.ToCampus(storyKaho.at, storyGinko.at, ginkoAt, tc.Turn);
            float kahoOff = Vector3.Distance(Flat(kahoWant), Flat(kaho.transform.position));
            Log($"Kaho {kahoOff:F3} m from her story place, facing {YawOff(kaho, storyKaho.yaw + tc.Turn):F1}° off; Ginko {YawOff(ginko, storyGinko.yaw + tc.Turn):F1}° off");
            Assert.Less(kahoOff, 0.05f, "Kaho isn't at her story place");
            Assert.Less(YawOff(kaho, storyKaho.yaw + tc.Turn), 2f, "Kaho doesn't face as the story has her");
            Assert.Less(YawOff(ginko, storyGinko.yaw + tc.Turn), 2f, "Ginko doesn't face as the story has her");
            Assert.AreEqual(1, tc.DofWeight, 1e-3f, "the depth of field isn't up");
            Assert.IsNotNull(hud.TalkWindowCamera, "the message window isn't on a camera of its own (the depth of field would blur it)");
            Assert.AreEqual(1 << TalkCamera.VolumeLayer, cam.GetUniversalAdditionalCameraData().volumeLayerMask.value, "the places' own volumes apply during the talk");
            Assert.IsTrue(tc.StoryCamera.DofOn);
            Assert.AreEqual(s1.dof.Value, tc.StoryCamera.Dof);
            bool line1 = Occluded(cam, "line 1", kaho, ginko);
            if (!OccludersOff) Assert.IsFalse(line1, "line 1: something drawn stands between the camera and a face");
            Shot(cam, OccludersOff ? "unity_talk_camera_line1_occluders_off" : "unity_talk_camera_line1");
        }
        else yield return Frames(45);

        // line 2: a cut to Ginko alone, from the other side
        hud.Next();
        Assert.AreEqual(1, hud.LineIndex);
        yield return Frames(2);
        if (!Before)
        {
            OnTheShot(boot, storyGinko.at, ginkoAt, "line 2");
            Assert.Less(Vector3.Distance(s2.position, tc.StoryCamera.Position), 1e-4f, "Next didn't cut to line 2's shot");
            bool line2 = Occluded(cam, "line 2", ginko);
            if (!OccludersOff) Assert.IsFalse(line2, "line 2: something drawn stands between the camera and Ginko's face");
            Shot(cam, OccludersOff ? "unity_talk_camera_line2_occluders_off" : "unity_talk_camera_line2");
        }
        yield return Frames(43);
        while (hud.LineIndex < talk.lines.Count - 1) { hud.Next(); yield return Frames(45); }

        // Bye: back to the follow camera behind Kaho
        boot.EndTalk();
        if (!Before)
        {
            Assert.IsFalse(tc.Holds);
            Assert.IsTrue(tc.Active, "no blend back");
            Assert.IsTrue(boot.Follow.enabled);
            float nearestOut = float.MaxValue;
            for (int f = 0; f < 15; f++)
            {
                yield return null;
                foreach (var m in new[] { kaho, ginko })
                    nearestOut = Mathf.Min(nearestOut, Vector3.Distance(cam.transform.position, m.Animator.GetBoneTransform(HumanBodyBones.Head).position));
            }
            Log($"0.5 s after Bye: FOV {cam.fieldOfView:F1}, dof {tc.DofWeight:F2}");
            Assert.Greater(cam.fieldOfView, s2.fov + 1);
            Assert.Less(cam.fieldOfView, followFov - 1);
            for (int f = 0; f < 30; f++)
            {
                yield return null;
                foreach (var m in new[] { kaho, ginko })
                    nearestOut = Mathf.Min(nearestOut, Vector3.Distance(cam.transform.position, m.Animator.GetBoneTransform(HumanBodyBones.Head).position));
            }
            Log($"the blend back came within {nearestOut:F2} m of a head");
            Assert.Greater(nearestOut, 0.6f, "the blend back passed through one of them");
            Assert.IsFalse(tc.Active, "the blend back didn't end");
            Assert.AreEqual(followFov, cam.fieldOfView, 1e-3f);
            Assert.AreEqual(0, tc.DofWeight);
            Assert.IsNull(hud.TalkWindowCamera, "the message window's camera stayed after the talk");
            Assert.AreEqual(volumesBefore, cam.GetUniversalAdditionalCameraData().volumeLayerMask.value, "the camera's volume mask wasn't put back");
            Assert.IsFalse(cam.GetUniversalAdditionalCameraData().renderPostProcessing, "post-processing stayed on after the talk");
            var head = kaho.Animator.GetBoneTransform(HumanBodyBones.Head).position;
            float look = Vector3.Angle(cam.transform.forward, head - cam.transform.position);
            Log($"after: the camera {Vector3.Distance(cam.transform.position, head):F2} m from Kaho's head, looking {look:F1}° off it");
            Assert.Less(look, 8f, "the follow camera isn't looking at Kaho");
            var toGinko = Flat(ginko.transform.position - kaho.transform.position);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(boot.Follow.yaw, Mathf.Atan2(toGinko.x, toGinko.z) * Mathf.Rad2Deg)), 1f, "the follow camera isn't behind Kaho facing Ginko");
        }
        else yield return Frames(45);
        yield return Frames(15);
        clip.End();
        CampusBootstrap.VirtualStick = null;
        CampusOccluders.Seen = true;
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator TalksPlayTheirCommands()
    {
        if (Before) Assert.Ignore("the commands are M13's: nothing to check before it");
        PlayerPrefs.SetInt($"campus.talk.{Kaho}.{Kosuzu}", 0);
        PlayerPrefs.SetInt($"campus.talk.{Kaho}.{Ceras}", 0);
        CampusBootstrap boot = null;
        yield return Up(Kosuzu, false, b => boot = b);
        var ui = HudShots(boot);
        var cam = Camera.main;
        var kaho = boot.Player;
        var tc = boot.TalkCam;
        var clip = ClipRecorder.Begin("talk-camera-commands", cam, ui);

        // Kosuzu's talk 0: 5 s into its first line the camera cuts, turned, and Kaho turns
        var talk = boot.Talks.Of(Kosuzu).talks[0];
        var s = talk.lines[0].shot;
        var turn = s.events.FirstOrDefault(e => e.kind == 't' && e.cid == Kaho);
        var cutTo = s.events.FirstOrDefault(e => e.kind == 'm');
        var cutRot = s.events.FirstOrDefault(e => e.kind == 'r');
        Assert.IsNotNull(turn, "not the talk this test was written for (no turn of Kaho's on its first line)");
        Assert.AreEqual(5f, turn.at, 1e-3f);
        // (Kosuzu isn't shown on the first line: the talk is placed on her first showing, the second line)
        var storyAnchor = talk.lines.Select(l => l.shot.poses).First(p => p.ContainsKey(Kosuzu))[Kosuzu].at;
        var kosuzuAt = boot.Near.member.transform.position;
        yield return Frames(15);
        boot.StartTalk();
        Assert.IsTrue(tc.Holds, "the story's cameras didn't take Kosuzu's talk");
        Log($"Kosuzu: turn {tc.Turn:F1}° (turned: {tc.Turned}), {tc.ClearLines} of {tc.Lines} lines clear");
        yield return Until(() => tc.StoryCamera.Clock >= 4.5f, 300, "the line's clock didn't reach 4.5 s");
        Assert.Less(Vector3.Distance(s.position, tc.StoryCamera.Position), 1e-4f, "the camera moved before its cut");
        yield return Until(() => tc.StoryCamera.Clock >= 5.2f, 300, "the line's clock didn't reach 5.2 s");
        OnTheShot(boot, storyAnchor, kosuzuAt, "Kosuzu 5.2 s in");
        Assert.Less(Vector3.Distance(cutTo.to, tc.StoryCamera.Position), 1e-4f, "the cut at 5 s didn't run");
        Assert.Less(Quaternion.Angle(Quaternion.Euler(cutRot.to), tc.StoryCamera.Rotation), 0.01f, "the turn at 5 s didn't run");
        Log($"Kaho faces {YawOff(kaho, turn.value + tc.Turn):F1}° off her story turn");
        Assert.Less(YawOff(kaho, turn.value + tc.Turn), 2f, "Kaho didn't turn at 5 s");
        Shot(cam, "unity_talk_camera_cut");
        boot.Hud.Next();
        yield return Frames(45);
        boot.EndTalk();
        yield return Frames(45);
        Assert.IsFalse(tc.Active);

        // Ceras's talk 0: its first line opens 8 s into a 10 s rise (OutQuad), where the game's skip seeks it
        yield return Approach(boot, Ceras);
        talk = boot.Talks.Of(Ceras).talks[0];
        s = talk.lines[0].shot;
        var rise = s.events.FirstOrDefault(e => e.kind == 'm' && e.elapsed > 0);
        Assert.IsNotNull(rise, "not the talk this test was written for (no move under way at its first line)");
        Assert.AreEqual(8f, rise.elapsed, 1e-3f);
        storyAnchor = talk.lines.Select(l => l.shot.poses).First(p => p.ContainsKey(Ceras))[Ceras].at;
        var cerasAt = boot.Near.member.transform.position;
        boot.StartTalk();
        Assert.IsTrue(tc.Holds, "the story's cameras didn't take Ceras's talk");
        Log($"Ceras: turn {tc.Turn:F1}° (turned: {tc.Turned}), {tc.ClearLines} of {tc.Lines} lines clear, Kaho to {tc.YouAt}");
        yield return Until(() => tc.StoryCamera.Clock >= 1.0f, 300, "the line's clock didn't reach 1 s");
        float k = TalkCamera.Ease(Mathf.Clamp01((rise.elapsed + tc.StoryCamera.Clock - rise.at) / rise.sec), false);
        var want = Vector3.Lerp(rise.from.Value, rise.to, k);
        Log($"Ceras 1 s in: story camera {tc.StoryCamera.Position:F4}, want {want:F4} (k {k:F3})");
        Assert.Less(Vector3.Distance(want, tc.StoryCamera.Position), 1e-3f, "the rise isn't where the game's seek and ease put it");
        yield return Until(() => tc.StoryCamera.Clock >= 2.5f, 300, "the line's clock didn't reach 2.5 s");
        Assert.Less(Vector3.Distance(rise.to, tc.StoryCamera.Position), 1e-4f, "the rise didn't end where it goes");
        OnTheShot(boot, storyAnchor, cerasAt, "Ceras 2.5 s in");
        Shot(cam, "unity_talk_camera_ceras");
        boot.Hud.Next();
        yield return Frames(45);
        boot.EndTalk();
        yield return Frames(45);
        Assert.IsFalse(tc.Active);
        clip.End();
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Kosuzu}");
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Ceras}");
        CampusBootstrap.VirtualStick = null;
    }

    /// <summary>Rurino and Hime at their morning spots at the school front, nobody meeting anybody, Kaho 4.5 m to their side facing them.</summary>
    IEnumerator ByRurinoAndHime(CampusBootstrap boot, System.Action<CampusBootstrap.Slot, CampusBootstrap.Slot> done)
    {
        boot.Schedule.SetPinned(CampusSchedule.DaySlot.Morning);
        boot.Living.ReplanAll();
        var rurino = boot.Slots.First(s => s.data.cid == Rurino);
        var hime = boot.Slots.First(s => s.data.cid == Hime);
        var near = boot.NavMesh.SampleFloor(CampusSchedule.FrontEast + new Vector3(0f, 0f, -5.5f), 4f);
        boot.Player.PlaceAt(near, Quaternion.LookRotation(Flat(CampusSchedule.FrontEast - near)).eulerAngles.y);
        foreach (var s in boot.Slots) s.chatCooldownUntil = float.MaxValue;
        foreach (var s in new[] { rurino, hime })
            if (s.member == null) { s.spot = s.goal; s.yaw = s.goalYaw; s.path.Clear(); s.agentState = CampusLiving.AgentState.Idle; }
        yield return Until(() => rurino.member != null && hime.member != null, 3600, "Rurino and Hime weren't built");
        foreach (var s in new[] { rurino, hime })
        {
            s.member.PlaceAt(s.goal, s.goalYaw);
            s.path.Clear();
            s.agentState = CampusLiving.AgentState.Idle;
        }
        yield return Frames(5);
        var mid = (rurino.member.transform.position + hime.member.transform.position) * 0.5f;
        var side = Vector3.Cross(Vector3.up, Flat(hime.member.transform.position - rurino.member.transform.position).normalized);
        var standAt = boot.NavMesh.SampleFloor(mid + side * 4.5f, 3f);
        float yaw = Quaternion.LookRotation(Flat(mid - standAt)).eulerAngles.y;
        boot.Player.PlaceAt(standAt, yaw);
        boot.Follow.yaw = yaw;
        yield return Frames(15);
        done(rurino, hime);
    }

    /// <summary>Rurino and Hime's next chat (their cooldowns let go); asserts they met.</summary>
    static IEnumerator Meet(CampusBootstrap.Slot rurino, CampusBootstrap.Slot hime)
    {
        rurino.chatCooldownUntil = hime.chatCooldownUntil = 0;
        yield return Until(() => rurino.agentState == CampusLiving.AgentState.Chatting, 900, "Rurino and Hime didn't meet");
        Assert.AreSame(hime, rurino.chatPartner);
        // (first they close to the gap their story stands them at)
        yield return Until(() => rurino.chatWalker == null || rurino.agentState != CampusLiving.AgentState.Chatting, 180, "Rurino and Hime didn't close to their story's gap");
        Assert.AreEqual(CampusLiving.AgentState.Chatting, rurino.agentState, "their chat ended while they closed to their story's gap");
        Log($"their chat: {rurino.chatTalk.lines.Count} lines, \"{rurino.chatTalk.lines[0].ja.Replace('\n', ' ')}\"");
    }

    /// <summary>Whether the camera shows her (her head or chest in its picture, nothing in between that isn't one of the walkers).</summary>
    static bool Shows(Camera cam, CampusMember m, int mask)
    {
        var points = new[] { m.Animator.GetBoneTransform(HumanBodyBones.Head).position, m.transform.position + Vector3.up * TalkCamera.Chest };
        foreach (var p in points)
        {
            if (!TalkCamera.InFrame(cam.transform.position, cam.transform.rotation, cam.fieldOfView, cam.aspect, p)) continue;
            var d = p - cam.transform.position;
            if (!Physics.RaycastAll(cam.transform.position, d.normalized, d.magnitude, mask, QueryTriggerInteraction.Ignore)
                    .Any(h => !(h.collider is CharacterController) && h.collider.GetComponentInParent<CampusMember>() == null)) return true;
        }
        return false;
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator WatchRurinoAndHimesChatThroughTheStoryCameras()
    {
        CampusBootstrap boot = null;
        yield return Up(0, true, b => boot = b);
        CampusBootstrap.Slot rurino = null, hime = null;
        yield return ByRurinoAndHime(boot, (r, h) => (rurino, hime) = (r, h));
        var ui = HudShots(boot);
        var hud = boot.Hud;
        var cam = Camera.main;
        var tc = boot.TalkCam;
        var kaho = boot.Player;
        float followFov = cam.fieldOfView;
        int mask = boot.Follow.castMask;
        boot.KeyDown = k => down.Contains(k);
        var clip = ClipRecorder.Begin(Before ? "chat-camera-rurino-hime-before" : "chat-camera-rurino-hime", cam, ui);
        yield return Meet(rurino, hime);
        yield return Until(() => hud.AmbientText != null, 30, "the chat's chip didn't show");
        if (Before)
        {
            Assert.IsNull(hud.WatchText, "the chip offers watching without the story's cameras");
            yield return Press(KeyCode.Q);
            Assert.IsFalse(tc.Active, "Q watched the chat without the story's cameras");
            yield return Until(() => rurino.agentState != CampusLiving.AgentState.Chatting, 3000, "the chat didn't end");
            yield return Frames(30);
            clip.End();
            boot.KeyDown = Input.GetKeyDown;
            CampusBootstrap.VirtualStick = null;
            yield break;
        }
        Assert.AreEqual("Watch", hud.WatchText, "the chip doesn't offer Q");
        Assert.AreSame(rurino, boot.WatchableChat);
        if (ui != null) CampusPictures.Shot(cam, "unity_chat_camera_chip", 1280, 720, ui, null);
        yield return Frames(20);

        // Q: into the chat's story shots from the line it's on, the one nearer Kaho holding her place
        var kahoAt = kaho.transform.position;
        int from = rurino.chatLineIndex;
        var talk = rurino.chatTalk;
        var (holder, other) = Flat(rurino.member.transform.position - kahoAt).magnitude <= Flat(hime.member.transform.position - kahoAt).magnitude ? (rurino, hime) : (hime, rurino);
        var holderAt = holder.member.transform.position;
        var otherFrom = other.member.transform.position;
        yield return Press(KeyCode.Q);
        Assert.IsTrue(tc.Watching, "Q didn't watch the chat");
        Assert.AreSame(rurino, tc.Chat);
        Assert.AreSame(holder.member, tc.Holder, "not the one nearer Kaho holding her place");
        Assert.IsFalse(boot.Follow.enabled, "the follow camera still drives the view");
        Log($"watching from line {from + 1} of {talk.lines.Count}: turn {tc.Turn:F1}° (turned {tc.Turned}), {tc.ClearLines} of {tc.Lines} lines clear, " +
            $"{holder.data.name} holds her place, Kaho {(tc.WatcherAt is Vector3 w ? $"{Flat(w - kahoAt).magnitude:F2} m aside" : "stays")}");
        Assert.AreEqual(tc.Lines, tc.ClearLines, "a line's shot doesn't see them at the chosen turn");
        int seen = 0, frames = 0;
        for (int f = 0; f < 45; f++) yield return null;
        Assert.AreEqual("Stop watching", hud.WatchText, "the chip doesn't offer Q to stop");

        // the story's shot, the holder where she was, the other at her story place, Kaho out of it
        var poses = talk.lines.Skip(from).Select(l => l.shot.poses).ToList();
        int hc = holder.data.cid, oc = other.data.cid;
        bool holderShown = poses.Any(p => p.ContainsKey(hc));
        var storyAnchor = holderShown ? poses.First(p => p.ContainsKey(hc))[hc].at : poses.First(p => p.ContainsKey(oc))[oc].at;
        OnTheShot(boot, storyAnchor, holderShown ? holderAt : otherFrom, "watching");
        Assert.Less(Flat(holderAt - holder.member.transform.position).magnitude, 0.02f, $"{holder.data.name} moved");
        if (holderShown && poses.Any(p => p.ContainsKey(oc)))
        {
            var want = TalkCamera.ToCampus(poses.First(p => p.ContainsKey(oc))[oc].at, storyAnchor, holderAt, tc.Turn);
            float off = Flat(want - other.member.transform.position).magnitude;
            float step = Flat(otherFrom - want).magnitude;
            Log($"{other.data.name} {off:F3} m from her story place ({step:F2} m from where she stood)");
            Assert.Less(off, 0.05f, $"{other.data.name} isn't at her story place");
            // (#164: they closed to their story's gap as the chat began, so at the first turn she barely steps)
            if (!tc.Turned) Assert.Less(step, 0.3f, $"{other.data.name} slides {step:F2} m to her story place");
        }
        if (tc.WatcherAt is Vector3 aside) Assert.Less(Flat(aside - kaho.transform.position).magnitude, 0.05f, "Kaho didn't step aside");
        else Assert.Less(Flat(kahoAt - kaho.transform.position).magnitude, 0.02f, "Kaho moved");
        Shot(cam, "unity_chat_camera_watching");

        // the chat's own clock moves its lines on, each cutting to its shot; Kaho in none of them
        int line = rurino.chatLineIndex;
        while (rurino.agentState == CampusLiving.AgentState.Chatting && rurino.chatLineIndex == line && frames < 900)
        {
            yield return null;
            frames++;
            if (!tc.PulledIn && Shows(cam, kaho, mask)) seen++;
        }
        Assert.AreEqual(CampusLiving.AgentState.Chatting, rurino.agentState, "the chat ended before its next line: not the chat this was written for");
        Assert.AreNotEqual(line, rurino.chatLineIndex, "the chat's line didn't move on");
        yield return null;
        var shot = talk.lines[rurino.chatLineIndex].shot;
        Log($"line {rurino.chatLineIndex + 1}: story camera {tc.StoryCamera.Position:F3} (its shot {shot.position:F3}), its clock {tc.StoryCamera.Clock:F2} s, the chat's {rurino.chatTimer:F2} s");
        // (a frame behind here at most: the chat's clock moved on in this frame's Update, the camera's follows in LateUpdate)
        Assert.AreEqual(rurino.chatTimer, tc.StoryCamera.Clock, Time.deltaTime + 1e-3f, "the story camera isn't on the chat's clock");
        if (!shot.events.Any(e => (e.kind == 'm' || e.kind == 'r') && e.at <= tc.StoryCamera.Clock))
            Assert.Less(Vector3.Distance(shot.position, tc.StoryCamera.Position), 1e-4f, "the chat's new line didn't cut to its shot");
        OnTheShot(boot, storyAnchor, holderShown ? holderAt : otherFrom, $"line {rurino.chatLineIndex + 1}");
        Shot(cam, "unity_chat_camera_next_line");
        for (int f = 0; f < 30; f++)
        {
            yield return null;
            if (!tc.PulledIn && Shows(cam, kaho, mask)) seen++;
        }
        Log($"Kaho in the picture {seen} of {frames + 30} frames watched");
        Assert.AreEqual(0, seen, "Kaho showed in the chat's shots");

        // Q again: back to the follow camera, Kaho back where she stood
        yield return Press(KeyCode.Q);
        Assert.IsFalse(tc.Watching, "Q didn't stop watching");
        Assert.IsTrue(tc.Active, "no blend back");
        Assert.IsTrue(boot.Follow.enabled);
        yield return Frames(45);
        Assert.IsFalse(tc.Active, "the blend back didn't end");
        Assert.AreEqual(followFov, cam.fieldOfView, 1e-3f);
        Assert.Less(Flat(kahoAt - kaho.transform.position).magnitude, 0.05f, "Kaho isn't back where she stood");
        var toThem = Flat((rurino.member.transform.position + hime.member.transform.position) / 2 - kaho.transform.position);
        Assert.Less(Mathf.Abs(Mathf.DeltaAngle(boot.Follow.yaw, Mathf.Atan2(toThem.x, toThem.z) * Mathf.Rad2Deg)), 2f, "the follow camera isn't behind Kaho facing them");

        // watching again, a step: back to the follow camera at once, Kaho walking on from where she is
        if (rurino.agentState != CampusLiving.AgentState.Chatting) yield return Meet(rurino, hime);
        yield return Until(() => boot.WatchableChat == rurino, 90, "the chat can't be watched again");
        yield return Press(KeyCode.Q);
        Assert.IsTrue(tc.Watching, "Q didn't watch the chat again");
        yield return Frames(40);
        var stood = kaho.transform.position;
        CampusBootstrap.VirtualStick = new Vector2(0, -1);
        yield return null;
        Assert.IsFalse(tc.Watching, "a step didn't stop watching");
        Assert.IsTrue(boot.Follow.enabled);
        yield return Frames(20);
        CampusBootstrap.VirtualStick = Vector2.zero;
        Log($"Kaho walked {Flat(kaho.transform.position - stood).magnitude:F2} m on");
        Assert.Greater(Flat(kaho.transform.position - stood).magnitude, 0.1f, "Kaho didn't walk on");
        yield return Frames(30);
        Assert.IsFalse(tc.Active, "the blend back didn't end");

        // watched to the chat's end: back to the follow camera by itself
        if (rurino.agentState != CampusLiving.AgentState.Chatting) yield return Meet(rurino, hime);
        yield return Until(() => boot.WatchableChat == rurino, 90, "the chat can't be watched a third time");
        kahoAt = kaho.transform.position;
        yield return Press(KeyCode.Q);
        Assert.IsTrue(tc.Watching, "Q didn't watch the chat a third time");
        yield return Until(() => rurino.agentState != CampusLiving.AgentState.Chatting, 3000, "the chat didn't end");
        yield return null;
        Assert.IsFalse(tc.Watching, "still watching after the chat's end");
        yield return Frames(45);
        Assert.IsFalse(tc.Active, "the blend back didn't end");
        Assert.Less(Flat(kahoAt - kaho.transform.position).magnitude, 0.05f, "Kaho isn't back where she stood after the chat's end");
        Assert.IsNull(hud.WatchText, "the chip still offers Q after the chat");
        yield return Frames(15);
        clip.End();
        boot.KeyDown = Input.GetKeyDown;
        CampusBootstrap.VirtualStick = null;
    }

    protected override IEnumerator TearDownMore()
    {
        CampusOccluders.Seen = true;
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.path.StartsWith("Assets/school-resources")) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}

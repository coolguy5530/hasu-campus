using System.Collections;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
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
/// follow camera behind Kaho, FOV 45°, the depth of field gone. Clip out/clips/talk-camera-ginko/ (with
/// CAMPUS_CAMERA_BEFORE=1, the same talk in the walk's own talk view: talk-camera-ginko-before).
///
/// IzumiTalkPlaysItsCommands: Izumi's talk 15 (105-ep12-part10, line 32), whose first line cuts 2.8 s in (camera to
/// (1.47, 0.07, −4.26), turned to (1.86, 230.48, 0), the depth of field to 1.6 m / 31 mm, Kaho turning to 59.89°) and
/// rises 0.1 m over 2 s from 4.8 s (OutQuad): each where the line's clock puts it. Clip talk-camera-izumi.
///   [CAMPUS_CAMERA_BEFORE=1] node tools/run_unity.mjs -runTests -testPlatform PlayMode \
///     -testFilter CampusStoryCameraTest -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"
/// </summary>
public class CampusStoryCameraTest : CampusPlayModeTest
{
    const int Kaho = 1031, Ginko = 1041, Izumi = 1051;

    static void Log(string s) => Debug.Log("CAMPUS " + s);

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    static bool Before => System.Environment.GetEnvironmentVariable("CAMPUS_CAMERA_BEFORE") == "1";

    /// <summary>The campus up, walking as Kaho, in front of `her` (1.8 m off her facing); the bootstrap.</summary>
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
        var slot = boot.Slots.First(s => s.data.cid == her);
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
        done(boot);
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

        var clip = ClipRecorder.Begin(Before ? "talk-camera-ginko-before" : "talk-camera-ginko", cam, ui);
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
            // half way through the blend in: between the follow camera's FOV and the story's
            yield return Frames(15);
            Log($"0.5 s in: FOV {cam.fieldOfView:F1}, dof {tc.DofWeight:F2}");
            Assert.Less(cam.fieldOfView, followFov - 1);
            Assert.Greater(cam.fieldOfView, s1.fov + 1);
            Assert.Greater(tc.DofWeight, 0.1f);
            Assert.Less(tc.DofWeight, 0.9f);
            yield return Frames(30);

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
            Assert.IsTrue(tc.StoryCamera.DofOn);
            Assert.AreEqual(s1.dof.Value, tc.StoryCamera.Dof);
            Shot(cam, "unity_talk_camera_line1");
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
            Shot(cam, "unity_talk_camera_line2");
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
            yield return Frames(15);
            Log($"0.5 s after Bye: FOV {cam.fieldOfView:F1}, dof {tc.DofWeight:F2}");
            Assert.Greater(cam.fieldOfView, s2.fov + 1);
            Assert.Less(cam.fieldOfView, followFov - 1);
            yield return Frames(30);
            Assert.IsFalse(tc.Active, "the blend back didn't end");
            Assert.AreEqual(followFov, cam.fieldOfView, 1e-3f);
            Assert.AreEqual(0, tc.DofWeight);
            Assert.IsNull(hud.TalkWindowCamera, "the message window's camera stayed after the talk");
            var head = kaho.Animator.GetBoneTransform(HumanBodyBones.Head).position;
            float look = Vector3.Angle(cam.transform.forward, head - cam.transform.position);
            Log($"after: the camera {Vector3.Distance(cam.transform.position, head):F2} m from Kaho's head, looking {look:F1}° off it");
            Assert.Less(look, 8f, "the follow camera isn't looking at Kaho");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(boot.Follow.yaw, kaho.transform.eulerAngles.y)), 1f, "the follow camera isn't behind her");
        }
        else yield return Frames(45);
        yield return Frames(15);
        clip.End();
        CampusBootstrap.VirtualStick = null;
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator IzumiTalkPlaysItsCommands()
    {
        if (Before) Assert.Ignore("the commands are M13's: nothing to check before it");
        PlayerPrefs.SetInt($"campus.talk.{Kaho}.{Izumi}", 15);
        CampusBootstrap boot = null;
        yield return Up(Izumi, false, b => boot = b);
        var ui = HudShots(boot);
        var cam = Camera.main;
        var slot = boot.Near;
        var izumi = slot.member;
        var kaho = boot.Player;
        var talk = boot.Talks.Of(Izumi).talks[15];
        var s = talk.lines[0].shot;
        var cut = s.events.FirstOrDefault(e => e.kind == 't' && e.cid == Kaho);
        var rise = s.events.FirstOrDefault(e => e.kind == 'm' && e.sec > 1);
        Assert.IsNotNull(cut, "not the talk this test was written for (no turn of Kaho's on its first line)");
        Assert.IsNotNull(rise);
        Assert.AreEqual(2.8f, cut.at, 1e-3f);
        var storyAnchor = s.poses.ContainsKey(Izumi) ? s.poses[Izumi].at : talk.lines.Select(l => l.shot.poses).First(p => p.ContainsKey(Izumi))[Izumi].at;

        var clip = ClipRecorder.Begin("talk-camera-izumi", cam, ui);
        yield return Frames(15);
        var izumiAt = izumi.transform.position;
        boot.StartTalk();
        var tc = boot.TalkCam;
        Assert.IsTrue(tc.Holds, "the story's cameras didn't take the talk");
        Log($"turn {tc.Turn:F1}° (turned: {tc.Turned}), {tc.ClearLines} of {tc.Lines} lines clear");

        // 2.8 s in: the cut, the depth of field, Kaho turning
        yield return Until(() => tc.StoryCamera.Clock >= 3.0f, 300, "the line's clock didn't reach 3 s");
        OnTheShot(boot, storyAnchor, izumiAt, "3 s in");
        Assert.Less(Vector3.Distance(new Vector3(1.47f, 0.07f, -4.26f), tc.StoryCamera.Position), 1e-3f, "the cut at 2.8 s didn't run");
        Assert.Less(Quaternion.Angle(Quaternion.Euler(1.86f, 230.48f, 0), tc.StoryCamera.Rotation), 0.01f);
        Assert.AreEqual(new Vector3(1.6f, 31, 1), tc.StoryCamera.Dof);
        Log($"Kaho faces {YawOff(kaho, cut.value + tc.Turn):F1}° off her story turn");
        Assert.Less(YawOff(kaho, cut.value + tc.Turn), 2f, "Kaho didn't turn at 2.8 s");
        Shot(cam, "unity_talk_camera_izumi_cut");

        // 5.8 s in: half way up the 2 s rise (OutQuad: three quarters of it)
        yield return Until(() => tc.StoryCamera.Clock >= 5.8f, 300, "the line's clock didn't reach 5.8 s");
        float k = TalkCamera.Ease(Mathf.Clamp01((tc.StoryCamera.Clock - rise.at) / rise.sec), false);
        var want = Vector3.Lerp(new Vector3(1.47f, 0.07f, -4.26f), rise.to, k);
        Log($"5.8 s in: story camera {tc.StoryCamera.Position:F4}, want {want:F4} (k {k:F3})");
        Assert.Less(Vector3.Distance(want, tc.StoryCamera.Position), 1e-3f, "the rise isn't where its ease puts it");
        OnTheShot(boot, storyAnchor, izumiAt, "5.8 s in");
        yield return Until(() => tc.StoryCamera.Clock >= 7.2f, 300, "the line's clock didn't reach 7.2 s");
        Assert.Less(Vector3.Distance(rise.to, tc.StoryCamera.Position), 1e-4f, "the rise didn't end where it goes");

        while (boot.Hud.LineIndex < talk.lines.Count - 1) { boot.Hud.Next(); yield return Frames(60); }
        boot.EndTalk();
        yield return Frames(45);
        Assert.IsFalse(tc.Active);
        clip.End();
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Izumi}");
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

using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

/// <summary>
/// The story's courtyard and gate laid on the campus (CampusStoryGround; the user, 2026-12-28): December's (the night
/// courtyard, stage 38's own gate), then April's, October's and February's, each from the gate road, the courtyard, the
/// school front and above (out/unity_ground_&lt;month&gt;_&lt;view&gt;.png), with the NavMesh across them and the campus's
/// discs on their floor, stepping aside for a show (its sets and colliders swapped for stage 38's; the show itself isn't
/// started); and the walk from the gate road into the courtyard in April, with the story ground
/// (out/clips/story-ground) and without it, stage 38 whole as before (story-ground-before).
///   node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusStoryGroundTest \
///     -testResults "$PWD/out/ground.xml" -logFile "$PWD/out/ground.log"
/// </summary>
public class CampusStoryGroundTest : CampusPlayModeTest
{
    const string Izumi = "3d_costume_1006105101";

    static void Log(string s) => Debug.Log("GROUND " + s);

    static readonly (string name, Vector3 at, Vector3 look)[] Views =
    {
        ("gate_road", new Vector3(0f, 1.6f, 42f), new Vector3(0f, 3f, -5f)),
        ("courtyard", new Vector3(39f, -2.6f, 31f), new Vector3(10f, -1f, 0f)),
        ("courtyard_north", new Vector3(20f, -2.6f, -5f), new Vector3(45f, -3f, 50f)),
        ("school_front", new Vector3(-20f, 0.4f, 12f), new Vector3(20f, 0f, 20f)),
        ("above", new Vector3(70f, 55f, 95f), new Vector3(5f, -3f, 15f)),
    };

    static CampusBootstrap Boot(bool ground)
    {
        var go = new GameObject("Campus");
        go.SetActive(false);
        var boot = go.AddComponent<CampusBootstrap>();
        boot.playerCostume = Izumi;
        boot.spawnMembers = false;
        boot.enableStoryGround = ground;
        go.SetActive(true);
        return boot;
    }

    static IEnumerator Wait(CampusBootstrap boot)
    {
        float waited = 0f;
        while ((boot.state == CampusBootstrap.State.Loading || boot.Busy) && waited < 600f)
        {
            yield return null;
            waited += Time.unscaledDeltaTime;
        }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't reach Ready");
    }

    /// <summary>The views from a camera of the test's own, without her.</summary>
    static IEnumerator Shots(CampusBootstrap boot, string month)
    {
        var cam = new GameObject("Ground camera").AddComponent<Camera>();
        var main = boot.Follow.GetComponent<Camera>();
        cam.fieldOfView = 55;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 1500;
        cam.clearFlags = main.clearFlags;
        cam.backgroundColor = main.backgroundColor;
        cam.enabled = false;
        boot.Player.gameObject.SetActive(false);
        yield return null;
        foreach (var v in Views)
        {
            cam.transform.SetPositionAndRotation(v.at, Quaternion.LookRotation(v.look - v.at));
            Shot(cam, $"unity_ground_{month}_{v.name}", 1280, 720);
        }
        boot.Player.gameObject.SetActive(true);
        Object.Destroy(cam.gameObject);
    }

    /// <summary>The season's versions laid, stage 38's pieces under them hidden, the NavMesh from the gate to the courtyard.</summary>
    static void CheckGround(CampusBootstrap boot, string courtyard, string gate, bool day)
    {
        var g = boot.Ground;
        Assert.IsNotNull(g, "no story ground on the campus (Local/collision_38_base.bin and the sets' _campus ones: tools/make_collision.py)");
        Assert.AreEqual(courtyard, g.CourtyardId);
        Assert.AreEqual(gate, g.GateId);
        Assert.AreEqual(day, g.DaySky, "whose sky");
        Assert.IsTrue(g.Shown && g.Root.activeInHierarchy, "the sets aren't up");
        Assert.Greater(g.HiddenCount, 20, "stage 38's pieces under the sets weren't hidden");
        Assert.AreEqual(2, g.Collision.GetComponentsInChildren<MeshCollider>().Length, "the story ground's colliders");
        var path = new List<Vector3>();
        Assert.IsTrue(boot.NavMesh.TryFindPath(CampusSchedule.GateEast, CampusSchedule.CourtyardCenter, path), "no NavMesh path from the gate to the courtyard");
        float metres = 0f;
        for (int i = 1; i < path.Count; i++) metres += Vector3.Distance(path[i - 1], path[i]);
        Assert.Less(metres, 80f, "the way from the gate road to the courtyard goes round (out of the gate?)");
        foreach (var d in boot.ActiveDoors)
            Assert.IsTrue(Physics.Raycast(d.door.at + Vector3.up, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.distance - 1f) < 0.3f,
                $"the disc to {d.door.destination} at {d.door.at:F2} isn't on the floor");
        Log($"{courtyard} / {gate ?? "stage 38's gate"}: {g.HiddenCount} hidden, path {path.Count} corners {metres:F0} m, NavMesh {boot.NavMesh.BuildSeconds:F1} s");
        Log($"  by {string.Join(" ", path.Select(c => $"({c.x:F1},{c.y:F1},{c.z:F1})"))}");
    }

    /// <summary>
    /// Running from the gate road (its east lane, between the middle planting and the hedge: stage 38's and the gate set's
    /// lanes both run there) into the courtyard along the NavMesh, recorded.
    /// </summary>
    static IEnumerator WalkClip(CampusBootstrap boot, string clipName)
    {
        var start = new Vector3(2.8f, -1.2f, 44f);
        boot.Player.PlaceAt(start, 180);
        boot.Follow.yaw = 180;
        boot.Follow.pitch = 8;
        yield return null;
        var corners = new List<Vector3>();
        Assert.IsTrue(boot.NavMesh.TryFindPath(boot.Player.transform.position, CampusSchedule.CourtyardCenter, corners), $"{clipName}: no way to the courtyard");
        var cam = boot.Follow.GetComponent<Camera>();
        var clip = ClipRecorder.Begin(clipName, cam, null, () => boot.Busy);
        foreach (var goal in corners.Skip(1))
            for (int i = 0; i < 420 && Vector3.Distance(Flat(boot.Player.transform.position), Flat(goal)) > 1.0f; i++)
            {
                var d = Quaternion.Euler(0, -boot.Follow.yaw, 0) * (goal - boot.Player.transform.position);
                CampusBootstrap.VirtualStick = new Vector2(d.x, d.z).normalized;
                CampusBootstrap.VirtualRun = true;
                yield return null;
            }
        CampusBootstrap.VirtualStick = Vector2.zero;
        CampusBootstrap.VirtualRun = false;
        for (int i = 0; i < 30; i++) yield return null;
        string dir = clip.End();
        Assert.Greater(Directory.GetFiles(dir, "*.jpg").Length, 60, $"{clipName} has few frames");
        Log($"{clipName}: {corners.Count} corners, ended at {boot.Player.transform.position:F2}");
        Assert.Less(Vector3.Distance(Flat(boot.Player.transform.position), Flat(CampusSchedule.CourtyardCenter)), 3f, $"{clipName}: she didn't reach the courtyard");
    }

    static Vector3 Flat(Vector3 p) => new Vector3(p.x, 0, p.z);

    [UnityTest, Timeout(3600000)]
    public IEnumerator SeasonsOnTheCampus()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        var boot = Boot(true);
        yield return Wait(boot);
        Assert.IsTrue(boot.NavMesh != null && boot.NavMesh.IsReady, "no NavMesh");

        // December: the night courtyard and stage 38's own gate, under stage 38's night
        CheckGround(boot, "ppadv154_courtyard_night", null, false);
        yield return Shots(boot, "dec");

        // April: the day courtyard and the spring gate under the courtyard's sky; she stays where she stood
        var stood = boot.Player.transform.position;
        boot.SetSeason(CampusSeason.Season.Spring);
        yield return null;
        yield return Wait(boot);
        Assert.AreEqual(CampusBootstrap.Campus, boot.Place);
        Assert.Less(Vector3.Distance(Flat(stood), Flat(boot.Player.transform.position)), 0.5f, "she didn't stay where she stood");
        CheckGround(boot, "ppadv139_courtyard", "ppadv164_schoolgate_spring", true);
        Assert.IsFalse(RenderSettings.fog, "the night's fog under a day sky");
        yield return Shots(boot, "apr");
        yield return WalkClip(boot, "story-ground");

        // stepping aside (as a show does through PerformanceSession.Starting and Left: not started here) and back, the colliders
        // swapped with the sets
        boot.Ground.Shown = false;
        Assert.IsFalse(boot.Ground.Root.activeSelf);
        Assert.IsTrue(boot.Ground.Stage38Collision.activeInHierarchy && !boot.Ground.Collision.activeSelf, "stage 38's colliders under the sets");
        boot.Ground.Shown = true;
        Assert.IsTrue(boot.Ground.Root.activeSelf);
        Assert.IsTrue(boot.Ground.Collision.activeInHierarchy && !boot.Ground.Stage38Collision.activeSelf, "the sets' colliders back");

        boot.SetSeason(CampusSeason.Season.Autumn);
        yield return null;
        yield return Wait(boot);
        CheckGround(boot, "ppadv153_courtyard_evening", "ppadv165_schoolgate_normal", true);
        yield return Shots(boot, "oct");

        boot.SetSeason(CampusSeason.Season.WinterFeb);
        yield return null;
        yield return Wait(boot);
        CheckGround(boot, "ppadv154_courtyard_night", "ppadv166_schoolgate_snow_night", false);
        yield return Shots(boot, "feb");
    }

    [UnityTest, Timeout(3600000)]
    public IEnumerator StageAloneBefore()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        var boot = Boot(false);
        yield return Wait(boot);
        Assert.IsNull(boot.Ground, "the story ground was laid with enableStoryGround off");
        yield return Shots(boot, "before");
        yield return WalkClip(boot, "story-ground-before");
    }
}

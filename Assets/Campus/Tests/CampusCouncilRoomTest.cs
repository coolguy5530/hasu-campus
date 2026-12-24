using System.Collections;
using System.IO;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Student council room at warm dusk in play mode (docs/campus-roadmap.md M4, Issue #33):
/// walks to the second gate marker on stage 38, enters via Interact(), verifies the four dump props
/// (table, chair backs, cookie box, tablet), table/wall collision, FollowCamera framing, comparison
/// shot against story_bg_image_043 plus wide/top/door shots, and returns through the sliding doors.
///   node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusCouncilRoomTest \
///     -testResults "$PWD/out/council.xml" -logFile "$PWD/out/council.log"
/// </summary>
public class CampusCouncilRoomTest : CampusPlayModeTest
{
    static IEnumerator WaitReady(CampusBootstrap boot)
    {
        float waited = 0;
        while ((boot.state == CampusBootstrap.State.Loading || boot.Busy) && waited < 600)
        {
            yield return null;
            waited += Time.unscaledDeltaTime;
        }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "place didn't reach Ready");
    }

    static IEnumerator WalkTo(CampusBootstrap boot, Vector3 target, float stopRadius = 0.28f, int maxFrames = 300, bool run = false)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            var p = boot.Player.transform.position;
            var d = new Vector2(target.x - p.x, target.z - p.z);
            if (d.magnitude <= stopRadius) break;
            float worldYaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            float rel = (worldYaw - boot.Follow.yaw) * Mathf.Deg2Rad;
            CampusBootstrap.VirtualStick = new Vector2(Mathf.Sin(rel), Mathf.Cos(rel));
            CampusBootstrap.VirtualRun = run && d.magnitude > 0.7f;
            yield return null;
        }
        CampusBootstrap.VirtualStick = Vector2.zero;
        CampusBootstrap.VirtualRun = false;
        for (int i = 0; i < 6; i++) yield return null;
    }

    static void AssertCameraInsideRoom(Camera cam, string when)
    {
        var p = cam.transform.position;
        Assert.Less(Mathf.Abs(p.x), CouncilRoom.HalfWidth + 0.02f, $"camera clipped X wall ({when}): {p:F2}");
        Assert.Less(Mathf.Abs(p.z), CouncilRoom.HalfDepth + 0.02f, $"camera clipped Z wall ({when}): {p:F2}");
        Assert.Greater(p.y, 0.05f, $"camera below floor ({when}): {p:F2}");
        Assert.Less(p.y, CouncilRoom.Height + 0.02f, $"camera above ceiling ({when}): {p:F2}");
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator WalkIntoCouncilRoom()
    {
        LogAssert.ignoreFailingMessages = true; // Missing scripts in the game bundles.
        Time.captureFramerate = 30;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;

        RenderTexture ui = null;
        Camera still = null;
        try
        {
            yield return WaitReady(boot);
            if (CampusPictures.HudShots) boot.Hud.Panel.targetTexture = ui = new RenderTexture(1280, 720, 24);

            // Places menu includes Campus + Student council room + 11 member rooms.
            boot.ShowPlaces();
            Assert.IsTrue(boot.Menu.Open);
            Assert.AreEqual(2 + CampusRooms.All.Length, boot.Menu.Count, "Places menu should include the student council room");
            boot.Menu.Hide();

            // Second gate marker is distinct from the pink dorm marker.
            Assert.Greater(Vector3.Distance(boot.MarkerAt, boot.CouncilMarkerAt), 1.8f, "gate markers overlap");

            var clip = ClipRecorder.Begin("council-room", cam, ui, pause: () => boot.Busy);

            // Walk from start to the warm amber gate marker and enter via Interact().
            yield return WalkTo(boot, boot.CouncilMarkerAt, stopRadius: 0.35f, maxFrames: 240, run: false);
            for (int i = 0; i < 12; i++) yield return null;
            Assert.IsTrue(boot.AtCouncilMarker, $"not at council gate marker (player {boot.Player.transform.position:F2}, marker {boot.CouncilMarkerAt:F2})");
            Assert.AreEqual(CampusBootstrap.Act.IntoCouncil, boot.Here);
            Assert.AreEqual("Go to Student council room", boot.Prompt);
            Assert.AreEqual("Go to Student council room", boot.Hud.PromptText);
            Shot(cam, "unity_council_marker", 1280, 720);

            Assert.IsTrue(boot.Interact(), "Interact() at council gate marker didn't enter");
            yield return null;
            yield return WaitReady(boot);
            Assert.AreEqual(CouncilRoom.PlaceId, boot.Place);
            var council = boot.Council;
            Assert.IsNotNull(council, "CouncilRoom component missing");
            Assert.IsTrue(council.PropsLoaded, "Rebuild campus_manifest.json for the student council room props");
            Assert.IsNotNull(council.Table, "missing ppadv078_seitokaitable");
            Assert.AreEqual(6, council.ChairBacks.Count, "expected 6 council chair backs (ppadv079_seitokaichair)");
            Assert.IsNotNull(council.CookieBox, "missing ppadv084_cookiebox");
            Assert.IsNotNull(council.Tablet, "missing ppadv085_tablet");
            Assert.IsFalse(boot.AtDoor, "spawn should be clear of the exit door prompt");
            Assert.IsNull(boot.WardrobeBounds, "council room has no wardrobe");

            for (int i = 0; i < 20; i++) yield return null;
            AssertCameraInsideRoom(cam, "spawn");
            Shot(cam, "unity_council_enter", 1280, 720);

            // Orbit FollowCamera across all four directions and confirm CameraLayer keeps it inside the room.
            float savedYaw = boot.Follow.yaw;
            foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
            {
                boot.Follow.yaw = yaw;
                for (int i = 0; i < 4; i++) yield return null;
                AssertCameraInsideRoom(cam, $"orbit {yaw}");
            }
            boot.Follow.yaw = savedYaw;
            for (int i = 0; i < 6; i++) yield return null;

            // Comparison shot (story_bg_image_043 framing), plus wide, top-down and sliding-door shots on a separate camera.
            still = new GameObject("Council still camera").AddComponent<Camera>();
            SceneManager.MoveGameObjectToScene(still.gameObject, cam.gameObject.scene);
            still.enabled = false;
            still.nearClipPlane = 0.05f;
            still.farClipPlane = 50f;

            still.orthographic = false;
            still.fieldOfView = council.ReferenceCameraFov;
            still.transform.position = council.ReferenceCameraPosition;
            still.transform.LookAt(council.ReferenceCameraTarget);
            Shot(still, "unity_council_043", 1280, 720, image =>
            {
                int warm = 0, magenta = 0;
                foreach (var p in image.GetPixels32())
                {
                    if (p.r > 140 && p.g > 80 && p.r > p.b + 25) warm++;
                    if (p.r > 240 && p.b > 240 && p.g < 20) magenta++;
                }
                Debug.Log($"CAMPUS council 043: {warm} warm pixels, {magenta} magenta");
                Assert.Greater(warm, image.width * image.height / 15, "missing warm dusk lighting in council room");
                Assert.Less(magenta, 100, "error shader in council room");
            });

            still.fieldOfView = 58f;
            still.transform.position = new Vector3(-3.1f, 1.65f, -2.5f);
            still.transform.LookAt(new Vector3(0.4f, 1.0f, 0.7f));
            Shot(still, "unity_council_wide", 1280, 720);

            still.orthographic = true;
            still.orthographicSize = 3.6f;
            still.farClipPlane = 4f;
            still.transform.SetPositionAndRotation(new Vector3(0f, 2.95f, 0f), Quaternion.LookRotation(Vector3.down, Vector3.forward));
            Shot(still, "unity_council_top", 1280, 720);

            still.orthographic = false;
            still.fieldOfView = 55f;
            still.farClipPlane = 50f;
            still.transform.position = new Vector3(1.5f, 1.35f, -0.4f);
            still.transform.LookAt(new Vector3(1.8f, 1.25f, -3.15f));
            Shot(still, "unity_council_door", 1280, 720);

            // Run into the council table and verify solid furniture collision stops her outside the table interior.
            var tb = council.TableBounds;
            yield return WalkTo(boot, tb.center, stopRadius: 0.05f, maxFrames: 105, run: true);
            var atTable = boot.Player.transform.position;
            bool insideTable = Mathf.Abs(atTable.x - tb.center.x) < Mathf.Max(0.1f, tb.extents.x - 0.1f)
                && Mathf.Abs(atTable.z - tb.center.z) < Mathf.Max(0.1f, tb.extents.z - 0.1f);
            float tableDist = Vector2.Distance(new Vector2(atTable.x, atTable.z), new Vector2(tb.center.x, tb.center.z));
            Debug.Log($"CAMPUS council table collision: player at {atTable:F2} (dist {tableDist:F2} m), table {tb.center:F2} size {tb.size:F2}");
            Assert.Less(tableDist, 2.0f, "player never reached the council table");
            Assert.IsFalse(insideTable, "player walked through the council table");

            // Walk around via the east aisle to the +Z dusk window wall and verify wall collision stops her.
            yield return WalkTo(boot, new Vector3(2.4f, 0f, -1.2f), stopRadius: 0.35f, maxFrames: 180, run: true);
            yield return WalkTo(boot, new Vector3(2.4f, 0f, 2.2f), stopRadius: 0.35f, maxFrames: 240, run: true);
            yield return WalkTo(boot, new Vector3(2.4f, 0f, CouncilRoom.HalfDepth + 1.0f), stopRadius: 0.1f, maxFrames: 90, run: true);
            var atWindow = boot.Player.transform.position;
            Debug.Log($"CAMPUS council window wall: player at {atWindow:F2} (wall z={CouncilRoom.HalfDepth:F2})");
            Assert.Greater(atWindow.z, 2.5f, "player never reached the dusk window wall");
            Assert.Less(atWindow.z, CouncilRoom.HalfDepth - 0.15f, "player walked through the dusk window wall");
            AssertCameraInsideRoom(cam, "at dusk window");

            // Return down the east aisle to the wooden sliding hallway doors and exit back to Stage 38.
            yield return WalkTo(boot, new Vector3(2.4f, 0f, -1.5f), stopRadius: 0.35f, maxFrames: 240, run: true);
            yield return WalkTo(boot, council.DoorPosition, stopRadius: 0.35f, maxFrames: 180, run: false);
            for (int i = 0; i < 15; i++) yield return null;
            Assert.IsTrue(boot.AtDoor, $"not at sliding doors (player {boot.Player.transform.position:F2}, door {council.DoorPosition:F2})");
            Assert.AreEqual(CampusBootstrap.Act.OutToCampus, boot.Here);
            Assert.AreEqual("Back to the campus", boot.Prompt);
            Assert.AreEqual("Back to the campus", boot.Hud.PromptText);

            Assert.IsTrue(boot.Interact(), "Interact() at sliding doors didn't return to campus");
            yield return null;
            yield return WaitReady(boot);
            Assert.AreEqual(CampusBootstrap.Campus, boot.Place);
            Assert.IsNull(boot.Council);
            Assert.IsTrue(council == null, "council room left behind after unload");
            Assert.IsTrue(boot.AtCouncilMarker, $"didn't return to council gate marker (player {boot.Player.transform.position:F2}, marker {boot.CouncilMarkerAt:F2})");
            for (int i = 0; i < 25; i++) yield return null;
            int frames = Directory.GetFiles(clip.End(), "*.jpg").Length;
            Debug.Log($"CAMPUS council-room clip: {frames} frames");
            Assert.Greater(frames, 60, "council-room clip too short");

            // Second round-trip via GoTo (as the Places menu calls it) confirms clean reload and unload.
            yield return boot.GoTo(CouncilRoom.PlaceId);
            yield return WaitReady(boot);
            Assert.AreEqual(CouncilRoom.PlaceId, boot.Place);
            Assert.IsNotNull(boot.Council);
            Assert.IsTrue(boot.Council.PropsLoaded);
            yield return boot.GoTo(CampusBootstrap.Campus);
            yield return WaitReady(boot);
            Assert.AreEqual(CampusBootstrap.Campus, boot.Place);
            Assert.IsNull(boot.Council);
        }
        finally
        {
            if (still != null) Object.Destroy(still.gameObject);
            if (ui != null)
            {
                if (boot != null && boot.Hud != null && boot.Hud.Panel != null && boot.Hud.Panel.targetTexture == ui)
                    boot.Hud.Panel.targetTexture = null;
                ui.Release();
                Object.Destroy(ui);
            }
        }
    }
}

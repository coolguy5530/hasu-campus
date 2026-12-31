using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// M4 (docs/campus-roadmap.md): the season / date picker (stage 38 stays December night while the halls, the story
/// sets and the story ground laid on the campus take the season's version), the doors into the M4 places from #54's school hallway and dorm corridor, from the
/// campus and from the club room, the way back from each, the season changed inside a hall, and every scene and bundle
/// gone when she's back on the campus.
///   node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusPlacesTest \
///     -testResults "$PWD/out/places.xml" -logFile "$PWD/out/places.log"
/// </summary>
public class CampusPlacesTest : CampusPlayModeTest
{
    const string Izumi = "3d_costume_1006105101";

    static void Log(string s) => Debug.Log("PLACES " + s);

    static IEnumerator Wait(CampusBootstrap boot)
    {
        float waited = 0f;
        while ((boot.state == CampusBootstrap.State.Loading || boot.Busy) && waited < 600f)
        {
            yield return null;
            waited += Time.unscaledDeltaTime;
        }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "place didn't reach Ready state");
    }

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    /// <summary>
    /// Walk to a point with the stick, running or not (where something stops her, a step to the side for a moment);
    /// stops when `until` says so. Returns through `reached` whether it did.
    /// </summary>
    static IEnumerator WalkTo(CampusBootstrap boot, Vector3 goal, bool run, int frames, System.Func<bool> until, System.Action<bool> reached)
    {
        CampusBootstrap.VirtualRun = run;
        int aside = 0;
        var was = boot.Player.transform.position;
        bool done = until();
        for (int i = 0; i < frames && !done; i++)
        {
            var d = Quaternion.Euler(0, -boot.Follow.yaw, 0) * (goal - boot.Player.transform.position);
            var stick = new Vector2(d.x, d.z).normalized;
            if (aside > 0) { stick = new Vector2(stick.y, -stick.x); aside--; }
            CampusBootstrap.VirtualStick = stick;
            yield return null;
            done = until();
            if (i % 15 == 14)
            {
                if (Vector3.Distance(was, boot.Player.transform.position) < 0.3f) aside = 20;
                was = boot.Player.transform.position;
            }
        }
        CampusBootstrap.VirtualStick = Vector2.zero;
        CampusBootstrap.VirtualRun = false;
        reached(done);
    }

    /// <summary>
    /// To the door that leads to `destination` and through it: put down 2.5 m short of it (on the side she's on), facing
    /// it, the rest on foot (put on it if something stands in the way), E.
    /// </summary>
    static IEnumerator ThroughDoor(CampusBootstrap boot, string destination, string prompt = null)
    {
        var door = boot.Doors.FirstOrDefault(d => d.destination == destination);
        Assert.IsNotNull(door, $"no door to '{destination}' in {boot.LogicalPlace} ({boot.Place})");
        // (from 2.5 m short of it on her side, or a step out from it, wherever there's floor at its height)
        var p = boot.Player.transform.position;
        var away = new Vector3(p.x - door.at.x, 0, p.z - door.at.z);
        if (away.magnitude > 2.5f)
        {
            var step = door.outside - door.at;
            var candidates = new List<Vector3> { door.at + away.normalized * 2.5f };
            if (step.sqrMagnitude > 0.01f) candidates.Add(door.outside + step.normalized * 1.5f);
            candidates.Add(door.at);
            foreach (var c in candidates)
            {
                if (!Physics.Raycast(c + Vector3.up * 1.5f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)
                    || Mathf.Abs(hit.point.y - door.at.y) > 0.6f) continue;
                var look = door.at - hit.point;
                float yaw = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(new Vector3(look.x, 0, look.z)).eulerAngles.y : boot.Player.transform.eulerAngles.y;
                boot.Player.PlaceAt(hit.point, yaw);
                boot.Follow.yaw = yaw;
                break;
            }
            yield return Frames(10);
        }
        // (on until E goes through it for 10 frames running: in reach isn't enough where a host stands nearer, as Kozue by
        // the club room's way out, and who's near is looked at only every 0.15 s)
        bool reached = false;
        int through = 0;
        yield return WalkTo(boot, door.at, false, 150,
            () => (through = boot.Destination == destination && boot.Here == CampusBootstrap.Act.IntoRoom ? through + 1 : 0) >= 10,
            r => reached = r);
        if (!reached)
        {
            Log($"walk to the door to {destination} stopped at {boot.Player.transform.position:F2}; put by it at {door.at:F2}");
            boot.Player.PlaceAt(door.at, boot.Player.transform.eulerAngles.y);
        }
        yield return Frames(20); // (time to read the prompt in the clip)
        Assert.AreEqual(CampusBootstrap.Act.IntoRoom, boot.Here, $"E by the door to '{destination}'");
        if (prompt != null) Assert.AreEqual(prompt, boot.Prompt);
        Log($"through the door to {destination} ({boot.Prompt}) at {door.at:F2} in {boot.LogicalPlace}");
        Assert.IsTrue(boot.Interact(), $"the door to '{destination}' didn't open");
        yield return null;
        yield return Wait(boot);
        Log($"now in {boot.LogicalPlace} ({boot.Place}) at {boot.Player.transform.position:F2}, {boot.Doors.Count} doors");
    }

    /// <summary>Out of a place by its way back (a white disc), to where it came from, by that place's door to it.</summary>
    static IEnumerator Back(CampusBootstrap boot, string to, string prompt)
    {
        var left = boot.LogicalPlace;
        yield return ThroughDoor(boot, to, prompt);
        Assert.AreEqual(to, boot.LogicalPlace);
        var door = boot.Doors.FirstOrDefault(d => d.destination == left);
        if (door != null)
            Assert.Less(Vector3.Distance(boot.Player.transform.position, door.outside), 0.3f, $"not back by the door to {left}");
    }

    /// <summary>
    /// Stage 38's own snow that shows, and what of it the story ground laid on it hides by season (CampusStoryGround.Hides):
    /// together, stage 38's snow as the scene has it.
    /// </summary>
    static int CountStageSnow(CampusBootstrap boot) =>
        boot.PlaceScene.GetRootGameObjects()
            .Where(g => g.name != "Story ground")
            .SelectMany(g => g.GetComponentsInChildren<Renderer>(true))
            .Count(r => r.name.IndexOf("snow", System.StringComparison.OrdinalIgnoreCase) >= 0
                && (r.gameObject.activeInHierarchy && r.enabled || boot.Ground != null && boot.Ground.Hides(r)));

    /// <summary>Stage 38's snow drawn now (not the story ground's).</summary>
    static int CountDrawnSnow(CampusBootstrap boot) =>
        boot.PlaceScene.GetRootGameObjects()
            .Where(g => g.name != "Story ground")
            .SelectMany(g => g.GetComponentsInChildren<Renderer>(true))
            .Count(r => r.name.IndexOf("snow", System.StringComparison.OrdinalIgnoreCase) >= 0 && r.gameObject.activeInHierarchy && r.enabled);

    static int CountStoryScenes()
    {
        int n = 0;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).name.StartsWith("ppadv")) n++;
        return n;
    }

    /// <summary>The places Void finds open that are known and waiting on a decision (each its issue); one closed fails until it's taken out.</summary>
    static readonly Dictionary<string, string> KnownOpen = new Dictionary<string, string>
    {
        [CampusHallway.Dorm] = "#200, the dorm corridor's far end past the stairs",
        ["23"] = "#201, a gap behind the library's stands",
    };

    static readonly Vector3[] Round = Enumerable.Range(0, 72).SelectMany(i => new[] { 0f, -20f, 20f }
        .Select(t => Quaternion.Euler(t, i * 5, 0) * Vector3.forward)).ToArray();

    /// <summary>
    /// Where in a place she can see the void (a wall the game leaves out because its own camera never looks that way:
    /// the club room's back until 2026-12-29): her floor flooded from where she stands in 0.5 m steps (up 0.45 m at most,
    /// nothing at knee or chest height in the way, so the hallways' landings stop it as they stop her), and from her eyes
    /// at each point rays round (level and 20° up and down, every 5°) through the place's collider and its occluders:
    /// between them, all that's drawn but the lights, effects, sky and crowd. A point sees the void where Gap of its rays
    /// or more get out within 200 m (fewer are seams between the meshes: 1 to 3 in the classroom, the lounge and the
    /// bath). Null where no point does, or where nothing is over her where she stands (outdoors); else what's seen, and
    /// the point that sees most of it and the way it looks (`at`, `yaw`, the mean of its rays out).
    /// </summary>
    static string Void(CampusBootstrap boot, out int points, out Vector3 at, out float yaw)
    {
        const float Step = 0.5f, Far = 200f, Body = 0.3f;
        const int Most = 30000, Gap = 6;
        int mask = Physics.DefaultRaycastLayers;
        var q = QueryTriggerInteraction.Ignore;
        bool Hit(Vector3 from, Vector3 dir, float far) => Physics.Raycast(from, dir, far, mask, q) || CampusOccluders.Hits(from, dir, far);
        var start = boot.Player.transform.position;
        points = 0;
        at = start;
        yaw = 0;
        if (!Hit(start + Vector3.up * 1.5f, Vector3.up, 40f)) return null;
        var body = boot.Player.GetComponent<CharacterController>();
        bool had = body != null && body.enabled;
        if (body != null) body.enabled = false;
        try
        {
            (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.x / Step), Mathf.RoundToInt(p.z / Step), Mathf.RoundToInt(p.y / 0.5f));
            var seen = new HashSet<(int, int, int)> { Key(start) };
            var todo = new Queue<Vector3>();
            todo.Enqueue(start);
            var floor = new List<Vector3>();
            var sides = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            while (todo.Count > 0 && floor.Count < Most)
            {
                var p = todo.Dequeue();
                floor.Add(p);
                foreach (var d in sides)
                {
                    // (as far as her body reaches past the step: else a step ends on a wall's face, and its rays go out through it)
                    if (Physics.Raycast(p + Vector3.up * 0.5f, d, Step + Body, mask, q) || Physics.Raycast(p + Vector3.up * 1.3f, d, Step + Body, mask, q)) continue;
                    var n = p + d * Step;
                    if (!Physics.Raycast(n + Vector3.up * 0.9f, Vector3.down, out var ground, 1.5f, mask, q) || ground.point.y > p.y + 0.45f) continue;
                    if (seen.Add(Key(ground.point))) todo.Enqueue(ground.point);
                }
            }
            points = floor.Count;
            // (a floor too big to flood isn't checked to its ends: said, so it doesn't pass as closed)
            if (todo.Count > 0) return $"her floor goes on past {Most} points from where she arrives: not all of it checked";
            int seeing = 0, seams = 0, worst = 0;
            var yaws = new List<int>();
            foreach (var p in floor)
            {
                var eye = p + Vector3.up * 1.5f;
                var here = Round.Where(d => !Hit(eye, d, Far)).ToList();
                if (here.Count == 0) continue;
                if (here.Count < Gap) { seams++; continue; }
                seeing++;
                if (here.Count <= worst) continue;
                worst = here.Count;
                at = p;
                var mean = here.Aggregate(Vector3.zero, (s, d) => s + new Vector3(d.x, 0, d.z));
                yaw = mean.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(mean).eulerAngles.y : Quaternion.LookRotation(here[0]).eulerAngles.y;
                yaws = here.Select(d => Mathf.RoundToInt(Quaternion.LookRotation(d).eulerAngles.y)).Distinct().OrderBy(y => y).ToList();
            }
            if (seams > 0) Log($"  ({seams} points see 1 to {Gap - 1} rays out: seams)");
            return seeing == 0 ? null
                : $"{seeing} of {floor.Count} points on her floor see it; most ({worst} of {Round.Length} rays) from {at:F1}, towards yaw {string.Join(" ", yaws)}";
        }
        finally { if (body != null) body.enabled = had; }
    }

    /// <summary>
    /// Void's check of the place she's in; where it's open, a picture from the point that sees most of it, looking where
    /// it does (out/unity_void_&lt;place&gt;.png).
    /// </summary>
    static void NotOpen(CampusBootstrap boot, string place, List<string> problems, Camera cam = null)
    {
        var open = Void(boot, out int points, out var at, out float yaw);
        Log($"{place}: {(points == 0 ? "outdoors (nothing over her)" : $"{points} points on her floor, {open ?? "closed"}")}");
        KnownOpen.TryGetValue(place, out var known);
        if (open == null)
        {
            if (known != null) problems.Add($"{place} isn't open any more: take it out of KnownOpen ({known})");
            return;
        }
        if (known != null) Log($"  (known: {known})");
        else problems.Add($"{place} is open to the void: {open}");
        if (cam == null) return;
        var (pos, rot, fov) = (cam.transform.position, cam.transform.rotation, cam.fieldOfView);
        cam.transform.SetPositionAndRotation(at + Vector3.up * 1.5f, Quaternion.Euler(5, yaw, 0));
        cam.fieldOfView = 75;
        CampusPictures.Shot(cam, $"unity_void_{place}", 1024, 576);
        cam.transform.SetPositionAndRotation(pos, rot);
        cam.fieldOfView = fov;
    }

    RenderTexture ui;

    protected override IEnumerator TearDownMore()
    {
        if (ui) { ui.Release(); Object.Destroy(ui); }
        yield break;
    }

    static CampusBootstrap Boot()
    {
        var go = new GameObject("Campus");
        go.SetActive(false);
        var boot = go.AddComponent<CampusBootstrap>();
        boot.playerCostume = Izumi;
        boot.spawnMembers = false;
        go.SetActive(true);
        return boot;
    }

    [UnityTest, Timeout(3600000)]
    public IEnumerator PlacesAndSeasons()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        var boot = Boot();
        yield return Wait(boot);
        // (the clock's hour held, so the story ground's versions change only with the month: CampusStoryGround.VersionsOf)
        boot.Schedule.SetPinned(boot.Schedule.Slot);
        int baselineBundles = BundleStore.LoadedCount;
        int snowBefore = CountStageSnow(boot);
        Log($"ready on stage 38: {baselineBundles} bundles, doors {string.Join(", ", boot.Doors.Select(d => $"{d.destination} {d.at:F2}"))}, {snowBefore} snow renderers");
        Assert.AreEqual(CampusBootstrap.Campus, boot.Place);
        Assert.AreEqual(3, boot.ActiveDoors.Count, "the campus's M4 discs (the lake's minigames have hosts, M10e)");
        int lake = CampusPlaces.CanVisit(FishParty.PlaceId) ? 2 : 0; // (the lake's hosts only with Local/lake.bin)
        Assert.AreEqual(lake, boot.Hosts.Count, "the lake's hosts on the campus");

        // 1. The season / date: the story ground takes the month's versions, CampusDaylight takes stage 38's snow away
        // outside December and February; the halls' versions follow their concerts.
        Assert.AreEqual(CampusSeason.Season.WinterDec, boot.Season);
        Assert.AreEqual("22", CampusSeason.Resolve("ongakudou", CampusSeason.Season.WinterDec, false)); // 103期12月度 (2023-12-28)
        Assert.AreEqual("25", CampusSeason.Resolve("ongakudou", CampusSeason.Season.WinterFeb, false)); // 103期2月度 (2024-02-29)
        Assert.AreEqual("26", CampusSeason.Resolve("dainiongakudou", CampusSeason.Season.WinterDec, false));
        Assert.AreEqual("01", CampusSeason.Resolve("ongakudou", CampusSeason.Season.Spring, false));
        Assert.AreEqual("33", CampusSeason.Resolve("dainiongakudou", CampusSeason.Season.Spring, false));
        Assert.AreEqual("18", CampusSeason.Resolve("ongakudou", CampusSeason.Season.Autumn, false));
        Assert.AreEqual("37", CampusSeason.Resolve("dainiongakudou", CampusSeason.Season.Autumn, false));
        Assert.AreEqual("26", CampusSeason.Resolve("dainiongakudou", CampusSeason.Season.SpringMar, false), "March without Bloom Garden Party");
        Assert.AreEqual("39", CampusSeason.Resolve("dainiongakudou", CampusSeason.Season.WinterDec, true), "Bloom Garden Party's hall in every month");
        Assert.AreEqual("22", CampusSeason.Resolve("ongakudou", CampusSeason.Season.WinterDec, true), "the 1st hall has no Bloom Garden Party");
        Assert.AreEqual("38", CampusSeason.Resolve("38", CampusSeason.Season.Spring, false));
        Assert.AreEqual(CampusHallway.Dorm, CampusSeason.Resolve(CampusHallway.Dorm, CampusSeason.Season.Spring, false), "#54's dorm corridor has one version");
        foreach (var s in new[] { CampusSeason.Season.Spring, CampusSeason.Season.Autumn, CampusSeason.Season.WinterDec })
        {
            boot.SetSeason(s);
            yield return null;
            yield return Wait(boot); // (the campus reloads for the season's story ground)
            Assert.AreEqual(CampusBootstrap.Campus, boot.Place, "not on stage 38 after a season change");
            // (stage 38's own snow in December and February; CampusDaylight puts it away in the other months)
            if (CampusDaylight.DressingOf(s) == CampusDaylight.Dressing.Winter) Assert.AreEqual(snowBefore, CountStageSnow(boot), "stage 38's own snow changed");
            else Assert.AreEqual(0, CountDrawnSnow(boot), "stage 38's snow put away");
        }
        if (CampusPictures.HudShots) boot.Hud.Panel.targetTexture = ui = new RenderTexture(1280, 720, 24);
        boot.KeyDown = k => k == KeyCode.T;
        yield return null;
        boot.KeyDown = Input.GetKeyDown;
        Assert.IsTrue(boot.Menu.Open, "T didn't open the season / date");
        Assert.AreEqual(CampusSeason.All.Length + 1, boot.Menu.Count, "the months and the Bloom Garden Party switch");
        if (ui) yield return CampusPictures.ShotOverFrames(cam, "unity_m4_season_menu", 1280, 720, 3, ui);
        boot.Menu.Hide();
        boot.ShowPlaces();
        // (the campus's map, the buildings', the off-campus Fes×LIVE venues (M17e) in its list)
        EveryPlaceOnTheMap(boot);
        if (ui) yield return CampusPictures.ShotOverFrames(cam, "unity_m4_places_menu", 1280, 720, 3, ui);
        boot.Menu.Hide();
        var clip = ClipRecorder.Begin("m4-places", cam, ui, pause: () => boot.Busy);

        // 2. #54's school entrance, then the new doors in its 2F hallway: the hall, the classroom, the rooftop.
        yield return ThroughDoor(boot, CampusHallway.School, "Enter the school");
        Assert.AreEqual(CampusHallway.School, boot.Place);
        yield return Frames(15);
        CampusPictures.Shot(cam, "unity_m4_school_hallway", 1280, 720, ui);
        yield return ThroughDoor(boot, "school_hall", "Down to the hall");
        Assert.AreEqual("ppadv141_hall", boot.Place);
        yield return Frames(20);
        CampusPictures.Shot(cam, "unity_m4_school_hall", 1280, 720, ui);
        yield return Back(boot, CampusHallway.School, "Back to the school hall");
        yield return ThroughDoor(boot, "classroom", "Into the classroom");
        Assert.AreEqual("ppadv161_classroom", boot.Place);
        yield return Frames(15);
        CampusPictures.Shot(cam, "unity_m4_classroom", 1280, 720, ui);
        yield return Back(boot, CampusHallway.School, "Back to the school hall");
        yield return ThroughDoor(boot, "rooftop", "Up to the rooftop");
        Assert.AreEqual("ppadv169_rooftop_night", boot.Place);
        yield return Frames(15);
        CampusPictures.Shot(cam, "unity_m4_rooftop", 1280, 720, ui);
        yield return Back(boot, CampusHallway.School, "Back to the school hall");

        // 3. #54's dorm corridor: the new lounge and bath doors, and her own room's door, which goes back to the corridor.
        yield return boot.GoTo(CampusHallway.Dorm);
        yield return Wait(boot);
        Assert.AreEqual(CampusHallway.Dorm, boot.Place);
        yield return ThroughDoor(boot, "dorm_lounge", "To the lounge");
        Assert.AreEqual(CampusSeason.Resolve("dorm_lounge", boot.Season, false), boot.Place);
        yield return Frames(15);
        CampusPictures.Shot(cam, "unity_m4_dorm_lounge", 1280, 720, ui);
        yield return Back(boot, CampusHallway.Dorm, "Back to the dorm hall");
        yield return ThroughDoor(boot, "dorm_bath", "To the bath");
        Assert.AreEqual("ppadv111_bath", boot.Place);
        yield return Frames(15);
        yield return Back(boot, CampusHallway.Dorm, "Back to the dorm hall");

        // 4. The music halls. To the 1st hall's disc on foot, running across the courtyard from where the story courtyard's
        // disc stood (19 m of open ground), then the season changed inside each hall.
        yield return boot.GoTo(CampusBootstrap.Campus);
        yield return Wait(boot);
        var court = new Vector3(39.25f, -4.49f, 31.25f);
        if (Physics.Raycast(court + Vector3.up * 3, Vector3.down, out var courtFloor, 6f, ~0, QueryTriggerInteraction.Ignore)) court = courtFloor.point;
        var hall = boot.Doors.First(d => d.destination == CampusDoors.OngakudouDoor);
        float towards = Quaternion.LookRotation(hall.at - court).eulerAngles.y;
        boot.Player.PlaceAt(court, towards);
        boot.Follow.yaw = towards;
        yield return Frames(10);
        bool ran = false;
        var startRun = boot.Player.transform.position;
        yield return WalkTo(boot, hall.at, true, 900, () => boot.Destination == CampusDoors.OngakudouDoor, r => ran = r);
        Log($"ran from the courtyard's disc {startRun:F2} to the 1st hall's: {ran}, now at {boot.Player.transform.position:F2}");
        Assert.IsTrue(ran, "she didn't reach the 1st hall's disc on foot");
        yield return Frames(20);
        Assert.AreEqual("Into the 1st music hall", boot.Prompt);
        Assert.IsTrue(boot.Interact());
        yield return null;
        yield return Wait(boot);
        Assert.AreEqual("ongakudou", boot.LogicalPlace);
        Assert.AreEqual("22", boot.Place);
        yield return Frames(20);
        CampusPictures.Shot(cam, "unity_m4_ongakudou", 1280, 720, ui);
        boot.SetSeason(CampusSeason.Season.Autumn);
        yield return null;
        yield return Wait(boot);
        Assert.AreEqual("18", boot.Place, "October in the 1st hall should be its autumn version (18)");
        yield return Frames(15);
        yield return Back(boot, CampusBootstrap.Campus, "Back to the campus");

        // (with Bloom Garden Party off, as it's on at the start: the 2nd hall by month)
        boot.SetBloomGardenParty(false);
        yield return null;
        yield return Wait(boot);
        yield return ThroughDoor(boot, CampusDoors.DainiDoor, "Into the 2nd music hall");
        Assert.AreEqual("37", boot.Place, "October in the 2nd hall should be 2510 (37)");
        yield return Frames(20);
        CampusPictures.Shot(cam, "unity_m4_dainiongakudou", 1280, 720, ui);
        boot.SetSeason(CampusSeason.Season.Spring);
        yield return null;
        yield return Wait(boot);
        Assert.AreEqual("33", boot.Place, "April in the 2nd hall should be 2504 (33)");
        boot.SetBloomGardenParty(true);
        yield return null;
        yield return Wait(boot);
        Assert.AreEqual("39", boot.Place, "the 2nd hall with Bloom Garden Party should be 2603 (39)");
        yield return Frames(15);
        yield return Back(boot, CampusBootstrap.Campus, "Back to the campus");

        // 5. The club room and through it to the lesson room and the story's club room.
        yield return ThroughDoor(boot, CampusDoors.ClubDoor, "Into the club room");
        Assert.AreEqual("03", boot.Place);
        // (the lesson room, the studio, the story's club room and the way back: one lesson room, the story's complete set,
        // not With×MEETS 07's stream one)
        Assert.AreEqual(4, boot.Doors.Count, "the club room's doors");
        Assert.IsNull(CampusPlaces.Of("07"), "the lesson room is the story's set, not With×MEETS 07");
        yield return Frames(15);
        CampusPictures.Shot(cam, "unity_m4_club", 1280, 720, ui);
        yield return ThroughDoor(boot, "lesson_room", "To the lesson room");
        Assert.AreEqual("ppadv131_lessonroom", boot.Place);
        yield return Frames(15);
        CampusPictures.Shot(cam, "unity_m4_lesson_room", 1280, 720, ui);
        yield return Back(boot, "03", "Back to the club room");
        yield return ThroughDoor(boot, "story_clubroom", "To the club room (story)");
        Assert.AreEqual("ppadv101_clubroom", boot.Place);
        yield return Frames(15);
        yield return Back(boot, "03", "Back to the club room");
        yield return Back(boot, CampusBootstrap.Campus, "Back to the campus");

        // (the story's gate and courtyard are the campus itself now: CampusStoryGroundTest)
        yield return Frames(15);

        string clipDir = clip.End();
        Assert.Greater(Directory.GetFiles(clipDir, "*.jpg").Length, 0, "m4-places clip has no frames");

        // 6. Back on stage 38 with nothing left over (in December again, the story ground as at the start: April's spring gate
        // is a set of its own)
        boot.SetSeason(CampusSeason.Season.WinterDec);
        yield return null;
        yield return Wait(boot);
        Assert.AreEqual(0, CountStoryScenes(), "a story set's scene left loaded");
        Assert.IsTrue(boot.PlaceScene.IsValid() && boot.PlaceScene.isLoaded);
        // (a host's build under way when she left her place lets its costume go when it's in)
        yield return Until(() => boot.HostBuilds == 0, 27000, "the hosts' builds over");
        for (int i = 0; i < 3; i++) yield return null;
        Log($"back on stage 38: {BundleStore.LoadedCount} bundles loaded (baseline {baselineBundles})");
        Assert.LessOrEqual(BundleStore.LoadedCount, baselineBundles + 2, "bundles left loaded across the places");
    }

    /// <summary>
    /// The club room's back (CampusPlaces' PlaceDef.borrow): With×MEETS 03 leaves it out for its stream's camera, and the
    /// walk stands the story's club room's back piece there. From the middle of the room facing it, the camera goes round
    /// once and she runs at it (walking, WalkTo would take her pace for being stuck and step her aside): clip
    /// out/clips/club-back/ and picture unity_club_back. With CAMPUS_CLUB_BEFORE=1 (and the collision_03.bin of before),
    /// the room without it: club-back-before, unity_club_back_before, nothing asserted.
    ///   [CAMPUS_CLUB_BEFORE=1] node tools/run_unity.mjs -runTests -testPlatform PlayMode \
    ///     -testFilter "CampusPlacesTest.ClubRoomBack" -testResults "$PWD/out/club.xml" -logFile "$PWD/out/club.log"
    /// </summary>
    [UnityTest, Timeout(1800000)]
    public IEnumerator ClubRoomBack()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        bool before = System.Environment.GetEnvironmentVariable("CAMPUS_CLUB_BEFORE") == "1";
        var club = CampusPlaces.Of("03");
        var borrow = club.borrow;
        if (before) club.borrow = null;
        try
        {
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            var boot = Boot();
            yield return Wait(boot);
            yield return boot.GoTo("03");
            yield return Wait(boot);
            Assert.AreEqual("03", boot.Place);
            var piece = boot.PlaceScene.GetRootGameObjects().FirstOrDefault(g => g.name == "Art_pp019_BackFurnitureA");
            int drawn = piece == null ? 0 : piece.GetComponentsInChildren<Renderer>().Count(r => r.enabled);
            Log($"club room: the back piece {(piece == null ? "not there" : $"there, {drawn} renderers, at {piece.transform.position:F2}")}");

            // from the middle of the room, facing the back (+z)
            var mid = new Vector3(0, 0, 1.5f);
            if (Physics.Raycast(mid + Vector3.up * 1.5f, Vector3.down, out var floor, 3f, ~0, QueryTriggerInteraction.Ignore)) mid = floor.point;
            boot.Player.PlaceAt(mid, 0);
            boot.Follow.yaw = 0;
            yield return Frames(15);
            string suffix = before ? "-before" : "";
            var clip = ClipRecorder.Begin("club-back" + suffix, cam, null, pause: () => boot.Busy);
            yield return Frames(30);
            CampusPictures.Shot(cam, "unity_club_back" + suffix.Replace('-', '_'), 1280, 720);
            for (int i = 0; i < 120; i++)
            {
                boot.Follow.yaw += 3;
                yield return null;
            }
            // (yaw 360 now: left there, as the camera eases to its yaw and would swing back round from 0)
            yield return Frames(20);
            float far = boot.Player.transform.position.z;
            yield return WalkTo(boot, new Vector3(0, mid.y, 8f), true, 240, () =>
            {
                far = Mathf.Max(far, boot.Player.transform.position.z);
                return false;
            }, _ => { });
            yield return Frames(15);
            clip.End();
            // (back in the middle, out of the way of the ray to the back: it'd meet her own body by it)
            boot.Player.PlaceAt(mid, 0);
            yield return Frames(2);
            bool wall = Physics.Raycast(new Vector3(0, mid.y + 1, 3), Vector3.forward, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore);
            Log($"club room: running at the back she got to z {far:F2}; from z 3 the back is {(wall ? $"at z {hit.point.z:F2} ({hit.collider.name})" : "not there")}");
            var open = Void(boot, out int points, out _, out _);
            Log($"club room: {points} points on her floor, {open ?? "closed"}");
            if (before) yield break;
            Assert.IsNull(open, "the club room is open to the void");
            Assert.IsNotNull(piece, "the club room's back piece (ppadv101's Art_pp019_BackFurnitureA) isn't in 03");
            Assert.Greater(drawn, 10, "the back piece draws");
            Assert.Less(piece.transform.position.magnitude, 0.01f, "the back piece where the story set has it (its root at the origin)");
            Assert.IsTrue(wall && hit.point.z > 5.5f && hit.point.z < 6.5f, "the back's collider");
            Assert.Less(far, 6.2f, "she walked through the back");
            yield return boot.GoTo(CampusBootstrap.Campus);
            yield return Wait(boot);
            Assert.AreEqual(0, CountStoryScenes(), "a story set's scene left loaded");
        }
        finally { club.borrow = borrow; }
    }

    /// <summary>
    /// Every M4 place in Places, in every version the seasons pick, loads (not falling back to the campus), with her on
    /// its floor and its doors: a picture of each (out/unity_m4_place_&lt;asset&gt;.png), each campus disc from above
    /// (unity_m4_door_&lt;to&gt;.png), all of them on a map (unity_m4_doors_map.png), and the two halls' new doors.
    /// </summary>
    [UnityTest, Timeout(3600000)]
    public IEnumerator EveryPlaceLoads()
    {
        LogAssert.ignoreFailingMessages = true;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        var boot = Boot();
        yield return Wait(boot);
        Shot(cam, "unity_m4_place_38", 1280, 720);
        foreach (var d in boot.ActiveDoors)
        {
            Log($"campus door to {d.door.destination} at {d.door.at:F2}");
            cam.transform.position = d.door.at + new Vector3(0, 9, 7);
            cam.transform.LookAt(d.door.at);
            Shot(cam, $"unity_m4_door_{d.door.destination}", 1280, 720);
        }
        // all of them on a map: the campus from straight above, each disc a 6 m ball in its colour, the entrances white
        var balls = boot.ActiveDoors.Select(d => (at: d.door.at, material: d.material)).Concat(boot.Entrances.Select(e => (at: e.at, material: (Material)null))).Select(b =>
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.position = b.at;
            ball.transform.localScale = Vector3.one * 6;
            if (b.material != null) ball.GetComponent<Renderer>().sharedMaterial = b.material;
            return ball;
        }).ToList();
        var top = new GameObject("Map camera").AddComponent<Camera>();
        top.orthographic = true;
        top.orthographicSize = 120;
        top.transform.SetPositionAndRotation(new Vector3(0, 150, 44), Quaternion.Euler(90, 0, 0));
        top.farClipPlane = 400;
        Shot(top, "unity_m4_doors_map", 1600, 1000);
        Object.Destroy(top.gameObject);
        foreach (var ball in balls) Object.Destroy(ball);

        var problems = new List<string>();
        // (and none open to the void anywhere she can walk: Void, in the hallways, every place's version below, the members'
        // rooms and the off-campus venues)
        foreach (var hallway in new[] { CampusHallway.School, CampusHallway.Dorm })
        {
            yield return boot.GoTo(hallway);
            yield return Wait(boot);
            Log($"{hallway}: doors " + string.Join(", ", boot.Doors.Select(d => $"{d.destination} {d.at:F2}")));
            NotOpen(boot, hallway, problems, cam);
            foreach (var d in boot.ActiveDoors)
            {
                cam.transform.position = d.door.at + new Vector3(0, 2.2f, 0) - Quaternion.Euler(0, d.door.yaw, 0) * Vector3.forward * 2.5f;
                cam.transform.LookAt(d.door.at);
                Shot(cam, $"unity_m4_hall_door_{d.door.destination}", 1280, 720);
            }
        }
        var seen = new HashSet<string> { CampusBootstrap.Campus };
        // (the places whose data is here: the lake's need Local/lake.bin)
        foreach (var entry in CampusPlaces.Menu.Where(e => CampusPlaces.CanVisit(e.logicalId)))
            foreach (var info in CampusSeason.All)
            foreach (var bgp in new[] { true, false })
            {
                var asset = CampusSeason.Resolve(entry.logicalId, info.season, bgp);
                if (!seen.Add(asset)) continue;
                boot.SetSeason(info.season); // (which loads the new version of where she is now, first)
                yield return Wait(boot);
                boot.SetBloomGardenParty(bgp);
                yield return Wait(boot);
                yield return boot.GoTo(entry.logicalId);
                yield return Wait(boot);
                if (boot.Place != asset) { problems.Add($"{entry.logicalId} in {info.label}, Bloom Garden Party {(bgp ? "on" : "off")}, didn't load ({asset})"); continue; }
                yield return Frames(20);
                var feet = boot.Player.transform.position;
                bool floor = Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, 1f, ~0, QueryTriggerInteraction.Ignore);
                Log($"{entry.logicalId} ({asset}, {info.label}): she's at {feet:F2}, on a floor: {floor}; doors " +
                    string.Join(", ", boot.Doors.Select(d => $"{d.destination} {d.at:F2}")));
                if (CampusPlaces.Of(asset)?.kind == CampusPlaces.PlaceKind.Minigame)
                {
                    // (a minigame holds her at its spot and is left with Esc: its game running is what to check)
                    if (boot.Game == null || !boot.Game.Running) problems.Add($"{asset}'s game didn't start");
                }
                else
                {
                    if (!floor) problems.Add($"no floor under her in {asset}");
                    if (!boot.Doors.Any()) problems.Add($"no way out of {asset}");
                    NotOpen(boot, asset, problems, cam);
                }
                Shot(cam, $"unity_m4_place_{asset}", 1280, 720);
            }
        // (the rooms whose data is here: a member's room that doesn't load ends the walk)
        var rooms = CampusRooms.All.Select(r => r.id).Where(id => BundleStore.Has($"3d_stage_{id}") && HasuPaths.Here(CampusColliders.FilePath(id)));
        foreach (var id in rooms.Concat(CampusPlaces.Venues.Select(v => v.id).Where(CampusPlaces.CanVisit)))
        {
            yield return boot.GoTo(id);
            yield return Wait(boot);
            if (boot.Place != id) { problems.Add($"{id} didn't load"); continue; }
            yield return Frames(5);
            NotOpen(boot, id, problems, cam);
        }
        boot.SetSeason(CampusSeason.Default);
        yield return Wait(boot);
        boot.SetBloomGardenParty(CampusSeason.BloomGardenPartyDefault);
        yield return Wait(boot);
        yield return boot.GoTo(CampusBootstrap.Campus);
        yield return Wait(boot);
        Assert.AreEqual(CampusBootstrap.Campus, boot.Place);
        Assert.AreEqual(0, CountStoryScenes(), "a story set's scene left loaded");
        Assert.IsEmpty(problems, string.Join("; ", problems));
    }
}

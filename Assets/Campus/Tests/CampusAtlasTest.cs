using System.Collections;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Places (P) as a map (CampusAtlas): the campus from above with a node at each door, the buildings' own maps (the dorm
/// corridor's floor plan with the members' rooms by their faces, the school hall's, the club room's), going somewhere
/// from each, and the map opening on the building she's in. Its dorm map's doors where the corridor's really are once
/// it's loaded. Pictures out/unity_places_map_*.png and the clip `places-map` (with CAMPUS_HUD_SHOTS=1).
///   CAMPUS_HUD_SHOTS=1 node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusAtlasTest \
///     -testResults "$PWD/out/atlas.xml" -logFile "$PWD/out/atlas.log"
/// </summary>
public class CampusAtlasTest : CampusPlayModeTest
{
    static void Log(string s) => Debug.Log("ATLAS " + s);

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    static IEnumerator Settle(CampusBootstrap boot, string place)
    {
        for (int i = 0; i < 9000 && (boot.Busy || boot.Place != place); i++) yield return null;
        Assert.AreEqual(place, boot.Place);
        Assert.IsFalse(boot.Busy);
    }

    static IEnumerator Key(CampusBootstrap boot, KeyCode key)
    {
        boot.KeyDown = k => k == key;
        yield return null;
        boot.KeyDown = _ => false;
    }

    /// <summary>The pointer over a few of the map's places in turn (their card beside it), as a player looks round.</summary>
    static IEnumerator LookRound(CampusAtlas atlas, params string[] labels)
    {
        foreach (var l in labels)
        {
            Assert.Contains(l, atlas.Labels.ToList(), $"{l} on {atlas.Title}'s map");
            atlas.Select(l);
            yield return Frames(14);
        }
    }

    /// <summary>P, then the map it opens on.</summary>
    static IEnumerator OpenPlaces(CampusBootstrap boot, string map)
    {
        yield return Key(boot, KeyCode.P);
        Assert.IsTrue(boot.Menu.Atlas.Open, "P: Places' map");
        Assert.AreEqual(map, boot.Menu.Atlas.SheetId, "the map it opens on");
        yield return Frames(20);
    }

    [UnityTest, Timeout(3600000)]
    public IEnumerator MapsAndTheirPlaces()
    {
        LogAssert.ignoreFailingMessages = true; // Missing scripts in the game bundles.
        Time.captureFramerate = 30;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        for (float t0 = Time.realtimeSinceStartup; boot.state == CampusBootstrap.State.Loading && Time.realtimeSinceStartup - t0 < 900;) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state);
        if (!boot.StoryRooms.Contains(CampusRooms.Dorm) || !boot.StoryRooms.Contains(CampusRooms.School))
            Assert.Inconclusive("the halls' data isn't here: run tools/make_manifest.py and tools/make_collision.py");
        var ui = HudShots(boot);
        var atlas = boot.Menu.Atlas;
        yield return Frames(20);
        var clip = ClipRecorder.Begin("places-map", cam, ui, pause: () => boot.Busy);

        // 1. On the campus: its map, every place on it or in its list, her arrow; looking round, then into the dorm's map.
        yield return Frames(20);
        yield return OpenPlaces(boot, CampusBootstrap.Campus);
        EveryPlaceOnTheMap(boot);
        CollectionAssert.IsSubsetOf(new[] { "School hall", "Dorm hall", "Club room", "1st music hall", "2nd music hall" }, atlas.Labels.ToList());
        Assert.IsNotNull(atlas.Sheets.First(s => s.id == CampusBootstrap.Campus).me, "her arrow on the campus's map");
        CampusPictures.Shot(cam, "unity_places_map_campus", 1280, 720, ui);
        yield return LookRound(atlas, "1st music hall", "Courtyard (story)", "Club room", "2nd music hall", "School gate (story)", "School hall", "Dorm hall");
        Assert.IsTrue(atlas.Pick("Dorm hall"), "the dorm on the campus's map");
        Assert.AreEqual(CampusHallway.Dorm, atlas.SheetId, "the dorm corridor's map");
        yield return Frames(20);
        CampusPictures.Shot(cam, "unity_places_map_dorm", 1280, 720, ui);
        yield return LookRound(atlas, "Kaho's room", "Sayaka's room", "Rurino's room", "Dorm lounge", "Bath", "Kaho's room");

        // 2. Kaho's room from it; Places then opens on the dorm's map, her room ringed.
        Assert.IsTrue(atlas.Pick("Kaho's room"));
        yield return Settle(boot, "06");
        yield return Frames(30);
        yield return OpenPlaces(boot, CampusHallway.Dorm);
        Assert.AreEqual("Kaho's room", atlas.Selected, "the room she's in picked");
        Assert.IsTrue(atlas.Sheets.First(s => s.id == CampusBootstrap.Campus).nodes.First(n => n.id == CampusHallway.Dorm).here,
            "the dorm ringed on the campus's map");

        // 3. Back out to the campus's map, the school hall's, its classroom.
        atlas.ShowSheet(CampusBootstrap.Campus);
        yield return Frames(15);
        Assert.IsTrue(atlas.Pick("School hall"));
        Assert.AreEqual(CampusHallway.School, atlas.SheetId);
        yield return Frames(20);
        CampusPictures.Shot(cam, "unity_places_map_school", 1280, 720, ui);
        yield return LookRound(atlas, "Hall", "Rooftop, night", "Classroom");
        Assert.IsTrue(atlas.Pick("Classroom"));
        yield return Settle(boot, "ppadv161_classroom");
        yield return Frames(30);

        // 4. The club room's map from the campus's, the studio from it.
        yield return OpenPlaces(boot, CampusHallway.School);
        atlas.ShowSheet(CampusBootstrap.Campus);
        yield return Frames(15);
        if (atlas.Sheets.Any(s => s.id == CampusDoors.ClubDoor))
        {
            Assert.IsTrue(atlas.Pick("Club room"));
            Assert.AreEqual(CampusDoors.ClubDoor, atlas.SheetId);
            yield return Frames(20);
            CampusPictures.Shot(cam, "unity_places_map_club", 1280, 720, ui);
            yield return LookRound(atlas, "Lesson room", "Club room (story)", "Studio");
            Assert.IsTrue(atlas.Pick("Studio"));
            yield return Settle(boot, "24");
            yield return Frames(30);
            yield return OpenPlaces(boot, CampusDoors.ClubDoor);
            atlas.ShowSheet(CampusBootstrap.Campus);
            yield return Frames(15);
        }

        // 5. The dorm corridor itself: its members' doors where the map has them.
        atlas.ShowSheet(CampusHallway.Dorm);
        var dormMap = atlas.Sheets.First(s => s.id == CampusHallway.Dorm);
        Assert.IsTrue(atlas.Pick("Dorm hall"));
        yield return Settle(boot, CampusHallway.Dorm);
        foreach (var (room, _) in CampusHallway.DormDoors)
        {
            var real = boot.Doors.First(d => d.destination == room).at / CampusHallway.DormScale;
            var mapped = dormMap.nodes.First(n => n.id == room).at.Value;
            Log($"{room}: the door at {real:F2}, on the map at {mapped:F2}");
            Assert.Less(new Vector2(real.x - mapped.x, real.z - mapped.z).magnitude, 0.2f, $"{room}'s door on the dorm's map");
        }
        yield return OpenPlaces(boot, CampusHallway.Dorm);
        Assert.IsNotNull(atlas.Sheets.First(s => s.id == CampusHallway.Dorm).me, "her arrow on the dorm's map");
        yield return Frames(20);

        // 6. Back to the campus from the campus's list, to where she left it.
        atlas.ShowSheet(CampusBootstrap.Campus);
        yield return Frames(15);
        atlas.Select("Campus");
        yield return Frames(15);
        Assert.IsTrue(atlas.Pick("Campus"));
        yield return Settle(boot, CampusBootstrap.Campus);
        yield return Frames(30);
        clip.End();
        Assert.IsFalse(boot.Menu.Open);
    }
}

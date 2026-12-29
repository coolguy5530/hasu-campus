using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Mood = HasuCampus.CampusDaylight.Mood;
using Dressing = HasuCampus.CampusDaylight.Dressing;
using Season = HasuCampus.CampusSeason.Season;
using Slot = HasuCampus.CampusSchedule.DaySlot;

/// <summary>
/// The campus by day and through the year (CampusDaylight): December's night is the game's own, untouched; the K clock's
/// Morning, Lunch and After school light stage 38 as 蓮を散歩's morning, day and dusk under the yard's sky dome; April
/// takes the snow away, greens the trees and lawns and brings the blossom and petals; a show gives back the game's night
/// and its end brings the day again; back at December's night every renderer is as the game had it. Pictures of each
/// look from the gate road, the courtyard and above (out/unity_day_*.png), and the `campus-day` clip. The story's courtyard
/// and gate (CampusStoryGround) take the hour's versions (the campus laid again where they change); our yard sky and
/// cherry trees only where no set brings its own (the user, 2026-12-29).
///   node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter CampusDaylightTest \
///     -testResults "$PWD/out/daylight.xml" -logFile "$PWD/out/daylight.log"
/// </summary>
public class CampusDaylightTest : CampusPlayModeTest
{
    static void Log(string s) => Debug.Log("DAYLIGHT " + s);

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    /// <summary>The views: down the gate road to the school, across the courtyard, and over the campus from the gate.</summary>
    static readonly (string name, Vector3 at, Vector3 look)[] Views =
    {
        ("gate", new Vector3(-2.6f, 1.6f, 50), new Vector3(0, 4, 0)),
        ("courtyard", new Vector3(36, -2.6f, 42), new Vector3(36, -2, 18)),
        ("above", new Vector3(-30, 45, 95), new Vector3(10, 0, 10)),
    };

    /// <summary>A picture's mean brightness (0-1) and its top tenth's mean colour (the sky).</summary>
    static (float mean, Color top) Measure(Texture2D image)
    {
        var px = image.GetPixels32();
        double sum = 0, r = 0, g = 0, b = 0;
        int n = 0, w = image.width, from = image.height * 9 / 10;
        for (int i = 0; i < px.Length; i++)
        {
            sum += px[i].r + px[i].g + px[i].b;
            if (i / w < from) continue;
            r += px[i].r; g += px[i].g; b += px[i].b; n++;
        }
        return ((float)(sum / (px.Length * 765.0)), new Color((float)(r / n / 255), (float)(g / n / 255), (float)(b / n / 255)));
    }

    sealed class Track : IPerformanceTrack
    {
        public (float position, float length) Read() => (0, 60);
        public void Dispose() { }
    }

    /// <summary>A show that does nothing: the session's Begin and Leave around it.</summary>
    sealed class Nothing : IPerformanceShow
    {
        public string Title => "Nothing";
        public string Subtitle => "";
        public IReadOnlyList<PerformanceSong> Songs { get; } = new[] { new PerformanceSong { Title = "Silence", Length = 60 } };
        public IReadOnlyCollection<int> HiddenMembers(PerformanceSong song) => Array.Empty<int>();
        public bool Crowd => false;
        public bool Preparing => false;
        public ViewLimits Limits => new ViewLimits(0, 0, 0, 0, 0, false);
        public IReadOnlyList<string> Views => null;
        public bool Walkable => false;
        public bool HidesPlayer => false;
        public Mood seen = Mood.Day;
        public IPerformanceTrack OpenTrack(Camera camera, PerformanceSong song) => new Track();
        public void Begin(Camera camera, PerformanceSong song) => seen = UnityEngine.Object.FindObjectOfType<CampusDaylight>().Look.mood;
        public void Draw(Camera camera, float seconds, ViewAdjust adjust) { }
        public void End() { }
        public void Unload() { }
        public string Describe(Exception error) => error.Message;
    }

    /// <summary>The month and the clock's hour set, the campus laid again where its story ground's versions change, and its daylight.</summary>
    static IEnumerator Set(CampusBootstrap boot, Season season, Slot slot)
    {
        boot.Schedule.SetPinned(slot);
        boot.SetSeason(season);
        for (int i = 0; i < 600 && boot.GroundStale; i++) yield return null;
        yield return null;
        for (float waited = 0; (boot.state == CampusBootstrap.State.Loading || boot.Busy) && waited < 600; waited += Time.unscaledDeltaTime) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't come back");
        Assert.IsFalse(boot.GroundStale, "the story ground wasn't laid for the month and the hour");
        Assert.IsNotNull(boot.Daylight, "no CampusDaylight on the campus");
        for (int i = 0; i < 3000 && boot.Daylight.Loading; i++) yield return null;
        Assert.IsFalse(boot.Daylight.Loading, "the day's pieces didn't load");
        yield return Frames(3);
    }

    [UnityTest, Timeout(3600000)]
    public IEnumerator DayAndSeasons()
    {
        LogAssert.ignoreFailingMessages = true; // Missing scripts in the game bundles.
        Time.captureFramerate = 30;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        CampusBootstrap.VirtualStick = Vector2.zero;
        yield return null;
        float waited = 0;
        while (boot.state == CampusBootstrap.State.Loading && waited < 900) { yield return null; waited += Time.unscaledDeltaTime; }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "campus didn't load");
        Assert.IsNotNull(boot.Schedule, "no school day clock");
        Assert.AreEqual(CampusSeason.Default, boot.Season);

        // The game's night first: December, the clock pinned at Night: nothing of stage 38 changed.
        yield return Set(boot, Season.WinterDec, Slot.Night);
        var day = boot.Daylight;
        Assert.IsNotNull(day.Sky, "no day sky (ppadv159_schoolyard's dome)");
        Assert.IsNotNull(day.Trees, "no cherry trees (stage 33's blossom)");
        Assert.Greater(day.Relit.Count, 40, "stage 38's renderers to relight");
        Assert.Greater(day.Snow.Count, 5, "stage 38's snow");
        Assert.IsNotEmpty(day.NightSky, "stage 38's night sky");
        Assert.IsNotEmpty(day.Illumination, "stage 38's illumination strings (Densyoku_2512)");
        Assert.AreEqual((Mood.Night, Dressing.Winter), day.Look);
        Assert.IsFalse(day.Relit.Any(r => r.HasPropertyBlock() && r.name != "02_yagaistage"), "stage 38 relit at December's night (Hikari's venue has a block of its own)");

        var pic = new GameObject("Picture").AddComponent<Camera>();
        // (beside the test's main camera, not in the campus's scene, which goes each time the campus is laid again)
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pic.gameObject, cam.gameObject.scene);
        pic.nearClipPlane = 0.1f;
        pic.farClipPlane = 1500;
        pic.fieldOfView = 55;
        var means = new Dictionary<string, float>();
        var tops = new Dictionary<string, Color>();
        IEnumerator Pictures(string look)
        {
            yield return Frames(4);
            // (and her, from behind and a little above, where she stands)
            var her = boot.Player.transform;
            var views = Views.Append(("her", her.position - her.forward * 3.2f + Vector3.up * 1.9f, her.position + Vector3.up * 1.2f));
            foreach (var (name, at, target) in views)
            {
                pic.transform.position = at;
                pic.transform.LookAt(target);
                string file = $"unity_day_{look}_{name}";
                Shot(pic, file, 960, 540, image =>
                {
                    var (mean, top) = Measure(image);
                    means[file] = mean;
                    tops[file] = top;
                    Log($"{file}: mean {mean:F3}, sky {top}; ground {boot.Ground?.Key ?? "stage 38 alone"}");
                });
            }
        }
        yield return Pictures("dec_night");

        // December by day: the game's snow kept, the night's sky, lamps, clouds and illumination put away.
        yield return Set(boot, Season.WinterDec, Slot.Morning);
        day = boot.Daylight;
        Assert.AreEqual((Mood.Morning, Dressing.Winter), day.Look);
        Assert.IsTrue(day.Snow.Where(r => !(boot.Ground?.Hides(r) ?? false)).Any(r => r.enabled), "December's day keeps the snow");
        Assert.IsTrue(day.NightSky.All(r => !r.enabled || !r.gameObject.activeInHierarchy), "the night sky hidden by day");
        Assert.IsTrue(day.Illumination.All(r => !r.enabled || !r.gameObject.activeInHierarchy), "the illumination off by day");
        Assert.AreEqual(boot.Ground == null || !boot.Ground.DaySky, day.Sky.activeInHierarchy, "the yard's sky only where no story set brings its own");
        Assert.IsFalse(day.Trees.activeSelf, "no blossom in December");
        yield return Pictures("dec_morning");

        // April: the snow away, the blossom and petals out, through the day; the spring gate's own cherries on the gate road.
        yield return Set(boot, Season.Spring, Slot.Morning);
        day = boot.Daylight;
        Assert.AreEqual((Mood.Morning, Dressing.Spring), day.Look);
        Assert.IsTrue(day.Snow.All(r => !r.enabled), "April has no snow");
        Assert.IsTrue(day.Illumination.All(r => !r.enabled || !r.gameObject.activeInHierarchy), "December's illumination strings put away in April");
        Assert.IsTrue(day.Trees.activeSelf, "April's blossom");
        int plantedBesideTheSets = day.Planted;
        Log($"April by day: {day.Planted} cherry trees planted, the gate {boot.Ground?.GateId ?? "stage 38's"}");
        if (boot.Ground?.GateId == "ppadv164_schoolgate_spring") Assert.Less(day.Planted, 20, "the spring gate set's own cherries, not ours, on the gate road");
        yield return Pictures("apr_morning");
        yield return Set(boot, Season.Spring, Slot.Lunch);
        Assert.AreEqual((Mood.Day, Dressing.Spring), boot.Daylight.Look);
        yield return Pictures("apr_noon");
        yield return Set(boot, Season.Spring, Slot.AfterSchool);
        Assert.AreEqual((Mood.Dusk, Dressing.Spring), boot.Daylight.Look);
        yield return Pictures("apr_dusk");
        yield return Set(boot, Season.Spring, Slot.Night);
        day = boot.Daylight;
        Assert.AreEqual((Mood.Night, Dressing.Spring), day.Look);
        Assert.IsTrue(day.Snow.All(r => !r.enabled), "nor snow at night");
        if (boot.Ground != null) Assert.IsNull(boot.Ground.GateId, "stage 38's own gate at night (no night spring gate)");
        Assert.GreaterOrEqual(day.Planted, plantedBesideTheSets, "our cherries on stage 38's own gate road at night");
        Assert.IsTrue(day.Trees.activeSelf && day.Planted > 0, "April's night blossom");
        yield return Pictures("apr_night");
        yield return Set(boot, Season.EarlySummer, Slot.Lunch);
        day = boot.Daylight;
        Assert.AreEqual((Mood.Day, Dressing.Green), day.Look);
        Assert.IsFalse(day.Trees.activeSelf, "June has no blossom");
        yield return Pictures("jun_noon");

        foreach (var (name, _, _) in Views)
            Assert.Greater(means[$"unity_day_apr_noon_{name}"], means[$"unity_day_dec_night_{name}"] * 1.4f, $"noon is brighter than night ({name})");
        var sky = tops["unity_day_apr_noon_gate"];
        Assert.Greater(sky.b, sky.r + 0.05f, "noon's sky is blue over the gate road");

        // A show plays on the game's night (stage 38's renderers given back), and its end brings the day back.
        var nothing = new Nothing();
        var venue = boot.Performances.Venues.Add("nothing", CampusBootstrap.Campus, "Nowhere", _ => false, null, nothing);
        Assert.IsTrue(day.Relit.Any(r => r.HasPropertyBlock()), "June's noon relights stage 38");
        Assert.IsTrue(boot.Performances.Begin(venue, nothing, 0), "the empty show began");
        Assert.AreEqual(Mood.Night, nothing.seen, "the show began on the night");
        Assert.AreEqual((Mood.Night, Dressing.Winter), day.Look, "the game's own campus during a show");
        Assert.IsFalse(day.Relit.Any(r => r.HasPropertyBlock() && r.name != "02_yagaistage"), "every relit renderer given back for the show");
        Assert.IsFalse(day.Sky.activeSelf || day.Trees.activeSelf || (day.Falling && day.Falling.activeSelf), "the day's pieces put away for the show");
        yield return Frames(3);
        Assert.AreEqual((Mood.Night, Dressing.Winter), day.Look, "still the game's own while it plays");
        boot.Performances.Leave();
        Assert.AreEqual((Mood.Day, Dressing.Green), day.Look, "the day back as soon as the show's left");
        boot.Performances.Venues.Remove("nothing");

        // The clip: down the gate road through December's night and morning, April's morning, noon, dusk and night (the
        // reloads between them left out).
        yield return Set(boot, Season.WinterDec, Slot.Night);
        var clip = ClipRecorder.Begin("campus-day", pic, null, () => boot.Busy || boot.GroundStale);
        var looks = new (Season season, Slot slot)[]
        {
            (Season.WinterDec, Slot.Night), (Season.WinterDec, Slot.Morning), (Season.Spring, Slot.Morning),
            (Season.Spring, Slot.Lunch), (Season.Spring, Slot.AfterSchool), (Season.Spring, Slot.Night),
        };
        for (int i = 0; i < looks.Length; i++)
        {
            yield return Set(boot, looks[i].season, looks[i].slot);
            for (int f = 0; f < 75; f++)
            {
                float t = (i * 75 + f) / (looks.Length * 75f);
                pic.transform.position = Vector3.Lerp(new Vector3(-2, 1.6f, 58), new Vector3(1, 1.6f, 22), t);
                pic.transform.rotation = Quaternion.Euler(-6, 180 + Mathf.Sin(t * Mathf.PI * 2) * 14, 0);
                yield return null;
            }
        }
        clip.End();
        UnityEngine.Object.Destroy(pic.gameObject);
    }
}

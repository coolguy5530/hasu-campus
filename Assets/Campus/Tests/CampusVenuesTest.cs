using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HasuCampus;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

/// <summary>
/// The off-campus Fes×LIVE venues (M17e, #68) through the real walk, from the local live store and audio:
/// - `SevenConcertsFromTheirVenues`: from a spot on the campus, Places (P) opens on the campus's map with the six venues
///   in its list beside it, in date order; each loads the game's own stage scene (the dome without its post-show
///   dressing), she arrives behind the audience facing the stage, out of Start performance's reach, with a white "Back to
///   the campus" disc behind her; she walks the venue's floor (its own collision) into reach; each of the seven concerts
///   starts from the picker (the dome's two from its list), plays a few seconds on a fixed clock (the chip, the Arena
///   camera, the dome's and the beach's crowds shown in their own colours, the other four's scene figures standing as the
///   scene has them), and Leave gives the walk back in the venue; then back to the campus by the disc or by Places, to the
///   exact spot, facing, outfit and schedule slot she left. Pictures out/unity_venues_*.png (Places' map with a venue picked,
///   each venue where she arrives, each concert), clips `venues-montage` (the seven) and `venues-walk` (walking up
///   the dome's arena floor to the stage).
/// - `OneSongEachAtFixedTimes`: a song of each concert on a fixed clock: every performer's hips, head, elbows and wrists at
///   the song's five fixed times against the browser's LiveStage (out/live-reference, tools/live_reference.mjs: within
///   2 cm) and her arms' and legs' bones within 1° (11月度's and 1月度's costumes keep half of each limb's roll: posed
///   through their Avatars rebuilt to keep it, LivePerformer.TwistKept, and checked against the browser's solver with those
///   shares); the frame time with the play-off's eleven on stage.
/// - `AudioOnTheShowsClock`: a song of each concert as Unity decodes its own Ogg (tools/make_live_audio.py) against the show's
///   audio decoded by ffmpeg (within one motion frame), the session's clock on the audio's samples; a failure mid-song and
///   missing audio (refused), each giving back the walk in the venue; the disc back to the campus.
///   [CAMPUS_HUD_SHOTS=1] node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter "CampusVenuesTest" \
///     -testResults "$PWD/out/venues.xml" -logFile "$PWD/out/venues.log"
/// </summary>
public class CampusVenuesTest : CampusPlayModeTest
{
    sealed class Clock : IPerformanceTrack
    {
        public float seconds, length = 200;
        public Exception fail;
        public bool disposed;
        public (float position, float length) Read() => fail != null ? throw fail : (seconds, length);
        public void Dispose() => disposed = true;
    }

    /// <summary>The song each concert plays here (its timeline: every performer on stage at its fixed times).</summary>
    static readonly Dictionary<string, string> Picked = new Dictionary<string, string>
    {
        ["fes-20231129"] = "3d_timeline_3031016211",   // On your mark
        ["fes-20240131"] = "3d_timeline_0031806231",   // Yup! Yup! Yup!
        ["fes-20240429"] = "3d_timeline_3041019041",   // On your mark (104th Ver.)
        ["fes-20240731"] = "3d_timeline_0041053021",   // Nonfiction Hero Show (104th Ver.)
        ["fes-20250126"] = "3d_timeline_0031672301",   // Edelied (the play-off's eleven)
        ["fes-20250126-2"] = "3d_timeline_0031659301", // KEY of Like!
        ["fes-20250829"] = "3d_timeline_2031058361",   // Natsumeki Pain (105th Ver.)
    };
    const string PlayOff = "fes-20250126";

    /// <summary>The six, and each concert with its venue, in date order.</summary>
    static IEnumerable<(HallConcerts venue, string live)> Concerts => HallConcerts.Venues.SelectMany(v => v.Lives.Select(l => (v, l)));

    static JObject Reference(string live)
    {
        var file = Path.Combine(BundleStore.OutDir, "live-reference", live + ".json");
        if (!File.Exists(file)) Assert.Inconclusive($"No reference at {file}: run node --experimental-transform-types tools/live_reference.mjs {live}");
        return JObject.Parse(File.ReadAllText(file));
    }

    static IEnumerator Boot(Action<CampusBootstrap> done)
    {
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        CampusBootstrap.VirtualStick = Vector2.zero;
        for (float t0 = Time.realtimeSinceStartup; boot.state == CampusBootstrap.State.Loading && Time.realtimeSinceStartup - t0 < 900;) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state);
        done(boot);
    }

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    static IEnumerator Key(CampusBootstrap boot, KeyCode key)
    {
        boot.KeyDown = k => k == key;
        yield return null;
        boot.KeyDown = _ => false;
    }

    static IEnumerator Settle(CampusBootstrap boot, string place)
    {
        for (int i = 0; i < 9000 && (boot.Busy || boot.Place != place); i++) yield return null;
        Assert.AreEqual(place, boot.Place);
        Assert.IsFalse(boot.Busy);
    }

    static PerformanceVenues.Venue VenueOf(CampusBootstrap boot, HallConcerts venue) =>
        boot.Performances.Venues.All.FirstOrDefault(v => v.Id == venue.VenueId && v.Place == boot.Place);

    /// <summary>Into a venue straight (GoTo), its venue there or inconclusive without the local data.</summary>
    static IEnumerator Into(CampusBootstrap boot, HallConcerts venue)
    {
        yield return boot.GoTo(venue.Place);
        yield return Settle(boot, venue.Place);
        if (VenueOf(boot, venue) == null) Assert.Inconclusive($"No concerts at {venue.VenueName}: the local live store, its stage cameras or its manifest is missing");
    }

    /// <summary>Just inside the back of the venue's reach, on its centre line: the floor there.</summary>
    static Vector3 InReach(CampusBootstrap boot, LiveShow show)
    {
        var r = show.ReachArea;
        var top = new Vector3(r.center.x, show.ReachY + 2, r.yMax - 1);
        // (the highest floor under it, not her own capsule if she stands there already)
        var hits = Physics.RaycastAll(top, Vector3.down, 4, ~0, QueryTriggerInteraction.Ignore)
            .Where(h => !h.collider.transform.IsChildOf(boot.Player.transform)).OrderBy(h => h.distance).ToList();
        Assert.IsNotEmpty(hits, $"the floor at {top}");
        return hits[0].point;
    }

    /// <summary>E at the venue, the concert from its list where it has two, then the song.</summary>
    static IEnumerator Pick(CampusBootstrap boot, HallConcerts venue, int show, int song, int songs)
    {
        yield return Key(boot, KeyCode.E);
        Assert.IsTrue(boot.Menu.Open, $"{venue.VenueName}: the picker");
        if (venue.Lives.Length > 1)
        {
            Assert.AreEqual(venue.VenueName, boot.Menu.Heading);
            Assert.AreEqual(venue.Lives.Length, boot.Menu.Count, "its concerts");
            yield return Frames(10);
            boot.Menu.Pick(show);
        }
        Assert.IsTrue(boot.Menu.Open, "its songs");
        Assert.AreEqual(songs, boot.Menu.Count, "its songs only (D12)");
        yield return Frames(10);
        boot.Menu.Pick(song);
    }

    static (int show, int song, LiveShow listed) Find(CampusBootstrap boot, HallConcerts venue, string live)
    {
        var listed = VenueOf(boot, venue).Shows.Cast<LiveShow>().ToList();
        int showIndex = listed.FindIndex(s => s.LiveId == live);
        Assert.GreaterOrEqual(showIndex, 0, $"{live} listed");
        int songIndex = listed[showIndex].Songs.ToList().FindIndex(s => s.Segment.timeline == Picked[live]);
        Assert.GreaterOrEqual(songIndex, 0, $"{live}: {Picked[live]} in its songs");
        return (showIndex, songIndex, listed[showIndex]);
    }

    static IEnumerator WaitPrepared(LiveShow show, string what)
    {
        for (float waited = 0; show.Preparing && waited < 300; waited += Time.unscaledDeltaTime) yield return null;
        Assert.IsFalse(show.Preparing, $"{what}: the performers loaded");
    }

    /// <summary>A picture checked for the error shader and an empty frame, its failure kept for the end (the rest goes on).</summary>
    static void Picture(Camera cam, string name, RenderTexture ui, List<string> errors)
    {
        CampusPictures.Shot(cam, name, 1280, 720, ui, t =>
        {
            try { CampusHallConcertTest.CheckPicture(t, name); }
            catch (AssertionException e) { errors.Add(e.Message); }
        });
    }

    /// <summary>Places (P): the campus's map, the venues in its list beside it, then a venue from it.</summary>
    static IEnumerator ByPlaces(CampusBootstrap boot, HallConcerts venue, Camera cam = null, RenderTexture ui = null)
    {
        yield return Key(boot, KeyCode.P);
        var atlas = boot.Menu.Atlas;
        Assert.IsTrue(atlas.Open, "P: Places' map");
        Assert.AreEqual(CampusBootstrap.Campus, atlas.SheetId, "the campus's map");
        var venues = HallConcerts.Venues.Select(v => CampusPlaces.Of(v.Place).en).ToList();
        CollectionAssert.AreEqual(venues, atlas.Labels.Where(venues.Contains), "the six venues in its list, in date order");
        var name = CampusPlaces.Of(venue.Place).en;
        // (the venue picked, its card beside the map, for the picture)
        atlas.Select(name);
        if (ui) yield return CampusPictures.ShotOverFrames(cam, "unity_venues_places_map", 1280, 720, 3, ui);
        yield return Frames(5);
        Assert.IsTrue(atlas.Pick(name), $"{name} in Places");
        yield return Settle(boot, venue.Place);
    }

    [UnityTest, Timeout(5400000)]
    public IEnumerator SevenConcertsFromTheirVenues()
    {
        LogAssert.ignoreFailingMessages = true; // Missing scripts in the game bundles.
        Time.captureFramerate = 30;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        CampusBootstrap boot = null;
        yield return Boot(b => boot = b);
        var ui = CampusPictures.HudShots ? new RenderTexture(1280, 720, 24) : null;
        if (ui) boot.Hud.Panel.targetTexture = ui;
        var clock = new Clock();
        LiveShow.ClockForChecks = (c, s) =>
        {
            clock.length = s.Length;
            clock.seconds = 0;
            clock.disposed = false;
            return clock;
        };
        var pictures = new List<string>();
        var summary = new List<string>();
        LiveShow current = null;
        try
        {
            // A spot on the campus that isn't where she starts: a few steps up the road.
            boot.Follow.yaw = 180;
            CampusBootstrap.VirtualStick = new Vector2(0.3f, 1);
            yield return Frames(45);
            CampusBootstrap.VirtualStick = Vector2.zero;
            yield return Frames(30);
            var campusAt = boot.Player.transform.position;
            float campusYaw = boot.Player.transform.eulerAngles.y;
            string outfit = boot.playerCostume;
            var slot = boot.Schedule?.Slot;
            Assert.Greater(Vector3.Distance(campusAt, boot.start), 0.5f, "she walked off her start");

            void CheckCampusBack(string when)
            {
                Assert.AreEqual(CampusBootstrap.Campus, boot.Place, when);
                Assert.Less(Vector3.Distance(campusAt, boot.Player.transform.position), 0.05f, $"{when}: the spot she left the campus from");
                Assert.AreEqual(campusYaw, boot.Player.transform.eulerAngles.y, 1f, $"{when}: her facing");
                Assert.AreEqual(outfit, boot.playerCostume, $"{when}: her outfit");
                if (slot != null) Assert.AreEqual(slot, boot.Schedule.Slot, $"{when}: the schedule");
                Assert.IsFalse(boot.Player.held, when);
                Assert.IsNotNull(boot.Buds, $"{when}: The Buds' stage registered again");
            }

            var montage = ClipRecorder.Begin("venues-montage", cam, ui, () => boot.Busy && !boot.Performing || current != null && current.Preparing);
            bool first = true;
            int back = 0;
            foreach (var venue in HallConcerts.Venues)
            {
                var def = CampusPlaces.Of(venue.Place);
                Assert.IsNotNull(def, venue.VenueName);
                Assert.IsTrue(def.isVenue);
                if (first) yield return ByPlaces(boot, venue, cam, ui);
                else yield return ByPlaces(boot, venue);
                first = false;
                Assert.AreEqual(venue.Place, boot.LogicalPlace);
                var registered = VenueOf(boot, venue);
                if (registered == null) Assert.Inconclusive($"No concerts at {venue.VenueName}: the local live store, its stage cameras or its manifest is missing");
                var shows = registered.Shows.Cast<LiveShow>().ToList();
                CollectionAssert.AreEqual(venue.Lives, shows.Select(s => s.LiveId), $"{venue.VenueName}: its concerts");
                Assert.IsTrue(shows.All(s => s.Stage == venue.Place), $"{venue.VenueName}: each on the stage it was held on");
                Assert.IsTrue(shows.All(s => s.HasCrowd == venue.HasCrowd), $"{venue.VenueName}: the crowd where the data has one");
                Assert.IsTrue(shows.All(s => s.Songs.All(x => x.Note == venue.Note)), $"{venue.VenueName}: the chip on every song");
                Assert.IsTrue(shows.All(s => s.Songs.All(x => !x.Recording.GapDuring(x.Start, x.End))), $"{venue.VenueName}: no song in a gap");
                if (venue == HallConcerts.Dome)
                {
                    var after = boot.PlaceScene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                        .FirstOrDefault(t => t.name == "Sc_bg030_AkibaDome_AfterMC");
                    Assert.IsNotNull(after, "the dome's post-show dressing is in the scene");
                    Assert.IsFalse(after.gameObject.activeInHierarchy, "and hidden: the songs show the show set");
                }

                // The crowd: the dome's and the beach's from their layouts, hidden while she walks; none elsewhere.
                if (venue.HasCrowd)
                {
                    Assert.IsNotNull(boot.Crowd, $"{venue.VenueName}: its crowd");
                    Assert.AreEqual("3d_stage_" + venue.Place, boot.Crowd.Stage);
                    Assert.IsTrue(boot.Crowd.Available, $"{venue.VenueName}: its layout and rigs");
                    Assert.AreEqual(7, boot.Crowd.BaseCount, $"{venue.VenueName}: its seven base rigs, found in the scene");
                    Assert.IsFalse(boot.Crowd.Visible, "hidden while she walks");
                    Debug.Log($"CAMPUS venues crowd {venue.Place}: {boot.Crowd.SeatCount} seats, {boot.Crowd.BaseCount} rigs, areas {string.Join(",", boot.Crowd.AreaIds)}");
                }
                else Assert.IsNull(boot.Crowd, $"{venue.VenueName}: no crowd layout, no crowd driven");

                // Where she arrives: behind the audience, on the floor, facing the stage, out of reach, the disc behind her.
                var arrived = boot.Player.transform.position;
                Assert.Less(Vector2.Distance(new Vector2(arrived.x, arrived.z), new Vector2(def.spawn.x, def.spawn.z)), 0.3f, $"{venue.VenueName}: where she arrives");
                Assert.AreEqual(def.spawn.y, arrived.y, 0.3f, $"{venue.VenueName}: on its floor");
                Assert.AreEqual(180, boot.Player.transform.eulerAngles.y, 1f, $"{venue.VenueName}: facing the stage");
                Assert.IsFalse(registered.InReach(arrived), $"{venue.VenueName}: out of Start performance's reach where she arrives");
                Assert.AreEqual(1, boot.ActiveDoors.Count, $"{venue.VenueName}: one way out");
                var disc = boot.ActiveDoors[0];
                Assert.AreEqual(CampusBootstrap.Campus, disc.door.destination);
                Assert.Greater(disc.door.Distance(arrived), CampusHallway.Door.Reach, $"{venue.VenueName}: the disc a few steps from where she arrives");
                Assert.IsFalse(registered.InReach(disc.door.at), $"{venue.VenueName}: the disc out of the venue's reach");
                Assert.IsNull(boot.Hud.PromptText, $"{venue.VenueName}: nothing to do where she arrives");
                yield return Frames(20);
                Picture(cam, $"unity_venues_{venue.Place}_arrive", ui, pictures);

                // She walks the venue's floor (its own collision) up to the audience before the stage.
                var walk = venue == HallConcerts.Dome ? ClipRecorder.Begin("venues-walk", cam, ui) : null;
                float lowest = float.MaxValue, highest = float.MinValue;
                CampusBootstrap.VirtualStick = new Vector2(0, 1);
                int steps = 0;
                for (; steps < 600 && boot.Performances.VenueHere == null; steps++)
                {
                    yield return null;
                    lowest = Mathf.Min(lowest, boot.Player.transform.position.y);
                    highest = Mathf.Max(highest, boot.Player.transform.position.y);
                }
                // (the dome's arena is long: on towards the stage for the clip)
                for (int i = 0; walk != null && i < 150; i++) yield return null;
                CampusBootstrap.VirtualStick = Vector2.zero;
                yield return Frames(20);
                walk?.End();
                var stand = boot.Player.transform.position;
                Assert.AreEqual(registered.Id, boot.Performances.VenueHere?.Id, $"{venue.VenueName}: in reach after walking ({steps} frames, at {stand})");
                Assert.Greater(Vector3.Distance(arrived, stand), 0.3f, $"{venue.VenueName}: she walked");
                Assert.Less(highest - lowest, 0.5f, $"{venue.VenueName}: on the floor all the way ({lowest:F2} to {highest:F2})");
                Assert.AreEqual("Start performance", boot.Hud.PromptText);
                Debug.Log($"CAMPUS venues walk {venue.Place}: from {arrived:F2} to {stand:F2} in {steps} frames, floor {lowest:F2} to {highest:F2}");
                Picture(cam, $"unity_venues_{venue.Place}_walk", ui, pictures);
                var at = boot.Player.transform.position;
                float yaw = boot.Player.transform.eulerAngles.y;
                float lens = cam.fieldOfView;

                foreach (var live in venue.Lives)
                {
                    var (showIndex, songIndex, listed) = Find(boot, venue, live);
                    yield return Frames(15);
                    yield return Pick(boot, venue, showIndex, songIndex, listed.Songs.Count);
                    for (int i = 0; i < 9000 && !boot.Performing; i++) yield return null;
                    Assert.IsTrue(boot.Performing, $"{live}: started");
                    // (walking in the crowd from the start, the user, 2026-12-29: the show's cameras checked from its view)
                    Assert.IsTrue(boot.Performances.Walking, $"{live}: walking from the start");
                    Assert.IsTrue(boot.Performances.SetWalking(false));
                    Assert.AreEqual(venue.Place, boot.Place, $"{live}: at its venue");
                    var show = current = boot.Concert(live);
                    Assert.AreSame(show, boot.Performances.Show);
                    var song = show.Songs[songIndex];
                    Assert.Less(Vector3.Distance(at, boot.Player.transform.position), 0.1f, $"{live}: she stands where she stood");
                    Assert.IsFalse(boot.Player.GetComponentsInChildren<Renderer>().Any(r => r.forceRenderingOff), $"{live}: she watches as herself");
                    yield return WaitPrepared(show, live);
                    yield return Frames(2);
                    Assert.AreEqual(song.Title, boot.Hud.ConcertTitle);
                    Assert.AreEqual(venue.Note, boot.Hud.ConcertNote, $"{live}: the chip");
                    Assert.IsNull(show.SongLighting, $"{live}: the venue's own materials");
                    Assert.AreEqual("Arena", boot.Hud.ConcertView, $"{live}: the game's fixed cameras");
                    Assert.Less(Vector3.Distance(cam.transform.position, show.Cameras[0].position), 1e-3f, $"{live}: the Arena camera");
                    Assert.AreEqual(venue.HasCrowd ? "Walk in the crowd" : "Walk in the audience", boot.Hud.ConcertWalk);
                    Assert.IsTrue(boot.ActiveDoors.All(d => !d.marker.activeSelf), $"{live}: the disc out of sight");
                    if (venue.HasCrowd)
                        Assert.IsTrue(boot.Crowd.PerformanceActive && boot.Crowd.Visible, $"{live}: the crowd shows");

                    // A few seconds a minute in: the performers, the crowd in its own colours, the operator's reactions.
                    int triggers = show.Audience?.TriggersFired ?? 0;
                    var colours = new HashSet<int>();
                    for (int i = 0; i < 120; i++)
                    {
                        clock.seconds = 60 + i / 30f;
                        yield return null;
                        if (show.Audience != null) colours.Add(show.Audience.PenlightColorCount);
                        if (i == 60) Picture(cam, $"unity_venues_{live}", ui, pictures);
                    }
                    var shown = show.Performers.Where(p => p.Shown).ToList();
                    Assert.AreEqual(song.Performers.Length, show.Performers.Select(p => p.Cid).Distinct().Count(), $"{live}: its performers loaded");
                    Assert.Greater(shown.Count, 0, $"{live}: someone on stage");
                    if (venue.HasCrowd)
                    {
                        Assert.IsNotNull(show.Audience, $"{live}: its audience data read");
                        Assert.AreEqual(0, show.Audience.Timelines, $"{live}: no crowd tracks of its own");
                        Assert.AreEqual(0, colours.Max(), $"{live}: the crowd's own penlight colours (the derived ones left out)");
                    }
                    else Assert.IsNull(show.Audience, $"{live}: no crowd");
                    Debug.Log($"CAMPUS venues {live} {song.Title}: {shown.Count} of {song.Performers.Length} on stage" +
                              (venue.HasCrowd ? $"; crowd drew {boot.Crowd.DrawnLod0} near, {boot.Crowd.DrawnLod1} cards, {boot.Crowd.DrawnPenlights} penlights, {show.Audience.TriggersFired - triggers} reactions" : ""));
                    summary.Add($"{live} ({venue.Place}) {song.Title}: {shown.Count} performers");

                    // The Stand camera, and for the first concert walking in the audience and back.
                    for (int v = 0; v < 4 && boot.Performances.ViewName != "Stand"; v++) yield return Key(boot, KeyCode.V);
                    for (int i = 0; i < 30; i++) { clock.seconds = 64 + i / 30f; yield return null; }
                    Assert.AreEqual("Stand", boot.Performances.ViewName, $"{live}: the Stand camera");
                    if (venue.HasCrowd)
                        Debug.Log($"CAMPUS venues {live} from the Stand camera: the crowd drew {boot.Crowd.DrawnLod0} near, {boot.Crowd.DrawnLod1} cards, {boot.Crowd.DrawnPenlights} penlights");
                    if (live == Concerts.First().live)
                    {
                        Picture(cam, $"unity_venues_{venue.Place}_stand", ui, pictures);
                        yield return Key(boot, KeyCode.G);
                        Assert.IsTrue(boot.Performances.Walking);
                        for (int i = 0; i < 45; i++) { clock.seconds = 65 + i / 30f; yield return null; }
                        Picture(cam, $"unity_venues_{venue.Place}_in_the_audience", ui, pictures);
                        Assert.AreEqual("Back to the view", boot.Hud.ConcertWalk);
                        yield return Key(boot, KeyCode.G);
                        Assert.IsFalse(boot.Performances.Walking);
                    }

                    // Leave (Esc for the first, the bar's button for the others): the walk back, in the venue.
                    if (live == Concerts.First().live)
                    {
                        // (Esc asks first, Enter leaves)
                        yield return Key(boot, KeyCode.Escape);
                        Assert.IsTrue(boot.Performances.ConfirmingLeave, $"{live}: Esc asks");
                        yield return Key(boot, KeyCode.Return);
                    }
                    else boot.Performances.Leave();
                    Assert.IsTrue(clock.disposed, $"{live}: the clock closed");
                    current = null;
                    yield return Settle(boot, venue.Place);
                    yield return Frames(20);
                    Assert.IsFalse(boot.Performing);
                    Assert.Less(Vector3.Distance(at, boot.Player.transform.position), 0.1f, $"after {live}: her spot");
                    Assert.AreEqual(yaw, boot.Player.transform.eulerAngles.y, 1f, $"after {live}: her facing");
                    Assert.AreEqual(outfit, boot.playerCostume, $"after {live}: her outfit");
                    Assert.AreEqual(lens, cam.fieldOfView, 0.01f, $"after {live}: the lens");
                    Assert.IsTrue(boot.Follow.enabled && !boot.Player.held, $"after {live}: the walk");
                    Assert.IsTrue(boot.ActiveDoors.All(d => d.marker.activeSelf), $"after {live}: the disc back");
                    Assert.AreEqual(registered.Id, boot.Performances.VenueHere?.Id, $"after {live}: in reach again");
                    if (venue.HasCrowd) Assert.IsFalse(boot.Crowd.Visible, $"after {live}: the crowd hidden again");
                    Assert.AreEqual(0, show ? show.Performers.Count() : 0, $"{live}: the performers unloaded");
                }

                // Back to the campus: by the disc (every other venue) or by Places' Campus, to the spot she left.
                if (back++ % 2 == 0)
                {
                    // (a step before it, towards the stage: out of the venue's reach still)
                    boot.Player.PlaceAt(disc.door.at + Vector3.back * 0.4f, boot.Player.transform.eulerAngles.y);
                    yield return Frames(10);
                    Assert.AreEqual("Back to the campus", boot.Hud.PromptText, $"{venue.VenueName}: by the disc");
                    yield return Key(boot, KeyCode.E);
                }
                else
                {
                    yield return Key(boot, KeyCode.P);
                    Assert.IsTrue(boot.Menu.Atlas.Open);
                    Assert.IsTrue(boot.Menu.Atlas.Pick("Campus"), "the way back to the campus in Places");
                }
                yield return Settle(boot, CampusBootstrap.Campus);
                yield return Frames(10);
                CheckCampusBack($"back from {venue.VenueName}");
            }
            montage.End();
            foreach (var line in summary) Debug.Log("CAMPUS venues " + line);
            Assert.IsEmpty(pictures, $"pictures ({pictures.Count}): {string.Join("; ", pictures.Take(5))}");
        }
        finally
        {
            LiveShow.ClockForChecks = null;
            CampusBootstrap.VirtualStick = Vector2.zero;
            if (ui)
            {
                boot.Hud.Panel.targetTexture = null;
                ui.Release();
                Object.Destroy(ui);
            }
        }
    }

    static Vector3 V(JToken a) => new Vector3((float)a[0], (float)a[1], (float)a[2]);
    static Quaternion Q(JToken a) => new Quaternion((float)a[0], (float)a[1], (float)a[2], (float)a[3]);

    static readonly HumanBodyBones[] Joints = { HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand };
    static readonly HumanBodyBones[] Turned =
    {
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg,
    };

    [UnityTest, Timeout(5400000)]
    public IEnumerator OneSongEachAtFixedTimes()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        var refs = Concerts.ToDictionary(c => c.live, c => Reference(c.live));
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        CampusBootstrap boot = null;
        yield return Boot(b => boot = b);
        var clock = new Clock();
        LiveShow.ClockForChecks = (c, s) =>
        {
            clock.length = s.Length;
            clock.seconds = 0;
            clock.disposed = false;
            return clock;
        };
        var errors = new List<string>();
        var summary = new List<string>();
        try
        {
            foreach (var venue in HallConcerts.Venues)
            {
                yield return Into(boot, venue);
                foreach (var live in venue.Lives)
                {
                    var reference = refs[live];
                    Assert.AreEqual(Picked[live], (string)reference["song"]["timeline"], $"{live}: the reference's song");
                    var (showIndex, songIndex, listed) = Find(boot, venue, live);
                    boot.Player.PlaceAt(InReach(boot, listed), 180);
                    yield return Frames(10);
                    Assert.IsNotNull(boot.Performances.VenueHere, $"{live}: in reach");
                    yield return Pick(boot, venue, showIndex, songIndex, listed.Songs.Count);
                    for (int i = 0; i < 9000 && !boot.Performing; i++) yield return null;
                    Assert.IsTrue(boot.Performing, $"{live}: started");
                    Assert.IsTrue(boot.Performances.SetWalking(false), $"{live}: the show's view");
                    var show = boot.Concert(live);
                    var song = show.Songs[songIndex];
                    yield return WaitPrepared(show, live);
                    yield return Frames(2);
                    foreach (var p in show.Performers)
                    {
                        Assert.AreEqual(show.Recording.TwistDistribution, p.PoseAvatar == p.Body.avatar, $"{p.Model.name}: its own Avatar only where twist is distributed");
                        Assert.IsTrue(p.PoseAvatar.isHuman);
                    }

                    // The five fixed times against the browser's: hips, head, elbows and wrists, and the limbs' turn.
                    float worst = 0, worstTurn = 0, twistedTurn = 0;
                    int checkedPoses = 0;
                    foreach (var t in reference["fixed"].Select(x => (float)x))
                    {
                        clock.seconds = t - song.Start;
                        yield return null;
                        Assert.AreEqual(t, show.ShowTime, 1e-3f);
                        foreach (var m in ((JObject)reference["members"]).Properties())
                        {
                            var pose = m.Value["poses"].First(p => Mathf.Abs((float)p["t"] - t) < 1e-3f);
                            var performer = show.PerformerOf(int.Parse(m.Name));
                            Assert.IsNotNull(performer, $"{live}: {m.Value["name"]} loaded");
                            Assert.AreEqual((bool)pose["visible"], performer.Shown, $"{live}: {m.Value["name"]} on stage at {t:F2}");
                            if (!(bool)pose["visible"]) continue;
                            checkedPoses++;
                            float dh = Vector3.Distance(V(pose["hips"]), performer.Bone(HumanBodyBones.Hips));
                            float dd = Vector3.Distance(V(pose["head"]), performer.Bone(HumanBodyBones.Head));
                            float dj = Joints.Max(b => Vector3.Distance(V(pose["limbs"][b.ToString()]["pos"]), performer.Bone(b)));
                            float turn = Turned.Max(b => Quaternion.Angle(Q(pose["limbs"][b.ToString()]["rot"]), performer.Body.GetBoneTransform(b).rotation));
                            float twisted = pose["twisted"] == null ? 0 :
                                Turned.Max(b => Quaternion.Angle(Q(pose["twisted"][b.ToString()]["rot"]), performer.Body.GetBoneTransform(b).rotation));
                            worst = Mathf.Max(worst, dh, dd, dj);
                            worstTurn = Mathf.Max(worstTurn, turn);
                            twistedTurn = Mathf.Max(twistedTurn, twisted);
                            Debug.Log($"CAMPUS venues pose {live} {m.Value["name"]} at {t:F3}: hips {dh * 100:F2} cm, head {dd * 100:F2} cm, elbows and wrists {dj * 100:F2} cm, " +
                                      $"limbs turned {turn:F2}° from the browser's" + (pose["twisted"] != null ? $" ({twisted:F1}° from Unity's twist distribution of the same muscles)" : ""));
                            if (dh > 0.02f || dd > 0.02f || dj > 0.02f) errors.Add($"{live} {m.Value["name"]} {t:F2}: hips {dh * 100:F2}, head {dd * 100:F2}, joints {dj * 100:F2} cm");
                            if (turn > 1) errors.Add($"{live} {m.Value["name"]} {t:F2}: limbs {turn:F2}° from the browser's");
                        }
                    }
                    Assert.AreEqual(reference["members"].Count(), show.Performers.Select(p => p.Cid).Distinct().Count(), $"{live}: everyone the browser has on stage");
                    Assert.Greater(checkedPoses, 0, $"{live}: poses checked");

                    // The 2023 recordings (11月度, 1月度): how far Unity's own twist distribution would have put the limbs, and the
                    // Avatar rebuild taking the twist shares as Unity's distribution does: one performer's last pose through her
                    // Avatar rebuilt as it is (as her own), and keeping half of each limb's roll (as the browser's solver with
                    // those shares), as CampusHallConcertTest checks the 1st hall's
                    string twist = "";
                    if (!show.Recording.TwistDistribution)
                    {
                        var m = ((JObject)reference["members"]).Properties().First(x => x.Value["poses"].Last()["half"] != null);
                        var pose = m.Value["poses"].Last();
                        var p = show.PerformerOf(int.Parse(m.Name));
                        var hp = p.Pose;
                        var asIs = LivePerformer.TwistKept(p.Body, null);
                        var halfAvatar = LivePerformer.TwistKept(p.Body, 0.5f);
                        float Through(Avatar a, Func<HumanBodyBones, float> off)
                        {
                            var h = new HumanPoseHandler(a, p.Body.transform);
                            var copy = hp;
                            h.SetHumanPose(ref copy);
                            h.Dispose();
                            return Turned.Max(off);
                        }
                        var own = Turned.ToDictionary(b => b, b => Quaternion.identity);
                        Through(p.Body.avatar, b => { own[b] = p.Body.GetBoneTransform(b).rotation; return 0; });
                        float rebuilt = Through(asIs, b => Quaternion.Angle(own[b], p.Body.GetBoneTransform(b).rotation));
                        float half = Through(halfAvatar, b => Quaternion.Angle(Q(pose["half"][b.ToString()]["rot"]), p.Body.GetBoneTransform(b).rotation));
                        float halfFromKept = Turned.Max(b => Quaternion.Angle(Q(pose["half"][b.ToString()]["rot"]), Q(pose["limbs"][b.ToString()]["rot"])));
                        Object.Destroy(asIs);
                        Object.Destroy(halfAvatar);
                        Debug.Log($"CAMPUS venues twist shares {live} {m.Value["name"]}: her Avatar rebuilt as it is within {rebuilt:F3}° of her own; " +
                                  $"keeping half of each limb's roll, within {half:F3}° of the browser's (which turns her limbs up to {halfFromKept:F1}° from the recording's)");
                        if (rebuilt > 0.01f) errors.Add($"{live}: the rebuilt Avatar {rebuilt:F3}° from her own");
                        if (half > 1) errors.Add($"{live}: half-twist {half:F2}° from the browser's");
                        twist = $" (Unity's twist distribution would be off by up to {twistedTurn:F1}°; half shares {halfFromKept:F1}°, matched within {half:F2}°)";
                    }

                    // The frame time with the play-off's eleven on stage (the performers and the dome's crowd).
                    string frame = "";
                    if (live == PlayOff)
                    {
                        var times = new List<float>();
                        float last = Time.realtimeSinceStartup;
                        for (int i = 0; i < 150; i++)
                        {
                            clock.seconds = 40 + i / 30f;
                            yield return null;
                            float now = Time.realtimeSinceStartup;
                            if (i >= 30) times.Add((now - last) * 1000);
                            last = now;
                        }
                        times.Sort();
                        float mean = times.Average(), p95 = times[(int)(times.Count * 0.95f)];
                        int onStage = show.Performers.Count(p => p.Shown);
                        Assert.AreEqual(11, onStage, "the play-off's eleven on stage");
                        frame = $"; frame {mean:F1} ms mean, {p95:F1} ms p95 with {onStage} on stage and the crowd ({boot.Crowd.DrawnLod0} near, {boot.Crowd.DrawnLod1} cards)";
                        Debug.Log($"CAMPUS venues frame time {live}{frame}");
                    }
                    summary.Add($"{live} {song.Title}: {checkedPoses} poses, worst {worst * 100:F2} cm, limbs within {worstTurn:F2}°{twist}{frame}");

                    boot.Performances.Leave();
                    yield return Settle(boot, venue.Place);
                    yield return Frames(5);
                }
            }
            foreach (var line in summary) Debug.Log("CAMPUS venues " + line);
            Assert.IsEmpty(errors, $"against the browser's ({errors.Count}): {string.Join("; ", errors.Take(10))}");
        }
        finally
        {
            LiveShow.ClockForChecks = null;
        }
    }

    [UnityTest, Timeout(3600000)]
    public IEnumerator AudioOnTheShowsClock()
    {
        LogAssert.ignoreFailingMessages = true;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        CampusBootstrap boot = null;
        yield return Boot(b => boot = b);
        var campusAt = boot.Player.transform.position;
        string emptyAudio = Path.Combine(BundleStore.OutDir, "venues-no-audio");
        try
        {
            Vector3 at = default;
            foreach (var venue in HallConcerts.Venues)
            {
                yield return Into(boot, venue);
                foreach (var live in venue.Lives)
                {
                    var (showIndex, songIndex, listed) = Find(boot, venue, live);
                    var listedSong = listed.Songs[songIndex];
                    if (!File.Exists(listedSong.AudioPath)) Assert.Inconclusive($"No {listedSong.AudioPath}: run uv run --with numpy python -I tools/make_live_audio.py {live}");
                    boot.Player.PlaceAt(InReach(boot, listed), 180);
                    yield return Frames(10);
                    at = boot.Player.transform.position;
                    yield return Pick(boot, venue, showIndex, songIndex, listed.Songs.Count);
                    for (int i = 0; i < 9000 && !boot.Performing; i++) yield return null;
                    Assert.IsTrue(boot.Performing, $"{live}: started");
                    Debug.Log($"CAMPUS venues audio {live}: placed at {at:F3}, stood at {boot.Player.transform.position:F3} as it started");
                    at = boot.Player.transform.position; // (where she stood as it started: the walk comes back there)
                    var show = boot.Concert(live);
                    var song = show.Songs[songIndex];
                    AudioSource source = null;
                    for (float waited = 0; (source == null || !source.isPlaying || show.Preparing) && waited < 300; waited += Time.unscaledDeltaTime)
                    {
                        yield return null;
                        if (!source) source = cam.GetComponent<AudioSource>(); // (a missing component is Unity's fake null)
                    }
                    Assert.IsNotNull(source, $"{live}: the song's audio");
                    source.mute = true;
                    Assert.AreEqual(48000, source.clip.frequency);
                    Assert.AreEqual(song.Length, source.clip.length, 0.05f, $"{live}: the cut is the song's length");
                    var refFile = Path.ChangeExtension(song.AudioPath, ".ref.f32");
                    Assert.IsTrue(File.Exists(refFile), $"{live}: {refFile}");
                    float ms = CampusHallConcertTest.DecodeLag(source.clip, refFile);
                    Debug.Log($"CAMPUS venues audio {live} {song.Title}: Unity's decode lags the show's audio by {ms:F2} ms");
                    Assert.Less(Mathf.Abs(ms), 1000f / 15, $"{live}: the audio within one motion frame of the show's clock");
                    for (int i = 0; i < 60; i++)
                    {
                        yield return null;
                        if (i < 20) continue;
                        Assert.AreEqual((float)source.timeSamples / source.clip.frequency, boot.Performances.Seconds, 1 / 15f, $"{live}: the clock on the audio");
                        Assert.AreEqual(song.Start + boot.Performances.Seconds, show.ShowTime, 1e-3f, $"{live}: the motion on the clock");
                    }
                    boot.Performances.Leave();
                    yield return Settle(boot, venue.Place);
                    yield return Frames(5);
                    Assert.IsNull(cam.GetComponent<AudioSource>(), $"{live}: the audio gone");
                    Assert.Less(Vector3.Distance(at, boot.Player.transform.position), 0.1f, $"{live}: her spot ({at:F3} then {boot.Player.transform.position:F3})");
                }
            }

            // At the beach (the last venue): a failure mid-song gives the walk back, with the error.
            var beach = HallConcerts.Beach;
            var clock = new Clock();
            LiveShow.ClockForChecks = (c, s) => clock;
            var (bShow, bSong, bListed) = Find(boot, beach, beach.Lives[0]);
            yield return Pick(boot, beach, bShow, bSong, bListed.Songs.Count);
            for (int i = 0; i < 9000 && !boot.Performing; i++) yield return null;
            at = boot.Player.transform.position;
            var summer = boot.Concert(beach.Lives[0]);
            yield return WaitPrepared(summer, beach.Lives[0]);
            clock.seconds = 5;
            yield return Frames(3);
            clock.fail = new IOException("Playback stalled");
            yield return Frames(2);
            Assert.IsFalse(boot.Performing);
            StringAssert.Contains("Couldn’t play 105期 Fes×LIVE", boot.Performances.Error);
            yield return Settle(boot, beach.Place);
            Assert.Less(Vector3.Distance(at, boot.Player.transform.position), 0.1f, $"her spot after a failure ({at:F3} then {boot.Player.transform.position:F3})");
            Assert.IsTrue(boot.Follow.enabled);
            Assert.IsFalse(boot.Player.held);
            Assert.IsFalse(boot.Crowd.Visible, "the crowd hidden again");
            LiveShow.ClockForChecks = null;

            // Missing audio refuses to start: nothing of the walk changes.
            Directory.CreateDirectory(emptyAudio);
            LiveShow.AudioDirectoryForChecks = emptyAudio;
            for (int i = 0; i < 2000 && boot.Performances.Error != null; i++) yield return null;
            yield return Pick(boot, beach, bShow, bSong, bListed.Songs.Count);
            yield return Frames(2);
            Assert.IsFalse(boot.Performing);
            Assert.AreEqual(LiveShow.MusicMissing, boot.Performances.Error);
            Assert.AreEqual(LiveShow.MusicMissing, boot.Hud.LoadingText);
            Assert.IsTrue(boot.Follow.enabled);
            Assert.IsFalse(boot.Player.held);
            Assert.Less(Vector3.Distance(at, boot.Player.transform.position), 0.1f);
            LiveShow.AudioDirectoryForChecks = null;

            // The disc back to the campus: where she left it.
            var disc = boot.ActiveDoors.Single(d => d.door.destination == CampusBootstrap.Campus);
            boot.Player.PlaceAt(disc.door.at + Vector3.back * 0.4f, 180);
            yield return Frames(10);
            Assert.AreEqual("Back to the campus", boot.Hud.PromptText);
            yield return Key(boot, KeyCode.E);
            yield return Settle(boot, CampusBootstrap.Campus);
            Assert.Less(Vector3.Distance(campusAt, boot.Player.transform.position), 0.05f, "the campus spot she left");
        }
        finally
        {
            LiveShow.ClockForChecks = null;
            LiveShow.AudioDirectoryForChecks = null;
        }
    }
}

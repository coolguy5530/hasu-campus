using System.Collections;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// The Bloom Garden Party's field stage and festival from the 蓮を散歩 mirror (#177; FieldStage, BloomGardenPartyMirror):
/// walking onto it and changing its sets, the festival by day and night, and the switch that brings them. They need
/// Local/bgp.bin (python3 -I tools/make_bgp.py, from the private mirror backup).
/// </summary>
public class CampusFieldStageTest : CampusPlayModeTest
{
    CampusBootstrap boot;
    FieldStage stage;
    Vector3 Local => stage.transform.InverseTransformPoint(boot.Player.transform.position);

    // Approach, turn and climb with the ordinary movement loop and CharacterController.
    IEnumerator WalkTo(float x, float z)
    {
        for (int i = 0; i < 900; i++)
        {
            var d = new Vector2(x - Local.x, z - Local.z);
            if (d.magnitude < 0.13f) break;
            CampusBootstrap.VirtualStick = d.normalized;
            CampusBootstrap.VirtualRun = d.magnitude > 0.6f;
            yield return null;
        }
        CampusBootstrap.VirtualStick = Vector2.zero;
        for (int i = 0; i < 10; i++) yield return null;
        Debug.Log($"CAMPUS stage walked to {Local:F2}");
        Assert.Less(Vector2.Distance(new Vector2(x, z), new Vector2(Local.x, Local.z)), 0.3f);
    }

    IEnumerator PressE()
    {
        boot.KeyDown = key => key == KeyCode.E;
        yield return null;
        boot.KeyDown = key => false;
        yield return null;
    }

    void Picture(string name, Vector3 from, Vector3 to)
    {
        var cam = Camera.main;
        cam.transform.position = stage.transform.TransformPoint(from);
        cam.transform.LookAt(stage.transform.TransformPoint(to));
        Drawn(cam, "unity_stage_" + name);
    }

    void Front(string name) => Picture(name, new Vector3(0, 6.5f, 33), new Vector3(0, 4.5f, 2));

    /// <summary>Whether the proscenium is shut: the opening set's picture or the closed curtain across it.</summary>
    bool Blocked() => Physics.Raycast(stage.transform.TransformPoint(new Vector3(0, 1, 1.5f)), -stage.transform.forward, 2);

    IEnumerator Boot()
    {
        LogAssert.ignoreFailingMessages = true; // Missing scripts in the game bundles, as in CampusWalkTest.
        Time.captureFramerate = 30;
        new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        yield return Settled(boot);
        stage = boot.Stage;
        Assert.IsNotNull(stage, "Run python3 -I tools/make_bgp.py for the mirror's field stage");
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator WalkAndChangeSet()
    {
        yield return Boot();
        boot.Follow.enabled = false;
        boot.Follow.yaw = stage.transform.eulerAngles.y;
        // The deck, its middle runway and the field, where the site's stage has them (its k1: 2 m over its base).
        Assert.AreEqual(0, stage.FloorUnder(new Vector3(0, 0, 3)), 0.05f, "the thrust's deck");
        Assert.AreEqual(0, stage.FloorUnder(new Vector3(0, 0, 21)), 0.05f, "the middle runway");
        Assert.AreEqual(-FieldStage.DeckHeight, stage.FloorUnder(new Vector3(0, 0, 30)), 0.05f, "the field in front");
        Assert.AreEqual(0, stage.FloorUnder(new Vector3(0, 0, -4)), 0.05f, "the deck behind the opening set, no staircase");

        // On the field by the middle runway's access steps (the site's Ib, 16.65 m out), out of the thrust's reach.
        var start = stage.transform.TransformPoint(new Vector3(6.5f, -FieldStage.DeckHeight, 16.65f));
        Assert.IsTrue(Physics.Raycast(start + Vector3.up, Vector3.down, out var hit, 2), "no field by the runway");
        Assert.AreEqual(start.y, hit.point.y, 0.05f, "the field");
        boot.Player.PlaceAt(hit.point, boot.Follow.yaw + 90);
        for (int i = 0; i < 10; i++) yield return null;
        Assert.IsFalse(stage.InReach(boot.Player.transform.position));
        yield return PressE();
        Assert.AreEqual(FieldStage.Set.Opening, stage.Current);
        Assert.IsFalse(boot.Performing, "between the thrust's reach and Hana Sakeba's audience (M18)");
        Picture("field", new Vector3(-30, 24, 44), new Vector3(0, 1, 6));

        // Up the steps onto the runway, and along it to the thrust.
        yield return WalkTo(1.2f, 16.65f);
        Assert.AreEqual(0, Local.y, 0.1f, "up the access steps");
        yield return WalkTo(0, 8);
        yield return WalkTo(0, 2.5f);
        Assert.IsTrue(stage.InReach(boot.Player.transform.position));
        boot.Hud.ToggleMenu();
        yield return PressE();
        Assert.AreEqual(FieldStage.Set.Opening, stage.Current, "the menu blocks E");
        boot.Hud.ToggleMenu();
        Assert.IsTrue(Blocked(), "the opening set's picture across the proscenium");
        Assert.IsTrue(stage.PanelShown);
        Front("opening");

        // The site's sets, one after another at once.
        yield return PressE();
        Assert.AreEqual(FieldStage.Set.Closed, stage.Current);
        Assert.IsFalse(stage.PanelShown);
        Assert.IsTrue(Blocked(), "the closed curtain");
        Front("closed");
        yield return PressE();
        Assert.AreEqual(FieldStage.Set.Open, stage.Current);
        Assert.IsFalse(Blocked(), "the open set");
        Front("open");
        yield return PressE();
        Assert.AreEqual(FieldStage.Set.Opening, stage.Current);
        Assert.IsTrue(Blocked());
        Front("restored");

        // Up the open set's gold staircase.
        yield return PressE();
        yield return PressE();
        Assert.AreEqual(FieldStage.Set.Open, stage.Current);
        Assert.AreEqual(2.84f, stage.FloorUnder(new Vector3(0, 0, -4)), 0.15f, "the open set's staircase");
        Picture("stairs", new Vector3(0, 2, 10), new Vector3(0, 3.2f, -3));
        yield return WalkTo(0, -5);
        Assert.AreEqual(3.52f, Local.y, 0.15f, "top of the gold flight (the site's 16 steps of 22 cm)");
        yield return PressE();
        Assert.AreEqual(FieldStage.Set.Open, stage.Current, "she'd be trapped behind the picture");
        // The places menu can take her away while she's on the stairs. She needs a way out on return.
        yield return boot.GoTo("06");
        Assert.AreEqual("06", boot.Place);
        Assert.IsNull(boot.Stage);
        yield return boot.GoTo(CampusBootstrap.Campus);
        stage = boot.Stage;
        Assert.IsNotNull(stage);
        Assert.AreEqual(FieldStage.Set.Open, stage.Current);
        Assert.IsFalse(Blocked());
    }

    /// <summary>
    /// The mirror's festival with the field stage: its stalls (all 61 the mirror places), the avenue's banners, by day; its
    /// lit hatches and fairy lights at night (the walk's clock); gone with the switch off. Pictures out/unity_festival_*.png,
    /// clip out/clips/bgp-festival/.
    /// </summary>
    [UnityTest, Timeout(1800000)]
    public IEnumerator FestivalByDayAndNight()
    {
        yield return Boot();
        var cam = Camera.main;
        var ui = HudShots(boot);
        boot.Follow.enabled = false;
        GameObject festival = null;
        GameObject Lights() => festival.transform.Cast<Transform>().First(t => t.name == "fairy-lights").gameObject;

        yield return Pin(CampusSchedule.DaySlot.Morning);
        festival = stage.Festival;
        Assert.IsNotNull(festival);
        Assert.AreEqual(61, festival.transform.Cast<Transform>().Count(t => t.name == "prop-stall"), "the mirror's stalls");
        Assert.IsFalse(stage.Night);
        Assert.IsFalse(Lights().activeSelf, "fairy lights by day");
        var clip = ClipRecorder.Begin("bgp-festival", cam, ui, () => boot.Busy);
        void Look(Vector3 from, Vector3 to) { cam.transform.position = from; cam.transform.LookAt(to); }
        // The stall street in the courtyard, the avenue from the gate, the stage from the field's far side.
        var street = (new Vector3(60.5f, -7.5f, 41), new Vector3(60.5f, -8, 70));
        // (the courtyard's strings of fairy lights, 7 m up round (60, 20), from the stall street)
        var lights = (new Vector3(60.5f, -7.5f, 46), new Vector3(60, -4, 18));
        var avenue = (new Vector3(0, 0.6f, 1), new Vector3(0, 1.2f, 40));
        var field = (stage.transform.TransformPoint(new Vector3(-8, 4, 60)), stage.transform.TransformPoint(new Vector3(0, 4, 0)));
        foreach (var (name, view) in new[] { ("street", street), ("avenue", avenue), ("field", field) })
        {
            Look(view.Item1, view.Item2);
            for (int i = 0; i < 30; i++) yield return null;
            Seen(cam, $"unity_festival_{name}_day", ui);
        }

        yield return Pin(CampusSchedule.DaySlot.Night);
        festival = stage.Festival;
        Assert.IsTrue(stage.Night);
        Assert.IsTrue(Lights().activeSelf, "fairy lights at night");
        Look(street.Item1, street.Item2);
        for (int i = 0; i < 45; i++) yield return null;
        Seen(cam, "unity_festival_street_night", ui);
        Look(lights.Item1, lights.Item2);
        for (int i = 0; i < 45; i++) yield return null;
        Seen(cam, "unity_festival_lights_night", ui);

        yield return SetBloomGardenParty(boot, false);
        Assert.IsNull(boot.Stage);
        Assert.IsNull(GameObject.Find("Bloom Garden Party festival"), "the festival stayed with the switch off");
        Look(street.Item1, street.Item2);
        for (int i = 0; i < 30; i++) yield return null;
        Seen(cam, "unity_festival_street_off", ui);
        clip.End();
        boot.Schedule.SetPinned(null);
    }

    /// <summary>
    /// The Bloom Garden Party switch at the foot of the season / date list (CampusSeason; the user, 2026-12-29): on at the
    /// start, the field stage on the campus with Hana Sakeba, and the 2nd hall 2603 (39) in March; off, the campus
    /// reloads without them and March's hall is the undecorated 26. Pictures out/unity_bgp_*.png, clip
    /// out/clips/bgp-switch/.
    /// </summary>
    [UnityTest, Timeout(1800000)]
    public IEnumerator BloomGardenPartySwitch()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        yield return Settled(boot);
        // (the field's red counted on the game's night: by day CampusDaylight tints the running track red too)
        boot.Schedule.SetPinned(CampusSchedule.DaySlot.Night);
        for (int i = 0; i < 600 && boot.GroundStale; i++) yield return null;
        yield return null;
        yield return Settled(boot);
        Assert.IsTrue(boot.BloomGardenParty, "on at the start");
        stage = boot.Stage;
        Assert.IsNotNull(stage, "Run python3 -I tools/make_bgp.py for the mirror's field stage");
        Assert.IsNotNull(boot.HanaSakeba, "Hana Sakeba on the field stage");
        var ui = HudShots(boot);
        boot.Follow.enabled = false;
        // (the field from above its far corner, the view #174's pictures of M14's stage had: in M14's frame, the middle of
        // its curtain 4.5 m back from the track's centre and 2 m aside, at its 1.26 m deck)
        var m14 = Quaternion.LookRotation(FieldStage.TrackForward);
        var m14At = FieldStage.TrackCentre - m14 * Vector3.forward * 4.5f - m14 * Vector3.right * 2 + Vector3.up * 1.26f;
        Vector3 from = m14At + m14 * new Vector3(-21, 19, 28), to = m14At + m14 * new Vector3(0, 2, 4);
        void Aim() { cam.transform.position = from; cam.transform.LookAt(to); }
        Aim();
        var clip = ClipRecorder.Begin("bgp-switch", cam, ui, () => boot.Busy);
        for (int i = 0; i < 45; i++) yield return null;
        var on = Pixels(cam, "unity_bgp_field_on", ui);

        // off, from the list as she'd pick it, standing on the deck in front of the curtain: the campus reloads without the
        // field stage, and she's on the field under where she stood
        var deck = stage.transform.TransformPoint(new Vector3(0, 0, 3));
        boot.Player.PlaceAt(deck, boot.Follow.yaw);
        for (int i = 0; i < 10; i++) yield return null;
        Assert.AreEqual(deck.y, boot.Player.transform.position.y, 0.1f, "on the deck");
        yield return Switch(false);
        Assert.IsNull(boot.Stage, "the field stage stayed");
        Assert.IsNull(boot.HanaSakeba, "Hana Sakeba without the field stage");
        for (int i = 0; i < 10; i++) yield return null;
        Assert.AreEqual(deck.y - FieldStage.DeckHeight, boot.Player.transform.position.y, 0.15f, "down on the field");
        Aim();
        for (int i = 0; i < 45; i++) yield return null;
        var off = Pixels(cam, "unity_bgp_field_off", ui);
        int changed = on.Zip(off, (a, b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 60 ? 1 : 0).Sum();
        Debug.Log($"CAMPUS bgp: {changed} of the field's pixels change without the stage");
        Assert.Greater(changed, on.Length / 20, "the field stage didn't show, or stayed");

        // on again, she standing where the deck comes back: the stage back as it was, and she on its deck
        yield return Switch(true);
        stage = boot.Stage;
        Assert.IsNotNull(stage);
        Assert.IsNotNull(boot.HanaSakeba);
        for (int i = 0; i < 10; i++) yield return null;
        Assert.AreEqual(deck.y, boot.Player.transform.position.y, 0.15f, "up on the deck, not inside it");
        Aim();
        for (int i = 0; i < 30; i++) yield return null;

        // the 2nd hall in March, from where she comes in (the same in each version), turned to the back of the stage:
        // 2603 (39) with it on, the undecorated 26 with it off
        boot.Follow.enabled = true;
        boot.SetSeason(CampusSeason.Season.SpringMar);
        yield return Settled(boot);
        yield return boot.GoTo(CampusDoors.DainiDoor);
        yield return Settled(boot);
        Assert.AreEqual(CampusSeason.BloomGardenPartyStage, boot.Place);
        void Turn() { boot.Follow.yaw = boot.Player.transform.eulerAngles.y + 180; boot.Follow.pitch = -8; }
        Turn();
        for (int i = 0; i < 45; i++) yield return null;
        Drawn(cam, "unity_bgp_hall_on", ui);
        yield return Switch(false);
        Assert.AreEqual("26", boot.Place, "March without Bloom Garden Party is the undecorated hall");
        Turn();
        for (int i = 0; i < 45; i++) yield return null;
        Drawn(cam, "unity_bgp_hall_off", ui);
        boot.SetSeason(CampusSeason.Season.Autumn);
        yield return Settled(boot);
        Assert.AreEqual("37", boot.Place, "October without Bloom Garden Party is 2510");
        yield return Switch(true);
        Assert.AreEqual(CampusSeason.BloomGardenPartyStage, boot.Place, "Bloom Garden Party's hall in every month");
        clip.End();
    }

    /// <summary>
    /// The clock pinned to an hour, and the campus laid again if the hour wants the story ground's other versions (it
    /// reloads where she stands, the field stage and festival with it): then the stage as it is now.
    /// </summary>
    IEnumerator Pin(CampusSchedule.DaySlot slot)
    {
        boot.Schedule.SetPinned(slot);
        for (int i = 0; i < 600 && boot.GroundStale; i++) yield return null;
        yield return null;
        yield return Settled(boot);
        for (int i = 0; i < 2; i++) yield return null;
        stage = boot.Stage;
        Assert.IsNotNull(stage, "the field stage after the clock's " + slot);
    }

    /// <summary>Bloom Garden Party turned on or off from its entry in the season / date list (T).</summary>
    IEnumerator Switch(bool on)
    {
        boot.KeyDown = key => key == KeyCode.T;
        yield return null;
        boot.KeyDown = key => false;
        Assert.IsTrue(boot.Menu.Open, "T didn't open the season / date");
        Assert.AreEqual(CampusSeason.All.Length + 1, boot.Menu.Count, "the months and the switch");
        for (int i = 0; i < 20; i++) yield return null;
        boot.Menu.Pick(CampusSeason.All.Length);
        yield return Settled(boot);
        boot.Menu.Hide();
        Assert.AreEqual(on, boot.BloomGardenParty);
    }

    /// <summary>
    /// A picture of the campus at night with the festival in it: something lit (a tenth of it; the campus around is dark),
    /// and not the error shader's magenta.
    /// </summary>
    static void Seen(Camera cam, string name, RenderTexture ui) => CampusPictures.Shot(cam, name, 1280, 720, ui, image =>
    {
        int lit = 0, magenta = 0;
        foreach (var p in image.GetPixels32())
        {
            if (p.r + p.g + p.b > 90) lit++;
            if (p.r > 200 && p.g < 60 && p.b > 200) magenta++;
        }
        Debug.Log($"CAMPUS {name}: {lit} lit, {magenta} magenta of {image.width * image.height}");
        Assert.Greater(lit, image.width * image.height / 10, name + " is mostly dark");
        Assert.Less(magenta, image.width * image.height / 20, name + " draws the error shader");
    });

    /// <summary>A picture, and its pixels.</summary>
    static Color32[] Pixels(Camera cam, string name, RenderTexture ui)
    {
        Color32[] pixels = null;
        CampusPictures.Shot(cam, name, 1280, 720, ui, image => pixels = image.GetPixels32());
        return pixels;
    }
}

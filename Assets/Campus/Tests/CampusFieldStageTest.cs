using System.Collections;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class CampusFieldStageTest : CampusPlayModeTest
{
    CampusBootstrap boot;
    FieldStage stage;
    Vector3 Local => stage.transform.InverseTransformPoint(boot.Player.transform.position);

    // Approach, turn and climb with the ordinary movement loop and CharacterController.
    IEnumerator WalkTo(float x, float z)
    {
        for (int i = 0; i < 600; i++)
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
    }

    IEnumerator WaitFor(FieldStage.Set expected)
    {
        for (int i = 0; i < 100 && stage.Moving; i++) yield return null;
        Assert.IsFalse(stage.Moving);
        Assert.AreEqual(expected, stage.Current);
        yield return null;
    }

    void Picture(string name, Vector3 from, Vector3 to)
    {
        var cam = Camera.main;
        cam.transform.position = stage.transform.TransformPoint(from);
        cam.transform.LookAt(stage.transform.TransformPoint(to));
        // Collision can work even when Metal draws no scenery. Look for the red deck and wings.
        Shot(cam, "unity_stage_" + name, 1600, 900, image =>
            Assert.Greater(RedCount(image), image.width * image.height / 40, name + " has no visible stage"));
    }

    /// <summary>The pixels of the stage's red deck and wings (not the magenta error shader).</summary>
    static int RedCount(Texture2D image)
    {
        int red = 0;
        foreach (var p in image.GetPixels32())
            if (p.r > 110 && p.g < 75 && p.b < 110) red++;
        return red;
    }

    void Front(string name) => Picture(name, new Vector3(0, 6.5f, 33), new Vector3(0, 3.5f, 2));

    bool Blocked() => Physics.Raycast(stage.transform.TransformPoint(new Vector3(0, 1, 1.5f)),
        -stage.transform.forward, 2);

    [UnityTest, Timeout(1800000)]
    public IEnumerator WalkAndChangeSet()
    {
        // Game bundles have missing scripts in this project, as in CampusWalkTest.
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        for (int i = 0; i < 27000 && boot.state == CampusBootstrap.State.Loading; i++) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state);
        stage = boot.Stage;
        Assert.IsNotNull(stage, "Rebuild campus_manifest.json for the curtain and gerberas");
        boot.Follow.enabled = false;
        boot.Follow.yaw = stage.transform.eulerAngles.y;
        var start = stage.transform.TransformPoint(new Vector3(5.8f, -FieldStage.DeckHeight, 19.6f));
        Assert.IsTrue(Physics.Raycast(start + Vector3.up, Vector3.down, out var hit, 2));
        Assert.AreEqual(start.y, hit.point.y, 0.05f);
        boot.Player.PlaceAt(hit.point, boot.Follow.yaw + 180);
        Assert.IsFalse(stage.InReach(hit.point));
        yield return PressE();
        Assert.IsFalse(stage.Moving);
        Assert.IsFalse(boot.Performing, "between the curtain's reach and Hana Sakeba's audience (M18)");
        Assert.AreEqual(FieldStage.Set.Opening, stage.Current);

        yield return WalkTo(5.8f, 13.6f);
        Assert.IsTrue(stage.InReach(boot.Player.transform.position));
        boot.Hud.ToggleMenu();
        yield return PressE();
        Assert.IsFalse(stage.Moving, "the menu blocks E");
        boot.Hud.ToggleMenu();
        Assert.IsTrue(Blocked());
        Front("opening");
        Picture("field", new Vector3(-21, 19, 28), new Vector3(0, 2, 4));
        var panel = stage.transform.Find("Floral opening").gameObject;
        var joint = stage.GetComponentInChildren<SkinnedMeshRenderer>().bones[0];
        var opened = joint.position;
        yield return PressE();
        Assert.IsTrue(stage.Moving);
        for (int i = 0; i < 29; i++) yield return null;
        Assert.Greater(Vector3.Distance(joint.position, opened), 0.1f, "rig did not move");
        Assert.IsTrue(panel.activeSelf);
        yield return PressE(); // ignore an extra press while moving
        yield return WaitFor(FieldStage.Set.Closed);
        Assert.IsFalse(panel.activeSelf);
        Assert.IsTrue(Blocked());
        Front("closed");
        yield return PressE();
        yield return WaitFor(FieldStage.Set.Open);
        Assert.Less(Vector3.Distance(joint.position, opened), 0.01f);
        Assert.IsFalse(Blocked());
        Front("open");
        yield return PressE();
        yield return WaitFor(FieldStage.Set.Opening);
        Assert.IsTrue(panel.activeSelf);
        Assert.IsTrue(Blocked());
        Front("restored");

        yield return WalkTo(0, 13.6f);
        Assert.AreEqual(0, Local.y, 0.1f, "access steps");
        yield return WalkTo(0, 3);
        yield return PressE();
        yield return WaitFor(FieldStage.Set.Closed);
        yield return WalkTo(0, 0.9f);
        Assert.Less(Local.z, 1, "walk right up to the closed curtain");
        yield return PressE();
        yield return WaitFor(FieldStage.Set.Open);
        Picture("stairs", new Vector3(0, 2, 10), new Vector3(0, 3.2f, -3));
        yield return WalkTo(0, -7.4f);
        Assert.AreEqual(3.24f, Local.y, 0.1f, "top of the gold flight");
        for (int s = -1; s <= 1; s += 2)
        {
            var at = stage.transform.TransformPoint(new Vector3(s * 4, 3.75f, -7.5f));
            Assert.IsTrue(Physics.Raycast(at, s * stage.transform.right, 1), "open side of the landing");
        }
        yield return PressE();
        Assert.AreEqual(FieldStage.Set.Open, stage.Current, "player would be trapped behind the screen");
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
        Assert.IsNotNull(stage, "Rebuild campus_manifest.json for the curtain and gerberas");
        Assert.IsNotNull(boot.HanaSakeba, "Hana Sakeba on the field stage");
        var ui = HudShots(boot);
        boot.Follow.enabled = false;
        // (the field from above its far corner, as WalkAndChangeSet's "field" picture, kept in world space)
        Vector3 from = stage.transform.TransformPoint(new Vector3(-21, 19, 28)), to = stage.transform.TransformPoint(new Vector3(0, 2, 4));
        void Aim() { cam.transform.position = from; cam.transform.LookAt(to); }
        Aim();
        var clip = ClipRecorder.Begin("bgp-switch", cam, ui, () => boot.Busy);
        for (int i = 0; i < 45; i++) yield return null;
        int redOn = Red(cam, "unity_bgp_field_on", ui);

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
        int redOff = Red(cam, "unity_bgp_field_off", ui);
        Debug.Log($"CAMPUS bgp: the field's red pixels {redOn} with the stage, {redOff} without");
        Assert.Less(redOff, redOn / 4, "the field stage still shows");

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

    /// <summary>A picture, and how many of its pixels are the field stage's red deck and wings.</summary>
    static int Red(Camera cam, string name, RenderTexture ui)
    {
        int red = 0;
        CampusPictures.Shot(cam, name, 1280, 720, ui, image => red = RedCount(image));
        return red;
    }
}

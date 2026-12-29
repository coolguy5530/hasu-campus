using System.Collections;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Going straight to a minigame, for testing (CampusBootstrap.StartAt, Jump: the Editor's Campus ▸ Play a minigame and
/// the app's -campus-start): the walk comes up in the tea, its round started and no member built on the campus she
/// left; Esc takes her to the club room, from where Jump takes her to the boxes; Esc again, and the tea picked on the
/// way, takes her through the dorm hall back to the tea. Records the PR's clip.
/// </summary>
public class CampusStartAtTest : CampusPlayModeTest
{
    /// <summary>(a run that failed before the walk was up hasn't used it: not for the next test's walk)</summary>
    [TearDown]
    public void ForgetStartAt() => CampusBootstrap.StartAt = null;

    [UnityTest, Timeout(1800000)]
    public IEnumerator StraightToAMinigame()
    {
        LogAssert.ignoreFailingMessages = true; // the game's bundles have missing scripts here
        Time.captureFramerate = 30;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        CampusBootstrap.StartAt = TeaParty.PlaceId;
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        yield return null; // (its Start makes the HUD the clip draws over, with CAMPUS_HUD_SHOTS=1)
        // (only the places she ends up in: none of the campus loading)
        var clip = ClipRecorder.Begin("start-at", cam, HudShots(boot), () => boot.state != CampusBootstrap.State.Ready || boot.Busy);
        for (int i = 0; i < 27000 && boot.state == CampusBootstrap.State.Loading; i++) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state);
        Assert.IsNull(CampusBootstrap.StartAt, "used once");

        yield return Until(() => boot.Place == TeaParty.PlaceId && !boot.Busy, 27000, "straight to the tea");
        Assert.IsNotNull(boot.Tea);
        Assert.IsTrue(boot.Tea.Running, "its round started");
        Assert.IsTrue(boot.Slots.All(s => s.member == null && !s.building), "no member built on the campus she left");
        Assert.IsFalse(boot.Jump("nowhere"), "an unknown place");
        Assert.IsFalse(boot.Jump(TeaParty.PlaceId), "where she is");
        Assert.AreEqual(TeaParty.PlaceId, boot.Place);
        for (int i = 0; i < 90; i++) yield return null;

        // Esc: to the tea's disc in the club room, as from Places
        boot.Tea.KeyDown = k => down.Contains(k);
        yield return Press(KeyCode.Escape);
        yield return Until(() => boot.Place == "03" && !boot.Busy, 27000, "back in the club room");
        for (int i = 0; i < 30; i++) yield return null;

        // and from there straight to the boxes
        Assert.IsTrue(boot.Jump(BoxParty.PlaceId));
        yield return Until(() => boot.Place == BoxParty.PlaceId && !boot.Busy, 27000, "straight to the boxes");
        Assert.IsNotNull(boot.Boxes);
        Assert.IsTrue(boot.Boxes.Running, "its round started");
        for (int i = 0; i < 90; i++) yield return null;

        // Esc, and the tea picked while she's on her way to the dorm hall: there once she's arrived
        boot.Boxes.KeyDown = k => down.Contains(k);
        yield return Press(KeyCode.Escape);
        Assert.IsTrue(boot.Busy, "on her way");
        CampusBootstrap.StartAt = TeaParty.PlaceId;
        yield return Until(() => boot.Place == TeaParty.PlaceId && !boot.Busy, 27000, "the tea once she's arrived");
        Assert.IsNull(CampusBootstrap.StartAt, "used once");
        Assert.IsTrue(boot.Tea.Running, "its round started");
        for (int i = 0; i < 60; i++) yield return null;
        clip.End();
    }
}

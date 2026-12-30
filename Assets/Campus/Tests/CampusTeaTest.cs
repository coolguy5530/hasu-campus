using System.Collections;
using System.Collections.Generic;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Tea in the club room (M10a): Kozue in the club room asking you to help (M10e: her three lines, Not now, then her
/// one-line invitation and Make tea), the tea's place built from 104-ep13-part11, a round
/// played through (a perfect cup, a spilled one, four more), the result, and back to the club room. Records the PR's clip.
/// </summary>
public class CampusTeaTest : CampusPlayModeTest
{
    CampusBootstrap boot;
    TeaParty tea;
    bool space;
    bool recording = true;
    const string BestKey = "campus.tea.best";
    int? bestWas;

    /// <summary>The user's own best score, back as it was (the round writes the test's).</summary>
    [TearDown]
    public void RestoreBest()
    {
        if (bestWas is int b) PlayerPrefs.SetInt(BestKey, b);
        else PlayerPrefs.DeleteKey(BestKey);
        PlayerPrefs.Save();
        TeaParty.FixedSeed = null;
    }



    /// <summary>One cup: pour to `ml` (or till it spills), serve the guest in `seat` (the order's if -1).</summary>
    IEnumerator Cup(float ml, int seat = -1, string picture = null)
    {
        var r = tea.Round;
        yield return Until(() => r.phase == TeaRound.Phase.Order, 900, "an order");
        int graded = r.graded;
        var o = r.order;
        yield return null;
        Assert.AreEqual("Hold [Space] Pour", tea.Hud.HintText);
        space = true;
        yield return Press(KeyCode.Space);
        bool pictured = false;
        while (r.phase == TeaRound.Phase.Pouring && r.volume + TeaRules.PourRate / 30f <= ml)
        {
            if (r.phaseTime > 0.1f) Assert.AreEqual("Let go to stop", tea.Hud.HintText);
            if (picture != null && !pictured && r.volume > 60) { pictured = true; Picture(picture); }
            yield return null;
        }
        space = false;
        yield return Until(() => r.phase != TeaRound.Phase.Finishing && r.phase != TeaRound.Phase.Pouring, 300, "the pour finished");
        if (r.graded != graded) yield break; // (spilled)
        Assert.AreEqual(TeaRound.Phase.Serving, r.phase);
        Assert.AreEqual(1, tea.InHand.Count, "the saucer in her hand");
        if (seat < 0) seat = o.seat;
        StringAssert.StartsWith("[A] [D] Guest  [Space] Serve ", tea.Hud.HintText);
        for (int i = 0; i < 8 && r.chosen != seat; i++) yield return Press(KeyCode.D);
        yield return Press(KeyCode.Space);
        Assert.AreEqual(TeaRound.Phase.Handing, r.phase);
        yield return Until(() => r.graded != graded, 400, "the cup served");
    }

    void Picture(string name) => Drawn(Camera.main, "unity_tea_" + name, HudShots(boot));

    [UnityTest, Timeout(1800000)]
    public IEnumerator PlayARound()
    {
        LogAssert.ignoreFailingMessages = true; // the game's bundles have missing scripts here
        Time.captureFramerate = 30;
        TeaParty.FixedSeed = 2412;
        bestWas = PlayerPrefs.HasKey(BestKey) ? PlayerPrefs.GetInt(BestKey) : (int?)null;
        PlayerPrefs.DeleteKey(BestKey);
        ForgetTips(TeaParty.TipBand, TeaParty.TipNumbers, TeaParty.TipFade);
        new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        for (int i = 0; i < 27000 && boot.state == CampusBootstrap.State.Loading; i++) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state);

        // into the club room (03), as M4's campus door leads
        yield return boot.GoTo("03");
        yield return Until(() => boot.Place == "03" && !boot.Busy, 27000, "into the club room");
        var cam = Camera.main;
        var clip = ClipRecorder.Begin("tea", cam, HudShots(boot), () => boot.Busy || !recording);
        // Kozue at the tea things (M10e): her three lines, Not now; then her invitation, and Make tea
        yield return UpToHost(boot, TeaParty.PlaceId, "Kozue");
        yield return TalkToHost(boot, TeaParty.PlaceId, 3);
        Picture("host_offer");
        boot.EndTalk(); // (Not now)
        Assert.IsNull(boot.Talking);
        Assert.AreEqual("03", boot.Place, "still in the club room");
        for (int i = 0; i < 15; i++) yield return null;
        // by the keys this time: E opens her invitation (and doesn't take it on the same frame), Space doesn't, Enter does
        boot.KeyDown = boot.Hud.KeyDown = k => k == KeyCode.E;
        yield return null;
        boot.KeyDown = boot.Hud.KeyDown = Input.GetKeyDown;
        Assert.IsNotNull(boot.Talking, "E talks to her");
        Assert.IsTrue(boot.Hud.Offering, "her one-line invitation, offering the tea");
        for (int i = 0; i < 45; i++) yield return null;
        Assert.AreEqual("03", boot.Place, "the E that opened it didn't start the tea");
        boot.Hud.KeyDown = k => k == KeyCode.Space;
        yield return null;
        boot.Hud.KeyDown = Input.GetKeyDown;
        Assert.IsNotNull(boot.Talking, "Space doesn't start it");
        Assert.IsFalse(boot.Busy);
        boot.Hud.KeyDown = k => k == KeyCode.Return;
        yield return null;
        boot.Hud.KeyDown = Input.GetKeyDown;
        yield return Until(() => boot.Place == TeaParty.PlaceId && !boot.Busy, 27000, "at the tea");
        tea = boot.Tea;
        Assert.IsNotNull(tea);
        tea.KeyHeld = k => k == KeyCode.Space && space;
        tea.KeyDown = k => down.Contains(k);
        CollectionAssert.AreEqual(new[] { 1021, 1041, 1032, 1033 }, tea.SeatCids, "Kozue, Ginko, then The Buds");
        Assert.AreEqual(4, tea.Round.seats);
        Assert.IsFalse(boot.Follow.enabled, "the story's camera");
        Assert.AreEqual(10, cam.fieldOfView, 0.01f);
        Assert.AreEqual(1, tea.InHand.Count, "the teapot in her hand");
        // she stands over where she is (she came in walking)
        var hips = boot.Player.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
        Assert.Less(Vector2.Distance(new Vector2(hips.x, hips.z), new Vector2(boot.Player.transform.position.x, boot.Player.transform.position.z)), 0.3f, $"her body over her: hips {hips:F2}, she {boot.Player.transform.position:F2}, costume {boot.Player.Animator.transform.localPosition:F2}");
        yield return null;
        Assert.AreEqual("Let go inside the bright band", tea.Hud.TipText, "the band's tip, once");
        Picture("overview");

        // a perfect cup, and the guest drinks it
        var o = tea.Round.order;
        yield return Cup(o.Target, -1, "pour");
        Assert.AreEqual(TeaRules.Grade.Perfect, tea.Round.lastGrade);
        Assert.AreEqual(100, tea.Round.score);
        Assert.AreEqual("PERFECT +100", tea.Hud.FlashText);
        Assert.IsTrue(tea.Seated[o.seat].Acting, "she drinks");
        for (int i = 0; i < 60; i++) yield return null;
        // a spilled one
        yield return Cup(9999);
        Assert.AreEqual(TeaRules.Grade.Spilled, tea.Round.lastGrade);
        Assert.AreEqual("MISS / Spilled", tea.Hud.FlashText);
        Assert.AreEqual(0, tea.Round.streak);
        // four more, left out of the clip
        recording = false;
        for (int n = 0; n < 4; n++)
        {
            if (n == 3) recording = true;
            yield return Cup(tea.Round.order.Target);
            Assert.AreEqual(TeaRules.Grade.Perfect, tea.Round.lastGrade);
        }
        Assert.AreEqual(TeaRound.Phase.Result, tea.Round.phase);
        Assert.AreEqual(5, tea.Round.perfects);
        Assert.AreEqual(tea.Round.score, PlayerPrefs.GetInt(BestKey));
        for (int i = 0; i < 75; i++) yield return null;
        StringAssert.Contains("PERFECT 5  GOOD 0  MISS 1", tea.Hud.ResultText);
        Picture("result");
        Debug.Log($"CAMPUS tea: {tea.Round.score} points, rank {TeaRules.Rank(tea.Round.score)}");

        // Esc: back to the club room, in front of Kozue
        yield return Press(KeyCode.Escape);
        yield return Until(() => boot.Place == "03" && !boot.Busy, 27000, "back in the club room");
        Assert.IsNull(boot.Tea);
        Assert.IsTrue(boot.Follow.enabled);
        Assert.AreEqual(45, cam.fieldOfView, 0.01f);
        InFrontOfHost(boot, TeaParty.PlaceId);
        Assert.IsFalse(boot.Player.held);
        for (int i = 0; i < 30; i++) yield return null;
        clip.End();
        TeaParty.FixedSeed = null;
    }
}

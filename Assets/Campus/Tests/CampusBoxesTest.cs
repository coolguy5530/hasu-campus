using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Boxes into Kaho's room (M10b): Sayaka at Kaho's door in the dorm corridor (M10e: Kaho's own while you walk as
/// her) asking you to help, Kaho's room built from 104-ep1-part17,
/// a round played through (a perfect box, one on the wrong stack, one off-centre, then perfect ones to the end), the
/// result, and back to the corridor. Records the PR's clip.
/// </summary>
public class CampusBoxesTest : CampusPlayModeTest
{
    CampusBootstrap boot;
    BoxParty game;
    bool recording = true;
    const string BestKey = "campus.boxes.best";
    int? bestWas;

    [TearDown]
    public void RestoreBest()
    {
        if (bestWas is int b) PlayerPrefs.SetInt(BestKey, b);
        else PlayerPrefs.DeleteKey(BestKey);
        PlayerPrefs.Save();
        BoxParty.FixedSeed = null;
    }



    /// <summary>
    /// One box: lift it, face a stack (its own unless told), and set it down when the marker will be within 0.04 of `at`
    /// on the frame that reads the press (the next one, 1/30 s on).
    /// </summary>
    IEnumerator Box(float at, int stack = -1)
    {
        var r = game.Round;
        yield return Until(() => r.phase == BoxRound.Phase.Ready, 600, "the next box");
        int graded = r.graded;
        yield return null;
        Assert.AreEqual("[Space] Lift", game.Hud.HintText);
        yield return Press(KeyCode.Space);
        yield return Until(() => r.phase == BoxRound.Phase.Aiming, 600, "lifted");
        yield return null;
        Assert.AreEqual("[A] [D] Stack  [Space] Set down", game.Hud.HintText);
        Assert.IsNotNull(game.InHand, "the box in her hands");
        if (stack < 0) stack = r.doubled ? 1 : 0;
        yield return Press(stack == 1 ? KeyCode.D : KeyCode.A);
        for (int i = 0; i < 300; i++)
        {
            if (Mathf.Abs(BoxRules.MarkerAt(r.aimClock + 1 / 30f, r.sweep) - at) < 0.04f) break;
            yield return null;
        }
        yield return Press(KeyCode.Space);
        Assert.AreEqual(BoxRound.Phase.Placing, r.phase);
        yield return Until(() => r.graded != graded, 600, "set down");
    }

    /// <summary>What a piece of furniture or a member takes up (not a shadow, flat on the floor).</summary>
    static Bounds TakesUp(Transform piece)
    {
        var rs = piece.GetComponentsInChildren<Renderer>().Where(r => r.bounds.size.y > 0.01f).ToList();
        var b = rs[0].bounds;
        foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
        return b;
    }

    void Picture(string name) => Drawn(Camera.main, "unity_boxes_" + name, HudShots(boot));

    [UnityTest, Timeout(1800000)]
    public IEnumerator PlayARound()
    {
        LogAssert.ignoreFailingMessages = true; // the game's bundles have missing scripts here
        Time.captureFramerate = 30;
        BoxParty.FixedSeed = 1225;
        bestWas = PlayerPrefs.HasKey(BestKey) ? PlayerPrefs.GetInt(BestKey) : (int?)null;
        PlayerPrefs.DeleteKey(BestKey);
        ForgetTips(BoxParty.TipCentre);
        new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        for (int i = 0; i < 27000 && boot.state == CampusBootstrap.State.Loading; i++) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state);

        // into the dorm corridor
        yield return boot.GoTo(CampusHallway.Dorm);
        yield return Until(() => boot.LogicalPlace == CampusHallway.Dorm && !boot.Busy, 27000, "into the dorm corridor");
        var cam = Camera.main;
        var clip = ClipRecorder.Begin("boxes", cam, HudShots(boot), () => boot.Busy || !recording);
        // walking as Kaho, Sayaka hosts (M10e)
        yield return UpToHost(boot, BoxParty.PlaceId, "Sayaka");
        yield return TalkToHost(boot, BoxParty.PlaceId, 3);
        boot.Hud.Accept();
        yield return Until(() => boot.Place == BoxParty.PlaceId && !boot.Busy, 27000, "at the boxes");
        game = boot.Boxes;
        Assert.IsNotNull(game);
        game.KeyDown = k => down.Contains(k);
        var hips = boot.Player.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
        Assert.Less(Vector2.Distance(new Vector2(hips.x, hips.z), new Vector2(boot.Player.transform.position.x, boot.Player.transform.position.z)), 0.3f, "her body over her");
        // she, the stacks and where a full one is carried to stand clear of her desk, chair and bed, and of Sayaka and Rurino
        // by the door (she stood in the desk before)
        var half = new Vector2(game.BoxSize(BoxParty.Double).x, game.BoxSize(BoxParty.Double).z) / 2; // (the larger kind)
        var me = boot.Player.transform.position;
        var others = new[] { "kahodesk", "kahochair", "bed" }
            .Select(n => (name: n, bounds: TakesUp(game.GetComponentsInChildren<Transform>().First(t => t.name == n))))
            .Concat(game.GetComponentsInChildren<CampusMember>().Select(m => (name: m.name, bounds: TakesUp(m.transform))));
        foreach (var (name, b) in others)
        {
            float clear = Vector2.Distance(new Vector2(me.x, me.z), new Vector2(Mathf.Clamp(me.x, b.min.x, b.max.x), Mathf.Clamp(me.z, b.min.z, b.max.z)));
            Assert.Greater(clear, 0.25f, $"she stands clear of {name}");
            foreach (var at in BoxParty.StackFeet.Concat(BoxParty.CarriedTo))
                Assert.IsFalse(at.x + half.x > b.min.x && at.x - half.x < b.max.x && at.z + half.y > b.min.z && at.z - half.y < b.max.z,
                    $"a stack at {at} stands clear of {name}");
        }
        yield return null;
        Picture("start");

        // a perfect box
        bool firstDouble = game.Round.doubled;
        yield return Box(0);
        Assert.AreEqual(BoxRules.Grade.Perfect, game.Round.lastGrade);
        Assert.AreEqual(1, game.Stack(firstDouble ? 1 : 0).Count, "on its stack");
        // one on the wrong stack
        int wrong = game.Round.doubled ? 0 : 1;
        yield return Box(0, wrong);
        Assert.AreEqual(BoxRules.Grade.WrongStack, game.Round.lastGrade);
        Assert.AreEqual("MISS / Wrong stack", game.Hud.FlashText);
        Assert.AreEqual(BoxRules.Lives - 1, game.Round.lives);
        // one off-centre
        yield return Box(0.3f);
        Assert.AreEqual(BoxRules.Grade.Good, game.Round.lastGrade);
        for (int i = 0; i < 45; i++) yield return null;
        Picture("stacks");
        // perfect ones to the end, left out of the clip but for the last
        recording = false;
        while (game.Round.phase != BoxRound.Phase.Result)
        {
            if (game.Round.boxIndex == BoxRules.Boxes - 1) recording = true;
            yield return Box(0);
            Assert.AreEqual(BoxRules.Grade.Perfect, game.Round.lastGrade);
        }
        recording = true;
        Assert.AreEqual(BoxRules.Boxes - 1, game.Round.placed);
        Assert.GreaterOrEqual(game.Round.carried, 1, "a stack carried in");
        Assert.AreEqual(BoxRules.Lives - 1, game.Round.lives);
        Assert.IsFalse(game.Round.cleared, "one box fell");
        Assert.AreEqual(game.Round.score, PlayerPrefs.GetInt(BestKey));
        for (int i = 0; i < 75; i++) yield return null;
        StringAssert.Contains($"PERFECT {game.Round.perfects}  GOOD 1  MISS 1", game.Hud.ResultText);
        Picture("result");
        Debug.Log($"CAMPUS boxes: {game.Round.score} points, rank {BoxRules.Rank(game.Round.score)}, stacks {game.Round.height[0]} and {game.Round.height[1]}, {game.Round.carried} carried in");

        // Esc: back to the corridor, in front of Sayaka; her invitation next, Not now
        yield return Press(KeyCode.Escape);
        yield return Until(() => boot.LogicalPlace == CampusHallway.Dorm && !boot.Busy, 27000, "back in the corridor");
        Assert.IsNull(boot.Game);
        Assert.IsFalse(boot.Player.held);
        InFrontOfHost(boot, BoxParty.PlaceId);
        for (int i = 0; i < 30; i++) yield return null;
        yield return TalkToHost(boot, BoxParty.PlaceId, 1);
        boot.EndTalk();
        clip.End();

        // walking as Ginko, Kaho hosts her own boxes, from her first lines
        boot.WalkAs(1041);
        yield return Settled(boot, "walking as Ginko");
        Assert.AreEqual(1041, boot.PlayerCid);
        yield return UpToHost(boot, BoxParty.PlaceId, "Kaho");
        yield return TalkToHost(boot, BoxParty.PlaceId, 3);
        Picture("host_kaho");
        boot.EndTalk();
    }
}

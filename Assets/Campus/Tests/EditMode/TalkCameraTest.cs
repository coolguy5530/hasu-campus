using System.Linq;
using HasuCampus;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// M13's pieces without a scene: the talk's transform (story space onto the campus, turned about y), the first turn (you
/// on your side) and the order the others are tried in, the game's eases and the blends', the lines' shots as CampusTalks
/// reads them, the story camera through a line's commands (TalkCamera.Story: a move the game seeks into, a cut, a turn,
/// depth-of-field changes, a linear zoom), and every talk with you in data/campus carrying its shots.
///   node tools/run_unity.mjs -runTests -testPlatform EditMode -testFilter TalkCameraTest \
///     -testResults "$PWD/out/talk-camera.xml" -logFile "$PWD/out/talk-camera.log"
/// </summary>
public class TalkCameraTest
{
    const float Eps = 1e-4f;

    static void Near(Vector3 want, Vector3 got, float eps = Eps, string what = "") =>
        Assert.Less(Vector3.Distance(want, got), eps, $"{what} want {want:F4}, got {got:F4}");

    [Test]
    public void TheTransformTurnsAboutHerAndPutsHerOnTheCampus()
    {
        var storyHer = new Vector3(-2.25f, -1.25f, -9f);
        var campus = new Vector3(10, 2, 5);
        Near(campus, TalkCamera.ToCampus(storyHer, storyHer, campus, 37));
        // a point 1 m along the story's +x, turned 90° about y: 1 m along the campus's −z, at her height above her feet
        Near(new Vector3(10, 2.5f, 4), TalkCamera.ToCampus(storyHer + new Vector3(1, 0.5f, 0), storyHer, campus, 90));
    }

    [Test]
    public void TheFirstTurnKeepsYouOnYourSide()
    {
        // the story has you 1 m along her +z (0°); you came from her +x (90°): turned 90°
        Assert.AreEqual(90, TalkCamera.TurnTowardYou(Vector3.zero, 180, Vector3.forward, 90), Eps);
        // you at her −x in the story (270°), from her −z on the campus (180°): turned 270°
        Assert.AreEqual(270, TalkCamera.TurnTowardYou(Vector3.zero, 0, Vector3.left, 180), Eps);
        // without you in the story: her facing (180°) onto where you came from (90°)
        Assert.AreEqual(270, TalkCamera.TurnTowardYou(Vector3.zero, 180, null, 90), Eps);
        // and the line from her to you turns with the transform onto where you are
        var storyYou = new Vector3(0.6f, 0, 0.9f);
        float turn = TalkCamera.TurnTowardYou(Vector3.zero, 0, storyYou, 200);
        var d = TalkCamera.ToCampus(storyYou, Vector3.zero, Vector3.zero, turn);
        Assert.AreEqual(200, Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360), 1e-3f);
    }

    [Test]
    public void TurnsAreTriedNearestFirst()
    {
        var turns = TalkCamera.TurnsFrom(10).ToList();
        Assert.AreEqual(new[] { 10f, 25f, 355f, 40f, 340f }, turns.Take(5).ToArray());
        Assert.AreEqual(24, turns.Count, "every 15° once");
        Assert.AreEqual(24, turns.Select(t => Mathf.RoundToInt(t)).Distinct().Count());
        Assert.AreEqual(190, turns.Last(), Eps, "the far side last");
    }

    [Test]
    public void EasesAreTheGamesAndTheBlendsSmooth()
    {
        Assert.AreEqual(0.75f, TalkCamera.Ease(0.5f, false), Eps, "OutQuad (easing 0)");
        Assert.AreEqual(0.5f, TalkCamera.Ease(0.5f, true), Eps, "Linear (easing 1)");
        Assert.AreEqual(0.5f, TalkCamera.Smooth(0.5f), Eps);
        Assert.AreEqual(0.15625f, TalkCamera.Smooth(0.25f), Eps);
        Assert.AreEqual(45, TalkCamera.FovBetween(45, 10, 0), 1e-3f);
        Assert.AreEqual(10, TalkCamera.FovBetween(45, 10, 1), 1e-3f);
        // half way in the picture's size, not in degrees
        float half = TalkCamera.FovBetween(45, 10, 0.5f);
        Assert.AreEqual((Mathf.Tan(22.5f * Mathf.Deg2Rad) + Mathf.Tan(5 * Mathf.Deg2Rad)) / 2, Mathf.Tan(half * 0.5f * Mathf.Deg2Rad), 1e-5f);
    }

    [Test]
    public void TheBlendsSwingRoundYouNotThroughYou()
    {
        var pivot = new Vector3(5, 1.4f, 5);
        var behind = pivot + new Vector3(0, 0.6f, -3.4f);
        var front = pivot + new Vector3(0.3f, -0.2f, 2.2f);
        Near(behind, TalkCamera.Arc(behind, front, pivot, 0));
        Near(front, TalkCamera.Arc(behind, front, pivot, 1));
        for (float k = 0; k <= 1; k += 0.05f)
        {
            var p = TalkCamera.Arc(behind, front, pivot, k);
            var flat = new Vector3(p.x - pivot.x, 0, p.z - pivot.z).magnitude;
            Assert.GreaterOrEqual(flat, 2.2f - 1e-3f, $"at {k:F2} the path comes within {flat:F2} m of you");
        }
    }

    [Test]
    public void InFrameIsThePicture()
    {
        var rot = Quaternion.identity;
        Assert.IsTrue(TalkCamera.InFrame(Vector3.zero, rot, 10, 16f / 9, new Vector3(0, 0, 3)));
        // 10° vertically: 0.26 m up at 3 m is at the edge (tan 5° × 3 = 0.262), 0.3 m isn't
        Assert.IsTrue(TalkCamera.InFrame(Vector3.zero, rot, 10, 16f / 9, new Vector3(0, 0.25f, 3)));
        Assert.IsFalse(TalkCamera.InFrame(Vector3.zero, rot, 10, 16f / 9, new Vector3(0, 0.3f, 3)));
        Assert.IsFalse(TalkCamera.InFrame(Vector3.zero, rot, 10, 16f / 9, new Vector3(0, 0, -3)), "behind");
    }

    const string ShotJson = @"{""c"":[-1.15,0.14,-11.3,0,330,0,10],""p"":{""1031"":[-2.8,-1.25,-8.8,120],""1041"":[-2.25,-1.25,-9,300]},
        ""d"":[2.1,30,1],""ev"":[[0,""m"",[-1.6,0.09,-10.75],29,0,[-1.45,0.09,-11.05],24.4],[2.8,""r"",[1.86,230.48,0],0,0],
        [2.8,""d"",[1.6,31,1],0],[2.8,""t"",1031,59.89],[3,""z"",20,2,1],[3.5,""d"",[1.8,33,1],1],[6,""d"",0,0]]}";

    [Test]
    public void ShotsReadAsTheGeneratorWritesThem()
    {
        var line = CampusTalks.ParseLine(JArray.Parse(@"[""ぎ、吟子ちゃん？"", null, ""mot_02_00550"", 1031, {}, null, " + ShotJson + "]"));
        Assert.IsNull(line.voice);
        var s = line.shot;
        Assert.IsNotNull(s);
        Near(new Vector3(-1.15f, 0.14f, -11.3f), s.position);
        Near(new Vector3(0, 330, 0), s.rotation);
        Assert.AreEqual(10, s.fov);
        Assert.AreEqual(2, s.poses.Count);
        Near(new Vector3(-2.25f, -1.25f, -9f), s.poses[1041].at);
        Assert.AreEqual(300, s.poses[1041].yaw);
        Near(new Vector3(2.1f, 30, 1), s.dof.Value);
        Assert.AreEqual("mrdtzdd", new string(s.events.Select(e => e.kind).ToArray()));
        var m = s.events[0];
        Assert.AreEqual(29, m.sec);
        Assert.AreEqual(24.4f, m.elapsed, Eps);
        Near(new Vector3(-1.45f, 0.09f, -11.05f), m.from.Value);
        Assert.IsFalse(m.linear);
        Assert.AreEqual(1031, s.events[3].cid);
        Assert.AreEqual(59.89f, s.events[3].value, Eps);
        Assert.IsTrue(s.events[4].linear);
        Assert.IsNull(s.events[6].dof, "off");
        // a line without a shot (a meeting's) reads as before
        Assert.IsNull(CampusTalks.ParseLine(JArray.Parse(@"[""a"", ""b"", ""m"", 1031, {}, ""vo""]")).shot);
    }

    [Test]
    public void TheStoryCameraPlaysALinesCommands()
    {
        var shot = CampusTalks.ParseShot(JObject.Parse(ShotJson));
        var story = new TalkCamera.Story();
        (int cid, float yaw)? turned = null;
        story.onTurn = (cid, yaw) => turned = (cid, yaw);
        var from = new Vector3(-1.45f, 0.09f, -11.05f);
        var to = new Vector3(-1.6f, 0.09f, -10.75f);
        story.Cut(shot);
        story.Advance(0);
        // the move the game seeks into: 24.4 s of its 29 already run at the message (OutQuad)
        Near(Vector3.Lerp(from, to, TalkCamera.Ease(24.4f / 29, false)), story.Position, 1e-4f, "seeked move");
        Assert.IsTrue(story.DofOn);
        Near(new Vector3(2.1f, 30, 1), story.Dof);
        for (int i = 0; i < 30; i++) story.Advance(0.1f); // 3.0 s
        Near(Vector3.Lerp(from, to, TalkCamera.Ease(27.4f / 29, false)), story.Position, 1e-4f, "3 s on");
        // at 2.8 s: the cut turn, the depth of field set, Kaho turning
        Assert.Less(Quaternion.Angle(Quaternion.Euler(1.86f, 230.48f, 0), story.Rotation), 0.01f);
        Near(new Vector3(1.6f, 31, 1), story.Dof);
        Assert.AreEqual((1031, 59.89f), turned);
        for (int i = 0; i < 10; i++) story.Advance(0.1f); // 4.0 s: the zoom half way (linear), the dof change half way (1 s, OutQuad)
        Assert.AreEqual(15, story.Fov, 1e-3f);
        Near(Vector3.Lerp(new Vector3(1.6f, 31, 1), new Vector3(1.8f, 33, 1), TalkCamera.Ease(0.5f, false)), story.Dof, 1e-3f, "dof half way");
        for (int i = 0; i < 30; i++) story.Advance(0.1f); // 7.0 s
        Near(to, story.Position, 1e-4f, "the move done");
        Assert.AreEqual(20, story.Fov, 1e-3f);
        Assert.IsFalse(story.DofOn, "the depth of field ended at 6 s");
        // a new line cuts to its own shot
        story.Cut(shot);
        story.Advance(0);
        Assert.Less(Quaternion.Angle(Quaternion.Euler(0, 330, 0), story.Rotation), 0.01f);
        Assert.AreEqual(10, story.Fov);
    }

    [Test]
    public void EveryTalkWithYouHasItsShots()
    {
        var talks = CampusTalks.For(1031);
        if (talks.source != "npcs-1031.json") Assert.Inconclusive($"no data/campus/npcs-1031.json ({talks.source})");
        var lines = talks.members.Where(m => m.cid != 1031).SelectMany(m => m.talks).SelectMany(t => t.lines).ToList();
        Assert.Greater(lines.Count, 100);
        Assert.IsTrue(lines.All(l => l.shot != null), $"{lines.Count(l => l.shot == null)} of {lines.Count} lines have no shot: run tools/make_campus_npcs.py");
        Assert.IsTrue(lines.All(l => l.shot.fov > 0));
        // a talk is placed on her (or, never shown, on you); one that shows neither of you keeps the walk's talk view
        // (one of Kaho's 136, 2026-12-28)
        int all = talks.members.Where(m => m.cid != 1031).Sum(m => m.talks.Count);
        int placed = talks.members.Where(m => m.cid != 1031).Sum(m => m.talks.Count(t => t.lines.Any(l => l.shot.poses.ContainsKey(m.cid) || l.shot.poses.ContainsKey(1031))));
        Assert.LessOrEqual(all - placed, 1, "more talks than before show neither of you");
    }

    [Test]
    public void EveryMeetingHasItsShots()
    {
        // #164: the members' own meetings (npcs-<cid>.json's "meet") carry their shots too, so a chat can be watched
        var files = System.IO.Directory.GetFiles(CampusTalks.DataDir, "npcs-*.json");
        if (files.Length == 0) Assert.Inconclusive("no data/campus/npcs-<cid>.json");
        int meetings = 0, lines = 0, shown = 0;
        foreach (var file in files)
        {
            int you = int.Parse(System.IO.Path.GetFileNameWithoutExtension(file).Substring("npcs-".Length));
            foreach (var n in JObject.Parse(System.IO.File.ReadAllText(file))["npcs"])
                foreach (var t in n["meet"] ?? new JArray())
                {
                    var ls = t["lines"].Select(CampusTalks.ParseLine).ToList();
                    meetings++;
                    lines += ls.Count;
                    Assert.IsTrue(ls.All(l => l.shot != null), $"a meeting in {file} has lines without shots: run tools/make_campus_npcs.py");
                    int her = (int)n["cid"];
                    if (ls.Any(l => l.shot.poses.ContainsKey(you) || l.shot.poses.ContainsKey(her))) shown++;
                }
        }
        Debug.Log($"{meetings} meetings, {lines} lines, each with its shot; {shown} show one of the two at least");
        Assert.Greater(meetings, 100);
        // (one that shows neither can't be placed, and isn't offered: none of 2026-12-29's)
        Assert.LessOrEqual(meetings - shown, 2, "more meetings than before show neither of the two");
    }
}

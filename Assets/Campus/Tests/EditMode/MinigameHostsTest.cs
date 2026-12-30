using System.IO;
using System.Linq;
using HasuCampus;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

/// <summary>
/// M10e's hosts without a scene (MinigameHosts): one for each minigame, who hosts for whom (her backup while you walk as
/// her), their composed lines (two or three, then a one-line invitation, Japanese and English, hers, unvoiced, each with an
/// expression her EmotionData has: inconclusive without the local store's 3d/emotions), and the walk's memory of who you've met.
///   node tools/run_unity.mjs -runTests -testPlatform EditMode -testFilter MinigameHostsTest \
///     -testResults "$PWD/out/minigame-hosts.xml" -logFile "$PWD/out/minigame-hosts.log"
/// </summary>
public class MinigameHostsTest
{
    [Test]
    public void OneHostForEachMinigame()
    {
        CollectionAssert.AreEquivalent(new[] { TeaParty.PlaceId, BoxParty.PlaceId, FishParty.PlaceId, RaftParty.PlaceId },
            MinigameHosts.All.Select(h => h.place));
        foreach (var h in MinigameHosts.All)
            Assert.AreEqual(h.parent, CampusPlaces.Of(h.place).parent, $"{h.place}'s host stands where its way out leads");
        Assert.AreEqual(2, MinigameHosts.In(CampusBootstrap.Campus).Count(), "the lake's two on the campus");
        // (more than two talk ranges apart, so each is the only one in reach by her)
        var lake = MinigameHosts.In(CampusBootstrap.Campus).Select(h => h.at).ToArray();
        Assert.Greater(UnityEngine.Vector3.Distance(lake[0], lake[1]), 2 * CampusBootstrap.TalkDistance);
    }

    [Test]
    public void WhoHosts()
    {
        var fishing = MinigameHosts.Of(FishParty.PlaceId);
        var rafting = MinigameHosts.Of(RaftParty.PlaceId);
        var tea = MinigameHosts.Of(TeaParty.PlaceId);
        var boxes = MinigameHosts.Of(BoxParty.PlaceId);
        Assert.AreEqual(1033, fishing.For(1031).cid, "Rurino fishes");
        Assert.AreEqual(1043, fishing.For(1033).cid, "Hime while you're Rurino");
        Assert.AreEqual(1042, rafting.For(1031).cid, "Kosuzu rafts");
        Assert.AreEqual(1032, rafting.For(1042).cid, "Sayaka while you're Kosuzu");
        Assert.AreEqual(1021, tea.For(1031).cid, "Kozue makes tea");
        Assert.IsNull(tea.backup, "Kozue isn't one you walk as");
        Assert.AreEqual(1031, boxes.For(1032).cid, "Kaho moves in");
        Assert.AreEqual(1032, boxes.For(1031).cid, "Sayaka while you're Kaho");
        Assert.AreEqual("Talk to Rurino · Go fishing", MinigameHosts.Prompt(fishing, fishing.For(1031)));
        Assert.AreEqual("Talk to Sayaka · Help Kaho move in", MinigameHosts.Prompt(boxes, boxes.For(1031)));
    }

    static MinigameHosts.Cast[] Casts => MinigameHosts.All.SelectMany(h => new[] { h.primary, h.backup }).Where(c => c != null).ToArray();

    [Test]
    public void TheirLines()
    {
        foreach (var cast in Casts)
        {
            Assert.That(cast.first.Length, Is.InRange(2, 3), $"{cast.name}'s first talk");
            Assert.AreEqual(1, cast.again.Length, $"{cast.name}'s invitation");
            foreach (var again in new[] { false, true })
            {
                var talk = MinigameHosts.Talk(cast, again);
                Assert.AreEqual((again ? cast.again : cast.first).Length, talk.lines.Count);
                foreach (var line in talk.lines)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(line.ja), $"{cast.name}: Japanese");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(line.en), $"{cast.name}: English");
                    Assert.AreEqual(0, line.speaker, $"{cast.name} says it");
                    Assert.IsNull(line.voice, "unvoiced");
                    Assert.IsNull(line.shot, "no story camera");
                    Assert.AreEqual(new[] { cast.cid }, line.cues.Keys.ToArray(), "her cue alone");
                    var cue = line.cues[cast.cid];
                    Assert.IsTrue(cue.shown);
                    Assert.IsNull(cue.motion, "she stays in her standing motion");
                    Assert.IsFalse(string.IsNullOrEmpty(cue.emotion));
                }
            }
        }
    }

    [Test]
    public void TheirExpressionsAreTheirs()
    {
        foreach (var cast in Casts)
        {
            var file = FaceRig.EmotionFile(FaceRig.EmotionDataOf(cast.cid));
            if (!File.Exists(file)) Assert.Inconclusive($"No {file}: the local store's 3d/emotions");
            var have = JObject.Parse(File.ReadAllText(file))["Emotions"].Select(e => (string)e["Name"]).ToHashSet();
            foreach (var say in cast.first.Concat(cast.again))
                Assert.IsTrue(have.Contains(say.emotion), $"{cast.name}'s EmotionData has {say.emotion}");
        }
    }

    [Test]
    public void FirstTalkThenInvitation()
    {
        var visits = new MinigameHosts.Visits();
        var boxes = MinigameHosts.Of(BoxParty.PlaceId);
        var kaho = boxes.For(1032);
        var sayaka = boxes.For(1031);
        Assert.IsFalse(visits.Met(boxes, kaho));
        visits.Meet(boxes, kaho);
        Assert.IsTrue(visits.Met(boxes, kaho), "Kaho's invitation next time");
        Assert.IsFalse(visits.Met(boxes, sayaka), "Sayaka hosting it is a first talk");
        Assert.IsFalse(visits.Met(MinigameHosts.Of(TeaParty.PlaceId), kaho), "another minigame is another host");
        Assert.IsFalse(new MinigameHosts.Visits().Met(boxes, kaho), "a new walk starts over");
    }
}

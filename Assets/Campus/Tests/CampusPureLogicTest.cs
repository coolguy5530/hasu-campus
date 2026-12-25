using System;
using System.IO;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Pure-C# unit tests that run both in Unity's Test Runner and offline on Linux via:
///   node tools/check_csharp.mjs --test
/// These tests must avoid UnityEngine native engine calls (GameObject, PlayerPrefs, SceneManager, etc.).
/// </summary>
[TestFixture, Category("Linux")]
public class CampusPureLogicTest
{
    static readonly int[] AllBudCids = { 1031, 1032, 1033, 1041, 1042, 1043, 1051, 1052 };

    [Test]
    public void Talks_LoadsAllEightBudsFromCommittedData()
    {
        var talks = CampusTalks.For(9999);
        Assert.AreEqual("npcs.json", talks.source);
        Assert.AreEqual(8, talks.members.Count, "expected The Buds' 8 members in data/campus/npcs.json");

        var cids = talks.members.Select(m => m.cid).OrderBy(x => x).ToArray();
        CollectionAssert.AreEqual(AllBudCids, cids);

        foreach (var m in talks.members)
        {
            Assert.IsFalse(string.IsNullOrEmpty(m.name), $"cid {m.cid}: missing English name");
            Assert.IsFalse(string.IsNullOrEmpty(m.ja), $"cid {m.cid}: missing Japanese name");
            Assert.IsFalse(string.IsNullOrEmpty(m.zone), $"cid {m.cid}: missing zone");
            Assert.IsFalse(string.IsNullOrEmpty(m.idle), $"cid {m.cid}: missing idle motion");
            Assert.IsTrue(m.talks.Count > 0, $"cid {m.cid} ({m.name}): expected at least one talk");
            Assert.IsTrue(m.parts != null && m.parts.Length > 0, $"cid {m.cid} ({m.name}): missing parts table");

            var firstTalk = m.talks[0];
            var link = CampusTalks.ReaderLink(m, firstTalk);
            Assert.IsTrue(link.StartsWith(CampusTalks.ReaderBase + "?story="), $"unexpected reader link: {link}");
            Assert.IsTrue(link.Contains($"&line={firstTalk.line}"), $"missing line query param: {link}");
        }
    }

    [TestCase(1031)]
    [TestCase(1032)]
    [TestCase(1033)]
    [TestCase(1041)]
    [TestCase(1042)]
    [TestCase(1043)]
    [TestCase(1051)]
    [TestCase(1052)]
    public void Talks_LoadsPerPlayerExchangesForEveryBud(int playerCid)
    {
        var talks = CampusTalks.For(playerCid);
        Assert.AreEqual($"npcs-{playerCid}.json", talks.source);
        Assert.AreEqual(8, talks.members.Count);

        var player = talks.Of(playerCid);
        Assert.IsNotNull(player);

        int otherWithPlayerLines = 0;
        foreach (var other in talks.members.Where(m => m.cid != playerCid))
        {
            Assert.IsTrue(other.talks.Count > 0, $"{player.name} -> {other.name}: expected talks");
            foreach (var t in other.talks)
            {
                Assert.IsTrue(t.lines.Count > 0);
                foreach (var line in t.lines)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(line.ja));
                    var speakerName = talks.NameOn(other, line);
                    Assert.IsFalse(string.IsNullOrEmpty(speakerName));
                    if (line.speaker == playerCid)
                    {
                        Assert.AreEqual(player.ja, speakerName);
                        otherWithPlayerLines++;
                    }
                    else if (line.speaker == 0)
                    {
                        Assert.AreEqual(other.ja, speakerName);
                    }
                }
            }
        }
        Assert.IsTrue(otherWithPlayerLines > 0, $"{player.name}: expected at least one exchange line spoken by player");
    }

    [Test]
    public void Talks_CoordinateConversionAndReaderLinkFallback()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "hasu-campus-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var prev = Environment.GetEnvironmentVariable("HASU_CAMPUS_DATA");
        try
        {
            File.WriteAllText(Path.Combine(tmp, "npcs.json"), @"{
  ""parts"": [[""105-ep01-part01""]],
  ""npcs"": [
    {
      ""cid"": 1031, ""name"": ""Kaho"", ""ja"": ""花帆"", ""zone"": ""gate"", ""idle"": ""mot_idle"",
      ""at"": [12.5, 1.25, -4.0], ""yaw"": 35.0,
      ""talks"": [{ ""p"": 0, ""l"": 42, ""lines"": [[""こんにちは"", ""Hello"", ""mot_a"", 0], [""やあ"", ""Hi"", ""mot_b"", 9999]] }]
    }
  ]
}");
            Environment.SetEnvironmentVariable("HASU_CAMPUS_DATA", tmp);
            var talks = CampusTalks.For(1031);
            Assert.AreEqual("npcs.json", talks.source);
            var kaho = talks.Of(1031);
            Assert.IsNotNull(kaho);
            // Browser glTF (x, y, z) -> Unity (-x, y, z), yaw -> -yaw
            Assert.AreEqual(-12.5f, kaho.at.x, 1e-5f);
            Assert.AreEqual(1.25f, kaho.at.y, 1e-5f);
            Assert.AreEqual(-4.0f, kaho.at.z, 1e-5f);
            Assert.AreEqual(-35.0f, kaho.yaw, 1e-5f);

            // Unknown speaker id falls back to the NPC's own Japanese name
            Assert.AreEqual("花帆", talks.NameOn(kaho, kaho.talks[0].lines[0]));
            Assert.AreEqual("花帆", talks.NameOn(kaho, kaho.talks[0].lines[1]));

            // Valid part vs out-of-range part fallback
            Assert.AreEqual(CampusTalks.ReaderBase + "?story=105-ep01-part01&line=42", CampusTalks.ReaderLink(kaho, kaho.talks[0]));
            Assert.AreEqual(CampusTalks.ReaderBase, CampusTalks.ReaderLink(kaho, new CampusTalks.Talk { part = -1, line = 1 }));
            Assert.AreEqual(CampusTalks.ReaderBase, CampusTalks.ReaderLink(kaho, new CampusTalks.Talk { part = 99, line = 1 }));
        }
        finally
        {
            Environment.SetEnvironmentVariable("HASU_CAMPUS_DATA", prev);
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Test]
    public void Rooms_TableHasElevenUniqueRoomsAndValidMetadata()
    {
        Assert.AreEqual(11, CampusRooms.All.Length);
        Assert.AreEqual(11, CampusRooms.All.Select(r => r.id).Distinct().Count(), "duplicate room id");
        Assert.AreEqual(11, CampusRooms.All.Select(r => r.cid).Distinct().Count(), "duplicate room cid");

        foreach (var r in CampusRooms.All)
        {
            Assert.AreSame(r, CampusRooms.Of(r.id));
            Assert.AreEqual($"3d_stage_{r.id}", r.Stage);
            Assert.AreEqual($"Go to {r.en}", r.GoLabel);
            Assert.IsTrue(r.wardrobe != null || r.spot.HasValue, $"room {r.id} ({r.en}) has neither wardrobe nor spot");
            Assert.IsTrue(r.reach >= CampusRooms.Reach, $"room {r.id} reach below default");
        }

        Assert.IsNull(CampusRooms.Of("99"));
        Assert.AreEqual("cloth_stand", CampusRooms.Of("12").wardrobe);
        Assert.AreEqual("cloth", CampusRooms.Of("32").wardrobe);
    }

    [Test]
    public void Rooms_SpotWardrobeBounds()
    {
        var spotRooms = CampusRooms.All.Where(r => r.spot.HasValue).ToArray();
        Assert.AreEqual(9, spotRooms.Length);
        foreach (var r in spotRooms)
        {
            var bounds = CampusRooms.Wardrobe(r, default);
            Assert.IsTrue(bounds.HasValue, $"room {r.id}: expected spot bounds");
            Assert.AreEqual(r.spot.Value.x, bounds.Value.center.x, 1e-5f);
            Assert.AreEqual(0.8f, bounds.Value.center.y, 1e-5f);
            Assert.AreEqual(r.spot.Value.y, bounds.Value.center.z, 1e-5f);
            Assert.AreEqual(0.4f, bounds.Value.size.x, 1e-5f);
            Assert.AreEqual(1.6f, bounds.Value.size.y, 1e-5f);
            Assert.AreEqual(0.4f, bounds.Value.size.z, 1e-5f);
        }

        Assert.IsNull(CampusRooms.Wardrobe(null, default));
    }

    [Test]
    public void Paths_RespectEnvironmentOverrides()
    {
        var prevWeb = Environment.GetEnvironmentVariable("HASU_WEB_READER");
        var prevData = Environment.GetEnvironmentVariable("HASU_CAMPUS_DATA");
        var prevStore = Environment.GetEnvironmentVariable("HASU_ASSET_STORE");
        try
        {
            Environment.SetEnvironmentVariable("HASU_WEB_READER", "/tmp/fake-web-reader");
            Environment.SetEnvironmentVariable("HASU_ASSET_STORE", null);
            Assert.AreEqual("/tmp/fake-web-reader", HasuPaths.Checkout);
            Assert.AreEqual(Path.Combine("/tmp/fake-web-reader", "public", "assets"), AssetStore.Root);

            Environment.SetEnvironmentVariable("HASU_ASSET_STORE", "/tmp/fake-store");
            Assert.AreEqual("/tmp/fake-store", AssetStore.Root);

            Environment.SetEnvironmentVariable("HASU_CAMPUS_DATA", "/tmp/fake-campus-data");
            Assert.AreEqual("/tmp/fake-campus-data", HasuPaths.CampusData);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HASU_WEB_READER", prevWeb);
            Environment.SetEnvironmentVariable("HASU_CAMPUS_DATA", prevData);
            Environment.SetEnvironmentVariable("HASU_ASSET_STORE", prevStore);
        }
    }
}

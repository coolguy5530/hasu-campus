using System.IO;
using System.Linq;
using HasuCampus;
using NUnit.Framework;

/// <summary>
/// The web player's concerts (#139, WebLive): what it fetches from the archive's bucket for a song, checked against the
/// local live store, which has the bucket's layout. Every concert the walk plays, every song: the files WebLive asks for
/// that must come are there (the motion chunks the index lists, over the song and one either side), the chunk under the
/// song's first second among them, and its helper bones and lips where the store has them. Inconclusive without the local
/// live store.
///   node tools/run_unity.mjs -runTests -testPlatform EditMode -testFilter WebLiveTest \
///     -testResults "$PWD/out/web-live.xml" -logFile "$PWD/out/web-live.log"
/// </summary>
public class WebLiveTest
{
    [Test]
    public void EverySongsFilesAreInTheStore()
    {
        var concerts = WebLive.Concerts.ToList();
        Assert.AreEqual(20, concerts.Count, "The Buds, the halls' twelve, the venues' seven");
        if (!concerts.All(LiveRecording.InStore)) Assert.Inconclusive("Not every concert is in the local live store");
        int songs = 0, files = 0;
        foreach (var id in concerts)
        {
            var rec = LiveRecording.Load(id);
            Assert.IsNotEmpty(rec.MotionChunks, $"{id}: the index lists its motion chunks");
            foreach (var song in rec.Songs)
            {
                var list = WebLive.SongFiles(rec, song.start, song.end, crowd: true);
                Assert.IsFalse(list.Any(f => f.rel == "expressions.json"), $"{id}: read with the index outside the web player, so not asked for");
                Assert.IsTrue(list.Any(f => f.rel == "audience.json" && !f.needed), $"{id}: the crowd's tracks where asked, if any");
                foreach (var (rel, needed) in list.Where(f => f.needed))
                    FileAssert.Exists(Path.Combine(rec.Directory, rel), $"{id} {song.titleEn ?? song.label}: a file it must fetch");
                string first = $"motion/chunk_{(int)((song.start + 1) / rec.ChunkSeconds):D4}.bin";
                Assert.IsTrue(list.Any(f => f.rel == first && f.needed), $"{id} {song.titleEn ?? song.label}: {first}, under its first second");
                foreach (var kind in new[] { "sub", "lip" })
                    foreach (var have in Directory.Exists(Path.Combine(rec.Directory, kind))
                                 ? Directory.GetFiles(Path.Combine(rec.Directory, kind), "chunk_????.bin").Select(Path.GetFileName)
                                 : Enumerable.Empty<string>())
                    {
                        int n = int.Parse(have.Substring(6, 4));
                        var (lo, hi) = rec.ChunkRange(song.start, song.end);
                        if (n >= lo && n <= hi) Assert.IsTrue(list.Any(f => f.rel == $"{kind}/{have}"), $"{id}: {kind}/{have} asked for");
                    }
                songs++;
                files += list.Count;
            }
        }
        TestContext.WriteLine($"{concerts.Count} concerts, {songs} songs, {files} files asked for in all");
    }

    [Test]
    public void PrivateMusicSaysWhy()
    {
        Assert.AreEqual("Hikari's music is private, so it isn't on the web.", PerformanceSong.PrivateOnWeb("Hikari"));
        Assert.IsNull(HasuPaths.AssetUrl("live/fes-20251228/audio.m4a"), "no page outside the web player");
        Assert.IsFalse(WebLive.Available);
    }
}

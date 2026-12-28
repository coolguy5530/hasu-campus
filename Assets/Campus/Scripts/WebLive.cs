using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace HasuCampus
{
    /// <summary>
    /// The Fes×LIVE concerts in the web player (#139, README "The web build"): their recordings come from the archive's
    /// bucket (live/&lt;id&gt;/, as the site's live viewer streams them), through URLs the page signs
    /// (HasuPaths.AssetUrl: window.hasuAssetUrl), never from the build's own files. Each is written into the player's
    /// in-memory file system where the Mac reads its local store (LiveRecording.StoreDirectory), so the shows read them
    /// as files there:
    /// - at the start (WebBoot, before the walk opens), every concert's index.json, and camera.json for those whose songs'
    ///   timelines play (the broadcast's switcher), about 0.7 MB in all: the places list their concerts from them;
    /// - when a song starts (LiveShow), its expressions.json and items.json, the crowd's tracks where the venue plays them
    ///   (audience.json and its timelines), and the motion, helper-bone and lip chunks the song spans, with one either side
    ///   (LiveRecording.ChunkRange; the motion chunks the index lists, the helper bones and lips where there are some),
    ///   with progress for the concert bar. The chunks go again when the show is left (Forget).
    /// The song's audio streams from the same folder's audio.m4a (WebAudioTrack). A page without window.hasuAssetUrl
    /// (hasu-web-reader's campus-full before #139) gets no concerts: none is offered.
    /// </summary>
    public static class WebLive
    {
        /// <summary>Downloads at once (the CDN speaks HTTP/2), and the seconds one may take (UnityWebRequest has no timeout).</summary>
        const int Parallel = 8, Timeout = 120;

        /// <summary>Every concert the walk plays, and those whose songs' own timelines play (their camera.json).</summary>
        public static IEnumerable<string> Concerts => new[] { BudsShow.LiveId }.Concat(HallConcerts.All.SelectMany(h => h.Lives)).Distinct();
        static IEnumerable<string> Lit => new[] { BudsShow.LiveId }.Concat(HallConcerts.All.SelectMany(h => h.Lit)).Distinct();

        static bool? available;

        /// <summary>Whether the page signs the bucket's files for the player (window.hasuAssetUrl): without it, no concerts.</summary>
        public static bool Available => (available ??= HasuPaths.Web && HasuPaths.AssetUrl("live/") != null);

        /// <summary>A concert's file's URL (a path in its folder), or null without a page to sign it.</summary>
        public static string Url(string liveId, string rel) => HasuPaths.AssetUrl($"live/{liveId}/{rel}");

        static string LocalPath(string liveId, string rel) => Path.Combine(LiveRecording.StoreDirectory(liveId), rel);

        /// <summary>The bytes fetched so far, as decoded (for the logs: the start's and each show's download).</summary>
        public static long Bytes { get; private set; }

        /// <summary>Every concert's index (and the lit ones' camera.json), into the file system; logged. Nothing without a page to sign them.</summary>
        public static IEnumerator FetchIndexes()
        {
            if (!Available) { Debug.Log("[campus] no window.hasuAssetUrl on the page: no concerts on the web"); yield break; }
            float t0 = Time.realtimeSinceStartup;
            long before = Bytes;
            var files = Concerts.Select(id => (id, "index.json", true)).Concat(Lit.Select(id => (id, "camera.json", false))).ToList();
            var failed = new List<string>();
            yield return Fetch(files, failed, null);
            Debug.Log($"[campus] concerts' indexes: {Concerts.Count(LiveRecording.InStore)} of {Concerts.Count()} " +
                      $"({(Bytes - before) / 1e6:F2} MB in {Time.realtimeSinceStartup - t0:F1} s)" +
                      (failed.Count > 0 ? $"; failed: {string.Join(", ", failed)}" : ""));
        }

        /// <summary>
        /// What a song needs besides its bundles and audio (the class's summary), into the file system: `progress` gets the
        /// files done, of how many, and the bytes; the error (a needed file that didn't come), or null. The JSON comes
        /// first (audience.json names the crowd's tracks), then the tracks and chunks, so the count only goes up. Once
        /// `cancelled` says so (the song ended or another began), the downloads under way are aborted and it stops
        /// without calling `done`.
        /// </summary>
        public static IEnumerator FetchSong(LiveRecording rec, float from, float to, bool crowd, Action<int, int, long> progress,
            Action<string> done, Func<bool> cancelled = null)
        {
            if (!Available) { done("no page to sign the archive's files"); yield break; }
            var all = SongFiles(rec, from, to, crowd);
            var json = all.Where(f => f.rel.EndsWith(".json")).Select(f => (rec.Id, f.rel, f.needed)).ToList();
            var failed = new List<string>();
            long start = Bytes;
            yield return Fetch(json, failed, null, cancelled);
            if (cancelled?.Invoke() == true) yield break;
            // the crowd's tracks (the timelines audience.json names: its own, LiveAudience leaves the stand-ins out), the chunks
            var rest = (crowd ? AudienceFiles(rec).Select(p => (rec.Id, p, false)) : Enumerable.Empty<(string, string, bool)>())
                .Concat(all.Where(f => !f.rel.EndsWith(".json")).Select(f => (rec.Id, f.rel, f.needed))).ToList();
            int count = 0;
            if (failed.Count == 0) yield return Fetch(rest, failed, () => progress?.Invoke(++count, rest.Count, Bytes - start), cancelled);
            if (cancelled?.Invoke() == true) yield break;
            done(failed.Count > 0 ? $"{failed.Count} of the recording's files didn't arrive ({failed[0]})" : null);
        }

        /// <summary>
        /// The files of a concert's folder a stretch of it needs (paths in the folder, and whether it must come: the motion
        /// chunks the index lists; the rest may be absent): its expressions and props (until read), the crowd's
        /// audience.json where asked, and each chunk of LiveRecording.ChunkRange's motion, helper bones and lips.
        /// </summary>
        public static List<(string rel, bool needed)> SongFiles(LiveRecording rec, float from, float to, bool crowd)
        {
            var files = new List<(string rel, bool needed)>();
            if (!rec.DetailsRead)
            {
                files.Add(("expressions.json", false));
                files.Add(("items.json", false));
            }
            if (crowd) files.Add(("audience.json", false));
            var (first, last) = rec.ChunkRange(from, to);
            for (int i = first; i <= last; i++)
            {
                string name = $"chunk_{i:D4}.bin";
                // (the motion chunks the index lists must come; a chunk without helper bones or lips has none)
                if (rec.MotionChunks.Contains(i)) files.Add(($"motion/{name}", true));
                files.Add(($"sub/{name}", false));
                files.Add(($"lip/{name}", false));
            }
            return files;
        }

        /// <summary>The crowd-track files a concert's audience.json names (not its borrowed stand-ins), not yet here.</summary>
        static IEnumerable<string> AudienceFiles(LiveRecording rec)
        {
            var file = Path.Combine(rec.Directory, "audience.json");
            if (!File.Exists(file)) yield break;
            JObject json;
            try { json = JObject.Parse(File.ReadAllText(file)); }
            catch (Exception e) { Debug.LogWarning($"[campus] {rec.Id}'s audience.json: {e.Message}"); yield break; }
            var borrowed = new HashSet<string>((json["standIns"] as JObject)?.Properties().Select(p => p.Name) ?? Enumerable.Empty<string>());
            if (!(json["timelines"] is JObject map)) yield break;
            foreach (var p in map.Properties())
                if (p.Value.Type == JTokenType.String && !borrowed.Contains(p.Name) && !File.Exists(Path.Combine(rec.Directory, (string)p.Value)))
                    yield return (string)p.Value;
        }

        /// <summary>A concert's chunks out of the file system (the show is left): its index and the rest stay.</summary>
        public static void Forget(LiveRecording rec)
        {
            if (!HasuPaths.Web || rec == null) return;
            foreach (var kind in new[] { "motion", "sub", "lip" })
            {
                var dir = Path.Combine(rec.Directory, kind);
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception e) { Debug.LogWarning($"[campus] {rec.Id}'s {kind} chunks: {e.Message}"); }
            }
        }

        /// <summary>
        /// Files into the file system, a few at once, each tried twice; one already there is skipped, and a 404 counts as
        /// absent (failed only where `needed`). `each` after every file. Once `cancelled` says so, those under way are
        /// aborted and it stops.
        /// </summary>
        static IEnumerator Fetch(IList<(string id, string rel, bool needed)> files, List<string> failed, Action each, Func<bool> cancelled = null)
        {
            var queue = new Queue<(string id, string rel, bool needed, int tries)>(files.Select(f => (f.id, f.rel, f.needed, 0)));
            var running = new List<((string id, string rel, bool needed, int tries) f, UnityWebRequestAsyncOperation op)>();
            while (queue.Count > 0 || running.Count > 0)
            {
                while (running.Count < Parallel && queue.Count > 0)
                {
                    var f = queue.Dequeue();
                    var url = Url(f.id, f.rel);
                    if (File.Exists(LocalPath(f.id, f.rel))) { each?.Invoke(); continue; }
                    if (url == null) { failed.Add(f.rel); each?.Invoke(); continue; }
                    var req = UnityWebRequest.Get(url);
                    req.timeout = Timeout;
                    running.Add((f, req.SendWebRequest()));
                }
                yield return null;
                if (cancelled?.Invoke() == true)
                {
                    foreach (var (_, op) in running)
                    {
                        op.webRequest.Abort();
                        op.webRequest.Dispose();
                    }
                    yield break;
                }
                for (int i = running.Count - 1; i >= 0; i--)
                {
                    var (f, op) = running[i];
                    if (!op.isDone) continue;
                    running.RemoveAt(i);
                    using var req = op.webRequest;
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        var data = req.downloadHandler.data;
                        var to = LocalPath(f.id, f.rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.WriteAllBytes(to, data);
                        Bytes += data.Length;
                        each?.Invoke();
                    }
                    else if (req.responseCode == 404)
                    {
                        // (not in the bucket: a chunk without helper bones, a concert without camera.json)
                        if (f.needed) { failed.Add($"{f.id}/{f.rel}: not in the archive"); Debug.LogWarning($"[campus] {f.id}/{f.rel}: not in the archive"); }
                        each?.Invoke();
                    }
                    else if (f.tries == 0) queue.Enqueue((f.id, f.rel, f.needed, 1));
                    else
                    {
                        Debug.LogWarning($"[campus] {f.id}/{f.rel}: {req.error}");
                        if (f.needed || f.rel.EndsWith(".json")) failed.Add($"{f.id}/{f.rel}: {req.error}");
                        each?.Invoke();
                    }
                }
            }
        }
    }
}

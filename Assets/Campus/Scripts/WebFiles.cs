using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace HasuCampus
{
    /// <summary>
    /// The web player's small files (M12w, README "The web build"): tools/package_web.py lists them in
    /// StreamingAssets/files.json, each with its size, a hash of its content and whether it's lazy (a place's own collision
    /// mesh, fetched when the place is first entered). They're copied into the player's in-memory file system at
    /// HasuPaths.WebRoot, where the walk reads them as files. Each fetched file is also kept in the browser (Unity's
    /// persistentDataPath, IndexedDB) under its hash, so a later visit reads it from there and fetches only what changed:
    /// the URLs carry a signature that changes every visit, so the browser's own HTTP cache never matches.
    /// </summary>
    public static class WebFiles
    {
        [Serializable] public class Entry { public string path; public long size; public string hash; public bool lazy; }
        [Serializable] class Listing { public Entry[] files; }

        /// <summary>Downloads at once: the CDN speaks HTTP/2, so many share one connection (at 16, 100 ms of latency held 1,623 files to 33 s).</summary>
        static readonly int Parallel = HasuPaths.WebOption("parallel", 32);
        /// <summary>
        /// Seconds one file may take before it counts as failed (and is tried again): UnityWebRequest has no timeout of its
        /// own, so one stalled request held the loading at the same percentage for good. (The whole request, not idle
        /// time: the largest file is 11 MB.)
        /// </summary>
        const int Timeout = 300;

        static readonly Dictionary<string, Entry> ByPath = new Dictionary<string, Entry>();

        public static IEnumerable<Entry> All => ByPath.Values;
        static string Cache => Path.Combine(Application.persistentDataPath, "hasu-files");
        static string Target(Entry e) => Path.Combine(HasuPaths.WebRoot, e.path);

        /// <summary>Whether a path in the in-memory file system (under HasuPaths.WebRoot) is one of files.json's, fetched or not.</summary>
        public static bool Listed(string path)
        {
            var root = HasuPaths.WebRoot + "/";
            path = path.Replace('\\', '/');
            return path.StartsWith(root, StringComparison.Ordinal) && ByPath.ContainsKey(path.Substring(root.Length));
        }

        /// <summary>files.json; the error, or null.</summary>
        public static IEnumerator LoadListing(Action<string> done)
        {
            using var req = UnityWebRequest.Get(HasuPaths.Url("files.json"));
            req.timeout = Timeout;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { done(req.error); yield break; }
            ByPath.Clear();
            foreach (var e in JsonUtility.FromJson<Listing>(req.downloadHandler.text).files) ByPath[e.path] = e;
            done(null);
        }

        /// <summary>
        /// The files into the in-memory file system: from the browser's copy where it has one with the same hash, else
        /// fetched, a few at once. `progress` gets the bytes done after each; those that fail go to `failed`. `timed`, it logs
        /// where they came from and how long each source took (StartUp).
        /// </summary>
        public static IEnumerator Fetch(IEnumerable<Entry> files, List<Entry> failed, Action<long> progress, bool timed = false)
        {
            var queue = new Queue<Entry>();
            int there = 0, kept = 0;
            long keptBytes = 0, fetchedBytes = 0;
            double from = StartUp.Now();
            foreach (var e in files)
            {
                if (File.Exists(Target(e))) { there++; progress(e.size); continue; }
                if (FromCache(e)) { kept++; keptBytes += e.size; progress(e.size); continue; }
                queue.Enqueue(e);
            }
            double reading = StartUp.Now() - from;
            int asked = queue.Count;
            from = StartUp.Now();
            var running = new List<(Entry e, UnityWebRequestAsyncOperation op)>();
            while (queue.Count > 0 || running.Count > 0)
            {
                while (running.Count < Parallel && queue.Count > 0)
                {
                    var e = queue.Dequeue();
                    var req = UnityWebRequest.Get(HasuPaths.Url(e.path));
                    req.timeout = Timeout;
                    running.Add((e, req.SendWebRequest()));
                }
                yield return null;
                for (int i = running.Count - 1; i >= 0; i--)
                {
                    var (e, op) = running[i];
                    if (!op.isDone) continue;
                    running.RemoveAt(i);
                    using var req = op.webRequest;
                    if (req.result != UnityWebRequest.Result.Success) { failed.Add(e); Debug.LogWarning($"[campus] {e.path}: {req.error}"); continue; }
                    Store(e, req.downloadHandler.data);
                    fetchedBytes += e.size;
                    progress(e.size);
                }
            }
            if (!timed || StartUp.IsOver) yield break;
            double fetching = StartUp.Now() - from;
            Debug.Log($"[campus] start: files: {there + kept + asked} ({there} there already; {kept} from the browser's copy, " +
                $"{keptBytes / 1e6:F1} MB in {reading:F1} s; {asked - failed.Count} of {asked} fetched, {fetchedBytes / 1e6:F1} MB in " +
                $"{fetching:F1} s{(fetching > 0 && fetchedBytes > 0 ? $", {fetchedBytes / 1e6 / fetching:F1} MB/s" : "")})");
        }

        /// <summary>
        /// A listed lazy file (a place's collision mesh) into the file system if it isn't there yet, tried twice; nothing
        /// for a file that isn't listed or is there already.
        /// </summary>
        public static IEnumerator Ensure(string path)
        {
            if (!ByPath.TryGetValue(path, out var e) || File.Exists(Target(e))) yield break;
            var failed = new List<Entry>();
            yield return Fetch(new[] { e }, failed, _ => { });
            if (failed.Count > 0) { failed.Clear(); yield return Fetch(new[] { e }, failed, _ => { }); }
        }

        static bool FromCache(Entry e)
        {
            if (string.IsNullOrEmpty(e.hash)) return false;
            var kept = Path.Combine(Cache, e.hash);
            try
            {
                if (!File.Exists(kept) || new FileInfo(kept).Length != e.size) return false;
                Write(Target(e), File.ReadAllBytes(kept));
                return true;
            }
            catch (Exception x) { Debug.LogWarning($"[campus] {e.path}: the browser's copy didn't read ({x.Message})"); return false; }
        }

        static void Store(Entry e, byte[] data)
        {
            Write(Target(e), data);
            if (string.IsNullOrEmpty(e.hash)) return;
            // (a full or refused store only costs the next visit a fetch)
            try { Write(Path.Combine(Cache, e.hash), data); }
            catch (Exception x) { Debug.LogWarning($"[campus] {e.path}: not kept in the browser ({x.Message})"); }
        }

        static void Write(string to, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.WriteAllBytes(to, data);
        }
    }
}

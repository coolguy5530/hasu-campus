using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace HasuCampus
{
    /// <summary>
    /// The web player's small files (M12w, README "The web build"): tools/package_web.py lists them in
    /// StreamingAssets/files.json, each with its size, a hash of its content and whether it's lazy (a place's own collision
    /// mesh, fetched when the place is first entered) or for later (what the walk doesn't read before its first place: the
    /// voices, the costumes' faces, the crowds, the scenarios; fetched once the walk is up, FetchLater, or when something
    /// asks for one first, EnsureAll). They're copied into the player's in-memory file system at HasuPaths.WebRoot, where
    /// the walk reads them as files. Each fetched file is also kept in the browser (Unity's persistentDataPath, IndexedDB)
    /// under its hash, so a later visit reads it from there and fetches only what changed: the URLs carry a signature that
    /// changes every visit, so the browser's own HTTP cache never matches.
    /// </summary>
    public static class WebFiles
    {
        [Serializable] public class Entry { public string path; public long size; public string hash; public bool lazy; public bool later; }
        [Serializable] class Listing { public Entry[] files; }

        /// <summary>Downloads at once: the CDN speaks HTTP/2, so many share one connection (at 16, 100 ms of latency held 1,623 files to 33 s).</summary>
        static readonly int Parallel = HasuPaths.WebOption("parallel", 32);
        /// <summary>
        /// The files for later's downloads at once: fewer than the start's, so the members' bundles, fetched meanwhile, keep
        /// part of the line; enough that the round trips of 3,000-odd small files don't set the pace over the CDN.
        /// </summary>
        static readonly int LaterParallel = HasuPaths.WebOption("laterParallel", 8);
        /// <summary>Read from the browser's copy between two frames, in bytes (the files for later come while she walks).</summary>
        const long ReadPerFrame = 8 << 20;
        /// <summary>
        /// Seconds one file may take before it counts as failed (and is tried again): UnityWebRequest has no timeout of its
        /// own, so one stalled request held the loading at the same percentage for good. (The whole request, not idle
        /// time: the largest file is 11 MB.)
        /// </summary>
        const int Timeout = 300;

        static readonly Dictionary<string, Entry> ByPath = new Dictionary<string, Entry>();
        /// <summary>The files on their way (paths in files.json), whoever asked: a second ask waits for the first.</summary>
        static readonly HashSet<string> Coming = new HashSet<string>();

        public static IEnumerable<Entry> All => ByPath.Values;
        static string Cache => Path.Combine(Application.persistentDataPath, "hasu-files");
        static string Target(Entry e) => Path.Combine(HasuPaths.WebRoot, e.path);

        /// <summary>A path in the in-memory file system as files.json has it (under HasuPaths.WebRoot), or null for one outside it.</summary>
        static string Key(string path)
        {
            var root = HasuPaths.WebRoot + "/";
            path = path.Replace('\\', '/');
            return path.StartsWith(root, StringComparison.Ordinal) ? path.Substring(root.Length) : null;
        }

        /// <summary>Whether a path in the in-memory file system (under HasuPaths.WebRoot) is one of files.json's, fetched or not.</summary>
        public static bool Listed(string path) => Key(path) is string key && ByPath.ContainsKey(key);

        /// <summary>The listed files in a folder of the in-memory file system whose names start with `name` (all of them for ""), fetched or not.</summary>
        public static IEnumerable<string> Under(string folder, string name = "")
        {
            if (!(Key(folder) is string dir)) return Enumerable.Empty<string>();
            dir = dir.TrimEnd('/') + "/";
            return ByPath.Keys.Where(k => k.StartsWith(dir + name, StringComparison.Ordinal) && k.IndexOf('/', dir.Length) < 0)
                .Select(k => Path.Combine(HasuPaths.WebRoot, k)).ToList();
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
        /// fetched, `parallel` at once (else Parallel). One on its way for another caller is waited for, not fetched again.
        /// `progress` gets the bytes done after each; those that fail go to `failed`. `timed`, it logs where they came from
        /// and how long each source took (StartUp).
        /// </summary>
        public static IEnumerator Fetch(IEnumerable<Entry> files, List<Entry> failed, Action<long> progress, bool timed = false, int parallel = 0)
        {
            var queue = new Queue<Entry>();
            int there = 0, kept = 0;
            long keptBytes = 0, fetchedBytes = 0, read = 0;
            double from = StartUp.Now();
            foreach (var e in files)
            {
                if (File.Exists(Target(e))) { there++; progress(e.size); continue; }
                if (!Coming.Contains(e.path) && FromCache(e))
                {
                    kept++; keptBytes += e.size; progress(e.size);
                    if ((read += e.size) >= ReadPerFrame) { read = 0; yield return null; }
                    continue;
                }
                queue.Enqueue(e);
            }
            double reading = StartUp.Now() - from;
            int asked = queue.Count;
            from = StartUp.Now();
            // (those this call started, which count against `parallel`, and those another caller had on their way)
            var running = new List<(Entry e, bool mine)>();
            int mine = 0;
            while (queue.Count > 0 || running.Count > 0)
            {
                while (mine < (parallel > 0 ? parallel : Parallel) && queue.Count > 0)
                {
                    var e = queue.Dequeue();
                    if (Coming.Contains(e.path)) { running.Add((e, false)); continue; }
                    if (File.Exists(Target(e))) { progress(e.size); continue; } // (come for another caller meanwhile)
                    StartFetch(e);
                    running.Add((e, true));
                    mine++;
                }
                yield return null;
                for (int i = running.Count - 1; i >= 0; i--)
                {
                    var (e, ours) = running[i];
                    if (Coming.Contains(e.path)) continue;
                    running.RemoveAt(i);
                    if (ours) mine--;
                    if (!File.Exists(Target(e))) { failed.Add(e); continue; }
                    if (ours) fetchedBytes += e.size;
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
        /// A listed lazy file (a place's collision mesh), or one for later, into the file system if it isn't there yet
        /// (`path` as files.json has it), tried twice; nothing for a file that isn't listed or is there already.
        /// </summary>
        public static IEnumerator Ensure(string path) => EnsureAll(new[] { Path.Combine(HasuPaths.WebRoot, path) });

        /// <summary>
        /// Listed files (paths in the in-memory file system) into it if they aren't there yet, all at once, each tried
        /// twice; nothing for those that aren't listed or are there already. A file still missing after that leaves its
        /// reader without it, as on the Mac.
        /// </summary>
        public static IEnumerator EnsureAll(IEnumerable<string> paths)
        {
            var wanted = paths.Select(Key).Where(k => k != null && ByPath.ContainsKey(k)).Select(k => ByPath[k])
                .Where(e => !File.Exists(Target(e))).ToList();
            if (wanted.Count > 0) yield return FetchTwice(wanted, new List<Entry>());
        }

        /// <summary>Fetch, then those that failed once more; what failed both times is left in `failed`.</summary>
        static IEnumerator FetchTwice(List<Entry> files, List<Entry> failed, int parallel = 0)
        {
            yield return Fetch(files, failed, _ => { }, parallel: parallel);
            if (failed.Count == 0) yield break;
            var again = failed.ToArray();
            failed.Clear();
            yield return Fetch(again, failed, _ => { }, parallel: parallel);
        }

        static bool laterAsked;

        /// <summary>
        /// The files for later (files.json's `later`), once the walk is up: from the browser's copy or fetched,
        /// LaterParallel at once, each tried twice; those something asked for first (EnsureAll) aren't fetched again. Logs
        /// when they're all in. Once a visit.
        /// </summary>
        public static IEnumerator FetchLater()
        {
            if (laterAsked) yield break;
            laterAsked = true;
            var later = ByPath.Values.Where(e => e.later).ToList();
            double from = StartUp.Now();
            var failed = new List<Entry>();
            yield return FetchTwice(later, failed, LaterParallel);
            Debug.Log($"[campus] web files: the {later.Count} for later in at {StartUp.Now():F1} s ({later.Sum(e => e.size) / 1e6:F0} MB in " +
                $"{StartUp.Now() - from:F1} s{(failed.Count > 0 ? $"; {failed.Count} failed, fetched again when asked for" : "")})");
        }

        /// <summary>
        /// One file's download started, and stored when it arrives (or its failure logged) by the request itself, so a
        /// caller stopped meanwhile leaves nothing on its way for good: whoever waits for it sees it leave Coming.
        /// </summary>
        static void StartFetch(Entry e)
        {
            Coming.Add(e.path);
            var req = UnityWebRequest.Get(HasuPaths.Url(e.path));
            req.timeout = Timeout;
            req.SendWebRequest().completed += _ =>
            {
                Coming.Remove(e.path);
                try
                {
                    if (req.result == UnityWebRequest.Result.Success) Store(e, req.downloadHandler.data);
                    else Debug.LogWarning($"[campus] {e.path}: {req.error}");
                }
                catch (Exception x) { Debug.LogWarning($"[campus] {e.path}: not stored ({x.Message})"); }
                finally { req.Dispose(); }
            };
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

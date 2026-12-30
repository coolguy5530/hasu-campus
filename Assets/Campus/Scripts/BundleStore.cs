using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace HasuCampus
{
    /// <summary>
    /// The game's own iOS asset bundles, loaded at run time from the local dump (never part of the project): the
    /// manifest (tools/make_manifest.py → campus_manifest.json, git-ignored) lists each asset's bundle and the bundles
    /// it depends on. The game puts 2 bytes before each bundle's UnityFS header, which the load skips (an offset).
    /// A bundle shared by several assets loads once, and is counted: Release unloads what no loaded asset still uses
    /// (one place at a time: stage 38's 226 bundles go while you're in a room, the costumes' shaders stay).
    /// </summary>
    public static class BundleStore
    {
        [Serializable] class Group { public string name; public string main; public string[] files; }
        [Serializable] class Manifest { public string outDir; public Group[] groups; }

        static Manifest manifest;
        static readonly Dictionary<string, AssetBundle> Loaded = new Dictionary<string, AssetBundle>();
        /// <summary>How many LoadGroup calls not yet released use each bundle file.</summary>
        static readonly Dictionary<string, int> Users = new Dictionary<string, int>();
        /// <summary>
        /// Loads under way. The request, not the coroutine that started it, says when one's done: a coroutine stopped
        /// mid-load (its object destroyed, as a test's teardown does) leaves its load to finish, and the next caller takes it.
        /// </summary>
        static readonly Dictionary<string, AssetBundleCreateRequest> Pending = new Dictionary<string, AssetBundleCreateRequest>();
        /// <summary>
        /// How many of a group's bundles the web player has downloading at once (the page's ?ahead=N overrides it, for
        /// timing: 1 is the old one at a time).
        /// </summary>
        static readonly int Ahead = HasuPaths.WebOption("ahead", 32);
        /// <summary>The web player's downloads under way, kept the same way.</summary>
        static readonly Dictionary<string, UnityWebRequestAsyncOperation> Fetching = new Dictionary<string, UnityWebRequestAsyncOperation>();
        /// <summary>The web player's bundles whose assets are loaded already (#119's preload, once each).</summary>
        static readonly HashSet<AssetBundle> Preloaded = new HashSet<AssetBundle>();
        /// <summary>The web player's bundles whose materials WebShaders has seen (once each).</summary>
        static readonly HashSet<AssetBundle> Fixed = new HashSet<AssetBundle>();
        /// <summary>The web player's bundle downloads so far: how many, and their bytes (StartUp's lines).</summary>
        static int fetched;
        static ulong fetchedBytes;

        /// <summary>The manifest's path: HASU_CAMPUS_MANIFEST, else campus_manifest.json beside Assets/ (HasuPaths.Project).</summary>
        public static string ManifestPath =>
            (HasuPaths.Packaged ? null : Environment.GetEnvironmentVariable("HASU_CAMPUS_MANIFEST"))
            ?? Path.Combine(HasuPaths.Project, "campus_manifest.json");

        static Manifest Load()
        {
            if (manifest != null) return manifest;
            if (!File.Exists(ManifestPath)) throw new FileNotFoundException("no bundle manifest: run tools/make_manifest.py", ManifestPath);
            manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
            // (a player's names its bundles relative to its StreamingAssets, and has no out/ of its own)
            if (HasuPaths.Packaged)
            {
                // (the web player's are URLs: its bundles aren't copied into its file system)
                Func<string, string> whole = HasuPaths.Web ? HasuPaths.Url : HasuPaths.Unpack;
                foreach (var g in manifest.groups)
                {
                    g.main = whole(g.main);
                    for (int i = 0; i < g.files.Length; i++) g.files[i] = whole(g.files[i]);
                }
                manifest.outDir = Path.Combine(HasuPaths.Writable, "out");
            }
            return manifest;
        }

        /// <summary>Where probes write their pictures and logs.</summary>
        public static string OutDir => Load().outDir;

        public static bool Has(string name) => Array.Exists(Load().groups, g => g.name == name);

        /// <summary>How many bundles are loaded now.</summary>
        public static int LoadedCount => Loaded.Count;

        /// <summary>
        /// Load an asset's bundles (its own last), then hand over its own bundle; null if any failed. During the start
        /// (StartUp) it logs how long the group took and, in the web player, what it downloaded.
        /// </summary>
        public static IEnumerator LoadGroup(string name, Action<AssetBundle> done, Scene owner = default)
        {
            if (!StartUp.IsOver) done = Timed(name, done);
            var g = Array.Find(Load().groups, x => x.name == name);
            if (g == null)
            {
                Debug.LogWarning($"[campus] {name}: not in the bundle manifest");
                done(null);
                yield break;
            }
            // A generated scene may disappear during a load, on failure, or when the walk is
            // destroyed. Give it exactly the references it acquired, including a partial group.
            int acquired = 0;
            void Unloaded(Scene scene)
            {
                if (scene != owner) return;
                SceneManager.sceneUnloaded -= Unloaded;
                Release(g, acquired);
            }
            bool scoped = owner.IsValid();
            if (scoped) SceneManager.sceneUnloaded += Unloaded;
            for (int i = 0; i < g.files.Length; i++)
            {
                var f = g.files[i];
                WebProgress.Report(i / (float)g.files.Length); // (the walk's start, in the web player: the step that's downloading)
                if (scoped && !HasuPaths.Web && !File.Exists(f)) { done(null); yield break; }
                Users[f] = Users.TryGetValue(f, out var n) ? n + 1 : 1;
                acquired++;
                if (Loaded.ContainsKey(f)) continue;
                if (HasuPaths.Web)
                {
                    // (the next few of the group's downloads under way while this one is waited for: one at a time, stage
                    // 38's 226 took most of a minute of the CDN's round trips before the walk could start)
                    // (no more than Ahead under way in all, whoever started them: several places' and members' loads overlap)
                    for (int k = i + 1; k < Math.Min(g.files.Length, i + Ahead) && Fetching.Count < Ahead; k++)
                        if (!Loaded.ContainsKey(g.files[k]) && !Fetching.ContainsKey(g.files[k])) StartFetch(g.files[k]);
                    yield return Fetch(f);
                    continue;
                }
                // (one load per file: Unity refuses a second copy of a bundle, so a load under way is waited for)
                if (!Pending.TryGetValue(f, out var req)) Pending[f] = req = AssetBundle.LoadFromFileAsync(f, 0, PrefixOf(f));
                while (!req.isDone) yield return null;
                if (!Pending.Remove(f)) continue; // (another caller took it)
                if (req.assetBundle == null) Debug.LogWarning($"[campus] bundle failed: {f}");
                else Loaded[f] = req.assetBundle;
            }
            // (in the web player too, wherever it goes: a bundle still failing after Fetch's tries leaves what it holds
            // missing for good, which drew as a campus with its ground and buildings gone, or a member never built while
            // her pin stayed on the map; the caller releases the group, as for any null)
            if ((scoped || HasuPaths.Web) && !Array.TrueForAll(g.files, Loaded.ContainsKey))
            {
                if (HasuPaths.Web) Debug.LogWarning($"[campus] {name}: {Array.FindAll(g.files, f => !Loaded.ContainsKey(f)).Length} of its {g.files.Length} bundles didn't load");
                done(null);
                yield break;
            }
            WebProgress.Report(1f);
            Loaded.TryGetValue(g.main, out var b);
            if (HasuPaths.Web)
            {
                // (once the whole group is in: a material loaded before the bundles of its textures and shader keeps them
                // missing for good, and drew white)
                foreach (var f in g.files)
                    if (Loaded.TryGetValue(f, out var each) && each != null && Fixed.Add(each)) WebShaders.Fix(each);
                if (b != null && b.isStreamedSceneAssetBundle) yield return PreloadFor(g);
                // the place's own collision mesh, fetched on its first visit (CampusColliders reads it next)
                var place = g.name.StartsWith("3d_stage_") ? g.name.Substring("3d_stage_".Length) : g.name;
                yield return CampusColliders.Fetch(place);
                yield return WebFiles.EnsureAll(Companions(g.name));
            }
            done(b);
        }

        /// <summary>
        /// The small files a group's things read as they're made, which the web player fetches after the start (WebFiles,
        /// files.json's `later`): a costume's face and avatar, and her emotion data with its blink (FaceRig, LivePerformer);
        /// a stage's crowd (CampusCrowd).
        /// </summary>
        static IEnumerable<string> Companions(string group)
        {
            if (group.StartsWith("3d_costume_"))
            {
                yield return FaceRig.FacePath(group);
                yield return LivePerformer.AvatarPath(group);
                if (FaceRig.EmotionDataOf(CampusBootstrap.CharacterOf(group)) is string emotion) yield return FaceRig.EmotionFile(emotion);
            }
            else if (group.StartsWith("3d_stage_"))
                foreach (var f in WebFiles.Under(CampusCrowd.Folder, group + "_")) yield return f;
        }

        /// <summary>A bundle's download started and listed in Fetching, for Fetch (or a later caller) to take.</summary>
        static UnityWebRequestAsyncOperation StartFetch(string url)
        {
            // (kept in the browser by Unity's bundle cache, keyed by the file's name, itself a hash of the game's content:
            // a later visit loads it from there, whatever the signature on the URL)
            var name = url.Split('?')[0];
            name = name.Substring(name.LastIndexOf('/') + 1);
            var request = UnityWebRequestAssetBundle.GetAssetBundle(url, new CachedAssetBundle(name, Hash128.Compute(name)), 0);
            request.timeout = 300; // (none by default: a stalled fetch would hold the place's load for good)
            return Fetching[url] = request.SendWebRequest();
        }

        /// <summary>
        /// `done`, logging first how long the group took from now and what was downloaded meanwhile (a quick one isn't
        /// logged; the start loads its groups one at a time, so that's the group's own).
        /// </summary>
        static Action<AssetBundle> Timed(string name, Action<AssetBundle> done)
        {
            double from = StartUp.Now();
            int fetchedBefore = fetched;
            ulong bytesBefore = fetchedBytes;
            return b =>
            {
                double took = StartUp.Now() - from;
                if (!StartUp.IsOver && took >= 0.05)
                    Debug.Log($"[campus] start: bundles {name}: {took:F1} s" + (HasuPaths.Web
                        ? $", {fetched - fetchedBefore} downloaded ({(fetchedBytes - bytesBefore) / 1e6:F1} MB)" : ""));
                done(b);
            };
        }

        /// <summary>
        /// One bundle into the web player: fetched from its URL (the game's prefix is gone: tools/package_web.py), tried
        /// twice, as a fetch now and then fails with "Unknown Error" (M12w).
        /// </summary>
        static IEnumerator Fetch(string url)
        {
            for (int attempt = 0; attempt < 2 && !Loaded.ContainsKey(url); attempt++)
            {
                if (!Fetching.TryGetValue(url, out var op)) op = StartFetch(url);
                while (!op.isDone) yield return null;
                // (only the caller that finds its own request still listed takes it: another waiting on the same one
                // never touches it, and on a failure goes round to the taker's retry or a try of its own)
                if (!Fetching.TryGetValue(url, out var listed) || listed != op) continue;
                Fetching.Remove(url);
                using var req = op.webRequest;
                var bundle = req.result == UnityWebRequest.Result.Success ? DownloadHandlerAssetBundle.GetContent(req) : null;
                if (bundle != null) { Loaded[url] = bundle; fetched++; fetchedBytes += req.downloadedBytes; }
                else Debug.LogWarning($"[campus] bundle failed ({req.error}): {url}");
            }
            // (a caller whose last turn was another's request waits for that one's retry to finish)
            while (!Loaded.ContainsKey(url) && Fetching.TryGetValue(url, out var pending) && !pending.isDone) yield return null;
        }

        /// <summary>
        /// #119: in the web player a scene from the game's bundles never finishes opening while its objects wait for their
        /// meshes' and textures' data to be read in the background (TimeSliceAwakeFromLoadQueue); everything in the scene's
        /// other bundles loaded at once first leaves nothing to wait for.
        /// </summary>
        static IEnumerator PreloadFor(Group g)
        {
            int n = 0;
            foreach (var f in g.files)
                if (Loaded.TryGetValue(f, out var other) && other != null && !other.isStreamedSceneAssetBundle && Preloaded.Add(other))
                {
                    n += other.LoadAllAssets().Length;
                    if (n > 2000) { n = 0; yield return null; }
                }
        }

        /// <summary>How many bytes come before the UnityFS header (the game's 2-byte prefix, or none).</summary>
        static ulong PrefixOf(string file)
        {
            var head = new byte[9];
            using (var s = File.OpenRead(file)) s.Read(head, 0, head.Length);
            return Encoding.ASCII.GetString(head, 2, 7) == "UnityFS" ? 2UL : 0UL;
        }

        /// <summary>
        /// Done with an asset loaded by LoadGroup (once per load): its bundles that nothing else loaded uses any more are
        /// unloaded with everything made from them, so destroy its instances first (at least a frame before: Destroy
        /// waits for the frame's end).
        /// </summary>
        public static void Release(string name)
        {
            var g = Array.Find(Load().groups, x => x.name == name);
            if (g != null) Release(g, g.files.Length);
        }

        static void Release(Group g, int count)
        {
            // (downloads started ahead for files this load never reached, and that no load uses: stopped and freed, rather
            // than left finished in Fetching with their bundles loaded)
            for (int i = count; i < g.files.Length; i++)
            {
                var f = g.files[i];
                if (Users.ContainsKey(f) || !Fetching.TryGetValue(f, out var op)) continue;
                Fetching.Remove(f);
                op.webRequest.Abort();
                op.webRequest.Dispose();
            }
            for (int i = 0; i < count; i++)
            {
                var f = g.files[i];
                if (!Users.TryGetValue(f, out var n)) continue;
                if (n > 1) { Users[f] = n - 1; continue; }
                Users.Remove(f);
                if (Loaded.TryGetValue(f, out var b) && b != null) { Preloaded.Remove(b); Fixed.Remove(b); b.Unload(true); }
                Loaded.Remove(f);
            }
        }

        public static void UnloadAll()
        {
            foreach (var b in Loaded.Values) if (b != null) b.Unload(true);
            foreach (var op in Fetching.Values) { op.webRequest.Abort(); op.webRequest.Dispose(); }
            Fetching.Clear();
            Loaded.Clear();
            Preloaded.Clear();
            Fixed.Clear();
            Users.Clear();
        }
    }
}

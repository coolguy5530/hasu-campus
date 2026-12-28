using System;
using System.IO;

namespace HasuCampus
{
    /// <summary>
    /// Where the campus walk finds what it shares with hasu-web-reader (github.com/coolguy5530/hasu-web-reader): its main
    /// checkout (HASU_WEB_READER, else ~/github/hasu-web-reader: the game dump, the bundle index, the asset store) and
    /// the campus walk's data (npcs.json and the per-player npcs-&lt;cid&gt;.json: HASU_CAMPUS_DATA, else this repo's own
    /// data/campus, made by tools/make_campus_npcs.py).
    ///
    /// A player build (the Mac app, README "Building the Mac app") has no project folder, checkout or cache: it reads
    /// copies of the pieces it uses from its StreamingAssets, laid out as on this machine (tools/package_mac.py):
    /// project/ (Local/, data/campus, the manifest), hasu-web-reader/ and cache/. It ignores the environment.
    ///
    /// The web player (M12w, README "The web build") has the same layout behind its StreamingAssets URL, written by
    /// tools/package_web.py. WebBoot copies its small files into the player's in-memory file system at Root before the walk
    /// starts, so they read as files here; the bundles stay behind their URLs (Url), which BundleStore fetches.
    /// </summary>
    public static class HasuPaths
    {
#if UNITY_EDITOR
        public static readonly bool Packaged = false;
#else
        public static readonly bool Packaged = true;
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
        public static readonly bool Web = true;
#else
        public static readonly bool Web = false;
#endif
        /// <summary>Where the web player's copies of the small files live in its in-memory file system (WebBoot).</summary>
        public const string WebRoot = "/hasu";

        /// <summary>This project's folder, read once on the main thread at start (Application.dataPath can't be read off it).</summary>
        static string project = Directory.GetCurrentDirectory();
        /// <summary>A player's StreamingAssets (the web player: WebRoot), and a folder it may write to; the web player's URL.</summary>
        static string packed = "", writable = "", url = "";

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            packed = Web ? WebRoot : UnityEngine.Application.streamingAssetsPath;
            url = UnityEngine.Application.streamingAssetsPath;
            writable = UnityEngine.Application.persistentDataPath;
            project = Packaged ? Path.Combine(packed, "project")
                : Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
        }

        /// <summary>This project's folder (a player: its copy in StreamingAssets).</summary>
        public static string Project => project;

        /// <summary>A file in the project's git-ignored Local/ (the setup tools' output, README "Setting up").</summary>
        public static string Local(params string[] parts) => Path.Combine(project, "Local", Path.Combine(parts));

        /// <summary>A path a player's manifest names relative to its StreamingAssets, made whole; others as they are.</summary>
        public static string Unpack(string path) => Path.IsPathRooted(path) ? path : Path.Combine(packed, path);

        /// <summary>
        /// A path the web player's manifest names relative to its StreamingAssets, as a URL, with the page's query for its
        /// asset URLs (Plugins/WebGL/HasuWeb.jslib: a CDN's prefix signature), if it gives one.
        /// </summary>
        public static string Url(string path)
        {
            var u = url.TrimEnd('/') + "/" + path.Replace('\\', '/');
            if (query == null) query = PageQuery();
            return query.Length == 0 ? u : u + (u.Contains("?") ? "&" : "?") + query;
        }

        static string query;

        /// <summary>A number from the web page's own query (?name=N), for timing runs; `fallback` elsewhere or without it.</summary>
        public static int WebOption(string name, int fallback)
        {
            if (!Web || !Uri.TryCreate(UnityEngine.Application.absoluteURL, UriKind.Absolute, out var page)) return fallback;
            var q = page.Query.TrimStart('?');
            foreach (var kv in q.Split('&'))
            {
                var p = kv.Split('=');
                if (p.Length == 2 && p[0] == name && int.TryParse(p[1], out var n) && n > 0) return n;
            }
            return fallback;
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern string HasuAssetQuery();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern string HasuAssetUrl(string path);
        static string PageQuery() => (HasuAssetQuery() ?? "").TrimStart('?', '&');
        static string PageAssetUrl(string path) => HasuAssetUrl(path);
#else
        static string PageQuery() => "";
        static string PageAssetUrl(string path) => null;
#endif

        /// <summary>
        /// The web player: a URL for a file in the archive's bucket (a path such as "live/fes-20251228/audio.m4a"), signed by
        /// the page as the site signs its own (window.hasuAssetUrl, Plugins/WebGL/HasuWeb.jslib), or null where the page
        /// gives none (and outside the web player). #139: the concerts' recordings and audio come from there (WebLive).
        /// </summary>
        public static string AssetUrl(string bucketPath)
        {
            var u = PageAssetUrl(bucketPath);
            return string.IsNullOrEmpty(u) ? null : u;
        }

        /// <summary>
        /// Whether a file is there to read: on the disk, or in the web player listed in files.json though not fetched yet
        /// (a lazy one: a place's collision mesh, fetched when the place is first entered, WebFiles).
        /// </summary>
        public static bool Here(string path) => File.Exists(path) || Web && WebFiles.Listed(path);

        /// <summary>Where a player writes what the editor writes to out/ (its pictures and logs).</summary>
        public static string Writable => writable;

        public static string Checkout =>
            Packaged ? Path.Combine(packed, "hasu-web-reader")
            : Environment.GetEnvironmentVariable("HASU_WEB_READER")
              ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "github", "hasu-web-reader");

        /// <summary>HASU_CAMPUS_DATA, else this repo's data/campus.</summary>
        public static string CampusData =>
            (Packaged ? null : Environment.GetEnvironmentVariable("HASU_CAMPUS_DATA")) ?? Path.Combine(project, "data", "campus");

        /// <summary>The private copies shared by the walk's worktrees on this machine (a player: its own copy).</summary>
        static string Cache => Packaged ? Path.Combine(packed, "cache")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "hasu-campus");

        /// <summary>A local recording or folder of shots takes precedence over the private
        /// copy shared by the walk's worktrees on this machine.</summary>
        internal static string PerformanceMedia(string name)
        {
            var local = Local(name);
            if (File.Exists(local) || Directory.Exists(local)) return local;
            return Path.Combine(Cache, name);
        }
    }
}

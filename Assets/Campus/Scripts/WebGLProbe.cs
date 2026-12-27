using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace HasuCampus
{
    /// <summary>
    /// The M12w spike: can a WebGL player draw the game's own bundles? It fetches a folder of bundles over HTTP (made by
    /// tools/webgl_probe.py: the 2-byte prefix already stripped, a probe.json listing each group's files), opens stage 38's
    /// scene and spawns one costume where the walk starts, then logs one "[probe] report" line: what loaded, which
    /// materials' shaders this device can't run, the texture formats and whether the device takes them, the memory, the
    /// errors. View(i) frames the pictures (the page calls it through SendMessage; WebGLProbeTest in the editor).
    /// In a player the folder is the page's ?bundles= (relative to the page), in the editor bundlesUrl.
    /// </summary>
    public class WebGLProbe : MonoBehaviour
    {
        [Serializable] class Group { public string name, main; public string[] files; }
        [Serializable] class Listing { public Group[] groups; }

        [Serializable]
        public class Report
        {
            public string platform, graphics;
            public int bundles, bundlesFailed, materials;
            public long bytes;
            public float loadSeconds;
            public List<string> unsupportedShaders = new List<string>();
            public List<string> textureFormats = new List<string>();
            public long allocatedMB, reservedMB;
            public int errors;
            public List<string> firstErrors = new List<string>();
            public float frameMs;
        }

        public string bundlesUrl;
        public Report report;
        public bool Ready { get; private set; }
        public Camera Cam { get; private set; }
        public GameObject Costume { get; private set; }

        // where the walk starts (CampusBootstrap.start, startYaw), facing -z
        static readonly Vector3 StandAt = new Vector3(-4f, -1.22f, 30f);
        static readonly (Vector3 at, Vector3 look)[] Views =
        {
            (StandAt + new Vector3(0f, 1.45f, -1.6f), StandAt + new Vector3(0f, 1.35f, 0f)),  // her face
            (StandAt + new Vector3(0f, 1.1f, -3.2f), StandAt + new Vector3(0f, 0.85f, 0f)),   // all of her
            (StandAt + new Vector3(1.5f, 2.2f, 4f), StandAt + new Vector3(0f, 1f, -12f)),      // the campus past her
        };

        /// <summary>How long a scene may take to open before the probe reports without it.</summary>
        const float SceneWait = 60f;

        readonly List<AssetBundle> loaded = new List<AssetBundle>();

        void Awake()
        {
            report = new Report { platform = Application.platform.ToString(), graphics = SystemInfo.graphicsDeviceVersion };
            Application.logMessageReceived += OnLog;
            Cam = new GameObject("ProbeCamera").AddComponent<Camera>();
            Cam.nearClipPlane = 0.05f;
            Cam.farClipPlane = 2000f;
            Cam.fieldOfView = 35f;
            View(0);
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            if (Cam != null) Destroy(Cam.gameObject);
            if (Costume != null) Destroy(Costume);
            foreach (var b in loaded) if (b != null) b.Unload(true);
        }

        void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            report.errors++;
            if (report.firstErrors.Count < 25) report.firstErrors.Add(message.Length > 300 ? message.Substring(0, 300) : message);
        }

        /// <summary>View(i) from the page (its SendMessage passes a string).</summary>
        public void ShowView(string i) => View(int.Parse(i));

        /// <summary>Frame view i (0 her face, 1 all of her, 2 the campus past her).</summary>
        public void View(int i)
        {
            var v = Views[Mathf.Clamp(i, 0, Views.Length - 1)];
            Cam.transform.position = v.at;
            Cam.transform.LookAt(v.look);
        }

        IEnumerator Start()
        {
            string root = bundlesUrl;
            bool sync = false, preload = false;
            if (string.IsNullOrEmpty(root))
            {
                var page = new Uri(Application.absoluteURL);
                sync = page.Query.Contains("sync=1");
                preload = page.Query.Contains("preload=1");
                var q = page.Query.TrimStart('?').Split('&').Select(p => p.Split('=')).FirstOrDefault(p => p[0] == "bundles");
                root = new Uri(page, (q != null && q.Length > 1 ? Uri.UnescapeDataString(q[1]) : "bundles") + "/").ToString();
            }
            if (!root.EndsWith("/")) root += "/";
            Debug.Log($"[probe] bundles from {root}");
            float t0 = Time.realtimeSinceStartup;

            Listing listing;
            using (var req = UnityWebRequest.Get(root + "probe.json"))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Debug.LogError($"[probe] no probe.json: {req.error}"); Finish(); yield break; }
                listing = JsonUtility.FromJson<Listing>(req.downloadHandler.text);
            }

            var mains = new Dictionary<string, AssetBundle>();
            foreach (var g in listing.groups)
            {
                foreach (var f in g.files)
                {
                    if (mains.ContainsKey(f)) continue;
                    using var req = UnityWebRequestAssetBundle.GetAssetBundle(root + f);
                    yield return req.SendWebRequest();
                    report.bundles++;
                    report.bytes += (long)req.downloadedBytes;
                    var b = req.result == UnityWebRequest.Result.Success ? DownloadHandlerAssetBundle.GetContent(req) : null;
                    if (b == null) { report.bundlesFailed++; Debug.LogError($"[probe] bundle {f} ({g.name}) failed: {req.error}"); continue; }
                    loaded.Add(b);
                    mains[f] = b;
                    if (report.bundles % 25 == 0) Debug.Log($"[probe] {report.bundles} bundles, {report.bytes >> 20} MB, {Time.realtimeSinceStartup - t0:F1} s");
                }
            }
            Debug.Log($"[probe] all {report.bundles} bundles ({report.bundlesFailed} failed), {Time.realtimeSinceStartup - t0:F1} s");

            // the costume first: a scene that never opens still leaves her to look at
            foreach (var g in listing.groups.OrderBy(x => mains.TryGetValue(x.main, out var m) && m.isStreamedSceneAssetBundle))
            {
                if (!mains.TryGetValue(g.main, out var main)) continue;
                if (main.isStreamedSceneAssetBundle)
                {
                    if (preload)
                    {
                        // #119: the scene's integration (TimeSliceAwakeFromLoadQueue) never finished in the WebGL player;
                        // everything it uses loaded at once first, so nothing is left to read and upload in the background
                        int n = 0;
                        foreach (var b in loaded) if (!b.isStreamedSceneAssetBundle) n += b.LoadAllAssets().Length;
                        Debug.Log($"[probe] preloaded {n} assets, {Time.realtimeSinceStartup - t0:F1} s");
                    }
                    var path = main.GetAllScenePaths()[0];
                    Debug.Log($"[probe] opening {path}");
                    // (#119: in the WebGL player this stops at 90 %, its activation; a sync load, the page's ?sync=1, hangs it
                    // there, for tools/webgl_probe_stack.mjs to read where)
                    if (sync) { SceneManager.LoadScene(path, LoadSceneMode.Additive); yield return null; yield return null; }
                    else
                    {
                        var op = SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);
                        float opened = Time.realtimeSinceStartup;
                        while (!op.isDone && Time.realtimeSinceStartup - opened < SceneWait) yield return null;
                    }
                    if (!SceneManager.GetSceneByPath(path).isLoaded) { Debug.LogError($"[probe] the scene didn't open"); continue; }
                    Debug.Log($"[probe] scene open, {Time.realtimeSinceStartup - t0:F1} s");
                    var scene = SceneManager.GetSceneByPath(path);
                    SceneManager.SetActiveScene(scene);
                    foreach (var c in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>(true))) c.gameObject.SetActive(false);
                }
                else
                {
                    var prefab = main.GetAllAssetNames().Select(n => main.LoadAsset<GameObject>(n)).FirstOrDefault(x => x != null);
                    if (prefab == null) { Debug.LogError($"[probe] {g.name}: no prefab"); continue; }
                    Costume = Instantiate(prefab, StandAt, Quaternion.Euler(0f, 180f, 0f));
                    foreach (var a in Costume.GetComponentsInChildren<Animator>(true)) a.fireEvents = false;
                    Debug.Log($"[probe] {g.name} spawned, {Time.realtimeSinceStartup - t0:F1} s");
                }
            }
            report.loadSeconds = Time.realtimeSinceStartup - t0;

            Debug.Log("[probe] drawing");
            // a few frames for the shaders to compile (the errors they log land in the report)
            for (int i = 0; i < 10; i++) yield return null;
            float s = 0f;
            for (int i = 0; i < 60; i++) { yield return null; s += Time.unscaledDeltaTime; }
            report.frameMs = s / 60f * 1000f;
            Finish();
        }

        void Finish()
        {
            var mats = new HashSet<Material>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
                foreach (var r in SceneManager.GetSceneAt(i).GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
                    foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
            report.materials = mats.Count;
            report.unsupportedShaders = mats.Where(m => m.shader == null || !m.shader.isSupported)
                .Select(m => m.shader == null ? "(none)" : m.shader.name).GroupBy(n => n)
                .Select(g => $"{g.Key} ×{g.Count()}").ToList();
            report.textureFormats = Resources.FindObjectsOfTypeAll<Texture2D>().GroupBy(t => t.format)
                .Select(g => $"{g.Key} ×{g.Count()}{(SystemInfo.SupportsTextureFormat(g.Key) ? "" : " (not on this device)")}").ToList();
            report.allocatedMB = Profiler.GetTotalAllocatedMemoryLong() >> 20;
            report.reservedMB = Profiler.GetTotalReservedMemoryLong() >> 20;
            Debug.Log("[probe] report " + JsonUtility.ToJson(report));
            Ready = true;
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace HasuCampus
{
    /// <summary>
    /// The web player's first scene (M12w, README "The web build"): it copies the small files of the packaged layout
    /// (tools/package_web.py's StreamingAssets/files.json: the manifest, Local/, data/campus, the site's pieces) from its
    /// StreamingAssets URL into the player's in-memory file system at HasuPaths.WebRoot, so the walk reads them as files as
    /// the Mac app does, then opens the walk (the build's second scene). The bundles stay behind their URLs (BundleStore).
    /// Outside the web player it opens the walk at once.
    /// </summary>
    public class WebBoot : MonoBehaviour
    {
        [Serializable] class Entry { public string path; public long size; }
        [Serializable] class Listing { public Entry[] files; }

        /// <summary>Downloads at once: enough to keep the connection busy, few enough not to queue the browser.</summary>
        const int Parallel = 8;

        string status = "Loading the campus…";
        long done, total;

        IEnumerator Start()
        {
            if (!HasuPaths.Web) { SceneManager.LoadScene(1); yield break; }
            Listing listing;
            using (var req = UnityWebRequest.Get(HasuPaths.Url("files.json")))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { status = $"Couldn't load the campus ({req.error})."; yield break; }
                listing = JsonUtility.FromJson<Listing>(req.downloadHandler.text);
            }
            foreach (var e in listing.files) total += e.size;
            var queue = new Queue<Entry>(listing.files);
            var running = new List<(Entry e, UnityWebRequestAsyncOperation op)>();
            int failed = 0;
            while (queue.Count > 0 || running.Count > 0)
            {
                while (running.Count < Parallel && queue.Count > 0)
                {
                    var e = queue.Dequeue();
                    running.Add((e, UnityWebRequest.Get(HasuPaths.Url(e.path)).SendWebRequest()));
                }
                yield return null;
                for (int i = running.Count - 1; i >= 0; i--)
                {
                    var (e, op) = running[i];
                    if (!op.isDone) continue;
                    running.RemoveAt(i);
                    using var req = op.webRequest;
                    if (req.result != UnityWebRequest.Result.Success) { failed++; Debug.LogWarning($"[campus] {e.path}: {req.error}"); continue; }
                    var to = Path.Combine(HasuPaths.WebRoot, e.path);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.WriteAllBytes(to, req.downloadHandler.data);
                    done += e.size;
                }
                status = $"Loading the campus… {done * 100 / Math.Max(total, 1)}%";
            }
            Debug.Log($"[campus] web files: {listing.files.Length - failed} of {listing.files.Length}, {total / 1e6:F0} MB");
            WebShaders.ConfigurePipeline();
            SceneManager.LoadScene(1);
        }

        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height), status, style);
        }
    }
}

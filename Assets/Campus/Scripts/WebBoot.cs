using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HasuCampus
{
    /// <summary>
    /// The web player's first scene (M12w, README "The web build"): it copies the small files the walk reads before its
    /// first place (WebFiles: all of files.json but the lazy ones and those for later, which the walk fetches once it's
    /// up) into the player's in-memory file system, so the walk reads
    /// them as files as the Mac app does, then opens the walk (the build's second scene). The bundles stay behind their URLs
    /// (BundleStore). It logs "[campus] loading N% of M MB" every 5% for the page around it (hasu-web-reader's
    /// campus-full), and doesn't open the walk with a file missing. Then the Fes×LIVE concerts' indexes, from the archive's
    /// bucket where the page signs its files (WebLive, #139). Outside the web player it opens the walk at once. Its steps
    /// are timed (StartUp).
    /// </summary>
    public class WebBoot : MonoBehaviour
    {
        string status = "Loading the campus…";
        long done, total;
        /// <summary>The last percentage logged for the page.</summary>
        int logged = -1;

        IEnumerator Start()
        {
            if (!HasuPaths.Web) { SceneManager.LoadScene(1); yield break; }
            string error = null;
            yield return WebFiles.LoadListing(e => error = e);
            if (error != null)
            {
                status = $"Couldn't load the campus ({error}). Reload the page to try again.";
                StartUp.Over($"files.json failed ({error})");
                yield break;
            }
            StartUp.Step("files.json read");
            var boot = WebFiles.All.Where(e => !e.lazy && !e.later).ToArray();
            total = boot.Sum(e => e.size);
            // every file once, then once more for those that failed
            var failed = new List<WebFiles.Entry>();
            yield return WebFiles.Fetch(boot, failed, Progress, timed: true);
            if (failed.Count > 0)
            {
                var again = failed.ToArray();
                failed.Clear();
                yield return WebFiles.Fetch(again, failed, Progress, timed: true);
            }
            if (failed.Count > 0)
            {
                status = $"Couldn't load the campus: {failed.Count} of its files didn't arrive ({failed[0].path}). Reload the page to try again.";
                Debug.LogError($"[campus] web files: {failed.Count} failed, the first {failed[0].path}");
                StartUp.Over("the start's files failed");
                yield break;
            }
            var later = WebFiles.All.Where(e => e.later).ToArray();
            Debug.Log($"[campus] web files: {boot.Length} of {WebFiles.All.Count()} ({total / 1e6:F0} MB; {later.Length}, " +
                $"{later.Sum(e => e.size) / 1e6:F0} MB, once the walk is up; the rest when their places are entered)");
            StartUp.Step("the start's files in");
            // the concerts' indexes from the archive's bucket, where the page signs its files (#139): the places list their
            // concerts from them, and the rest of a song's recording comes when it starts (WebLive)
            status = "Loading the concerts…";
            yield return WebLive.FetchIndexes();
            StartUp.Step("the concerts' indexes in");
            WebShaders.ConfigurePipeline();
            SceneManager.LoadScene(1);
        }

        void Progress(long bytes)
        {
            done += bytes;
            int percent = (int)(done * 100 / Math.Max(total, 1));
            status = $"Loading the campus… {percent}%";
            if (percent / 5 != logged / 5) { logged = percent; Debug.Log($"[campus] loading {percent}% of {total / 1e6:F0} MB"); }
        }

        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height), status, style);
        }
    }
}

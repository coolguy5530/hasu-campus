using System.Collections;
using System.IO;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// The M12w spike's "before": WebGLProbe in the editor on the iOS bundles (tools/webgl_probe.py --platform ios, which
/// lays them out in Build/WebGLProbe/bundles-ios), the same three views the WebGL player's pictures take, into
/// out/webgl-spike-editor-&lt;folder&gt;-view&lt;i&gt;.png, and its report into the log. Ignored without that folder.
///   node tools/run_unity.mjs -runTests -testPlatform PlayMode -testFilter WebGLProbeTest \
///     -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"
/// </summary>
public class WebGLProbeTest : CampusPlayModeTest
{
    WebGLProbe probe;

    [UnityTest, Timeout(900000)]
    public IEnumerator IosBundlesInTheEditor()
    {
        // HASU_PROBE_BUNDLES picks another folder (bundles-android: does the scene open from Android data at all?)
        var folder = System.Environment.GetEnvironmentVariable("HASU_PROBE_BUNDLES") ?? "bundles-ios";
        var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Build", "WebGLProbe", folder));
        if (!File.Exists(Path.Combine(dir, "probe.json"))) Assert.Ignore($"no {dir}: run tools/webgl_probe.py --platform ios");
        var go = new GameObject("WebGLProbe");
        go.SetActive(false);
        probe = go.AddComponent<WebGLProbe>();
        probe.bundlesUrl = new System.Uri(dir + "/").AbsoluteUri;
        go.SetActive(true);
        yield return Until(() => probe.Ready, 20000, "the probe finished");
        Assert.AreEqual(0, probe.report.bundlesFailed, "every bundle loaded");
        Assert.AreEqual(0, probe.report.errors, "no errors (the scene opened): " + string.Join(" | ", probe.report.firstErrors));
        Assert.IsNotNull(probe.Costume, "the costume spawned");
        for (int i = 0; i < 3; i++)
        {
            probe.View(i);
            yield return null;
            Shot(probe.Cam, $"webgl-spike-editor-{folder}-view{i}", 1280, 720);
        }
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (probe != null) Object.Destroy(probe.gameObject);
        yield return null;
        for (int i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (s.path.Contains("3d_stage_")) yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(s);
        }
    }
}

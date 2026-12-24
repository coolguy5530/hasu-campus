using System.Collections;
using HasuCampus;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public abstract class CampusPlayModeTest
{
    /// <summary>The HUD's off-screen texture when CAMPUS_HUD_SHOTS=1, released in TearDown; null otherwise.</summary>
    protected RenderTexture ui;

    protected RenderTexture HudTarget(CampusHud hud, int w = 1280, int h = 720)
    {
        if (!CampusPictures.HudShots) return null;
        if (ui != null) { ui.Release(); Object.Destroy(ui); }
        hud.Panel.targetTexture = ui = new RenderTexture(w, h, 24);
        return ui;
    }

    protected static void Shot(Camera cam, string name, int w = 960, int h = 720, System.Action<Texture2D> check = null) =>
        CampusPictures.Shot(cam, name, w, h, check: check);

    /// <summary>
    /// Take down what the test built, so a test after it in the same run starts clean (members left standing fired their
    /// motions' AnimationEvents into the next test). The bundles stay loaded: MagicaCloth doesn't recover after
    /// AssetBundle.UnloadAllAssetBundles, and BundleStore loads each once.
    /// </summary>
    [UnityTearDown]
    public IEnumerator TearDown()
    {
        ClipRecorder.EndAll();
        CampusBootstrap.VirtualStick = null;
        CampusBootstrap.VirtualRun = false;
        Time.timeScale = 1;
        Time.captureFramerate = 0;
        foreach (var b in Object.FindObjectsOfType<CampusBootstrap>())
        {
            if (b.Hud != null && b.Hud.Panel != null) b.Hud.Panel.targetTexture = null;
            Object.Destroy(b.gameObject);
        }
        if (ui != null) { ui.Release(); Object.Destroy(ui); ui = null; }
        foreach (var c in Object.FindObjectsOfType<Camera>()) Object.Destroy(c.gameObject);
        // CampusBootstrap.OnDestroy unloads its place and destroys the members.
        for (int i = 0; i < 5; i++) yield return null;
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded && scene.path.StartsWith("Assets/school-resources")) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}

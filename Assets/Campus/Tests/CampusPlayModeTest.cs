using System.Collections;
using System.IO;
using HasuCampus;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public abstract class CampusPlayModeTest
{
    protected static void Shot(Camera cam, string name, int w = 960, int h = 720)
    {
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        Directory.CreateDirectory(BundleStore.OutDir);
        var path = Path.Combine(BundleStore.OutDir, name + ".png");
        File.WriteAllBytes(path, tex.EncodeToPNG());
        rt.Release();
        Object.Destroy(rt);
        Object.Destroy(tex);
        Debug.Log("CAMPUS wrote " + path);
    }

    /// <summary>
    /// Take down what the test built, so a test after it in the same run starts clean (members left standing fired their
    /// motions' AnimationEvents into the next test). The bundles stay loaded: MagicaCloth doesn't recover after
    /// AssetBundle.UnloadAllAssetBundles, and BundleStore loads each once.
    /// </summary>
    [UnityTearDown]
    public IEnumerator TearDown()
    {
        CampusBootstrap.VirtualStick = null;
        CampusBootstrap.VirtualRun = false;
        Time.timeScale = 1;
        Time.captureFramerate = 0;
        var boot = Object.FindObjectOfType<CampusBootstrap>();
        if (boot != null)
        {
            foreach (var m in boot.Members) if (m != null) Object.Destroy(m.gameObject);
            if (boot.Player != null) Object.Destroy(boot.Player.gameObject);
            Object.Destroy(boot.gameObject);
        }
        if (Camera.main != null) Object.Destroy(Camera.main.gameObject);
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.path.StartsWith("Assets/school-resources")) yield return SceneManager.UnloadSceneAsync(scene);
        }
        for (int i = 0; i < 5; i++) yield return null;
        LogAssert.ignoreFailingMessages = false;
    }
}

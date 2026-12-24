using System.IO;
using HasuCampus;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// A clip for a PR (CLAUDE.md: PRs show the change on video): every frame a camera draws, as numbered JPEGs in
/// out/clips/&lt;name&gt;/, which tools/make_clip.py joins into out/clips/&lt;name&gt;.mp4. The test sets
/// Time.captureFramerate (30), so a clip runs at game speed however slowly the run goes.
///
/// While it records, the camera draws into a texture of its own, so what it draws itself comes along (the rooms' menu
/// is a canvas on that camera). Each frame is read at the start of the next one: the clip runs one frame behind. With
/// CAMPUS_HUD_SHOTS=1 the HUD's panel (CampusPictures.DrawHud) is drawn over each frame. Frames the camera drew elsewhere
/// (a test's picture borrowing it) are left out, and so are those while `pause` says so (a place loading).
///   var clip = ClipRecorder.Begin("walk", cam);  ...  clip.End();
/// </summary>
[DefaultExecutionOrder(-10000)]
public class ClipRecorder : MonoBehaviour
{
    const int W = 1280, H = 720;
    Camera cam;
    RenderTexture rt, before;
    RenderTexture hud;
    string dir;
    int frames;
    bool drawn;
    System.Func<bool> pause;

    /// <summary>Start recording a camera; hud is the HUD panel's texture to draw over it (only with CAMPUS_HUD_SHOTS=1).</summary>
    public static ClipRecorder Begin(string name, Camera cam, RenderTexture hud = null, System.Func<bool> pause = null)
    {
        var dir = Path.Combine(BundleStore.OutDir, "clips", name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        var go = new GameObject("Clip " + name);
        // (in the camera's scene: the active one is the place's, which goes when she changes place)
        SceneManager.MoveGameObjectToScene(go, cam.gameObject.scene);
        var r = go.AddComponent<ClipRecorder>();
        r.cam = cam;
        r.dir = dir;
        r.hud = CampusPictures.HudShots ? hud : null;
        r.pause = pause;
        r.rt = new RenderTexture(W, H, 24);
        r.before = cam.targetTexture;
        cam.targetTexture = r.rt;
        return r;
    }

    void Update()
    {
        // (the frame before's picture: the camera drew into rt at its end, unless it drew elsewhere)
        if (drawn) Save();
        drawn = cam != null && cam.targetTexture == rt && !(pause?.Invoke() ?? false);
    }

    void Save()
    {
        var tex = CampusPictures.Read(rt, W, H);
        if (hud != null) CampusPictures.DrawHud(tex, hud);
        File.WriteAllBytes(Path.Combine(dir, $"{frames++:D5}.jpg"), tex.EncodeToJPG(92));
        Destroy(tex);
    }

    /// <summary>Stop recording: the camera draws to the screen again. Returns the frames' folder.</summary>
    public string End()
    {
        if (drawn) Save();
        if (cam != null && cam.targetTexture == rt) cam.targetTexture = before;
        rt.Release();
        Destroy(rt);
        Destroy(gameObject);
        Debug.Log($"CAMPUS clip {Path.GetFileName(dir)}: {frames} frames ({frames / 30f:F1} s at 30 fps) in {dir}");
        return dir;
    }
}

/// <summary>What the tests' pictures and clips share: reading a render texture, and drawing the HUD over a picture.</summary>
public static class CampusPictures
{
    /// <summary>
    /// Whether pictures and clips include the HUD (CAMPUS_HUD_SHOTS=1). Its shaders (UI Toolkit's, the SDF text) compile
    /// only outside a Claude session (the Metal compiler can't write its cache there): run from Terminal.app once to
    /// warm it. Drawing them uncompiled draws the error shader, then crashed Metal (2026-12-22).
    /// </summary>
    public static bool HudShots => System.Environment.GetEnvironmentVariable("CAMPUS_HUD_SHOTS") == "1";

    public static Texture2D Read(RenderTexture rt, int w, int h)
    {
        var was = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = was;
        return tex;
    }

    /// <summary>
    /// The HUD's panel (drawn into its texture, PanelSettings.targetTexture) over a picture of the same size. Batch mode
    /// draws no panels on its own, so they're laid out and drawn now; UI Toolkit draws premultiplied.
    /// </summary>
    public static void DrawHud(Texture2D scene, RenderTexture ui)
    {
        var runtime = typeof(UnityEngine.UIElements.PanelSettings).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
        runtime.GetMethod("UpdateRuntimePanels").Invoke(null, null);
        runtime.GetMethod("RepaintOffscreenPanels").Invoke(null, null);
        var over = Read(ui, scene.width, scene.height);
        var a = scene.GetPixels32();
        var b = over.GetPixels32();
        for (int i = 0; i < a.Length; i++)
        {
            float k = 1 - b[i].a / 255f;
            a[i] = new Color32((byte)Mathf.Min(255, b[i].r + a[i].r * k), (byte)Mathf.Min(255, b[i].g + a[i].g * k), (byte)Mathf.Min(255, b[i].b + a[i].b * k), 255);
        }
        scene.SetPixels32(a);
        scene.Apply();
        Object.Destroy(over);
    }
}

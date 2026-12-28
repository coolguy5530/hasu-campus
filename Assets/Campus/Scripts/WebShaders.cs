using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HasuCampus
{
    /// <summary>
    /// What the web player (M12w) changes so the game's GLES3 shaders draw as the editor's Metal ones do (#123).
    ///
    /// The pipeline: every GLES3 variant of the members' toon shader (MELPOT/Toon/UberToonShader) was built with per-pixel
    /// additional lights and their shadows (_ADDITIONAL_LIGHTS, _ADDITIONAL_LIGHT_SHADOWS). This project's asset, the
    /// game's live asset, lights them per vertex (_ADDITIONAL_LIGHTS_VERTEX), which those variants don't have: the player
    /// then drew the members in shade colour with their face layers solid. The editor's Metal variants don't mind. So the
    /// web player lights them per pixel, with shadows.
    ///
    /// The shaders: one of the game's shaders has no GLES3 programs in its Android bundles at all, the eyes' highlight
    /// (Character/ToonShader_CharacterHighlight); a WebGL player draws it with Unity's magenta error shader over the eyes.
    /// Its materials get HasuCampus/Invisible instead, so the highlight is left out on the web (README, "The web build").
    /// tools/package_web.py lists such shaders in project/web_shaders.json.
    /// </summary>
    public static class WebShaders
    {
        [Serializable] class Listing { public string[] noGles3; }

        static HashSet<string> missing;
        static Shader invisible;

        /// <summary>
        /// Per-pixel additional lights with shadows (URP 14's asset has no setters for them), unless the page asks for the
        /// asset's own (?addlights=vertex); and a census of what's drawn once the walk is ready ("[campus] web census").
        /// </summary>
        public static void ConfigurePipeline()
        {
            Application.logMessageReceived -= CensusWhenReady;
            Application.logMessageReceived += CensusWhenReady;
            if (UnityEngine.Application.absoluteURL.Contains("addlights=vertex")) return;
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)) return;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
            var t = urp.GetType();
            t.GetField("m_AdditionalLightsRenderingMode", F)?.SetValue(urp, LightRenderingMode.PerPixel);
            t.GetField("m_AdditionalLightShadowsSupported", F)?.SetValue(urp, true);
        }

        static void CensusWhenReady(string message, string stack, LogType type)
        {
            if (!message.StartsWith("[campus] ready")) return;
            Application.logMessageReceived -= CensusWhenReady;
            new GameObject("WebCensus").AddComponent<Census>();
        }

        /// <summary>A few frames after the walk is ready: its lights, the shaders on screen, the global keywords.</summary>
        class Census : MonoBehaviour
        {
            System.Collections.IEnumerator Start()
            {
                for (int i = 0; i < 30; i++) yield return null;
                Debug.Log($"[campus] web census {Line(25)}");
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// What's drawn now: the lights, the `top` most used shaders of the visible renderers (marked "unsupported" where
        /// the player can't draw them: Unity's magenta error shader), the global keywords.
        /// </summary>
        public static string Line(int top)
        {
            var lights = UnityEngine.Object.FindObjectsOfType<Light>()
                .GroupBy(l => $"{l.type}/{l.renderMode}/{(l.isActiveAndEnabled ? "on" : "off")}")
                .Select(g => $"{g.Key} ×{g.Count()} (max {g.Max(l => l.intensity):F1})");
            var shaders = UnityEngine.Object.FindObjectsOfType<Renderer>().Where(r => r.isVisible).SelectMany(r => r.sharedMaterials)
                .GroupBy(m => m == null || m.shader == null ? "(none)" : m.shader.name)
                .OrderByDescending(g => g.Count()).Take(top)
                .Select(g => $"{g.Key} ×{g.Count()}{(g.All(m => m != null && m.shader != null && !m.shader.isSupported) ? " (unsupported)" : "")}");
            return $"lights: {string.Join("; ", lights)} | shaders: {string.Join("; ", shaders)}" +
                   $" | keywords: {string.Join(" ", Shader.enabledGlobalKeywords.Select(k => k.name))}";
        }

        /// <summary>A bundle just loaded: its materials whose shader the player can't draw get HasuCampus/Invisible.</summary>
        public static void Fix(AssetBundle bundle)
        {
            if (bundle == null || bundle.isStreamedSceneAssetBundle) return;
            if (missing == null)
            {
                var path = Path.Combine(HasuPaths.Project, "web_shaders.json");
                missing = new HashSet<string>(File.Exists(path) ? JsonUtility.FromJson<Listing>(File.ReadAllText(path)).noGles3 ?? new string[0] : new string[0]);
                invisible = Shader.Find("HasuCampus/Invisible");
                if (invisible == null) Debug.LogWarning("[campus] no HasuCampus/Invisible shader in the build");
            }
            if (missing.Count == 0 || invisible == null) return;
            foreach (var m in bundle.LoadAllAssets<Material>()) Swap(m);
            // The costumes' materials aren't listed in their bundles: they come only as the prefab's dependencies, so the
            // pass above never sees the eyes' highlight (#137). The prefab's renderers name them;
            // its callers load the prefab next anyway, and the shared material changed changes every instance.
            foreach (var go in bundle.LoadAllAssets<GameObject>())
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials) Swap(m);
        }

        static void Swap(Material m)
        {
            if (m != null && m.shader != null && missing.Contains(m.shader.name)) m.shader = invisible;
        }
    }
}

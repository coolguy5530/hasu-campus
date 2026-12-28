using System;
using System.Collections.Generic;
using System.IO;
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

        /// <summary>Per-pixel additional lights with shadows (URP 14's asset has no setters for them).</summary>
        public static void ConfigurePipeline()
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)) return;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
            var t = urp.GetType();
            t.GetField("m_AdditionalLightsRenderingMode", F)?.SetValue(urp, LightRenderingMode.PerPixel);
            t.GetField("m_AdditionalLightShadowsSupported", F)?.SetValue(urp, true);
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
            foreach (var m in bundle.LoadAllAssets<Material>())
                if (m != null && m.shader != null && missing.Contains(m.shader.name))
                    m.shader = invisible;
        }
    }
}

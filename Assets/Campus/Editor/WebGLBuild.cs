using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace HasuCampus
{
    /// <summary>
    /// The web build (M12w, README "The web build"), with the WebGL editor (Unity plus its WebGL module):
    ///   UNITY_EDITOR=~/.cache/hasu-campus/unity-2022.3.62f2-webgl/Unity.app/Contents/MacOS/Unity \
    ///   node tools/run_unity.mjs -quit -buildTarget WebGL -executeMethod HasuCampus.WebGLBuild.Walk -logFile "$PWD/out/web-build.log"
    /// Walk: the campus walk, a boot scene (WebBoot) before Assets/Campus/Campus.unity, built to Build/CampusWeb; its game
    /// data goes into its StreamingAssets afterwards (tools/package_web.py). Probe: the spike's one-scene WebGLProbe player,
    /// built to Build/WebGLProbe, its bundles laid out beside it by tools/webgl_probe.py.
    /// The game's bundles use engine modules and scripts no scene of ours does, so engine code isn't stripped and
    /// Assets/Campus/link.xml keeps the scripts' assemblies.
    /// </summary>
    public static class WebGLBuild
    {
        const string ProbeScene = "Assets/Campus/WebGLProbe.unity", ProbeOut = "Build/WebGLProbe";
        const string BootScene = "Assets/Campus/WebBoot.unity", WalkScene = "Assets/Campus/Campus.unity", WalkOut = "Build/CampusWeb";

        public static void Probe()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("WebGLProbe").AddComponent<WebGLProbe>();
            EditorSceneManager.SaveScene(scene, ProbeScene);
            if (!Build(new[] { ProbeScene }, ProbeOut)) EditorApplication.Exit(1);
        }

        public static void Walk()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            new GameObject("WebBoot").AddComponent<WebBoot>();
            EditorSceneManager.SaveScene(scene, BootScene);
            BuildMac.IncludeShaders();
            // Particles/Simple Lit, always included for the Mac app's lake, compiles with every keyword: 153 MB of the web
            // player's data and most of an hour's build. Only the lake asks for it (LakePlace, which falls back to
            // Particles/Unlit), and the lake (private) isn't on the web; so it's left out of this build only.
            var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var list = settings.FindProperty("m_AlwaysIncludedShaders");
            var lit = Shader.Find("Universal Render Pipeline/Particles/Simple Lit");
            int at = -1;
            for (int i = 0; lit != null && i < list.arraySize && at < 0; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == lit) at = i;
            if (at >= 0)
            {
                list.GetArrayElementAtIndex(at).objectReferenceValue = null;
                list.DeleteArrayElementAtIndex(at);
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
            bool built = false;
            try { built = Build(new[] { BootScene, WalkScene }, WalkOut); }
            finally
            {
                if (at >= 0)
                {
                    settings.Update();
                    list.InsertArrayElementAtIndex(at);
                    list.GetArrayElementAtIndex(at).objectReferenceValue = lit;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                    AssetDatabase.SaveAssets();
                }
            }
            if (!built) EditorApplication.Exit(1);
        }

        /// <summary>
        /// The player, with the WebGL player settings it needs; the settings shared with the other platforms (GPU skinning,
        /// engine code stripping) are put back afterwards, so the Mac app's stay as committed. Whether it succeeded.
        /// </summary>
        static bool Build(string[] scenes, string output)
        {
            bool wasGpuSkinning = PlayerSettings.gpuSkinning, wasStripEngineCode = PlayerSettings.stripEngineCode;
            try { return BuildWithSettings(scenes, output); }
            finally
            {
                PlayerSettings.gpuSkinning = wasGpuSkinning;
                PlayerSettings.stripEngineCode = wasStripEngineCode;
                AssetDatabase.SaveAssets();
            }
        }

        static bool BuildWithSettings(string[] scenes, string output)
        {
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.stripEngineCode = false;
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.Minimal);
            // WEBGL_COMPRESSION=brotli: the player compressed, as it goes up (tools/web_sync.mjs builds so). Without it, a build
            // only played here isn't: Brotli took 105 s of the player's 215 s in Bee (2026-12-28), and the page's loader then
            // undid it in JavaScript on every load. Time the start (StartUp) on a Brotli build, as the bucket serves.
            bool brotli = System.Environment.GetEnvironmentVariable("WEBGL_COMPRESSION") == "brotli";
            PlayerSettings.WebGL.compressionFormat = brotli ? WebGLCompressionFormat.Brotli : WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = brotli; // any static server will do
            // the other kind's files, from a build before (CampusWeb.wasm beside CampusWeb.wasm.unityweb), would go up too
            string files = Path.Combine(output, "Build");
            foreach (var f in Directory.Exists(files) ? Directory.GetFiles(files) : new string[0])
                if (!f.EndsWith(".loader.js") && f.EndsWith(".unityweb") != brotli) File.Delete(f);
            PlayerSettings.WebGL.memorySize = 512;
            PlayerSettings.WebGL.maximumMemorySize = 4096;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            // WEBGL_DEV=1: the wasm keeps its function names, for tools/webgl_probe_stack.mjs (a release build: a development
            // one strips its debug sections with llvm-objcopy, which this Mac's Santa blocks)
            bool dev = System.Environment.GetEnvironmentVariable("WEBGL_DEV") == "1";
            PlayerSettings.WebGL.debugSymbolMode = dev ? WebGLDebugSymbolMode.Embedded : WebGLDebugSymbolMode.Off;
            // WEBGL_GPUSKIN=0: skinning on the CPU (#123: WebGL's GPU skinning goes through transform feedback, unlike Metal)
            PlayerSettings.gpuSkinning = System.Environment.GetEnvironmentVariable("WEBGL_GPUSKIN") != "0";

            var t0 = System.DateTime.Now;
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = output, target = BuildTarget.WebGL, options = BuildOptions.None,
            });
            var s = result.summary;
            Debug.Log($"[webgl] {s.result}: {s.totalErrors} errors, {s.totalSize / 1e6:F1} MB, {(System.DateTime.Now - t0).TotalMinutes:F1} min → {Path.GetFullPath(output)}");
            return s.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
        }
    }
}

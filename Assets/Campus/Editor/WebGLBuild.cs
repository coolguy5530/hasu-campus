using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace HasuCampus
{
    /// <summary>
    /// The M12w spike's WebGL player: one scene with a WebGLProbe, built to Build/WebGLProbe (git-ignored), its bundles
    /// laid out beside it by tools/webgl_probe.py. Run with the WebGL editor (README, "The WebGL spike"):
    ///   UNITY_EDITOR=~/.cache/hasu-campus/unity-2022.3.62f2-webgl/Unity.app/Contents/MacOS/Unity \
    ///   node tools/run_unity.mjs -quit -buildTarget WebGL -executeMethod HasuCampus.WebGLBuild.Probe -logFile "$PWD/out/webgl-build.log"
    /// The game's bundles use engine modules and scripts no scene of ours does, so engine code isn't stripped and
    /// Assets/Campus/link.xml keeps the scripts' assemblies.
    /// </summary>
    public static class WebGLBuild
    {
        const string Scene = "Assets/Campus/WebGLProbe.unity", Out = "Build/WebGLProbe";

        public static void Probe()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("WebGLProbe").AddComponent<WebGLProbe>();
            EditorSceneManager.SaveScene(scene, Scene);

            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.stripEngineCode = false;
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.Minimal);
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true; // any static server will do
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
                scenes = new[] { Scene }, locationPathName = Out, target = BuildTarget.WebGL, options = BuildOptions.None,
            });
            var s = result.summary;
            Debug.Log($"[webgl] {s.result}: {s.totalErrors} errors, {s.totalSize / 1e6:F1} MB, {(System.DateTime.Now - t0).TotalMinutes:F1} min → {Path.GetFullPath(Out)}");
            if (s.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}

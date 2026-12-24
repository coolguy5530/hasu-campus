using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// Makes Assets/Campus/Campus.unity: an empty scene with the campus's bootstrap and a camera, the scene to press
    /// Play in (and the build's first scene). Menu Campus ▸ Make the scene, or in batch mode:
    ///   Unity -batchmode -quit -projectPath unity/CampusWalk -executeMethod HasuCampus.CampusSceneSetup.Make
    /// </summary>
    public static class CampusSceneSetup
    {
        const string Path = "Assets/Campus/Campus.unity";
        const string TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        const string TmpEssentialsPackage = "Packages/com.unity.textmeshpro/Package Resources/TMP Essential Resources.unitypackage";

        [MenuItem("Campus/Make the scene")]
        public static void Make()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.gameObject.AddComponent<FollowCamera>();
            new GameObject("Campus").AddComponent<CampusBootstrap>();
            EditorSceneManager.SaveScene(scene, Path);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Path, true) };
            Debug.Log("[campus] wrote " + Path);
        }

        /// <summary>
        /// Imports TextMeshPro's Essential Resources (TMP Settings, Japanese line-breaking tables, and the
        /// TextMeshPro/Mobile/Distance Field SDF shader) into Assets/TextMesh Pro/ if absent.
        ///   node tools/run_unity.mjs -quit -executeMethod HasuCampus.CampusSceneSetup.ImportTmpEssentials -logFile "$PWD/out/tmp.log"
        /// </summary>
        [MenuItem("Campus/Import TMP Essentials")]
        public static void ImportTmpEssentials()
        {
            if (System.IO.File.Exists(TmpSettingsPath))
            {
                Debug.Log("[campus] TMP Essential Resources already present at " + TmpSettingsPath);
                return;
            }
            var full = System.IO.Path.GetFullPath(TmpEssentialsPackage);
            if (!System.IO.File.Exists(full))
            {
                Debug.LogError("[campus] TMP Essential Resources package not found at " + full);
                return;
            }
            AssetDatabase.ImportPackage(full, false);
            AssetDatabase.Refresh();
            Debug.Log("[campus] imported TMP Essential Resources from " + full);
        }
    }
}

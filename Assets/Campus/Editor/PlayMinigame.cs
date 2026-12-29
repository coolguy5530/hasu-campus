using UnityEditor;
using UnityEditor.SceneManagement;

namespace HasuCampus
{
    /// <summary>
    /// For testing a minigame: menu Campus ▸ Play a minigame ▸ … presses Play in Assets/Campus/Campus.unity and goes
    /// straight to it once the walk is up (CampusBootstrap.StartAt), its round started as from Places; while playing, it
    /// goes there from wherever she is (CampusBootstrap.Jump), or once she's arrived where she's going. Esc leaves it
    /// for its disc, as ever.
    /// </summary>
    public static class PlayMinigame
    {
        const string Scene = "Assets/Campus/Campus.unity";
        /// <summary>The pick, kept across the domain reload that entering Play mode does.</summary>
        const string Pending = "HasuCampus.PlayMinigame.StartAt";

        [MenuItem("Campus/Play a minigame/Tea in the club room")]
        static void Tea() => Play(TeaParty.PlaceId);

        [MenuItem("Campus/Play a minigame/Boxes into Kaho's room")]
        static void Boxes() => Play(BoxParty.PlaceId);

        [MenuItem("Campus/Play a minigame/Fishing at Lake Hasu")]
        static void Fishing() => Play(FishParty.PlaceId);

        [MenuItem("Campus/Play a minigame/Rafting across Lake Hasu")]
        static void Rafting() => Play(RaftParty.PlaceId);

        // (the lake's two need Local/lake.bin: tools/make_lake.py)
        [MenuItem("Campus/Play a minigame/Fishing at Lake Hasu", true)]
        static bool CanFish() => CampusPlaces.CanVisit(FishParty.PlaceId);

        [MenuItem("Campus/Play a minigame/Rafting across Lake Hasu", true)]
        static bool CanRaft() => CampusPlaces.CanVisit(RaftParty.PlaceId);

        static void Play(string placeId)
        {
            if (EditorApplication.isPlaying)
            {
                var boot = UnityEngine.Object.FindObjectOfType<CampusBootstrap>();
                if (boot == null) UnityEngine.Debug.LogWarning("[campus] no walk in this scene to take to " + placeId);
                // (still coming up, or between places: as soon as that's over)
                else if (boot.state == CampusBootstrap.State.Loading) CampusBootstrap.StartAt = placeId;
                else boot.Jump(placeId);
                return;
            }
            // (Play wouldn't start, and the pick would wait for the next Play, whatever it was for)
            if (EditorUtility.scriptCompilationFailed || EditorApplication.isCompiling)
            {
                UnityEngine.Debug.LogWarning("[campus] the scripts don't compile yet: no Play");
                return;
            }
            if (EditorSceneManager.GetActiveScene().path != Scene)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(Scene);
            }
            SessionState.SetString(Pending, placeId);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Watch() => EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                var pick = SessionState.GetString(Pending, "");
                SessionState.EraseString(Pending);
                if (pick != "") CampusBootstrap.StartAt = pick;
            }
            // (a pick a run stopped while loading never used isn't left for the next Play)
            else if (change == PlayModeStateChange.ExitingPlayMode) CampusBootstrap.StartAt = null;
        };
    }
}

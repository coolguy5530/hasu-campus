using System;
using System.Collections;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// A minigame's place (M10, #36): what CampusBootstrap knows of each, so it treats them all alike. A place of kind
    /// Minigame (CampusPlaces) is a scene of its own that the game builds in (Load), starts once she's there (Begin: she's
    /// held, the game takes the keys), and tidies before the scene goes (Cleanup: her hand props, her motion, the camera);
    /// its bundles go after the scene (Release). Esc leaves it, for the disc that led there (CampusBootstrap.LeaveGame).
    /// </summary>
    public abstract class CampusMinigame : MonoBehaviour
    {
        protected CampusBootstrap boot;

        /// <summary>Whether a round is under way (or its result is shown).</summary>
        public abstract bool Running { get; }
        public abstract void Begin();
        public abstract void Cleanup();

        /// <summary>Build a minigame's place by its place id in the active scene; null if it has none or it failed.</summary>
        public static IEnumerator Load(string placeId, CampusBootstrap boot, Action<CampusMinigame> ready)
        {
            CampusMinigame game = null;
            if (placeId == TeaParty.PlaceId) yield return TeaParty.Load(boot, t => game = t);
            else if (placeId == BoxParty.PlaceId) yield return BoxParty.Load(boot, b => game = b);
            if (game != null) game.boot = boot;
            ready(game);
        }

        /// <summary>Let a minigame's bundles go (its scene gone).</summary>
        public static void Release(string placeId)
        {
            if (placeId == TeaParty.PlaceId) TeaParty.Release();
            else if (placeId == BoxParty.PlaceId) BoxParty.Release();
        }
    }
}

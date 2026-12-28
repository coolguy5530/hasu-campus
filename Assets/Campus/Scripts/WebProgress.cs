using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The web player's progress through the walk's start, after WebBoot's files (M12w): each step of
    /// CampusBootstrap.Start takes a span of 0–100%, BundleStore fills the span of a step that downloads bundles as each
    /// one comes in, and every new percent goes to the console as "[campus] starting N% · step". The page around the player
    /// (hasu-web-reader's campus-full.html) shows it, so the bar no longer sits full on "Starting the walk…" for the
    /// minute the campus's bundles take. It only ever goes up, and stops at the walk's "[campus] ready". Nothing outside the
    /// web player.
    /// </summary>
    public static class WebProgress
    {
        static float from, to;
        static string step;
        static int logged = -1;
        static bool over;

        /// <summary>The next step, spanning from..to percent of the start.</summary>
        public static void Step(string name, float spanFrom, float spanTo)
        {
            if (!HasuPaths.Web || over) return;
            step = name;
            from = spanFrom;
            to = spanTo;
            Report(0f);
        }

        /// <summary>How far the current step is, 0–1.</summary>
        public static void Report(float fraction)
        {
            if (!HasuPaths.Web || over || step == null) return;
            // (a step stops short of the next one's start, so the next step's name is shown when it begins)
            int percent = Mathf.Clamp(Mathf.FloorToInt(from + (to - from) * Mathf.Clamp01(fraction)), 0, Mathf.Max((int)from, (int)to - 1));
            if (percent <= logged) return;
            logged = percent;
            Debug.Log($"[campus] starting {percent}% · {step}");
        }

        /// <summary>The walk is ready: no more steps (later places show the HUD's own loading chip).</summary>
        public static void Done() => over = true;
    }
}

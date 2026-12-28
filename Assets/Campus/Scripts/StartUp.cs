using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The walk's start, timed step by step, to find what makes a start slow (the web player's above all): each step logs
    /// "[campus] start: &lt;step&gt; at 12.3 s (+1.2 s)", the time since the page opened (the web player: the page's
    /// performance.now(), so the page's own lines line up with these; elsewhere since the player started) and since the
    /// step before. The web player also logs its own downloads at its first step (Plugins/WebGL/HasuWeb.jslib, as the
    /// browser timed them), the tab going to the background and back, and how long it was hidden. Nothing is logged after
    /// the walk is up (Over).
    ///
    /// In the web player a hidden tab keeps the start going (HasuWeb.jslib) until Over, then rests as before.
    /// </summary>
    public static class StartUp
    {
        static double last = -1;

        /// <summary>The walk is up, or its start failed: no more steps are logged.</summary>
        public static bool IsOver { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PlayerStarted()
        {
            if (HasuPaths.Web) LogDownloads();
            Step("the player started (downloaded, compiled, the engine up)");
        }

        /// <summary>A step of the start done.</summary>
        public static void Step(string what)
        {
            if (IsOver) return;
            double now = Now();
            Debug.Log($"[campus] start: {what} at {now:F1} s" + (last >= 0 ? $" (+{now - last:F1} s)" : ""));
            last = now;
        }

        /// <summary>The walk is up (`what`), or its start failed: the last step, and the time in the background.</summary>
        public static void Over(string what)
        {
            if (IsOver) return;
            Step(what);
            IsOver = true;
            if (!HasuPaths.Web) return;
            double hidden = HiddenSeconds();
            if (hidden > 0) Debug.Log($"[campus] start: the tab was in the background for {hidden:F1} s of it");
            StartOver();
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern double HasuNow();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern double HasuHiddenSeconds();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void HasuStartOver();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void HasuLogDownloads();
        static double Now() => HasuNow();
        static double HiddenSeconds() => HasuHiddenSeconds();
        static void StartOver() => HasuStartOver();
        static void LogDownloads() => HasuLogDownloads();
#else
        static double Now() => Time.realtimeSinceStartupAsDouble;
        static double HiddenSeconds() => 0;
        static void StartOver() { }
        static void LogDownloads() { }
#endif
    }
}

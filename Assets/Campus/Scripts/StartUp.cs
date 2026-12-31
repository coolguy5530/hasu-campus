using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The walk's start, timed step by step, to find what makes a start slow: each step logs
    /// "[campus] start: &lt;step&gt; at 12.3 s (+1.2 s)", the time since the player started and since the step before.
    /// Nothing is logged after the walk is up (Over).
    /// </summary>
    public static class StartUp
    {
        static double last = -1;

        /// <summary>The walk is up, or its start failed: no more steps are logged.</summary>
        public static bool IsOver { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PlayerStarted()
        {
            Step("the player started");
        }

        /// <summary>A step of the start done.</summary>
        public static void Step(string what)
        {
            if (IsOver) return;
            double now = Now();
            Debug.Log($"[campus] start: {what} at {now:F1} s" + (last >= 0 ? $" (+{now - last:F1} s)" : ""));
            last = now;
        }

        /// <summary>The walk is up (`what`), or its start failed: the last step.</summary>
        public static void Over(string what)
        {
            if (IsOver) return;
            Step(what);
            IsOver = true;
        }

        /// <summary>The start's clock, in seconds since the player started.</summary>
        public static double Now() => Time.realtimeSinceStartupAsDouble;
    }
}

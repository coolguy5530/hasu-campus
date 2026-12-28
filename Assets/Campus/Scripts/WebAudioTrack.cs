using System;
using System.IO;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// A song's audio in the web player (#139): the concert's whole audio.m4a from the archive's bucket (WebLive.Url), in
    /// the browser's own &lt;audio&gt; element from the song's start to its end, its time the song's clock
    /// (Plugins/WebGL/HasuWeb.jslib, HasuAudio*: held until the output has started, as the site's live viewer holds its
    /// clock, then eased onto the audio's time). The browser fetches only the stretch it plays, with range requests. As
    /// PerformanceAudio does with a local file: zero length while it prepares (the session holds the show at its start),
    /// up to 30 s from the first read; a stop before the song's end, an error or a stall fail it, the stall after
    /// StallSeconds (a network's, not a disk's: the picture holds meanwhile; a pause the browser made counts too, while
    /// the element is played again); the song's end pauses it, in the browser itself (a hidden tab stops Unity's loop).
    /// </summary>
    public sealed class WebAudioTrack : IPerformanceTrack
    {
        /// <summary>How long the audio may wait for data mid-song (its clock frozen, the performers holding) before it fails.</summary>
        public const float StallSeconds = 20;

        readonly int id;
        readonly float length;
        readonly string name;
        float deadline;
        bool played, done;

        /// <summary>The track's sync check so far (the clock against the audio's own time), for the logs.</summary>
        public string Stats => Native.Stats(id);

        public WebAudioTrack(string liveId, float start, float length)
        {
            if (!HasuPaths.Web) throw new NotSupportedException("The web player's audio plays only in a browser");
            var url = WebLive.Url(liveId, "audio.m4a") ?? throw new FileNotFoundException("No page to sign the concert's audio", "audio.m4a");
            if (start < 0 || length <= 0) throw new ArgumentOutOfRangeException(nameof(start), "A song can't start below zero or last nothing");
            this.length = length;
            name = $"{liveId} at {start:F1} s";
            id = Native.Open(url, start, start + length);
        }

        public (float position, float length) Read()
        {
            if (done) return (length, length);
            // (from the first read: the session doesn't read while the show prepares)
            if (deadline == 0) deadline = Time.realtimeSinceStartup + 30;
            if (!played) { Native.Play(id); played = true; }
            int state = Native.State(id);
            if (state == 3) throw new IOException(Native.Error(id));
            // (the element paused itself at the song's end)
            if (state == 4) { Finish(); return (length, length); }
            double t = Native.Time(id);
            if (t < 0)
            {
                if (t < -1.5) throw new IOException(Native.Error(id));
                if (Time.realtimeSinceStartup > deadline) throw new IOException("Timed out preparing the track");
                return default;
            }
            if (t >= length - 1e-3)
            {
                Finish();
                return (length, length);
            }
            if (state == 2)
            {
                // (the file's end before the song's: the motion would run on in silence)
                if (t < length - 0.1) throw new IOException("Audio playback stopped early");
                Finish();
                return (length, length);
            }
            if (state == 1 && Native.Frozen(id) > StallSeconds) throw new IOException("Playback stalled");
            return ((float)t, length);
        }

        void Finish()
        {
            done = true;
            Debug.Log($"[campus] audio {name}: {Stats}");
            Native.Close(id);
        }

        public void Dispose()
        {
            if (!done) Debug.Log($"[campus] audio {name}: {Stats}");
            done = true;
            Native.Close(id);
        }

        static class Native
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern int HasuAudioOpen(string url, double start, double end);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern void HasuAudioPlay(int id);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern double HasuAudioTime(int id);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern int HasuAudioState(int id);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern double HasuAudioFrozen(int id);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern string HasuAudioError(int id);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern string HasuAudioStats(int id);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern void HasuAudioClose(int id);
            public static int Open(string url, double start, double end) => HasuAudioOpen(url, start, end);
            public static void Play(int id) => HasuAudioPlay(id);
            public static double Time(int id) => HasuAudioTime(id);
            public static int State(int id) => HasuAudioState(id);
            public static double Frozen(int id) => HasuAudioFrozen(id);
            public static string Error(int id) => HasuAudioError(id);
            public static string Stats(int id) => HasuAudioStats(id);
            public static void Close(int id) => HasuAudioClose(id);
#else
            public static int Open(string url, double start, double end) => throw new NotSupportedException("The web player's audio plays only in a browser");
            public static void Play(int id) { }
            public static double Time(int id) => -2;
            public static int State(int id) => 3;
            public static double Frozen(int id) => 0;
            public static string Error(int id) => "not in a browser";
            public static string Stats(int id) => "";
            public static void Close(int id) { }
#endif
        }
    }
}

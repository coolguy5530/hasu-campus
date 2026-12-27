using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace HasuCampus
{
    /// <summary>
    /// The talks' voices (M5b): each line's story voice, from tools/make_talk_voices.py's Ogg Vorbis copies in
    /// Local/voice/ (the store's are WebM, which Unity can't play; game data, so git-ignored). Without a file the line
    /// is silent and her mouth stays still.
    ///
    /// Whether a voice is audible is gated as hasu-web-reader's AudioMixer.getLipSync gates it (the game analyses the
    /// voice as it plays): the RMS of the last 1024 samples (its AnalyserNode's fftSize, mixed to mono), as a level of
    /// (dB + 48) / 30, over 0.08 (StageCanvas's VOICE_AUDIBLE_LEVEL). Read from the clip at the line's own clock, so the
    /// flap follows the game's time (and a recording's fixed frame rate) rather than the sound card's.
    /// </summary>
    public static class CampusVoice
    {
        /// <summary>The reader's analyser window (AnalyserNode.fftSize), in samples.</summary>
        public const int Window = 1024;
        /// <summary>The level over which the voice counts as audible (StageCanvas.tsx VOICE_AUDIBLE_LEVEL).</summary>
        public const float AudibleLevel = 0.08f;

        public static string PathOf(string id) => HasuPaths.Local("voice", id + ".ogg");

        /// <summary>A voice clip, decompressed (its samples are read for the gate), or null (logged) without it.</summary>
        public static IEnumerator Load(string id, Action<AudioClip> done)
        {
            var path = Path.GetFullPath(PathOf(id));
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[campus] no {path}: run tools/make_talk_voices.py");
                done(null);
                yield break;
            }
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.OGGVORBIS))
            {
                ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
                yield return req.SendWebRequest();
                var clip = req.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(req) : null;
                if (clip != null) clip.name = id;
                else Debug.LogWarning($"[campus] voice {id} didn't load: {req.error}");
                done(clip);
            }
        }

        static float[] buffer = new float[0];

        /// <summary>The reader's level (0–1) of `clip` at `seconds` into it: its last Window samples' RMS (0 before or past it).</summary>
        public static float Level(AudioClip clip, float seconds)
        {
            if (clip == null || clip.samples == 0) return 0;
            int end = Mathf.FloorToInt(seconds * clip.frequency);
            if (end <= 0 || end > clip.samples) return 0;
            int start = Mathf.Max(0, end - Window), n = end - start, ch = clip.channels;
            if (buffer.Length < n * ch) buffer = new float[Window * ch];
            if (!clip.GetData(buffer, start)) return 0;
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                float s = 0;
                for (int c = 0; c < ch; c++) s += buffer[i * ch + c];
                s /= ch;
                sum += s * s;
            }
            // (the analyser's window is always full: samples before the clip's start are silence)
            return LevelOfRms(Math.Sqrt(sum / Window));
        }

        /// <summary>AudioMixer.ts levelOfRms: clamp01((20 log10(rms) + 48) / 30).</summary>
        public static float LevelOfRms(double rms) => Mathf.Clamp01((float)((20 * Math.Log10(rms + 1e-8) + 48) / 30));
    }
}

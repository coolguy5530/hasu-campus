using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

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
            // (the web player fetches the voices once the walk is up: this one now if it isn't in yet, WebFiles)
            if (HasuPaths.Web) yield return WebFiles.EnsureAll(new[] { PathOf(id) });
            yield return CampusSound.LoadOgg(PathOf(id), id, "tools/make_talk_voices.py", done);
        }

        static readonly Dictionary<string, float> lengths = new Dictionary<string, float>();

        /// <summary>
        /// A voice clip's length (s), without decoding it (the members' chats pace their lines by it, #127): the granule
        /// position of its last Ogg page (the samples to its end) over the rate in its Vorbis identification header. -1
        /// without the file (or before it's fetched, in the web player).
        /// </summary>
        public static float Seconds(string id)
        {
            if (id == null) return -1;
            if (lengths.TryGetValue(id, out var seconds)) return seconds;
            // (not in yet in the web player, which fetches the voices once the walk is up: not kept, asked again next time)
            if (HasuPaths.Web && WebFiles.Listed(PathOf(id)) && !File.Exists(PathOf(id))) return -1;
            seconds = -1;
            try
            {
                using var f = File.OpenRead(PathOf(id));
                // (the first page: its 27-byte header and one lacing byte, then "\x01vorbis", version, channels, rate)
                var head = new byte[44];
                if (f.Read(head, 0, head.Length) == head.Length && head[28] == 1 && head[29] == (byte)'v')
                {
                    int rate = BitConverter.ToInt32(head, 40);
                    int n = (int)Math.Min(f.Length, 65536);
                    var tail = new byte[n];
                    f.Seek(-n, SeekOrigin.End);
                    int got = 0;
                    while (got < n) { int r = f.Read(tail, got, n - got); if (r <= 0) break; got += r; }
                    for (int i = got - 27; i >= 0 && rate > 0; i--)
                        if (tail[i] == 'O' && tail[i + 1] == 'g' && tail[i + 2] == 'g' && tail[i + 3] == 'S')
                        {
                            long granule = BitConverter.ToInt64(tail, i + 6);
                            if (granule < 0) continue;
                            seconds = granule / (float)rate;
                            break;
                        }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception e)
            {
                // (kept: a file that can't be read isn't tried again every time its line comes round)
                Debug.LogWarning($"[campus] {PathOf(id)} unreadable ({e.Message}): its line keeps CampusLiving.ChatLineSeconds");
            }
            lengths[id] = seconds;
            return seconds;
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

using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace HasuCampus
{
    /// <summary>
    /// The story's sound effects (se_adv_*), from tools/make_ui_assets.py's Ogg Vorbis copies in Local/sound/ (the
    /// store's are WebM, which Unity can't play; game data, so git-ignored). Played as the scripts' se_play / se_stop
    /// do: a volume, a fade in and out (s), once or looping. Without the files the walk stays silent.
    /// </summary>
    public static class CampusSound
    {
        static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();

        public static string PathOf(string id) => HasuPaths.Local("sound", id + ".ogg");

        /// <summary>Load sound effects by id (each once), before they're played.</summary>
        public static IEnumerator Load(params string[] ids)
        {
            foreach (var id in ids)
            {
                if (Clips.ContainsKey(id)) continue;
                yield return LoadOgg(PathOf(id), id, "tools/make_ui_assets.py", clip => Clips[id] = clip);
            }
        }

        /// <summary>
        /// An Ogg Vorbis file in Local/ as a clip named `id`, decompressed (its samples can be read), or null (logged, with
        /// the tool that writes it) without it.
        /// </summary>
        public static IEnumerator LoadOgg(string file, string id, string tool, System.Action<AudioClip> done)
        {
            var path = Path.GetFullPath(file);
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[campus] no {path}: run {tool}");
                done(null);
                yield break;
            }
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new System.Uri(path).AbsoluteUri, AudioType.OGGVORBIS))
            {
                ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
                yield return req.SendWebRequest();
                var clip = req.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(req) : null;
                if (clip != null) clip.name = id;
                else Debug.LogWarning($"[campus] {id} didn't load: {req.error}");
                done(clip);
            }
        }

        /// <summary>Something to hear with: an AudioListener on the main camera where the scene has none.</summary>
        public static void EnsureListener()
        {
            if (Object.FindObjectOfType<AudioListener>() == null && Camera.main != null) Camera.main.gameObject.AddComponent<AudioListener>();
        }

        /// <summary>Play a loaded sound effect on a new source on `owner`; the source (null without the clip).</summary>
        public static AudioSource Play(MonoBehaviour owner, string id, float volume = 1, float fadeIn = 0, bool loop = false)
        {
            if (!Clips.TryGetValue(id, out var clip) || clip == null) return null;
            EnsureListener();
            var s = owner.gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.spatialBlend = 0;
            s.volume = fadeIn > 0 ? 0 : volume;
            s.Play();
            if (fadeIn > 0) owner.StartCoroutine(Fade(s, volume, fadeIn, false));
            if (!loop) Object.Destroy(s, clip.length + fadeIn + 0.1f);
            return s;
        }

        /// <summary>Stop a sound over a fade (s).</summary>
        public static void Stop(MonoBehaviour owner, AudioSource s, float fade)
        {
            if (s == null) return;
            if (fade <= 0 || !owner.isActiveAndEnabled) { Object.Destroy(s); return; }
            owner.StartCoroutine(Fade(s, 0, fade, true));
        }

        static IEnumerator Fade(AudioSource s, float to, float time, bool thenStop)
        {
            float from = s.volume;
            for (float t = 0; t < time && s != null; t += Time.deltaTime)
            {
                s.volume = Mathf.Lerp(from, to, t / time);
                yield return null;
            }
            if (s == null) yield break;
            s.volume = to;
            if (thenStop) Object.Destroy(s);
        }
    }
}

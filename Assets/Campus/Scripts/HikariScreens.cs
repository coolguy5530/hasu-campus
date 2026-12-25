using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

namespace HasuCampus
{
    /// <summary>Optional local clips, each a folder of 24 fps JPEGs. Sample them at the
    /// music cursor, including when frames are skipped or the test jumps between cues.
    /// No second audio stream, playback clock or platform-specific video shader.</summary>
    sealed class HikariScreens : IDisposable
    {
        // The camera moves past these pictures. All transforms are in meters in the set,
        // never in viewport coordinates. The synchronized panel and the JPEG sequences
        // are optional and only loaded from the configured screen directory.
        public const int Fps = 24;
        const float Rise = 69.75f, GroupEnd = 115.4f;
        const string Sync = "stage-sync";
        readonly string[][] clips, stage;
        readonly string[] song;
        readonly Panel[] gallery;
        readonly Panel lead;
        readonly Texture2D border;
        readonly Material frame;
        public bool HasPictures => gallery != null;
        public bool LeadVisible { get; private set; }

        public HikariScreens(Transform parent, Shader shader, string directory)
        {
            if (!Directory.Exists(directory)) return;
            try
            {
                var dirs = Directory.GetDirectories(directory).OrderBy(d => d, StringComparer.Ordinal).ToArray();
                string[] Read(string d) => Directory.GetFiles(d, "*.jpg").OrderBy(f => f, StringComparer.Ordinal).ToArray();
                string[][] Group(bool performance) => dirs
                    .Where(d => Path.GetFileName(d) != Sync &&
                        Path.GetFileName(d).StartsWith("stage-", StringComparison.Ordinal) == performance)
                    .Select(Read).Where(files => files.Length > 0).ToArray();
                clips = Group(false);
                stage = Group(true);
                string sync = Path.Combine(directory, Sync);
                song = Directory.Exists(sync) ? Read(sync) : Array.Empty<string>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[campus] Cannot open the Hikari screens folder: " + e.Message);
                return;
            }
            if (clips.Length == 0 && stage.Length == 0 && song.Length == 0) return;
            border = Border();
            frame = new Material(shader) { mainTexture = border, renderQueue = (int)RenderQueue.Transparent + 10 };
            frame.SetFloat("_Surface", 1);
            frame.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            frame.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            // Leave the picture opaque behind the clear center of the bezel, including
            // in RGBA captures. Zero destination alpha would hollow out the frame.
            frame.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            frame.SetFloat("_ZWrite", 0);
            lead = new Panel(parent, frame, shader);
            if (clips.Length == 0) return;
            gallery = new Panel[Min(15, clips.Length)];
            for (int i = 0; i < gallery.Length; i++) gallery[i] = new Panel(parent, frame, shader);
        }

        public void Draw(float t, HikariCamera.Shot shot)
        {
            if (lead == null) return;
            LeadVisible = ShowLead(t, shot);
            if (!LeadVisible) lead.Hide();
            if (!HasPictures) return;
            if (t >= Rise && t < GroupEnd) Gallery(t);
            else if (t >= HikariCamera.FirstCredit && t < HikariCamera.LastCredit)
            {
                for (int i = 1; i < gallery.Length; i++) gallery[i].Hide();
                Solo(t);
            }
            else foreach (var panel in gallery) panel.Hide();
        }

        bool ShowLead(float t, HikariCamera.Shot shot)
        {
            // Clear the sight line when flying into the gallery and up into the stars.
            int index = FloorToInt(t * Fps);
            float pictureTime = (index + 0.5f) / Fps;
            if (pictureTime >= 112.9f || (pictureTime >= 86.04f && pictureTime < 88.04f)) return false;
            string file;
            if (index < song.Length) file = song[index];
            else
            {
                var source = stage.Length > 0 ? stage : clips;
                if (source.Length == 0) return false;
                var clip = source[FloorToInt(t / 5) % source.Length];
                file = clip[FloorToInt(Repeat(t, 5) * Fps) % clip.Length];
            }
            if (!lead.Display(file)) return false;
            // Keep the singers legible in the widest shots. A second full view of the
            // deck nested inside the real deck would make the pullback look twice as fast.
            if (index < song.Length) FrameSubject(pictureTime);
            if (shot.pitch > 80)
                lead.Place(new Vector3(0, 0.2f, 0), Quaternion.Euler(90, 0, 0), 5.9f);
            else
                lead.Place(HikariCamera.Singer + Vector3.up * (0.05f * Sin(t)),
                    Quaternion.Euler(-2, 4 * Sin(t * 0.52f), 0), 4.45f);
            return true;
        }

        void FrameSubject(float t)
        {
            if (t < 3.33f) lead.Crop(0.26f, 0.46f, 0.49f);
            else if (t >= 22.25f && t < 23.83f) lead.Crop(0.67f, 0.5f, 0.53f);
            else if (t >= 27.21f && t < 29.46f)
            {
                float u = InverseLerp(27.21f, 28.55f, t);
                lead.Crop(Lerp(1, 0.35f, u), 0.5f, Lerp(0.5f, 0.59f, u));
            }
            else if (t >= 70.33f && t < 72.67f) lead.Crop(0.46f, 0.5f, 0.75f);
            else if (t >= 75.17f && t < 81.5f)
            {
                float u = InverseLerp(75.17f, 81.5f, t);
                lead.Crop(Lerp(0.28f, 1, u * u), Lerp(0.26f, 0.5f, Min(1, 1.9f * u)), Lerp(0.66f, 0.5f, u));
            }
            else if (t >= 100.58f && t < 102.42f) lead.Crop(0.33f, 0.5f, 0.59f);
            else if (t > 111.5f) lead.Crop(Lerp(1, 0.48f, InverseLerp(111.5f, 112.9f, t)), 0.5f, 0.49f);
            else lead.Crop(1, 0.5f, 0.5f);
        }

        void Gallery(float t)
        {
            // Change the outer pictures on cuts, never midway through a dolly.
            int group = t < 83.875f ? 0 : t < 95.125f ? 1 : t < 105.42f ? 2 : 3;
            float lift = SmoothStep(0, 1, (t - 111.4f) / 1.8f);
            int lower = (gallery.Length + 1) / 2;
            for (int i = 0; i < gallery.Length; i++)
            {
                bool high = i >= lower;
                float offset = high ? i - lower - (gallery.Length - lower - 1) * 0.5f : i - (lower - 1) * 0.5f;
                float angle = offset * (25 + 11 * lift);
                float enter = SmoothStep(0, 1, (t - Rise - 0.08f * Abs(offset)) / 0.78f);
                float scale = enter * SmoothStep(0, 1, (GroupEnd - t) / 0.75f);
                var panel = gallery[i];
                if (scale <= 0) { panel.Hide(); continue; }
                // During the crane move the camera rises past a large foreground
                // picture, while the other frames wrap round the deck below it.
                bool foreground = lift > 0 && i == gallery.Length - 1;
                var files = clips[foreground ? Min(14, clips.Length - 1) : (i + group * gallery.Length) % clips.Length];
                // The far frames hold while the nearest ones play, including the high
                // center frame we move up to from 86 to 88 seconds.
                bool playing = Abs(offset) < 1;
                int sample = playing ? FloorToInt((t - Rise) * Fps) % files.Length : files.Length / 2;
                if (!panel.Display(files[sample])) continue;
                if (foreground)
                {
                    panel.Place(new Vector3(0, Lerp(11, 6.7f, lift), -3), Quaternion.Euler(10, -8, 0), 7 * scale);
                    continue;
                }
                float drift = Sin(t * 0.67f + i * 1.9f);
                float radius = (high ? 9.2f : 7.5f) + 0.5f * Cos(i * 2.4f);
                float height = (high ? 7.55f : 4.35f) + 0.32f * drift + 0.55f * Sin(i * 4);
                var arc = Quaternion.Euler(0, angle + 4 * Sin(t * 0.28f), 0);
                panel.Place(arc * new Vector3(0, height - (1 - enter) * 2, radius * (1 - 0.28f * lift)),
                    arc * Quaternion.Euler(-15 + lift * 24, -angle * lift * 0.54f, 7 * Cos(i * 7) + drift * 2),
                    (2.8f + 0.48f * Sin(i * 5)) * scale);
            }
        }

        void Solo(float t)
        {
            float elapsed = t - HikariCamera.FirstCredit;
            float age = Repeat(elapsed, HikariCamera.CreditInterval);
            float visibility = SmoothStep(0, 1, Min(age, HikariCamera.CreditInterval - age) / 0.42f);
            var files = clips[FloorToInt(elapsed / HikariCamera.CreditInterval) % clips.Length];
            int index = FloorToInt((age - (HikariCamera.CreditInterval - (float)files.Length / Fps) * 0.5f) * Fps);
            var panel = gallery[0];
            if (visibility <= 0) { panel.Hide(); return; }
            if (!panel.Display(files[Clamp(index, 0, files.Length - 1)])) return;
            panel.Place(HikariCamera.Credit + Vector3.up * (0.12f * Sin(t)),
                Quaternion.Euler(-17, 5, 1.5f * Sin(t * 0.7f)), 5.1f * visibility);
        }

        static Texture2D Border()
        {
            var texture = new Texture2D(512, 288, TextureFormat.RGBA32, true);
            for (int y = 0; y < texture.height; y++)
            for (int x = 0; x < texture.width; x++)
            {
                float d = Min(Min(x, 511 - x) * 0.5625f, Min(y, 287 - y));
                float line = Clamp01(2.5f - Abs(d - 16)) + Clamp01(1.6f - Abs(d - 11));
                float glow = 0.8f * Exp(-Abs(d - 16) * 0.24f);
                texture.SetPixel(x, y, new Color(1, 0.77f + 0.22f * line, 0.32f + 0.53f * line, Clamp01(glow + line)));
            }
            texture.Apply(true, true);
            return texture;
        }

        sealed class Panel
        {
            readonly Transform Screen;
            float Aspect => (float)picture.width / picture.height;
            readonly Texture2D picture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            readonly Material image;
            string path, skipped;

            public Panel(Transform parent, Material frame, Shader shader)
            {
                image = new Material(shader) { mainTexture = picture, renderQueue = (int)RenderQueue.Transparent + 9 };
                Screen = Quad("Floating screen", parent, image);
                var rim = Quad("Frame", Screen, frame);
                rim.localScale = new Vector3(1.125f, 1.125f, 1);
                rim.localPosition = Vector3.back * 0.01f;
                Hide();
            }

            static Transform Quad(string name, Transform parent, Material mat)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = name;
                go.layer = HikariView.PanelLayer;
                go.transform.SetParent(parent, false);
                go.GetComponent<Collider>().enabled = false;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.sharedMaterial = mat;
                return go.transform;
            }

            public void Place(Vector3 center, Quaternion rotation, float width)
            {
                Screen.localPosition = center;
                Screen.localRotation = rotation;
                Screen.localScale = new Vector3(width, width / Aspect, 1);
            }

            public void Crop(float size, float x, float y)
            {
                image.mainTextureScale = new Vector2(size, size);
                image.mainTextureOffset = new Vector2(Clamp(x - size * 0.5f, 0, 1 - size),
                    Clamp(1 - y - size * 0.5f, 0, 1 - size));
            }

            public void Hide() => Screen.gameObject.SetActive(false);

            public bool Display(string file)
            {
                if (file != path)
                {
                    if (skipped != null && Path.GetDirectoryName(file) == skipped) { Hide(); return false; }
                    try
                    {
                        if (!picture.LoadImage(File.ReadAllBytes(file))) throw new IOException("Invalid image");
                        path = file;
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        Debug.LogWarning("[campus] Skipping a Hikari screen: " + e.Message);
                        skipped = Path.GetDirectoryName(file);
                        Hide();
                        return false;
                    }
                }
                Screen.gameObject.SetActive(true);
                return true;
            }

            public void Release()
            {
                Object.Destroy(picture);
                Object.Destroy(image);
            }
        }

        public void Dispose()
        {
            if (lead == null) return;
            lead.Release();
            if (gallery != null) foreach (var panel in gallery) panel.Release();
            Object.Destroy(frame);
            Object.Destroy(border);
        }
    }
}

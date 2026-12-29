using System.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// A face's blush (#128): the game's SchoolTears.FlushingController (RVAs 0x451B498–0x451BA98), as
    /// [顔紅潮操作 &lt;char&gt; [level] [fadeSec]] (FaceFlushingCommand) drives it and hasu-web-reader's src/engine/faceFlush.ts
    /// ports it: the alpha of _SecondaryColor on the face material (the face renderers' material with _EnableSecondaryTex
    /// &gt; 0; its _SecondaryTex is the face_cheek_cry blush), linearly from the alpha on screen to the level over the fade
    /// (0.1–10 s), always with RGB white.
    ///
    /// Nothing shows, as in the game: the costumes' MELPOT/Toon/UberToonShader ships 39 Metal variants in its iOS bundle
    /// (the programs the Mac editor draws) and none has _ENABLESECONDARYTEX_ON or samples _SecondaryTex; _SecondaryColor is
    /// only declared in their per-material constants (checked 2026-12-28; the user's pick: as the game, no composed blush).
    /// The value goes to the face renderers through a property block, so the bundle's shared material is left alone.
    /// </summary>
    public class FaceFlush
    {
        public const string SecondaryColor = "_SecondaryColor";

        readonly Renderer[] renderers;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly float rest;
        // the FlushingController's constructor defaults
        float maxAlpha = 1, fadeTime = 1, startAlpha, lerpValue;
        bool flushing;

        /// <summary>_SecondaryColor.a on the face, as last written (the material's own before any).</summary>
        public float Alpha { get; private set; }
        /// <summary>Whether it found the face material (FindFaceMaterial).</summary>
        public bool Found => renderers.Length > 0;

        public FaceFlush(GameObject costume)
        {
            // FindFaceMaterial: the face renderers' material with _EnableSecondaryTex > 0
            renderers = costume.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.sharedMaterials.Any(m => m != null && m.HasProperty("_EnableSecondaryTex") && m.GetFloat("_EnableSecondaryTex") > 0)).ToArray();
            var face = renderers.SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.HasProperty("_EnableSecondaryTex") && m.GetFloat("_EnableSecondaryTex") > 0);
            rest = Alpha = face != null && face.HasProperty(SecondaryColor) ? face.GetColor(SecondaryColor).a : 0;
        }

        void Write(float a)
        {
            Alpha = a;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(SecondaryColor, new Color(1, 1, 1, a));
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>EmotionHandler.SetFlushPlay(level, fade) → FlushingController.StartFlushing: from the alpha on screen.</summary>
        public void Play(float level, float fadeSec)
        {
            bool on = level != 0 || fadeSec != 0;
            maxAlpha = on ? level : 0;
            fadeTime = on && fadeSec >= 0.1f ? Mathf.Min(fadeSec, 10) : 0.1f;
            startAlpha = Alpha;
            flushing = true; // (lerpValue isn't reset: the game's own behaviour)
        }

        /// <summary>A line's level where a talk starts on it (a jump): at once, no fade.</summary>
        public void Set(float level)
        {
            flushing = false;
            lerpValue = 0;
            Write(level);
        }

        /// <summary>The talk's over: the material's own alpha back, at once, and the property block off.</summary>
        public void Reset()
        {
            flushing = false;
            lerpValue = 0;
            Alpha = rest;
            foreach (var r in renderers)
                if (r != null) r.SetPropertyBlock(null);
        }

        /// <summary>Each frame while it fades.</summary>
        public void Update(float dt)
        {
            if (!flushing) return;
            lerpValue += dt / fadeTime;
            Write(startAlpha + (maxAlpha - startAlpha) * Mathf.Clamp01(lerpValue));
            if (lerpValue >= 1)
            {
                flushing = false;
                lerpValue = 0;
            }
        }
    }
}

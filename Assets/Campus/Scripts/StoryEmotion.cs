using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The story mode's face, for talks (M5): a port of the game's Tecotec.EmotionHandler (+ EmotionDataHandler), as
    /// hasu-web-reader's src/engine/storyEmotion.ts ports it (docs/story-reader.md, "Expressions, blinking, lip-sync in
    /// story mode"), driven by the character's Tecotec.EmotionData (3d/emotions/emotion_&lt;name&gt;.json in the local
    /// store, scripts/export_emotions.py). Story mode turns the live expression system off and drives the face's blend
    /// shapes from this instead; the walk does the same only while a talk is on (CampusMember.StoryFace), and the live
    /// face (FaceRig) the rest of the time. Live costumes carry the story emotions' shapes (Mesh_.Shape, 0–100).
    ///
    /// Two layers write the same shapes (last write wins):
    ///  - expression: Play sets every key of the emotion linearly from the weights on screen (read back truncated to int,
    ///    as the game does) over the command's seconds, else EmotionData.TransitionTime; at once with UnuseTransition.
    ///  - blink: every BlinkInterval seconds (its timer runs only while the expression allows blinking and nothing else is
    ///    changing) the blink keys close linearly over CloseTime, stay shut for CloseStayTime, and snap back on the first
    ///    frame of the open phase. Emotions with OverrideBlink never blink.
    /// The lip flap (PlayABLip, while a voice is audible) comes with the talks' voices (M5b); the tears are a follow-up.
    /// Method names follow the game's (RVAs in brackets, from storyEmotion.ts) so the port can be checked against it.
    /// </summary>
    public class StoryEmotion
    {
        /// <summary>The face's blend shapes by name (0–100): FaceRig on a costume, or a test's.</summary>
        public interface IShapes
        {
            bool HasShape(string shape);
            float ShapeWeight(string shape);
            void SetShape(string shape, float weight);
        }

        struct Key
        {
            public string name;
            public float value;
        }

        class Emotion
        {
            public string name, lipSync;
            public bool overrideBlink, unuseTransition;
            public Key[] keys;
        }

        class Blink
        {
            public float interval, close, stay, open;
            public Key[] keys;
        }

        // EmotionHandler state flags
        const int Playing = 1, BlinkInterruption = 2;

        enum BlinkState { None, Close, Stay, Open }

        static readonly Dictionary<string, JObject> Files = new Dictionary<string, JObject>();

        readonly IShapes shapes;
        readonly float transitionTime;
        readonly Blink blink;
        readonly Dictionary<string, Emotion> emotions = new Dictionary<string, Emotion>();
        readonly HashSet<string> lipSyncData = new HashSet<string>();
        readonly Dictionary<string, float> baseEmotion = new Dictionary<string, float>(), baseBlink = new Dictionary<string, float>();
        readonly HashSet<string> warned = new HashSet<string>();
        Emotion target;
        int state;
        float transitionElapsed, transitionOverride = -1;
        BlinkState blinkState;
        float blinkElapsed, sinceLastBlink;

        /// <summary>The EmotionData it's driven by (emotion_kaho).</summary>
        public string Controller { get; }
        /// <summary>The emotion it shows or is changing to (the data's first before any Play: SetData).</summary>
        public string Target => target?.name;
        /// <summary>The data's first emotion (NORMAL_TUUJO), where SetData starts.</summary>
        public string First { get; }
        /// <summary>Whether the face has every shape of the data's first emotion and its blink (else it can't be drawn by it).</summary>
        public bool Usable => First != null && Valid(emotions[First].keys) && (blink == null || blink.keys.All(k => shapes.HasShape(k.name)));
        /// <summary>Whether an expression is changing, or a blink is under way.</summary>
        public bool Transitioning => (state & Playing) != 0;
        public bool Blinking => blinkState != BlinkState.None;
        /// <summary>The data's own transition (s) and its blink's whole cycle (s: the interval's timer waits out the blink).</summary>
        public float TransitionTime => transitionTime;
        public float BlinkPeriod => blink == null ? 0 : blink.interval + blink.close + blink.stay + blink.open;
        /// <summary>An emotion's keys (shape, 0–100), or null without it: for checks.</summary>
        public IReadOnlyList<(string shape, float value)> KeysOf(string emotion) =>
            emotions.TryGetValue(emotion, out var e) ? e.keys.Select(k => (k.name, k.value)).ToList() : null;
        /// <summary>The blink's keys (shape, 0–100 shut), or none.</summary>
        public IReadOnlyList<(string shape, float value)> BlinkKeys =>
            blink == null ? new List<(string, float)>() : blink.keys.Select(k => (k.name, k.value)).ToList();

        /// <summary>A character's story face from her EmotionData in the local store, or null (logged) without it.</summary>
        public static StoryEmotion Load(string controller, IShapes shapes)
        {
            if (string.IsNullOrEmpty(controller) || shapes == null) return null;
            if (!Files.TryGetValue(controller, out var json))
            {
                var file = FaceRig.EmotionFile(controller);
                try
                {
                    json = JObject.Parse(File.ReadAllText(file));
                }
                catch (Exception e)
                {
                    // (not kept: the next talk tries again)
                    Debug.LogWarning($"[campus] {controller}: emotion data {file} unreadable ({e.Message}); the live face stays");
                    return null;
                }
                Files[controller] = json;
            }
            return new StoryEmotion(controller, json, shapes);
        }

        static Key[] Keys(JToken keys) =>
            (keys as JArray ?? new JArray()).Select(k => new Key { name = (string)k["Name"], value = (float)k["BlendShapeValue"] }).ToArray();

        public StoryEmotion(string controller, JObject data, IShapes shapes)
        {
            Controller = controller;
            this.shapes = shapes;
            transitionTime = (float?)data["TransitionTime"] ?? 0;
            if (data["BlinkData"] is JObject b)
                blink = new Blink
                {
                    interval = (float)b["BlinkInterval"], close = (float)b["CloseTime"], stay = (float)b["CloseStayTime"],
                    open = (float)b["OpenFadeTime"], keys = Keys(b["Keys"]),
                };
            foreach (var l in data["LipSyncData"] as JArray ?? new JArray()) lipSyncData.Add((string)l["Name"]);
            foreach (var e in data["Emotions"] as JArray ?? new JArray())
            {
                var emotion = new Emotion
                {
                    name = (string)e["Name"], lipSync = (string)e["LipSyncDataName"],
                    overrideBlink = (int?)e["OverrideBlink"] == 1, unuseTransition = (int?)e["UnuseTransition"] == 1, keys = Keys(e["Keys"]),
                };
                emotions[emotion.name] = emotion;
                // SetData: the first emotion is the target, no weights applied
                target ??= emotion;
            }
            First = target?.name;
        }

        /// <summary>GetCurrentBlendShapeWeights: (int)GetBlendShapeWeight.</summary>
        float Current(Key k) => Mathf.Floor(shapes.ShapeWeight(k.name));

        /// <summary>IsKeysValid: every key exists on a mesh.</summary>
        bool Valid(Key[] keys) => keys.Length > 0 && keys.All(k => shapes.HasShape(k.name));

        /// <summary>
        /// PlayEmotion [0x4978F48], as [キャラ表情変更 &lt;char&gt; &lt;name&gt; [sec]] calls it: `sec` the command's seconds (-1: the
        /// data's own; 0: at once); useTransition false applies it at once (a skip). False (logged once) if her data has no
        /// such emotion or the face lacks one of its shapes: the face stays as it is, as the game's does.
        /// </summary>
        public bool Play(string name, bool useTransition = true, float sec = -1)
        {
            // SetEmotion [0x4977E28]
            Emotion emotion = null;
            if (name == null || !emotions.TryGetValue(name, out emotion) || !Valid(emotion.keys))
            {
                if (name != null && warned.Add(name))
                    Debug.LogWarning($"[campus] {Controller}: " + (emotion == null ? $"no emotion {name}" : $"the face lacks a shape of {name}") + "; the face stays as it is");
                return false;
            }
            target = emotion;
            if (!lipSyncData.Contains(emotion.lipSync)) return false;
            baseEmotion.Clear();
            foreach (var k in emotion.keys) baseEmotion[k.name] = Current(k);
            transitionOverride = sec;
            state = (state & ~(Playing | BlinkInterruption)) | Playing;
            if (sec == 0 || !useTransition || emotion.unuseTransition)
            {
                transitionOverride = -1;
                transitionElapsed = float.PositiveInfinity; // ratio 1: the target applies at once
                TransitionEmotions(0);
            }
            return true;
        }

        /// <summary>TransitionEmotions [0x49790C4]: linear, per key, from the captured weights.</summary>
        void TransitionEmotions(float dt)
        {
            if (target == null) return;
            float dur = transitionOverride >= 0 ? transitionOverride : transitionTime;
            transitionElapsed += dt;
            float ratio = dur > 0 ? transitionElapsed / dur : 1;
            float r = Mathf.Clamp01(ratio);
            foreach (var k in target.keys)
            {
                float from = baseEmotion.TryGetValue(k.name, out var f) ? f : 0;
                shapes.SetShape(k.name, from + (k.value - from) * r);
            }
            if (ratio >= 1)
            {
                // TerminateEmotionsTransition [0x49799D0]
                transitionElapsed = 0;
                state &= ~Playing;
                transitionOverride = -1;
                baseEmotion.Clear();
            }
        }

        bool BlinkPlayable => blink != null && target != null && !target.overrideBlink;

        /// <summary>TerminateBlinkTransition [0x4979C30]: the eyelids are not restored.</summary>
        void TerminateBlink()
        {
            blinkState = BlinkState.None;
            blinkElapsed = 0;
            state &= ~BlinkInterruption;
            baseBlink.Clear();
        }

        /// <summary>TransitionBlink [0x4979A38].</summary>
        void TransitionBlink(float dt)
        {
            if (blink == null || blinkState == BlinkState.None)
            {
                TerminateBlink();
                return;
            }
            float dur = blinkState == BlinkState.Close ? blink.close : blinkState == BlinkState.Stay ? blink.stay : blink.open;
            blinkElapsed += dt;
            float ratio = dur > 0 ? blinkElapsed / dur : 1;
            if (blinkState != BlinkState.Stay)
            {
                float r = Mathf.Clamp01(ratio);
                foreach (var k in blink.keys)
                {
                    float from = baseBlink.TryGetValue(k.name, out var f) ? f : 0;
                    // open: from == to, so the first open frame snaps back to the weight before the blink
                    float to = blinkState == BlinkState.Close ? k.value : from;
                    shapes.SetShape(k.name, from + (to - from) * r);
                }
            }
            if (ratio >= 1)
            {
                if (blinkState == BlinkState.Open) TerminateBlink();
                else
                {
                    blinkState = blinkState == BlinkState.Close ? BlinkState.Stay : BlinkState.Open;
                    blinkElapsed = 0;
                }
            }
        }

        /// <summary>ManagedUpdate [0x4979D88], once a frame after the pose.</summary>
        public void Update(float dt)
        {
            if ((state & Playing) != 0)
            {
                TransitionEmotions(dt);
                TerminateBlink();
            }
            else if (!BlinkPlayable) TerminateBlink();
            else
            {
                if ((state & BlinkInterruption) == 0) sinceLastBlink += dt;
                if (sinceLastBlink >= blink.interval)
                {
                    sinceLastBlink = 0;
                    state |= BlinkInterruption;
                    blinkState = BlinkState.Close;
                    baseBlink.Clear();
                    foreach (var k in blink.keys) baseBlink[k.name] = Current(k);
                    TransitionBlink(dt);
                }
                else if ((state & BlinkInterruption) != 0) TransitionBlink(dt);
            }
        }
    }
}

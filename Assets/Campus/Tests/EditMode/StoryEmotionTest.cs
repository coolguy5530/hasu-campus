using System.Collections.Generic;
using System.IO;
using System.Linq;
using HasuCampus;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

/// <summary>
/// M5's pieces without a scene: the story face (StoryEmotion, the port of Tecotec.EmotionHandler) against the
/// characters' own EmotionData in the local store (docs/story-reader.md: a 0.2 s linear transition, Kaho's blink every
/// 5.3 s, its timer standing still while an expression changes), the lines' cues as CampusTalks reads them, and every
/// motion they cue being in the bundle manifest. Inconclusive without the local store or the manifest.
///   node tools/run_unity.mjs -runTests -testPlatform EditMode -testFilter StoryEmotionTest \
///     -testResults "$PWD/out/story-emotion.xml" -logFile "$PWD/out/story-emotion.log"
/// </summary>
public class StoryEmotionTest
{
    const float Dt = 1 / 30f;

    /// <summary>A face that has every shape its data names (all at 0 to start).</summary>
    class Face : StoryEmotion.IShapes
    {
        public readonly Dictionary<string, float> weights = new Dictionary<string, float>();
        public bool HasShape(string shape) => weights.ContainsKey(shape);
        public float ShapeWeight(string shape) => weights.TryGetValue(shape, out var w) ? w : 0;
        public void SetShape(string shape, float weight) { if (weights.ContainsKey(shape)) weights[shape] = weight; }
    }

    static (StoryEmotion story, Face face) Load(string controller)
    {
        var file = FaceRig.EmotionFile(controller);
        if (!File.Exists(file)) Assert.Inconclusive($"No {file}: the local store's 3d/emotions");
        var json = JObject.Parse(File.ReadAllText(file));
        var face = new Face();
        foreach (var k in json["Emotions"].SelectMany(e => e["Keys"]).Concat(json["BlinkData"]?["Keys"] ?? new JArray()))
            face.weights[(string)k["Name"]] = 0;
        var story = StoryEmotion.Load(controller, face);
        Assert.NotNull(story, $"{controller} didn't load");
        return (story, face);
    }

    static void Step(StoryEmotion story, float seconds)
    {
        for (float t = 0; t < seconds - 1e-4f; t += Dt) story.Update(Dt);
    }

    [Test]
    public void ExpressionChangesLinearlyOverItsTransition()
    {
        var (story, face) = Load("emotion_kaho");
        Assert.AreEqual("NORMAL_TUUJO", story.First);
        Assert.AreEqual(0.2f, story.TransitionTime, 1e-4f);
        var keys = story.KeysOf("NORMAL_EGAO");
        Assert.NotNull(keys);
        Assert.IsTrue(story.Play("NORMAL_EGAO"));
        story.Update(0.1f);
        foreach (var (shape, value) in keys) Assert.AreEqual(value / 2, face.weights[shape], 0.01f, $"{shape} half way at 0.1 s");
        Assert.IsTrue(story.Transitioning);
        story.Update(0.1f);
        foreach (var (shape, value) in keys) Assert.AreEqual(value, face.weights[shape], 0.01f, $"{shape} at 0.2 s");
        Assert.IsFalse(story.Transitioning);
        // a command's seconds, and 0: at once
        Assert.IsTrue(story.Play("NORMAL_KANASHII", true, 0));
        foreach (var (shape, value) in story.KeysOf("NORMAL_KANASHII")) Assert.AreEqual(value, face.weights[shape], 0.01f, $"{shape} at once");
        Assert.IsFalse(story.Play("NO_SUCH_EMOTION"), "an emotion her data hasn't played");
    }

    [Test]
    public void UnuseTransitionAppliesAtOnce()
    {
        var (story, face) = Load("emotion_hime");
        Assert.IsTrue(story.Play("EX_HOKKORI"));
        Assert.IsFalse(story.Transitioning);
        foreach (var (shape, value) in story.KeysOf("EX_HOKKORI")) Assert.AreEqual(value, face.weights[shape], 0.01f, $"{shape} at once");
    }

    /// <summary>The times (s) blinks start at over `seconds`, a frame at a time, calling `at` with each frame's time.</summary>
    static List<float> Blinks(StoryEmotion story, float seconds, System.Action<float> at = null)
    {
        var starts = new List<float>();
        bool was = false;
        for (float t = 0; t < seconds; t += Dt)
        {
            at?.Invoke(t);
            story.Update(Dt);
            if (story.Blinking && !was) starts.Add(t);
            was = story.Blinking;
        }
        return starts;
    }

    [Test]
    public void BlinksEveryCycleAndWaitsOutTransitions()
    {
        var (story, face) = Load("emotion_kaho");
        Assert.AreEqual(5.3f, story.BlinkPeriod, 1e-3f);
        story.Play("NORMAL_TUUJO", true, 0);
        var starts = Blinks(story, 17);
        UnityEngine.Debug.Log($"CAMPUS Kaho's story blinks start at {string.Join(", ", starts.Select(t => t.ToString("F2")))} s");
        Assert.AreEqual(3, starts.Count);
        for (int i = 1; i < starts.Count; i++) Assert.AreEqual(5.3f, starts[i] - starts[i - 1], 2.5f * Dt, "a blink's cycle");

        // an expression changing 2 s after a blink holds the next one back by its transition
        (story, face) = Load("emotion_kaho");
        story.Play("NORMAL_TUUJO", true, 0);
        float played = -1;
        var held = Blinks(story, 12, t =>
        {
            if (played < 0 && t >= 7) { played = t; story.Play("NORMAL_NIKKORI"); }
        });
        Assert.AreEqual(2, held.Count);
        Assert.AreEqual(5.3f + 0.2f, held[1] - held[0], 2.5f * Dt, "the blink after a transition");

        // an expression with OverrideBlink never blinks
        (story, face) = Load("emotion_kaho");
        story.Play("NORMAL_EGAO", true, 0);
        Assert.IsEmpty(Blinks(story, 12));
    }

    [Test]
    public void BlinkShutsTheEyelids()
    {
        var (story, face) = Load("emotion_kaho");
        story.Play("NORMAL_TUUJO", true, 0);
        float most = 0;
        for (float t = 0; t < 5.5f; t += Dt)
        {
            story.Update(Dt);
            most = UnityEngine.Mathf.Max(most, story.BlinkKeys.Min(k => face.weights[k.shape] / k.value));
        }
        Assert.AreEqual(1, most, 0.01f, "the blink's keys reach their shut weights");
        Step(story, 1);
        foreach (var (shape, _) in story.BlinkKeys) Assert.AreEqual(0, face.weights[shape], 0.01f, $"{shape} open again");
    }

    [Test]
    public void LinesReadTheirCues()
    {
        var a = CampusTalks.ParseLine(JArray.Parse(
            "[\"ja\",\"en\",\"mot_00_00270\",1041,{\"1041\":{\"m\":\"mot_00_30081\",\"t\":1.3,\"e\":\"ADV_COOL\",\"ev\":[[2.0,\"e\",\"NORMAL_TUUJO-Close\",-1],[2.0,\"m\",\"mot_00_00270\",2,0,0,0.05]]}," +
            "\"1031\":{\"m\":\"mot_02_00550\",\"s\":1,\"p\":0,\"b\":0.05,\"n\":0.5,\"e\":\"ADV_AWATERU\",\"et\":0.7,\"ec\":\"emotion_kaho_x\"}}]"));
        Assert.AreEqual(1041, a.speaker);
        Assert.AreEqual(2, a.cues.Count);
        var g = a.cues[1041];
        Assert.AreEqual("mot_00_30081", g.motion);
        Assert.IsFalse(g.starts);
        Assert.AreEqual(2, g.playType);
        Assert.IsNull(g.breathing);
        Assert.IsNull(g.normalizedTime);
        Assert.AreEqual(1.3f, g.elapsed.Value, 1e-6f);
        Assert.AreEqual("ADV_COOL", g.emotion);
        Assert.IsNull(g.emotionSec);
        Assert.AreEqual(2, g.events.Count);
        Assert.IsFalse(g.events[0].isMotion);
        Assert.AreEqual("NORMAL_TUUJO-Close", g.events[0].name);
        Assert.AreEqual(-1, g.events[0].sec);
        Assert.IsTrue(g.events[1].isMotion);
        Assert.AreEqual(2f, g.events[1].at);
        Assert.AreEqual("mot_00_00270", g.events[1].name);
        Assert.AreEqual(0.05f, g.events[1].breathing.Value, 1e-6f);
        Assert.IsNull(g.events[0].breathing);
        var k = a.cues[1031];
        Assert.IsTrue(k.starts);
        Assert.AreEqual(0, k.playType);
        Assert.AreEqual(0.05f, k.breathing.Value, 1e-6f);
        Assert.AreEqual(0.5f, k.normalizedTime.Value, 1e-6f);
        Assert.AreEqual(0.7f, k.emotionSec.Value, 1e-6f);
        Assert.AreEqual("emotion_kaho_x", k.controller);
        Assert.IsNull(k.elapsed);

        var o = CampusTalks.ParseLine(JObject.Parse("{\"ja\":\"ja\",\"motion\":\"mot_00_00010\",\"cid\":1031,\"cues\":{\"1031\":{\"m\":\"mot_00_00010\",\"s\":1}}}"));
        Assert.AreEqual(1031, o.speaker);
        Assert.IsTrue(o.cues[1031].starts);
        var old = CampusTalks.ParseLine(JArray.Parse("[\"ja\",\"en\",\"mot_00_00010\"]"));
        Assert.AreEqual(0, old.speaker);
        Assert.IsEmpty(old.cues);
    }

    [Test]
    public void EveryCuedMotionIsInTheManifest()
    {
        if (!File.Exists(BundleStore.ManifestPath)) Assert.Inconclusive("No bundle manifest: run tools/make_manifest.py");
        var motions = new HashSet<string>();
        int lines = 0;
        foreach (var file in Directory.GetFiles(CampusTalks.DataDir, "npcs*.json"))
            foreach (var l in JObject.Parse(File.ReadAllText(file)).Descendants().OfType<JProperty>().Where(p => p.Name == "lines").SelectMany(p => p.Value))
            {
                var line = CampusTalks.ParseLine(l);
                if (line == null) continue;
                lines++;
                foreach (var cue in line.cues.Values)
                {
                    if (cue.motion != null) motions.Add(cue.motion);
                    foreach (var e in cue.events.Where(e => e.isMotion)) motions.Add(e.name);
                }
            }
        var missing = motions.Where(m => !BundleStore.Has(m)).ToList();
        UnityEngine.Debug.Log($"CAMPUS {lines} lines cue {motions.Count} motions; not in the manifest: {missing.Count}");
        Assert.Greater(motions.Count, 100, "the lines cue hardly any motions (data/campus regenerated?)");
        Assert.IsEmpty(missing, "cued motions not in the manifest (run tools/make_manifest.py): " + string.Join(", ", missing.Take(10)));
    }
}

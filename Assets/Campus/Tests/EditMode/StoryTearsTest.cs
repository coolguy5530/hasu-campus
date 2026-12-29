using System.Collections.Generic;
using System.IO;
using System.Linq;
using HasuCampus;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SchoolTears;
using UnityEngine;

/// <summary>
/// #128's pieces without a scene: TearsHandler (the port of the game's TearsHandler / TearsController / TearsAnimator,
/// docs/story-reader.md "Tears") on Kaho's tears controller's own parameters and TearsSettings (the reader's export of
/// 3d_tears_1031 in the local store), StoryEmotion telling its tears each expression ratio and blink, the lines' bl and
/// tr cues as CampusTalks reads them, and every crying member's tears prefab in the bundle manifest. Inconclusive without
/// the local store or the manifest.
///   node tools/run_unity.mjs -runTests -testPlatform EditMode -testFilter StoryTearsTest \
///     -testResults "$PWD/out/story-tears.xml" -logFile "$PWD/out/story-tears.log"
/// </summary>
public class StoryTearsTest
{
    /// <summary>An Animator's parameters: the controller's list and defaults, and what was set and fired.</summary>
    class Params : TearsHandler.IParams
    {
        public readonly List<(string name, AnimatorControllerParameterType type, float defaultFloat)> list = new List<(string, AnimatorControllerParameterType, float)>();
        public readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        public readonly Dictionary<string, bool> bools = new Dictionary<string, bool>();
        public readonly HashSet<string> triggers = new HashSet<string>();
        public readonly List<string> fired = new List<string>();
        public int resets;
        public IEnumerable<(string name, AnimatorControllerParameterType type, float defaultFloat)> Parameters => list;
        public void SetBool(string name, bool value) => bools[name] = value;
        public bool GetBool(string name) => bools.TryGetValue(name, out var b) && b;
        public void SetFloat(string name, float value) => floats[name] = value;
        public float GetFloat(string name) => floats.TryGetValue(name, out var f) ? f : 0;
        public void SetTrigger(string name) { triggers.Add(name); fired.Add(name); }
        public void ResetTrigger(string name) { triggers.Remove(name); resets++; }
    }

    static (Params anim, Dictionary<int, string[]> autoCry) Kaho()
    {
        var file = Path.Combine(AssetStore.Root, "3d", "tears", "3d_tears_1031", "3d_tears_1031.json");
        if (!File.Exists(file)) Assert.Inconclusive($"No {file}: the local store's 3d/tears");
        var json = JObject.Parse(File.ReadAllText(file));
        var anim = new Params();
        foreach (var p in json["params"])
        {
            var type = (AnimatorControllerParameterType)(int)p["type"];
            float d = type == AnimatorControllerParameterType.Float ? (float)p["default"] : 0;
            anim.list.Add(((string)p["name"], type, d));
            if (type == AnimatorControllerParameterType.Float) anim.floats[(string)p["name"]] = d;
        }
        var autoCry = ((JObject)json["settings"]["autoCry"]).Properties().ToDictionary(p => int.Parse(p.Name), p => p.Value.Select(x => (string)x).ToArray());
        return (anim, autoCry);
    }

    static TearsHandler Handler(Params anim, Dictionary<int, string[]> autoCry) =>
        new TearsHandler(anim, l => autoCry.TryGetValue((int)l, out var list) ? list : null, (min, max) => (min + max) / 2);

    [Test]
    public void LevelsSetTheControllersParameters()
    {
        var (anim, autoCry) = Kaho();
        var tears = Handler(anim, autoCry);
        Assert.IsFalse(anim.GetBool("IsCry"));
        Assert.IsFalse(anim.GetBool("2ndCry"));
        tears.SetCryLv(1, 0);
        Assert.IsTrue(anim.GetBool("IsCry"), "store 1: the first hold");
        Assert.IsFalse(anim.GetBool("2ndCry"));
        Assert.IsEmpty(tears.RandomFlow);
        tears.SetCryLv(2, 0);
        Assert.IsTrue(anim.GetBool("2ndCry"), "store 2: the second hold");
        // a flow level of 1 or 2 is dropped
        tears.SetCryLv(1, 2);
        Assert.AreEqual(0, tears.Flow);
        Assert.IsFalse(anim.GetBool("2ndCry"));
        // 3: level 3's triggers at random, no loop; 4: its own, looping
        tears.SetCryLv(1, 3);
        Assert.IsTrue(anim.GetBool("IsCry"));
        Assert.IsFalse(anim.GetBool("CanLoop"));
        CollectionAssert.AreEquivalent(autoCry[3], tears.RandomFlow);
        tears.SetCryLv(2, 4);
        Assert.IsTrue(anim.GetBool("CanLoop"));
        Assert.IsTrue(anim.GetBool("2ndCry"), "the store's hold stays under the flow");
        CollectionAssert.AreEquivalent(autoCry[4], tears.RandomFlow);
        // store 0 stops everything
        anim.SetFloat("FlowSpeed", 2);
        tears.SetCryLv(0, 4);
        Assert.IsFalse(anim.GetBool("IsCry"));
        Assert.IsFalse(anim.GetBool("CanLoop"));
        Assert.IsEmpty(tears.RandomFlow);
        Assert.AreEqual(1, anim.GetFloat("FlowSpeed"));
        Assert.AreEqual(0, tears.Store);
        // the same levels read in order leave the random flow running; a command starts it over
        tears.SetCryLv(1, 3);
        int resets = anim.resets;
        tears.SetLevels(1, 3);
        Assert.AreEqual(resets, anim.resets, "the same levels reset the flow");
        tears.Command(1, 3);
        Assert.Greater(anim.resets, resets, "a command didn't start the flow over");
        // a flow of 1 or 2 is kept as 0: the same levels again
        tears.SetCryLv(1, 2);
        resets = anim.resets;
        tears.SetLevels(1, 2);
        Assert.AreEqual(resets, anim.resets, "flow 2 read again reset the flow");
    }

    [Test]
    public void RandomFlowFiresItsTriggers()
    {
        var (anim, autoCry) = Kaho();
        var tears = Handler(anim, autoCry);
        tears.SetCryLv(1, 3);
        // every countdown was drawn as 2 s (the test's draw: the middle of 1-3 s) when the prefab loaded
        for (int i = 0; i < 59; i++) tears.Update(1 / 30f);
        Assert.IsEmpty(anim.fired, "a flow fired before its countdown ran out");
        tears.Update(2 / 30f);
        CollectionAssert.AreEquivalent(autoCry[3], anim.fired, "each of level 3's flows fires as its 2 s run out");
        anim.fired.Clear();
        for (int i = 0; i < 61; i++) tears.Update(1 / 30f);
        CollectionAssert.AreEquivalent(autoCry[3], anim.fired, "and again 2 s on");
        Assert.AreEqual(2 * autoCry[3].Length, tears.Fired);
        tears.StopCry();
        anim.fired.Clear();
        for (int i = 0; i < 90; i++) tears.Update(1 / 30f);
        Assert.IsEmpty(anim.fired, "flows fired after StopCry");
    }

    [Test]
    public void ExpressionsAreTheControllersOwn()
    {
        var (anim, autoCry) = Kaho();
        var tears = Handler(anim, autoCry);
        // Kaho's TUUJO is listed with a trailing space, so it never matches: its default 1 stays until another comes
        Assert.AreEqual(1, anim.GetFloat("Expression_NORMAL_TUUJO "));
        tears.SetExpression("NORMAL_TUUJO", 1);
        Assert.IsFalse(anim.floats.ContainsKey("Expression_NORMAL_TUUJO"));
        Assert.AreEqual(1, anim.GetFloat("Expression_NORMAL_TUUJO "));
        tears.SetExpression("NORMAL_EGAO", 0.25f);
        Assert.AreEqual(0.25f, anim.GetFloat("Expression_NORMAL_EGAO"), 1e-6f);
        Assert.AreEqual(0.75f, anim.GetFloat("Expression_NORMAL_TUUJO "), 1e-6f);
        tears.SetExpression("NORMAL_EGAO", 1);
        Assert.AreEqual(0, anim.GetFloat("Expression_NORMAL_TUUJO "), 1e-6f);
        tears.SetExpression("NORMAL_KANASHII", 0.5f);
        Assert.AreEqual(0.5f, anim.GetFloat("Expression_NORMAL_EGAO"), 1e-6f);
        Assert.AreEqual(0, anim.GetFloat("Expression_NORMAL_TUUJO "), 1e-6f, "one at 0 stays 0");
        tears.SetExpression("NO_SUCH", 1);
        Assert.AreEqual(0.5f, anim.GetFloat("Expression_NORMAL_KANASHII"), 1e-6f, "an expression the controller doesn't list changed another");
        tears.SetBlink(0.4f);
        Assert.AreEqual(0.4f, anim.GetFloat("Blink"), 1e-6f);
        // a restart: the line's latest expressions, in order, then its levels
        var (fresh, _) = Kaho();
        var again = Handler(fresh, autoCry);
        again.Restart(2, 3, new[] { "NORMAL_EGAO", "ADV_SETSUNAI" });
        Assert.AreEqual(1, fresh.GetFloat("Expression_ADV_SETSUNAI"));
        Assert.AreEqual(0, fresh.GetFloat("Expression_NORMAL_EGAO"));
        Assert.IsTrue(fresh.GetBool("2ndCry"));
        Assert.AreEqual(3, again.Flow);
    }

    class Recorder : StoryEmotion.ITears
    {
        public readonly List<(string name, float value)> expressions = new List<(string, float)>();
        public readonly List<float> blinks = new List<float>();
        public void SetExpression(string name, float value) => expressions.Add((name, value));
        public void SetBlink(float value) => blinks.Add(value);
    }

    class Face : StoryEmotion.IShapes
    {
        public readonly Dictionary<string, float> weights = new Dictionary<string, float>();
        public bool HasShape(string shape) => weights.ContainsKey(shape);
        public float ShapeWeight(string shape) => weights.TryGetValue(shape, out var w) ? w : 0;
        public void SetShape(string shape, float weight) { if (weights.ContainsKey(shape)) weights[shape] = weight; }
    }

    [Test]
    public void StoryFaceTellsItsTears()
    {
        var file = FaceRig.EmotionFile("emotion_kaho");
        if (!File.Exists(file)) Assert.Inconclusive($"No {file}: the local store's 3d/emotions");
        var json = JObject.Parse(File.ReadAllText(file));
        var face = new Face();
        foreach (var k in json["Emotions"].SelectMany(e => e["Keys"]).Concat(json["BlinkData"]["Keys"])
                     .Concat(json["LipSyncData"].SelectMany(l => new[] { "A", "I", "U", "E", "O" }.Select(v => l["LipVowel" + v]))))
            face.weights[(string)k["Name"]] = 0;
        var story = StoryEmotion.Load("emotion_kaho", face);
        var tears = new Recorder();
        story.Tears = tears;
        Assert.IsTrue(story.Play("NORMAL_EGAO"));
        story.Update(0.1f);
        story.Update(0.1f);
        Assert.AreEqual(2, tears.expressions.Count, "a ratio for each frame of its transition");
        Assert.AreEqual(("NORMAL_EGAO", 0.5f), (tears.expressions[0].name, Mathf.Round(tears.expressions[0].value * 100) / 100));
        Assert.AreEqual(1, tears.expressions[1].value, 1e-6f);
        // a blink (NORMAL_EGAO's eyes don't: OverrideBlink): the closing eyelid's weight / 100, up to shut and back at the
        // first open frame
        Assert.IsTrue(story.Play("NORMAL_TUUJO", true, 0));
        for (int i = 0; i < 30 * 8; i++) story.Update(1 / 30f);
        Assert.IsNotEmpty(tears.blinks, "no blink told its tears in 8 s");
        Assert.AreEqual(1, tears.blinks.Max(), 1e-3f, "the eyelid never told shut");
        Assert.AreEqual(0, tears.blinks.Last(), 1e-3f, "the eyelid didn't tell open again");
        Assert.IsTrue(tears.blinks.All(b => b >= 0 && b <= 1));
    }

    [Test]
    public void LinesReadBlushAndTears()
    {
        var a = CampusTalks.ParseLine(JArray.Parse(
            "[\"ja\",\"en\",\"m\",1031,{\"1031\":{\"e\":\"ADV_SETSUNAI\",\"bl\":[0.3,1.5],\"tr\":[1,3,[\"NORMAL_EGAO\",\"ADV_SETSUNAI\"]]," +
            "\"ev\":[[2.6,\"tr\",2,0],[8.0,\"bl\",0.5,0],[8.0,\"zz\",1]]},\"1032\":{\"e\":\"NORMAL_TUUJO\"}}]"));
        var k = a.cues[1031];
        Assert.AreEqual(0.3f, k.blush, 1e-6f);
        Assert.AreEqual(1.5f, k.blushFade, 1e-6f);
        Assert.AreEqual(1, k.tearsStore);
        Assert.AreEqual(3, k.tearsFlow);
        CollectionAssert.AreEqual(new[] { "NORMAL_EGAO", "ADV_SETSUNAI" }, k.tearsEmotions);
        Assert.AreEqual(2, k.events.Count, "an unknown event kind wasn't left out");
        Assert.IsTrue(k.events[0].isTears);
        Assert.AreEqual(2.6f, k.events[0].at, 1e-6f);
        Assert.AreEqual((2, 0), (k.events[0].store, k.events[0].flow));
        Assert.IsTrue(k.events[1].isBlush);
        Assert.AreEqual(0.5f, k.events[1].level, 1e-6f);
        Assert.AreEqual(0, k.events[1].sec);
        Assert.IsFalse(k.events.Any(e => e.isMotion || e.isLip));
        Assert.IsTrue(k.shown);
        var s = a.cues[1032];
        Assert.IsTrue(s.shown);
        Assert.AreEqual(0, s.blush);
        var hidden = CampusTalks.ParseLine(JArray.Parse("[\"ja\",\"en\",\"m\",1031,{\"1031\":{\"ev\":[[1.0,\"e\",\"NORMAL_EGAO\",-1]]}}]"));
        Assert.IsFalse(hidden.cues[1031].shown, "a cue with only her commands (hidden at the line's start) read as shown");
        Assert.AreEqual(0, s.tearsStore);
        Assert.IsEmpty(s.tearsEmotions);
    }

    [Test]
    public void EveryCryingMemberHasHerTears()
    {
        if (!File.Exists(BundleStore.ManifestPath)) Assert.Inconclusive("No bundle manifest: run tools/make_manifest.py");
        var crying = new HashSet<int>();
        int tearsLines = 0, blushLines = 0;
        foreach (var file in Directory.GetFiles(CampusTalks.DataDir, "npcs*.json"))
            foreach (var l in JObject.Parse(File.ReadAllText(file)).Descendants().OfType<JProperty>().Where(p => p.Name == "lines").SelectMany(p => p.Value))
            {
                var line = CampusTalks.ParseLine(l);
                if (line == null) continue;
                foreach (var kv in line.cues)
                {
                    if (kv.Value.blush > 0) blushLines++;
                    if (kv.Value.tearsStore == 0 && !kv.Value.events.Any(e => e.isTears)) continue;
                    tearsLines++;
                    crying.Add(kv.Key);
                }
            }
        var missing = crying.Where(c => !BundleStore.Has($"3d_tears_{c}")).ToList();
        Debug.Log($"CAMPUS {tearsLines} cues cry ({string.Join(", ", crying.OrderBy(c => c))}), {blushLines} blush; tears not in the manifest: {missing.Count}");
        Assert.Greater(tearsLines, 5, "hardly any line cries (data/campus regenerated?)");
        Assert.IsEmpty(missing, "tears not in the manifest (run tools/make_manifest.py): " + string.Join(", ", missing));
    }
}

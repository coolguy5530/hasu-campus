using System.Collections;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// #128 in play mode: the story's tears and blush on the talks' faces.
///
/// KahoCries: walking as Kaho, Sayaka's talk 10 (npcs-1031.json): on its first two lines Kaho cries (tr [1, 3]: the
/// first hold, and level 3's random flows), on the last two she doesn't. Her tears prefab (3d_tears_1031) comes on her
/// as the talk starts, its TearsSettings and FaceBonesCopier bound, restarted at the first line's levels: IsCry, the
/// pooled tears showing, the random flows firing their triggers, its Spine_03 on her UpperChest and its head turned as
/// hers; her story face tells it her expressions. On the third line the levels go to 0 (IsCry off), and after Bye the
/// prefab goes once nothing of it shows. Clips with the voices mixed in: talk-tears-sayaka (the walk's camera) and
/// talk-tears-sayaka-faces (close on Kaho); with CAMPUS_TALK_BEFORE=1, the same talk without #128 (-before).
///
/// KahoBlushes: Rurino's talk 14 (Kaho bl [0.3, 0] on both lines): her face's _SecondaryColor.a is 0.3 from the first
/// line, back to the material's own after Bye, and her face is drawn the same at 0 and at 1 (the game's shaders don't
/// draw it: FaceFlush).
///   [CAMPUS_HUD_SHOTS=1] [CAMPUS_TALK_BEFORE=1] node tools/run_unity.mjs -runTests -testPlatform PlayMode \
///     -testFilter CampusTalkTearsTest -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"
/// </summary>
public class CampusTalkTearsTest : CampusPlayModeTest
{
    const int Kaho = 1031, Sayaka = 1032, Rurino = 1033;

    static void Log(string s) => Debug.Log("CAMPUS " + s);

    /// <summary>The walk, as Kaho, in front of `her` (standing at her spot), her talk `index` next.</summary>
    IEnumerator Meet(int her, int index, System.Action<CampusBootstrap, CampusBootstrap.Slot> done)
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        PlayerPrefs.SetInt($"campus.talk.{Kaho}.{her}", index);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        camGo.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.enableLivingCampus = false;
        CampusBootstrap.VirtualStick = Vector2.zero;
        yield return null;
        float waited = 0;
        while (boot.state == CampusBootstrap.State.Loading && waited < 900) { yield return null; waited += Time.unscaledDeltaTime; }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't load");
        Assert.AreEqual(Kaho, boot.PlayerCid);
        var slot = boot.Slots.First(s => s.data.cid == her);
        var kaho = boot.Player;
        kaho.PlaceAt(slot.spot + Vector3.forward * 3, 180);
        yield return Until(() => slot.member != null, 3600, $"{slot.data.name} wasn't built");
        var member = slot.member;
        var spot = member.transform.position + member.transform.forward * 1.8f;
        kaho.PlaceAt(spot, Quaternion.LookRotation(member.transform.position - spot).eulerAngles.y);
        boot.Follow.yaw = kaho.transform.eulerAngles.y;
        for (int i = 0; i < 30; i++) yield return null;
        Assert.AreSame(slot, boot.Near, $"{slot.data.name} isn't near enough to talk to");
        done(boot, slot);
    }

    /// <summary>
    /// A camera close on her eyes (0.45 m out, level, from where her face points: her head to her eyes), aimed each frame
    /// after her pose (LateUpdate, after CampusMember's and the tears' bone copies), so it's on this frame's face. Since
    /// M13 she stands at her story place, which can be within half a metre of the one she talks to: the camera swings
    /// round her face (20° steps, up to 80° either way: past that it sees her ear) to the nearest angle clear of the
    /// others' heads (0.3 m from their eyes, its line of sight 0.18 m), with 5 cm to spare where one has it. It keeps its
    /// angle while that stays clear, and eases back towards her front on its own side once that's clear by 5 cm: a cut now
    /// and then, no hopping.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    class FaceCamera : MonoBehaviour
    {
        public const float Clear = 0.3f, SightClear = 0.18f;
        const float Distance = 0.45f, Rejoin = 0.05f;
        static readonly float[] Angles = { 0, 20, -20, 40, -40, 60, -60, 80, -80 };

        public CampusMember target;
        public CampusMember[] others = new CampusMember[0];
        public Camera Cam { get; private set; }
        /// <summary>Whether it keeps count (the talk, from its start to Bye), and what it counted: the least margin of its
        /// angles (m, negative: in someone's head or line of sight) and the closest it came to another's eyes (m).</summary>
        public bool measuring;
        public float MinMargin { get; private set; } = float.PositiveInfinity;
        public float Closest { get; private set; } = float.PositiveInfinity;
        public float Angle { get; private set; }
        Vector3 dir;
        readonly System.Collections.Generic.List<Vector3> eyes = new System.Collections.Generic.List<Vector3>();

        public static FaceCamera On(CampusMember m, System.Collections.Generic.IEnumerable<CampusMember> others)
        {
            var f = new GameObject("Face camera").AddComponent<FaceCamera>();
            f.Cam = f.gameObject.AddComponent<Camera>();
            f.Cam.fieldOfView = 26;
            f.Cam.nearClipPlane = 0.05f;
            f.target = m;
            f.others = others.Where(o => o != null && o != m).ToArray();
            f.Aim();
            return f;
        }

        void LateUpdate() => Aim();

        static Vector3? Eyes(CampusMember m)
        {
            var animator = m != null ? m.Animator : null;
            if (animator == null) return null;
            var l = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            var r = animator.GetBoneTransform(HumanBodyBones.RightEye);
            if (l != null && r != null) return (l.position + r.position) / 2;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            return head != null ? head.position + m.transform.up * 0.07f : (Vector3?)null;
        }

        /// <summary>How clear a camera at `pos` looking at `at` is of the others' heads (m: the least of the margins).</summary>
        float Margin(Vector3 pos, Vector3 at)
        {
            float margin = float.PositiveInfinity;
            var seg = at - pos;
            foreach (var h in eyes)
            {
                float t = Mathf.Clamp01(Vector3.Dot(h - pos, seg) / seg.sqrMagnitude);
                margin = Mathf.Min(margin, Vector3.Distance(pos, h) - Clear, Vector3.Distance(pos + seg * t, h) - SightClear);
            }
            return margin;
        }

        public void Aim()
        {
            var head = target != null && target.Animator != null ? target.Animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null || !(Eyes(target) is Vector3 at)) return;
            eyes.Clear();
            foreach (var o in others) if (Eyes(o) is Vector3 e) eyes.Add(e);
            var face = Vector3.ProjectOnPlane(at - head.position, Vector3.up);
            // (where her eyes come over her head's pivot, the direction it had: no jump to her body's)
            if (face.sqrMagnitude > 1e-4f) dir = face.normalized;
            else if (dir == Vector3.zero) dir = target.transform.forward;
            Vector3 At(float angle) => at + Quaternion.AngleAxis(angle, Vector3.up) * dir * Distance;
            float now = Margin(At(Angle), at);
            if (now >= 0)
            {
                // back towards her front, on its own side, where that's clear with room to spare
                foreach (var a in Angles)
                    if (Mathf.Abs(a) < Mathf.Abs(Angle) && a * Angle >= 0 && Margin(At(a), at) >= Rejoin) { Angle = a; break; }
            }
            else
            {
                // the nearest clear with room to spare, else the nearest clear, else the least bad
                float spare = float.NaN, clear = float.NaN, least = Angle, leastMargin = now;
                foreach (var a in Angles)
                {
                    float m = Margin(At(a), at);
                    if (m >= Rejoin && float.IsNaN(spare)) spare = a;
                    if (m >= 0 && float.IsNaN(clear)) clear = a;
                    if (m > leastMargin) { least = a; leastMargin = m; }
                }
                Angle = !float.IsNaN(spare) ? spare : !float.IsNaN(clear) ? clear : least;
            }
            transform.position = At(Angle);
            transform.LookAt(at);
            if (!measuring) return;
            MinMargin = Mathf.Min(MinMargin, Margin(transform.position, at));
            foreach (var h in eyes) Closest = Mathf.Min(Closest, Vector3.Distance(transform.position, h));
        }
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator KahoCries()
    {
        bool before = System.Environment.GetEnvironmentVariable("CAMPUS_TALK_BEFORE") == "1";
        CampusBootstrap boot = null;
        CampusBootstrap.Slot slot = null;
        yield return Meet(Sayaka, 10, (b, s) => { boot = b; slot = s; });
        boot.Staging.cry = !before;
        var ui = HudShots(boot);
        var kaho = boot.Player;
        var talk = boot.Talks.Of(Sayaka).talks[10];
        Log($"the talk: {string.Join(" / ", talk.lines.Select(l => $"{l.speaker} {l.ja.Replace('\n', ' ')} [{string.Join(", ", l.cues.Select(c => $"{c.Key}: {c.Value.emotion} tears {c.Value.tearsStore} {c.Value.tearsFlow}"))}]"))}");
        Assert.AreEqual(4, talk.lines.Count);
        Assert.AreEqual((1, 3), (talk.lines[0].cues[Kaho].tearsStore, talk.lines[0].cues[Kaho].tearsFlow), "the talk's first line isn't Kaho crying");
        Assert.AreEqual(0, talk.lines[2].cues[Kaho].tearsStore, "Kaho still cries on the third line");

        var face = FaceCamera.On(kaho, boot.Slots.Select(x => x.member));
        var faceCam = face.Cam;
        string suffix = before ? "-before" : "";
        var clip = ClipRecorder.Begin($"talk-tears-sayaka{suffix}", Camera.main, ui);
        var faces = ClipRecorder.Begin($"talk-tears-sayaka-faces{suffix}", faceCam);
        string playing = null;
        int startFrame = 0;
        float from = 0;
        void Heard()
        {
            var now = boot.Staging.Voice;
            if (now == playing) return;
            if (playing != null)
            {
                float to = from + (clip.Frames - startFrame) / 30f;
                clip.Sound(CampusVoice.PathOf(playing), from, to, startFrame);
                faces.Sound(CampusVoice.PathOf(playing), from, to, startFrame);
            }
            playing = now;
            startFrame = clip.Frames;
            from = boot.Staging.VoiceTime;
        }
        IEnumerator Frame()
        {
            yield return null;
            Heard();
        }
        for (int f = 0; f < 15; f++) yield return Frame();
        boot.StartTalk();
        face.measuring = true;
        Assert.AreSame(slot, boot.Talking, "the talk didn't start");
        StoryTears tears = null;
        int frames = 0;
        while ((boot.Staging.Loading || boot.Staging.TearsLoading) && frames < 900) { frames++; yield return Frame(); }
        Log($"the talk's motions and tears loaded after {frames} frames");
        if (before)
        {
            Assert.IsNull(boot.Staging.TearsOf(kaho), "tears came on with cry off");
        }
        else
        {
            tears = boot.Staging.TearsOf(kaho);
            Assert.IsNotNull(tears, "Kaho's tears didn't come on (3d_tears_1031 in the manifest?)");
            Assert.AreEqual("3d_tears_1031", tears.Prefab);
            Assert.IsTrue(tears.SettingsBound, "its TearsSettings didn't bind to the Assembly-CSharp stub");
            // (the stubs are in Assembly-CSharp, which a test can't reference: by name, and no missing scripts)
            var scripts = tears.GetComponents<MonoBehaviour>();
            Assert.IsTrue(scripts.Any(c => c != null && c.GetType().FullName == "SchoolTears.TearsController"), "its TearsController didn't bind");
            Assert.IsFalse(scripts.Any(c => c == null), "the tears prefab has a missing script");
            Assert.AreSame(tears.Handler, kaho.StoryFace?.Tears, "her story face doesn't tell her tears");
            Assert.AreEqual((1, 3), (tears.Handler.Store, tears.Handler.Flow));
            Assert.IsTrue(tears.Animator.GetBool("IsCry"));
            Assert.IsNotEmpty(tears.Handler.RandomFlow, "level 3's flows aren't running (TearsSettings' lists?)");
        }

        // lines 1 and 2: crying, the flows firing; her tears on her face
        int shownMost = 0;
        for (int i = 0; i < 2; i++)
        {
            if (i > 0) boot.Hud.Next();
            Heard();
            for (int f = 0; f < 600 && (f < 75 || boot.Staging.Voice != null); f++)
            {
                yield return Frame();
                if (tears != null) shownMost = Mathf.Max(shownMost, tears.MeshesShown);
            }
            if (before) continue;
            Assert.AreEqual((1, 3), (tears.Handler.Store, tears.Handler.Flow), $"line {i + 1}'s levels");
        }
        if (!before)
        {
            var upperChest = kaho.Animator.GetBoneTransform(HumanBodyBones.UpperChest);
            var spine = tears.GetComponentsInChildren<Transform>(true).First(t => t.name == "Spine_03");
            var head = tears.GetComponentsInChildren<Transform>(true).First(t => t.name == "Head");
            float off = Vector3.Distance(spine.position, upperChest.position);
            float turn = Quaternion.Angle(head.localRotation, kaho.Animator.GetBoneTransform(HumanBodyBones.Head).localRotation);
            Log($"crying: {tears.Handler.Fired} flows fired, at most {shownMost} meshes shown, Spine_03 {off * 1000:F2} mm from her UpperChest, head {turn:F2}° from hers, " +
                $"Expression_{kaho.StoryFace.Target} {tears.Animator.GetFloat("Expression_" + kaho.StoryFace.Target):F2}");
            Assert.Greater(tears.Handler.Fired, 0, "no random flow fired");
            Assert.Greater(shownMost, 0, "none of her tears showed");
            Assert.Less(off, 1e-3f, "the tears' Spine_03 isn't on her UpperChest");
            Assert.Less(turn, 0.01f, "the tears' head isn't turned as hers");
        }

        // lines 3 and 4: dry
        boot.Hud.Next();
        Heard();
        yield return Frame();
        if (!before)
        {
            Assert.AreEqual(0, tears.Handler.Store, "the third line's levels aren't 0");
            Assert.IsFalse(tears.Animator.GetBool("IsCry"));
            Assert.IsEmpty(tears.Handler.RandomFlow);
        }
        for (int f = 0; f < 600 && (f < 75 || boot.Staging.Voice != null); f++) yield return Frame();
        boot.Hud.Next();
        Heard();
        for (int f = 0; f < 600 && (f < 75 || boot.Staging.Voice != null); f++) yield return Frame();

        // Bye: the tears go once nothing of them shows (the close-up stays on her: she's the player and stays where she is,
        // rising into her standing loop; M5b's freezes for a member who walks off)
        boot.EndTalk();
        face.measuring = false;
        Heard();
        for (int f = 0; f < 45; f++) yield return Frame();
        clip.End();
        faces.End();
        Log($"the close-up ended {face.Angle:F0}° round her face; in the talk it kept {face.MinMargin:F2} m to spare, at least {face.Closest:F2} m from another's eyes");
        Assert.GreaterOrEqual(face.MinMargin, -0.01f, "the close-up went into someone's head or had it in its way during the talk");
        if (!before)
        {
            int gone = 0;
            while (boot.Staging.TearsOf(kaho) != null && gone < 30 * 12) { gone++; yield return null; }
            Log($"the tears went {gone / 30f:F1} s after Bye's 1.5 s");
            Assert.IsNull(boot.Staging.TearsOf(kaho), "her tears were never let go");
            Assert.IsTrue(tears == null, "the tears prefab wasn't destroyed");
        }
        Object.Destroy(faceCam.gameObject);
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Sayaka}");
        CampusBootstrap.VirtualStick = null;
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator KahoBlushes()
    {
        CampusBootstrap boot = null;
        CampusBootstrap.Slot slot = null;
        yield return Meet(Rurino, 14, (b, s) => { boot = b; slot = s; });
        var kaho = boot.Player;
        var talk = boot.Talks.Of(Rurino).talks[14];
        Assert.AreEqual(0.3f, talk.lines[0].cues[Kaho].blush, 1e-6f, "the talk's first line doesn't blush Kaho");
        boot.StartTalk();
        Assert.AreSame(slot, boot.Talking, "the talk didn't start");
        yield return null;
        var flush = boot.Staging.FlushOf(kaho);
        Assert.IsNotNull(flush, "Kaho's face has no blush");
        Assert.IsTrue(flush.Found);
        Assert.AreEqual(0.3f, flush.Alpha, 1e-6f, "the first line's blush isn't on at once");
        var face = kaho.GetComponentsInChildren<Renderer>(true).First(r => r.sharedMaterials.Any(m => m != null && m.HasProperty("_EnableSecondaryTex") && m.GetFloat("_EnableSecondaryTex") > 0));
        var block = new MaterialPropertyBlock();
        face.GetPropertyBlock(block);
        Assert.AreEqual(0.3f, block.GetColor(FaceFlush.SecondaryColor).a, 1e-6f, "the face renderer doesn't carry it");
        Log($"blush on {face.name} ({face.sharedMaterials.First(m => m.HasProperty("_EnableSecondaryTex")).shader.name}): {flush.Alpha}");
        for (int f = 0; f < 60; f++) yield return null;

        // drawn the same at 0 and 1: the game's shaders don't draw it
        var faceCam = FaceCamera.On(kaho, boot.Slots.Select(x => x.member)).Cam;
        Color32[] at0 = null, at1 = null;
        flush.Set(0);
        Shot(faceCam, "unity_blush_0", 480, 480, t => at0 = t.GetPixels32());
        flush.Set(1);
        Shot(faceCam, "unity_blush_1", 480, 480, t => at1 = t.GetPixels32());
        int differ = at0.Zip(at1, (a, b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 6 ? 1 : 0).Sum();
        int colours = at0.Select(p => (p.r, p.g, p.b)).Distinct().Count();
        Log($"the face at _SecondaryColor.a 0 and 1: {differ} of {at0.Length} pixels differ ({colours} colours in the picture)");
        Assert.Greater(colours, 200, "the face camera sees hardly anything");
        Assert.AreEqual(0, differ, "the blush drew something: the costume's shader samples _SecondaryTex after all");
        Object.Destroy(faceCam.gameObject);

        boot.EndTalk();
        Assert.AreEqual(0, flush.Alpha, 1e-6f, "her blush isn't back to the material's own");
        face.GetPropertyBlock(block);
        Assert.AreEqual(0, block.GetColor(FaceFlush.SecondaryColor).a, 1e-6f, "the face renderer kept the blush");
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Rurino}");
        CampusBootstrap.VirtualStick = null;
    }

    protected override IEnumerator TearDownMore()
    {
        // (a failed check leaves these behind otherwise)
        foreach (var f in Object.FindObjectsOfType<FaceCamera>()) Object.Destroy(f.gameObject);
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Sayaka}");
        PlayerPrefs.DeleteKey($"campus.talk.{Kaho}.{Rurino}");
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.path.StartsWith("Assets/school-resources")) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}

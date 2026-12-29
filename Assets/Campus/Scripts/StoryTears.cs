using System.Collections.Generic;
using System.Linq;
using SchoolTears;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The story's tears on a talk's faces (#128): the game's SchoolTears.TearsHandler, TearsController and TearsAnimator
    /// as hasu-web-reader's src/engine/storyTears.ts ports them (docs/story-reader.md, "Tears"; RVAs from there), on the
    /// tears prefab's own Animator (tears_controller_&lt;chr&gt;, which Unity runs as the game does). Pure logic over the
    /// Animator's parameters (IParams), so EditMode tests can drive it; StoryTears puts the prefab on a member.
    ///  - SetCryLv / StopCry / StopCryFlowOnly: a store level (1 the first hold, 2 the second, fuller one) and a flow level
    ///    (3–5) through TearsController.SetCryLevel: 0 IsCry off; 1 IsCry; 2 IsCry + 2ndCry; 3 random flows from
    ///    TearsSettings' level-3 Flow_* triggers, CanLoop off; 4 / 5 their own lists with CanLoop on (the long streaks keep
    ///    looping). Each level resets the random flow and its triggers.
    ///  - the random flow (StartRandomFlow): each of the level's Flow_* triggers counts down a time drawn in [min, max]
    ///    (1–3 s) and fires when it runs out, then draws again. The countdowns start when the prefab loads
    ///    (SetupFlowDictionary) and keep their place between levels.
    ///  - SetExpression (from StoryEmotion's TransitionEmotions each frame of an expression change: ITears) sets
    ///    Expression_&lt;name&gt; to the ratio and every other Expression_* above 0 to 1 - ratio, for the names the
    ///    controller lists; SetBlink (from TransitionBlink) the closing eyelid's weight / 100.
    /// </summary>
    public class TearsHandler : StoryEmotion.ITears
    {
        /// <summary>The Animator's parameters (the prefab's Animator, or a test's).</summary>
        public interface IParams
        {
            IEnumerable<(string name, AnimatorControllerParameterType type, float defaultFloat)> Parameters { get; }
            void SetBool(string name, bool value);
            bool GetBool(string name);
            void SetFloat(string name, float value);
            float GetFloat(string name);
            void SetTrigger(string name);
            void ResetTrigger(string name);
        }

        /// <summary>TearsHandler.SetCryLv's default flow interval (s), which no story command overrides.</summary>
        public const float MinInterval = 1, MaxInterval = 3;

        readonly IParams anim;
        readonly System.Func<CryLevel, string[]> autoCry;
        readonly System.Func<float, float, float> range;
        /// <summary>Every Flow_ trigger's countdown (s), in the controller's order.</summary>
        readonly List<string> flows = new List<string>();
        readonly Dictionary<string, float> flowTimers = new Dictionary<string, float>();
        readonly List<string> expressionNames;
        List<string> randomFlow = new List<string>();
        float minInterval = MinInterval, maxInterval = MaxInterval;

        /// <summary>TearsHandler.nowLvStore / nowLvFlow.</summary>
        public int Store { get; private set; }
        public int Flow { get; private set; }
        /// <summary>The Flow_* triggers the random flow is firing now, and how many it has fired (for checks).</summary>
        public IReadOnlyList<string> RandomFlow => randomFlow;
        public int Fired { get; private set; }

        /// <summary>
        /// `autoCry` is TearsSettings.GetAutoCrySetting; `range` UnityEngine.Random.Range(min, max) (a test's fixed draw).
        /// </summary>
        public TearsHandler(IParams anim, System.Func<CryLevel, string[]> autoCry, System.Func<float, float, float> range = null)
        {
            this.anim = anim;
            this.autoCry = autoCry;
            this.range = range ?? Random.Range;
            var ps = anim.Parameters.ToList();
            expressionNames = ps.Where(p => p.type == AnimatorControllerParameterType.Float && p.name.Contains("Expression_")).Select(p => p.name).ToList();
            // SetupFlowDictionary [0x451C4D8]: every Flow_ trigger's countdown, drawn with the constructor's interval (1, 3)
            foreach (var p in ps.Where(p => p.type == AnimatorControllerParameterType.Trigger && p.name.Contains("Flow_")))
            {
                flows.Add(p.name);
                flowTimers[p.name] = Range();
            }
            SetCryLevel(0); // TearsHandler.Init
        }

        float Range() => range(minInterval, maxInterval);

        void ResetRandomFlow()
        {
            randomFlow = new List<string>();
            foreach (var p in flows) anim.ResetTrigger(p); // ResetTriggers
        }

        /// <summary>TearsController.SetCryLevel [0x451DE90].</summary>
        void SetCryLevel(int level)
        {
            if (level < 0 || level > 5) return;
            if (level <= 2)
            {
                anim.SetBool("IsCry", level > 0);
                anim.SetBool("2ndCry", level == 2);
                anim.SetBool("CanLoop", false);
                ResetRandomFlow();
                return;
            }
            anim.SetBool("IsCry", true);
            ResetRandomFlow();
            anim.SetBool("CanLoop", level >= 4);
            var list = autoCry((CryLevel)level) ?? new string[0];
            randomFlow = flows.Where(list.Contains).ToList();
        }

        /// <summary>TearsHandler.ConvertCryLevel [0x3F0D268]: 0 outside 0–5.</summary>
        static int Convert(int level) => level < 0 || level > 5 ? 0 : level;

        /// <summary>TearsHandler.SetCryLv [0x3F0D13C]: a flow level of 1 or 2 is dropped; store 0 stops everything.</summary>
        public void SetCryLv(int store, int flow, float min = MinInterval, float max = MaxInterval)
        {
            store = Convert(store);
            flow = Convert(flow);
            int f = flow == 1 || flow == 2 ? 0 : flow;
            Store = store;
            Flow = f;
            minInterval = min;
            maxInterval = max;
            if (store == 0) StopCry();
            else if (f == 0) SetCryLevel(store);
            else
            {
                SetCryLevel(store);
                SetCryLevel(f);
            }
        }

        /// <summary>TearsHandler.StopCry [0x3F0D1D4]: levels 0, FlowSpeed back to 1.</summary>
        public void StopCry()
        {
            Store = 0;
            Flow = 0;
            SetCryLevel(0);
            anim.SetFloat("FlowSpeed", 1);
        }

        /// <summary>
        /// A tears command's levels ([涙再生 c store flow], [全涙停止 c], [流涙停止 c]: the line's cue or event), as the
        /// command applies them (the random flow starts over).
        /// </summary>
        public void Command(int store, int flow)
        {
            if (store == 0) StopCry();
            else SetCryLv(store, flow);
        }

        /// <summary>A line's levels, read in order: applied only where they differ from the ones in force (as SetCryLv keeps them).</summary>
        public void SetLevels(int store, int flow)
        {
            store = Convert(store);
            flow = Convert(flow);
            if (flow == 1 || flow == 2) flow = 0;
            if (store == 0 ? Store != 0 : store != Store || flow != Flow) Command(store, flow);
        }

        /// <summary>TearsAnimator.SetExpression [0x451CE68], through TearsHandler.ConvertExpressionWait (the ratio, 0–1).</summary>
        public void SetExpression(string name, float value)
        {
            var key = "Expression_" + name;
            if (!expressionNames.Contains(key)) return;
            foreach (var p in expressionNames)
                if (p != key && anim.GetFloat(p) > 0) anim.SetFloat(p, 1 - value);
            anim.SetFloat(key, value);
        }

        /// <summary>TearsAnimator.SerBlink [0x451CC94], through ConvertBlinkWait (the eyelid's weight / 100, 0–1).</summary>
        public void SetBlink(float value) => anim.SetFloat("Blink", value);

        /// <summary>
        /// Where a talk starts on a line she's crying on (the reader's restart, for a jump): her expressions as the line
        /// has them (the latest few, oldest first: each SetExpression'd in full), then its levels. The Animator's states
        /// and parameters must be at their defaults first (StoryTears.Restart rebinds it).
        /// </summary>
        public void Restart(int store, int flow, IEnumerable<string> emotions)
        {
            foreach (var e in emotions ?? Enumerable.Empty<string>()) SetExpression(e, 1);
            Command(store, flow);
        }

        /// <summary>The random flow's step, each frame before the Animator (its subscriptions run in Update).</summary>
        public void Update(float dt)
        {
            foreach (var k in randomFlow)
            {
                float t = flowTimers[k] - dt;
                if (t < 0)
                {
                    anim.SetTrigger(k);
                    Fired++;
                    flowTimers[k] = Range();
                }
                else flowTimers[k] = t;
            }
        }
    }

    /// <summary>
    /// A member's tears prefab (3d_tears_&lt;cid&gt;) on the walk (#128), as the game's ModelHandler.OnTearLoaded puts it on
    /// the costume: under her costume's root, its own Spine_03 / Neck / Head following her body through its
    /// FaceBonesCopier (FaceBones: UpperChest's world pose, the Neck's and Head's local rotations), its Animator
    /// (tears_controller_&lt;chr&gt;) driven by TearsHandler, its 26 meshes in the costumes' toon shaders and 26 World-space
    /// ParticleSystems as the game has them. Its TearsSettings and TearsController bind to stubs
    /// (Assets/Campus/GameScriptsAssemblyCSharp). Runs after CampusMember (her pose, KeepOverFeet) so the copy is of the
    /// frame's body.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class StoryTears : MonoBehaviour, TearsHandler.IParams
    {
        /// <summary>How long a restart runs the Animator (s), as the reader's does on a jump (without particles).</summary>
        public const float RestartSeconds = 2;

        Animator animator;
        FaceBones bones;
        ParticleSystem[] particles;
        SkinnedMeshRenderer[] meshes;

        public TearsHandler Handler { get; private set; }
        /// <summary>The prefab's group name (3d_tears_1031) and who wears it.</summary>
        public string Prefab { get; private set; }
        public CampusMember Member { get; private set; }
        /// <summary>Whether its TearsSettings bound (else no random flows: logged).</summary>
        public bool SettingsBound { get; private set; }
        public Animator Animator => animator;
        /// <summary>How many of its meshes and particles show now (for checks, and to tell when they're all gone).</summary>
        public int MeshesShown => meshes.Count(m => m != null && m.gameObject.activeInHierarchy && m.enabled);
        public int ParticlesAlive => particles.Sum(p => p != null ? p.particleCount : 0);

        /// <summary>The prefab on her (its bundle loaded by the caller), or null (logged) where it has no Animator.</summary>
        public static StoryTears Attach(GameObject prefab, string name, CampusMember member)
        {
            var go = Instantiate(prefab, member.transform, false);
            go.name = name;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = member.gameObject.layer;
            var settings = go.GetComponentInChildren<ITearsSettings>(true);
            var animator = settings != null ? settings.TearsAnimator : null;
            if (animator == null) animator = go.GetComponentInChildren<Animator>(true);
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                Debug.LogWarning($"[campus] {name}: no Animator with a controller; no tears on {member.name}");
                Destroy(go);
                return null;
            }
            var tears = go.AddComponent<StoryTears>();
            tears.Prefab = name;
            tears.Member = member;
            tears.animator = animator;
            tears.SettingsBound = settings != null;
            if (settings == null) Debug.LogWarning($"[campus] {name}: its TearsSettings didn't bind (Assembly-CSharp stubs); no random flows");
            tears.bones = FaceBones.Create(go, member.Animator);
            tears.particles = go.GetComponentsInChildren<ParticleSystem>(true);
            tears.meshes = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            tears.Handler = new TearsHandler(tears, l => settings?.GetAutoCrySetting(l));
            Debug.Log($"[campus] {name} on {member.name}: {tears.meshes.Length} meshes, {tears.particles.Length} particle systems, " +
                      $"{animator.layerCount} layers, settings {(settings != null ? "bound" : "missing")}");
            return tears;
        }

        /// <summary>
        /// A talk starting on a line she's crying on (the reader's restart): the Animator from its default states and
        /// parameters, her expressions and the line's levels, run RestartSeconds without particles, so the line shows the
        /// tears it has by then.
        /// </summary>
        public void Restart(int store, int flow, IEnumerable<string> emotions)
        {
            animator.Rebind();
            Handler.Restart(store, flow, emotions);
            const float step = 1 / 30f;
            for (float t = 0; t < RestartSeconds; t += step)
            {
                Handler.Update(step);
                animator.Update(step);
            }
            // (what the steps switched on starts its particles on its own clock: those of the run are let go; a looping
            // one keeps emitting, a burst's is over)
            foreach (var p in particles)
            {
                if (p == null) continue;
                if (p.main.loop) p.Clear(false);
                else p.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            bones?.Copy();
        }

        void Update()
        {
            Handler?.Update(Time.deltaTime);
        }

        void LateUpdate()
        {
            bones?.Copy();
        }

        // TearsHandler.IParams on the prefab's Animator
        public IEnumerable<(string name, AnimatorControllerParameterType type, float defaultFloat)> Parameters =>
            animator.parameters.Select(p => (p.name, p.type, p.defaultFloat));
        public void SetBool(string name, bool value) => animator.SetBool(name, value);
        public bool GetBool(string name) => animator.GetBool(name);
        public void SetFloat(string name, float value) => animator.SetFloat(name, value);
        public float GetFloat(string name) => animator.GetFloat(name);
        public void SetTrigger(string name) => animator.SetTrigger(name);
        public void ResetTrigger(string name) => animator.ResetTrigger(name);
    }
}

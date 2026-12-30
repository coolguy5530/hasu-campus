using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Part = HasuCampus.HudKit.Part;

namespace HasuCampus
{
    /// <summary>
    /// Carrying boxes into Kaho's room (M10b, #38): a place of its own, built from the scene where Sayaka and Rurino
    /// bring Kaho's boxes up to her room (104-ep1-part17; StoryScene reads it): her room ppadv202_kahoroom with its desk
    /// and chair, the boxes already stacked in it and her notes, where the scene shows them; Sayaka and Rurino by the
    /// door holding boxes as they come in (mot_00_04490, ppadv320 on the hand at the scene's offsets).
    ///
    /// She lifts each box (mot_00_02160, the box in her hands where the story's load is taken up, 2.0 s in, with its
    /// sound), holds it (04490) while a marker sweeps over the stack she faces, and sets it down (02161, landing where the
    /// story's load is put down, 2.5 s in, with its sound): single boxes (ppadv320) on the left stack, doubles
    /// (ppadv365, as Sayaka carries one in 104-ep3-part8, at the same offsets) on the right. The rules are BoxRound's
    /// (borrowed: docs/data-not-from-the-dump.md). Where she stands, the two stacks and the next box on the floor are
    /// ours (composed), as is the camera: the walk's own, behind her, as the scene's 10° shots can't take in a stack
    /// growing 2 m. A stack full to the ceiling (2.25 m) slides further into the room and a fresh one starts (composed:
    /// the user, 2026-12-25). Space lifts and sets down, A/D picks the stack, Esc goes back to the dorm.
    /// </summary>
    public sealed class BoxParty : CampusMinigame
    {
        public const string Slug = "104-ep1-part17";
        /// <summary>Its place's id (CampusPlaces), reached from the dorm's corridor (CampusDoors).</summary>
        public const string PlaceId = "boxes";
        const string Sayaka = "さやか", Rurino = "瑠璃乃", Kozue = "梢";
        const string Room = "ppadv202_kahoroom";
        /// <summary>The turn Sayaka and Rurino come into her room with their boxes.</summary>
        const int HelpersTurn = 9;
        const string Lift = "mot_00_02160", Put = "mot_00_02161", HoldBox = "mot_00_04490";
        public const string Single = "ppadv320_cardboard", Double = "ppadv365_cardboard_doble";
        public const string LiftSound = "se_adv_materials_lift_0001", PutSound = "se_adv_materials_put_0002";
        /// <summary>Where the lift takes the load up and the put lays it down (s into each), from the scenes that use them.</summary>
        const string LiftScene = "103-ep1-part2", PutScene = "104-ep4-part1";
        const int LiftTurn = 35, PutTurn = 0;

        /// <summary>
        /// Ours (composed): where she stands and faces, the two stacks' feet (singles left, doubles right), the next box. Left
        /// of her desk (x −0.93 to 0.93, z −1.45 to −0.95) and in front of it, between the left wall (x −1.6, its door from
        /// z −0.7 to 0.3) and her chair (x from −0.36, z −0.83 to −0.16), short of the bed (z from 0.62) and the scene's
        /// boxes (x from 0.23). The camera behind her sees in through the back wall; to the desk's right, the room's corner
        /// column (x from 1.5) stood in its way. The singles' stack stands before the door, so the left wall doesn't hide
        /// it, and the doubles' far enough left that the chair's back doesn't; the next box waits in the corner between
        /// the desk and that wall.
        /// </summary>
        public static readonly Vector3 StandAt = new Vector3(-1f, -1.25f, -0.55f);
        const float StandYaw = 0;
        static readonly Vector3[] StackAt = { new Vector3(-1.35f, -1.25f, 0.1f), new Vector3(-0.65f, -1.25f, 0.1f) };
        static readonly Vector3 NextAt = new Vector3(-1.27f, -1.25f, -1.15f);
        /// <summary>The walk's camera behind her, high enough to see the stacks' tops and near enough to stay in the room.</summary>
        const float CameraPitch = 28, CameraDistance = 1.7f;
        /// <summary>
        /// Her box in her hands (HoldInHands): her hands this far above its bottom (m), and her body this far in front of
        /// the bones it keeps clear of (her spine to her head: her clothes and chest, with a little air).
        /// </summary>
        const float HandsAboveBottom = 0.06f, BodyDepth = 0.15f;
        /// <summary>
        /// Her hands on her box's sides (ToTheSide): the innermost of her hand (her palm, her thumb) this far out from each
        /// side (m), and her wrist this far in from its back edge (just behind it: with her arms near straight to a box held
        /// out from her chest, a wrist further along the side brought her forearm in through its back corner; her fingers
        /// reach on along the side).
        /// </summary>
        const float HandGap = 0.01f, GripIn = -0.01f;
        /// <summary>How long her arms take to go back to her motion's as she lets her box go (s).</summary>
        const float ArmBlend = 0.2f;
        /// <summary>The bones her box keeps clear of: her body from her knees to her head (she squats to lift and set down).</summary>
        public static readonly IReadOnlyList<HumanBodyBones> HoldClearOf = new[]
        {
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck,
            HumanBodyBones.Head,
        };
        /// <summary>How fast her box moves out or back from her body as her pose changes (m/s), so it doesn't jump.</summary>
        const float PushRate = 1.2f;
        /// <summary>How high a stack may go in her room before it's carried further in (m: its ceiling is about 2.3 m).</summary>
        const float MaxStack = 2.25f;
        /// <summary>
        /// Where a full stack slides as it's carried in (m), each stack's own way into the room (the singles' towards the
        /// bed's foot, the doubles' to the room's middle, clear of the bed), and how long it takes (s).
        /// </summary>
        static readonly Vector3[] CarryBy = { new Vector3(0, 0, 0.6f), new Vector3(0.5f, 0, 0) };
        /// <summary>Each stack's foot, and where a full one ends up as it's carried in (the tests check both stand clear).</summary>
        public static IReadOnlyList<Vector3> StackFeet => StackAt;
        public static IReadOnlyList<Vector3> CarriedTo => StackAt.Select((at, i) => at + CarryBy[i]).ToList();
        const float CarryTime = 1.2f;
        const string BestKey = "campus.boxes.best";
        /// <summary>Its one-time tip's id (MinigameHud.Tip).</summary>
        public const string TipCentre = "boxes.centre";
        /// <summary>A test's seed for the boxes (else the clock's).</summary>
        public static int? FixedSeed;

        public BoxRound Round { get; private set; }
        public Func<KeyCode, bool> KeyDown = Input.GetKeyDown;
        /// <summary>The boxes standing on each stack, bottom first.</summary>
        public IReadOnlyList<GameObject> Stack(int i) => stacks[i];
        /// <summary>The box in her hands, or null.</summary>
        public GameObject InHand => inHand;

        StoryScene scene;
        Light sun;
        /// <summary>
        /// The scene's light (its rotation, as the story sets it on the world facing its cameras: (0, 0, 0) is "from the
        /// camera side", story-reader.md), turned with the walk's camera, which looks from behind her: kept in the world,
        /// it lit her back, and her face, turned to the camera, was in shadow. LateUpdate.
        /// </summary>
        Quaternion storyLight = Quaternion.identity;
        /// <summary>How far in front of her hands her box is held (m; HoldInHands), or null to place it at once.</summary>
        float? push;
        /// <summary>Her box as last held (its middle, turn and half size: HoldInHands), for her arms on it (ToTheSide).</summary>
        (Vector3 centre, Quaternion turn, Vector3 half) held;
        /// <summary>How far her arms are bent onto her box (0 her motion's, 1 on it: on at once, back over ArmBlend s).</summary>
        float arms;
        /// <summary>Her finger joints and their rest turns (OpenFingers), found once.</summary>
        List<(Transform, Quaternion)>[] openFingers;
        /// <summary>Everything on each of her hands (left [0], right [1]), found once: how far in it reaches (ToTheSide).</summary>
        readonly Transform[][] handParts = new Transform[2][];
        BoxHud hud;
        readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        readonly Dictionary<string, (AnimationClip a, AnimationClip l)> motions = new Dictionary<string, (AnimationClip, AnimationClip)>();
        StoryScene.Item carried;
        float liftAt, putAt;
        readonly List<GameObject>[] stacks = { new List<GameObject>(), new List<GameObject>() };
        readonly Transform[] stackRoots = new Transform[2];
        /// <summary>Each kind's size at the scene's scale (across, up, deep) and how far below its pivot its bottom is.</summary>
        readonly Dictionary<string, (Vector3 size, float bottom, Vector3 middle)> sizes = new Dictionary<string, (Vector3, float, Vector3)>();
        readonly List<CampusMember> helpers = new List<CampusMember>();
        readonly List<GameObject> falling = new List<GameObject>();
        readonly List<(Transform group, int stack, float t)> carrying = new List<(Transform, int, float)>();
        int carriedWas;
        GameObject nextBox, inHand, marker;
        string carriedKind;
        Material markerMaterial;
        BoxRound.Phase phaseWas;
        int gradedWas, boxWas = -1;
        bool lifted;
        float yaw;

        protected override IEnumerator Build(Action<bool> done)
        {
            scene = StoryScene.Load(Slug);
            if (scene == null) { done(false); yield break; }
            var set = scene.Props(0, 999);
            var held = scene.ItemOf(Sayaka, "cardboard_sa");
            // (Sayaka and Rurino come in at turn 9, where the scene shows her room again a little further forward: their
            // places taken into turn 0's room, which is the one built)
            Vector3 RoomAt(int turn) => scene.Props(turn, 999).FirstOrDefault(p => p.id == Room).pose.position;
            var shift = RoomAt(0) - RoomAt(HelpersTurn);
            var helperAt = new[] { (Sayaka, 1032, "cardboard_sa"), (Rurino, 1033, "cardboard_ru") }
                .Select(h => (cid: h.Item2, at: scene.PlaceOf(h.Item1, HelpersTurn, 99), item: scene.ItemOf(h.Item1, h.Item3))).ToList();
            var lift = StoryScene.Load(LiftScene);
            var putScene = StoryScene.Load(PutScene);
            if (set.Count == 0 || held == null)
            {
                Debug.LogError($"[campus] {Slug} doesn't have the boxes' staging");
                done(false);
                yield break;
            }
            carried = held.Value;
            // where each motion takes up and lays down its load, from the story's own cues (2.0 s and 2.5 s)
            liftAt = (lift?.SoundAt(LiftTurn, LiftSound) ?? 4.5f) - (lift?.MotionAt(LiftTurn, Kozue, Lift) ?? 2.5f);
            putAt = (putScene?.SoundAt(PutTurn, PutSound) ?? 6.5f) - (putScene?.MotionAt(PutTurn, Kozue, Put) ?? 4f);

            foreach (var id in set.Select(p => p.id).Concat(new[] { Single, Double }).Distinct())
                yield return LoadProp(id, prefabs);
            if (prefabs[Single] == null || prefabs[Double] == null)
            {
                Debug.LogError("[campus] the boxes didn't load (run tools/make_manifest.py again?)");
                done(false);
                yield break;
            }
            foreach (var m in new[] { Lift, Put, HoldBox })
            {
                bool ok = false;
                yield return LoadMotion(m, motions, x => ok = x);
                if (!ok) { done(false); yield break; }
            }
            yield return CampusSound.Load(LiftSound, PutSound);

            foreach (var p in set)
                if (prefabs.TryGetValue(p.id, out var prefab) && prefab != null)
                {
                    var go = Instantiate(prefab, p.pose.position, p.pose.Rotation, transform);
                    go.name = p.alias;
                    go.transform.localScale = p.pose.scale;
                }
            var light = scene.LightAt(0, 999);
            sun = StoryLight();
            sun.color = light?.colour ?? Color.white;
            storyLight = Quaternion.Euler(light?.rotation ?? new Vector3(20, 0, 0));
            foreach (var kind in new[] { Single, Double }) sizes[kind] = SizeOf(kind);
            for (int i = 0; i < 2; i++)
            {
                stackRoots[i] = new GameObject($"Stack {i}").transform;
                stackRoots[i].SetParent(transform, false);
                stackRoots[i].position = StackAt[i];
            }
            markerMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            markerMaterial.SetColor("_BaseColor", new Color(0.4f, 1f, 0.55f));
            marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(marker.GetComponent<Collider>());
            marker.name = "Marker";
            marker.transform.SetParent(transform, false);
            marker.GetComponent<Renderer>().sharedMaterial = markerMaterial;
            marker.SetActive(false);

            // Sayaka and Rurino by the door with boxes, as they come in (whoever you aren't)
            foreach (var (cid, at, item) in helperAt)
            {
                if (cid == boot.PlayerCid || at == null || item == null) continue;
                GameObject go = null;
                yield return Cast(cid, g => go = g);
                if (go == null) continue;
                var m = go.AddComponent<CampusMember>();
                m.Init(CampusBootstrap.CostumeOf(cid), motions[HoldBox].l ?? motions[HoldBox].a, boot.Breathing, null, null, moves: false);
                m.PlaceAt(at.Value.position + shift, at.Value.rotation.y);
                StoryScene.Attach(m, prefabs[Single], item.Value);
                helpers.Add(m);
            }
            done(true);
        }

        /// <summary>
        /// A box kind at the scene's scale: its size across (x), up (y) and deep (z), its bottom below its pivot and its
        /// middle from its pivot, from its renderers' bounds (the scene's first box stands 0.2 m up: the pivot isn't the
        /// bottom).
        /// </summary>
        (Vector3 size, float bottom, Vector3 middle) SizeOf(string kind)
        {
            var go = Instantiate(prefabs[kind], Vector3.zero, Quaternion.identity);
            go.transform.localScale = carried.pose.scale;
            var rs = go.GetComponentsInChildren<Renderer>();
            (Vector3, float, Vector3) result = (new Vector3(0.4f, 0.3f, 0.4f), 0, new Vector3(0, 0.15f, 0));
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
                result = (b.size, -b.min.y, b.center);
            }
            Destroy(go);
            Debug.Log($"[campus] {kind}: {result.Item1:F2} m, bottom {result.Item2:F2} m below its pivot");
            return result;
        }

        /// <summary>A box kind's size at the scene's scale (across, up, deep), as measured when the place was built.</summary>
        public Vector3 BoxSize(string kind) => sizes[kind].size;

        /// <summary>Where a box of a kind goes to stand with its bottom at `foot`.</summary>
        Vector3 Standing(string kind, Vector3 foot) => foot + Vector3.up * sizes[kind].bottom;

        public override bool Running => Round != null;
        public override MinigameHud Hud => hud;

        public override void Begin()
        {
            TakeCamera(true, CameraPitch, CameraDistance, Color.black);
            hud = new BoxHud(boot.Hud) { Again = NewRound, Back = () => boot.LeaveGame() };
            boot.Player.held = true;
            boot.Player.wantSpeed = 0;
            boot.Player.Stand();
            boot.Player.PlaceAt(StandAt, StandYaw);
            boot.Player.AfterPose += OnPose;
            yaw = StandYaw;
            NewRound();
        }

        void NewRound()
        {
            foreach (var s in stacks) { foreach (var b in s) Destroy(b); s.Clear(); }
            foreach (var (g, _, _) in carrying) if (g != null) Destroy(g.gameObject);
            carrying.Clear();
            var lift = motions[Lift].a != null ? motions[Lift].a.length : 4.6f;
            int Fits(string kind) => Mathf.Max(1, Mathf.FloorToInt(MaxStack / sizes[kind].size.y));
            Round = new BoxRound(Mathf.Min(liftAt + 0.4f, lift), putAt, FixedSeed ?? Environment.TickCount, Fits(Single), Fits(Double));
            carriedWas = 0;
            hud.HideResult();
            phaseWas = BoxRound.Phase.Result;
            gradedWas = 0;
            boxWas = -1;
            OnReady();
        }

        void LateUpdate()
        {
            if (boot != null && boot.Follow != null) TurnLight(boot.Follow.transform.eulerAngles.y);
        }

        void Update()
        {
            if (Round == null || boot.Player == null) return;
            hud.Tick();
            UpdateFalling();
            UpdateCarrying();
            UpdateWobble();
            if (KeysBlocked()) return;
            if (KeyDown(KeyCode.Escape)) { boot.LeaveGame(); return; }
            if (Round.phase == BoxRound.Phase.Result)
            {
                if (KeyDown(KeyCode.Space) || KeyDown(KeyCode.Return)) NewRound();
                return;
            }
            int turn = (KeyDown(KeyCode.D) || KeyDown(KeyCode.RightArrow) ? 1 : 0) - (KeyDown(KeyCode.A) || KeyDown(KeyCode.LeftArrow) ? 1 : 0);
            Round.Update(Time.deltaTime, KeyDown(KeyCode.Space), turn);
            Show();
        }

        void Show()
        {
            var r = Round;
            if (r.graded != gradedWas) { gradedWas = r.graded; OnGraded(); }
            if (r.phase == BoxRound.Phase.Ready && r.boxIndex != boxWas) OnReady();
            if (r.phase != phaseWas)
            {
                switch (r.phase)
                {
                    case BoxRound.Phase.Lifting: OnLift(); break;
                    case BoxRound.Phase.Aiming: OnAim(); break;
                    case BoxRound.Phase.Placing: OnPlace(); break;
                    case BoxRound.Phase.Result: OnResult(); break;
                }
                phaseWas = r.phase;
            }
            if (!lifted && (r.phase == BoxRound.Phase.Lifting ? r.phaseTime >= liftAt : r.phase == BoxRound.Phase.Aiming || r.phase == BoxRound.Phase.Placing))
                TakeUp();
            // she faces the stack she's picked (straight ahead between them while she lifts)
            float want = r.phase == BoxRound.Phase.Aiming || r.phase == BoxRound.Phase.Placing ? Bearing(StandAt, StackAt[r.stack]) : StandYaw;
            yaw = Mathf.MoveTowardsAngle(yaw, want, 200 * Time.deltaTime);
            boot.Player.transform.rotation = Quaternion.Euler(0, yaw, 0);
            boot.Follow.yaw = Mathf.MoveTowardsAngle(boot.Follow.yaw, (StandYaw + yaw) / 2, 120 * Time.deltaTime);
            if (r.phase == BoxRound.Phase.Aiming) PlaceMarker(r.stack, r.marker);
            else marker.SetActive(false);
            if (r.phase != BoxRound.Phase.Result)
            {
                hud.ShowRound(r);
                if (r.phase == BoxRound.Phase.Ready) hud.Hint(Part.Key("Space"), Part.Words("Lift"));
                else if (r.phase == BoxRound.Phase.Aiming) hud.Hint(Part.Key("A"), Part.Key("D"), Part.Words("Stack"), Part.Gap, Part.Key("Space"), Part.Words("Set down"));
                else hud.Hint();
            }
        }

        string Kind => Round.doubled ? Double : Single;

        /// <summary>
        /// Where on a stack a box of a kind goes, `offset` of its width off the middle, in the stack's own frame (it sways):
        /// on its top, as many boxes up as stand on it, its pivot its bottom's height above that.
        /// </summary>
        Vector3 OnStack(int s, string kind, float offset) =>
            new Vector3(offset * sizes[kind].size.x, stacks[s].Count * sizes[s == 0 ? Single : Double].size.y + sizes[kind].bottom, 0);

        void PlaceMarker(int s, float offset)
        {
            var size = sizes[Kind].size;
            marker.SetActive(true);
            marker.transform.SetParent(stackRoots[s], false);
            marker.transform.localPosition = OnStack(s, Kind, offset) - Vector3.up * (sizes[Kind].bottom - 0.01f);
            marker.transform.localRotation = Quaternion.identity;
            marker.transform.localScale = new Vector3(size.x, 0.02f, size.z);
        }

        void OnReady()
        {
            boxWas = Round.boxIndex;
            lifted = false;
            boot.Player.EndAct();
            if (inHand != null) { Destroy(inHand); inHand = null; }
            if (nextBox != null) Destroy(nextBox);
            nextBox = Instantiate(prefabs[Kind], Standing(Kind, NextAt), Quaternion.identity, transform);
            nextBox.transform.localScale = carried.pose.scale;
            nextBox.name = "Next box";
        }

        void OnLift() => boot.Player.Act(motions[Lift].a, motions[Lift].l);

        /// <summary>The box off the floor and into her hands (where the lift takes its load up, or late if a frame skipped it).</summary>
        void TakeUp()
        {
            lifted = true;
            nextBox.SetActive(false);
            carriedKind = Kind;
            inHand = Instantiate(prefabs[carriedKind], transform);
            inHand.transform.localScale = carried.pose.scale;
            inHand.name = carriedKind;
            push = null; // (where it starts, at once; OnPose holds it from her next pose)
            CampusSound.Play(this, LiftSound);
        }

        /// <summary>
        /// The box in her hands, held between them each frame as her motion has them (ours, composed: the scene's carry is
        /// Sayaka's, on her right hand at a single's offsets, which put a double through her chest and swung a single into
        /// her as she set it down): upright and square to her, between her hands a little above its bottom, and pushed out
        /// until its near face is in front of her body where it's as high as the box (easing out and back, PushRate).
        /// </summary>
        void HoldInHands()
        {
            var a = boot.Player.Animator;
            Transform left = a.GetBoneTransform(HumanBodyBones.LeftHand), right = a.GetBoneTransform(HumanBodyBones.RightHand);
            if (left == null || right == null) return;
            var forward = boot.Player.transform.forward;
            var mid = (left.position + right.position) / 2;
            var (size, _, middle) = sizes[carriedKind];
            float bottom = mid.y - HandsAboveBottom, top = bottom + size.y;
            // her front where it's as high as the box (bent over it, her chest above its top doesn't push it on)
            float? front = null;
            foreach (var b in HoldClearOf)
                if (a.GetBoneTransform(b) is Transform t && t.position.y > bottom - BodyDepth && t.position.y < top + BodyDepth)
                    front = Mathf.Max(front ?? float.MinValue, Vector3.Dot(t.position - mid, forward) + BodyDepth);
            float want = front is float f ? Mathf.Max(0, f + size.z / 2) : 0;
            push = push is float p ? Mathf.MoveTowards(p, want, PushRate * Time.deltaTime) : want;
            var rotation = Quaternion.LookRotation(forward, Vector3.up);
            var centre = mid + forward * push.Value + Vector3.up * (size.y / 2 - HandsAboveBottom);
            inHand.transform.SetPositionAndRotation(centre - rotation * middle, rotation);
            held = (centre, rotation, size / 2);
        }

        /// <summary>Her pose done (CampusMember.AfterPose): her box where her hands hold it, then her hands on its sides.</summary>
        void OnPose(CampusMember m)
        {
            if (inHand != null) HoldInHands();
            // her arms onto it as it comes into her hands (it comes off the floor at once, and her motion's hands, nearer
            // together than a double is wide, would come out through its sides), and back to her motion's as she lets it go
            // (from where it was)
            arms = inHand != null ? 1 : Mathf.MoveTowards(arms, 0, Time.deltaTime / ArmBlend);
            if (arms <= 0) return;
            var a = m.Animator;
            openFingers ??= OpenFingers(a);
            ToTheSide(a, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -1);
            ToTheSide(a, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1);
        }

        /// <summary>
        /// Her finger joints (all but her thumbs' roots) and their turn in her costume's rest pose (its Avatar's skeleton),
        /// her left hand's [0] and her right's [1].
        /// </summary>
        static List<(Transform, Quaternion)>[] OpenFingers(Animator a)
        {
            var rest = a.avatar != null ? a.avatar.humanDescription.skeleton.GroupBy(b => b.name).ToDictionary(g => g.Key, g => g.First().rotation)
                : new Dictionary<string, Quaternion>();
            var fingers = new[] { new List<(Transform, Quaternion)>(), new List<(Transform, Quaternion)>() };
            for (var b = HumanBodyBones.LeftThumbIntermediate; b <= HumanBodyBones.RightLittleDistal; b++)
                if (b != HumanBodyBones.RightThumbProximal && a.GetBoneTransform(b) is Transform t && rest.TryGetValue(t.name, out var r))
                    fingers[b < HumanBodyBones.RightThumbProximal ? 0 : 1].Add((t, r));
            return fingers;
        }

        /// <summary>
        /// One arm bent (two-bone, its elbow out to the box's side) so her wrist is at the box's side
        /// (`side` −1 left, 1 right; ours, composed: her carry motion is for a single, and a double is wider than her hands
        /// are apart, so her hands and forearms went into its sides): just outside the side, at its back edge, at the
        /// height her motion has it within the box; her hand keeps the turn her motion gives it, its fingers opened and laid
        /// along the side, her thumb too.
        /// </summary>
        void ToTheSide(Animator a, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones handBone, int side)
        {
            Transform upper = a.GetBoneTransform(upperBone), lower = a.GetBoneTransform(lowerBone), hand = a.GetBoneTransform(handBone);
            if (upper == null || lower == null || hand == null) return;
            var (centre, turnOfBox, half) = held;
            var across = turnOfBox * Vector3.right;
            bool left = side < 0;

            // her hand as it holds: her motion's turn with her fingers along the side, opened, her thumb laid along it too
            // (her motion curls them round a narrower box and her thumb points in across her palm: their tips went into it)
            if (a.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal) is Transform knuckle)
            {
                var fingers = knuckle.position - hand.position;
                var flat = Vector3.ProjectOnPlane(fingers, across);
                if (flat.sqrMagnitude > 1e-6f) hand.rotation = Quaternion.Slerp(hand.rotation, Quaternion.FromToRotation(fingers, flat) * hand.rotation, arms);
            }
            foreach (var (finger, rest) in openFingers[left ? 0 : 1]) finger.localRotation = Quaternion.Slerp(finger.localRotation, rest, arms);
            if (a.GetBoneTransform(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal) is Transform root
                && a.GetBoneTransform(left ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal) is Transform tip)
            {
                var thumb = tip.position - root.position;
                var flat = Vector3.ProjectOnPlane(thumb, across);
                if (flat.sqrMagnitude > 1e-6f) root.rotation = Quaternion.Slerp(root.rotation, Quaternion.FromToRotation(thumb, flat) * root.rotation, arms);
            }
            var shape = hand.rotation;
            // how far in past her wrist (towards the box) her hand reaches, so it stays outside the side
            float inward = 0;
            handParts[left ? 0 : 1] ??= hand.GetComponentsInChildren<Transform>();
            foreach (var t in handParts[left ? 0 : 1])
                inward = Mathf.Max(inward, -side * Vector3.Dot(t.position - hand.position, across));

            // the wrist in the box's frame (metres, its middle at 0): out from its side by her hand and a gap, at its back
            // edge, within its height
            var local = Quaternion.Inverse(turnOfBox) * (hand.position - centre);
            local.x = side * (half.x + inward + HandGap);
            local.z = -half.z + GripIn;
            local.y = Mathf.Clamp(local.y, -half.y + 0.03f, half.y - 0.03f);
            Vector3 s = upper.position, e = lower.position;
            float upperLength = (e - s).magnitude, lowerLength = (hand.position - e).magnitude;
            // out of her reach (bent over it as she sets it down, it's held further out): slid back along that side towards
            // her shoulder until she reaches it, so her hand stays outside it rather than falling short inside
            var onSide = centre + turnOfBox * local;
            float most = (upperLength + lowerLength) * 0.98f;
            if ((onSide - s).sqrMagnitude > most * most)
            {
                var foot = s + across * Vector3.Dot(onSide - s, across); // her shoulder's foot on that side's plane
                float off = Vector3.Distance(s, foot);
                if (off < most) onSide = foot + (onSide - foot).normalized * Mathf.Sqrt(most * most - off * off);
            }
            var target = Vector3.Lerp(hand.position, onSide, arms);

            var toTarget = target - s;
            float reach = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.001f, upperLength + lowerLength - 0.001f);
            var along = toTarget.normalized;
            // the elbow out to the box's side and a little down (her motion's elbows, in front of her, were inside a double's
            // width, so her forearms came through its back corners)
            var pole = Vector3.ProjectOnPlane(side * across - 0.5f * Vector3.up, along);
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.ProjectOnPlane(e - s, along);
            float a0 = (upperLength * upperLength - lowerLength * lowerLength + reach * reach) / (2 * reach);
            var elbow = s + along * a0 + pole.normalized * Mathf.Sqrt(Mathf.Max(0, upperLength * upperLength - a0 * a0));
            upper.rotation = Quaternion.FromToRotation(e - s, Vector3.Lerp(e, elbow, arms) - s) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;
            hand.rotation = shape;
        }

        /// <summary>The scene's light for a camera turned to `yaw` (degrees): the story's rotation, from that camera's side.</summary>
        public void TurnLight(float yaw)
        {
            if (sun != null) sun.transform.rotation = Quaternion.Euler(0, yaw, 0) * storyLight;
        }

        void OnAim()
        {
            boot.Player.Act(motions[HoldBox].a, motions[HoldBox].l);
            hud.Tip(TipCentre, "Set it down on the centre");
        }

        void OnPlace() => boot.Player.Act(motions[Put].a, motions[Put].l);

        void OnGraded()
        {
            var r = Round;
            var g = r.lastGrade.Value;
            int s = r.lastStack;
            string kind = carriedKind ?? Single;
            if (inHand != null) { Destroy(inHand); inHand = null; }
            CampusSound.Play(this, PutSound);
            bool kept = g == BoxRules.Grade.Perfect || g == BoxRules.Grade.Good;
            // where it lands: on the stack it was set down on, as far off its middle as the marker was
            // (a box set on the wrong stack lands there before it falls)
            var box = Instantiate(prefabs[kind], stackRoots[s], false);
            box.transform.localPosition = OnStack(s, kind, r.placedAt);
            box.transform.localScale = carried.pose.scale;
            if (!kept) box.transform.SetParent(transform, true);
            box.name = kind;
            if (kept) stacks[s].Add(box);
            else falling.Add(box);
            if (r.carried != carriedWas) { carriedWas = r.carried; CarryIn(s); }
            if (g == BoxRules.Grade.Perfect) hud.Judge("perfect", r.lastPoints);
            else if (g == BoxRules.Grade.Good) hud.Judge("good", r.lastPoints);
            else hud.Judge("miss", 0, g == BoxRules.Grade.WrongStack ? "Wrong stack" : g == BoxRules.Grade.Collapse ? "Stack toppled" : "Fell off");
        }

        /// <summary>A box that missed or toppled tips over the side and drops to the floor, then goes.</summary>
        void UpdateFalling()
        {
            for (int i = falling.Count - 1; i >= 0; i--)
            {
                var b = falling[i];
                if (b == null) { falling.RemoveAt(i); continue; }
                float floor = StandAt.y + sizes[b.name == Double ? Double : Single].bottom;
                var p = b.transform.position;
                if (p.y > floor + 0.01f)
                {
                    p.y = Mathf.Max(floor, p.y - 3f * Time.deltaTime);
                    b.transform.position = p + b.transform.right * 0.6f * Time.deltaTime;
                    b.transform.Rotate(0, 0, -160 * Time.deltaTime, Space.Self);
                }
                else
                {
                    falling.RemoveAt(i);
                    Destroy(b, 1.5f);
                }
            }
        }

        /// <summary>A stack full to the ceiling goes further into the room (composed): its boxes slide in together (CarryBy) and go.</summary>
        void CarryIn(int s)
        {
            var group = new GameObject($"Carried in ({s})").transform;
            group.SetParent(transform, false);
            group.position = StackAt[s];
            foreach (var b in stacks[s]) if (b != null) b.transform.SetParent(group, true);
            stacks[s].Clear();
            carrying.Add((group, s, 0));
        }

        void UpdateCarrying()
        {
            for (int i = carrying.Count - 1; i >= 0; i--)
            {
                var (g, s, t) = carrying[i];
                t += Time.deltaTime;
                if (g == null) { carrying.RemoveAt(i); continue; }
                g.position += CarryBy[s] / CarryTime * Time.deltaTime;
                if (t >= CarryTime) { Destroy(g.gameObject); carrying.RemoveAt(i); }
                else carrying[i] = (g, s, t);
            }
        }

        /// <summary>Each stack sways about its foot by its wobble: up to 4° at 100%.</summary>
        void UpdateWobble()
        {
            if (Round == null) return;
            for (int i = 0; i < 2; i++)
            {
                float a = Round.wobble[i] / 100 * 4 * Mathf.Sin(Time.time * 2 * Mathf.PI * 0.7f + i * 1.3f);
                stackRoots[i].localRotation = Quaternion.Euler(0, 0, a);
            }
        }

        void OnResult()
        {
            boot.Player.EndAct();
            if (inHand != null) { Destroy(inHand); inHand = null; }
            if (nextBox != null) nextBox.SetActive(false);
            marker.SetActive(false);
            var (best, newBest) = SaveBest(BestKey, Round.score);
            hud.ShowResult(Round, best, newBest);
            hud.Hint();
        }

        public override void Cleanup()
        {
            if (inHand != null) Destroy(inHand);
            inHand = null;
            if (boot.Player != null)
            {
                boot.Player.AfterPose -= OnPose;
                boot.Player.ClearAct();
            }
            RestoreCamera();
            hud?.Destroy();
            hud = null;
            Round = null; // (its Update stops: the scene goes over the next frames)
            foreach (var h in helpers) if (h != null) Destroy(h.gameObject);
            helpers.Clear();
        }

        void OnDestroy()
        {
            if (markerMaterial != null) Destroy(markerMaterial);
            hud?.Destroy();
        }
    }
}

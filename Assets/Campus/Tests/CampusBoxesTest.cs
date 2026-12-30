using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Boxes into Kaho's room (M10b): the dorm corridor's "Help Kaho move in" disc, Kaho's room built from 104-ep1-part17,
/// a round played through (a perfect box, one on the wrong stack, one off-centre, then perfect ones to the end), the
/// result, and back to the corridor. Records the PR's clip.
/// </summary>
public class CampusBoxesTest : CampusPlayModeTest
{
    CampusBootstrap boot;
    BoxParty game;
    bool recording = true;
    const string BestKey = "campus.boxes.best";
    int? bestWas;

    [TearDown]
    public void RestoreBest()
    {
        if (bestWas is int b) PlayerPrefs.SetInt(BestKey, b);
        else PlayerPrefs.DeleteKey(BestKey);
        PlayerPrefs.Save();
        BoxParty.FixedSeed = null;
    }



    /// <summary>
    /// One box: lift it, face a stack (its own unless told), and set it down when the marker will be within 0.04 of `at`
    /// on the frame that reads the press (the next one, 1/30 s on).
    /// </summary>
    IEnumerator Box(float at, int stack = -1, string front = null)
    {
        var r = game.Round;
        yield return Until(() => r.phase == BoxRound.Phase.Ready, 600, "the next box");
        int graded = r.graded;
        yield return null;
        Assert.AreEqual("[Space] Lift", game.Hud.HintText);
        yield return Press(KeyCode.Space);
        yield return Until(() => r.phase == BoxRound.Phase.Aiming, 600, "lifted");
        yield return null;
        Assert.AreEqual("[A] [D] Stack  [Space] Set down", game.Hud.HintText);
        Assert.IsNotNull(game.InHand, "the box in her hands");
        if (front != null)
        {
            for (int i = 0; i < 30; i++) yield return null; // (into the hold)
            Front(front);
        }
        if (stack < 0) stack = r.doubled ? 1 : 0;
        yield return Press(stack == 1 ? KeyCode.D : KeyCode.A);
        for (int i = 0; i < 300; i++)
        {
            if (Mathf.Abs(BoxRules.MarkerAt(r.aimClock + 1 / 30f, r.sweep) - at) < 0.04f) break;
            yield return null;
        }
        yield return Press(KeyCode.Space);
        Assert.AreEqual(BoxRound.Phase.Placing, r.phase);
        yield return Until(() => r.graded != graded, 600, "set down");
    }

    /// <summary>
    /// A picture of her from the front, holding the box: her face lit from the camera's side, as the scene's light is turned
    /// with the camera. The camera is put back in the same frame, so the clip doesn't see it.
    /// </summary>
    void Front(string name)
    {
        var cam = Camera.main.transform;
        var (pos, rot, fov) = (cam.position, cam.rotation, Camera.main.fieldOfView);
        boot.Follow.enabled = false;
        var me = boot.Player.transform;
        cam.position = me.position + me.forward * 1.5f + Vector3.up * 1.25f;
        cam.LookAt(me.position + Vector3.up * 1.05f);
        Camera.main.fieldOfView = 40;
        // (the light as LateUpdate turns it for this camera; it turns back on the next frame)
        game.TurnLight(cam.eulerAngles.y);
        Drawn(Camera.main, "unity_boxes_" + name, HudShots(boot));
        cam.SetPositionAndRotation(pos, rot);
        Camera.main.fieldOfView = fov;
        boot.Follow.enabled = true;
    }

    /// <summary>Her spine to her head, nearest the box in her hands over the round (m), and which (SampleTheBox).</summary>
    float nearestBox = float.MaxValue;
    string nearestBone;
    int boxFrames;
    /// <summary>Hands checked while she holds it, how many weren't at the box's sides, and the last that wasn't.</summary>
    int holdFrames, handOff;
    /// <summary>Her forearms and fingers, deepest into the box in her hands over the round (m; below 0 inside), and where.</summary>
    float nearestArm = float.MaxValue;
    int armInside;
    readonly System.Collections.Generic.Dictionary<BoxRound.Phase, int> insideBy = new System.Collections.Generic.Dictionary<BoxRound.Phase, int>();
    string nearestArmAt;
    /// <summary>A hand bone is her wrist: her fingers reach this far on (m), so a wrist just off the box's face still holds it.</summary>
    const float Reach = 0.06f;
    string handOffAt;

    /// <summary>
    /// Every frame a box is in her hands: how near her body comes to it (she held them through her chest before), and while
    /// she holds it, whether her hands are at its sides.
    /// </summary>
    void SampleTheBox()
    {
        if (game == null || boot == null || game.InHand == null) return;
        var box = game.InHand;
        var bounds = InBoxSpace(box);
        var a = boot.Player.Animator;
        boxFrames++;
        foreach (var hb in BoxParty.HoldClearOf)
            if (a.GetBoneTransform(hb) is Transform bone && Signed(box, bounds, bone.position) is float d && d < nearestBox)
                (nearestBox, nearestBone) = (d, hb.ToString());
        // her forearms and fingers outside it (they went into a double's sides before)
        foreach (var arm in Arms)
        {
            Vector3 e = a.GetBoneTransform(arm[0]).position, w = a.GetBoneTransform(arm[1]).position;
            for (int i = 1; i <= 4; i++) Arm(box, bounds, Vector3.Lerp(e, w, i / 4f), arm[0], i / 4f, e);
            for (int i = 2; i < arm.Length; i++)
                if (a.GetBoneTransform(arm[i]) is Transform finger) Arm(box, bounds, finger.position, arm[i], -1, e);
        }
        // while she holds it: her hands at its sides, within its depth and its height (not inside it, not off its faces)
        if (game.Round.phase == BoxRound.Phase.Aiming && game.Round.phaseTime > 0.6f)
            foreach (var hb in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            {
                var p = Vector3.Scale(box.transform.InverseTransformPoint(a.GetBoneTransform(hb).position) - bounds.center, box.transform.lossyScale);
                var half = Vector3.Scale(bounds.extents, box.transform.lossyScale);
                holdFrames++;
                float side = Mathf.Abs(p.x) - half.x;
                bool atSide = side > -0.05f && side < 0.06f && Mathf.Abs(p.z) < half.z + Reach && Mathf.Abs(p.y) < half.y;
                if (!atSide) { handOff++; handOffAt = $"{hb} at {p:F3} of a box ±{half:F3}"; }
            }
    }

    /// <summary>Each arm: its forearm (elbow, wrist), then the fingers checked: middle knuckle, middle and index tips, thumb tip.</summary>
    static readonly HumanBodyBones[][] Arms =
    {
        new[] { HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleDistal,
            HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftThumbDistal },
        new[] { HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightIndexDistal, HumanBodyBones.RightThumbDistal },
    };

    /// <summary>One point of her arm or hand against the box (`along` how far from elbow to wrist, or −1 for a finger).</summary>
    void Arm(GameObject box, Bounds bounds, Vector3 point, HumanBodyBones bone, float along, Vector3 elbow)
    {
        float d = Signed(box, bounds, point);
        if (d < 0) { armInside++; insideBy[game.Round.phase] = insideBy.TryGetValue(game.Round.phase, out var n) ? n + 1 : 1; }
        if (d >= nearestArm) return;
        nearestArm = d;
        var scale = box.transform.lossyScale;
        var wrist = boot.Player.Animator.GetBoneTransform(bone.ToString().StartsWith("Left") ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand).position;
        nearestArmAt = $"{bone}{(along >= 0 ? $" {along:F2} to the wrist" : "")} at {Vector3.Scale(box.transform.InverseTransformPoint(point) - bounds.center, scale):F3}, " +
            $"wrist {Vector3.Scale(box.transform.InverseTransformPoint(wrist) - bounds.center, scale):F3}, {game.Round.phase} {game.Round.phaseTime:F2} s, elbow " +
            $"{Vector3.Scale(box.transform.InverseTransformPoint(elbow) - bounds.center, scale):F3} of ±{Vector3.Scale(bounds.extents, scale):F3}";
    }

    /// <summary>The box's renderers together, in its own frame (before its scale).</summary>
    static Bounds InBoxSpace(GameObject box)
    {
        var root = box.transform;
        Bounds? all = null;
        foreach (var r in box.GetComponentsInChildren<Renderer>())
        {
            var lb = r.localBounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = root.InverseTransformPoint(r.transform.TransformPoint(corner));
                if (all is Bounds b) { b.Encapsulate(p); all = b; }
                else all = new Bounds(p, Vector3.zero);
            }
        }
        return all ?? new Bounds();
    }

    /// <summary>A point's signed distance to the box (its renderers together: InBoxSpace), in metres (below 0 inside).</summary>
    static float Signed(GameObject box, Bounds bounds, Vector3 point)
    {
        var s = box.transform.lossyScale;
        var p = box.transform.InverseTransformPoint(point) - bounds.center;
        var q = new Vector3((Mathf.Abs(p.x) - bounds.extents.x) * Mathf.Abs(s.x), (Mathf.Abs(p.y) - bounds.extents.y) * Mathf.Abs(s.y),
            (Mathf.Abs(p.z) - bounds.extents.z) * Mathf.Abs(s.z));
        return q.x <= 0 && q.y <= 0 && q.z <= 0 ? Mathf.Max(q.x, Mathf.Max(q.y, q.z)) : Vector3.Max(q, Vector3.zero).magnitude;
    }

    /// <summary>What a piece of furniture or a member takes up (not a shadow, flat on the floor).</summary>
    static Bounds TakesUp(Transform piece)
    {
        var rs = piece.GetComponentsInChildren<Renderer>().Where(r => r.bounds.size.y > 0.01f).ToList();
        var b = rs[0].bounds;
        foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
        return b;
    }

    void Picture(string name) => Drawn(Camera.main, "unity_boxes_" + name, HudShots(boot));

    [UnityTest, Timeout(1800000)]
    public IEnumerator PlayARound()
    {
        LogAssert.ignoreFailingMessages = true; // the game's bundles have missing scripts here
        Time.captureFramerate = 30;
        BoxParty.FixedSeed = 1225;
        bestWas = PlayerPrefs.HasKey(BestKey) ? PlayerPrefs.GetInt(BestKey) : (int?)null;
        PlayerPrefs.DeleteKey(BestKey);
        ForgetTips(BoxParty.TipCentre);
        new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        for (int i = 0; i < 27000 && boot.state == CampusBootstrap.State.Loading; i++) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state);

        // into the dorm corridor, then up to its "Help Kaho move in" disc and E
        yield return boot.GoTo(CampusHallway.Dorm);
        yield return Until(() => boot.LogicalPlace == CampusHallway.Dorm && !boot.Busy, 27000, "into the dorm corridor");
        var cam = Camera.main;
        var clip = ClipRecorder.Begin("boxes", cam, HudShots(boot), () => boot.Busy || !recording);
        var door = boot.Doors.FirstOrDefault(d => d.destination == BoxParty.PlaceId);
        Assert.IsNotNull(door, "a disc to the boxes in the dorm corridor");
        boot.Player.PlaceAt(door.outside, door.yaw + 180);
        boot.Follow.yaw = door.yaw + 180;
        for (int i = 0; i < 300 && boot.Destination != BoxParty.PlaceId; i++)
        {
            var to = door.at - boot.Player.transform.position;
            var stick = Quaternion.Euler(0, -boot.Follow.yaw, 0) * new Vector3(to.x, 0, to.z).normalized;
            CampusBootstrap.VirtualStick = new Vector2(stick.x, stick.z);
            CampusBootstrap.VirtualRun = false;
            yield return null;
        }
        CampusBootstrap.VirtualStick = Vector2.zero;
        for (int i = 0; i < 20; i++) yield return null; // (time to read the prompt in the clip)
        Assert.AreEqual(CampusBootstrap.Act.IntoRoom, boot.Here, "E by the boxes' disc");
        Assert.AreEqual("Help Kaho move in", boot.Prompt);
        Assert.IsTrue(boot.Interact());
        yield return Until(() => boot.Place == BoxParty.PlaceId && !boot.Busy, 27000, "at the boxes");
        game = boot.Boxes;
        Assert.IsNotNull(game);
        game.KeyDown = k => down.Contains(k);
        boot.gameObject.AddComponent<LateProbe>().Late = SampleTheBox;
        var hips = boot.Player.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
        Assert.Less(Vector2.Distance(new Vector2(hips.x, hips.z), new Vector2(boot.Player.transform.position.x, boot.Player.transform.position.z)), 0.3f, "her body over her");
        // she, the stacks and where a full one is carried to stand clear of her desk, chair and bed, and of Sayaka and Rurino
        // by the door (she stood in the desk before)
        var half = new Vector2(game.BoxSize(BoxParty.Double).x, game.BoxSize(BoxParty.Double).z) / 2; // (the larger kind)
        var me = boot.Player.transform.position;
        var others = new[] { "kahodesk", "kahochair", "bed" }
            .Select(n => (name: n, bounds: TakesUp(game.GetComponentsInChildren<Transform>().First(t => t.name == n))))
            .Concat(game.GetComponentsInChildren<CampusMember>().Select(m => (name: m.name, bounds: TakesUp(m.transform))));
        foreach (var (name, b) in others)
        {
            float clear = Vector2.Distance(new Vector2(me.x, me.z), new Vector2(Mathf.Clamp(me.x, b.min.x, b.max.x), Mathf.Clamp(me.z, b.min.z, b.max.z)));
            Assert.Greater(clear, 0.25f, $"she stands clear of {name}");
            foreach (var at in BoxParty.StackFeet.Concat(BoxParty.CarriedTo))
                Assert.IsFalse(at.x + half.x > b.min.x && at.x - half.x < b.max.x && at.z + half.y > b.min.z && at.z - half.y < b.max.z,
                    $"a stack at {at} stands clear of {name}");
        }
        yield return null;
        Picture("start");

        // a perfect box
        bool firstDouble = game.Round.doubled;
        yield return Box(0);
        Assert.AreEqual(BoxRules.Grade.Perfect, game.Round.lastGrade);
        Assert.AreEqual(1, game.Stack(firstDouble ? 1 : 0).Count, "on its stack");
        // one on the wrong stack
        int wrong = game.Round.doubled ? 0 : 1;
        // (the second box is a single, low enough to show her face over it)
        yield return Box(0, wrong, front: "front");
        Assert.AreEqual(BoxRules.Grade.WrongStack, game.Round.lastGrade);
        Assert.AreEqual("MISS / Wrong stack", game.Hud.FlashText);
        Assert.AreEqual(BoxRules.Lives - 1, game.Round.lives);
        // one off-centre
        yield return Box(0.3f);
        Assert.AreEqual(BoxRules.Grade.Good, game.Round.lastGrade);
        for (int i = 0; i < 45; i++) yield return null;
        Picture("stacks");
        // perfect ones to the end, left out of the clip but for the last
        recording = false;
        while (game.Round.phase != BoxRound.Phase.Result)
        {
            if (game.Round.boxIndex == BoxRules.Boxes - 1) recording = true;
            yield return Box(0);
            Assert.AreEqual(BoxRules.Grade.Perfect, game.Round.lastGrade);
        }
        recording = true;
        Assert.AreEqual(BoxRules.Boxes - 1, game.Round.placed);
        Assert.GreaterOrEqual(game.Round.carried, 1, "a stack carried in");
        Assert.AreEqual(BoxRules.Lives - 1, game.Round.lives);
        Assert.IsFalse(game.Round.cleared, "one box fell");
        Assert.AreEqual(game.Round.score, PlayerPrefs.GetInt(BestKey));
        for (int i = 0; i < 75; i++) yield return null;
        StringAssert.Contains($"PERFECT {game.Round.perfects}  GOOD 1  MISS 1", game.Hud.ResultText);
        Picture("result");
        Debug.Log($"CAMPUS boxes: her body came within {nearestBox:F3} m of the box in her hands ({nearestBone}, over {boxFrames} frames)");
        Assert.Greater(boxFrames, 0, "a box in her hands");
        Assert.Greater(nearestBox, 0.1f, $"the box in her hands stays clear of her {nearestBone}");
        Debug.Log($"CAMPUS boxes: her hands off the box's sides in {handOff} of {holdFrames} checks{(handOffAt != null ? $" (last: {handOffAt})" : "")}");
        Assert.Greater(holdFrames, 0, "her hands checked while she held a box");
        Assert.AreEqual(0, handOff, $"her hands at the box's sides ({handOffAt})");
        Debug.Log($"CAMPUS boxes: her forearms and fingers came within {nearestArm:F3} m of the box ({nearestArmAt}); {armInside} points inside over the round ({string.Join(", ", insideBy.Select(kv => $"{kv.Key} {kv.Value}"))})");
        Assert.Greater(nearestArm, 0f, $"her forearms and fingers outside the box ({nearestArmAt})");
        Debug.Log($"CAMPUS boxes: {game.Round.score} points, rank {BoxRules.Rank(game.Round.score)}, stacks {game.Round.height[0]} and {game.Round.height[1]}, {game.Round.carried} carried in");

        // Esc: back to the corridor, by the disc
        yield return Press(KeyCode.Escape);
        yield return Until(() => boot.LogicalPlace == CampusHallway.Dorm && !boot.Busy, 27000, "back in the corridor");
        Assert.IsNull(boot.Game);
        Assert.IsFalse(boot.Player.held);
        door = boot.Doors.FirstOrDefault(d => d.destination == BoxParty.PlaceId);
        Assert.Less(Vector3.Distance(boot.Player.transform.position, door.outside), 0.5f, "back by the boxes' disc");
        for (int i = 0; i < 30; i++) yield return null;
        clip.End();
    }
}

/// <summary>Calls back each frame after the members' LateUpdate (their pose, and what AfterPose moves on it), as it's drawn.</summary>
[DefaultExecutionOrder(10000)]
public class LateProbe : MonoBehaviour
{
    public System.Action Late;
    void LateUpdate() => Late?.Invoke();
}

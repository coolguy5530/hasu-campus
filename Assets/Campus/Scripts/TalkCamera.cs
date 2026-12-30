using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HasuCampus
{
    /// <summary>
    /// A talk with you seen through the story's own cameras (M13, #15; docs/campus-roadmap.md): the follow camera blends
    /// into each line's story camera, its cuts, pans and depth of field, and back to the follow camera after.
    ///
    /// The game (hasu-web-reader's docs/story-reader.md): StoryModelSpace holds the story camera (vertical FOV 10°), the
    /// cast and the sets in one frame; [カメラ移動] tweens the camera's localPosition (DOLocalMove), [カメラ回転] its
    /// localEulerAngles, [カメラズーム] its FOV, each Linear where the command's easing is 1 and OutQuad else, a cut with no
    /// time, and a move still running at a line's message is sought into (CameraMoveCommand.ReStart). Its depth of field
    /// is URP's Bokeh DepthOfField (DepthOfFieldStartCommand's volume: 5 blades, curvature 1), the URP this project pins.
    ///
    /// So one rigid transform per talk takes the story's frame onto the campus: her story feet onto where she stands,
    /// turned about y. Which turn (composed: rows in docs/data-not-from-the-dump.md, the user's pick 2026-12-28): the one
    /// that keeps you on the side you came from (the story's line from her to you along the campus's), unless a line's
    /// camera wouldn't see the two of you (a collider between it and a framed head, or one within its near clip; or what
    /// the colliders leave out that's drawn, the light strings and leaves: CampusOccluders) or your story place isn't
    /// floor beside her; then the nearest of 15° steps that clears every line. She stays where she is;
    /// you step to your story place during the blend in, or where the story doesn't show you, to a spot beside her outside
    /// every shot. Where she's never shown, the talk is placed on you; where neither of you is, the walk's own talk view
    /// plays (CampusBootstrap.TalkView). Positions stay where the talk's first line (each one's first showing) puts them;
    /// turns between and during lines ([キャラ向き変更]) play in place. A camera still blocked (other walkers, colliders the
    /// turn missed) is pulled in front of what's in the way along its line to her head, its FOV widened to keep her size.
    /// The blends: 1 s, smoothstep, swinging round the two of you (Arc: a straight line from behind you to a shot in front
    /// would pass through you), the rotation slerped and the FOV even in tan(FOV/2), the depth of field fading with them.
    ///
    /// The members' own chats (CampusLiving's, #127) the same way when you ask (#164, Watch: the user's pick 2026-12-29,
    /// composed: rows in docs/data-not-from-the-dump.md): Q or a click on the overheard chip, from the line the chat is on.
    /// The one of the two nearer you holds her place (as she does in a talk with you) and the other steps to her story
    /// place; the lines follow the chat's own clock (the reader's auto mode, CampusLiving.LineSeconds), not Next. You aren't
    /// in its story, so the turn is also the nearest that keeps you out of every shot; where none does, you step to the
    /// nearest spot outside them all. Moving blends back at once, where you are; Q again, or the chat's end, blends back
    /// with you stepping back to where you stood.
    /// </summary>
    [DefaultExecutionOrder(100)] // after FollowCamera's LateUpdate: the blend back starts from where it puts the camera
    public class TalkCamera : MonoBehaviour
    {
        public const float BlendSec = 1f;
        public const float TurnStep = 15f;
        /// <summary>A member's head and chest above her feet, for what a shot must see (and the story camera's near clip).</summary>
        public const float Head = 1.42f, Chest = 1.12f, Near = 0.3f;
        /// <summary>The ball round a head that must be clear of what's drawn but not collided with (CampusOccluders.Before), m.</summary>
        public const float FaceRadius = 0.12f;
        /// <summary>How far from her you may stand off-shot where the story doesn't show you (the story's median, m).</summary>
        public const float BesideM = 1.1f;
        /// <summary>How far you step aside at most, watching a chat, to be out of every shot (m).</summary>
        public const float AsideM = 4f;

        public CampusBootstrap boot;

        CampusTalks.Talk talk;
        CampusMember her, you;
        int herCid, youCid;
        /// <summary>The transform: story space to the campus's (turned by Turn degrees about y, storyAnchor onto campusAnchor).</summary>
        Vector3 storyAnchor, campusAnchor;
        /// <summary>Each one's story pose (held for the talk) and her yaw on the campus now (by the line or a turn).</summary>
        readonly Dictionary<int, (Vector3 at, float yaw)> stage = new Dictionary<int, (Vector3, float)>();

        /// <summary>The story camera on the line's clock, in story space.</summary>
        readonly Story story = new Story();

        // the blends
        enum Phase { Off, In, Playing, Out }
        Phase phase;
        float blend;
        Vector3 fromPos, youFrom, youTo;
        Quaternion fromRot;
        float fromFov, followFov;
        bool moveYou;

        // a chat watched (#164): its key (the lower id's slot), its exchange and the line the camera has; and you, who
        // watch it: where you stood, where you step aside to, whether you step back at the end
        CampusTalks.Talk chatTalk;
        int chatFrom, chatLine;
        CampusMember watcher;
        /// <summary>Where you stood before watching (kept through a watch begun while stepping back), where you step aside from and to.</summary>
        Vector3 watcherHome, watcherFrom, watcherTo;
        bool moveWatcher, stepBack, watcherSeen;

        /// <summary>What the blends swing round: between your heads; and the depth of field's weight at Bye.</summary>
        Vector3 pivot;
        float dofFrom;
        Volume volume;
        DepthOfField dof;
        LayerMask savedVolumeMask;
        bool ownsPost, savedPost, windowLayerWasDrawn;
        /// <summary>The talk's volume's layer: the camera reads volumes from it alone while the depth of field is up (HikariView has 28–31).</summary>
        public const int VolumeLayer = 27;
        Camera windowCam;

        /// <summary>Whether the story's camera has the view (blending in, playing, or blending out).</summary>
        public bool Active => phase != Phase.Off;
        /// <summary>Whether it holds where the two of you stand and face (from the start until Bye).</summary>
        public bool Holds => phase == Phase.In || phase == Phase.Playing;
        /// <summary>The talk's turn (degrees about y), and whether the first choice (you on your side) was blocked.</summary>
        public float Turn { get; private set; }
        public bool Turned { get; private set; }
        /// <summary>Lines whose shot sees the two of you at the chosen turn, of all (for checks and the log).</summary>
        public int ClearLines { get; private set; }
        public int Lines => talk?.lines.Count ?? 0;
        /// <summary>The depth of field's weight now (0 off), and whether the camera was pulled in this frame.</summary>
        public float DofWeight => volume != null && volume.enabled ? volume.weight : 0;
        public bool PulledIn { get; private set; }
        /// <summary>Where the talk puts you (campus space), or null where you stay.</summary>
        public Vector3? YouAt => moveYou ? youTo : (Vector3?)null;

        /// <summary>The chat watched (its lower id's slot, CampusLiving's key), from the start until it blends back; else null.</summary>
        public CampusBootstrap.Slot Chat { get; private set; }
        public bool Watching => Chat != null && Holds;
        /// <summary>Watching: the one of the two who holds her place, and where you step aside to (null where you stay).</summary>
        public CampusMember Holder => Chat != null ? her : null;
        public Vector3? WatcherAt => moveWatcher ? watcherTo : (Vector3?)null;

        /// <summary>The story camera now (story space, on the line's clock).</summary>
        public Story StoryCamera => story;

        void Awake() => story.onTurn = Face;

        // ------------------------------------------------------------------ the transform

        /// <summary>A story point on the campus: turned about the anchor by `turn` degrees, the anchor onto `campus`.</summary>
        public static Vector3 ToCampus(Vector3 story, Vector3 storyAnchor, Vector3 campus, float turn) =>
            campus + Quaternion.Euler(0, turn, 0) * (story - storyAnchor);

        /// <summary>
        /// The turn that points the story's line from her to you (or, without you, her facing) where you came from: `toYou`
        /// is the campus direction from her to you (degrees about y, 0 = +z).
        /// </summary>
        public static float TurnTowardYou(Vector3 storyHer, float storyHerYaw, Vector3? storyYou, float toYou)
        {
            if (storyYou is Vector3 y && Flat(y - storyHer).sqrMagnitude > 1e-4f)
            {
                var d = y - storyHer;
                return Mathf.Repeat(toYou - Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360);
            }
            return Mathf.Repeat(toYou - storyHerYaw, 360);
        }

        /// <summary>The turns to try, nearest first: the first choice, then ±15°, ±30° … round to 180°.</summary>
        public static IEnumerable<float> TurnsFrom(float first)
        {
            yield return first;
            for (int k = 1; k * TurnStep <= 180; k++)
            {
                yield return Mathf.Repeat(first + k * TurnStep, 360);
                if (k * TurnStep < 180) yield return Mathf.Repeat(first - k * TurnStep, 360);
            }
        }

        /// <summary>DOTween's eases as the game picks them: Linear where the command's easing is 1, else OutQuad.</summary>
        public static float Ease(float k, bool linear) => linear ? k : 1 - (1 - k) * (1 - k);

        /// <summary>The blends' ease.</summary>
        public static float Smooth(float k) => k * k * (3 - 2 * k);

        /// <summary>
        /// A point k of the way from a to b round a pivot (the blends' path: the two of you between the follow camera
        /// behind you and a story camera in front, a straight line would pass through you): the bearing turned the short
        /// way, the flat distance and the height eased.
        /// </summary>
        public static Vector3 Arc(Vector3 a, Vector3 b, Vector3 pivot, float k)
        {
            Vector3 fa = Flat(a - pivot), fb = Flat(b - pivot);
            float ya = YawOf(fa), yb = YawOf(fb);
            float yaw = ya + Mathf.DeltaAngle(ya, yb) * k;
            float r = Mathf.Lerp(fa.magnitude, fb.magnitude, k);
            return pivot + Quaternion.Euler(0, yaw, 0) * Vector3.forward * r + Vector3.up * Mathf.Lerp(a.y - pivot.y, b.y - pivot.y, k);
        }

        /// <summary>A FOV between two, even in tan(FOV/2) (the picture's size), k of the way.</summary>
        public static float FovBetween(float a, float b, float k) =>
            2 * Mathf.Atan(Mathf.Lerp(Mathf.Tan(a * 0.5f * Mathf.Deg2Rad), Mathf.Tan(b * 0.5f * Mathf.Deg2Rad), k)) * Mathf.Rad2Deg;

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        static float YawOf(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;

        /// <summary>Whether a point is in a camera's picture (at aspect, a little margin).</summary>
        public static bool InFrame(Vector3 camPos, Quaternion camRot, float fov, float aspect, Vector3 p)
        {
            var d = Quaternion.Inverse(camRot) * (p - camPos);
            if (d.z < Near) return false;
            float t = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.05f;
            return Mathf.Abs(d.y) / d.z <= t && Mathf.Abs(d.x) / d.z <= t * aspect;
        }

        // ------------------------------------------------------------------ starting and ending

        /// <summary>
        /// A talk starts (before its first line is shown): placed on the campus, the follow camera's blend in begun. False
        /// where it can't be (no shots, or neither of you shown in the story): the walk's talk view plays.
        /// </summary>
        public bool Begin(CampusBootstrap.Slot slot, CampusTalks.Talk t)
        {
            if (Holds) End();
            // (a talk, whether or not the story's cameras take it, stops you stepping back from a chat you watched)
            stepBack = false;
            if (slot?.member == null || boot.Player == null) return false;
            return Place(slot.member, slot.data.cid, boot.Player, boot.PlayerCid, t, null);
        }

        /// <summary>Where the story first shows each of two in a talk (each one's first pose in its lines' shots), by character id: one never shown is left out.</summary>
        public static Dictionary<int, (Vector3 at, float yaw)> FirstPoses(CampusTalks.Talk t, int cidA, int cidB)
        {
            var first = new Dictionary<int, (Vector3 at, float yaw)>();
            foreach (var l in t.lines)
            {
                if (l.shot == null) continue;
                foreach (var p in l.shot.poses)
                    if ((p.Key == cidA || p.Key == cidB) && !first.ContainsKey(p.Key)) first[p.Key] = p.Value;
            }
            return first;
        }

        /// <summary>Whether a chat (its lower id's slot) can be watched from the line it's on: begun (the two closed to their story's gap), every line left with its shot, showing one of the two.</summary>
        public static bool CanWatch(CampusBootstrap.Slot a)
        {
            var b = a?.chatPartner;
            var t = a?.chatTalk;
            if (a?.member == null || b?.member == null || t == null || a.chatWalker != null || a.chatLineIndex < 0 || a.chatLineIndex >= t.lines.Count) return false;
            // (asked each frame the chip shows: no allocations)
            bool shown = false;
            for (int i = a.chatLineIndex; i < t.lines.Count; i++)
            {
                var s = t.lines[i].shot;
                if (s == null) return false;
                shown |= s.poses.ContainsKey(a.data.cid) || s.poses.ContainsKey(b.data.cid);
            }
            return shown;
        }

        /// <summary>
        /// A chat watched through the story's cameras from the line it's on (#164): the one nearer you holds her place and
        /// the other steps to her story place, you out of every shot. False where it can't be (CanWatch).
        /// </summary>
        public bool Watch(CampusBootstrap.Slot a)
        {
            if (Holds || boot.Player == null || a == null || !CanWatch(a)) return false;
            var b = a.chatPartner;
            var youNow = boot.Player.transform.position;
            var (hold, other) = Flat(a.member.transform.position - youNow).magnitude <= Flat(b.member.transform.position - youNow).magnitude ? (a, b) : (b, a);
            var rest = new CampusTalks.Talk { part = a.chatTalk.part, line = a.chatTalk.line, at = a.chatTalk.at, lines = a.chatTalk.lines.Skip(a.chatLineIndex).ToList() };
            // (watching again while stepping back from the last: where you stood before that one)
            var home = phase == Phase.Out && stepBack && watcher == boot.Player ? watcherHome : youNow;
            (chatTalk, chatFrom, chatLine, Chat) = (a.chatTalk, a.chatLineIndex, a.chatLineIndex, a);
            // (partway through the line, the story camera picks it up where the chat's clock is: LateUpdate)
            if (Place(hold.member, hold.data.cid, other.member, other.data.cid, rest, boot.Player))
            {
                watcherHome = home;
                return true;
            }
            (chatTalk, Chat) = (null, null);
            return false;
        }

        /// <summary>
        /// A talk placed on the campus, `holds` holding her place and `steps` (you, or the chat's other member) to step to her
        /// story place; `watching` (you, watching a chat) out of every shot. The follow camera's blend in begun.
        /// </summary>
        bool Place(CampusMember holds, int holdsCid, CampusMember steps, int stepsCid, CampusTalks.Talk t, CampusMember watching)
        {
            if (t.lines.Count == 0 || t.lines.Any(l => l.shot == null)) return false;
            herCid = holdsCid;
            youCid = stepsCid;
            var first = FirstPoses(t, herCid, youCid);
            bool onHer = first.ContainsKey(herCid);
            if (!onHer && !first.ContainsKey(youCid)) return false;

            talk = t;
            her = holds;
            you = steps;
            watcher = watching;
            moveWatcher = stepBack = watcherSeen = false;
            stage.Clear();
            foreach (var p in first) stage[p.Key] = p.Value;
            var herAt = her.transform.position;
            var youNow = you.transform.position;
            if (onHer)
            {
                storyAnchor = stage[herCid].at;
                campusAnchor = herAt;
                Vector3? storyYou = stage.TryGetValue(youCid, out var y) ? y.at : (Vector3?)null;
                Turn = TurnTowardYou(storyAnchor, stage[herCid].yaw, storyYou, YawOf(Flat(youNow - herAt)));
            }
            else
            {
                // (she's never shown: the talk on you, facing her)
                storyAnchor = stage[youCid].at;
                campusAnchor = youNow;
                Turn = Mathf.Repeat(YawOf(Flat(herAt - youNow)) - stage[youCid].yaw, 360);
            }
            Choose();
            PlaceYou(onHer);
            if (watcher != null) PlaceWatcher();

            // the blend in, from where the follow camera is
            var cam = Camera.main;
            fromPos = cam.transform.position;
            fromRot = cam.transform.rotation;
            fromFov = phase == Phase.Out ? cam.fieldOfView : followFov = cam.fieldOfView;
            youFrom = youNow;
            blend = 0;
            phase = Phase.In;
            boot.Follow.enabled = false;
            Cut(t.lines[0].shot);
            // (a chat's lines follow its own clock: LateUpdate)
            if (watcher == null) boot.Hud.LineShown += OnLine;
            Debug.Log(watcher == null
                ? $"[campus] the talk through the story's cameras: turn {Turn:F0}°{(Turned ? " (turned: you on your side was blocked)" : "")}, " +
                  $"{ClearLines} of {t.lines.Count} lines see you both{(moveYou ? $", you {Vector3.Distance(youNow, youTo):F2} m to your place" : "")}"
                : $"[campus] watching {her.name} and {you.name}'s chat through the story's cameras from its line {chatFrom + 1}: turn {Turn:F0}°" +
                  $"{(Turned ? " (turned)" : "")}, {ClearLines} of {t.lines.Count} lines see them both, {her.name} holds her place" +
                  $"{(moveYou ? $", {you.name} {Vector3.Distance(youNow, youTo):F2} m to her story place" : "")}" +
                  $"{(moveWatcher ? $", you {Vector3.Distance(watcherFrom, watcherTo):F2} m aside out of every shot" : watcherSeen ? ", you in a shot or in their way (nowhere clear within reach)" : ", you out of every shot")}");
            return true;
        }

        /// <summary>
        /// Bye: the blend back to the follow camera behind you, facing her (watching a chat, facing the two of them; with
        /// `stepBack`, you back to where you stood, unless you walk off).
        /// </summary>
        public void End(bool stepBack = true)
        {
            if (!Holds) return;
            boot.Hud.LineShown -= OnLine;
            var cam = Camera.main;
            fromPos = cam.transform.position;
            fromRot = cam.transform.rotation;
            fromFov = cam.fieldOfView;
            pivot = Pivot();
            // (the depth of field fades from where it is: none where the talk ended without one)
            dofFrom = DofWeight;
            if (moveYou && phase == Phase.In) Put(you, youTo, you.transform.eulerAngles.y);
            if (watcher != null)
            {
                watcherTo = watcher.transform.position;
                this.stepBack = stepBack && Flat(watcherHome - watcherTo).magnitude > 0.01f;
                var from = this.stepBack ? watcherHome : watcherTo;
                boot.Follow.yaw = YawOf(Flat((her.transform.position + you.transform.position) / 2 - from));
            }
            else boot.Follow.yaw = YawOf(Flat(her.transform.position - you.transform.position));
            boot.Follow.enabled = true;
            blend = 0;
            phase = Phase.Out;
            talk = null;
            (Chat, chatTalk) = (null, null);
        }

        /// <summary>
        /// The turn: you on your side, else the nearest that clears every line (else the one that clears most). Watching a
        /// chat, the nearest that clears every line and keeps you out of every shot, else the nearest that clears every line.
        /// </summary>
        void Choose()
        {
            float firstTurn = Turn;
            (float turn, int clear, bool ok) best = (firstTurn, -1, false);
            float? clears = null;
            foreach (var turn in TurnsFrom(firstTurn))
            {
                int clear = talk.lines.Count(l => Sees(l.shot, turn));
                bool ok = YourPlaceOk(turn);
                if (clear == talk.lines.Count && ok)
                {
                    if (clears == null) clears = turn;
                    if (watcher == null || !SeenAt(watcher.transform.position, turn))
                    {
                        clears = turn;
                        break;
                    }
                }
                else if (clear + (ok ? 0.5f : 0) > best.clear + (best.ok ? 0.5f : 0)) best = (turn, clear, ok);
            }
            if (clears is float c) best = (c, talk.lines.Count, true);
            Turn = best.turn;
            Turned = !Mathf.Approximately(Turn, firstTurn);
            ClearLines = best.clear;
        }

        /// <summary>Whether a line's camera at `turn` sees every framed one of you (and isn't in a wall), and where it moves.</summary>
        bool Sees(CampusTalks.Shot s, float turn)
        {
            var rot = Quaternion.Euler(0, turn, 0) * Quaternion.Euler(s.rotation);
            var cams = new List<Vector3> { ToCampus(s.position, storyAnchor, campusAnchor, turn) };
            cams.AddRange(s.events.Where(e => e.kind == 'm').Select(e => ToCampus(e.to, storyAnchor, campusAnchor, turn)));
            if (Physics.OverlapSphere(cams[0], Near, boot.Follow.castMask, QueryTriggerInteraction.Ignore).Any(c => !IsCast(c))
                || CampusOccluders.Near(cams[0], Near)) return false;
            foreach (var p in stage)
            {
                var feet = ToCampus(p.Value.at, storyAnchor, campusAnchor, turn);
                var head = feet + Vector3.up * Head;
                // (one the story doesn't show on the line needn't be seen)
                if (!s.poses.ContainsKey(p.Key)) continue;
                if (!InFrame(cams[0], rot, s.fov, Aspect, head) && !InFrame(cams[0], rot, s.fov, Aspect, feet + Vector3.up * Chest)) continue;
                if (cams.Any(c => Blocked(c, head) || CampusOccluders.Before(head, c, FaceRadius) != null)) return false;
            }
            return true;
        }

        static float Aspect => Camera.main != null ? Camera.main.aspect : 16f / 9;

        /// <summary>Your story place at `turn`: floor within 0.6 m of hers, nothing between you (where the story shows you).</summary>
        bool YourPlaceOk(float turn)
        {
            if (!stage.ContainsKey(herCid) || !stage.TryGetValue(youCid, out var y)) return true;
            var at = ToCampus(y.at, storyAnchor, campusAnchor, turn);
            return Floor(at) is Vector3 f && !Blocked(campusAnchor + Vector3.up * Chest, f + Vector3.up * Chest, WalkMask);
        }

        Vector3? Floor(Vector3 at)
        {
            var hits = Physics.RaycastAll(at + Vector3.up * 0.6f, Vector3.down, 1.2f, WalkMask, QueryTriggerInteraction.Ignore);
            var floor = hits.Where(h => !IsCast(h.collider)).OrderBy(h => h.distance).Select(h => (Vector3?)h.point).FirstOrDefault();
            return floor;
        }

        /// <summary>Where you stand for the talk: your story place, or (the story doesn't show you) beside her outside every shot.</summary>
        void PlaceYou(bool onHer)
        {
            moveYou = false;
            if (!onHer) return;
            if (stage.TryGetValue(youCid, out var y))
            {
                var at = ToCampus(y.at, storyAnchor, campusAnchor, Turn);
                if (Floor(at) is Vector3 f) (moveYou, youTo) = (true, f);
                return;
            }
            // off every shot: of the spots BesideM from her that are floor with nothing between, the nearest to you
            var youNow = you.transform.position;
            Vector3? best = null;
            for (float a = 0; a < 360; a += TurnStep)
            {
                var at = campusAnchor + Quaternion.Euler(0, a, 0) * Vector3.forward * BesideM;
                if (!(Floor(at) is Vector3 f) || Blocked(campusAnchor + Vector3.up * Chest, f + Vector3.up * Chest, WalkMask)) continue;
                if (!SeenAt(f, Turn) && (best == null || Vector3.Distance(f, youNow) < Vector3.Distance(best.Value, youNow))) best = f;
            }
            if (best is Vector3 b) (moveYou, youTo) = (true, b);
        }

        /// <summary>
        /// Where you stand to watch a chat: where you are where no shot shows you and you're clear of the two of them,
        /// else the nearest spot (in rings of 0.5 m out to AsideM) that's floor you can walk to, outside every shot, clear
        /// of them and with neither on the way there; of a ring's, the one farthest from them. Where there's none, you stay.
        /// </summary>
        void PlaceWatcher()
        {
            var at = watcherFrom = watcher.transform.position;
            // (she holds her place; the other at her story place)
            var pair = new[] { her.transform.position, moveYou ? youTo : you.transform.position };
            float clear = BesideM / 2;
            watcherSeen = SeenAt(at, Turn) || pair.Any(p => Flat(p - at).magnitude < clear);
            if (!watcherSeen) return;
            var mid = (pair[0] + pair[1]) / 2;
            for (float r = 0.5f; r <= AsideM + 1e-3f; r += 0.5f)
            {
                Vector3? best = null;
                for (float a = 0; a < 360; a += TurnStep)
                {
                    var c = at + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    if (!(Floor(c) is Vector3 f) || Blocked(at + Vector3.up * Chest, f + Vector3.up * Chest, WalkMask)
                        || pair.Any(p => FlatToSegment(p, at, f) < clear) || SeenAt(f, Turn)) continue;
                    if (best == null || Flat(f - mid).magnitude > Flat(best.Value - mid).magnitude) best = f;
                }
                if (best is Vector3 b)
                {
                    (moveWatcher, watcherTo, watcherSeen) = (true, b, false);
                    return;
                }
            }
        }

        /// <summary>How far p is from the segment a–b, on the flat.</summary>
        static float FlatToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = Flat(b - a), ap = Flat(p - a);
            float k = ab.sqrMagnitude < 1e-6f ? 0 : Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude);
            return (ap - ab * k).magnitude;
        }

        /// <summary>
        /// Whether one standing at `feet` shows in a line's shot at `turn`: her head or chest in its picture (where it
        /// starts and where its moves take it, turned as it starts and as its turns leave it, at its widest zoom) with
        /// nothing between, or she stands where it is.
        /// </summary>
        bool SeenAt(Vector3 feet, float turn)
        {
            var spin = Quaternion.Euler(0, turn, 0);
            var points = new[] { feet + Vector3.up * Head, feet + Vector3.up * Chest };
            foreach (var l in talk.lines)
            {
                var s = l.shot;
                float fov = s.events.Where(e => e.kind == 'z').Select(e => e.value).Append(s.fov).Max();
                var rot = spin * Quaternion.Euler(s.rotation);
                var turned = s.events.LastOrDefault(e => e.kind == 'r');
                var rots = turned != null ? new[] { rot, spin * Quaternion.Euler(turned.to) } : new[] { rot };
                var cams = s.events.Where(e => e.kind == 'm').Select(e => ToCampus(e.to, storyAnchor, campusAnchor, turn))
                    .Prepend(ToCampus(s.position, storyAnchor, campusAnchor, turn));
                foreach (var c in cams)
                {
                    if (Flat(c - feet).magnitude < 2 * Near) return true;
                    if (rots.Any(r => points.Any(p => InFrame(c, r, fov, Aspect, p) && !Blocked(c, p)))) return true;
                }
            }
            return false;
        }

        /// <summary>Whether a collider (not one of the cast) stands between a and b: by default what the camera meets (the follow camera's mask: in a room, its camera collider).</summary>
        bool Blocked(Vector3 a, Vector3 b, int? mask = null)
        {
            var d = b - a;
            return Physics.RaycastAll(a, d.normalized, d.magnitude, mask ?? boot.Follow.castMask, QueryTriggerInteraction.Ignore).Any(h => !IsCast(h.collider));
        }

        /// <summary>What she walks on and into (every layer but the rooms' camera collider, which has only the walls' backs).</summary>
        static int WalkMask => ~(1 << CampusColliders.CameraLayer);

        /// <summary>The first thing in the way from a head to the camera (another walker or, over her face, an occluder too, but not the two of you): its distance from the head, or null.</summary>
        float? FirstHit(Vector3 head, Vector3 cam)
        {
            var d = cam - head;
            var hits = Physics.RaycastAll(head, d.normalized, d.magnitude, boot.Follow.castMask, QueryTriggerInteraction.Ignore).Where(h => !IsPair(h.collider)).ToList();
            float? first = hits.Count == 0 ? (float?)null : hits.Min(h => h.distance);
            // (an occluder too near her face to come in front of is left: pulled to Near, the shot would be lost and it'd still be there)
            return CampusOccluders.Before(head, cam, FaceRadius) is float o && o - PullShort >= PullNear && (first == null || o < first) ? o : first;
        }

        static bool IsCast(Collider c) => c is CharacterController || c.GetComponentInParent<CampusMember>() != null;

        bool IsPair(Collider c) => c.GetComponentInParent<CampusMember>() is CampusMember m && (m == her || m == you);

        // ------------------------------------------------------------------ the lines

        void OnLine(int index)
        {
            if (talk == null || index < 0 || index >= talk.lines.Count) return;
            Cut(talk.lines[index].shot);
        }

        /// <summary>The watched chat's line (CampusLiving's): a new one cuts to its shot; false, blending back, once the chat's over.</summary>
        bool FollowChat()
        {
            if (Chat.agentState != CampusLiving.AgentState.Chatting || Chat.chatTalk != chatTalk)
            {
                End();
                return false;
            }
            if (Chat.chatLineIndex != chatLine)
            {
                chatLine = Chat.chatLineIndex;
                OnLine(chatLine - chatFrom);
            }
            return true;
        }

        /// <summary>A line's shot from its start: the camera, the faces' yaws and the depth of field as its message appears.</summary>
        void Cut(CampusTalks.Shot s)
        {
            story.Cut(s);
            foreach (var p in s.poses) Face(p.Key, p.Value.yaw);
            story.Advance(0);
        }

        /// <summary>One of you facing a story yaw: turning during the blend in, at once after (as the reader's キャラ向き変更).</summary>
        void Face(int cid, float storyYaw)
        {
            if (!stage.TryGetValue(cid, out var s)) return;
            stage[cid] = (s.at, storyYaw);
            var m = cid == herCid ? her : cid == youCid ? you : null;
            if (m == null || m.Seated) return;
            float yaw = storyYaw + Turn;
            if (phase == Phase.Playing) Put(m, m.transform.position, yaw);
            else m.wantYaw = yaw;
        }

        static void Put(CampusMember m, Vector3 at, float yaw) => m.PlaceAt(at, yaw);

        Vector3 Pivot() => (her != null && you != null ? (her.transform.position + you.transform.position) / 2 : campusAnchor) + Vector3.up * Head;

        /// <summary>
        /// The story camera through a line, as the game plays its commands (story space): a shot's camera and depth of field
        /// as its message appears, then its moves, turns and zooms tweened with the game's eases (a move the game seeks into
        /// starting `elapsed` s before its command, from where it began), its depth-of-field changes, and its characters'
        /// turns (onTurn).
        /// </summary>
        public class Story
        {
            public Vector3 Position { get; private set; }
            public Quaternion Rotation { get; private set; } = Quaternion.identity;
            public float Fov { get; private set; } = 10;
            /// <summary>Seconds since the line's start.</summary>
            public float Clock { get; private set; }
            /// <summary>The depth of field (focus m, focal length mm, aperture), where it's on.</summary>
            public bool DofOn { get; private set; }
            public Vector3 Dof { get; private set; }
            public System.Action<int, float> onTurn;

            struct Tween<T>
            {
                public T from, to;
                public float start, dur;
                public bool linear, on;
            }

            Tween<Vector3> posTween, dofTween;
            Tween<Quaternion> rotTween;
            Tween<float> fovTween;
            readonly List<CampusTalks.ShotEvent> pending = new List<CampusTalks.ShotEvent>();

            /// <summary>A line's shot from its start (its commands at 0 run on the next Advance, Advance(0) for at once).</summary>
            public void Cut(CampusTalks.Shot s)
            {
                Clock = 0;
                Position = s.position;
                Rotation = Quaternion.Euler(s.rotation);
                Fov = s.fov;
                posTween.on = rotTween.on = fovTween.on = false;
                SetDof(s.dof);
                pending.Clear();
                pending.AddRange(s.events.OrderBy(e => e.at));
            }

            public void Advance(float dt)
            {
                Clock += dt;
                Fire();
                if (posTween.on)
                {
                    float k = Progress(posTween);
                    Position = Vector3.Lerp(posTween.from, posTween.to, k);
                    posTween.on = k < 1;
                }
                if (rotTween.on)
                {
                    float k = Progress(rotTween);
                    Rotation = Quaternion.Slerp(rotTween.from, rotTween.to, k);
                    rotTween.on = k < 1;
                }
                if (fovTween.on)
                {
                    float k = Progress(fovTween);
                    Fov = Mathf.Lerp(fovTween.from, fovTween.to, k);
                    fovTween.on = k < 1;
                }
                if (dofTween.on)
                {
                    float k = Progress(dofTween);
                    Dof = Vector3.Lerp(dofTween.from, dofTween.to, k);
                    dofTween.on = k < 1;
                }
            }

            float Progress<T>(Tween<T> t) => t.dur <= 0.001f ? 1 : Ease(Mathf.Clamp01((Clock - t.start) / t.dur), t.linear);

            void Fire()
            {
                while (pending.Count > 0 && pending[0].at <= Clock)
                {
                    var e = pending[0];
                    pending.RemoveAt(0);
                    float start = e.at - e.elapsed;
                    switch (e.kind)
                    {
                        case 'm':
                            if (e.sec <= 0.001f) { Position = e.to; posTween.on = false; }
                            else posTween = new Tween<Vector3> { from = e.from ?? Position, to = e.to, start = start, dur = e.sec, linear = e.linear, on = true };
                            break;
                        case 'r':
                            var to = Quaternion.Euler(e.to);
                            if (e.sec <= 0.001f) { Rotation = to; rotTween.on = false; }
                            else rotTween = new Tween<Quaternion> { from = e.from is Vector3 f ? Quaternion.Euler(f) : Rotation, to = to, start = start, dur = e.sec, linear = e.linear, on = true };
                            break;
                        case 'z':
                            if (e.sec <= 0.001f) { Fov = e.value; fovTween.on = false; }
                            else fovTween = new Tween<float> { from = Fov, to = e.value, start = start, dur = e.sec, linear = e.linear, on = true };
                            break;
                        case 'd':
                            // (DepthOfFieldStartCommand / EndCommand add and remove the volume; a change tweens it, OutQuad)
                            if (e.dof is Vector3 d && DofOn && e.sec > 0.001f)
                                dofTween = new Tween<Vector3> { from = Dof, to = d, start = start, dur = e.sec, on = true };
                            else SetDof(e.dof);
                            break;
                        case 't':
                            onTurn?.Invoke(e.cid, e.value);
                            break;
                    }
                }
            }

            void SetDof(Vector3? d)
            {
                DofOn = d.HasValue;
                if (d is Vector3 v) Dof = v;
                dofTween.on = false;
            }
        }

        // ------------------------------------------------------------------ each frame

        void LateUpdate()
        {
            if (phase == Phase.Off) return;
            var cam = Camera.main;
            if (cam == null) return;
            float dt = Time.deltaTime;
            if (phase == Phase.Out)
            {
                // from where the story left it to where the follow camera puts it now (it ran first this frame)
                blend += dt / BlendSec;
                float k = Smooth(Mathf.Clamp01(blend));
                cam.transform.SetPositionAndRotation(Arc(fromPos, cam.transform.position, pivot, k), Quaternion.Slerp(fromRot, cam.transform.rotation, k));
                cam.fieldOfView = FovBetween(fromFov, followFov, k);
                Dof(cam, dofFrom * (1 - k));
                // (you, who watched a chat, back to where you stood, unless you set off)
                if (stepBack && watcher != null)
                {
                    // (nor once another place loads)
                    if (watcher.wantSpeed > 0.01f || boot.Busy) stepBack = false;
                    else Put(watcher, Vector3.Lerp(watcherTo, watcherHome, k), watcher.transform.eulerAngles.y);
                }
                if (blend >= 1)
                {
                    phase = Phase.Off;
                    cam.fieldOfView = followFov;
                    Dof(cam, 0);
                }
                return;
            }

            if (Chat != null)
            {
                if (!FollowChat()) return;
                // (on the chat's clock, which waits while its line's voice and motions load)
                story.Advance(Mathf.Max(0, Chat.chatTimer - story.Clock));
            }
            else story.Advance(dt);
            var rot = Quaternion.Euler(0, Turn, 0) * story.Rotation;
            var pos = ToCampus(story.Position, storyAnchor, campusAnchor, Turn);
            float fov = story.Fov;
            PullIn(ref pos, rot, ref fov);
            float w = 1;
            if (phase == Phase.In)
            {
                blend += dt / BlendSec;
                float k = Smooth(Mathf.Clamp01(blend));
                if (moveYou) Put(you, Vector3.Lerp(youFrom, youTo, k), you.transform.eulerAngles.y);
                if (moveWatcher) Put(watcher, Vector3.Lerp(watcherFrom, watcherTo, k), watcher.transform.eulerAngles.y);
                if (stage.TryGetValue(youCid, out var ys)) you.wantYaw = ys.yaw + Turn;
                else you.wantYaw = YawOf(Flat(her.transform.position - you.transform.position));
                pivot = Pivot();
                pos = Arc(fromPos, pos, pivot, k);
                rot = Quaternion.Slerp(fromRot, rot, k);
                fov = FovBetween(fromFov, fov, k);
                w = k;
                if (blend >= 1)
                {
                    phase = Phase.Playing;
                    // (the turns the blend was easing them into, now theirs)
                    foreach (var p in stage.ToList()) Face(p.Key, p.Value.yaw);
                    if (!stage.ContainsKey(youCid)) you.wantYaw = YawOf(Flat(her.transform.position - you.transform.position));
                }
            }
            // (where the story never shows her, nothing of its turns her: she faces you, as the walk's talk has her)
            if (!stage.ContainsKey(herCid) && !her.Seated) her.wantYaw = YawOf(Flat(you.transform.position - her.transform.position));
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = fov;
            Dof(cam, story.DofOn ? w : 0);
        }

        /// <summary>How short of what's in the way the pull-in stops, and the nearest to her head it comes (m).</summary>
        const float PullShort = 0.15f, PullNear = Near + 0.05f;

        /// <summary>
        /// The fallback (composed: a row): where something stands between the camera and a framed one's head, the camera
        /// comes in front of it along the line to her head, the FOV widened to keep her the size the story framed her.
        /// </summary>
        void PullIn(ref Vector3 pos, Quaternion rot, ref float fov)
        {
            PulledIn = false;
            float scale = 1;
            Vector3 pulled = pos;
            foreach (var m in new[] { her, you })
            {
                if (m == null) continue;
                var headBone = m.Animator != null ? m.Animator.GetBoneTransform(HumanBodyBones.Head) : null;
                var head = headBone != null ? headBone.position : m.transform.position + Vector3.up * Head;
                if (!InFrame(pos, rot, fov, Aspect, head)) continue;
                float d = Vector3.Distance(pos, head);
                if (!(FirstHit(head, pos) is float h) || d < 0.01f) continue;
                float dn = Mathf.Max(PullNear, h - PullShort);
                if (dn / d < scale)
                {
                    scale = dn / d;
                    pulled = head + (pos - head) * scale;
                }
            }
            if (scale >= 1) return;
            PulledIn = true;
            pos = pulled;
            fov = Mathf.Min(120, 2 * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / scale) * Mathf.Rad2Deg);
        }

        /// <summary>The depth of field at weight w (the game's volume; the camera draws post-processing only while it's up).</summary>
        void Dof(Camera cam, float w)
        {
            if (w > 0 && volume == null)
            {
                var go = new GameObject("Talk depth of field") { layer = VolumeLayer };
                go.transform.SetParent(transform, false);
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 100;
                volume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
                dof = volume.profile.Add<DepthOfField>(true);
                dof.mode.Override(DepthOfFieldMode.Bokeh);
                dof.bladeCount.Override(5);
                dof.bladeCurvature.Override(1);
                dof.bladeRotation.Override(0);
            }
            if (volume == null) return;
            if (w > 0)
            {
                dof.focusDistance.Override(story.Dof.x);
                dof.focalLength.Override(story.Dof.y);
                dof.aperture.Override(story.Dof.z);
            }
            volume.weight = w;
            volume.enabled = w > 0;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) return;
            // (the places' scenes carry the game's own volumes, never drawn on the walk: only the talk's applies; the camera's
            // own settings put back as they were after)
            if (w > 0 && !ownsPost)
            {
                (savedPost, savedVolumeMask) = (data.renderPostProcessing, data.volumeLayerMask);
                data.volumeLayerMask = 1 << VolumeLayer;
                data.renderPostProcessing = true;
                ownsPost = true;
            }
            else if (w <= 0 && ownsPost)
            {
                data.volumeLayerMask = savedVolumeMask;
                data.renderPostProcessing = savedPost;
                ownsPost = false;
            }
            WindowCamera(cam, data, w > 0);
        }

        /// <summary>
        /// While the depth of field is up, the message window draws from a camera of its own stacked on the main one, after
        /// its post-processing (URP 14 applies a camera's post-processing before the next in its stack draws), so the
        /// window isn't blurred with the scene behind it (in the game it's a canvas of its own over the story's 3D view).
        /// </summary>
        void WindowCamera(Camera cam, UniversalAdditionalCameraData data, bool on)
        {
            if (on && windowCam == null)
            {
                var go = new GameObject("Talk window camera");
                go.transform.SetParent(cam.transform, false);
                windowCam = go.AddComponent<Camera>();
                windowCam.cullingMask = 1 << CampusHud.WindowLayer;
                windowCam.nearClipPlane = cam.nearClipPlane;
                windowCam.farClipPlane = 10;
                var w = windowCam.GetUniversalAdditionalCameraData();
                w.renderType = CameraRenderType.Overlay;
                w.renderPostProcessing = false;
            }
            if (windowCam == null) return;
            bool stacked = data.cameraStack.Contains(windowCam);
            if (on == stacked) return;
            int bit = 1 << CampusHud.WindowLayer;
            if (on)
            {
                data.cameraStack.Add(windowCam);
                windowLayerWasDrawn = (cam.cullingMask & bit) != 0;
                cam.cullingMask &= ~bit;
            }
            else
            {
                data.cameraStack.Remove(windowCam);
                if (windowLayerWasDrawn) cam.cullingMask |= bit;
            }
            windowCam.enabled = on;
            boot.Hud.TalkWindowCamera = on ? windowCam : null;
        }

        void OnDestroy()
        {
            if (windowCam != null) Destroy(windowCam.gameObject);
            if (volume != null)
            {
                Destroy(volume.profile);
                Destroy(volume.gameObject);
            }
        }
    }
}

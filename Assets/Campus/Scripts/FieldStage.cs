using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The Bloom Garden Party's field stage on the running track, and the festival on the campus, from the private backup
    /// of the 蓮を散歩 mirror (BloomGardenPartyMirror, tools/make_bgp.py), while the switch is on (CampusSeason; the user,
    /// 2026-12-29, #177: the mirror's stage replaces M14's composed one). Its three sets are the mirror's (its site's
    /// sceneStates: the opening set's picture, the closed curtain, the open set's staircase and windows), changed at once
    /// as the site changes them; the festival's lit hatches and fairy lights show at night, as the mirror shows them.
    ///
    /// Its origin is the middle of the proscenium at deck height (the site's stage frame: its `Bn` and `Cr`), +z out over the
    /// field the stage faces. Hana Sakeba (M18) plays its shots in this space.
    /// </summary>
    public sealed class FieldStage : MonoBehaviour
    {
        public enum Set { Opening, Closed, Open }
        public Set Current { get; private set; }

        /// <summary>The deck above the field (m): the site's 2 m over its stage's base, which stands 4.5 cm above the field.</summary>
        public const float DeckHeight = 2.045f;
        /// <summary>
        /// The middle of Ground_outfield_track_inside at its surface (Unity, mirrored x; the straights are 27.9 m apart),
        /// and across it towards the gym, the way the stage faces (Hana Sakeba's school yard is laid on it).
        /// </summary>
        public static readonly Vector3 TrackCentre = new Vector3(163.845f, -16.6248f, 29.236f);
        public static readonly Vector3 TrackForward = new Vector3(-0.966f, 0, -0.2585f);
        /// <summary>
        /// The site's stage frame in Unity's space: its centre `Bn` (−163.9, 23, turned sin 0.968, cos −0.252) moved to the
        /// proscenium (`Cr`, 25.65 m back), x mirrored and lowered to the walk (make_bgp.py's 1.28 m), at deck height.
        /// </summary>
        public static readonly Vector3 Origin = new Vector3(188.729f, -14.58f, 29.464f);
        public static readonly Vector3 Forward = new Vector3(-0.968f, 0, -0.252f);
        /// <summary>
        /// The thrust in front of the proscenium (the site's `(n/1.28)² + (t + 22)² &lt; 8.4²`): its middle on the stage's
        /// axis and half its width and depth (m).
        /// </summary>
        static readonly Vector3 Thrust = new Vector3(0, 0, 3.65f);
        const float ThrustHalfWidth = 10.75f, ThrustHalfDepth = 8.4f;
        const float Reach = 3f;

        /// <summary>What E does by the stage, as the HUD's button says it.</summary>
        public string Prompt => Current == Set.Opening ? "Close the curtain" :
            Current == Set.Closed ? "Open the curtain" : "Restore the opening set";

        BloomGardenPartyMirror.Built built;
        GameObject festival;
        readonly List<BloomGardenPartyMirror.Piece> pieces = new List<BloomGardenPartyMirror.Piece>();
        bool night;

        /// <summary>The festival's root (outside the stage: a show's own set hides it with the campus).</summary>
        public GameObject Festival => festival;

        /// <summary>Whether the festival shows its night pieces (the walk's clock: CampusBootstrap).</summary>
        public bool Night
        {
            get => night;
            set
            {
                if (night == value) return;
                night = value;
                foreach (var p in pieces.Where(p => p.group == BloomGardenPartyMirror.Group.Night)) p.Show(night);
            }
        }

        public static IEnumerator Load(Set initial, Action<FieldStage> ready)
        {
            var stage = new GameObject("Bloom Garden Party").AddComponent<FieldStage>();
            stage.transform.SetPositionAndRotation(Origin, Quaternion.LookRotation(Forward));
            stage.festival = new GameObject("Bloom Garden Party festival");
            // (a frame for the loading's progress before the file is read)
            yield return null;
            stage.built = BloomGardenPartyMirror.Build(stage.transform, stage.festival.transform);
            if (stage.built == null)
            {
                Destroy(stage.gameObject);
                yield break;
            }
            stage.pieces.AddRange(stage.built.pieces);
            stage.Current = initial;
            stage.ShowSet = initial;
            stage.Put(initial);
            foreach (var p in stage.pieces.Where(p => p.group == BloomGardenPartyMirror.Group.Night)) p.Show(false);
            ready(stage);
        }

        /// <summary>A set's pieces up and the others' down.</summary>
        void Put(Set set)
        {
            foreach (var p in pieces)
            {
                if (p.group == BloomGardenPartyMirror.Group.Opening) p.Show(set == Set.Opening);
                else if (p.group == BloomGardenPartyMirror.Group.Closed) p.Show(set == Set.Closed);
                else if (p.group == BloomGardenPartyMirror.Group.Open) p.Show(set == Set.Open);
            }
        }

        /// <summary>
        /// On the thrust or the field beside it, within reach (m) of its edge, in front of the proscenium, clear of where the
        /// next set comes up: the closed curtain reaches 0.15 m out (0.6 m leaves her capsule clear of it), and with the set
        /// open E would put the opening set's picture up across the staircase she stands on.
        /// </summary>
        public bool InReach(Vector3 at)
        {
            var local = transform.InverseTransformPoint(at);
            float front = Current == Set.Open ? 1 : 0.6f;
            if (local.z < front || local.y < -DeckHeight - 0.6f || local.y > 1) return false;
            float x = local.x / (ThrustHalfWidth + Reach), z = (local.z - Thrust.z) / (ThrustHalfDepth + Reach);
            return x * x + z * z < 1;
        }

        /// <summary>
        /// Where the audience stands to start Hana Sakeba (M18): the field inside the stage's horseshoe, past the middle
        /// runway's round end (23.9 m out), well clear of the thrust's reach (InReach).
        /// </summary>
        public bool InAudience(Vector3 at)
        {
            var local = transform.InverseTransformPoint(at);
            return local.z > 26 && local.z < 40 && Mathf.Abs(local.x) < 14 &&
                local.y > -DeckHeight - 0.6f && local.y < -DeckHeight + 0.8f;
        }

        /// <summary>
        /// The height of the deck, runway or stair under a point of the stage's space, or the field's where there's none (a
        /// show's camera keeps above it, whatever the audience's drag). Looked for from 5 m over the deck: under the arch
        /// and the trusses, not on them.
        /// </summary>
        public float FloorUnder(Vector3 local)
        {
            var ray = new Ray(transform.TransformPoint(new Vector3(local.x, 5, local.z)), -transform.up);
            float top = -DeckHeight;
            foreach (var p in pieces)
            foreach (var c in p.colliders)
                if (c.gameObject.activeInHierarchy && c.Raycast(ray, out var hit, 40))
                    top = Mathf.Max(top, transform.InverseTransformPoint(hit.point).y);
            return top;
        }

        Set? walkSet;

        /// <summary>The set a show last put up (Show), and whether the opening set's picture stands.</summary>
        public Set ShowSet { get; private set; }
        public bool PanelShown => pieces.Any(p => p.group == BloomGardenPartyMirror.Group.Opening && p.objects.Any(o => o.activeSelf));

        /// <summary>A show's own cue (M18): the set as the song has it. The walk's set comes back with EndShow.</summary>
        public void Show(Set set)
        {
            if (walkSet == null) walkSet = Current;
            // (each frame of a show: only a change moves the sets; Put keeps ShowSet and the pieces up in step)
            if (ShowSet == set) return;
            ShowSet = set;
            Put(set);
        }

        /// <summary>Put the walk's set back as it was before the show.</summary>
        public void EndShow()
        {
            if (walkSet == null) return;
            Current = walkSet.Value;
            walkSet = null;
            ShowSet = Current;
            Put(Current);
        }

        /// <summary>The next set, at once (the site's: opening, closed, open, and round).</summary>
        public void Cycle()
        {
            Current = Current == Set.Opening ? Set.Closed : Current == Set.Closed ? Set.Open : Set.Opening;
            ShowSet = Current;
            Put(Current);
        }

        void OnDestroy()
        {
            if (festival != null) Destroy(festival);
            built?.Destroy();
        }
    }
}

using System;
using System.Collections;
using System.Linq;
using Unity.Animations.SpringBones;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// A seat for a seated member's skirt (#88; the user's OK of the rule, 2026-12-26). The game's skirts collide with
    /// the body only, UTJ's and MagicaCloth's alike, and nothing stands for the chair, bench or bed, so a seated skirt's
    /// back went down through it (the tea club's 7 to 19 cm through the club room's folding chairs, Sachi's to 0.2 m).
    ///
    /// Where the seat is comes from her pose: her body's lowest point under her bottom (Sachi 0.384 m on a 0.39 m
    /// cushion; the tea club 8 to 9 cm under their hips), so no chair needs picking. The seat is a sphere whose top is
    /// there, big enough (<see cref="Radius"/>) that anything sunk under the seat is nearest its top and goes up, not out
    /// its side, while its surface falls away beyond her so a skirt can still drape over a seat's edges. A sphere has no
    /// edge for a tip to flip across, as a panel's had (#79's first version shook 20 mm a frame), and it's both systems'
    /// own collider: UTJ's <see cref="SpringSphereCollider"/> for a story costume's skirt springs, MagicaCloth's
    /// MagicaSphereCollider for a uniform's skirt cloth (by reflection: MagicaCloth 2 is the user's own, git-ignored).
    /// The skirt's own angle limits stay the game's, so a skirt stops going through but won't always lie flat.
    ///
    /// MagicaCloth's side is off (<see cref="ForMagicaCloth"/>): on the tea club's folding chairs the sphere caught the
    /// skirts' sides hanging beside the narrow seat and flared them out, left Kozue's as it was and shook Rurino's.
    /// It wants a seat shaped to the chair (#88, the user's choice 2026-12-26: UTJ first).
    /// </summary>
    public static class SeatedCloth
    {
        /// <summary>The seat sphere's radius (m): flat enough under her, falling 0.11 m by 0.35 m out.</summary>
        public const float Radius = 0.6f;

        /// <summary>Whether a uniform's MagicaCloth skirt gets the seat too (off: not right yet, #88).</summary>
        public static bool ForMagicaCloth = false;

        static readonly Lazy<Type> magicaSphere = new Lazy<Type>(() => AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("MagicaCloth2.MagicaSphereCollider")).FirstOrDefault(t => t != null));

        /// <summary>
        /// Her body's lowest point under her bottom (world y), from her posed meshes: the seat's back half (behind her
        /// hips, toward her knees no further than 5 cm), within 15 cm either side. Not her skirt or hair, which hang.
        /// </summary>
        public static float? BottomOf(CampusMember member)
        {
            var rig = member.Animator;
            var hips = rig.GetBoneTransform(HumanBodyBones.Hips).position;
            var forward = Vector3.ProjectOnPlane(rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position - hips, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            float bottom = float.MaxValue;
            var baked = new Mesh();
            foreach (var skin in member.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || skin.sharedMesh == null || skin.name.Contains("Skirt") || skin.name.Contains("Hair")) continue;
                skin.BakeMesh(baked, true);
                foreach (var v in baked.vertices)
                {
                    var d = skin.transform.TransformPoint(v) - hips;
                    float ahead = Vector3.Dot(d, forward), aside = Vector3.Dot(d, right);
                    if (d.y < 0 && ahead > -0.2f && ahead < 0.05f && Mathf.Abs(aside) < 0.15f) bottom = Mathf.Min(bottom, d.y);
                }
            }
            UnityEngine.Object.Destroy(baked);
            return bottom < float.MaxValue ? hips.y + bottom : (float?)null;
        }

        /// <summary>
        /// Put the seat under her and give it to her skirt (its springs, or its cloth). Returns the seat's object, or null
        /// when she has no skirt or no bottom to sit on. It stays where she sat (a seat doesn't move).
        /// </summary>
        public static GameObject Seat(CampusMember member, float bottom)
        {
            var hips = member.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
            var seat = new GameObject("Seat for her skirt");
            seat.transform.SetParent(member.transform, false); // (she doesn't move while seated; it goes with her)
            seat.transform.position = new Vector3(hips.x, bottom - Radius, hips.z);
            int springs = 0, cloths = 0;

            var bones = member.GetComponentsInChildren<SpringBone>(true).Where(b => b.name.Contains("Skirt")).ToArray();
            if (bones.Length > 0)
            {
                var sphere = seat.AddComponent<SpringSphereCollider>();
                sphere.radius = Radius;
                foreach (var bone in bones) bone.sphereColliders = bone.sphereColliders.Append(sphere).ToArray();
                springs = bones.Length;
            }

            var skirts = member.GetComponentsInChildren<Behaviour>(true).Where(b => b != null && b.GetType().Name == "MagicaCloth" && b.name.Contains("Skirt")).ToArray();
            if (ForMagicaCloth && skirts.Length > 0 && magicaSphere.Value is Type type)
            {
                var collider = seat.AddComponent(type);
                type.GetMethod("SetSize", new[] { typeof(float) })?.Invoke(collider, new object[] { Radius });
                foreach (var cloth in skirts)
                {
                    var data = cloth.GetType().GetProperty("SerializeData")?.GetValue(cloth);
                    var constraint = data?.GetType().GetField("colliderCollisionConstraint")?.GetValue(data);
                    if (constraint?.GetType().GetField("colliderList")?.GetValue(constraint) is IList list)
                    {
                        list.Add(collider);
                        cloth.GetType().GetMethod("SetParameterChange")?.Invoke(cloth, null);
                        cloths++;
                    }
                }
            }

            if (springs == 0 && cloths == 0)
            {
                UnityEngine.Object.Destroy(seat);
                return null;
            }
            Debug.Log($"[campus] {member.name}: a seat under her at {bottom:F3} m for her skirt's {(springs > 0 ? $"{springs} springs" : $"{cloths} cloth{(cloths > 1 ? "s" : "")}")}");
            return seat;
        }
    }
}

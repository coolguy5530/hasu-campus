using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace HasuCampus
{
    /// <summary>
    /// What a place's collider leaves out that the walk still draws between a camera and a face (#164: the gate's light
    /// strings across Ginko's in her first talk with Kaho): the additive and see-through meshes, and the leaves of the sets
    /// laid on the campus (tools/make_collision.py → Local/occluders_NN.bin, git-ignored, the collision mesh's format).
    ///
    /// Only the story's cameras see them (TalkCamera). So they're a twin of the place's collider in a physics scene of their
    /// own: nothing that walks, finds a floor, checks a spot or bakes the NavMesh meets them. The twin follows its collider:
    /// up while it's active, gone with it, and standing where it stands (a laid set's collider is placed after it loads).
    /// </summary>
    public sealed class CampusOccluders : MonoBehaviour
    {
        static Scene scene;
        static readonly List<CampusOccluders> up = new List<CampusOccluders>();
        static int followed = -1;
        static readonly Collider[] overlap = new Collider[1];

        GameObject twin;
        MeshCollider twinCollider;

        /// <summary>Whether the story's cameras see them (a test switches them off for its picture of before #164).</summary>
        public static bool Seen = true;
        /// <summary>How many places' occluders are up.</summary>
        public static int Count => up.Count;

        string stage;

        /// <summary>Whether a place's (or cut's) occluders are up.</summary>
        public static bool IsUp(string stage) => up.Exists(o => o.stage == stage);

        public static string FilePath(string stage) => HasuPaths.Local($"occluders_{stage}.bin");

        /// <summary>A place's collider gets its occluders, where the place has any.</summary>
        public static void Add(GameObject collider, string stage)
        {
            var file = FilePath(stage);
            if (collider == null || !File.Exists(file)) return;
            var (verts, read) = CampusColliders.Read(file);
            var mesh = new Mesh { name = $"occluders {stage}", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = verts;
            mesh.triangles = CampusColliders.BothSides(read);
            if (!scene.IsValid() || !scene.isLoaded) scene = SceneManager.CreateScene("Occluders", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var twin = new GameObject($"Occluders {stage}");
            SceneManager.MoveGameObjectToScene(twin, scene);
            var o = collider.AddComponent<CampusOccluders>();
            o.stage = stage;
            o.twin = twin;
            o.twinCollider = twin.AddComponent<MeshCollider>();
            o.twinCollider.sharedMesh = mesh;
            twin.SetActive(o.isActiveAndEnabled);
        }

        void OnEnable()
        {
            up.Add(this);
            if (twin != null) twin.SetActive(true);
        }

        void OnDisable()
        {
            up.Remove(this);
            if (twin != null) twin.SetActive(false);
        }

        void OnDestroy()
        {
            if (twin == null) return;
            Destroy(twinCollider.sharedMesh);
            Destroy(twin);
        }

        /// <summary>The twins where their colliders stand, once a frame (one moved since is put back in the physics scene where it is now).</summary>
        static void Follow()
        {
            if (followed == Time.frameCount) return;
            followed = Time.frameCount;
            foreach (var o in up)
            {
                if (o.twin == null) continue;
                Transform from = o.transform, to = o.twin.transform;
                if (to.position == from.position && to.rotation == from.rotation && to.localScale == from.lossyScale) continue;
                to.SetPositionAndRotation(from.position, from.rotation);
                to.localScale = from.lossyScale;
                o.twinCollider.enabled = false;
                o.twinCollider.enabled = true;
            }
        }

        static bool Any
        {
            get
            {
                if (!Seen || up.Count == 0 || !scene.IsValid()) return false;
                Follow();
                return true;
            }
        }

        /// <summary>How many pieces Before sweeps the cone in.</summary>
        const int Steps = 8;

        /// <summary>
        /// The occluder nearest a face in front of it, seen from an eye: its distance from the face's middle, or null. Over
        /// the face, a ball of radius r, not only on the line to its middle: the gate's light strings are ribbons 7.6 cm
        /// wide that a ray to the middle slips past while they cross the face. The cone from the face's front to the eye is
        /// swept in Steps pieces from the face out, each by a ball as wide as the cone where the piece starts (and that
        /// start checked too: a sweep misses what it starts in).
        /// </summary>
        public static float? Before(Vector3 face, Vector3 eye, float r)
        {
            var d = eye - face;
            float len = d.magnitude;
            if (len <= r || !Any) return null;
            var dir = d / len;
            var physics = scene.GetPhysicsScene();
            float piece = (len - r) / Steps;
            for (int k = 0; k < Steps; k++)
            {
                float a = r + piece * k;
                float rad = r * (len - a) / len;
                var at = face + dir * a;
                if (physics.OverlapSphere(at, rad, overlap, ~0, QueryTriggerInteraction.Ignore) > 0) return a;
                if (physics.SphereCast(at, rad, dir, out var hit, piece, ~0, QueryTriggerInteraction.Ignore)) return a + hit.distance;
            }
            return null;
        }

        /// <summary>Whether a ray meets an occluder within `far` (CampusPlacesTest: what's drawn that a place's collider leaves out).</summary>
        public static bool Hits(Vector3 from, Vector3 dir, float far) =>
            Any && scene.GetPhysicsScene().Raycast(from, dir, far, ~0, QueryTriggerInteraction.Ignore);

        /// <summary>Whether an occluder is within r of a point.</summary>
        public static bool Near(Vector3 at, float r) =>
            Any && scene.GetPhysicsScene().OverlapSphere(at, r, overlap, ~0, QueryTriggerInteraction.Ignore) > 0;
    }
}

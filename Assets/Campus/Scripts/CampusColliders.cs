using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace HasuCampus
{
    /// <summary>
    /// A place's collider. The game's scenes ship without colliders, and their meshes come out of the game's bundles
    /// unreadable to scripts (91 of stage 38's, 2026-12-22), so each collision mesh is made from our own export of the
    /// same scene, cut down as the browser's floor is (tools/make_collision.py → Local/collision_NN.bin, git-ignored).
    /// It's in glTF space: x is mirrored here, and every triangle gets both sides.
    ///
    /// The rooms are closed boxes whose walls are drawn from inside only: the stream's camera stands outside the front
    /// wall and sees through it. So a room also gets the camera's own collider (`forCamera`): only the faces' backs, on
    /// the CameraLayer, which a cast from her to the camera meets where a face looks at the camera, i.e. where it'd draw.
    ///
    /// What the collision mesh leaves out that's drawn (the light strings, the leaves) comes with it for the story's
    /// cameras alone (CampusOccluders).
    /// </summary>
    public static class CampusColliders
    {
        /// <summary>The layer of the camera's collider (Unity's built-in Ignore Raycast).</summary>
        public const int CameraLayer = 2;

        public static string FilePath(string stage) => HasuPaths.Local($"collision_{stage}.bin");

        public static GameObject Load(string stage, bool forCamera, out string report)
        {
            var file = FilePath(stage);
            if (!File.Exists(file))
            {
                report = $"no collision mesh: run tools/make_collision.py ({file})";
                return null;
            }
            var (verts, read) = Read(file);
            int ni = read.Length;
            var tris = BothSides(read);
            var mesh = new Mesh { name = $"collision {stage}", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = verts;
            mesh.triangles = tris;
            var go = new GameObject($"Collision {stage}");
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (forCamera)
            {
                var backs = new Mesh { name = $"camera collision {stage}", indexFormat = IndexFormat.UInt32 };
                backs.vertices = verts;
                backs.triangles = tris[ni..];
                var cam = new GameObject("For the camera") { layer = CameraLayer };
                cam.transform.SetParent(go.transform, false);
                cam.AddComponent<MeshCollider>().sharedMesh = backs;
                // Unlike the open camera side of the With×MEETS room, the entrance is a
                // narrow passage. A view through its one-sided end wall shows the void.
                var door = cam.AddComponent<BoxCollider>();
                door.center = CampusBootstrap.RoomDoor + new Vector3(0.05f, 1.3f, 0);
                door.size = new Vector3(0.1f, 2.6f, 1.1f);
            }
            CampusOccluders.Add(go, stage);
            report = $"collision {stage}: {verts.Length} vertices, {ni / 3} triangles";
            return go;
        }

        /// <summary>
        /// A file's triangles for a collider: both sides of every one (PhysX collides with a triangle's front only, and the
        /// campus has single planes drawn from both sides: the gate road's hedge, crossed cards, which the browser's rays meet
        /// from either side). The fronts first, each winding turned round for the mirror, then the backs.
        /// </summary>
        public static int[] BothSides(int[] read)
        {
            int ni = read.Length;
            var tris = new int[ni * 2];
            for (int i = 0; i < ni; i += 3)
            {
                int a = read[i], b = read[i + 1], c = read[i + 2];
                tris[i] = a; tris[i + 1] = c; tris[i + 2] = b;
                tris[ni + i] = a; tris[ni + i + 1] = b; tris[ni + i + 2] = c;
            }
            return tris;
        }

        /// <summary>
        /// A collision mesh as its file has it (tools/make_collision.py's format): its vertices with x mirrored out of glTF
        /// space, and its triangles' indices as written (their winding as glTF's; the mirror turns them round).
        /// </summary>
        public static (Vector3[] verts, int[] tris) Read(string file)
        {
            using var r = new BinaryReader(File.OpenRead(file));
            int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32();
            var verts = new Vector3[nv];
            for (int i = 0; i < nv; i++) verts[i] = new Vector3(-r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var tris = new int[ni];
            for (int i = 0; i < ni; i++) tris[i] = (int)r.ReadUInt32();
            return (verts, tris);
        }

        /// <summary>A collider on a mesh an earlier Load read (a place that keeps its mesh between visits).</summary>
        public static GameObject Wrap(string stage, Mesh mesh)
        {
            var go = new GameObject($"Collision {stage}");
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            CampusOccluders.Add(go, stage);
            return go;
        }

        /// <summary>A place's collision files into the web player's file system on its first visit (no-ops elsewhere).</summary>
        public static IEnumerator Fetch(string stage)
        {
            yield return WebFiles.Ensure($"project/Local/collision_{stage}.bin");
            yield return WebFiles.Ensure($"project/Local/occluders_{stage}.bin");
        }
    }
}

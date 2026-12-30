using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace HasuCampus
{
    /// <summary>
    /// The Bloom Garden Party's field stage and festival from the private backup of the 蓮を散歩 mirror (tools/make_bgp.py →
    /// Local/bgp.bin, git-ignored; never committed). Not the game's: the game has no outdoor Bloom Garden Party stage and no
    /// festival on the campus, so by the user's source order (CLAUDE.md) they come from the mirror (the user, 2026-12-29,
    /// #177; docs/data-not-from-the-dump.md, "outside the game"). Mac only for now: the packaged app and the web build leave
    /// the file out (tools/package_mac.py's PRIVATE), and the switch then has no field stage.
    ///
    /// Read into pieces, each a mesh where it stands (or a prop's mesh at each of its placements), drawn unlit with the
    /// site's day light in its colours (Shaders/MirrorUnlit; a placed prop lit there by its own normal), the flowers by the
    /// site's own atlas (MirrorFlower) and the
    /// fairy lights as its billboards (MirrorFairyLight). Pieces she collides with get colliders of both sides of their
    /// triangles (the site draws both: CampusColliders.BothSides).
    /// </summary>
    public static class BloomGardenPartyMirror
    {
        public static string PathOf => HasuPaths.Local("bgp.bin");

        /// <summary>What a piece belongs to: the stage always, one of its three sets, the festival, the festival at night.</summary>
        public enum Group { Stage, Opening, Closed, Open, Festival, Night }
        enum Shading { Colour, Texture, TextureAlpha, Flower, Fairy, Lit }

        public sealed class Piece
        {
            public string name;
            public Group group;
            /// <summary>Its GameObjects (one per placement), and their colliders if she collides with it.</summary>
            public readonly List<GameObject> objects = new List<GameObject>();
            public readonly List<Collider> colliders = new List<Collider>();

            public void Show(bool on)
            {
                foreach (var go in objects) go.SetActive(on);
            }
        }

        public sealed class Built
        {
            public readonly List<Piece> pieces = new List<Piece>();
            readonly List<Object> owned = new List<Object>();
            public void Own(Object o) => owned.Add(o);

            public void Destroy()
            {
                foreach (var o in owned)
                    if (o != null) Object.Destroy(o);
                owned.Clear();
            }
        }

        /// <summary>
        /// The file's pieces: the stage's (its four groups) under `stage`, the festival's under `festival`, both kept where
        /// they stand. Null (logged) without the file, its shaders, or with a file of another layout.
        /// </summary>
        public static Built Build(Transform stage, Transform festival)
        {
            var path = Path.GetFullPath(PathOf);
            if (!File.Exists(path)) { Debug.LogWarning($"[campus] no {path}: run python3 -I tools/make_bgp.py for the field stage"); return null; }
            var unlit = Shader.Find("HasuCampus/MirrorUnlit");
            var flower = Shader.Find("HasuCampus/MirrorFlower");
            var fairy = Shader.Find("HasuCampus/MirrorFairyLight");
            if (unlit == null || flower == null || fairy == null) { Debug.LogWarning("[campus] the mirror's shaders are missing"); return null; }
            var built = new Built();
            try
            {
                Read(path, built, stage, festival, unlit, flower, fairy);
            }
            catch (System.Exception e)
            {
                // (cut short or another layout: no stage, as without the file)
                Debug.LogWarning($"[campus] {path} can't be read ({e.Message}): run tools/make_bgp.py again");
                built.Destroy();
                return null;
            }
            return built;
        }

        static void Read(string path, Built built, Transform stage, Transform festival, Shader unlit, Shader flower, Shader fairy)
        {
            using var r = new BinaryReader(File.OpenRead(path));
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BGP1") throw new InvalidDataException("not a bgp.bin file");
            var textures = new Texture2D[r.ReadInt32()];
            for (int i = 0; i < textures.Length; i++)
            {
                var name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
                if (!t.LoadImage(r.ReadBytes(r.ReadInt32()), true)) throw new InvalidDataException($"texture {name}");
                built.Own(t);
                textures[i] = t;
            }
            var materials = new Dictionary<(Shading, int, float), Material>();
            Material MaterialFor(Shading shading, int texture, float cut)
            {
                if (materials.TryGetValue((shading, texture, cut), out var m)) return m;
                m = new Material(shading == Shading.Flower ? flower : shading == Shading.Fairy ? fairy : unlit) { name = $"Mirror {shading} {texture}" };
                if (texture >= 0) m.SetTexture("_BaseMap", textures[texture]);
                m.SetFloat("_Cutoff", cut);
                m.SetFloat("_Picture", shading == Shading.Texture ? 1 : 0);
                m.SetFloat("_Lit", shading == Shading.Lit ? 1 : 0);
                built.Own(m);
                return materials[(shading, texture, cut)] = m;
            }

            int count = r.ReadInt32();
            for (int k = 0; k < count; k++)
            {
                var name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
                var group = (Group)r.ReadByte();
                var shading = (Shading)r.ReadByte();
                int texture = r.ReadSByte();
                bool collides = r.ReadByte() == 1;
                float cut = r.ReadSingle();
                int n = r.ReadInt32();
                var mesh = new Mesh { name = name, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                built.Own(mesh);
                var vertices = Vectors<Vector3>(r, n, 12);
                mesh.SetVertices(vertices);
                mesh.SetNormals(Vectors<Vector3>(r, n, 12));
                mesh.SetColors(Vectors<Color32>(r, n, 4));
                if (shading == Shading.Texture || shading == Shading.TextureAlpha || shading == Shading.Flower)
                    mesh.SetUVs(0, Vectors<Vector2>(r, n, 8));
                if (shading == Shading.Flower || shading == Shading.Fairy)
                    mesh.SetUVs(1, Vectors<Vector4>(r, n, 16));
                int ni = r.ReadInt32();
                var tris = new int[ni];
                System.Buffer.BlockCopy(r.ReadBytes(ni * 4), 0, tris, 0, ni * 4);
                mesh.SetTriangles(tris, 0, true);
                Mesh solid = null;
                if (collides)
                {
                    solid = new Mesh { name = name + " (both sides)", indexFormat = IndexFormat.UInt32 };
                    built.Own(solid);
                    solid.SetVertices(vertices);
                    solid.SetTriangles(CampusColliders.BothSides(tris), 0, true);
                }
                if (shading == Shading.Fairy)
                    // (each light grows on the screen with its distance: kept from being culled at the edges)
                    mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size + Vector3.one * 4);

                int places = r.ReadInt32();
                var piece = new Piece { name = name, group = group };
                var parent = group == Group.Festival || group == Group.Night ? festival : stage;
                var material = MaterialFor(shading, texture, cut);
                for (int p = 0; p < Mathf.Max(1, places); p++)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(parent, true);
                    if (places > 0)
                    {
                        var m = new Matrix4x4();
                        for (int i = 0; i < 16; i++) m[i % 4, i / 4] = r.ReadSingle();
                        go.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation);
                        go.transform.localScale = m.lossyScale;
                    }
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    if (solid != null)
                    {
                        var c = go.AddComponent<MeshCollider>();
                        c.sharedMesh = solid;
                        piece.colliders.Add(c);
                    }
                    piece.objects.Add(go);
                }
                built.pieces.Add(piece);
            }
        }

        static T[] Vectors<T>(BinaryReader r, int n, int size) where T : struct =>
            System.Runtime.InteropServices.MemoryMarshal.Cast<byte, T>(new System.ReadOnlySpan<byte>(r.ReadBytes(n * size))).ToArray();
    }
}

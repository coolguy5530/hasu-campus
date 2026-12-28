using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// A hall's floor plan for the places map (CampusAtlas), drawn from its collision mesh (Local/collision_&lt;id&gt;.bin,
    /// tools/make_collision.py: the game's own geometry, cut down as the browser's floor is): its floor (faces looking up,
    /// at the floor's height) filled, and the walls and furniture standing on it (faces looking sideways, between knee and
    /// head height) drawn as lines. Seen from above, turned so `up` (a direction on the floor) is the picture's top. Drawn
    /// once each, and kept.
    /// </summary>
    public sealed class CampusFloorPlan
    {
        public Texture2D texture;
        Vector2 up, right, min, size;

        static readonly Color32 Floor = new Color32(0xdc, 0xe1, 0xec, 0xff), Wall = new Color32(0x3a, 0x43, 0x5a, 0xff);
        static readonly Dictionary<string, CampusFloorPlan> Drawn = new Dictionary<string, CampusFloorPlan>();

        /// <summary>A point in the hall's space on the picture: 0-1 across from the left, 0-1 down from the top.</summary>
        public Vector2 ToUv(Vector3 p)
        {
            var s = Screen(new Vector2(p.x, p.z));
            return new Vector2((s.x - min.x) / size.x, (s.y - min.y) / size.y);
        }

        /// <summary>Its width over its height.</summary>
        public float Aspect => size.x / size.y;

        /// <summary>Where a point on the floor (x, z) lands, across and down, in metres.</summary>
        Vector2 Screen(Vector2 xz) => new Vector2(Vector2.Dot(xz, right), -Vector2.Dot(xz, up));

        /// <summary>
        /// The plan of `stage` over `area` (x and z, m) with `up` at the top, its floor at `floorY` (its collision mesh's
        /// space), about `longSide` pixels along its longer side; null (logged) without its collision mesh.
        /// </summary>
        public static CampusFloorPlan Of(string stage, Rect area, Vector2 up, float floorY = 0, int longSide = 1400)
        {
            if (Drawn.TryGetValue(stage, out var kept)) return kept;
            var file = CampusColliders.FilePath(stage);
            if (!File.Exists(file)) { Debug.LogWarning($"[campus] no floor plan for {stage}: run tools/make_collision.py ({file})"); return null; }

            var plan = new CampusFloorPlan { up = up.normalized };
            plan.right = new Vector2(plan.up.y, -plan.up.x);
            var lo = new Vector2(float.MaxValue, float.MaxValue);
            var hi = -lo;
            foreach (var c in new[] { area.min, new Vector2(area.xMin, area.yMax), new Vector2(area.xMax, area.yMin), area.max })
            {
                var s = plan.Screen(c);
                lo = Vector2.Min(lo, s);
                hi = Vector2.Max(hi, s);
            }
            plan.min = lo;
            plan.size = hi - lo;
            float perM = longSide / Mathf.Max(plan.size.x, plan.size.y);
            int w = Mathf.CeilToInt(plan.size.x * perM), h = Mathf.CeilToInt(plan.size.y * perM);

            // (glTF space: x mirrored, as CampusColliders reads it)
            Vector3[] verts;
            uint[] tris;
            using (var r = new BinaryReader(File.OpenRead(file)))
            {
                int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32();
                verts = new Vector3[nv];
                for (int i = 0; i < nv; i++) verts[i] = new Vector3(-r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                tris = new uint[ni];
                for (int i = 0; i < ni; i++) tris[i] = r.ReadUInt32();
            }
            var px = new Color32[w * h];
            // a point's pixel, x across and y down (the texture's rows go up: Set flips them)
            Vector2 Pixel(Vector3 v) => (plan.Screen(new Vector2(v.x, v.z)) - lo) * perM;
            void Set(int x, int y, Color32 c)
            {
                if (x >= 0 && y >= 0 && x < w && y < h) px[(h - 1 - y) * w + x] = c;
            }
            var walls = new List<(Vector2, Vector2)>();
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) continue;
                float ny = Mathf.Abs(n.normalized.y);
                float low = Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - floorY, high = Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - floorY;
                if (ny > 0.7f && Mathf.Abs((a.y + b.y + c.y) / 3 - floorY) < 0.35f) Fill(Pixel(a), Pixel(b), Pixel(c), w, h, Set);
                else if (ny < 0.3f && low < 1.5f && high > 0.4f)
                {
                    Vector2 pa = Pixel(a), pb = Pixel(b), pc = Pixel(c);
                    walls.Add((pa, pb));
                    walls.Add((pb, pc));
                    walls.Add((pc, pa));
                }
            }
            // (the walls after the floor, so the floor doesn't cover them)
            foreach (var (from, to) in walls) Line(from, to, Set);
            plan.texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = $"floor plan {stage}", wrapMode = TextureWrapMode.Clamp };
            plan.texture.SetPixels32(px);
            plan.texture.Apply(false, true);
            Debug.Log($"[campus] floor plan {stage}: {w}×{h}, {tris.Length / 3} triangles, {walls.Count / 3} standing");
            return Drawn[stage] = plan;
        }

        /// <summary>A triangle filled, pixel centres inside it (either winding).</summary>
        static void Fill(Vector2 a, Vector2 b, Vector2 c, int w, int h, System.Action<int, int, Color32> set)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            float area = Edge(a, b, c);
            if (Mathf.Abs(area) < 1e-6f) return;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float e0 = Edge(b, c, p) / area, e1 = Edge(c, a, p) / area, e2 = Edge(a, b, p) / area;
                    if (e0 >= 0 && e1 >= 0 && e2 >= 0) set(x, y, Floor);
                }
        }

        static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        /// <summary>A line two pixels wide.</summary>
        static void Line(Vector2 a, Vector2 b, System.Action<int, int, Color32> set)
        {
            int steps = Mathf.CeilToInt(Vector2.Distance(a, b) * 2) + 1;
            for (int i = 0; i <= steps; i++)
            {
                var p = Vector2.Lerp(a, b, i / (float)steps);
                int x = Mathf.FloorToInt(p.x - 0.5f), y = Mathf.FloorToInt(p.y - 0.5f);
                set(x, y, Wall);
                set(x + 1, y, Wall);
                set(x, y + 1, Wall);
                set(x + 1, y + 1, Wall);
            }
        }

        /// <summary>Let the kept plans go (when the walk is destroyed).</summary>
        public static void Forget()
        {
            foreach (var p in Drawn.Values) if (p.texture) Object.Destroy(p.texture);
            Drawn.Clear();
        }
    }
}

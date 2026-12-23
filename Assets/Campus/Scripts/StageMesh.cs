using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace HasuCampus
{
    /// <summary>Batch the stage's solid colours, piping and floral ornaments into vertex-coloured
    /// geometry. Coordinates are local metres. The scenery shader draws both sides.</summary>
    sealed class StageMesh
    {
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<Color32> colours = new List<Color32>();
        readonly List<int> triangles = new List<int>();

        public Mesh Finish(string name)
        {
            var mesh = new Mesh { name = name };
            if (points.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(points);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        void Vertex(Vector3 p, int rgb)
        {
            points.Add(p);
            colours.Add(new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
        }

        void Triangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        // The first edge can have a different colour for a wash across the face.
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int colour, int to = -1)
        {
            int i = points.Count;
            Vertex(a, colour);
            Vertex(b, colour);
            Vertex(c, to < 0 ? colour : to);
            Vertex(d, to < 0 ? colour : to);
            Triangle(i, i + 1, i + 2);
            Triangle(i, i + 2, i + 3);
        }

        public void Panel(float x, float y, float z, float width, float height, int bottom, int top = -1)
        {
            var p = new Vector3(x - width / 2, y, z);
            var w = Vector3.right * width;
            var h = Vector3.up * height;
            Quad(p, p + w, p + w + h, p + h, bottom, top);
        }

        public void Box(Vector3 centre, Vector3 size, int side, int top = -1)
        {
            var p = centre - size / 2;
            var w = Vector3.right * size.x;
            var h = Vector3.up * size.y;
            var d = Vector3.forward * size.z;
            Quad(p, p + h, p + h + w, p + w, side);
            Quad(p + d, p + w + d, p + w + d + h, p + d + h, side);
            Quad(p, p + d, p + d + h, p + h, side);
            Quad(p + w, p + w + h, p + w + d + h, p + w + d, side);
            Quad(p + h, p + h + d, p + h + d + w, p + h + w, top < 0 ? side : top);
            Quad(p, p + w, p + w + d, p + d, side);
        }

        // A straight length of rail, trim or stem.
        public void Rod(Vector3 a, Vector3 b, float radius, int colour, int sides = 6)
        {
            var axis = (b - a).normalized;
            var u = Vector3.Cross(axis, Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            var v = Vector3.Cross(axis, u);
            int first = points.Count;
            for (int k = 0; k < sides; k++)
            {
                float t = k * 2 * PI / sides;
                var offset = radius * (u * Cos(t) + v * Sin(t));
                Vertex(a + offset, colour);
                Vertex(b + offset, colour);
                int i = first + k * 2, j = first + (k + 1) % sides * 2;
                Triangle(i, j, j + 1);
                Triangle(i, j + 1, i + 1);
            }
        }

        // Rosettes and roundels face the audience. The alternating outline gives each petal
        // its own facet, with the heart of the flower standing proud of its rim.
        public void Rosette(Vector3 p, float radius, int colour, int petals = 0, float height = 1)
        {
            int n = petals == 0 ? 36 : petals * 2;
            int first = points.Count;
            Vertex(p + Vector3.forward * (petals == 0 ? 0 : radius * 0.3f), colour);
            for (int k = 0; k < n; k++)
            {
                float t = k * 2 * PI / n;
                float r = petals > 0 && k % 2 == 0 ? radius * 0.58f : radius;
                Vertex(p + new Vector3(Cos(t), Sin(t) * height, 0) * r, colour);
                Triangle(first, first + 1 + k, first + 1 + (k + 1) % n);
            }
        }

        // The three round runway ends share one convex collision mesh and render mesh.
        public static Mesh RoundDeck(float radius, float height, int gold, int red)
        {
            const int count = 48;
            var m = new StageMesh();
            m.Vertex(Vector3.zero, red);
            for (int k = 0; k < count; k++)
            {
                float t = k * 2 * PI / count;
                var p = new Vector3(Cos(t), 0, Sin(t)) * radius;
                m.Vertex(p, red);
                m.Triangle(0, 1 + (k + 1) % count, 1 + k);
            }
            for (int k = 0; k < count; k++)
            {
                var a = m.points[1 + k];
                var b = m.points[1 + (k + 1) % count];
                var down = Vector3.down * height;
                m.Quad(a, b, b + down, a + down, gold, 0x9e5826);
            }
            return m.Finish("Round runway end");
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The campus from straight above for the minimap (src/campus/campusStage.ts renderMap): an orthographic view of the
    /// browser's MAP square, the gate at the bottom, drawn once into a texture without the members; ToMap puts a point
    /// on it (0-1 across from the left, 0-1 up from the bottom: a texture's UV). The places map (CampusAtlas) has one of
    /// its own over a smaller area, in more detail (RenderArea).
    /// </summary>
    public class CampusMap
    {
        /// <summary>
        /// The square (m): the walkable campus from the gate (z 57) to the outdoor stage (z 136), the track to the 2nd
        /// music hall (x ±200), seen from above the tallest roof (52 m). campusStage.ts MAP (its x is 0, so unmirrored).
        /// </summary>
        public static readonly (float x, float z, float size, float height) Square = (0f, 40f, 420f, 120f);

        public Texture2D texture;
        /// <summary>What it shows (m): its centre, and how far it runs along x and along z.</summary>
        float x = Square.x, z = Square.z, width = Square.size, depth = Square.size;

        /// <summary>
        /// Looking straight down with the gate (+z) at the bottom, the picture's right is −x here (+x in the browser's
        /// mirrored space, as its map has it), so it reads as the browser's map.
        /// </summary>
        public Vector2 ToMap(Vector3 p) =>
            new Vector2(0.5f - (p.x - x) / width, 0.5f - (p.z - z) / depth);

        /// <summary>Draw it, with `hide`'s renderers off for the picture.</summary>
        public static CampusMap Render(IEnumerable<GameObject> hide, int px = 1024) =>
            Draw(hide, Square.x, Square.z, Square.size, Square.size, px, px);

        /// <summary>The same over an area (x and z from its min to its max, m), `pxPerM` pixels to the metre.</summary>
        public static CampusMap RenderArea(IEnumerable<GameObject> hide, Rect area, float pxPerM) =>
            Draw(hide, area.center.x, area.center.y, area.width, area.height,
                Mathf.RoundToInt(area.width * pxPerM), Mathf.RoundToInt(area.height * pxPerM));

        static CampusMap Draw(IEnumerable<GameObject> hide, float cx, float cz, float width, float depth, int w, int h)
        {
            var off = new List<Renderer>();
            foreach (var g in hide)
                if (g != null)
                    foreach (var r in g.GetComponentsInChildren<Renderer>())
                        if (r.enabled) { r.enabled = false; off.Add(r); }
            var go = new GameObject("Map camera");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = depth / 2;
            cam.aspect = width / depth;
            cam.nearClipPlane = 1;
            cam.farClipPlane = Square.height + 60;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x10, 0x13, 0x1b, 255); // the browser's scene background
            go.transform.SetPositionAndRotation(new Vector3(cx, Square.height, cz), Quaternion.LookRotation(Vector3.down, Vector3.back));
            var rt = new RenderTexture(w, h, 24);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false) { name = "campus map", wrapMode = TextureWrapMode.Clamp };
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                // the browser's filter on it: brightness(1.25) saturate(0.85)
                var c = tex.GetPixels32();
                for (int i = 0; i < c.Length; i++)
                {
                    float r = c[i].r * 1.25f, gg = c[i].g * 1.25f, b = c[i].b * 1.25f;
                    float l = 0.2126f * r + 0.7152f * gg + 0.0722f * b;
                    c[i] = new Color32(Byte(l + (r - l) * 0.85f), Byte(l + (gg - l) * 0.85f), Byte(l + (b - l) * 0.85f), 255);
                }
                tex.SetPixels32(c);
                tex.Apply(false, true);
                return new CampusMap { texture = tex, x = cx, z = cz, width = width, depth = depth };
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.Destroy(go);
                rt.Release();
                Object.Destroy(rt);
                foreach (var r in off) if (r != null) r.enabled = true;
            }
        }

        static byte Byte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v), 0, 255);
    }
}

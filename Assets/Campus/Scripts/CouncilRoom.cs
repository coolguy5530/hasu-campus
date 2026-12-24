using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static UnityEngine.Vector3;

namespace HasuCampus
{
    /// <summary>M4. The game stages seven props in front of a still. Give them a common floor and tabletop
    /// in a separate scene so its lights, furniture and collision all go away together on exit.</summary>
    public sealed class CouncilRoom : MonoBehaviour
    {
        public const string Id = "council";
        public const float EntryYaw = -44;
        public static readonly Vector3 Entry = new Vector3(2.26f, 0, -2.32f);
        public static bool ByDoor(Vector3 p) => p.x > 2.42f && Mathf.Abs(p.z - Entry.z) < 1.05f;

        const string Room = "story_bg_image_043", Door = "story_bg_image_053";
        const string Table = "ppadv078_seitokaitable", Chair = "ppadv079_seitokaichair";
        const string Cookies = "ppadv084_cookiebox", Tablet = "ppadv085_tablet";
        static readonly string[] Assets = { Room, Door, Table, Chair, Cookies, Tablet };
        static string Scenario => Path.Combine(HasuPaths.Checkout, "public", "data", "scenarios", "103-ep12-part7.json");
        public static bool Available => Assets.All(BundleStore.Has) && File.Exists(Scenario);

        public static IEnumerator Load(Action ready)
        {
            var assets = new Dictionary<string, UnityEngine.Object>();
            foreach (string id in Assets)
            {
                AssetBundle bundle = null;
                yield return BundleStore.LoadGroup(id, b => bundle = b);
                if (!bundle) yield break;
                var type = id == Room || id == Door ? typeof(Texture2D) : typeof(GameObject);
                assets[id] = bundle.LoadAsset(id, type);
                if (!assets[id]) yield break;
            }

            var room = new GameObject("生徒会室").AddComponent<CouncilRoom>();
            try
            {
                var shell = new CouncilInterior(room);
                room.Furnish(shell, assets);
                shell.Build((Texture2D)assets[Room], (Texture2D)assets[Door]);
                ready();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        // After UnloadSceneAsync completes, shared CABs (in particular 078 and 079) can be released.
        public static void Release()
        {
            foreach (string asset in Assets) BundleStore.Release(asset);
        }

        readonly List<UnityEngine.Object> generated = new List<UnityEngine.Object>();

        public void Surface(Mesh mesh, Texture2D texture, bool ownTexture = false)
        {
            var part = new GameObject(mesh.name);
            part.transform.SetParent(transform, false);
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetFloat("_Cull", 0);
            material.SetTexture("_BaseMap", texture);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
            generated.Add(mesh);
            generated.Add(material);
            if (ownTexture) generated.Add(texture);
        }

        void OnDestroy()
        {
            foreach (var obj in generated) Destroy(obj);
        }

        public void Solid(Vector3 centre, Vector3 size)
        {
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
        }

        // The initial shows precede the first message on 043. stateBefore includes those shows, unlike
        // preEvents. ItemShow (5.1.0 RVA 0x4154b10) replaces all three local transforms on the prefab root.
        void Furnish(CouncilInterior shell, Dictionary<string, UnityEngine.Object> assets)
        {
            var state = JObject.Parse(File.ReadAllText(Scenario))["turns"].Select(t => t["stateBefore"])
                .First(s => (string)s["background"]?["bgId"] == Room);
            var props = state["props"].Values().Where(p => (bool)p["visible"]).ToArray();
            JToken Find(string name) => props.First(p => (string)p["id"] == name);
            static Vector3 Read(JToken v) => new Vector3((float)v[0], (float)v[1], (float)v[2]);
            static Quaternion Rotation(JToken prop) => Quaternion.Euler(Read(prop["rotation"]));
            var table = Find(Table);
            // Align the table's two occupied sides with the cabinets (+z) and windows (-x).
            var turn = Quaternion.Euler(0, 90, 0) * Quaternion.Inverse(Rotation(table));
            Vector3 Offset(JToken p, JToken origin) => turn * (Read(p["position"]) - Read(origin["position"]));

            Transform Place(JToken prop, Vector3 at)
            {
                string id = (string)prop["id"];
                var item = Instantiate((GameObject)assets[id], transform, false);
                item.name = (string)prop["alias"];
                item.transform.SetPositionAndRotation(at, turn * Rotation(prop));
                item.transform.localScale = Read(prop["scale"]);
                return item.transform;
            }

            // At the close-up's scale the tabletop is 1.16 m high. Fit the whole 078 uniformly to
            // the seated table in 044, with its legs on the carpet. The centre is open.
            var desk = Place(table, zero);
            var parts = desk.GetComponentsInChildren<MeshRenderer>();
            Bounds Extent() => parts.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            var original = Extent();
            float fit = 0.73f / original.size.y;
            desk.localScale *= fit;
            desk.position = down * (original.min.y * fit);
            var bounds = Extent();
            foreach (var part in parts.Where(p => p.name.StartsWith("table", StringComparison.Ordinal)))
            {
                var b = part.bounds;
                Solid(new Vector3(b.center.x, b.max.y / 2, b.center.z), new Vector3(b.size.x, b.max.y, b.size.z));
            }

            // Keep the tabletop pair together (including their authored separation and orientation).
            var cookies = Find(Cookies);
            var corner = Offset(cookies, table) * fit;
            corner.z -= 0.04f; // Keep the tablet's folding stand clear of the edge after fitting the table.
            corner.y = bounds.max.y;
            Place(cookies, corner);
            var tablet = Find(Tablet);
            var separation = Offset(tablet, cookies);
            separation.y = 0;
            Place(tablet, corner + separation);

            // 079 enables only semotare (the back). The story cheats the backs towards the
            // camera. Slide each row up to its table edge, retaining spacing along the row.
            var chairs = props.Where(p => (string)p["id"] == Chair).ToArray();
            var middle = chairs.First(c => (string)c["alias"] == "seitokaichair02");
            foreach (var prop in chairs)
            {
                var delta = Offset(prop, middle);
                var back = Place(prop, zero);
                bool end = (back.rotation * right).z < -0.5f;
                back.position = end
                    ? new Vector3(corner.x + 0.18f, 0.36f, bounds.max.z + 0.51f)
                    : new Vector3(bounds.min.x - 0.51f, 0.36f, delta.z);
                shell.Seat(back.position, back.rotation);
            }
        }
    }
}

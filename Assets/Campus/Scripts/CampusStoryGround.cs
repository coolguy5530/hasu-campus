using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HasuCampus
{
    /// <summary>
    /// The story's courtyard and gate sets laid on stage 38 (the user, 2026-12-28: one campus, no separate story areas):
    /// the story's courtyard (ppadv139/153/154) is stage 38's lit main ground in front of the school, drawn in far more
    /// detail, and its gate (ppadv164/165/166) the gate road; each version of a set shares its frame. The December gate
    /// the story uses (ppadv167) is stage 38's own geometry, at stage 38's own origin (its 13 shared meshes: no offset), so
    /// at Halloween and in December stage 38's gate stays. Where the others stand on stage 38 was fitted from our
    /// exports (docs/data-not-from-the-dump.md): the gate set by ICP on stage 38's school front, gate road and ground (no
    /// turn, 87% of its points within 1 m, 0.39 m RMS), the courtyard set by ICP on the gate set's school and ground,
    /// then through it (86% of its points within 1 m of stage 38).
    ///
    /// Each laid set stands in for stage 38's pieces under it (UnderCourtyard, UnderGate, hidden) and hides its own pieces
    /// that are the other's (a set's `hide`: the gate set models the courtyard side coarsely and rings it with far trees, the
    /// courtyard set has a row of the avenue's trees). The game's meshes can't be cut (Unity keeps them on the GPU only), so the split is by whole
    /// pieces. The versions follow the season and the K clock's hour (VersionsOf). A day or evening courtyard brings its
    /// sky: the set's dome, scaled to take in the whole walk, and stage 38's night sky, its far scenery, snow and fog off;
    /// a night one keeps stage 38's sky. Stage 38's colliders come cut the same way (make_collision.py: collision_38_base,
    /// collision_38_gate, and each set's collision_&lt;id&gt;_campus without its hidden pieces).
    /// </summary>
    public sealed class CampusStoryGround
    {
        /// <summary>The logical places CampusSeason resolves to each season's version.</summary>
        public const string Courtyard = "story_courtyard", Gate = "story_gate";

        sealed class Frame
        {
            public Vector3 at;
            public float yaw;
            /// <summary>The set's own pieces the walk hides (paths under its scene root), as make_collision.py's CAMPUS_HIDE.</summary>
            public string[] hide;
        }

        // (Unity's space: the fitted glTF transforms with x mirrored)
        static readonly Frame CourtyardFrame = new Frame { at = new Vector3(35.532f, -4.497f, 35.865f), yaw = 77.351f, hide = new[] { "trees/tree_big" } };
        static readonly Frame GateFrame = new Frame { at = new Vector3(-0.057f, -1.268f, 6.174f), yaw = 0f, hide = new[] { "shcool", "watari", "trees/tree", "trees/tree_far" } };

        /// <summary>Stage 38's pieces the courtyard set stands in for: (group under Sc_bg038_Gakuen_all_00, name; null for the whole group).</summary>
        static readonly (string group, string name)[] UnderCourtyard =
        {
            ("ground", "Ground_main"), ("ground", "Ground_main_kaidan"), ("ground", "Ground_main_nakaniwa"), ("ground", "Ground_main_Snow"),
            ("kousya", null), ("snow_kousya", null),
            ("prop", "bush"), ("prop", "polelight_plane"), ("prop", "tesuri"), ("prop", "tree_cross"), ("prop", "ueki_plane"),
            ("tyuukei", "06_watarirouka"), ("enkei", "tree_flat"),
        };

        /// <summary>And the gate set: the gate road, its trees, lights and snow, and the ground out to the gate.</summary>
        static readonly (string group, string name)[] UnderGate =
        {
            ("seimon", null), ("snow_seimon", null), ("prop", "seimon_bush"), ("ground", "Ground_outfield_seimon"),
        };

        /// <summary>The December event's dressing on the gate road (stage 38's roots), off where a gate set is laid.</summary>
        static readonly string[] GateDressing = { "Densyoku_2512", "VFX_pale_light_Gakuen" };

        /// <summary>Stage 38's night under a set's day or evening sky: its sky, its snow (roots) and its far scenery (a group).</summary>
        static readonly string[] NightSky = { "Sky_Moon", "SkyEffectSet2512", "pt_Snow" };
        const string FarScenery = "enkei";

        /// <summary>How much the courtyard's sky dome (147.5 m across, round the set) is scaled to take in the whole walk.</summary>
        const float SkyScale = 3f;

        const string StageRoot = "Sc_bg038_Gakuen_all_00";

        /// <summary>The courtyard's version laid, and the gate's (null: stage 38's own).</summary>
        public string CourtyardId { get; private set; }
        public string GateId { get; private set; }
        /// <summary>Whether the courtyard's sky is up (day or evening) instead of stage 38's night.</summary>
        public bool DaySky { get; private set; }
        /// <summary>The sets in the campus scene, and their colliders (with stage 38's gate pieces when it's its own).</summary>
        public GameObject Root { get; private set; }
        public GameObject Collision { get; private set; }
        /// <summary>Stage 38's own colliders under the sets (collision_38_under), up instead while a show steps the sets aside.</summary>
        public GameObject Stage38Collision { get; private set; }
        /// <summary>Stage 38's renderers hidden under the sets.</summary>
        public int HiddenCount { get; private set; }
        /// <summary>The sets' sky domes (the minimap is drawn without them).</summary>
        public GameObject[] Skies { get; private set; } = Array.Empty<GameObject>();
        /// <summary>Which versions are laid ("ppadv139_courtyard/ppadv164_schoolgate_spring", the gate "38" when it's stage 38's).</summary>
        public string Key => $"{CourtyardId}/{GateId ?? CampusSeason.Campus38}";

        /// <summary>
        /// The versions a season lays at an hour of the school day (the user, 2026-12-29: the K clock picks day, evening or
        /// night, CampusDaylight.MoodOf; the month the season's sets): the courtyard's by the hour (day for Morning and Lunch,
        /// evening for After school, night for Night); the gate's (null: stage 38's own) by day or evening the spring gate in
        /// April and March, stage 38's own snowy gate in December and February, the normal gate otherwise, and at night the
        /// snow-night gate in February, stage 38's own otherwise (the story's 105期12月 gate, 167, is stage 38's geometry).
        /// </summary>
        public static (string courtyard, string gate) VersionsOf(CampusSeason.Season season, CampusSchedule.DaySlot slot)
        {
            var hour = CampusDaylight.MoodOf(slot);
            string courtyard = hour == CampusDaylight.Mood.Night ? "ppadv154_courtyard_night"
                : hour == CampusDaylight.Mood.Dusk ? "ppadv153_courtyard_evening" : "ppadv139_courtyard";
            string gate = hour == CampusDaylight.Mood.Night
                ? (season == CampusSeason.Season.WinterFeb ? "ppadv166_schoolgate_snow_night" : null)
                : season switch
                {
                    CampusSeason.Season.Spring or CampusSeason.Season.SpringMar => "ppadv164_schoolgate_spring",
                    CampusSeason.Season.WinterDec or CampusSeason.Season.WinterFeb => null,
                    _ => "ppadv165_schoolgate_normal",
                };
            return (courtyard, gate);
        }

        /// <summary>Which versions a season lays at an hour, as Key has them.</summary>
        public static string KeyOf(CampusSeason.Season season, CampusSchedule.DaySlot slot)
        {
            var (courtyard, gate) = VersionsOf(season, slot);
            return $"{courtyard}/{gate ?? CampusSeason.Campus38}";
        }

        /// <summary>
        /// Whether the story ground can be laid here: stage 38's cut collider (make_collision.py) and the season's sets in the
        /// manifest with theirs. Without it the campus is stage 38 alone, as before.
        /// </summary>
        public static bool Available(CampusSeason.Season season, CampusSchedule.DaySlot slot)
        {
            var (courtyard, gate) = VersionsOf(season, slot);
            // (the web player has the sets' colliders only once fetched, in Lay: WebFiles lists them lazy)
            bool Here(string id) => HasuPaths.Web || System.IO.File.Exists(CampusColliders.FilePath(id));
            return System.IO.File.Exists(CampusColliders.FilePath("38_base")) && Here("38_under")
                && BundleStore.Has(courtyard) && Here(courtyard + "_campus")
                && (gate == null ? Here("38_gate")
                    : BundleStore.Has(gate) && Here(gate + "_campus") && (HasuPaths.Web || System.IO.File.Exists(GroundPath(gate))));
        }

        /// <summary>The colliders a laying reads besides stage 38's cut one: each set's as laid, or stage 38's own gate.</summary>
        static string[] Colliders(string courtyard, string gate) => new[] { courtyard + "_campus", gate != null ? gate + "_campus" : "38_gate" };

        /// <summary>
        /// Lay the season's sets in the campus scene (their bundles go with it) and their colliders under `collisionParent`
        /// (the campus's, kept between visits); null through `done` if a set didn't load, the campus left as stage 38.
        /// </summary>
        public static IEnumerator Lay(Scene campus, CampusSeason.Season season, CampusSchedule.DaySlot slot, Transform collisionParent, Action<CampusStoryGround> done)
        {
            var (courtyardId, gateId) = VersionsOf(season, slot);
            var ground = new CampusStoryGround { CourtyardId = courtyardId, GateId = gateId, DaySky = CampusDaylight.MoodOf(slot) != CampusDaylight.Mood.Night };
            GameObject courtyard = null, gate = null;
            yield return Instance(courtyardId, campus, g => courtyard = g);
            if (gateId != null) yield return Instance(gateId, campus, g => gate = g);
            if (courtyard == null || (gateId != null && gate == null))
            {
                Debug.LogWarning($"[campus] the story ground ({courtyardId}, {gateId ?? "stage 38's gate"}) didn't load: stage 38 alone");
                if (courtyard != null) UnityEngine.Object.Destroy(courtyard);
                if (gate != null) UnityEngine.Object.Destroy(gate);
                done(null);
                yield break;
            }

            var was = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(campus);
            ground.Root = new GameObject("Story ground");
            SceneManager.SetActiveScene(was);
            Put(courtyard, CourtyardFrame, ground.Root.transform);
            if (gate != null)
            {
                Put(gate, GateFrame, ground.Root.transform);
                if (HasuPaths.Web) yield return WebFiles.Ensure($"project/Local/ground_{gateId}.bin");
                if (!ground.CutGround(gate, out var why))
                {
                    Debug.LogWarning($"[campus] the story ground ({courtyardId}, {gateId}) didn't load: {why}; stage 38 alone");
                    ground.Destroy();
                    done(null);
                    yield break;
                }
            }

            // the colliders first (a set without one isn't laid): each set's as laid, at its frame; stage 38's own gate
            // pieces where no gate set is laid
            var colliders = Colliders(courtyardId, gateId);
            if (HasuPaths.Web) foreach (var id in colliders.Append("38_under")) yield return CampusColliders.Fetch(id);
            ground.Collision = new GameObject("Story ground collision");
            ground.Collision.transform.SetParent(collisionParent, false);
            var reports = new List<string>();
            ground.Stage38Collision = CampusColliders.Load("38_under", false, out var underReport);
            if (ground.Stage38Collision != null)
            {
                ground.Stage38Collision.transform.SetParent(collisionParent, false);
                ground.Stage38Collision.SetActive(false);
            }
            else reports.Add(underReport);
            if (ground.Stage38Collision == null
                || !AddCollider(ground.Collision.transform, colliders[0], CourtyardFrame, reports)
                || !AddCollider(ground.Collision.transform, colliders[1], gateId != null ? GateFrame : null, reports))
            {
                Debug.LogWarning($"[campus] the story ground's colliders didn't load ({string.Join("; ", reports)}): stage 38 alone");
                ground.Destroy();
                done(null);
                yield break;
            }

            // the sky: the courtyard's by day or evening (scaled round the walk), else stage 38's; never the gate's
            var courtyardSky = Top(courtyard).Find("sky");
            var gateSky = gate != null ? Top(gate).Find("sky") : null;
            ground.Skies = new[] { courtyardSky, gateSky }.Where(t => t != null).Select(t => t.gameObject).ToArray();
            if (courtyardSky != null)
            {
                courtyardSky.gameObject.SetActive(ground.DaySky);
                if (ground.DaySky) courtyardSky.localScale *= SkyScale;
            }
            if (gateSky != null) gateSky.gameObject.SetActive(false);

            // stage 38's pieces under the sets
            var roots = campus.GetRootGameObjects();
            var under = new List<(string group, string name)>(UnderCourtyard);
            if (gate != null) under.AddRange(UnderGate);
            if (ground.DaySky) under.Add((FarScenery, null));
            foreach (var r in roots.Where(r => r.name == StageRoot).SelectMany(r => r.GetComponentsInChildren<Renderer>()))
                if (r.enabled && PieceOf(r.transform) is var piece && piece.group != null
                    && under.Any(u => u.group == piece.group && (u.name == null || u.name == piece.name)))
                    ground.stage38.Add(r);
            var offRoots = (gate != null ? GateDressing : Array.Empty<string>()).Concat(ground.DaySky ? NightSky : Array.Empty<string>());
            ground.stage38Roots.AddRange(roots.Where(r => r.activeSelf && offRoots.Contains(r.name)));
            foreach (var r in ground.stage38Roots.SelectMany(g => g.GetComponentsInChildren<Renderer>()).Where(r => r.enabled)) ground.underRoots.Add(r);
            ground.HiddenCount = ground.stage38.Count + ground.stage38Roots.Count;
            ground.fog = RenderSettings.fog;
            ground.Apply(true);
            int hidden = ground.HiddenCount;
            Debug.Log($"[campus] story ground: {courtyardId} and {gateId ?? "stage 38's gate"} ({(ground.DaySky ? "their sky" : "stage 38's night")}), " +
                $"{hidden} of stage 38's pieces hidden; {string.Join("; ", reports)}");
            done(ground);
        }

        readonly List<Renderer> stage38 = new List<Renderer>();
        readonly List<GameObject> stage38Roots = new List<GameObject>();

        /// <summary>The renderers showing under the roots the sets put away, as they were when the sets were laid.</summary>
        readonly HashSet<Renderer> underRoots = new HashSet<Renderer>();

        /// <summary>Whether one of stage 38's renderers that showed is hidden under the sets (or under a root they put away).</summary>
        public bool Hides(Renderer r) => stage38.Contains(r) || underRoots.Contains(r);
        bool fog, shown;

        /// <summary>
        /// Whether the sets are up, or stage 38 as it was (its pieces, night sky and fog back): the campus's shows step them
        /// aside while they play (StepsAsideFor), as their cameras and light were made on stage 38, and stage 38's colliders
        /// under them come back with them (a walkable show's crowd stands on what's drawn).
        /// </summary>
        public bool Shown
        {
            get => shown;
            set { if (value != shown) Apply(value); }
        }

        /// <summary>
        /// Whether a show on the campus plays on stage 38 as it was: all but Hana Sakeba, which hides the whole campus itself
        /// for its day (the story's school yard: HanaSakebaPerformance) and gives back what it hid.
        /// </summary>
        public static bool StepsAsideFor(IPerformanceShow show) => show != null && !(show is HanaSakebaPerformance);

        void Apply(bool show)
        {
            shown = show;
            if (Root != null) Root.SetActive(show);
            // (the floor she stands on in a show's crowd is the one drawn)
            if (Collision != null) Collision.SetActive(show);
            if (Stage38Collision != null) Stage38Collision.SetActive(!show);
            Physics.SyncTransforms();
            foreach (var r in stage38) if (r != null) r.enabled = !show;
            foreach (var g in stage38Roots) if (g != null) g.SetActive(!show);
            if (DaySky) RenderSettings.fog = !show && fog;
        }

        /// <summary>The sets and their colliders gone (the scene's renderers come back with the scene: it's reloaded).</summary>
        public void Destroy()
        {
            foreach (var m in cutMeshes) if (m != null) UnityEngine.Object.Destroy(m);
            cutMeshes.Clear();
            if (Root != null) UnityEngine.Object.Destroy(Root);
            foreach (var col in new[] { Collision, Stage38Collision })
                if (col != null)
                {
                    foreach (var c in col.GetComponentsInChildren<MeshCollider>(true)) UnityEngine.Object.Destroy(c.sharedMesh);
                    UnityEngine.Object.Destroy(col);
                }
            Root = Collision = Stage38Collision = null;
        }

        readonly List<Mesh> cutMeshes = new List<Mesh>();

        static string GroundPath(string gate) => HasuPaths.Local($"ground_{gate}.bin");

        /// <summary>
        /// A gate set's ground pieces (its lawns, roads, paving and the snow on them) drawn from their cut copies instead
        /// (make_collision.py's cut_ground: without their triangles over the courtyard set's ground, where they lie up to
        /// 0.8 m above its banks and steps), with the pieces' own materials: the game's shader takes its lightmap as a
        /// material texture through the second UV set, so the copies draw as the pieces do. False if they can't be read.
        /// </summary>
        bool CutGround(GameObject gate, out string why)
        {
            why = null;
            var file = GroundPath(gate.name);
            if (!System.IO.File.Exists(file)) { why = $"no {file}: run tools/make_collision.py"; return false; }
            try { return ReadCutGround(gate, file); }
            catch (Exception e) when (e is System.IO.IOException || e is ArgumentException || e is OverflowException)
            {
                // (half written, or from an older make_collision.py: stage 38 alone, as without it)
                why = $"{file} didn't read ({e.GetType().Name}: {e.Message}): run tools/make_collision.py again";
                foreach (var m in cutMeshes) if (m != null) UnityEngine.Object.Destroy(m);
                cutMeshes.Clear();
                return false;
            }
        }

        bool ReadCutGround(GameObject gate, string file)
        {
            var top = Top(gate);
            var copies = new List<(Renderer original, Mesh mesh, Transform piece)>();
            using var r = new System.IO.BinaryReader(System.IO.File.OpenRead(file));
            int pieces = (int)r.ReadUInt32();
            for (int p = 0; p < pieces; p++)
            {
                var path = System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
                int subs = (int)r.ReadUInt32();
                var verts = new List<Vector3>();
                var normals = new List<Vector3>();
                var uv0 = new List<Vector2>();
                var uv1 = new List<Vector2>();
                var tris = new List<int[]>();
                for (int s = 0; s < subs; s++)
                {
                    int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32(), first = verts.Count;
                    for (int i = 0; i < nv; i++)
                    {
                        // (glTF space: x mirrored here, and each triangle turned round)
                        verts.Add(new Vector3(-r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                        normals.Add(new Vector3(-r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                        uv0.Add(new Vector2(r.ReadSingle(), r.ReadSingle()));
                        uv1.Add(new Vector2(r.ReadSingle(), r.ReadSingle()));
                    }
                    var t = new int[ni];
                    for (int i = 0; i < ni; i += 3)
                    {
                        t[i] = first + (int)r.ReadUInt32();
                        t[i + 2] = first + (int)r.ReadUInt32();
                        t[i + 1] = first + (int)r.ReadUInt32();
                    }
                    tris.Add(t);
                }
                var piece = top.Find(path);
                var original = piece != null ? piece.GetComponent<Renderer>() : null;
                if (original == null) { Debug.LogWarning($"[campus] {gate.name}: no {path} to cut"); continue; }
                var mesh = new Mesh { name = $"{path} (cut)", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                cutMeshes.Add(mesh);
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv0);
                mesh.SetUVs(1, uv1);
                mesh.subMeshCount = tris.Count;
                for (int s = 0; s < tris.Count; s++) mesh.SetTriangles(tris[s], s);
                mesh.RecalculateBounds();
                copies.Add((original, mesh, piece));
            }
            // (only once the whole file has read: a half-read one leaves the set as it was)
            foreach (var (original, mesh, piece) in copies)
            {
                var copy = new GameObject($"{piece.name} (cut)") { layer = piece.gameObject.layer };
                copy.transform.SetParent(gate.transform, false);
                copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                copy.AddComponent<MeshRenderer>().sharedMaterials = original.sharedMaterials;
                original.enabled = false;
            }
            return true;
        }

        static IEnumerator Instance(string id, Scene owner, Action<GameObject> done)
        {
            AssetBundle bundle = null;
            yield return BundleStore.LoadGroup(id, b => bundle = b, owner);
            var prefab = bundle == null ? null : bundle.LoadAsset<GameObject>(id)
                ?? bundle.GetAllAssetNames().Select(n => bundle.LoadAsset<GameObject>(n)).FirstOrDefault(g => g != null);
            if (prefab == null) { done(null); yield break; }
            var go = UnityEngine.Object.Instantiate(prefab);
            go.name = id;
            foreach (var c in go.GetComponentsInChildren<Camera>(true)) c.gameObject.SetActive(false);
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
            done(go);
        }

        static void Put(GameObject set, Frame frame, Transform parent)
        {
            set.transform.SetParent(parent, false);
            set.transform.SetPositionAndRotation(frame.at, Quaternion.Euler(0, frame.yaw, 0));
            var top = Top(set);
            foreach (var path in frame.hide)
            {
                var t = top.Find(path);
                if (t != null) t.gameObject.SetActive(false);
                else Debug.LogWarning($"[campus] {set.name}: no {path} to hide");
            }
        }

        static bool AddCollider(Transform parent, string id, Frame frame, List<string> reports)
        {
            var col = CampusColliders.Load(id, false, out var report);
            reports.Add(report);
            if (col == null) return false;
            col.transform.SetParent(parent, false);
            if (frame != null) col.transform.SetPositionAndRotation(frame.at, Quaternion.Euler(0, frame.yaw, 0));
            return true;
        }

        /// <summary>A set's scene root (Sc_ppadv000_Courtyard, …), under the prefab's: the paths of its pieces start there.</summary>
        static Transform Top(GameObject set) => set.transform.childCount > 0 ? set.transform.GetChild(0) : set.transform;

        /// <summary>A stage 38 renderer's (group, name): Sc_bg038_Gakuen_all_00/Sc_bg038_Gakuen_all_00/&lt;group&gt;/&lt;name&gt;/….</summary>
        static (string group, string name) PieceOf(Transform t)
        {
            var chain = new List<Transform>();
            for (var p = t; p != null; p = p.parent) chain.Add(p);
            chain.Reverse();
            for (int i = 0; i + 3 < chain.Count; i++)
                if (chain[i].name == StageRoot && chain[i + 1].name == StageRoot) return (chain[i + 2].name, chain[i + 3].name);
            // (a renderer on the group itself)
            for (int i = 0; i + 2 < chain.Count; i++)
                if (chain[i].name == StageRoot && chain[i + 1].name == StageRoot) return (chain[i + 2].name, chain[i + 2].name);
            return (null, null);
        }
    }
}

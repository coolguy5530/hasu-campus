using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace HasuCampus
{
    /// <summary>
    /// Every place the walk can load (M4, docs/campus-roadmap.md): stage 38 (the campus, with the story's courtyard and
    /// gate sets laid on it: CampusStoryGround), the eleven members' rooms
    /// (CampusRooms.All), the story rooms (CampusRooms.Story: the school's and the dorm's hallways, #54, and the council room), the music halls' dated versions and the
    /// With×MEETS club room and studio (whole scenes, 3d_stage_NN; names as the masterdata's livelocations
    /// has them), and the story's 3D sets behind the campus's and the hubs' doors (ppadv prefabs; names as the character
    /// viewer's story sets, hasu-web-reader's src/characters/storySets.ts), and the off-campus Fes×LIVE venues' stage scenes
    /// (M17e: in Places' list, beside the campus map; HallConcerts.Venues).
    ///
    /// A story set stands where the story shows it about its characters: SpawnStorySet puts its root at the origin, and
    /// she starts where the story's characters stand while it's shown (storySets.ts
    /// `stand`, their median position, taken into the set's frame: R(−turn)·(stand − at)), facing the way the story's
    /// camera looks at them (−turn), so the camera over her shoulder sees the set as the story frames it.
    /// </summary>
    public static class CampusPlaces
    {
        /// <summary>A Unity scene (3d_stage_NN), a story set (a ppadv prefab), a story room (built), or a minigame's own place (M10).</summary>
        public enum PlaceKind { StageScene, StorySet, StoryRoom, Minigame }

        public sealed class PlaceDef
        {
            public string id, ja, en;
            public PlaceKind kind;
            /// <summary>Whether its collider is the camera's only (a room the camera stays inside), not the campus's way.</summary>
            public bool forCamera;
            /// <summary>Where she starts in it (world, the set at the origin) and facing (degrees).</summary>
            public Vector3 spawn;
            public float spawnYaw;
            public bool isMemberRoom;
            /// <summary>Where its way out leads (a logical place: the campus, a hall, the club room), or null for the campus.</summary>
            public string parent;
            /// <summary>
            /// Where its way out stands, where it isn't the usual spot (CampusDoors.ExitAt): the off-campus venues', on their
            /// floor right there (not moved to the nearest open floor, which could be in Start performance's reach).
            /// </summary>
            public Vector3? exitAt;
            /// <summary>The scene's objects (by name) the walk hides when it loads: a set the songs never show.</summary>
            public string[] hide;
            /// <summary>A piece of a story set the walk adds to the scene where that set has it (Borrow): (set, object's name).</summary>
            public (string set, string piece)? borrow;
            /// <summary>An off-campus Fes×LIVE venue (M17e): Places lists it beside the campus map (no door leads there).</summary>
            public bool isVenue;
        }

        public sealed class MenuEntry
        {
            public string logicalId, en, ja;
            public bool isSeasonal;
        }

        public struct StorySetResult
        {
            public bool ok;
            public string error, report;
            public Scene scene;
            public GameObject collider;
        }

        static readonly Dictionary<string, PlaceDef> ById = new Dictionary<string, PlaceDef>();
        static readonly List<MenuEntry> MenuEntries = new List<MenuEntry>();

        static CampusPlaces()
        {
            Stage("38", "学校前2512", "Campus", false, null);
            // the 1st music hall (音楽堂) and the 2nd (八重咲ステージ), by season (CampusSeason); 31 is the 2nd's With×MEETS version
            Stage("01", "音楽堂ライブステージ", "1st music hall", false, Campus);
            Stage("18", "音楽堂ライブステージ(秋装飾Ver)", "1st music hall, autumn", false, Campus);
            Stage("19", "音楽堂ライブステージ(ハロウィン)", "1st music hall, Halloween", false, Campus);
            Stage("22", "音楽堂ライブステージ(プロジェクションマッピング)", "1st music hall, projection mapping", false, Campus);
            Stage("25", "音楽堂ライブステージ(冬装飾Ver)", "1st music hall, winter", false, Campus);
            Stage("26", "八重咲ステージ", "2nd music hall", false, Campus);
            Stage("33", "八重咲ステージ2504", "2nd music hall, 2025-04", false, Campus);
            Stage("35", "八重咲ステージ2506", "2nd music hall, 2025-06", false, Campus);
            Stage("37", "八重咲ステージ2510", "2nd music hall, 2025-10", false, Campus);
            Stage("39", "八重咲ステージ2603", "2nd music hall, 2026-03", false, Campus);
            Stage("31", "八重咲ステージ_with用", "2nd music hall (With×MEETS)", false, Campus);
            Stage("03", "部室", "Club room", true, Campus);
            // The club room's back (z 3.9 to 6.4): the stream's camera films from there, so 03 leaves it out, but the
            // story's club room (ppadv101) stands the game's own back piece on the same room (Sc_bg004_Schoolroom, at the
            // same place): the back wall, its curtains, the shelf, desk, mirror, boxes, bin and locker before it.
            ById["03"].borrow = ("ppadv101_clubroom", "Art_pp019_BackFurnitureA");
            Stage("24", "撮影スタジオ", "Studio", true, "03");
            // M17e: the off-campus Fes×LIVE venues (HallConcerts.Venues; names as livelocations has them), each its own stage
            // scene, reached from Places (the user's decision, 2026-12-27: its list, beside the campus map). She arrives behind the
            // audience on the centre line, facing the stage as the Stand camera does (yaw 180), a few steps from where Start
            // performance is (HallConcerts' reach), and its way back to the campus is a white disc behind her; both picked on
            // the floor of Local/collision_NN.bin (2026-12-27; docs/data-not-from-the-dump.md). The dome's post-show dressing
            // (Sc_bg030_AkibaDome_AfterMC), drawn over its show set in the same places, is hidden: the browser shows it only in
            // the exhibition's AFTER talk, never in a song (its venueSets.ts).
            Venue("21", "金沢城公園特設ステージ", "Kanazawa Castle Park", new Vector3(0, -1.23f, 19f), new Vector3(0, -1.23f, 21f));
            // (the library's audience fills its bowl's floor up to the stepped seating behind it, so she arrives in the
            // centre aisle just behind the audience and its disc stands at the head of the next aisle, 4.4 m to the side)
            Venue("23", "石川県立図書館特設ステージ", "Prefectural library", new Vector3(0, -1.28f, 12.3f), new Vector3(4.4f, -1.28f, 12.3f));
            Venue("04", "卯辰山公園ふれあい広場ステージ", "Mt. Utatsu", new Vector3(0, -1.27f, 20.5f), new Vector3(0, -1.27f, 22.5f));
            Venue("02", "金沢駅東広場(鼓門)", "Kanazawa Station east plaza", new Vector3(0, -1.26f, 20.5f), new Vector3(0, -1.26f, 22.5f));
            Venue("30", "ドーム", "The dome", new Vector3(0, -1.8f, 54f), new Vector3(-3f, -1.8f, 55.5f), "Sc_bg030_AkibaDome_AfterMC");
            Venue("36", "徳光海岸2508", "Tokumitsu beach", new Vector3(0, -1.21f, 16f), new Vector3(0, -1.2f, 18f));
            foreach (var r in CampusRooms.All)
                Add(new PlaceDef { id = r.id, ja = r.ja, en = r.en, kind = PlaceKind.StageScene, forCamera = true, isMemberRoom = true, parent = r.exitTo });
            foreach (var r in CampusRooms.Story)
                Add(new PlaceDef { id = r.id, ja = r.ja, en = r.card ?? r.en, kind = PlaceKind.StoryRoom, spawn = r.entry, spawnYaw = r.yaw, parent = r.exitTo });

            // storySets.ts: name, then spawn = R(−turn)·(stand − at) and yaw = −turn, worked out from its at, turn, stand.
            // The school's are behind doors in its 2F hallway, the dorm's in its corridor (CampusDoors), the club's in 03. The lesson room is
            // the story's (ppadv131; ppadv138 is the same set again), not With×MEETS 07, the same room as the stream films it:
            // a room's complete version, not its stream one (the user, 2026-12-30; CLAUDE.md).
            string school = CampusHallway.School, dorm = CampusHallway.Dorm;
            // (the hall is the 1st music hall's building, empty and dressed as the story has it: kept as a place of its own,
            // the user's decision, 2026-12-30)
            Story("ppadv141_hall", "Hall", new Vector3(0.07f, 2.75f, 21.70f), 180, true, school);
            Story("ppadv161_classroom", "Classroom", new Vector3(2.00f, 0f, 0.15f), 270, true, school);
            Story("ppadv169_rooftop_night", "Rooftop, night", new Vector3(0f, 0f, 2.25f), 180, false, school);
            Story("ppadv101_clubroom", "Club room (story)", new Vector3(0f, -0.15f, 1.75f), 180, true, "03");
            Story("ppadv131_lessonroom", "Lesson room", new Vector3(0f, 0f, 1.00f), 180, true, "03");
            Story("ppadv171_lounge", "Lounge", new Vector3(-3.90f, 0.20f, 4.50f), 180, true, dorm);
            Story("ppadv180_lounge_night", "Lounge, night", new Vector3(-2.20f, 0f, 1.15f), 180, true, dorm);
            Story("ppadv111_bath", "Bath", new Vector3(1.98f, -0.90f, -5.00f), 180, true, dorm);
            // (the story's gate and courtyard sets aren't places of their own: they're laid on the campus, CampusStoryGround)

            // M10's minigames (CampusMinigame): tea in the club room (TeaParty builds it from 104-ep13-part11), reached from the club room (03)
            Add(new PlaceDef { id = TeaParty.PlaceId, ja = "部室・お茶", en = "Tea in the club room", kind = PlaceKind.Minigame, parent = "03" });
            // and carrying boxes into Kaho's room (BoxParty, from 104-ep1-part17), reached from the dorm corridor
            Add(new PlaceDef { id = BoxParty.PlaceId, ja = "花帆の部屋・引っ越し", en = "Boxes into Kaho's room", kind = PlaceKind.Minigame, parent = CampusHallway.Dorm });
            // and fishing from 蓮ノ湖's pier (FishParty: the lake from the 蓮を散歩 mirror), reached from the campus
            Add(new PlaceDef { id = FishParty.PlaceId, ja = "蓮ノ湖・釣り", en = "Fishing at Lake Hasu", kind = PlaceKind.Minigame, parent = Campus });
            // and rafting across it (RaftParty), from beside the fishing's disc
            Add(new PlaceDef { id = RaftParty.PlaceId, ja = "蓮ノ湖・いかだ", en = "Rafting across Lake Hasu", kind = PlaceKind.Minigame, parent = Campus });

            // the logical places' names and their Japanese, as Places' map shows them (CampusAtlas), and their seasons
            AddMenu("school_hall", "Hall", "ppadv141_hall");
            AddMenu("classroom", "Classroom", "ppadv161_classroom");
            AddMenu("rooftop", "Rooftop, night", "ppadv169_rooftop_night");
            AddMenu("ongakudou", "1st music hall", "音楽堂ライブステージ");
            AddMenu("dainiongakudou", "2nd music hall", "八重咲ステージ");
            AddMenu("31", "2nd music hall (With×MEETS)", "八重咲ステージ_with用");
            AddMenu("03", "Club room", "部室");
            AddMenu("24", "Studio", "撮影スタジオ");
            AddMenu("story_clubroom", "Club room (story)", "ppadv101_clubroom");
            AddMenu("lesson_room", "Lesson room", "レッスンルーム"); // (the game's name for the room, livelocations 07)
            AddMenu(TeaParty.PlaceId, "Tea in the club room", "部室・お茶");
            AddMenu(BoxParty.PlaceId, "Boxes into Kaho's room", "花帆の部屋・引っ越し");
            AddMenu(FishParty.PlaceId, "Fishing at Lake Hasu", "蓮ノ湖・釣り");
            AddMenu(RaftParty.PlaceId, "Rafting across Lake Hasu", "蓮ノ湖・いかだ");
            AddMenu("dorm_lounge", "Dorm lounge", "寮");
            AddMenu("dorm_bath", "Bath", "ppadv111_bath");
        }

        const string Campus = CampusBootstrap.Campus;

        static void Add(PlaceDef def) => ById[def.id] = def;

        static void Stage(string id, string ja, string en, bool forCamera, string parent) =>
            Add(new PlaceDef { id = id, ja = ja, en = en, kind = PlaceKind.StageScene, forCamera = forCamera, parent = parent });

        static void Venue(string id, string ja, string en, Vector3 spawn, Vector3 exit, params string[] hide) =>
            Add(new PlaceDef
            {
                id = id, ja = ja, en = en, kind = PlaceKind.StageScene, spawn = spawn, spawnYaw = 180, parent = Campus,
                exitAt = exit, hide = hide, isVenue = true,
            });

        /// <summary>The off-campus Fes×LIVE venues (M17e), in the order of their concerts' dates.</summary>
        public static IEnumerable<PlaceDef> Venues => HallConcerts.Venues.Select(v => Of(v.Place)).Where(d => d != null);

        static void Story(string id, string en, Vector3 spawn, float yaw, bool forCamera, string parent) =>
            Add(new PlaceDef { id = id, ja = id, en = en, kind = PlaceKind.StorySet, forCamera = forCamera, spawn = spawn, spawnYaw = yaw, parent = parent });

        static void AddMenu(string logicalId, string en, string ja) =>
            MenuEntries.Add(new MenuEntry { logicalId = logicalId, en = en, ja = ja, isSeasonal = CampusSeason.IsSeasonal(logicalId) });

        public static IReadOnlyList<MenuEntry> Menu => MenuEntries;

        /// <summary>
        /// Whether a place's data is here: the lake's minigames need Local/lake.bin (from the private mirror backup,
        /// tools/make_lake.py; the Mac app has none), so without it they have no door or menu entry; an off-campus venue
        /// needs its stage, collision and a recording (VenueHere).
        /// </summary>
        public static bool CanVisit(string logicalId) =>
            (logicalId != FishParty.PlaceId && logicalId != RaftParty.PlaceId || System.IO.File.Exists(LakePlace.PathOf))
            && (Of(logicalId)?.isVenue != true || VenueHere(logicalId));

        /// <summary>
        /// Whether an off-campus venue is set up locally (M17e): its stage in the manifest (tools/make_manifest.py), its
        /// collision (make_collision.py) and a concert of it in the local live store; else Places doesn't list it. (The web
        /// player fetches its collision when it's entered, and its concerts' indexes at the start: WebLive.)
        /// </summary>
        static bool VenueHere(string id) =>
            BundleStore.Has($"3d_stage_{id}") && HasuPaths.Here(CampusColliders.FilePath(id))
            && HallConcerts.Of(id)?.Lives.Any(LiveRecording.InStore) == true;

        /// <summary>A concrete place (a stage number, a room's id, a ppadv id), or null.</summary>
        public static PlaceDef Of(string assetId) => assetId != null && ById.TryGetValue(assetId, out var def) ? def : null;

        /// <summary>A place's name on its door and card ("1st music hall", "Kaho's room", "School hall").</summary>
        public static string NameOf(string logicalOrAssetId) =>
            logicalOrAssetId == Campus ? "Campus"
            : MenuEntries.FirstOrDefault(e => e.logicalId == logicalOrAssetId)?.en ?? Of(logicalOrAssetId)?.en ?? logicalOrAssetId;

        /// <summary>The same in a sentence ("Back to the dorm lounge"; a member's room keeps its name).</summary>
        public static string DisplayName(string logicalOrAssetId)
        {
            var en = NameOf(logicalOrAssetId);
            return CampusRooms.Of(logicalOrAssetId) is CampusRooms.Room r && !(r is CampusRooms.StoryRoom) ? en
                : "the " + char.ToLowerInvariant(en[0]) + en.Substring(1);
        }

        /// <summary>
        /// A story set in a scene of its own (its bundles go when the scene does: BundleStore.LoadGroup's owner): its root
        /// at the origin (these sets are shown at scale 1), its cameras off, under a neutral light (the sets bring none: a
        /// directional light as hasu-web-reader's viewers light members, white ×1 at (45, 180, 0), and a flat ambient;
        /// docs/data-not-from-the-dump.md), and its collider (Local/collision_&lt;id&gt;.bin, tools/make_collision.py).
        /// The result's scene is set even when it fails, for the caller to unload.
        /// </summary>
        public static IEnumerator SpawnStorySet(string assetId, PlaceDef def, Action<StorySetResult> done)
        {
            var scene = SceneManager.CreateScene(assetId);
            SceneManager.SetActiveScene(scene);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.72f, 0.74f, 0.78f, 1f);
            RenderSettings.skybox = null;

            AssetBundle bundle = null;
            yield return BundleStore.LoadGroup(assetId, b => bundle = b, scene);
            var prefab = SetPrefab(bundle, assetId);
            if (prefab == null)
            {
                done(new StorySetResult { scene = scene, error = $"story set {assetId} didn't load (run tools/make_manifest.py?)" });
                yield break;
            }
            var col = CampusColliders.Load(assetId, def.forCamera, out var report);
            if (col == null)
            {
                done(new StorySetResult { scene = scene, error = report });
                yield break;
            }

            var light = new GameObject("ChLight").AddComponent<Light>();
            light.transform.rotation = Quaternion.Euler(45f, 180f, 0f);
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1f;
            light.shadows = LightShadows.None;

            var root = UnityEngine.Object.Instantiate(prefab);
            root.name = assetId;
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var c in root.GetComponentsInChildren<Camera>(true)) c.gameObject.SetActive(false);

            done(new StorySetResult { ok = true, report = report, scene = scene, collider = col });
        }

        /// <summary>A story set's prefab in its bundle (by its name, else the bundle's first), or null.</summary>
        static GameObject SetPrefab(AssetBundle bundle, string set) => bundle == null ? null : bundle.LoadAsset<GameObject>(set)
            ?? bundle.GetAllAssetNames().Select(n => bundle.LoadAsset<GameObject>(n)).FirstOrDefault(g => g != null);

        /// <summary>
        /// A place's borrowed piece (PlaceDef.borrow) in its scene, where its story set has it about the set's root (the
        /// set's root at the origin, as SpawnStorySet puts it). Its bundles go when the scene does. Null if it didn't load.
        /// </summary>
        public static IEnumerator Borrow(Scene scene, PlaceDef def, Action<GameObject> done)
        {
            var (set, piece) = def.borrow.Value;
            AssetBundle bundle = null;
            yield return BundleStore.LoadGroup(set, b => bundle = b, scene);
            var prefab = SetPrefab(bundle, set);
            var part = prefab == null ? null : prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == piece);
            if (part == null)
            {
                done(null);
                yield break;
            }
            // (all below the set's root, scale too, as make_collision.py places it in collision_NN.bin)
            var m = prefab.transform.worldToLocalMatrix * part.localToWorldMatrix;
            var go = UnityEngine.Object.Instantiate(part.gameObject, (Vector3)m.GetColumn(3), m.rotation);
            go.transform.localScale = m.lossyScale;
            go.name = piece;
            SceneManager.MoveGameObjectToScene(go, scene);
            foreach (var c in go.GetComponentsInChildren<Camera>(true)) c.gameObject.SetActive(false);
            done(go);
        }
    }
}

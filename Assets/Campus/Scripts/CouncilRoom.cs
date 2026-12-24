using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace HasuCampus
{
    /// <summary>
    /// The student council room (生徒会室) at warm dusk (docs/campus-roadmap.md M4, Issue #33).
    /// Composes a warm-dusk architectural shell echoing story_bg_image_043 (生徒会室(3D)_夕) and
    /// story_bg_image_112 (生徒会室_夕) around the game's four 3D council props:
    /// ppadv078_seitokaitable, ppadv079_seitokaichair (chair backs paired with composed seats and legs),
    /// ppadv084_cookiebox, and ppadv085_tablet. Documented in docs/data-not-from-the-dump.md.
    /// </summary>
    public sealed class CouncilRoom : MonoBehaviour
    {
        public const string PlaceId = "council";
        public const float HalfWidth = 3.8f;
        public const float HalfDepth = 3.2f;
        public const float Height = 3.2f;

        public const string TableAsset = "ppadv078_seitokaitable";
        public const string ChairAsset = "ppadv079_seitokaichair";
        public const string CookieBoxAsset = "ppadv084_cookiebox";
        public const string TabletAsset = "ppadv085_tablet";
        static readonly string[] Groups = { TableAsset, ChairAsset, CookieBoxAsset, TabletAsset };

        // Story prop_show scales from the dump.
        const float TableStoryScale = 0.18f;
        const float ChairStoryScale = 0.075f;
        const float CookieBoxStoryScale = 0.25f;
        const float TabletStoryScale = 1.0f;

        static readonly Vector3 TableCenter = new Vector3(0f, 0f, 0.15f);

        // Warm-dusk StageMesh palette (29 unique pairs, well under StageMesh's 64-row limit).
        const int WoodFloorA = 0x9e673b, WoodFloorB = 0x8c5831, WoodFloorC = 0xaa6f40;
        const int FloorSunFrom = 0xf0b164, FloorSunTo = 0xb67742;
        const int WallLower = 0xecd2ae, WallUpper = 0xd8b892;
        const int WallLitLower = 0xf4d29e, WallLitUpper = 0xdcb486;
        const int WainscotBottom = 0x663c1f, WainscotTop = 0x804f2c;
        const int WoodDark = 0x4e2d17, WoodMid = 0x7c4c29, WoodLight = 0xa36c3e;
        const int CeilingColor = 0xd6ba98, LampGlow = 0xf8e9cf;
        const int SkyLowFrom = 0xff9840, SkyLowTo = 0xffbd60;
        const int SkyMidFrom = 0xffbd60, SkyMidTo = 0xee9266;
        const int SkyTopFrom = 0xee9266, SkyTopTo = 0x9c687c;
        const int Silhouette = 0x593734;
        const int CurtainBottom = 0xe7cda4, CurtainTop = 0xc7a377;
        const int FrostedFrom = 0xe3c89f, FrostedTo = 0xc29e74;
        const int Brass = 0xd4a455;
        const int ChalkBottom = 0x1f392c, ChalkTop = 0x2a4b3a;
        const int Cork = 0xb57d4a, PaperTint = 0xf2d9b1;
        const int SeatPad = 0x6b2f2c;
        const int BookNavy = 0x3a4e68, BookCream = 0xe6d6ba, BookBurgundy = 0x7b3338;
        const int BookForest = 0x3d5c45, BookOchre = 0xc48b3b;

        /// <summary>Where the player enters just inside the wooden sliding hallway doors, facing the table and dusk windows.</summary>
        public Vector3 SpawnPosition => new Vector3(1.8f, 0f, -1.45f);
        public float SpawnYaw => 325f;
        /// <summary>Center of the wooden sliding hallway doors on the south (-Z) wall, and exit prompt reach (m).</summary>
        public Vector3 DoorPosition => new Vector3(1.8f, 0f, -2.65f);
        public float DoorReach => 0.95f;

        /// <summary>Framing matching story_bg_image_043 (生徒会室(3D)_夕): across the table toward the tall dusk windows and back wall.</summary>
        public Vector3 ReferenceCameraPosition => new Vector3(2.95f, 1.52f, -2.35f);
        public Vector3 ReferenceCameraTarget => new Vector3(-0.6f, 1.05f, 0.65f);
        public float ReferenceCameraFov => 48f;

        public bool BundlesLoaded { get; private set; }
        public bool PropsLoaded { get; private set; }
        public GameObject Table { get; private set; }
        public Bounds TableBounds { get; private set; }
        public readonly List<GameObject> ChairBacks = new List<GameObject>();
        public GameObject CookieBox { get; private set; }
        public GameObject Tablet { get; private set; }

        Mesh shellMesh;
        Material shellMaterial;
        Texture2D paletteTexture;
        readonly List<Material> fallbackMaterials = new List<Material>();

        public static void Release()
        {
            foreach (var name in Groups) BundleStore.Release(name);
        }

        public static IEnumerator Load(Action<CouncilRoom> ready)
        {
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null)
            {
                Debug.LogError("[campus] Missing URP Unlit shader for the student council room.");
                yield break;
            }
            var fallbackShader = Shader.Find("Universal Render Pipeline/Lit") ?? unlit;

            AssetBundle tableB = null, chairB = null, cookieB = null, tabletB = null;
            bool loaded = false;
            if (Groups.All(BundleStore.Has))
            {
                yield return BundleStore.LoadGroup(TableAsset, b => tableB = b);
                yield return BundleStore.LoadGroup(ChairAsset, b => chairB = b);
                yield return BundleStore.LoadGroup(CookieBoxAsset, b => cookieB = b);
                yield return BundleStore.LoadGroup(TabletAsset, b => tabletB = b);
                loaded = true;
            }
            else
            {
                Debug.LogWarning("[campus] Missing council room props in the manifest. Run uv run tools/make_manifest.py.");
            }

            GameObject tablePrefab = LoadPrefab(tableB, TableAsset);
            GameObject chairPrefab = LoadPrefab(chairB, ChairAsset);
            GameObject cookiePrefab = LoadPrefab(cookieB, CookieBoxAsset);
            GameObject tabletPrefab = LoadPrefab(tabletB, TabletAsset);

            bool haveAllProps = tablePrefab != null && chairPrefab != null && cookiePrefab != null && tabletPrefab != null;
            if (loaded && !haveAllProps)
            {
                Debug.LogWarning("[campus] Some council room prop assets failed to load; building shell only.");
                Release();
                loaded = false;
            }

            var room = new GameObject("Student Council Room").AddComponent<CouncilRoom>();
            room.BundlesLoaded = loaded;
            room.Build(unlit, fallbackShader, haveAllProps ? tablePrefab : null, haveAllProps ? chairPrefab : null,
                haveAllProps ? cookiePrefab : null, haveAllProps ? tabletPrefab : null);
            ready(room);
        }

        static GameObject LoadPrefab(AssetBundle bundle, string assetName)
        {
            if (bundle == null) return null;
            var go = bundle.LoadAsset<GameObject>(assetName);
            if (go != null) return go;
            return bundle.GetAllAssetNames().Select(n => bundle.LoadAsset<GameObject>(n)).FirstOrDefault(g => g != null);
        }

        void Build(Shader unlit, Shader fallbackShader, GameObject tablePrefab, GameObject chairPrefab,
            GameObject cookiePrefab, GameObject tabletPrefab)
        {
            SetupDuskLighting();

            var m = new StageMesh();
            BuildFloor(m);
            BuildWalls(m);
            BuildDuskWindows(m);
            BuildSlidingDoors(m);
            BuildWallAccents(m);
            BuildCeiling(m);
            BuildShellColliders();

            if (tablePrefab != null && chairPrefab != null && cookiePrefab != null && tabletPrefab != null)
            {
                PlaceCouncilProps(m, fallbackShader, tablePrefab, chairPrefab, cookiePrefab, tabletPrefab);
                PropsLoaded = true;
            }

            shellMesh = m.Finish("Student council room");
            paletteTexture = m.Palette();
            shellMaterial = new Material(unlit) { name = "Council room shell" };
            shellMaterial.SetFloat("_Cull", 0);
            shellMaterial.SetTexture("_BaseMap", paletteTexture);

            gameObject.AddComponent<MeshFilter>().sharedMesh = shellMesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = shellMaterial;
        }

        void SetupDuskLighting()
        {
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.95f, 0.72f, 0.50f);
            RenderSettings.ambientEquatorColor = new Color(0.86f, 0.62f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.30f, 0.22f);

            // Low golden-amber sunset streaming in from the +Z windows without self-shadowing through the shell.
            var sunGo = new GameObject("Dusk Sun");
            sunGo.transform.SetParent(transform, false);
            sunGo.transform.localRotation = Quaternion.Euler(22f, 198f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.76f, 0.48f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.None;

            // Soft warm interior bounce above the council table.
            var fillGo = new GameObject("Dusk Bounce");
            fillGo.transform.SetParent(transform, false);
            fillGo.transform.localPosition = new Vector3(0f, 2.55f, 0.15f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(1.0f, 0.85f, 0.66f);
            fill.intensity = 1.2f;
            fill.range = 10f;
            fill.shadows = LightShadows.None;
        }

        void BuildFloor(StageMesh m)
        {
            // Warm wooden floorboards running along X.
            const int planks = 16;
            float plankDepth = (HalfDepth * 2f) / planks;
            for (int i = 0; i < planks; i++)
            {
                float z0 = -HalfDepth + i * plankDepth;
                float z1 = z0 + plankDepth;
                int shade = i % 3 == 0 ? WoodFloorA : i % 3 == 1 ? WoodFloorB : WoodFloorC;
                m.Quad(
                    new Vector3(-HalfWidth, 0f, z0),
                    new Vector3(HalfWidth, 0f, z0),
                    new Vector3(HalfWidth, 0f, z1),
                    new Vector3(-HalfWidth, 0f, z1),
                    shade);
            }

            // Diagonal golden dusk sunlight pools washing inward from the three +Z window bays.
            float[] bayX = { -2.10f, 0f, 2.10f };
            foreach (float bx in bayX)
            {
                const float halfBay = 0.86f;
                const float slant = -0.78f;
                m.Quad(
                    new Vector3(bx - halfBay, 0.005f, HalfDepth - 0.10f),
                    new Vector3(bx + halfBay, 0.005f, HalfDepth - 0.10f),
                    new Vector3(bx + halfBay + slant, 0.005f, 0.55f),
                    new Vector3(bx - halfBay + slant, 0.005f, 0.55f),
                    FloorSunFrom, FloorSunTo);
            }
        }

        void BuildWalls(StageMesh m)
        {
            const float wainscot = 0.95f;
            float upperH = Height - wainscot;

            // South (-Z) hallway wall.
            m.Panel(0f, 0f, -HalfDepth, HalfWidth * 2f, wainscot, WainscotBottom, WainscotTop);
            m.Panel(0f, wainscot, -HalfDepth, HalfWidth * 2f, upperH, WallLower, WallUpper);
            m.Box(new Vector3(0f, 0.06f, -HalfDepth + 0.02f), new Vector3(HalfWidth * 2f, 0.12f, 0.04f), WoodDark);
            m.Box(new Vector3(0f, wainscot, -HalfDepth + 0.025f), new Vector3(HalfWidth * 2f, 0.06f, 0.05f), WoodLight);

            // West (-X) feature wall, bathed in warm sunset glow.
            PanelX(m, -HalfWidth, 0f, 0f, HalfDepth * 2f, wainscot, WainscotBottom, WainscotTop);
            PanelX(m, -HalfWidth, wainscot, 0f, HalfDepth * 2f, upperH, WallLitLower, WallLitUpper);
            m.Box(new Vector3(-HalfWidth + 0.02f, 0.06f, 0f), new Vector3(0.04f, 0.12f, HalfDepth * 2f), WoodDark);
            m.Box(new Vector3(-HalfWidth + 0.025f, wainscot, 0f), new Vector3(0.05f, 0.06f, HalfDepth * 2f), WoodLight);

            // East (+X) bookcase wall.
            PanelX(m, HalfWidth, 0f, 0f, HalfDepth * 2f, wainscot, WainscotBottom, WainscotTop);
            PanelX(m, HalfWidth, wainscot, 0f, HalfDepth * 2f, upperH, WallLower, WallUpper);
            m.Box(new Vector3(HalfWidth - 0.02f, 0.06f, 0f), new Vector3(0.04f, 0.12f, HalfDepth * 2f), WoodDark);
            m.Box(new Vector3(HalfWidth - 0.025f, wainscot, 0f), new Vector3(0.05f, 0.06f, HalfDepth * 2f), WoodLight);

            // Vertical wainscot stiles along the west and east walls.
            for (float z = -2.6f; z <= 2.65f; z += 1.05f)
            {
                m.Box(new Vector3(-HalfWidth + 0.015f, wainscot * 0.5f, z), new Vector3(0.03f, wainscot - 0.12f, 0.06f), WoodDark);
                m.Box(new Vector3(HalfWidth - 0.015f, wainscot * 0.5f, z), new Vector3(0.03f, wainscot - 0.12f, 0.06f), WoodDark);
            }

            // Crown moulding around the top of all four walls.
            m.Box(new Vector3(0f, Height - 0.05f, HalfDepth - 0.03f), new Vector3(HalfWidth * 2f, 0.10f, 0.06f), WoodMid);
            m.Box(new Vector3(0f, Height - 0.05f, -HalfDepth + 0.03f), new Vector3(HalfWidth * 2f, 0.10f, 0.06f), WoodMid);
            m.Box(new Vector3(-HalfWidth + 0.03f, Height - 0.05f, 0f), new Vector3(0.06f, 0.10f, HalfDepth * 2f), WoodMid);
            m.Box(new Vector3(HalfWidth - 0.03f, Height - 0.05f, 0f), new Vector3(0.06f, 0.10f, HalfDepth * 2f), WoodMid);
        }

        void BuildDuskWindows(StageMesh m)
        {
            const float sillY = 0.86f;
            const float headY = 2.74f;
            const float zWall = HalfDepth;
            const float zSky = HalfDepth + 0.14f;

            // Lower wainscoting below the window sill and upper header above the windows.
            m.Panel(0f, 0f, zWall, HalfWidth * 2f, sillY, WainscotBottom, WainscotTop);
            m.Panel(0f, headY, zWall, HalfWidth * 2f, Height - headY, WallLower, WallUpper);
            m.Box(new Vector3(0f, 0.06f, zWall - 0.02f), new Vector3(HalfWidth * 2f, 0.12f, 0.04f), WoodDark);

            // Outer piers at left and right ends of the window wall, plus two inner structural piers.
            float[] pierCenters = { -3.48f, -1.05f, 1.05f, 3.48f };
            float[] pierWidths = { 0.64f, 0.24f, 0.24f, 0.64f };
            for (int i = 0; i < pierCenters.Length; i++)
            {
                m.Box(new Vector3(pierCenters[i], (sillY + headY) * 0.5f, zWall - 0.04f),
                    new Vector3(pierWidths[i], headY - sillY, 0.08f), WoodMid);
                m.Panel(pierCenters[i], sillY, zWall - 0.082f, pierWidths[i] - 0.03f, headY - sillY, WallLower, WallUpper);
            }

            // Continuous wooden windowsill ledge and lintel.
            m.Box(new Vector3(0f, sillY - 0.03f, zWall - 0.09f), new Vector3(HalfWidth * 2f, 0.06f, 0.22f), WoodMid, WoodLight);
            m.Box(new Vector3(0f, headY + 0.03f, zWall - 0.05f), new Vector3(6.6f, 0.07f, 0.12f), WoodDark);

            // Multi-band golden sunset sky behind the three tall window bays.
            const float span = 6.5f;
            m.Panel(0f, sillY, zSky, span, 0.62f, SkyLowFrom, SkyLowTo);
            m.Panel(0f, sillY + 0.62f, zSky, span, 0.66f, SkyMidFrom, SkyMidTo);
            m.Panel(0f, sillY + 1.28f, zSky, span, headY - (sillY + 1.28f), SkyTopFrom, SkyTopTo);

            // Distant campus treeline and roofline silhouettes along the horizon.
            m.Panel(-1.8f, sillY, zSky - 0.03f, 2.4f, 0.34f, Silhouette);
            m.Panel(1.3f, sillY, zSky - 0.03f, 2.9f, 0.26f, Silhouette);
            m.Panel(2.4f, sillY + 0.24f, zSky - 0.03f, 0.9f, 0.16f, Silhouette);

            // Horizontal transoms spanning all three bays plus vertical mullions in each bay.
            m.Box(new Vector3(0f, 1.56f, zWall + 0.02f), new Vector3(6.4f, 0.045f, 0.05f), WoodDark);
            m.Box(new Vector3(0f, 2.26f, zWall + 0.02f), new Vector3(6.4f, 0.055f, 0.06f), WoodDark);
            float[] bayX = { -2.16f, 0f, 2.16f };
            foreach (float bx in bayX)
            {
                m.Box(new Vector3(bx, (sillY + headY) * 0.5f, zWall + 0.02f), new Vector3(0.055f, headY - sillY, 0.06f), WoodDark);
                m.Box(new Vector3(bx - 0.88f, (sillY + headY) * 0.5f, zWall + 0.02f), new Vector3(0.05f, headY - sillY, 0.06f), WoodDark);
                m.Box(new Vector3(bx + 0.88f, (sillY + headY) * 0.5f, zWall + 0.02f), new Vector3(0.05f, headY - sillY, 0.06f), WoodDark);
            }

            // Pulled-back warm dusk curtains framing the outer edges of the windows.
            foreach (int side in new[] { -1, 1 })
            {
                float cx = side * 3.16f;
                m.Panel(cx, sillY - 0.12f, zWall - 0.11f, 0.42f, headY - sillY + 0.20f, CurtainBottom, CurtainTop);
                m.Rod(new Vector3(side * 3.45f, headY + 0.07f, zWall - 0.12f),
                    new Vector3(side * 2.85f, headY + 0.07f, zWall - 0.12f), 0.018f, WoodDark);
            }
        }

        void BuildSlidingDoors(StageMesh m)
        {
            // School-style wooden sliding hallway doors (引き戸) on the south (-Z) wall at x = 1.8.
            const float doorX = 1.8f;
            const float z = -HalfDepth + 0.05f;
            const float openW = 1.86f;
            const float doorH = 2.12f;
            const float transomTop = 2.66f;

            // Outer wooden doorway casing and overhead sliding rail.
            m.Box(new Vector3(doorX - openW * 0.5f - 0.05f, transomTop * 0.5f, z), new Vector3(0.10f, transomTop, 0.12f), WoodDark);
            m.Box(new Vector3(doorX + openW * 0.5f + 0.05f, transomTop * 0.5f, z), new Vector3(0.10f, transomTop, 0.12f), WoodDark);
            m.Box(new Vector3(doorX, doorH + 0.04f, z), new Vector3(openW + 0.20f, 0.08f, 0.13f), WoodDark);
            m.Box(new Vector3(doorX, transomTop + 0.04f, z), new Vector3(openW + 0.20f, 0.08f, 0.13f), WoodDark);

            // Frosted transom window above the sliding doors.
            m.Panel(doorX, doorH + 0.08f, z - 0.01f, openW, transomTop - doorH - 0.08f, FrostedFrom, FrostedTo);
            m.Box(new Vector3(doorX, (doorH + transomTop) * 0.5f, z + 0.01f), new Vector3(0.045f, transomTop - doorH - 0.08f, 0.04f), WoodDark);

            // Two overlapping sliding door leaves.
            float[] leafX = { doorX - 0.44f, doorX + 0.44f };
            float[] leafZ = { z + 0.03f, z - 0.01f };
            for (int i = 0; i < 2; i++)
            {
                float lx = leafX[i], lz = leafZ[i];
                const float lw = 0.94f;
                // Lower solid wood panel.
                m.Box(new Vector3(lx, 0.48f, lz), new Vector3(lw, 0.96f, 0.045f), WoodMid);
                // Side and top wooden stiles framing the upper frosted glass pane.
                m.Box(new Vector3(lx - lw * 0.5f + 0.045f, 1.54f, lz), new Vector3(0.09f, 1.16f, 0.045f), WoodMid);
                m.Box(new Vector3(lx + lw * 0.5f - 0.045f, 1.54f, lz), new Vector3(0.09f, 1.16f, 0.045f), WoodMid);
                m.Box(new Vector3(lx, doorH - 0.05f, lz), new Vector3(lw, 0.10f, 0.045f), WoodMid);
                // Frosted hallway glass pane with horizontal wood muntin.
                m.Panel(lx, 0.96f, lz + 0.01f, lw - 0.16f, 1.06f, FrostedFrom, FrostedTo);
                m.Box(new Vector3(lx, 1.48f, lz + 0.015f), new Vector3(lw - 0.14f, 0.035f, 0.03f), WoodDark);
                // Recessed brass sliding handle.
                float pullX = i == 0 ? lx - 0.34f : lx + 0.34f;
                m.Box(new Vector3(pullX, 1.02f, lz + 0.03f), new Vector3(0.04f, 0.14f, 0.02f), Brass);
            }

            // Small wooden room plaque beside the doorway.
            m.Box(new Vector3(doorX - openW * 0.5f - 0.24f, 1.68f, z + 0.02f), new Vector3(0.18f, 0.34f, 0.03f), WoodDark);
            m.Panel(doorX - openW * 0.5f - 0.24f, 1.55f, z + 0.04f, 0.12f, 0.26f, Brass);
        }

        void BuildWallAccents(StageMesh m)
        {
            // West (-X) chalkboard, chalk rail, bulletin board and wall clock.
            float xW = -HalfWidth + 0.05f;
            m.Box(new Vector3(xW, 1.65f, 0.20f), new Vector3(0.06f, 1.24f, 2.56f), WoodMid);
            PanelX(m, xW + 0.035f, 1.09f, 0.20f, 2.42f, 1.12f, ChalkBottom, ChalkTop);
            m.Box(new Vector3(xW + 0.07f, 1.04f, 0.20f), new Vector3(0.14f, 0.05f, 2.56f), WoodLight);

            // Cork bulletin board with pinned notices beside the chalkboard.
            m.Box(new Vector3(xW, 1.64f, -1.68f), new Vector3(0.05f, 0.96f, 0.86f), WoodMid);
            PanelX(m, xW + 0.03f, 1.21f, -1.68f, 0.76f, 0.86f, Cork);
            PanelX(m, xW + 0.04f, 1.68f, -1.86f, 0.22f, 0.28f, LampGlow);
            PanelX(m, xW + 0.04f, 1.64f, -1.52f, 0.24f, 0.30f, PaperTint);
            PanelX(m, xW + 0.04f, 1.32f, -1.78f, 0.26f, 0.24f, PaperTint);
            PanelX(m, xW + 0.04f, 1.30f, -1.48f, 0.20f, 0.26f, LampGlow);

            // School wall clock centered above the chalkboard (set near 5:05 for dusk).
            m.Box(new Vector3(xW + 0.02f, 2.66f, 0.20f), new Vector3(0.06f, 0.38f, 0.38f), WoodDark);
            PanelX(m, xW + 0.055f, 2.50f, 0.20f, 0.32f, 0.32f, LampGlow);
            var clockCenter = new Vector3(xW + 0.065f, 2.66f, 0.20f);
            m.Rod(clockCenter, clockCenter + new Vector3(0f, 0.11f, 0.05f), 0.008f, WoodDark);
            m.Rod(clockCenter, clockCenter + new Vector3(0f, -0.07f, 0.045f), 0.010f, WoodDark);

            // Tall corner filing bookcase on the west wall near the south corner.
            BuildBookcase(m, new Vector3(-HalfWidth + 0.22f, 0f, -2.55f), 0.42f, 2.05f, 0.96f, alongZ: true, faceSign: 1);

            // Tall council document bookcase on the east (+X) wall.
            BuildBookcase(m, new Vector3(HalfWidth - 0.22f, 0f, 0.50f), 0.42f, 2.05f, 2.10f, alongZ: true, faceSign: -1);

            // Low wooden credenza along the south (-Z) wall left of the sliding doors.
            var credCenter = new Vector3(-1.45f, 0.50f, -HalfDepth + 0.22f);
            m.Box(credCenter, new Vector3(2.90f, 1.00f, 0.42f), WoodMid, WoodLight);
            for (int i = -1; i <= 1; i++)
            {
                float bx = -1.45f + i * 0.94f;
                m.Box(new Vector3(bx, 0.50f, -HalfDepth + 0.435f), new Vector3(0.86f, 0.84f, 0.02f), WainscotTop);
                m.Box(new Vector3(bx + 0.32f, 0.56f, -HalfDepth + 0.45f), new Vector3(0.03f, 0.12f, 0.02f), Brass);
            }
            // Neat stacks of council folders on top of the credenza.
            m.Box(new Vector3(-2.25f, 1.045f, -HalfDepth + 0.24f), new Vector3(0.32f, 0.09f, 0.24f), BookCream);
            m.Box(new Vector3(-1.82f, 1.035f, -HalfDepth + 0.22f), new Vector3(0.28f, 0.07f, 0.22f), BookNavy);
            m.Box(new Vector3(-0.75f, 1.055f, -HalfDepth + 0.24f), new Vector3(0.34f, 0.11f, 0.24f), BookBurgundy);
        }

        static void BuildBookcase(StageMesh m, Vector3 floorCenter, float depth, float height, float span, bool alongZ, int faceSign)
        {
            int[] binderColors = { BookNavy, BookCream, BookBurgundy, BookForest, BookOchre };
            var size = alongZ ? new Vector3(depth, height, span) : new Vector3(span, height, depth);
            m.Box(floorCenter + Vector3.up * (height * 0.5f), size, WoodDark, WoodMid);

            const int shelves = 4;
            float shelfStep = (height - 0.22f) / shelves;
            for (int s = 0; s < shelves; s++)
            {
                float y = 0.14f + s * shelfStep;
                if (alongZ)
                {
                    float faceX = floorCenter.x + faceSign * (depth * 0.5f - 0.03f);
                    m.Box(new Vector3(floorCenter.x, y, floorCenter.z), new Vector3(depth, 0.035f, span - 0.06f), WoodLight);
                    int count = Mathf.Max(3, Mathf.FloorToInt((span - 0.18f) / 0.11f));
                    float startZ = floorCenter.z - (count - 1) * 0.055f;
                    for (int k = 0; k < count; k++)
                    {
                        float bh = 0.24f + ((s * 7 + k * 3) % 3) * 0.03f;
                        int col = binderColors[(s + k) % binderColors.Length];
                        m.Box(new Vector3(faceX, y + 0.02f + bh * 0.5f, startZ + k * 0.11f),
                            new Vector3(0.16f, bh, 0.085f), col);
                    }
                }
            }
        }

        void BuildCeiling(StageMesh m)
        {
            m.Quad(
                new Vector3(-HalfWidth, Height, -HalfDepth),
                new Vector3(-HalfWidth, Height, HalfDepth),
                new Vector3(HalfWidth, Height, HalfDepth),
                new Vector3(HalfWidth, Height, -HalfDepth),
                CeilingColor);

            // Subtle cross beams and two flush school ceiling fixtures.
            foreach (float x in new[] { -1.9f, 0f, 1.9f })
                m.Box(new Vector3(x, Height - 0.04f, 0f), new Vector3(0.12f, 0.08f, HalfDepth * 2f), WoodMid);
            foreach (float x in new[] { -1.25f, 1.25f })
            {
                m.Box(new Vector3(x, Height - 0.05f, 0.15f), new Vector3(0.38f, 0.06f, 1.35f), WoodDark);
                m.Box(new Vector3(x, Height - 0.08f, 0.15f), new Vector3(0.30f, 0.02f, 1.25f), LampGlow);
            }
        }

        void BuildShellColliders()
        {
            const float t = 0.24f;
            // Solid walk colliders on Default layer (layer 0).
            AddBox(gameObject, new Vector3(0f, -0.10f, 0f), new Vector3(HalfWidth * 2f, 0.20f, HalfDepth * 2f));
            AddBox(gameObject, new Vector3(0f, Height * 0.5f, HalfDepth + t * 0.5f), new Vector3(HalfWidth * 2f + t * 2f, Height, t));
            AddBox(gameObject, new Vector3(0f, Height * 0.5f, -HalfDepth - t * 0.5f), new Vector3(HalfWidth * 2f + t * 2f, Height, t));
            AddBox(gameObject, new Vector3(-HalfWidth - t * 0.5f, Height * 0.5f, 0f), new Vector3(t, Height, HalfDepth * 2f + t * 2f));
            AddBox(gameObject, new Vector3(HalfWidth + t * 0.5f, Height * 0.5f, 0f), new Vector3(t, Height, HalfDepth * 2f + t * 2f));

            // Walk colliders for bookshelves and credenza.
            AddBox(gameObject, new Vector3(HalfWidth - 0.22f, 1.025f, 0.50f), new Vector3(0.44f, 2.05f, 2.12f));
            AddBox(gameObject, new Vector3(-HalfWidth + 0.22f, 1.025f, -2.55f), new Vector3(0.44f, 2.05f, 0.98f));
            AddBox(gameObject, new Vector3(-1.45f, 0.52f, -HalfDepth + 0.22f), new Vector3(2.92f, 1.04f, 0.44f));

            // Camera-only enclosing box colliders on CampusColliders.CameraLayer so FollowCamera stays inside the room.
            var camBox = new GameObject("Camera Colliders") { layer = CampusColliders.CameraLayer };
            camBox.transform.SetParent(transform, false);
            AddBox(camBox, new Vector3(0f, Height * 0.5f, HalfDepth + t * 0.5f), new Vector3(HalfWidth * 2f + t * 2f, Height + t, t));
            AddBox(camBox, new Vector3(0f, Height * 0.5f, -HalfDepth - t * 0.5f), new Vector3(HalfWidth * 2f + t * 2f, Height + t, t));
            AddBox(camBox, new Vector3(-HalfWidth - t * 0.5f, Height * 0.5f, 0f), new Vector3(t, Height + t, HalfDepth * 2f + t * 2f));
            AddBox(camBox, new Vector3(HalfWidth + t * 0.5f, Height * 0.5f, 0f), new Vector3(t, Height + t, HalfDepth * 2f + t * 2f));
            AddBox(camBox, new Vector3(0f, Height + t * 0.5f, 0f), new Vector3(HalfWidth * 2f + t * 2f, t, HalfDepth * 2f + t * 2f));
            AddBox(camBox, new Vector3(0f, -0.02f - t * 0.5f, 0f), new Vector3(HalfWidth * 2f + t * 2f, t, HalfDepth * 2f + t * 2f));
        }

        void PlaceCouncilProps(StageMesh m, Shader fallbackShader, GameObject tablePrefab, GameObject chairPrefab,
            GameObject cookiePrefab, GameObject tabletPrefab)
        {
            // 1. Council table (ppadv078_seitokaitable, story scale 0.18).
            Table = InstantiateProp(tablePrefab, "Council Table", TableStoryScale, fallbackShader);
            Bounds tb = FitAndPlaceTable(Table);
            TableBounds = tb;
            AddBox(gameObject, tb.center, tb.size);
            float tableTopY = tb.max.y;

            // 2. Six council chairs: 3 along the window (+Z) side and 3 along the hallway (-Z) side,
            // combining ppadv079_seitokaichair backs with composed wooden legs and cushioned seats.
            float chairSpacing = Mathf.Clamp(tb.size.x * 0.30f, 0.62f, 0.88f);
            float chairOffsetZ = tb.size.z * 0.5f + 0.28f;
            float[] xs = { -chairSpacing, 0f, chairSpacing };
            foreach (int side in new[] { -1, 1 })
            {
                float z = TableCenter.z + side * chairOffsetZ;
                float faceYaw = side > 0 ? 180f : 0f; // +Z faces table
                foreach (float x in xs)
                {
                    var chairBack = InstantiateProp(chairPrefab, $"Council Chair Back ({side},{x:F1})", ChairStoryScale, fallbackShader);
                    PlaceChair(m, chairBack, new Vector3(TableCenter.x + x, 0f, z), faceYaw);
                    ChairBacks.Add(chairBack);
                }
            }

            // 3. Open cookie box (ppadv084_cookiebox, story scale 0.25) resting on the council table.
            CookieBox = InstantiateProp(cookiePrefab, "Cookie Box", CookieBoxStoryScale, fallbackShader);
            PlaceTabletopProp(CookieBox,
                new Vector3(TableCenter.x - tb.size.x * 0.16f, tableTopY, TableCenter.z + tb.size.z * 0.06f),
                yaw: 14f, minHoriz: 0.16f, maxHoriz: 0.45f, targetHoriz: 0.28f);

            // 4. Tablet (ppadv085_tablet, story scale 1.0) resting on the council table.
            Tablet = InstantiateProp(tabletPrefab, "Tablet", TabletStoryScale, fallbackShader);
            PlaceTabletopProp(Tablet,
                new Vector3(TableCenter.x + tb.size.x * 0.18f, tableTopY, TableCenter.z - tb.size.z * 0.08f),
                yaw: -22f, minHoriz: 0.18f, maxHoriz: 0.42f, targetHoriz: 0.28f);
        }

        GameObject InstantiateProp(GameObject prefab, string label, float storyScale, Shader fallbackShader)
        {
            var go = Instantiate(prefab, transform, false);
            go.name = label;
            go.transform.localScale = Vector3.one * storyScale;
            foreach (var a in go.GetComponentsInChildren<Animator>(true)) a.fireEvents = false;
            EnsureMaterials(go, fallbackShader);
            return go;
        }

        Bounds FitAndPlaceTable(GameObject table)
        {
            if (!TryBounds(table, out var raw))
                return new Bounds(new Vector3(TableCenter.x, 0.37f, TableCenter.z), new Vector3(2.6f, 0.74f, 1.15f));

            // Orient the table's longer horizontal edge along X (parallel to the dusk windows).
            if (raw.size.z > raw.size.x)
            {
                table.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                TryBounds(table, out raw);
            }

            // Respect the dump's story scale when it yields life-size proportions; adjust only if out of room bounds.
            float scale = TableStoryScale;
            float maxH = Mathf.Max(raw.size.x, raw.size.z);
            float minH = Mathf.Min(raw.size.x, raw.size.z);
            if (raw.size.y < 0.60f || raw.size.y > 0.88f || maxH < 1.5f || maxH > 3.8f || minH < 0.65f || minH > 1.85f)
            {
                float factor = raw.size.y > 0.01f ? 0.74f / raw.size.y : 1f;
                if (maxH * factor > 3.2f) factor = 3.2f / maxH;
                else if (maxH * factor < 1.8f) factor = 1.8f / maxH;
                scale *= factor;
                table.transform.localScale = Vector3.one * scale;
            }

            TryBounds(table, out var b);
            table.transform.position += new Vector3(TableCenter.x - b.center.x, -b.min.y, TableCenter.z - b.center.z);
            TryBounds(table, out b);
            Debug.Log($"[campus] council table: rawSize={raw.size:F3}, scale={scale:F4}, bounds={b.center:F2} size {b.size:F2}");
            return b;
        }

        void PlaceChair(StageMesh m, GameObject chairBack, Vector3 floorPos, float faceYaw)
        {
            const float seatY = 0.44f;
            const float seatW = 0.45f;
            const float seatD = 0.44f;

            chairBack.transform.localRotation = Quaternion.Euler(0f, faceYaw, 0f);
            bool hasBounds = TryBounds(chairBack, out var raw);
            float scale = ChairStoryScale;
            bool addComposedBase = true;

            if (hasBounds)
            {
                float maxHoriz = Mathf.Max(raw.size.x, raw.size.z);
                // Ensure the wider backrest face is parallel to the table edge (local X).
                bool wideAlongZ = raw.size.z > raw.size.x;
                if (wideAlongZ)
                {
                    chairBack.transform.localRotation = Quaternion.Euler(0f, faceYaw + 90f, 0f);
                    TryBounds(chairBack, out raw);
                    maxHoriz = Mathf.Max(raw.size.x, raw.size.z);
                }
                if (maxHoriz > 0.01f && (maxHoriz < 0.34f || maxHoriz > 0.58f))
                {
                    scale *= 0.45f / maxHoriz;
                    chairBack.transform.localScale = Vector3.one * scale;
                    TryBounds(chairBack, out raw);
                }

                // If the asset is already a full-height chair with legs, ground it instead of adding duplicate legs.
                if (raw.size.y > 0.72f && raw.size.y / Mathf.Max(0.01f, Mathf.Max(raw.size.x, raw.size.z)) > 1.45f)
                {
                    addComposedBase = false;
                    chairBack.transform.position += new Vector3(floorPos.x - raw.center.x, -raw.min.y, floorPos.z - raw.center.z);
                }
                else
                {
                    // Align the game's backrest cleanly along the rear edge of the composed seat.
                    var backDir = Quaternion.Euler(0f, faceYaw, 0f) * Vector3.back;
                    var targetBack = floorPos + backDir * (seatD * 0.44f);
                    float backBottomY = raw.size.y >= 0.45f ? seatY : seatY + 0.04f;
                    chairBack.transform.position += new Vector3(targetBack.x - raw.center.x, backBottomY - raw.min.y, targetBack.z - raw.center.z);
                }
            }

            if (addComposedBase) BuildChairBase(m, floorPos, faceYaw, seatY, seatW, seatD);
            AddBox(gameObject, floorPos + Vector3.up * 0.46f, new Vector3(seatW + 0.04f, 0.92f, seatD + 0.06f));

            if (ChairBacks.Count == 0 && hasBounds)
                Debug.Log($"[campus] council chair: rawSize={raw.size:F3}, scale={scale:F4}, composedBase={addComposedBase}");
        }

        static void BuildChairBase(StageMesh m, Vector3 floorPos, float faceYaw, float seatY, float w, float d)
        {
            var rot = Quaternion.Euler(0f, faceYaw, 0f);
            Vector3 At(float x, float y, float z) => floorPos + rot * new Vector3(x, y, z);

            // Four wooden legs down to y = 0.
            float lx = w * 0.42f, lz = d * 0.42f;
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                m.Rod(At(sx * lx, 0f, sz * lz), At(sx * lx, seatY - 0.02f, sz * lz), 0.019f, WoodDark);

            // Side stretchers connecting the legs.
            foreach (int sx in new[] { -1, 1 })
                m.Rod(At(sx * lx, 0.14f, -lz), At(sx * lx, 0.14f, lz), 0.013f, WoodDark);

            // Two rear uprights bridging the wooden seat frame to the game's chair back.
            foreach (int sx in new[] { -1, 1 })
                m.Rod(At(sx * (w * 0.34f), seatY, -lz), At(sx * (w * 0.34f), seatY + 0.20f, -lz), 0.016f, WoodDark);

            // Wooden seat frame and cushioned seat pad (axis-aligned since faceYaw is 0° or 180°).
            m.Box(floorPos + Vector3.up * (seatY - 0.02f), new Vector3(w, 0.04f, d), WoodMid, WoodLight);
            m.Box(floorPos + Vector3.up * (seatY + 0.018f), new Vector3(w - 0.04f, 0.036f, d - 0.04f), SeatPad);
        }

        void PlaceTabletopProp(GameObject prop, Vector3 surfacePos, float yaw, float minHoriz, float maxHoriz, float targetHoriz)
        {
            prop.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (!TryBounds(prop, out var raw))
            {
                prop.transform.localPosition = surfacePos;
                return;
            }
            float horiz = Mathf.Max(raw.size.x, raw.size.z);
            float scale = prop.transform.localScale.x;
            if (horiz > 0.001f && (horiz < minHoriz || horiz > maxHoriz))
            {
                scale *= targetHoriz / horiz;
                prop.transform.localScale = Vector3.one * scale;
            }
            TryBounds(prop, out var b);
            prop.transform.position += new Vector3(surfacePos.x - b.center.x, surfacePos.y - b.min.y, surfacePos.z - b.center.z);
            TryBounds(prop, out b);
            Debug.Log($"[campus] council prop {prop.name}: rawSize={raw.size:F3}, scale={scale:F4}, placed={b.center:F2} size {b.size:F3}");
        }

        void EnsureMaterials(GameObject go, Shader fallbackShader)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat != null && mat.shader != null && mat.shader.isSupported) continue;
                    var copy = new Material(fallbackShader) { name = (mat != null ? mat.name : r.name) + " (fallback)" };
                    if (mat != null)
                    {
                        Texture tex = null;
                        if (mat.HasProperty("_BaseMap")) tex = mat.GetTexture("_BaseMap");
                        if (tex == null && mat.HasProperty("_MainTex")) tex = mat.GetTexture("_MainTex");
                        if (tex == null) tex = mat.GetTexturePropertyNames().Select(mat.GetTexture).FirstOrDefault(t => t != null);
                        if (tex != null) copy.SetTexture("_BaseMap", tex);
                        if (mat.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", mat.GetColor("_BaseColor"));
                        else if (mat.HasProperty("_Color")) copy.SetColor("_BaseColor", mat.GetColor("_Color"));
                    }
                    fallbackMaterials.Add(copy);
                    mats[i] = copy;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static bool TryBounds(GameObject go, out Bounds bounds)
        {
            bounds = default;
            bool has = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                if (!has) { bounds = r.bounds; has = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return has;
        }

        static void PanelX(StageMesh m, float x, float y, float z, float widthZ, float height, int bottom, int top = -1)
        {
            var p = new Vector3(x, y, z - widthZ * 0.5f);
            var w = Vector3.forward * widthZ;
            var h = Vector3.up * height;
            m.Quad(p, p + w, p + w + h, p + h, bottom, top);
        }

        static BoxCollider AddBox(GameObject target, Vector3 center, Vector3 size)
        {
            var box = target.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            return box;
        }

        void OnDestroy()
        {
            Destroy(shellMesh);
            Destroy(shellMaterial);
            Destroy(paletteTexture);
            foreach (var mat in fallbackMaterials) Destroy(mat);
            fallbackMaterials.Clear();
        }
    }
}

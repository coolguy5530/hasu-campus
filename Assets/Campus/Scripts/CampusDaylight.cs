using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using static UnityEngine.Mathf;

namespace HasuCampus
{
    /// <summary>
    /// The campus by day and through the year (docs/data-not-from-the-dump.md; the user, 2026-12-28). Stage 38 is the
    /// game's December night (学校前2512) and the game has no other campus outdoors, so the day is stage 38 relit with its
    /// own shaders: the light follows the school day's clock (CampusSchedule: Morning, Lunch and After school are the
    /// withdrawn fan site 蓮を散歩's morning, day and dusk, from its viewer's presets; Night is the game's own, untouched),
    /// and the month (CampusSeason) dresses it: December and February keep the game's snow; the other months take the
    /// snow away and green the trees and lawns, March and April adding stage 33's blossom along the gate road where
    /// 蓮を散歩 had its cherry trees, and stage 04's petals falling from it. Shows on the campus play on the game's own
    /// night (the Buds' timelines, Hikari's film): each song's start puts it back and the show's end brings the day again.
    ///
    /// The lightbake shader (RS_LightBake_Add, hasu-web-reader's stageLighting.ts) is unlit: base × _BaseColor ×
    /// _BaseColor_intensity × the baked map, whose night lamps are its light. By day each renderer gets a property block
    /// with a copy of its baked map evened out (its shading kept, its lamps' pools flattened), its colour tinted by the
    /// hour's light, and the trees', lawns' and far hills' textures recoloured; what the night alone has (the lamps'
    /// glow, the moon and its starry dome, the drifting clouds) is hidden, and the story's school yard dome is the sky.
    /// </summary>
    public sealed class CampusDaylight : MonoBehaviour
    {
        public enum Mood { Morning, Day, Dusk, Night }
        public enum Dressing { Winter, Spring, Green }

        public static Mood MoodOf(CampusSchedule.DaySlot slot) => slot switch
        {
            CampusSchedule.DaySlot.Morning => Mood.Morning,
            CampusSchedule.DaySlot.Lunch => Mood.Day,
            CampusSchedule.DaySlot.AfterSchool => Mood.Dusk,
            _ => Mood.Night,
        };

        public static Dressing DressingOf(CampusSeason.Season season) => season switch
        {
            CampusSeason.Season.WinterDec or CampusSeason.Season.WinterFeb => Dressing.Winter,
            CampusSeason.Season.Spring or CampusSeason.Season.SpringMar => Dressing.Spring,
            _ => Dressing.Green,
        };

        /// <summary>
        /// One of 蓮を散歩's lights (its viewer/pipeline.js presets): the direction toward the sun in its frame (x is
        /// stage 38's −x), the sun's, sky's and ground's light (linear, as three.js holds them), the sky's middle band
        /// (sRGB) and its exposure.
        /// </summary>
        readonly struct Lighting
        {
            public readonly Vector3 toSun;
            public readonly Color sun, sky, ground, mid;
            public readonly float exposure;

            public Lighting(Vector3 toSun, Color sun, Color sky, Color ground, string mid, float exposure)
            {
                this.toSun = new Vector3(-toSun.x, toSun.y, toSun.z).normalized;
                this.sun = sun;
                this.sky = sky;
                this.ground = ground;
                ColorUtility.TryParseHtmlString(mid, out this.mid);
                this.exposure = exposure;
            }

            /// <summary>The light on a surface, all round (linear): the sun, most of the sky, a little ground.</summary>
            public Color Ambient => sun + sky * 0.6f + ground * 0.2f;
        }

        static readonly Lighting MorningLight = new Lighting(new Vector3(0.94f, 0.5f, -0.27f), new Color(1.02f, 0.86f, 0.74f),
            new Color(0.205f, 0.178f, 0.425f), new Color(0.118f, 0.088f, 0.232f), "#8a74d6", 0.98f);
        static readonly Lighting DayLight = new Lighting(new Vector3(-0.62f, 0.8f, 0.44f), new Color(0.86f, 0.8f, 0.66f),
            new Color(0.325f, 0.426f, 0.57f), new Color(0.25f, 0.287f, 0.263f), "#7cbcf0", 1f);
        static readonly Lighting DuskLight = new Lighting(new Vector3(-0.9f, 0.3f, 0.16f), new Color(1.1f, 0.61f, 0.39f),
            new Color(0.356f, 0.184f, 0.294f), new Color(0.242f, 0.104f, 0.132f), "#ca819c", 0.96f);

        static Lighting LightOf(Mood mood) => mood == Mood.Morning ? MorningLight : mood == Mood.Dusk ? DuskLight : DayLight;

        /// <summary>How much brighter than its night bake a surface is drawn by day (on the evened-out map).</summary>
        const float DayIntensity = 1.35f;

        // The game's sky by day: the story's school yard set (its own day dome, as Hana Sakeba's day has it).
        const string YardSet = "ppadv159_schoolyard";
        // Stage 33's blossom (the amphitheater's, HikariStage) and stage 04's falling petals.
        const string Branches = "__sc_bg033_sakura.fbx", Blossom = "__sc_bg033_sakura.mat", Petals = "__pt_sakura_hanabira.mat";

        /// <summary>
        /// Where 蓮を散歩 stood its cherry trees (its scene's `sakura` instances, x turned into stage 38's): both sides of the
        /// gate road, the gate, the road past the courtyard and the school's steps.
        /// </summary>
        static readonly Vector2[] CherryTrees =
        {
            new(6.99f, 6.15f), new(-7.8f, 7.51f), new(-8.13f, 9.95f), new(7.05f, 10.09f), new(-8.1f, 13.22f), new(7.26f, 14.7f),
            new(-7.52f, 17.21f), new(7.45f, 18.12f), new(-7.78f, 21.39f), new(7.91f, 22.01f), new(-8.07f, 25.29f), new(7.48f, 26.83f),
            new(-8.1f, 29.93f), new(7.26f, 30.82f), new(-7.45f, 34.58f), new(7.57f, 35.38f), new(-7.37f, 38.22f), new(7.67f, 39.32f),
            new(-7.39f, 43.5f), new(8f, 44.02f), new(-8.2f, 46f), new(-7.64f, 46.07f), new(-13.3f, 47.5f), new(-19.1f, 47.7f),
            new(29f, 48.6f), new(-28.4f, 49.3f), new(30f, 54f), new(4.1f, 69.2f), new(-1.8f, 70.7f),
        };

        static readonly int DLM = Shader.PropertyToID("_Default_LightMap"), BaseColor = Shader.PropertyToID("_BaseColor"),
            BaseIntensity = Shader.PropertyToID("_BaseColor_intensity"), BaseMap = Shader.PropertyToID("_Base_color"),
            UnlitMap = Shader.PropertyToID("_BaseMap"), MainTex = Shader.PropertyToID("_MainTex");

        CampusBootstrap boot;
        Scene scene;
        // stage 38's renderers this relights or recolours, and what the night alone has
        readonly List<Renderer> lit = new List<Renderer>();
        readonly List<Renderer> snow = new List<Renderer>(), glow = new List<Renderer>(), nightSky = new List<Renderer>();
        readonly List<Renderer> snowfall = new List<Renderer>(), clouds = new List<Renderer>(), illumination = new List<Renderer>();
        Renderer sky;
        Bounds? nightDome;
        Light chLight;
        // what Apply changed, to give back
        readonly Dictionary<Renderer, MaterialPropertyBlock> blocks = new Dictionary<Renderer, MaterialPropertyBlock>();
        readonly Dictionary<Renderer, bool> shown = new Dictionary<Renderer, bool>();
        (Color sky, Color equator, Color ground, Color fog) ambient;
        (Color color, float intensity, Quaternion rotation) light;
        bool changed;
        /// <summary>The look on show now; Night and Winter is the game's own (nothing changed).</summary>
        public (Mood mood, Dressing dressing) Look { get; private set; } = (Mood.Night, Dressing.Winter);
        bool showing;
        // the day's own pieces: the sky, the blossom and the petals
        GameObject dome, blossom, petals;
        Material domeMaterial, flowers;
        bool loading;

        /// <summary>Whether the day's sky, blossom and petals are still loading.</summary>
        public bool Loading => loading;
        /// <summary>The day's sky (the yard's dome), the cherry trees and their petals, once loaded.</summary>
        public GameObject Sky => dome;
        public GameObject Trees => blossom;
        /// <summary>How many of 蓮を散歩's cherry trees were planted (none on a laid story set).</summary>
        public int Planted => blossom ? blossom.transform.childCount : 0;
        public GameObject Falling => petals;
        /// <summary>Stage 38's renderers the day relights, its snow and its night sky (the moon's and the stars' dome).</summary>
        public IReadOnlyList<Renderer> Relit => lit;
        public IReadOnlyList<Renderer> Snow => snow;
        public IReadOnlyList<Renderer> NightSky => nightSky;
        /// <summary>December's illumination strings (Densyoku_2512).</summary>
        public IReadOnlyList<Renderer> Illumination => illumination;

        /// <summary>Every look's recoloured textures and evened-out maps, kept for the walk's next visit to the campus.</summary>
        static readonly Dictionary<string, Texture2D> Made = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, Texture2D> madeHere = new Dictionary<string, Texture2D>();

        /// <summary>Relight the campus scene she's on (after its stages and sets are in place); then LoadPieces.</summary>
        public static CampusDaylight Attach(Scene scene, CampusBootstrap boot)
        {
            var go = new GameObject("Daylight");
            SceneManager.MoveGameObjectToScene(go, scene);
            var day = go.AddComponent<CampusDaylight>();
            day.boot = boot;
            day.scene = scene;
            day.Find();
            boot.Performances.Starting += day.ShowStarting;
            boot.Performances.Left += day.ShowLeft;
            return day;
        }

        void Find()
        {
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
            {
                var m = r.sharedMaterial;
                string name = r.name, material = m ? m.name : "";
                // (December's illumination strings, 電飾: a winter night's only)
                if (Under(r.transform, "Densyoku_2512"))
                {
                    illumination.Add(r);
                    continue;
                }
                // (the stage's idle moving lights' beams and floor spots, and the pale-light motes: the night's only)
                if (Under(r.transform, "BeamRoot") || Under(r.transform, "DecalRoot") || name.Contains("pale_light") || name.Contains("PowaFloor"))
                {
                    glow.Add(r);
                    continue;
                }
                if (r is ParticleSystemRenderer)
                {
                    if (HikariStage.IsCloud(r)) clouds.Add(r);
                    else if (material.IndexOf("snow", StringComparison.OrdinalIgnoreCase) >= 0) snowfall.Add(r);
                    continue;
                }
                if (!m) continue;
                // (the field stage's pieces with a baked map are relit with the campus; the 蓮を散歩 mirror's, #177, have none: its
                // day colours stay as they are)
                if (boot.Stage && r.transform.IsChildOf(boot.Stage.transform))
                {
                    if (m.HasProperty(DLM)) lit.Add(r);
                    continue;
                }
                // (the night's dome by where it is: WatchSky may have given it a stand-in material)
                if (Under(r.transform, "Sky_Moon")) { nightSky.Add(r); if (material.StartsWith("Sc_bg036_sky")) sky = r; continue; }
                if (Under(r.transform, "Sc_bg038_Moon")) { nightSky.Add(r); continue; }
                if (!Under(r.transform, "Sc_bg038_Gakuen_all_00")) continue;
                if (material == "Sc_bg038_moon") nightSky.Add(r);
                else if (material.StartsWith("Sc_bg038_gakuen_snow") || name == "Ground_main_Snow") snow.Add(r);
                else if (material == "Sc_bg038_gakuen_light_bc" || name == "ground_light_plane") glow.Add(r);
                else if (m.HasProperty(DLM) || material == "Sc_bg038_gakuen_ground_outfield" || material == "Sc_bg038_gakuen_enkei") lit.Add(r);
            }
            // (measured now, while it's drawn: a hidden renderer's bounds are empty)
            if (sky) nightDome = sky.bounds;
            chLight = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true)).FirstOrDefault(l => l.name == "ChLight");
            Debug.Log($"[campus] daylight: {lit.Count} renderers to relight, {snow.Count} snow, {glow.Count} lamps' glow, {illumination.Count} illumination, " +
                $"{nightSky.Count} night sky, {snowfall.Count} snowfall and {clouds.Count} cloud systems, ChLight {(chLight ? "found" : "missing")}");
        }

        static bool Under(Transform t, string root)
        {
            for (; t; t = t.parent) if (t.name == root) return true;
            return false;
        }

        /// <summary>The look the walk wants now: the game's own during a show, else the clock's and the month's.</summary>
        (Mood, Dressing) Wanted() => showing || boot.Performances.Active
            ? (Mood.Night, Dressing.Winter)
            : (boot.Schedule == null ? Mood.Night : MoodOf(boot.Schedule.Slot), DressingOf(boot.Season));

        void Update()
        {
            if (!boot) return;
            if (showing && !boot.Performances.Active) showing = false; // (a show that never began)
            var want = Wanted();
            if (want != Look || changed) Apply(want);
        }

        /// <summary>Before each song of a show is built (PerformanceSession.Starting): the game's own campus.</summary>
        void ShowStarting(IPerformanceShow show)
        {
            showing = true;
            if (Look != (Mood.Night, Dressing.Winter)) Apply((Mood.Night, Dressing.Winter));
        }

        void ShowLeft()
        {
            showing = false;
            Apply(Wanted());
        }

        /// <summary>Put the game's campus back, then dress and light it as asked.</summary>
        void Apply((Mood mood, Dressing dressing) look)
        {
            changed = false;
            Restore();
            Look = look;
            var (mood, dressing) = look;
            bool day = mood != Mood.Night;
            if (dressing != Dressing.Winter)
            {
                foreach (var r in snow) Hide(r);
                foreach (var r in snowfall) Hide(r);
            }
            if (day || dressing != Dressing.Winter)
                foreach (var r in illumination) Hide(r);
            if (day)
            {
                foreach (var r in glow) Hide(r);
                foreach (var r in nightSky) Hide(r);
                foreach (var r in clouds) Hide(r);
            }
            if (day || dressing != Dressing.Winter)
                foreach (var r in lit) Relight(r, mood, dressing);
            // (the yard's dome only where no story set brings its own day or evening sky)
            bool ownSky = boot.Ground != null && boot.Ground.DaySky && boot.Ground.Shown;
            if (dome) dome.SetActive(day && !ownSky);
            if (day && domeMaterial) Tint(domeMaterial, LightOf(mood));
            if (blossom) blossom.SetActive(dressing == Dressing.Spring);
            if (petals) petals.SetActive(dressing == Dressing.Spring);
            if (day) Sun(LightOf(mood));
        }

        void Hide(Renderer r)
        {
            if (!r || shown.ContainsKey(r)) return;
            shown[r] = r.enabled;
            r.enabled = false;
        }

        /// <summary>A renderer's day: its evened-out map, its colour in the hour's light, its texture recoloured.</summary>
        void Relight(Renderer r, Mood mood, Dressing dressing)
        {
            if (!r || blocks.ContainsKey(r)) return;
            var m = r.sharedMaterial;
            if (!m) return;
            bool day = mood != Mood.Night;
            string material = m.name;
            // (at night only the trees and lawns change, outside winter)
            if (!day && material != "Sc_bg038_gakuen_prop" && material != "Sc_bg038_gakuen_ground_main") return;
            var before = new MaterialPropertyBlock();
            r.GetPropertyBlock(before);
            blocks[r] = before;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            int mapSlot = m.HasProperty(BaseMap) ? BaseMap : m.HasProperty(UnlitMap) ? UnlitMap : MainTex;
            var map = block.HasTexture(mapSlot) ? block.GetTexture(mapSlot) : m.HasProperty(mapSlot) ? m.GetTexture(mapSlot) : null;
            Texture recoloured = null;
            if (map && material == "Sc_bg038_gakuen_prop") recoloured = Remade(map, dressing == Dressing.Winter ? "winter leaves" : "leaves", dressing == Dressing.Winter ? WinterLeaves : Leaves);
            else if (map && material == "Sc_bg038_gakuen_ground_main" && dressing != Dressing.Winter) recoloured = Remade(map, "lawns", Lawns);
            else if (map && day && material == "Sc_bg038_gakuen_enkei") recoloured = Remade(map, "hills", Hills);
            else if (map && day && material == "Sc_bg038_gakuen_ground_outfield") recoloured = Remade(map, "outfield", Outfield);
            if (recoloured)
            {
                block.SetTexture(mapSlot, recoloured);
                if (mapSlot == UnlitMap && m.HasProperty(MainTex)) block.SetTexture(MainTex, recoloured);
            }
            if (day)
            {
                var source = block.HasTexture(DLM) ? block.GetTexture(DLM) : m.HasProperty(DLM) ? m.GetTexture(DLM) : null;
                if (source) block.SetTexture(DLM, Remade(source, "day", Evened));
                var colour = block.HasColor(BaseColor) ? block.GetColor(BaseColor) : m.HasProperty(BaseColor) ? m.GetColor(BaseColor) : Color.white;
                float intensity = block.HasFloat(BaseIntensity) ? block.GetFloat(BaseIntensity) : m.HasProperty(BaseIntensity) ? m.GetFloat(BaseIntensity) : 1;
                var (tint, bright) = Shade(LightOf(mood));
                block.SetColor(BaseColor, DayColour(r, material, colour) * tint);
                block.SetFloat(BaseIntensity, intensity * bright * (source ? DayIntensity : 1));
            }
            r.SetPropertyBlock(block);
        }

        /// <summary>
        /// The colour a renderer takes by day: the night's blue tint on the far buildings, the outfield and the far
        /// hills taken off (ours), the outfield's ground by what each mesh is (its name), the rest as the game has it.
        /// </summary>
        static Color DayColour(Renderer r, string material, Color night)
        {
            if (material == "Sc_bg038_gakuen_tyuukei_02") return new Color(0.8f, 0.8f, 0.8f, night.a);
            if (material == "Sc_bg038_gakuen_enkei") return new Color(0.86f, 0.9f, 0.92f, night.a);
            if (material != "Sc_bg038_gakuen_ground_outfield") return night;
            string n = r.name;
            Color c = n.Contains("grass") || n.EndsWith("_base") ? new Color(0.62f, 0.78f, 0.42f)
                : n.Contains("track_lane") || n.Contains("track_outside") ? new Color(0.86f, 0.52f, 0.42f)
                : n.Contains("track_inside") || n.Contains("soil") ? new Color(0.82f, 0.7f, 0.52f)
                : n.Contains("redtile") ? new Color(0.84f, 0.56f, 0.48f)
                : n.Contains("wood") ? new Color(0.62f, 0.72f, 0.46f)
                : n.Contains("hodou") ? new Color(0.86f, 0.84f, 0.8f)
                : new Color(0.74f, 0.74f, 0.74f);
            c.a = night.a;
            return c;
        }

        /// <summary>The hour's light on a surface against noon's brightest channel (linear, so dusk is as orange as
        /// 蓮を散歩's) and its exposure.</summary>
        static (Color tint, float bright) Shade(Lighting light)
        {
            var c = light.Ambient;
            var noon = DayLight.Ambient;
            float top = Max(noon.r, Max(noon.g, noon.b));
            return (new Color(c.r / top, c.g / top, c.b / top, 1), light.exposure);
        }

        /// <summary>The members' light (ChLight) and the ambient in the sun's direction and colour, the sky's and ground's.</summary>
        void Sun(Lighting hour)
        {
            if (chLight)
            {
                var c = hour.sun.gamma;
                float top = Max(c.r, Max(c.g, c.b));
                chLight.color = new Color(c.r / top, c.g / top, c.b / top);
                chLight.intensity = light.intensity * top;
                chLight.transform.rotation = Quaternion.LookRotation(-hour.toSun);
            }
            RenderSettings.ambientSkyColor = (hour.sky * 1.6f).gamma;
            RenderSettings.ambientEquatorColor = ((hour.sky + hour.ground) * 0.8f).gamma;
            RenderSettings.ambientGroundColor = (hour.ground * 1.6f).gamma;
            RenderSettings.fogColor = hour.mid;
        }

        void Restore()
        {
            foreach (var kv in blocks)
                if (kv.Key) kv.Key.SetPropertyBlock(kv.Value.isEmpty ? null : kv.Value);
            blocks.Clear();
            foreach (var kv in shown)
                if (kv.Key) kv.Key.enabled = kv.Value;
            shown.Clear();
            if (Look.mood != Mood.Night)
            {
                if (chLight)
                {
                    chLight.color = light.color;
                    chLight.intensity = light.intensity;
                    chLight.transform.rotation = light.rotation;
                }
                RenderSettings.ambientSkyColor = ambient.sky;
                RenderSettings.ambientEquatorColor = ambient.equator;
                RenderSettings.ambientGroundColor = ambient.ground;
                RenderSettings.fogColor = ambient.fog;
            }
            else
            {
                // (what the day changes, as the game's night has it)
                if (chLight) light = (chLight.color, chLight.intensity, chLight.transform.rotation);
                ambient = (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.fogColor);
            }
            Look = (Mood.Night, Dressing.Winter);
            if (dome) dome.SetActive(false);
            if (blossom) blossom.SetActive(false);
            if (petals) petals.SetActive(false);
        }

        // ------------------------------------------------------------------ the day's pieces

        /// <summary>
        /// Load the day's pieces: the yard's dome, stage 33's sprays and stage 04's petal material (each held by the
        /// campus's scene), as part of the campus's own load.
        /// </summary>
        public IEnumerator LoadPieces()
        {
            loading = true;
            AssetBundle yard = null, branches = null, blossomBundle = null, petalBundle = null;
            // (the four at once: each waits on its own bundles)
            int left = 0;
            IEnumerator One(string name, Action<AssetBundle> done)
            {
                left++;
                if (BundleStore.Has(name)) yield return BundleStore.LoadGroup(name, done, scene);
                left--;
            }
            StartCoroutine(One(YardSet, b => yard = b));
            StartCoroutine(One(Branches, b => branches = b));
            StartCoroutine(One(Blossom, b => blossomBundle = b));
            StartCoroutine(One(Petals, b => petalBundle = b));
            while (left > 0 && this) yield return null;
            loading = false;
            if (!this) yield break;
            try { Dome(yard); }
            catch (Exception e) { Debug.LogWarning($"[campus] daylight: the day's sky: {e.Message}"); }
            try { Plant(branches, blossomBundle); }
            catch (Exception e) { Debug.LogWarning($"[campus] daylight: the blossom: {e.Message}"); }
            try { Petal(petalBundle); }
            catch (Exception e) { Debug.LogWarning($"[campus] daylight: the petals: {e.Message}"); }
            changed = true;
        }

        /// <summary>The yard set's sky dome, over the campus where stage 38's night dome is and as large.</summary>
        void Dome(AssetBundle bundle)
        {
            var prefab = bundle ? bundle.LoadAsset<GameObject>(YardSet) ?? bundle.GetAllAssetNames().Select(n => bundle.LoadAsset<GameObject>(n)).FirstOrDefault(g => g) : null;
            var source = prefab ? prefab.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.sharedMaterial && r.sharedMaterial.name.IndexOf("skydome", StringComparison.OrdinalIgnoreCase) >= 0) : null;
            if (!source) { Debug.LogWarning($"[campus] daylight: no sky dome in {YardSet} (run uv run tools/make_manifest.py)"); return; }
            dome = Instantiate(source.gameObject, transform);
            dome.name = "Day sky (" + source.sharedMaterial.name + ")";
            foreach (Transform child in dome.transform) Destroy(child.gameObject);
            var r = dome.GetComponent<Renderer>();
            // (its own shader, Unlit/Texture, takes no colour: URP's Unlit draws its texture tinted by the hour)
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            domeMaterial = unlit ? new Material(unlit) : new Material(source.sharedMaterial);
            domeMaterial.name = source.sharedMaterial.name + " (campus)";
            if (unlit) domeMaterial.SetTexture("_BaseMap", source.sharedMaterial.mainTexture);
            r.sharedMaterial = domeMaterial;
            dome.transform.SetPositionAndRotation(Vector3.zero, source.transform.rotation);
            dome.transform.localScale = source.transform.lossyScale;
            if (nightDome is Bounds night)
            {
                // as large as the night's dome and where it is (its bounds, the dome hemispheres both)
                dome.transform.localScale *= night.extents.x / Max(r.bounds.extents.x, 1e-3f);
                var own = r.bounds;
                dome.transform.position += new Vector3(night.center.x - own.center.x, night.min.y - own.min.y, night.center.z - own.center.z);
                Debug.Log($"[campus] daylight: the night's dome {night.min:F0} to {night.max:F0}, the day's {r.bounds.min:F0} to {r.bounds.max:F0}");
            }
            dome.SetActive(false);
            Debug.Log($"[campus] daylight: the sky is {source.sharedMaterial.name}'s texture ({domeMaterial.shader.name}), " +
                $"{r.bounds.size.x:F0} m across at {r.bounds.center:F0}");
        }

        /// <summary>The dome in the hour's light: 蓮を散歩's middle band of the sky against noon's.</summary>
        static void Tint(Material m, Lighting hour)
        {
            var noon = DayLight.mid;
            if (m.HasProperty(BaseColor))
                m.SetColor(BaseColor, new Color(Min(1, hour.mid.r / noon.r), Min(1, hour.mid.g / noon.g), Min(1, hour.mid.b / noon.b), 1));
        }

        /// <summary>A cherry tree of stage 33's dense sprays at each of 蓮を散歩's, a crown over the ground there.</summary>
        void Plant(AssetBundle branches, AssetBundle blossomBundle)
        {
            var tree = branches ? branches.LoadAsset<GameObject>(Branches) : null;
            flowers = blossomBundle ? blossomBundle.LoadAsset<Material>(Blossom) : null;
            var bushL = tree ? tree.transform.Find("Sakura_L1") : null;
            var bushR = tree ? tree.transform.Find("Sakura_R1") : null;
            if (!bushL || !bushR || !flowers) { Debug.LogWarning("[campus] daylight: no stage 33 blossom (run uv run tools/make_manifest.py)"); return; }
            blossom = new GameObject("Cherry trees (stage 33's blossom)");
            blossom.transform.SetParent(transform, false);
            int planted = 0, inSets = 0;
            // the laid story sets' own cherries (their sakura materials), a tree's crown round each
            var theirs = boot.Ground?.Root ? boot.Ground.Root.GetComponentsInChildren<Renderer>()
                .Where(r => r.sharedMaterials.Any(m => m && m.name.IndexOf("sakura", StringComparison.OrdinalIgnoreCase) >= 0))
                .Select(r => { var b = r.bounds; b.Expand(new Vector3(4, 0, 4)); return b; }).ToArray() : Array.Empty<Bounds>();
            var rng = new System.Random(38);
            Physics.SyncTransforms();
            foreach (var at in CherryTrees)
            {
                // (the lowest upward-facing surface of the collision meshes there: the ground, not a roof or someone's capsule)
                var hits = Physics.RaycastAll(new Vector3(at.x, 30, at.y), Vector3.down, 60, ~0, QueryTriggerInteraction.Ignore)
                    .Where(h => h.collider is MeshCollider && h.normal.y > 0.7f).ToArray();
                if (hits.Length == 0) continue;
                // (none where a story set laid on the campus has cherries of its own, CampusStoryGround: the spring gate's along
                // the gate road, the user, 2026-12-29)
                if (theirs.Any(b => b.Contains(new Vector3(at.x, b.center.y, at.y)))) { inSets++; continue; }
                var root = new GameObject("Cherry tree").transform;
                root.SetParent(blossom.transform, false);
                root.position = hits.OrderBy(h => h.point.y).First().point;
                // a crown of seven rooted together 3.6 m up, one standing, one hanging, five leaning out round it: the
                // sprays' planters (part of their meshes, which scripts can't cut) meet in the middle, inside the blossom
                for (int i = 0; i < 7; i++)
                {
                    float turn = (float)rng.NextDouble() * 360;
                    var tilt = i == 0 ? Quaternion.identity : i == 1 ? Quaternion.Euler(180, 0, 0)
                        : Quaternion.Euler(0, (i - 2) * 72 + turn * 0.1f, 0) * Quaternion.Euler(80, 0, 0);
                    var spray = Instantiate(i % 2 == 0 ? bushL : bushR, root, false);
                    spray.localPosition = Vector3.up * 3.6f;
                    spray.localRotation = tilt * Quaternion.Euler(0, turn, 0);
                    spray.localScale = Vector3.one * (i < 2 ? 1.7f : 1.9f);
                    // (the blossom is the first slot; the rest isn't drawn: HikariStage.Blossom)
                    spray.GetComponent<MeshRenderer>().sharedMaterials = new[] { flowers };
                }
                planted++;
            }
            blossom.SetActive(false);
            Debug.Log($"[campus] daylight: {planted} cherry trees of {CherryTrees.Length} ({inSets} where a story set's own cherries are, " +
                $"{theirs.Length} of its renderers)");
        }

        /// <summary>
        /// Stage 04's petals (its pt_sakura_hanabira material, its sheet of four and its sizes, spins and lifetimes) drifting
        /// down from each cherry tree's crown; the emitters and their slow fall are ours.
        /// </summary>
        void Petal(AssetBundle bundle)
        {
            var material = bundle ? bundle.LoadAsset<Material>(Petals) : null;
            if (!material || !blossom) { if (!material) Debug.LogWarning("[campus] daylight: no stage 04 petals (run uv run tools/make_manifest.py)"); return; }
            petals = new GameObject("Petals (stage 04's)");
            petals.transform.SetParent(transform, false);
            foreach (Transform tree in blossom.transform)
            {
                var go = new GameObject("Petals");
                go.transform.SetParent(petals.transform, false);
                go.transform.position = tree.position + Vector3.up * 3.6f;
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.duration = 5;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(7, 12);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.125f);
                main.startRotation3D = true;
                main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, 2 * PI);
                main.gravityModifier = new ParticleSystem.MinMaxCurve(0.006f, 0.02f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 60;
                var emission = ps.emission;
                emission.rateOverTime = 2.5f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 2.2f;
                var sheet = ps.textureSheetAnimation;
                sheet.enabled = true;
                sheet.numTilesX = sheet.numTilesY = 2;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0);
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0, 3.99f);
                var spin = ps.rotationOverLifetime;
                spin.enabled = true;
                spin.separateAxes = true;
                spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(-2 * PI, 2 * PI);
                var drift = ps.noise;
                drift.enabled = true;
                drift.strength = 0.35f;
                drift.frequency = 0.3f;
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.2f));
                go.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
                ps.Play();
            }
            petals.SetActive(false);
        }

        // ------------------------------------------------------------------ the textures

        /// <summary>A texture made from another by a recipe (its pixels' colour per pixel), kept for later visits.</summary>
        Texture2D Remade(Texture source, string recipe, Action<Color32[], int, int> make)
        {
            // (a named texture is the game's, the same on every visit: kept; an unnamed one, made this visit (Hikari's
            // lightmap copy), only for this visit)
            bool named = !string.IsNullOrEmpty(source.name);
            var cache = named ? Made : madeHere;
            string key = recipe + ":" + (named ? source.name : source.GetInstanceID().ToString()) + ":" + source.width + "×" + source.height;
            if (cache.TryGetValue(key, out var done) && done) return done;
            float t0 = Time.realtimeSinceStartup;
            int w = Min(source.width, 2048), h = Min(source.height, 2048);
            var previous = RenderTexture.active;
            var copy = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var made = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = source.name + " (" + recipe + ")",
                wrapMode = source.wrapMode,
                filterMode = source.filterMode,
                anisoLevel = source.anisoLevel,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            try
            {
                Graphics.Blit(source, copy);
                RenderTexture.active = copy;
                made.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(copy);
            }
            var pixels = made.GetPixels32();
            make(pixels, w, h);
            made.SetPixels32(pixels);
            made.Apply(true, true);
            if (!named) made.hideFlags = HideFlags.None;
            cache[key] = made;
            Debug.Log($"[campus] daylight: made {made.name} ({w}×{h}) in {(Time.realtimeSinceStartup - t0) * 1000:F0} ms");
            return made;
        }

        static float Lum(Color32 c) => (c.r * 0.299f + c.g * 0.587f + c.b * 0.114f) / 255;
        static float Blue(Color32 c) => (c.b - (c.r + c.g) * 0.5f) / 255;
        static float Smooth(float e0, float e1, float x) => SmoothStep(0, 1, (x - e0) / (e1 - e0));
        static Color32 Mix(Color32 a, Color b, float t) => new Color32((byte)Clamp(Lerp(a.r, b.r * 255, t), 0, 255),
            (byte)Clamp(Lerp(a.g, b.g * 255, t), 0, 255), (byte)Clamp(Lerp(a.b, b.b * 255, t), 0, 255), a.a);

        /// <summary>
        /// A baked map by day: its shading kept, its range evened out (its 90th percentile, the brightest the night's
        /// lamps don't reach, to full; nothing below 0.62), grey.
        /// </summary>
        static void Evened(Color32[] px, int w, int h)
        {
            // (the 90th percentile of the texels in use, from a histogram of their brightness)
            var counts = new int[256];
            int used = 0;
            foreach (var c in px)
            {
                int l = (int)(Lum(c) * 255);
                if (l < 3) continue;
                counts[l]++;
                used++;
            }
            float p90 = 1;
            for (int l = 0, seen = 0; l < 256 && used > 0; l++)
                if ((seen += counts[l]) >= used * 0.9f) { p90 = Max(l / 255f, 0.05f); break; }
            for (int i = 0; i < px.Length; i++)
            {
                float v = 0.62f + 0.38f * Pow(Clamp01(Lum(px[i]) / p90), 0.7f);
                byte b = (byte)(v * 255);
                px[i] = new Color32(b, b, b, px[i].a);
            }
        }

        static readonly Color LeafDark = new Color(0.10f, 0.20f, 0.08f), LeafLight = new Color(0.52f, 0.70f, 0.30f), LeafSnow = new Color(0.70f, 0.82f, 0.48f);
        static readonly Color HillDark = new Color(0.16f, 0.26f, 0.20f), HillLight = new Color(0.42f, 0.56f, 0.40f);

        /// <summary>The trees' and bushes' atlas: the navy leaves green, their snow light green (left white in winter).</summary>
        static void Leaves(Color32[] px, int w, int h) => Foliage(px, w, h, false, 1);
        static void WinterLeaves(Color32[] px, int w, int h) => Foliage(px, w, h, true, 1);
        /// <summary>The far trees' and hills' darker atlas, lifted to the near one's and greened.</summary>
        static void Hills(Color32[] px, int w, int h) => Foliage(px, w, h, false, 2.4f);

        static void Foliage(Color32[] px, int w, int h, bool winter, float lift)
        {
            for (int y = 0; y < h; y++)
            {
                // (the atlas's bottom sixth is the far hills: all of them greened, not only their bluish snow)
                bool hills = y < h * 0.17f;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    var c = px[i];
                    if (lift != 1) c = new Color32((byte)Min(255, c.r * lift), (byte)Min(255, c.g * lift), (byte)Min(255, c.b * lift), c.a);
                    float l = Lum(c), leaf = hills ? 1 : Smooth(0.015f, 0.06f, Blue(c)), snowy = Smooth(0.42f, 0.62f, l);
                    var white = new Color(l, l, Min(1, l * 1.02f));
                    var g = hills ? Color.Lerp(HillDark, HillLight, Clamp01(l / 0.45f)) : Color.Lerp(LeafDark, LeafLight, Pow(Clamp01(l / 0.5f), 0.8f));
                    g = winter ? Color.Lerp(g, white, snowy) : hills ? g : Color.Lerp(g, LeafSnow, snowy * 0.6f);
                    px[i] = Mix(c, g, leaf);
                }
            }
        }

        static readonly Color GrassDark = new Color(0.30f, 0.42f, 0.18f), GrassLight = new Color(0.52f, 0.64f, 0.30f);

        /// <summary>The paths' and lawns' atlas: the snow painted on the lawns, grass.</summary>
        static void Lawns(Color32[] px, int w, int h)
        {
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float l = Lum(c), lawn = Smooth(0.02f, 0.07f, Blue(c)) * Smooth(0.45f, 0.6f, l);
                px[i] = Mix(c, Color.Lerp(GrassDark, GrassLight, Clamp01((l - 0.55f) / 0.4f)), lawn);
            }
        }

        /// <summary>The outfield's dark atlas lifted to a mid grey (its white lines kept), for DayColour's tints.</summary>
        static void Outfield(Color32[] px, int w, int h)
        {
            for (int i = 0; i < px.Length; i++)
            {
                byte v = (byte)(Clamp01(0.45f + 0.9f * Lum(px[i])) * 255);
                px[i] = new Color32(v, v, v, px[i].a);
            }
        }

        void OnDestroy()
        {
            if (boot && boot.Performances)
            {
                boot.Performances.Starting -= ShowStarting;
                boot.Performances.Left -= ShowLeft;
            }
            // (the scene's own renderers go with it; the light and ambient are the walk's next place's)
            Destroy(domeMaterial);
            foreach (var t in madeHere.Values) Destroy(t);
        }
    }
}

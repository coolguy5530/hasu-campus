using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>The field stage is an approved addition to the walk (docs/data-not-from-the-dump.md).
    /// Its origin is the middle of the curtain at deck height, +z towards the gym.</summary>
    public sealed class FieldStage : MonoBehaviour
    {
        public enum Set { Opening, Closed, Open }
        public Set Current { get; private set; }
        public bool Moving { get; private set; }
        public const float DeckHeight = 1.26f;
        const string Curtain = "__curtain_anm.fbx", Flowers = "ppadv089_flower";
        const float PlaybackSpeed = 5f;
        const float Reach = 3f;

        // Same key-down path in the walk and the play-mode test, as for the virtual stick.
        public Func<KeyCode, bool> KeyDown = Input.GetKeyDown;

        Transform player;
        GameObject panels, screen;
        AnimationClip open, close;
        BoxCollider barrier;
        Collider[] platforms;
        Material scenery, velvet;
        Mesh stageMesh, screenMesh, padMesh;

        public static IEnumerator Load(Transform player, Action<FieldStage> ready)
        {
            if (!BundleStore.Has(Curtain) || !BundleStore.Has(Flowers))
            {
                Debug.LogWarning("[campus] No field stage in the manifest. Run uv run tools/make_manifest.py.");
                yield break;
            }
            AssetBundle rig = null, flowers = null;
            yield return BundleStore.LoadGroup(Curtain, b => rig = b);
            yield return BundleStore.LoadGroup(Flowers, b => flowers = b);
            if (!rig || !flowers) yield break;
            var prefab = rig.LoadAsset<GameObject>(Curtain);
            var clips = rig.LoadAssetWithSubAssets<AnimationClip>(Curtain);
            var open = clips.FirstOrDefault(c => c.name == "Open");
            var close = clips.FirstOrDefault(c => c.name == "Close");
            var gerberas = flowers.LoadAsset<GameObject>(Flowers);
            var shader = Resources.Load<Shader>("FieldStage");
            if (!prefab || !gerberas || !open || !close || !shader)
            {
                Debug.LogError("[campus] Missing field stage curtain, clips, flowers or shader");
                yield break;
            }

            var stage = new GameObject("Bloom Garden Party").AddComponent<FieldStage>();
            stage.player = player;
            stage.open = open;
            stage.close = close;
            stage.Build(prefab, gerberas, shader);
            ready(stage);
        }

        void Build(GameObject curtain, GameObject flowers, Shader shader)
        {
            // Ground_outfield_track_inside, Unity (mirrored x). The straights are 27.9 m apart.
            var centre = new Vector3(163.845f, -16.6248f, 29.236f);
            transform.rotation = Quaternion.LookRotation(new Vector3(-0.966f, 0, -0.2585f));
            transform.position = centre - transform.forward * 4.5f - transform.right * 2f + Vector3.up * DeckHeight;
            scenery = new Material(shader);
            velvet = new Material(shader);
            velvet.SetFloat("_Curtain", 1);
            var set = new StageScenery(transform, flowers);
            padMesh = set.Pad;
            stageMesh = set.Build(scenery);
            Attach(gameObject, stageMesh);
            platforms = set.Platforms.ToArray();
            screen = new GameObject("Floral opening");
            screen.transform.SetParent(transform, false);
            screenMesh = set.Opening();
            Attach(screen, screenMesh);

            // Fit the hall's curved panels to the 14 m opening. Preserve the rig's hierarchy and
            // sample its generic clips directly. Stage 22 has no controller on Curtain_anm.
            panels = Instantiate(curtain, transform, false);
            panels.transform.localScale = new Vector3(1.31f, 1.5f, 0.21f);
            panels.transform.localPosition = new Vector3(0, -0.035f, -0.19f);
            foreach (var r in panels.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.sharedMaterial = velvet;
                r.updateWhenOffscreen = true;
            }
            open.SampleAnimation(panels, open.length);
            barrier = gameObject.AddComponent<BoxCollider>();
            barrier.center = new Vector3(0, 4, 0.08f);
            barrier.size = new Vector3(14, 8, 0.86f);
        }

        void Attach(GameObject go, Mesh mesh)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = scenery;
        }

        // Measure from the actual decks (including the round ends), not a radius around centre
        // stage. Don't close across the player or leave her behind a solid set on the stairs.
        public bool InReach
        {
            get
            {
                if (!player) return false;
                var at = player.position;
                var local = transform.InverseTransformPoint(at);
                if (local.z < 1 || local.z > 16 + Reach || Mathf.Abs(local.x) > 17 + Reach) return false;
                foreach (var deck in platforms)
                    if ((at - deck.ClosestPoint(at)).sqrMagnitude <= Reach * Reach) return true;
                return false;
            }
        }

        void Update()
        {
            if (Moving || !KeyDown(KeyCode.E) || !InReach) return;
            if (Current == Set.Open)
            {
                barrier.enabled = true;
                screen.SetActive(true);
                Current = Set.Opening;
            }
            else StartCoroutine(Draw(Current == Set.Opening));
        }

        IEnumerator Draw(bool closing)
        {
            Moving = true;
            barrier.enabled = true;
            var clip = closing ? close : open;
            for (float t = 0; t < clip.length; t += Time.deltaTime * PlaybackSpeed)
            {
                clip.SampleAnimation(panels, t);
                yield return null;
            }
            clip.SampleAnimation(panels, clip.length);
            // Remove the opening panel only once it is fully hidden.
            if (closing) screen.SetActive(false);
            barrier.enabled = closing;
            Current = closing ? Set.Closed : Set.Open;
            Moving = false;
        }

        void OnGUI()
        {
            if (Moving || Event.current.type != EventType.Repaint || !InReach) return;
            string action = Current == Set.Opening ? "Close curtain" :
                Current == Set.Closed ? "Open curtain" : "Restore opening set";
            GUI.Box(new Rect(Screen.width / 2f - 96, Screen.height - 64, 192, 30), "E   " + action);
        }

        void OnDestroy()
        {
            Destroy(stageMesh);
            Destroy(screenMesh);
            Destroy(padMesh);
            Destroy(scenery);
            Destroy(velvet);
        }
    }
}

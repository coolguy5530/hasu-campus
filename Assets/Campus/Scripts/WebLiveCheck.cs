using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// The web build's concert check (#139, tools/web_live_shots.mjs): in the web player, with livecheck=1 in the page's
    /// query, once the walk is ready it starts a song at each kind of venue and leaves it, logging what it did as
    /// "[campus] livecheck …" for the script, which takes the pictures and the download sizes:
    /// - The Buds after Snowmelt's Otome Anthology at stage 38, from the front block of the crowd (as CampusSmoke);
    /// - a concert of the 1st music hall (the one held in the hall's version she's in, else its first);
    /// - Bloom Garden Party in the 2nd music hall (its songs' own lighting, lasers and cameras; the hall reloads in its
    ///   version, D7);
    /// - the dome's play-off (an off-campus venue, from Places, with its crowd).
    /// Each song plays PlaySeconds of real time (its clock is its audio's), then she leaves; the song's audio logs how far
    /// its clock was from the audio's own time each frame (WebAudioTrack). On the way it notes the shaders on screen and
    /// how much of the screen is Unity's error magenta.
    /// </summary>
    public sealed class WebLiveCheck : MonoBehaviour
    {
        static void Log(string s) => Debug.Log("[campus] livecheck " + s);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Arm()
        {
            if (!HasuPaths.Web || !Application.absoluteURL.Contains("livecheck=1") || FindObjectOfType<WebLiveCheck>()) return;
            var go = new GameObject("Web live check");
            DontDestroyOnLoad(go);
            go.AddComponent<WebLiveCheck>();
        }

        CampusBootstrap boot;
        int failures;

        IEnumerator Start()
        {
            for (float t = 0; t < 900 && (boot == null || boot.state == CampusBootstrap.State.Loading); t += Time.unscaledDeltaTime)
            {
                boot ??= FindObjectOfType<CampusBootstrap>();
                yield return null;
            }
            if (boot == null || boot.state != CampusBootstrap.State.Ready) { Log($"failed: the walk didn't load ({boot?.state})"); yield break; }
            yield return Settle();
            Log($"ready; concerts {(WebLive.Available ? "from the archive" : "unavailable (no window.hasuAssetUrl)")}");

            // The Buds at stage 38, from the front block (CampusSmoke's spot)
            var buds = boot.Buds;
            if (buds == null || !Physics.Raycast(new Vector3(1.5f, 3, 9.5f), Vector3.down, out var hit, 8, ~0, QueryTriggerInteraction.Ignore))
                Fail("buds", "no Buds venue or front block");
            else
            {
                boot.Player.PlaceAt(hit.point, 180);
                boot.Follow.yaw = 180;
                yield return Wait(1);
                yield return Play("buds", buds, 1, 20);
            }

            yield return Hall("hall1", HallConcerts.First, null, 0, 14);
            // (Bloom Garden Party off from the 1st hall, which it doesn't change: the 2nd hall in December's 26, so its
            // concert reloads the hall in 39 and puts 26 back after, D7; on again from the dome)
            boot.SetBloomGardenParty(false);
            yield return Settle();
            yield return Hall("hall2", HallConcerts.Second, "fes-20260330", 0, 30);
            yield return Hall("dome", HallConcerts.Dome, "fes-20250126", 0, 14);
            boot.SetBloomGardenParty(true);
            yield return Settle();

            yield return boot.GoTo(CampusBootstrap.Campus);
            yield return Settle();
            Log($"done: {failures} failed, {WebLive.Bytes / 1e6:F1} MB of recordings fetched in all");
        }

        void Fail(string tag, string why)
        {
            failures++;
            Log($"{tag} failed: {why}");
        }

        /// <summary>Into a venue's place, a concert of it (by id, or the one held in the version she's in), in reach, the song played.</summary>
        IEnumerator Hall(string tag, HallConcerts hall, string liveId, int song, float seconds)
        {
            yield return boot.GoTo(hall.Place);
            yield return Settle();
            var venue = boot.Performances.Venues.All.FirstOrDefault(v => v.Id == hall.VenueId && v.Place == boot.Place);
            if (venue == null) { Fail(tag, $"no venue in {boot.Place}"); yield break; }
            var shows = venue.Shows.OfType<LiveShow>().ToList();
            var show = liveId != null ? shows.FirstOrDefault(s => s.LiveId == liveId) : shows.FirstOrDefault(s => s.Stage == boot.Place) ?? shows.FirstOrDefault();
            if (show == null) { Fail(tag, $"no concert {liveId} at {venue.Name}"); yield break; }
            var r = show.ReachArea;
            var top = new Vector3(r.center.x, show.ReachY + 2, r.yMax - 1);
            var floor = Physics.RaycastAll(top, Vector3.down, 4, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !h.collider.transform.IsChildOf(boot.Player.transform)).OrderBy(h => h.distance).ToList();
            if (floor.Count == 0) { Fail(tag, $"no floor in reach at {top}"); yield break; }
            boot.Player.PlaceAt(floor[0].point, 180);
            boot.Follow.yaw = 180;
            yield return Wait(1);
            yield return Play(tag, show, song, seconds, venue);
        }

        /// <summary>A song started (through its venue's own start where it has one: another version of the hall), played, left.</summary>
        IEnumerator Play(string tag, LiveShow show, int song, float seconds, PerformanceVenues.Venue venue = null)
        {
            var session = boot.Performances;
            venue ??= session.VenueHere;
            var title = show.Songs[song].Title;
            Log($"{tag} start {show.LiveId} \"{title}\" at {boot.Place} ({show.Songs[song].Length:F0} s)");
            float t0 = Time.realtimeSinceStartup;
            long bytes0 = WebLive.Bytes;
            bool started = venue != null && venue.Start != null && venue.Start(show, song) || session.Begin(venue, show, song);
            if (!started) { Fail(tag, session.Error ?? "didn't start"); yield break; }
            // (a concert of another version reloads the hall first, its shows made again, then begins)
            string liveId = show.LiveId;
            for (float t = 0; t < 120 && !(show && show.Active); t += Time.unscaledDeltaTime)
            {
                if (session.Error != null) break;
                yield return null;
                if (!show || !show.Active) show = boot.Concert(liveId) ?? show;
            }
            if (!show) { Fail(tag, "the concert went with its hall"); yield break; }
            if (!show.Active) { Fail(tag, session.Error ?? "the hall's version didn't load"); yield break; }
            // (from the show's view, not walking in the crowd as a song starts: its census and pictures are the stage's)
            session.SetWalking(false);
            while (show.Active && (show.Preparing || session.Duration <= 0) && session.Error == null && Time.realtimeSinceStartup - t0 < 180) yield return null;
            if (!show.Active || session.Duration <= 0) { Fail(tag, session.Error ?? "the song didn't start playing"); yield break; }
            Log($"{tag} playing after {Time.realtimeSinceStartup - t0:F1} s ({(WebLive.Bytes - bytes0) / 1e6:F1} MB of its recording, {BundleStore.LoadedCount} bundles loaded); " +
                $"view {session.ViewName}, note {session.Song?.Note ?? "none"}");
            float began = Time.realtimeSinceStartup, from = session.Seconds;
            bool noted = false;
            while (show.Active && Time.realtimeSinceStartup - began < seconds)
            {
                if (!noted && Time.realtimeSinceStartup - began > Math.Min(8, seconds / 2))
                {
                    noted = true;
                    Log($"{tag} census at {session.Seconds:F1} s: {WebShaders.Line(30)}");
                    yield return Magenta(tag);
                }
                yield return null;
            }
            if (!show.Active) { Fail(tag, session.Error ?? "the song stopped"); yield break; }
            float real = Time.realtimeSinceStartup - began, moved = session.Seconds - from;
            Log($"{tag} played {moved:F1} s of the song in {real:F1} s, at {session.Seconds:F1} s");
            if (moved < real * 0.8f) Fail(tag, $"the song's clock moved {moved:F1} s in {real:F1} s");
            session.Leave();
            yield return Settle();
            Log($"{tag} left, back in {boot.Place}");
        }

        /// <summary>How much of the screen is Unity's error magenta now (a shader the player can't draw).</summary>
        IEnumerator Magenta(string tag)
        {
            yield return new WaitForEndOfFrame();
            var rt = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            ScreenCapture.CaptureScreenshotIntoRenderTexture(rt);
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = was;
            var px = t.GetPixels32();
            int n = px.Count(c => c.r > 230 && c.g < 30 && c.b > 230);
            Log($"{tag} magenta {100f * n / px.Length:F3}% of the screen");
            rt.Release();
            Destroy(rt);
            Destroy(t);
        }

        /// <summary>The walk free again (a place loaded, a hall's version put back) and a moment more.</summary>
        IEnumerator Settle()
        {
            for (float t = 0; t < 300 && (boot.Busy || boot.state != CampusBootstrap.State.Ready); t += Time.unscaledDeltaTime) yield return null;
            yield return Wait(2);
            for (float t = 0; t < 300 && (boot.Busy || boot.state != CampusBootstrap.State.Ready); t += Time.unscaledDeltaTime) yield return null;
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime) yield return null;
        }
    }
}

using System.Collections;
using System.Linq;
using HasuCampus;
using UnityEngine;
using UnityEngine.TestTools;

public abstract class CampusPlayModeTest
{
    /// <summary>
    /// A picture from a camera into out/&lt;name&gt;.png (CampusPictures.Shot: it puts the camera's target back, so a
    /// clip recording it isn't cut off, and check gets the picture's pixels before it's freed).
    /// </summary>
    protected static void Shot(Camera cam, string name, int w = 960, int h = 720, System.Action<Texture2D> check = null)
        => CampusPictures.Shot(cam, name, w, h, null, check);

    /// <summary>
    /// Places' map (P) open, with every place the walk can go on one of its maps or in its list: the M4 places whose data
    /// is here, the members' rooms, the halls and the council room whose data is here, the off-campus venues, and the
    /// campus itself when she's elsewhere.
    /// </summary>
    protected static void EveryPlaceOnTheMap(CampusBootstrap boot)
    {
        var atlas = boot.Menu.Atlas;
        NUnit.Framework.Assert.IsTrue(atlas.Open, "Places' map");
        var on = atlas.Sheets.SelectMany(s => s.nodes).Select(n => n.id).ToList();
        var want = CampusPlaces.Menu.Where(e => CampusPlaces.CanVisit(e.logicalId)).Select(e => e.logicalId)
            .Concat(CampusRooms.All.Select(r => r.id)).Concat(boot.StoryRooms.Select(r => r.id))
            .Concat(CampusPlaces.Venues.Where(v => CampusPlaces.CanVisit(v.id)).Select(v => v.id))
            .Concat(boot.Place != CampusBootstrap.Campus ? new[] { CampusBootstrap.Campus } : new string[0]).ToList();
        var missing = want.Except(on).ToList();
        NUnit.Framework.Assert.IsEmpty(missing, $"places not on Places' maps: {string.Join(", ", missing)}");
    }

    /// <summary>
    /// What a test tears down besides the walk: its own cameras, scenes, bundles. Called last, after the frames below
    /// have let CampusBootstrap.OnDestroy unload its place and destroy the members.
    /// </summary>
    protected virtual IEnumerator TearDownMore() { yield break; }

    /// <summary>The keys a test presses (a game's KeyDown reads them), for one frame each with Press.</summary>
    protected readonly System.Collections.Generic.HashSet<KeyCode> down = new System.Collections.Generic.HashSet<KeyCode>();

    protected IEnumerator Press(KeyCode k)
    {
        down.Add(k);
        yield return null;
        down.Remove(k);
    }

    /// <summary>A frame, then the walk loaded and free again (a place loaded or reloaded); asserts it's Ready.</summary>
    protected static IEnumerator Settled(CampusBootstrap boot, string what = "the walk")
    {
        yield return null;
        for (int i = 0; i < 27000 && (boot.state == CampusBootstrap.State.Loading || boot.Busy); i++) yield return null;
        NUnit.Framework.Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, what + " didn't get Ready");
    }

    /// <summary>Bloom Garden Party turned on or off (CampusSeason), and the place she's in reloaded for it.</summary>
    protected static IEnumerator SetBloomGardenParty(CampusBootstrap boot, bool on)
    {
        boot.SetBloomGardenParty(on);
        yield return Settled(boot, "the walk after Bloom Garden Party " + (on ? "on" : "off"));
        NUnit.Framework.Assert.AreEqual(on, boot.BloomGardenParty);
    }

    /// <summary>Frames until `done`, at most `frames`; asserts it came (`what`).</summary>
    protected static IEnumerator Until(System.Func<bool> done, int frames, string what)
    {
        for (int i = 0; i < frames && !done(); i++) yield return null;
        NUnit.Framework.Assert.IsTrue(done(), what);
    }

    /// <summary>
    /// M10e: a minigame's host (MinigameHosts) built where she stands, `who` hosting it, and she walked up to (from a few
    /// steps out in front of her where she isn't in reach already) till E talks to her, with her prompt.
    /// </summary>
    protected static IEnumerator UpToHost(CampusBootstrap boot, string place, string who)
    {
        var host = boot.Hosts.FirstOrDefault(h => h.host.place == place);
        NUnit.Framework.Assert.IsNotNull(host, $"a host for {place} here");
        NUnit.Framework.Assert.AreEqual(who, host.cast.name, $"who hosts {place}");
        // (from a few steps out in front of her: she's built only near you)
        if (Vector3.Distance(boot.Player.transform.position, host.slot.spot) > CampusBootstrap.TalkDistance)
        {
            var away = host.threshold.outside - host.threshold.at;
            boot.Player.PlaceAt(host.threshold.outside + new Vector3(away.x, 0, away.z).normalized * 2f, host.threshold.yaw);
            boot.Follow.yaw = host.threshold.yaw;
        }
        yield return Until(() => host.slot.member != null, 27000, $"{who} built");
        var her = host.slot.member.transform.position;
        for (int i = 0; i < 300 && boot.Near != host.slot; i++)
        {
            var to = her - boot.Player.transform.position;
            var stick = Quaternion.Euler(0, -boot.Follow.yaw, 0) * new Vector3(to.x, 0, to.z).normalized;
            CampusBootstrap.VirtualStick = new Vector2(stick.x, stick.z);
            CampusBootstrap.VirtualRun = false;
            yield return null;
        }
        CampusBootstrap.VirtualStick = Vector2.zero;
        for (int i = 0; i < 20; i++) yield return null; // (time to read the prompt in the clip)
        NUnit.Framework.Assert.AreEqual(CampusBootstrap.Act.Talk, boot.Here, $"E by {who}");
        NUnit.Framework.Assert.AreEqual($"Talk to {who} · {host.host.offer}", boot.Prompt);
    }

    /// <summary>
    /// E by her host, and her talk read through (`lines` of them, each up a moment for the clip): her offer only on the
    /// last, Start doing nothing before it.
    /// </summary>
    protected static IEnumerator TalkToHost(CampusBootstrap boot, string place, int lines)
    {
        var host = boot.Hosts.First(h => h.host.place == place);
        yield return Until(() => host.slot.member != null && boot.Near == host.slot, 27000, $"{host.cast.name} built and in reach");
        NUnit.Framework.Assert.IsTrue(boot.Interact(), "E talks to her");
        NUnit.Framework.Assert.AreSame(host.slot, boot.Talking);
        NUnit.Framework.Assert.IsTrue(boot.Hud.Talking);
        NUnit.Framework.Assert.AreEqual(host.host.offer, boot.Hud.TalkOffer?.label, "her offer");
        for (int i = 0; i < lines; i++)
        {
            NUnit.Framework.Assert.AreEqual(i, boot.Hud.LineIndex);
            NUnit.Framework.Assert.AreEqual(i == lines - 1, boot.Hud.Offering, $"the offer on line {i + 1} of {lines}");
            for (int f = 0; f < 45; f++) yield return null;
            if (i == lines - 1) break;
            boot.Hud.Accept();
            NUnit.Framework.Assert.AreSame(host.slot, boot.Talking, "Start isn't there before her last line");
            boot.Hud.Next();
        }
        boot.Hud.Next();
        NUnit.Framework.Assert.AreEqual(lines - 1, boot.Hud.LineIndex, $"{lines} lines");
    }

    /// <summary>Out of a minigame (Esc): in front of its host, facing her.</summary>
    protected static void InFrontOfHost(CampusBootstrap boot, string place)
    {
        var host = boot.Hosts.First(h => h.host.place == place);
        NUnit.Framework.Assert.Less(Vector3.Distance(boot.Player.transform.position, host.threshold.outside), 0.5f, $"back in front of {host.cast.name}");
        NUnit.Framework.Assert.Less(Mathf.Abs(Mathf.DeltaAngle(host.threshold.yaw, boot.Player.transform.eulerAngles.y)), 5f, $"facing {host.cast.name}");
        NUnit.Framework.Assert.IsNull(boot.Talking, "no talk forced on her");
    }

    /// <summary>
    /// The HUD's panel drawn into a texture of its own for the pictures and clips (only with CAMPUS_HUD_SHOTS=1: its
    /// shaders need the Metal cache warm), or null; the teardown lets it go.
    /// </summary>
    RenderTexture panelTexture;
    /// <summary>The user's own tip flags, as they were before a test forgot them (restored at teardown).</summary>
    readonly System.Collections.Generic.Dictionary<string, int?> tipsWere = new System.Collections.Generic.Dictionary<string, int?>();

    /// <summary>The minigame's tips shown again for the test's clip; the user's own flags come back at teardown.</summary>
    protected void ForgetTips(params string[] ids)
    {
        foreach (var id in ids)
        {
            string key = MinigameHud.TipPref(id);
            if (!tipsWere.ContainsKey(id)) tipsWere[id] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
        }
        MinigameHud.ForgetTips(ids);
    }

    protected RenderTexture HudShots(CampusBootstrap boot)
    {
        if (CampusPictures.HudShots && panelTexture == null) boot.Hud.Panel.targetTexture = panelTexture = new RenderTexture(1280, 720, 24);
        return panelTexture;
    }

    /// <summary>A 1280 × 720 picture that must show something drawn: not mostly dark, not the error shader's magenta.</summary>
    protected static void Drawn(Camera cam, string name, RenderTexture hud = null) => CampusPictures.Shot(cam, name, 1280, 720, hud, image =>
    {
        int lit = 0, magenta = 0;
        foreach (var p in image.GetPixels32())
        {
            if (p.r + p.g + p.b > 90) lit++;
            if (p.r > 200 && p.g < 60 && p.b > 200) magenta++;
        }
        NUnit.Framework.Assert.Greater(lit, image.width * image.height / 5, name + " is mostly dark");
        NUnit.Framework.Assert.Less(magenta, image.width * image.height / 20, name + " draws the error shader");
    });

    /// <summary>
    /// Take down what the test built, so a test after it in the same run starts clean (members left standing fired their
    /// motions' AnimationEvents into the next test). The bundles stay loaded: MagicaCloth doesn't recover after
    /// AssetBundle.UnloadAllAssetBundles, and BundleStore loads each once (a test that unloads them says so in
    /// TearDownMore, whatever this comment says).
    /// </summary>
    [UnityTearDown]
    public IEnumerator TearDown()
    {
        ClipRecorder.EndAll();
        CampusBootstrap.VirtualStick = null;
        CampusBootstrap.VirtualRun = false;
        Time.timeScale = 1;
        Time.captureFramerate = 0;
        var boot = Object.FindObjectOfType<CampusBootstrap>();
        if (boot != null) Object.Destroy(boot.gameObject);
        if (Camera.main != null) Object.Destroy(Camera.main.gameObject);
        // CampusBootstrap.OnDestroy unloads its place and destroys the members.
        for (int i = 0; i < 5; i++) yield return null;
        if (panelTexture != null) { panelTexture.Release(); Object.Destroy(panelTexture); panelTexture = null; }
        foreach (var kv in tipsWere)
        {
            if (kv.Value is int v) PlayerPrefs.SetInt(MinigameHud.TipPref(kv.Key), v);
            else PlayerPrefs.DeleteKey(MinigameHud.TipPref(kv.Key));
        }
        if (tipsWere.Count > 0) PlayerPrefs.Save();
        tipsWere.Clear();
        yield return TearDownMore();
    }
}

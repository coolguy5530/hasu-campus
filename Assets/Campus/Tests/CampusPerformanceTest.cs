using System.Collections;
using System.IO;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class CampusPerformanceTest : CampusPlayModeTest
{
    // Exercise the real loader, DSP start and sample cursor even on checkouts without
    // a private song. In that case use one second of silent PCM in the test output.
    [UnityTest, Timeout(60000)]
    public IEnumerator AudioClock()
    {
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        string path = PerformanceAudio.HikariPath;
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(BundleStore.OutDir);
            path = Path.Combine(BundleStore.OutDir, "clock.wav");
            using var wave = new BinaryWriter(File.Create(path));
            wave.Write("RIFF".ToCharArray());
            wave.Write(16036);
            wave.Write("WAVEfmt ".ToCharArray());
            wave.Write(16);
            wave.Write((short)1);
            wave.Write((short)1);
            wave.Write(8000);
            wave.Write(16000);
            wave.Write((short)2);
            wave.Write((short)16);
            wave.Write("data".ToCharArray());
            wave.Write(16000);
            wave.Write(new byte[16000]);
        }
        using (var music = new PerformanceAudio(cam, path))
        {
            var first = music.Read();
            while (first.length == 0)
            {
                yield return null;
                first = music.Read();
            }
            var source = cam.GetComponent<AudioSource>();
            source.mute = true;
            Assert.AreEqual(1, Object.FindObjectsOfType<AudioListener>().Length);
            var sample = first;
            while (sample.position < 0.25f)
            {
                yield return null;
                sample = music.Read();
            }
            Assert.Greater(source.timeSamples, 0);
            Assert.AreEqual((float)source.timeSamples / source.clip.frequency, sample.position, 1f / 30);
            Debug.Log($"CAMPUS audio {Path.GetFileName(path)} {sample.position:F3}/{sample.length:F3}s");
        }
        yield return null;
        Assert.IsNull(cam.GetComponent<AudioSource>());
        Assert.IsNull(cam.GetComponent<AudioListener>());
    }

    sealed class Clock : IPerformanceTrack
    {
        public float seconds;
        public bool disposed;
        public float length = 286;
        public (float position, float length) Read() => (seconds, length);
        public void Dispose() => disposed = true;
    }

    static void Picture(Camera cam, string name, bool blue, bool gold)
    {
        Shot(cam, "hikari_" + name, 1280, 720, image =>
        {
            int cool = 0, warm = 0, error = 0;
            foreach (var p in image.GetPixels32())
            {
                if (p.b > 150 && p.b > p.r + 75 && p.g > 75) cool++;
                if (p.r > 185 && p.r > p.b + 100 && p.g > 110) warm++;
                if (p.r > 240 && p.b > 240 && p.g < 20) error++;
            }
            int threshold = image.width * image.height / 100;
            Assert.AreEqual(blue, cool > threshold, $"{name} blue lighting");
            Assert.AreEqual(gold, warm > threshold, $"{name} gold lighting");
            Assert.Less(error, 100, $"{name} error shader");
        });
    }

    [UnityTest, Timeout(600000)]
    public IEnumerator StartWatchAndLeave()
    {
        LogAssert.ignoreFailingMessages = true; // Missing scripts in the game bundles.
        Time.captureFramerate = 30;
        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.spawnMembers = false;
        for (int i = 0; i < 27000 && boot.state == CampusBootstrap.State.Loading; i++) yield return null;
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state);
        var stage = boot.Hikari;
        var show = boot.Performance;
        Assert.IsNotNull(show, "Run uv run tools/make_manifest.py to include the flower material");
        Assert.IsFalse(boot.Interact(), "started away from the stage");
        Vector3 At(float x, float y, float z) => stage.transform.TransformPoint(new Vector3(x, y, z));
        Assert.IsFalse(stage.InReach(At(0, 0, 7.1f)), "behind the wall");
        Assert.IsFalse(stage.InReach(At(0, 0.9f, -7)), "wrong height");
        Assert.IsTrue(stage.InReach(At(0, 0, 0)));
        Assert.IsTrue(stage.InReach(At(0, -0.19f, -4.6f)));
        Assert.IsTrue(Physics.Raycast(At(0, 2, -8), Vector3.down, out var hit, 3));
        boot.Follow.yaw = stage.transform.eulerAngles.y;
        boot.Player.PlaceAt(hit.point, boot.Follow.yaw);
        var player = boot.Player;
        for (int i = 0; i < 10; i++) yield return null;
        var feet = player.transform.position;
        var before = cam.transform.position;
        var mask = cam.cullingMask;
        Assert.AreEqual("Start performance", boot.Hud.PromptText);
        boot.Hud.ToggleMenu();
        Assert.IsFalse(boot.Interact());
        boot.Hud.ToggleMenu();
        boot.Hud.ToggleMap();
        Assert.IsFalse(boot.Interact());
        boot.Hud.ToggleMap();

        var clock = new Clock();
        show.OpenTrack = _ => clock;
        var ui = CampusPictures.HudShots ? new RenderTexture(1280, 720, 24) : null;
        if (ui) boot.Hud.Panel.targetTexture = ui;
        try
        {
            var clip = ClipRecorder.Begin("hikari-performance", cam, ui);
            for (int i = 0; i < 30; i++) yield return null;
            boot.KeyDown = k => k == KeyCode.E;
            yield return null;
            boot.KeyDown = _ => false;
            Assert.IsTrue(boot.Performing);
            Assert.IsTrue(boot.Player.held);
            Assert.IsFalse(boot.Follow.enabled);
            Assert.IsFalse(boot.Interact(), "double start");
            yield return boot.GoTo("06");
            Assert.AreEqual(CampusBootstrap.Campus, boot.Place);
            CampusBootstrap.VirtualStick = Vector2.up;
            IEnumerator Watch(float from, int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    clock.seconds = from + i / 30f;
                    yield return null;
                }
            }
            yield return Watch(0, 42);
            Shot(cam, "hikari_warm", 1280, 720);
            yield return Watch(25.5f, 68);
            Picture(cam, "blend", true, false);
            yield return Watch(27.77f, 88);
            Picture(cam, "blue", true, false);
            yield return Watch(68.5f, 151);
            Picture(cam, "wave", true, true);
            yield return Watch(73.54f, 160);
            Picture(cam, "gold", false, true);
            for (int i = 0; i < 50; i++)
            {
                show.MoveView(0.36f, 0.14f, -0.04f);
                clock.seconds += 1f / 30;
                yield return null;
            }
            yield return Watch(282.5f, 104);
            Assert.AreEqual(feet, player.transform.position);
            CampusBootstrap.VirtualStick = Vector2.zero;
            clock.seconds = 286;
            for (int i = 0; i < 20; i++) yield return null;
            Assert.Greater(Directory.GetFiles(clip.End(), "*.jpg").Length, 620);
        }
        finally
        {
            if (ui)
            {
                boot.Hud.Panel.targetTexture = null;
                ui.Release();
                Object.Destroy(ui);
            }
        }
        Assert.IsTrue(clock.disposed);
        Assert.IsFalse(boot.Performing);
        Assert.AreSame(player, boot.Player);
        Assert.IsFalse(player.held);
        Assert.IsTrue(boot.Follow.enabled);
        Assert.AreEqual(mask, cam.cullingMask);
        Assert.Less(Vector3.Distance(before, cam.transform.position), 0.05f);
        Assert.AreEqual("Start performance", boot.Hud.PromptText);
        clock = new Clock { seconds = 27.5f };
        Assert.IsTrue(boot.Interact(), "HUD start after natural end");
        yield return null;
        boot.KeyDown = k => k == KeyCode.Escape;
        yield return null;
        boot.KeyDown = _ => false;
        Assert.IsTrue(clock.disposed);
        Assert.IsFalse(boot.Busy);
        Assert.AreEqual(mask, cam.cullingMask);
        Assert.Less(Vector3.Distance(feet, player.transform.position), 0.04f);

        clock = new Clock { length = 0 };
        Assert.IsTrue(boot.Interact());
        yield return null;
        Assert.IsTrue(boot.Performing);
        show.Leave();
        Assert.IsTrue(clock.disposed, "cancel while loading");
        Assert.IsFalse(boot.Busy);
        show.OpenTrack = _ => throw new FileNotFoundException();
        Assert.IsFalse(boot.Interact());
        Assert.IsFalse(boot.Busy);
        Assert.IsNotNull(show.Error);
    }
}

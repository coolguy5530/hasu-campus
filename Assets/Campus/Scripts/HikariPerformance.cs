using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// Hikari no Naka de Hana Saite at the amphitheater (M16): the first show of the PerformanceSession. Its camera cuts
    /// (HikariCamera), its composed visuals (HikariField and what it builds), its music file and the optional local dance
    /// (HikariDance: the eight on the deck, loaded as it starts, the clock waiting for them) are its own; the walk's
    /// locking and giving back, the clock, failure, the drag and Leave are the session's. The members below report the
    /// session while this show is the one playing (CampusPerformanceTest drives Hikari through them).
    /// </summary>
    public sealed class HikariPerformance : MonoBehaviour, IPerformanceShow
    {
        const string Name = "Hikari no Naka de Hana Saite";
        static readonly PerformanceSong[] Song = { new PerformanceSong { Title = Name } };
        static readonly int[] Nobody = Array.Empty<int>();

        internal Texture Flowers;
        internal PerformanceSession Session;
        public string DancePath { get; set; }
        public bool Preparing => dance != null && !dance.Ready;
        public int PerformerCount => dance?.Count ?? 0;
        public string CreditDirectory { get; set; }
        public Func<Camera, IPerformanceTrack> OpenTrack = cam => new PerformanceAudio(cam, PerformanceAudio.HikariPath);
        public bool Active => Session != null && ReferenceEquals(Session.Show, this);
        public float Seconds => Active ? Session.Seconds : 0;
        public float Duration => Active ? Session.Duration : 0;
        public string Error => Session != null && ReferenceEquals(Session.FailedShow, this) ? Session.Error : null;

        HikariField field;
        HikariDance dance;
        Coroutine loading;

        void Awake()
        {
            CreditDirectory = HasuPaths.PerformanceMedia("hikari-credits");
            DancePath = HasuPaths.PerformanceMedia("hikari-dance.bin");
        }

        public void MoveView(float yawDegrees, float pitchDegrees, float distance)
        {
            if (Active) Session.MoveView(yawDegrees, pitchDegrees, distance);
        }

        public void Leave()
        {
            if (Active) Session.Leave();
        }

        // ------------------------------------------------------------------ the show

        string IPerformanceShow.Title => Name;
        string IPerformanceShow.Subtitle => null;
        IReadOnlyList<PerformanceSong> IPerformanceShow.Songs => Song;
        // (the dancers' walking copies, while they're on the deck; without the local dance the living campus is only
        // frozen, as with a menu open)
        IReadOnlyCollection<int> IPerformanceShow.HiddenMembers(PerformanceSong song) => dance != null ? HikariDance.Members : Nobody;
        bool IPerformanceShow.Crowd => false;
        bool IPerformanceShow.Preparing => Preparing;
        ViewLimits IPerformanceShow.Limits => new ViewLimits(42, -10, 24, -2, 6);

        IPerformanceTrack IPerformanceShow.OpenTrack(Camera camera, PerformanceSong song) => OpenTrack(camera);

        void IPerformanceShow.Begin(Camera camera, PerformanceSong song)
        {
            field = new HikariField(camera, transform);
            field.Build(Flowers, CreditDirectory);
            // (the dancers, once loaded, would stay for a Replay: Unload takes them)
            if (dance != null) return;
            dance = HikariDance.Open(transform, DancePath);
            if (dance != null) loading = StartCoroutine(dance.Load());
        }

        void IPerformanceShow.Draw(Camera camera, float seconds, ViewAdjust view)
        {
            var shot = HikariCamera.Sample(seconds, field.HasCredits);
            shot.Apply(camera, transform, view.Yaw, view.Pitch, view.Distance);
            dance?.Draw(seconds);
            field.Draw(seconds);
        }

        void IPerformanceShow.End()
        {
            field?.Dispose();
            field = null;
        }

        // The dancers' costumes and microphones (their own scene) go, and the character light gets back its layer and
        // mask. The M15 set, its flowers and its lighting stay with the campus; HikariStage.Release frees their bundles
        // with the place.
        void IPerformanceShow.Unload()
        {
            if (loading != null) StopCoroutine(loading);
            loading = null;
            dance?.Dispose();
            dance = null;
        }

        string IPerformanceShow.Describe(Exception error) =>
            error is FileNotFoundException ? "Music missing. Add Local/hikari.ogg." : "Couldn’t play Hikari.";

        void OnDisable() => Leave();
    }
}

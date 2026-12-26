using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// Hikari no Naka de Hana Saite at the amphitheater (M16): the first show of the PerformanceSession. Its camera cuts
    /// (HikariCamera), its composed visuals (HikariField and what it builds) and its music file are its own; the walk's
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
        public string CreditDirectory { get; set; }
        public Func<Camera, IPerformanceTrack> OpenTrack = cam => new PerformanceAudio(cam, PerformanceAudio.HikariPath);
        public bool Active => Session != null && ReferenceEquals(Session.Show, this);
        public float Seconds => Active ? Session.Seconds : 0;
        public float Duration => Active ? Session.Duration : 0;
        public string Error => Session != null && ReferenceEquals(Session.FailedShow, this) ? Session.Error : null;

        HikariField field;

        void Awake() => CreditDirectory = HasuPaths.PerformanceMedia("hikari-credits");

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
        // (no performers: the living campus is only frozen, as with a menu open)
        IReadOnlyCollection<int> IPerformanceShow.HiddenMembers(PerformanceSong song) => Nobody;
        bool IPerformanceShow.Crowd => false;
        ViewLimits IPerformanceShow.Limits => new ViewLimits(42, -10, 24, -2, 6);

        IPerformanceTrack IPerformanceShow.OpenTrack(Camera camera, PerformanceSong song) => OpenTrack(camera);

        void IPerformanceShow.Begin(Camera camera, PerformanceSong song)
        {
            field = new HikariField(camera, transform);
            field.Build(Flowers, CreditDirectory);
        }

        void IPerformanceShow.Draw(Camera camera, float seconds, ViewAdjust view)
        {
            var shot = HikariCamera.Sample(seconds, field.HasCredits);
            shot.Apply(camera, transform, view.Yaw, view.Pitch, view.Distance);
            field.Draw(seconds);
        }

        void IPerformanceShow.End()
        {
            field?.Dispose();
            field = null;
        }

        // (nothing of the venue's changes during the song: the M15 set, its flowers and its lighting stay with the
        // campus, and HikariStage.Release frees their bundles with the place)
        void IPerformanceShow.Unload() { }

        string IPerformanceShow.Describe(Exception error) =>
            error is FileNotFoundException ? "Music missing. Add Local/hikari.ogg." : "Couldn’t play Hikari.";

        void OnDisable() => Leave();
    }
}

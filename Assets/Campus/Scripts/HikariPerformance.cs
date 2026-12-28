using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// Hikari no Naka de Hana Saite at the amphitheater (M16): the first show of the PerformanceSession. Its camera cuts
    /// (HikariCamera), its composed visuals (HikariField and what it builds) and its music file are its own; the dance
    /// reconstructed from the film lives on the film-dance branch, not main (the user, 2026-12-28). The walk's locking
    /// and giving back, the clock, failure, the drag and Leave are the session's. The members below report the session
    /// while this show is the one playing (CampusPerformanceTest drives Hikari through them).
    /// </summary>
    public sealed class HikariPerformance : MonoBehaviour, IPerformanceShow
    {
        const string Name = "Hikari no Naka de Hana Saite";
        static readonly PerformanceSong[] Song = { new PerformanceSong { Title = Name } };
        static readonly int[] Nobody = Array.Empty<int>();

        internal Texture Flowers;
        // The set it plays on, whose shots 7-9 canopy follows the show's clock.
        internal HikariStage Stage;
        internal PerformanceSession Session;
        public bool Preparing => false;
        public string CreditDirectory { get; set; }
        /// <summary>The song's clock: its local file (private: never in the web player, which refuses it and says why).</summary>
        public Func<Camera, IPerformanceTrack> OpenTrack = cam =>
            HasuPaths.Web ? throw new PerformanceSong.PrivateMusicException() : new PerformanceAudio(cam, PerformanceAudio.HikariPath);
        public bool Active => Session != null && ReferenceEquals(Session.Show, this);
        public float Seconds => Active ? Session.Seconds : 0;
        public float Duration => Active ? Session.Duration : 0;
        public string Error => Session != null && ReferenceEquals(Session.FailedShow, this) ? Session.Error : null;

        HikariField field;

        void Awake()
        {
            CreditDirectory = HasuPaths.PerformanceMedia("hikari-credits");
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
        // (none hidden: the living campus is only frozen, as with a menu open; hiding the members, M17's recommendation
        // D8, waits for the user's word)
        IReadOnlyCollection<int> IPerformanceShow.HiddenMembers(PerformanceSong song) => Nobody;
        bool IPerformanceShow.Crowd => false;
        ViewLimits IPerformanceShow.Limits => new ViewLimits(42, -10, 24, -2, 6);
        // (one camera, its cuts; no walking about: the field's visuals are the camera's)
        IReadOnlyList<string> IPerformanceShow.Views => null;
        bool IPerformanceShow.Walkable => false;
        // (she watches hidden: the camera goes all over the deck and the terraces she stands on)
        bool IPerformanceShow.HidesPlayer => true;

        IPerformanceTrack IPerformanceShow.OpenTrack(Camera camera, PerformanceSong song) => OpenTrack(camera);

        void IPerformanceShow.Begin(Camera camera, PerformanceSong song)
        {
            field = new HikariField(camera, transform);
            field.Build(Flowers, CreditDirectory);
            if (Stage) Stage.ShowLook(true);
        }

        void IPerformanceShow.Draw(Camera camera, float seconds, ViewAdjust view)
        {
            var shot = HikariCamera.Sample(seconds, field.HasCredits);
            shot.Apply(camera, transform, view.Yaw, view.Pitch, view.Distance);
            field.Draw(seconds);
            if (Stage) Stage.Cue(seconds);
        }

        // The set's canopy and look, then the field, in #71's order.
        void IPerformanceShow.End()
        {
            // The set's show-only canopy and look first, so nothing thrown below leaves them on the walk.
            if (Stage)
            {
                Stage.Cue(-1);
                Stage.ShowLook(false);
            }
            field?.Dispose();
            field = null;
        }

        // (End took down everything of the song's. The M15 set, its flowers and its lighting stay with the campus, and
        // HikariStage.Release frees their bundles with the place)
        void IPerformanceShow.Unload() { }

        string IPerformanceShow.Describe(Exception error) =>
            error is PerformanceSong.PrivateMusicException ? PerformanceSong.PrivateOnWeb("Hikari")
            : error is FileNotFoundException ? "Music missing. Add Local/hikari.ogg." : "Couldn’t play Hikari.";

        void OnDisable() => Leave();
    }
}

using UnityEngine;
using static UnityEngine.Mathf;

namespace HasuCampus
{
    /// <summary>Shots in amphitheater space. The song, not the frame rate, decides when to cut.
    /// Positions, lens choices and blocking are our estimates from the supplied movie (M16).</summary>
    static class HikariCamera
    {
        // The screen above the deck, the one high in the sky during the credits, and the
        // surrounding photos all stay in stage space, including when the viewer takes over.
        public static readonly Vector3 Singer = new Vector3(0, 1.62f, 0);
        public static readonly Vector3 Credit = new Vector3(0, 14, 8);
        public const float FirstCredit = 127.5f, CreditInterval = 5.25f;
        public const float LastCredit = FirstCredit + 25 * CreditInterval;

        public readonly struct Shot
        {
            public readonly Vector3 target;
            public readonly float yaw, pitch, distance, lens, roll;

            public Shot(Vector3 target, float yaw, float pitch, float distance, float lens, float roll = 0)
            {
                this.target = target;
                this.yaw = yaw;
                this.pitch = pitch;
                this.distance = distance;
                this.lens = lens;
                this.roll = roll;
            }

            public void Apply(Camera cam, Transform stage, float pan, float tilt, float zoom)
            {
                float elevation = Clamp(pitch + tilt, -58, 90);
                var angle = Quaternion.Euler(elevation, yaw + pan, roll);
                float range = distance * Pow(1.08f, zoom);
                var eye = target + angle * Vector3.back * range;
                if (eye.y < 0.32f) eye.y = 0.32f;
                cam.transform.SetPositionAndRotation(stage.TransformPoint(eye), stage.rotation * angle);
                // Keep a landscape shot's horizontal coverage on narrower windows.
                float fit = Max(1, (16f / 9) / cam.aspect);
                cam.fieldOfView = Min(100, 2 * Rad2Deg * Atan(fit * Tan(lens * Deg2Rad * 0.5f)));
            }

            public static Shot Between(Shot a, Shot b, float t) => new Shot(
                Vector3.Lerp(a.target, b.target, t), Lerp(a.yaw, b.yaw, t), Lerp(a.pitch, b.pitch, t),
                Lerp(a.distance, b.distance, t), Lerp(a.lens, b.lens, t), Lerp(a.roll, b.roll, t));
        }

        // Orbit angles, distance, height of the point of interest, vertical FOV and bank.
        static Shot Deck(float yaw, float pitch, float distance, float height = 1.62f, float lens = 39, float roll = 0)
            => new Shot(Vector3.up * height, yaw, pitch, distance, lens, roll);

        // A real dolly past the lit frame, with enough room to see both the bezel and the set.
        static Shot Portrait(float yaw, float pitch, float distance, float roll = 0)
            => new Shot(Singer + Vector3.up * 0.10f, yaw, pitch, distance, 37.5f, roll);

        static Shot Move(float t, float start, float end, Shot a, Shot b)
        {
            float u = InverseLerp(start, end, t);
            return Shot.Between(a, b, Lerp(u, SmoothStep(0, 1, u), 0.55f));
        }

        // Each row ends at a cut or a change in the dolly move, in song seconds.
        static readonly (float end, Shot from, Shot to)[] Shots =
        {
            // On the real stage: audience, a cut straight down, alternating sides and
            // then a canted view right up against the steps.
            (3.33f, Deck(0, 5, 18, 1.72f, 35), Deck(0, 5, 15.4f, 1.68f, 35)),
            (5.54f, Deck(-4, 90, 9.1f, 0, 39), Deck(5, 90, 8.3f, 0, 39)),
            (7.88f, Portrait(-19, -10, 6.6f), Portrait(-6, -7, 5.1f)),
            (12.92f, Portrait(28, 4, 8.5f, -3), Portrait(9, 0, 5.5f)),
            (16.58f, Deck(-24, -4, 9), Deck(6, 3, 8.7f)),
            (19.75f, Portrait(16, 2, 5.9f), Portrait(-8, -3, 5.2f)),
            (22.25f, Deck(-25, 24, 8.2f), Deck(-8, 7, 6.8f)),
            (23.83f, Deck(32, -7, 9, 1.46f, 48, -12), Deck(14, -7, 8, 1.46f, 48, -9)),
            (25.67f, Portrait(-12, -8, 5.6f), Portrait(5, -6, 5)),

            // Pull back across the first flowers, then crane high enough to see the field.
            (27.21f, Deck(7, -10, 6.7f, 1.65f, 50), Deck(0, -4, 13, 1.45f, 46)),
            (29.46f, Deck(0, -4, 13, 1.45f, 46), Deck(0, 8, 26, 1.18f, 36)),
            (31.33f, Deck(-16, -14, 7.3f, 3.1f, 46), Deck(-4, -10, 6.5f, 2, 45)),
            (33.17f, Portrait(11, 7, 5.6f), Portrait(1, 4, 5.1f)),
            (36.92f, Deck(-38, -4, 11.5f, 1.3f), Deck(-6, -3, 9, 1.4f)),
            (40.83f, Deck(15, 15, 10), Portrait(-6, 2, 5.6f)),
            (44.5f, Portrait(17, -3, 5.25f), Portrait(-15, 0, 7)),
            (47.96f, Portrait(-21, -9, 6.4f, 6), Portrait(15, -3, 5.5f)),
            (51.62f, Deck(9, -4, 10.2f), Deck(26, 4, 8.2f)),
            (55.38f, Portrait(-12, 5, 5.15f), Portrait(9, 2, 5.25f)),
            (60.79f, Portrait(14, -5, 5.75f), Deck(-12, 6, 9.8f)),
            (64.12f, Portrait(-21, -7, 6.3f), Portrait(4, -4, 5.15f)),
            (67.38f, Portrait(16, 1, 5.35f), Portrait(-13, 4, 6.15f)),

            // Follow the floor pattern into gold, look up into the ring of pictures,
            // then roll out of the wide establishing shot as the camera approaches.
            (70.33f, Deck(-12, 40, 9.5f, 1.1f), Deck(13, 31, 7.9f, 1.1f)),
            (72.67f, Deck(17, -17, 8.7f, 3.1f, 57, -9), Deck(-14, -13, 10.6f, 3, 53, -5)),
            (75.17f, Portrait(-14, -7, 5.7f), Portrait(7, -4, 5.3f)),
            (83.88f, Deck(22, 5, 24, 4.4f, 42, 11), Deck(-20, -3, 8, 1.75f, 40)),
            (86.04f, Deck(-28, -5, 10.8f, 1.45f), Deck(6, -5, 10, 1.45f)),
            (88.04f,
                new Shot(new Vector3(-2.2f, 6, 6.5f), -16, -23, 11, 54, -4),
                new Shot(new Vector3(-0.35f, 7.32f, 9.35f), 12, -21, 3.25f, 43, 3)),
            (90.62f, Deck(27, -10, 7.4f, 2, 49), Deck(4, -6, 8, 1.9f, 49)),
            (95.12f, Portrait(-15, -5, 5.65f), Portrait(11, 0, 5.25f)),
            (99.17f, Deck(25, 0, 10, 2), Portrait(-9, 7, 6.8f)),
            (100.58f, Deck(5, 90, 10, 0, 34), Deck(28, 90, 11, 0, 34)),
            (102.42f, Deck(-28, -3, 18, 1.65f, 47, 10), Deck(-9, -4, 15, 1.62f, 43, 7)),
            (105.42f, Deck(-20, 14, 8), Portrait(11, 6, 6)),
            (107.79f, Deck(-30, 90, 8.5f, 0), Deck(0, 90, 10.5f, 0)),
            (109.38f, Portrait(16, -5, 5.6f), Portrait(1, 2, 5.1f)),
            (113.1f, Deck(-12, 7, 7), Deck(12, 25, 17, 2.2f)),
            (116.4f, Deck(12, 25, 17, 2.2f), Deck(2, -10, 26, 15)),
        };

        public static Shot Sample(float t, bool hasScreens)
        {
            // No gallery to approach when playing just the lights and music.
            if (!hasScreens && t >= 86.04f && t < 88.04f)
                return Move(t, 86.04f, 88.04f, Deck(6, -5, 10, 1.45f), Deck(27, -10, 7.4f, 2, 49));
            float start = 0;
            // Snap cuts to the same local frame as the picture, but interpolate the
            // camera continuously at the display rate between them.
            foreach (var shot in Shots)
            {
                float cut = Round(shot.end * HikariScreens.Fps) / HikariScreens.Fps;
                if (t < cut) return Move(t, start, cut, shot.from, shot.to);
                start = cut;
            }

            // The stage leaves frame. Move past a real framed picture in the stars.
            if (hasScreens && t < LastCredit)
            {
                var far = new Shot(Credit + Vector3.right * 2.95f, 2, -17, 11.2f, 36);
                if (t < FirstCredit)
                    return Move(t, 116.4f, FirstCredit, Shots[Shots.Length - 1].to, far);
                // A continuous arc across each pair of pictures. No snap on the cut.
                float u = PingPong((t - FirstCredit) / CreditInterval, 1);
                return Shot.Between(far,
                    new Shot(Credit + Vector3.right * 1.74f, -6, -14, 9.4f, 35), SmoothStep(0, 1, u));
            }
            float end = hasScreens ? LastCredit : 116.4f;
            if (t < end + 5) return Move(t, end, end + 5, Deck(9, -9, 20, 14), Deck(-10, 12, 17));
            if (t < 279)
                return Deck(24 * Sin((t - end - 5) * 0.14f) - 10, 12 + 9 * Sin((t - end - 5) * 0.29f),
                    14 + 3 * Cos((t - end - 5) * 0.24f));
            return Move(t, 279, 288, Deck(0, 6, 16), Deck(0, 5, 18, 1.72f, 35));
        }
    }
}

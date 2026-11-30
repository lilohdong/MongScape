using System;

namespace Mongscape.Domain
{
    // Laser corridor of the prison remake (plan mongscape-prison-remake 2): red beams across the dark corridor after each cell
    // (PrisonCourse.CorridorChunks chunks). Only moves the runner already has:
    //   Ankle: one beam low over the floor, jumped over.
    //   Chest: two thick beams at chest height (one over the other), ducked under. Two lines so it reads apart from the
    //          ankle beam from far away (owner 2026-12-01).
    //   Sweep: a vertical beam floor to ceiling that slides from wall to wall across the three lanes; side-step out of its
    //          way (from visit 2).
    // A beam blinks twice and brightens just before the runner reaches it (no text). Touching one: alarm, the screen edge
    // flashes red, the runner staggers (the mine obstacle's time) and the warden comes 2 m closer. While staggering the
    // next beam is not judged (the mine obstacle rule). Beams stand at least MinGap apart so a jump and a duck never overlap.
    public enum LaserKind { Ankle, Chest, Sweep }

    public readonly struct LaserBeam
    {
        public readonly float Z; public readonly LaserKind Kind; public readonly bool Moving;
        public LaserBeam(float z, LaserKind kind, bool moving = false) { Z = z; Kind = kind; Moving = moving; }
    }

    public static class PrisonLasers
    {
        // Beam heights over the floor (m). The standing eye is about 1.6 m, the ducked eye about 0.8 m. The chest pair sits
        // ChestSpread above and below ChestHeight.
        public const float AnkleHeight = .32f, ChestHeight = 1.25f, ChestSpread = .1f;
        // A moving beam drifts this far up and down around its height, over MovePeriod seconds.
        public const float MoveRange = .2f, MovePeriod = 2.6f;
        // The sweep beam: from SweepReach left of the centre lane to SweepReach right and back over SweepPeriod seconds;
        // the runner is touched within SweepHalfWidth of it (lanes are 2.2 m apart, so the next lane over is safe).
        public const float SweepReach = 2.6f, SweepPeriod = 3.2f, SweepHalfWidth = .55f, SweepHeight = 2.6f;
        public const float MinGap = 8f;
        // The warning: the last WarnSeconds before the beam, two blinks, then it stays bright until passed.
        public const float WarnSeconds = .9f;
        // How far the warden comes on a touch.
        public const float HitLunge = 2f;
        public static float Length => PrisonCourse.CorridorChunks * RouteSurface.Length;

        // Beams of the corridor after a cell, by visit (metres from the corridor's start).
        // Visit 1: three still beams. Visit 2: four, one sweeping wall to wall, one chest pair drifting. Visit 3: five, the
        // sweep and two drifting chest pairs.
        public static LaserBeam[] Layout(int visit)
        {
            if (visit <= 1) return new[] { new LaserBeam(10f, LaserKind.Ankle), new LaserBeam(24f, LaserKind.Chest), new LaserBeam(38f, LaserKind.Ankle) };
            if (visit == 2) return new[] { new LaserBeam(8f, LaserKind.Chest), new LaserBeam(18f, LaserKind.Ankle), new LaserBeam(29f, LaserKind.Sweep), new LaserBeam(40f, LaserKind.Chest, true) };
            return new[] { new LaserBeam(6f, LaserKind.Ankle), new LaserBeam(15f, LaserKind.Chest, true), new LaserBeam(24f, LaserKind.Sweep), new LaserBeam(33f, LaserKind.Ankle), new LaserBeam(42f, LaserKind.Chest, true) };
        }

        public static float Height(LaserBeam beam, float time)
        {
            float h = beam.Kind == LaserKind.Ankle ? AnkleHeight : beam.Kind == LaserKind.Chest ? ChestHeight : 0f;
            return beam.Moving ? h + MoveRange * (float)Math.Sin(time * Math.PI * 2 / MovePeriod) : h;
        }
        // Where the sweep beam stands across the corridor (m from the centre lane).
        public static float SweepX(float time) => SweepReach * (float)Math.Sin(time * Math.PI * 2 / SweepPeriod);

        // Brightness of a beam the runner is secondsAhead from (1 = normal): two blinks in the warning, then bright.
        public static float Brightness(float secondsAhead)
        {
            if (secondsAhead > WarnSeconds || secondsAhead < -.3f) return 1f;
            if (secondsAhead <= 0f) return 2.4f;
            float u = 1f - secondsAhead / WarnSeconds;
            int quarter = Math.Min(3, (int)(u * 4f));
            return quarter == 0 || quarter == 2 ? .25f : 2.4f;
        }

        // Does crossing this beam touch it? Ankle: only a jump clears it. Chest: only a duck clears it. Sweep: only being
        // out of its way across the corridor (runnerX: metres from the centre lane).
        public static bool Touches(LaserBeam beam, bool airborne, bool ducking, float runnerX, float time)
            => beam.Kind == LaserKind.Ankle ? !airborne : beam.Kind == LaserKind.Chest ? !ducking : Math.Abs(runnerX - SweepX(time)) < SweepHalfWidth;

        // The beam the runner crossed going from corridor z0 to z1 this tick (-1: none).
        public static int Crossed(LaserBeam[] beams, float z0, float z1)
        {
            if (beams == null || z1 <= z0) return -1;
            for (int i = 0; i < beams.Length; i++) if (z0 < beams[i].Z && z1 >= beams[i].Z) return i;
            return -1;
        }
    }
}

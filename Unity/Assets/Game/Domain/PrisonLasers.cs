using System;

namespace Mongscape.Domain
{
    // Laser corridor of the prison remake (plan mongscape-prison-remake 2): red beams across the dark corridor that replace
    // the flat stretch after each cell. Only moves the runner already has:
    //   Ankle: a beam low over the floor, jumped over.  Chest: a beam at chest height, ducked under.
    // A beam blinks twice and brightens just before the runner reaches it (no text). Touching one: alarm, the screen edge
    // flashes red, the runner staggers (the mine obstacle's time) and the warden comes 2 m closer. While staggering the
    // next beam is not judged (the mine obstacle rule). Beams stand at least MinGap apart so a jump and a duck never overlap.
    public enum LaserKind { Ankle, Chest }

    public readonly struct LaserBeam
    {
        public readonly float Z; public readonly LaserKind Kind; public readonly bool Moving;
        public LaserBeam(float z, LaserKind kind, bool moving = false) { Z = z; Kind = kind; Moving = moving; }
    }

    public static class PrisonLasers
    {
        // Beam heights over the floor (m). The standing eye is about 1.6 m, the ducked eye about 0.8 m.
        public const float AnkleHeight = .32f, ChestHeight = 1.22f;
        // A moving beam drifts this far up and down around its height, over MovePeriod seconds.
        public const float MoveRange = .22f, MovePeriod = 2.6f;
        public const float MinGap = 8f;
        // The warning: the last WarnSeconds before the beam, two blinks, then it stays bright until passed.
        public const float WarnSeconds = .9f;
        // How far the warden comes on a touch.
        public const float HitLunge = 2f;

        // Beams of the corridor after a cell, by visit (local metres from the corridor's start).
        // Visit 1: three still beams. Visit 2: four, one drifting. Visit 3: five, two drifting.
        public static LaserBeam[] Layout(int visit)
        {
            if (visit <= 1) return new[] { new LaserBeam(6f, LaserKind.Ankle), new LaserBeam(14f, LaserKind.Chest), new LaserBeam(22f, LaserKind.Ankle) };
            if (visit == 2) return new[] { new LaserBeam(6f, LaserKind.Chest), new LaserBeam(14f, LaserKind.Ankle), new LaserBeam(22f, LaserKind.Chest, true), new LaserBeam(30f, LaserKind.Ankle) };
            return new[] { new LaserBeam(6f, LaserKind.Ankle), new LaserBeam(14f, LaserKind.Chest, true), new LaserBeam(22f, LaserKind.Ankle), new LaserBeam(30f, LaserKind.Chest, true), new LaserBeam(38f, LaserKind.Ankle) };
        }

        public static float Height(LaserBeam beam, float time)
        {
            float h = beam.Kind == LaserKind.Ankle ? AnkleHeight : ChestHeight;
            return beam.Moving ? h + MoveRange * (float)Math.Sin(time * Math.PI * 2 / MovePeriod) : h;
        }

        // Brightness of a beam the runner is secondsAhead from (1 = normal): two blinks in the warning, then bright.
        public static float Brightness(float secondsAhead)
        {
            if (secondsAhead > WarnSeconds || secondsAhead < -.3f) return 1f;
            if (secondsAhead <= 0f) return 2.4f;
            float u = 1f - secondsAhead / WarnSeconds;
            int quarter = Math.Min(3, (int)(u * 4f));
            return quarter == 0 || quarter == 2 ? .25f : 2.4f;
        }

        // Does crossing this beam touch it? Ankle: only a jump clears it. Chest: only a duck clears it.
        public static bool Touches(LaserBeam beam, bool airborne, bool ducking)
            => beam.Kind == LaserKind.Ankle ? !airborne : !ducking;

        // The beam the runner crossed going from local z0 to z1 this tick (-1: none).
        public static int Crossed(LaserBeam[] beams, float z0, float z1)
        {
            if (beams == null || z1 <= z0) return -1;
            for (int i = 0; i < beams.Length; i++) if (z0 < beams[i].Z && z1 >= beams[i].Z) return i;
            return -1;
        }
    }
}

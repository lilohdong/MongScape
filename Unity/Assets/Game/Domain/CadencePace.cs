using System;

namespace Mongscape.Domain
{
    // Running speed from the cadence (steps a minute over the last 3 s): 70 % of the base speed walking, 100 % at the running
    // cadence, 130 % sprinting (Factor). The distance chase (ChaseDistance) compares this pace with the chaser's.
    // The lag and pressure below are no longer used by the run rules (the old police gauge); kept for the tests.
    public sealed class CadencePace
    {
        public const float Walk = .7f, Run = 1f, Sprint = 1.3f;
        // Half widths of the blends around RunCadence and SprintCadence (steps a minute).
        public const float WalkBlend = 15f, SprintBlend = 10f;
        // Scale change per second (smooths step noise), lag before the police react, pressure rise and fall per second.
        public const float ScaleRate = .6f, LagSeconds = 3f, PressureRise = .22f, PressureFall = .5f;
        // The pace gauge fills to 1 (the police pounce: one warning in the mine). Outside the mine it shows up to LegacyMaxPressure.
        public const float MaxPressure = 1f, LegacyMaxPressure = .75f;
        // Target cadence: the bottom of the running stage, a little under RunCadence so a steady jog never lags.
        public const float TargetBelowRun = 10f;
        public float Scale { get; private set; } = 1f;
        public float LagFor { get; private set; }
        public bool Lagging => LagFor > LagSeconds;
        public float Pressure { get; private set; }
        // After stepping off the cart the pace rests for 3 s: the gauge does not fill and the lag stays at 0 (owner, 2026-11-27).
        public const float OffCartGrace = 3f;
        public float SinceCart { get; private set; } = 1000f;
        // Call once a frame; true while on foot and past the grace after the cart. The run starts on foot with no grace.
        public bool OnFootActive(float dt, bool riding)
        {
            SinceCart = riding ? 0f : Math.Min(1000f, SinceCart + Math.Max(0f, dt));
            return !riding && SinceCart >= OffCartGrace;
        }
        // Distance chase (2026-11-30): one straight line per stretch, so every step faster is a little faster (no flat
        // running stage): Walk at RunCadence - WalkSpan and below, Run at RunCadence, Sprint at SprintCadence + SprintBlend.
        public const float WalkSpan = 30f;
        public static float Factor(float stepsPerMinute, MotionTuning tuning)
        {
            tuning ??= new MotionTuning();
            float spm = float.IsNaN(stepsPerMinute) ? 0 : Math.Max(0, stepsPerMinute);
            float run = tuning.RunCadence, top = tuning.SprintCadence + SprintBlend, low = run - WalkSpan;
            if (spm <= low) return Walk;
            if (spm < run) return Walk + (Run - Walk) * (spm - low) / WalkSpan;
            if (spm < top) return Run + (Sprint - Run) * (spm - run) / Math.Max(1f, top - run);
            return Sprint;
        }
        public static float Target(MotionTuning tuning) => (tuning ?? new MotionTuning()).RunCadence - TargetBelowRun;
        // enabled: on foot in a camera run or a keyboard run (F and J in turn are its steps). Off (riding, the cart's rest): base speed, no pace pressure.
        public void Tick(float dt, bool enabled, float stepsPerMinute, MotionTuning tuning, float target) => Tick(dt, enabled, stepsPerMinute, tuning, target, true, false);
        // tracked: the camera sees the player. While it does not, everything holds where it was (the last speed, the lag and the
        // police), so stepping out of view is never better than standing still (QA 2026-11-25 M6).
        // stairs: on or right before a stair chunk the pace rests: no slow-down below the running speed, no lag and the police
        // fall back. The stair exercise (knee raises, the upper body's pull-down) is slower than running in place (QA H2).
        public void Tick(float dt, bool enabled, float stepsPerMinute, MotionTuning tuning, float target, bool tracked, bool stairs) => Tick(dt, enabled, stepsPerMinute, tuning, target, tracked, stairs, false);
        // highKnees: high knees in place (MotionClassifier.HighKneeRunning): like the stairs, never below the running pace
        // (owner 2026-11-30). The runner's speed and the distance chase both use this Scale.
        public void Tick(float dt, bool enabled, float stepsPerMinute, MotionTuning tuning, float target, bool tracked, bool stairs, bool highKnees)
        {
            if (dt <= 0 || float.IsNaN(dt)) return;
            if (enabled && !tracked) return;
            float goal = !enabled ? Run : stairs || highKnees ? Math.Max(Run, Factor(stepsPerMinute, tuning)) : Factor(stepsPerMinute, tuning);
            Scale = Scale < goal ? Math.Min(goal, Scale + ScaleRate * dt) : Math.Max(goal, Scale - ScaleRate * dt);
            LagFor = enabled && !stairs && stepsPerMinute < target ? LagFor + dt : 0;
            Pressure = Lagging ? Math.Min(MaxPressure, Pressure + PressureRise * dt) : Math.Max(0, Pressure - PressureFall * dt);
        }
        public void Reset() { Scale = 1f; LagFor = 0; Pressure = 0; SinceCart = 1000f; }
        // After the police pounce the gauge drops to half and the lag starts over.
        public void Halve() { Pressure *= .5f; LagFor = 0; }
    }
}

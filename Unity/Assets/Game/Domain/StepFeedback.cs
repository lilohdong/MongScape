using System;
using System.Collections.Generic;

namespace Mongscape.Domain
{
    // What counts as a step in play, for the step signal next to the camera window (exhibition 2026-12-03): a foot running in
    // place, a raised knee on the stairs, an arm swing (upper body), the F and J keys, or W on the stairs with the keyboard.
    public enum StepIcon { Foot, Knee, Arm, Keys, StairKey }

    // The step signal (no text, owner 2026-12-03): every counted step lights the left or the right icon in turn; three bars show
    // the speed stage (walk, run, sprint) from the steps seen; no step for StaleSeconds dims it all ("not recognised").
    // Fed once a frame with a running count from whatever counts steps now; a change of source is not a step.
    public sealed class StepFeedback
    {
        public const double StaleSeconds = 1.2, PopSeconds = .3, WindowSeconds = 3;
        public StepIcon Icon { get; private set; }
        // The side of the latest step: 0 left, 1 right (the next one lights the other side unless the source says).
        public int Side { get; private set; } = 1;
        public int Steps { get; private set; }
        public double LastStep { get; private set; } = double.NegativeInfinity;
        private int lastCount = int.MinValue;
        private readonly Queue<double> times = new Queue<double>();

        // count: the source's running total; side: 0 or 1 when the source knows it (the keys), -1 to alternate.
        public void Observe(double now, StepIcon icon, int count, int side = -1)
        {
            if (icon != Icon || lastCount == int.MinValue || count < lastCount) { Icon = icon; lastCount = count; return; }
            if (count == lastCount) return;
            int added = count - lastCount; lastCount = count;
            Steps += added; LastStep = now;
            for (int i = 0; i < Math.Min(added, 4); i++) times.Enqueue(now);
            Side = side == 0 || side == 1 ? side : added % 2 == 1 ? 1 - Side : Side;
        }
        public bool Stale(double now) => now - LastStep > StaleSeconds;
        // 1 right at a step, falling to 0 over PopSeconds (the lit icon's pop).
        public float Pop(double now) { double t = (now - LastStep) / PopSeconds; return t < 0 || t >= 1 ? 0f : (float)(1 - t); }
        // Steps a minute over the last WindowSeconds of counted steps; 0 once stale.
        public float StepsPerMinute(double now)
        {
            while (times.Count > 0 && now - times.Peek() > WindowSeconds) times.Dequeue();
            if (Stale(now) || times.Count < 2) return 0f;
            double first = times.Peek(), span = Math.Max(LastStep - first, 1e-3);
            return (float)(60 * Math.Min((times.Count - 1) / span, times.Count / Math.Max(now - first, 1e-3)));
        }
        // Lit bars: 0 standing, 1 walking, 2 running, 3 sprinting.
        // The player's cadence settings (the stage limits); null for the defaults.
        public MotionTuning Tuning { get; set; }
        public int Bars(double now)
        {
            switch (Cadence.Stage(StepsPerMinute(now), Tuning))
            {
                case CadenceStage.Walk: return 1;
                case CadenceStage.Run: return 2;
                case CadenceStage.Sprint: return 3;
                default: return 0;
            }
        }
        public void Reset() { Steps = 0; Side = 1; LastStep = double.NegativeInfinity; lastCount = int.MinValue; times.Clear(); }
    }
}

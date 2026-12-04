using System;
using System.Collections.Generic;

namespace Mongscape.Domain
{
    // The six axes of "내 몸 지표" on the result screen, clockwise from the top (owner 2026-12-04, plan B).
    public enum BodyAxis { Quickness, Flexibility, Endurance, Agility, Strength, Focus }

    // Axis names and the 더보기 lines in one place: renaming an axis is one line here.
    public static class BodyAxisText
    {
        public const string Quickness = "순발력", Flexibility = "유연성", Endurance = "지구력", Agility = "민첩성",
            Legs = "하체 힘", Arms = "팔 힘", Focus = "집중력";
        public const string Title = "내 몸 지표", ShortRun = "30초 넘게\n달리면 보여요", Empty = "-";
        public const string ExplainTitle = "내 몸 지표는 이렇게 봐요", ExplainNote = "웹캠으로 잰 값이라 실제와 다를 수 있어요";

        // The upper body has no legs to measure: its strength axis is the arms (stair pull-downs and arm swings).
        public static string Name(BodyAxis axis, PlayStyle style)
        {
            switch (axis)
            {
                case BodyAxis.Quickness: return Quickness;
                case BodyAxis.Flexibility: return Flexibility;
                case BodyAxis.Endurance: return Endurance;
                case BodyAxis.Agility: return Agility;
                case BodyAxis.Strength: return style == PlayStyle.UpperBody ? Arms : Legs;
                default: return Focus;
            }
        }
        // One line per axis for 더보기, in the play style's own words.
        public static string Explain(BodyAxis axis, PlayStyle style)
        {
            switch (axis)
            {
                case BodyAxis.Quickness: return style == PlayStyle.UpperBody ? "'팔 벌려!'가 뜬 뒤 팔을 벌리기까지 걸린 시간. 빠를수록 높아요" : "'점프!'가 뜬 뒤 뛰기까지 걸린 시간. 빠를수록 높아요";
                case BodyAxis.Flexibility: return "숙일 때 얼마나 깊이 숙였나";
                case BodyAxis.Endurance: return "달리기 속도를 얼마나 오래 고르게 유지했나";
                case BodyAxis.Agility: return style == PlayStyle.UpperBody ? "피해야 할 때 얼마나 일찍 몸을 기울였나" : "피해야 할 때 얼마나 일찍 옆으로 비켰나";
                case BodyAxis.Strength: return style == PlayStyle.UpperBody ? "팔을 얼마나 크게 당기고 흔들었나" : "무릎을 얼마나 높이 들었나";
                default: return "만난 장애물을 얼마나 피했나";
            }
        }
    }

    // What a run records for the body axes. The bootstrap and the cue director feed it frame by frame; BodyScore turns it
    // into 0 to 100. Every sample is in the units the scoring constants use (seconds, torso shares).
    public sealed class BodyLog
    {
        public readonly List<float> JumpReactions = new List<float>();
        public readonly List<float> SideMargins = new List<float>();
        public readonly List<float> CrouchDepths = new List<float>();
        public readonly List<float> LimbSizes = new List<float>();
        public int ObstaclesMet { get; private set; }
        public int ObstaclesAvoided { get; private set; }
        // On foot (no cart, no stairs) and tracked: all of it, at running pace or more, and the pace itself for steadiness.
        public double FootSeconds { get; private set; }
        public double RunningSeconds { get; private set; }
        private double paceWeight, paceSum, paceSquares;
        // A crouch or a limb move being measured: its deepest/largest value so far.
        private bool crouching; private float crouchPeak;
        private double limbUntil = -1; private float limbPeak;

        public void Reset()
        {
            JumpReactions.Clear(); SideMargins.Clear(); CrouchDepths.Clear(); LimbSizes.Clear();
            ObstaclesMet = ObstaclesAvoided = 0; FootSeconds = RunningSeconds = paceWeight = paceSum = paceSquares = 0;
            crouching = false; crouchPeak = 0; limbUntil = -1; limbPeak = 0;
        }
        // Seconds from the '점프!' cue to the jump (a jump already under way when the cue came is not a sample).
        public void Jump(float seconds) { if (Valid(seconds)) JumpReactions.Add(Math.Max(0f, seconds)); }
        // Seconds left before a side obstacle when the runner got out of its way (0 when it was hit).
        public void SideMargin(float seconds) { if (Valid(seconds)) SideMargins.Add(Math.Max(0f, seconds)); }
        public void Obstacle(bool avoided) { ObstaclesMet++; if (avoided) ObstaclesAvoided++; }
        // Each frame: whether the body is crouched and how far the shoulders are down (torso shares). One sample per crouch:
        // its deepest point.
        public void Crouch(bool down, float depth)
        {
            if (down) { if (!crouching) { crouching = true; crouchPeak = 0; } if (Valid(depth)) crouchPeak = Math.Max(crouchPeak, depth); return; }
            if (crouching && crouchPeak > 0) CrouchDepths.Add(crouchPeak);
            crouching = false; crouchPeak = 0;
        }
        // Each frame: a knee step on the stairs (upper body: an arm pull or swing) starts a short window, and the largest lift
        // in it is the sample (knee over thigh, or arm travel over the torso). edge: the step happened this frame.
        public const double LimbWindowSeconds = .5;
        public void Limb(double now, bool edge, float size)
        {
            if (limbUntil >= 0 && now > limbUntil) { LimbSizes.Add(limbPeak); limbUntil = -1; }
            if (edge && limbUntil < 0) { limbUntil = now + LimbWindowSeconds; limbPeak = 0; }
            if (limbUntil >= 0 && Valid(size)) limbPeak = Math.Max(limbPeak, size);
        }
        // Each tracked frame on foot (not in the cart, not on the stairs): the cadence stage and the steps a minute.
        public void Foot(double seconds, CadenceStage stage, float stepsPerMinute)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds)) return;
            FootSeconds += seconds;
            if (stage >= CadenceStage.Run) RunningSeconds += seconds;
            if (stage >= CadenceStage.Walk && Valid(stepsPerMinute) && stepsPerMinute > 0)
            { paceWeight += seconds; paceSum += stepsPerMinute * seconds; paceSquares += (double)stepsPerMinute * stepsPerMinute * seconds; }
        }
        // How much the pace wavered while moving: standard deviation over mean (0 = perfectly even). NaN without data.
        public double PaceVariation
        {
            get
            {
                if (paceWeight <= 0) return double.NaN;
                double mean = paceSum / paceWeight; if (mean <= 0) return double.NaN;
                double variance = Math.Max(0, paceSquares / paceWeight - mean * mean);
                return Math.Sqrt(variance) / mean;
            }
        }
        // Ends a crouch or a limb window still open when the run ends.
        public void Finish() { Crouch(false, 0); if (limbUntil >= 0) { LimbSizes.Add(limbPeak); limbUntil = -1; } }
        private static bool Valid(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    // The run's six numbers: 0 to 100, or null ("-") when the axis had too few samples. Shown only after MinRunSeconds.
    public sealed class BodyStats
    {
        public readonly int?[] Values = new int?[6];
        public bool TooShort;
        public int? this[BodyAxis axis] => Values[(int)axis];
    }

    // Turns the log into scores. Every number that sets a score is here, shared by every mode that shows the axes
    // (an easy mode later uses the same conversion).
    public static class BodyScore
    {
        public const float MinRunSeconds = 30f;
        // An axis needs this many samples (moves, obstacles) to show a number.
        public const int MinSamples = 2;
        public const double MinFootSeconds = 10;
        // Jump reaction: 0.3 s or quicker 100, 1.2 s or slower 0.
        public const float JumpBest = .3f, JumpWorst = 1.2f;
        // Side margin: out of the way 2 s or more before the obstacle 100, at it (or hit) 0.
        public const float SideBest = 2f, SideWorst = 0f;
        // Crouch depth (shoulders down, torso shares): full body 0.3 to 1.0, upper body (a forward bend) 0.25 to 0.9.
        public const float CrouchLow = .3f, CrouchHigh = 1f, UpperCrouchLow = .25f, UpperCrouchHigh = .9f;
        // Knee lift over the thigh: 0.2 to 0.9 (knee near hip height). Arm travel over the torso: 0.3 to 1.2.
        public const float KneeLow = .2f, KneeHigh = .9f, ArmLow = .3f, ArmHigh = 1.2f;
        // Endurance: the share of time at running pace, and evenness (pace variation 0 full marks, 0.35 or more none).
        public const double EnduranceShareWeight = .7, EnduranceEvenWeight = .3, PaceVariationWorst = .35;

        public static BodyStats Compute(BodyLog log, PlayStyle style, float runSeconds)
        {
            var s = new BodyStats();
            if (log == null || !(runSeconds >= MinRunSeconds)) { s.TooShort = true; return s; }
            bool upper = style == PlayStyle.UpperBody;
            s.Values[(int)BodyAxis.Quickness] = Average(log.JumpReactions, v => Scale(v, JumpWorst, JumpBest));
            s.Values[(int)BodyAxis.Agility] = Average(log.SideMargins, v => Scale(v, SideWorst, SideBest));
            s.Values[(int)BodyAxis.Flexibility] = Average(log.CrouchDepths, v => upper ? Scale(v, UpperCrouchLow, UpperCrouchHigh) : Scale(v, CrouchLow, CrouchHigh));
            s.Values[(int)BodyAxis.Strength] = Average(log.LimbSizes, v => upper ? Scale(v, ArmLow, ArmHigh) : Scale(v, KneeLow, KneeHigh));
            s.Values[(int)BodyAxis.Endurance] = Endurance(log.FootSeconds, log.RunningSeconds, log.PaceVariation);
            s.Values[(int)BodyAxis.Focus] = log.ObstaclesMet < MinSamples ? (int?)null : Round(100.0 * log.ObstaclesAvoided / log.ObstaclesMet);
            return s;
        }
        public static int? Endurance(double footSeconds, double runningSeconds, double paceVariation)
        {
            if (!(footSeconds + 1e-6 >= MinFootSeconds)) return null;
            double share = Math.Max(0, Math.Min(1, runningSeconds / footSeconds));
            double even = double.IsNaN(paceVariation) ? 0 : Math.Max(0, Math.Min(1, 1 - paceVariation / PaceVariationWorst));
            return Round(100 * (EnduranceShareWeight * share + EnduranceEvenWeight * even));
        }
        // value at zero gives 0, at full gives 100, linear between and clamped (zero may be above full: smaller is better).
        public static double Scale(double value, double zero, double full)
        {
            if (Math.Abs(full - zero) < 1e-6) return 0;
            return 100 * Math.Max(0, Math.Min(1, (value - zero) / (full - zero)));
        }
        private static int? Average(List<float> samples, Func<double, double> score)
        {
            if (samples == null || samples.Count < MinSamples) return null;
            double sum = 0; foreach (var v in samples) sum += score(v);
            return Round(sum / samples.Count);
        }
        private static int Round(double v) => (int)Math.Max(0, Math.Min(100, Math.Round(v, MidpointRounding.AwayFromZero)));
    }
}

using System;

namespace Mongscape.Domain
{
    // Numbers of the distance chase (owner decision 2026-11-30, experiment branch feature/distance-chase). All in one place so
    // the owner can tune them after playing: "StartGap 9 -> 11" is enough to say what to change.
    public static class ChaseTuning
    {
        // The gap to the section's chaser in metres: where it starts in every section, and the most it can grow to.
        public const float StartGap = 9f, MaxGap = 12f;
        // Metres the gap changes per second for each 1.0 of pace difference (pace 1.0 = the section's base speed).
        public const float GapPerPace = 6f;
        // An obstacle, a fence, a set of bars or a banana: the runner staggers for StaggerSeconds at StaggerPace of the speed.
        public const float StaggerSeconds = .8f, StaggerPace = .1f;
        // Stairs: while the knee beat is late the runner climbs at StairStallPace; the chaser climbs at StairChaserPace.
        public const float StairStallPace = .15f, StairChaserPace = .9f;
        // The chaser's speed: the runner's own usual cadence over the first BaselineSeconds on foot (steps a minute), held
        // between BaselineMinSpm and BaselineMaxSpm, turned into a pace (CadencePace.Factor) and taken at ChaserShare.
        public const float BaselineSeconds = 20f, BaselineMinSpm = 90f, BaselineMaxSpm = 150f, ChaserShare = .95f;
        // The chaser gets faster with the run's distance: +ChaserRampPerKm of its pace per 1000 m, at most ChaserPaceMax.
        public const float ChaserRampPerKm = .08f, ChaserPaceMax = 1.2f;
        // The chaser is seen (behind the runner, the zoo mirror) from ShowGap; the screen edges pulse from DangerGap.
        public const float ShowGap = 5f, DangerGap = 3f;
        // The close cue sounds when the gap falls to CueGap; the sharp ears trait adds SharpEarsGap per level.
        public const float CueGap = ShowGap, SharpEarsGap = 2f;
        // The shield (held) pushes the chaser ShieldPush metres back when the gap falls to ShieldTriggerGap; the loyalty
        // trait does the same once per run with a monkey of the troop.
        public const float ShieldTriggerGap = 1.5f, ShieldPush = 6f;
        // Seen by the prison searchlight: the warden lunges this far closer.
        public const float AlarmLunge = 4f;
        // The zoo's iron gate stretch: the lion sprints at this share of its pace.
        public const float GatePace = 1.15f;
        // Seconds the chase rests after stepping off the cart (the same rest as the cadence, CadencePace.OffCartGrace).
        public const float OffCartRest = 3f;
        // The tutorial never ends in a capture: the gap stops here.
        public const float TutorialFloor = 2f;
    }

    // The one distance between the runner and the section's chaser (police in the mine, the lion in the zoo, the warden in
    // the prison). It opens and closes with the difference of the two paces; 0 is the capture. No warnings, no gauges.
    public sealed class ChaseDistance
    {
        public float Gap { get; private set; } = ChaseTuning.StartGap;
        // 0 far away (the full gap), 1 at the heels.
        public float Closeness => 1f - Gap / ChaseTuning.MaxGap;
        public bool Caught => Gap <= 0f;
        // The runner's usual cadence once the first BaselineSeconds are measured (steps a minute, before the clamp).
        public float MeasuredSpm => baselineTime > 0f ? baselineSum / baselineTime : 0f;
        public bool BaselineReady => baselineTime >= ChaseTuning.BaselineSeconds;
        // The cadence the chaser runs from: the measured one (clamped) once ready, the floor until then.
        public float BaselineSpm => BaselineReady ? Clamp(MeasuredSpm, ChaseTuning.BaselineMinSpm, ChaseTuning.BaselineMaxSpm) : ChaseTuning.BaselineMinSpm;
        // The latest gap change per second (negative: the chaser is closing in).
        public float Rate { get; private set; }
        private float baselineSum, baselineTime;

        // Adds a moment of on-foot running to the baseline (only within the first BaselineSeconds).
        public void Observe(float dt, float stepsPerMinute)
        {
            if (dt <= 0f || BaselineReady || float.IsNaN(stepsPerMinute)) return;
            float take = Math.Min(dt, ChaseTuning.BaselineSeconds - baselineTime);
            baselineSum += Math.Max(0f, stepsPerMinute) * take; baselineTime += take;
        }
        // The chaser's pace at a run distance (metres), before any section boost.
        public float ChaserPace(float distance, MotionTuning tuning)
        {
            float pace = CadencePace.Factor(BaselineSpm, tuning) * ChaseTuning.ChaserShare;
            pace *= 1f + ChaseTuning.ChaserRampPerKm * Math.Max(0f, distance) / 1000f;
            return Math.Min(ChaseTuning.ChaserPaceMax, pace);
        }
        // One tick of the chase: the gap moves by the pace difference. floor: the lowest gap allowed (the tutorial's floor).
        public void Tick(float dt, float runnerPace, float chaserPace, float floor = 0f)
        {
            if (dt <= 0f) { Rate = 0f; return; }
            Rate = (runnerPace - chaserPace) * ChaseTuning.GapPerPace;
            Gap = Clamp(Gap + Rate * dt, Math.Max(0f, Math.Min(floor, Gap)), ChaseTuning.MaxGap);
        }
        // Pushes the chaser back (positive) or brings it closer (negative).
        public void Move(float metres, float floor = 0f) { Gap = Clamp(Gap + metres, Math.Max(0f, Math.Min(floor, Gap)), ChaseTuning.MaxGap); }
        public void Hold() { Rate = 0f; }
        // A new section: the chaser starts at the start gap again. The baseline stays for the whole run.
        public void Restart() { Gap = ChaseTuning.StartGap; Rate = 0f; }
        public void Reset() { Restart(); baselineSum = baselineTime = 0f; }
        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}

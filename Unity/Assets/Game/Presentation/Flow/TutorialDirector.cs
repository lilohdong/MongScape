using System;
using System.Collections.Generic;
using Mongscape.Domain;
using Mongscape.Presentation.Map;
using UnityEngine;

namespace Mongscape.Presentation
{
    // Runs one tutorial chapter (plan 6-1b) on the ordinary run at full speed. Course lessons (lane, jump, crouch, bananas, stair,
    // cart fork) show as they come into view and the big call follows the action's timing (ActionTiming). Stations that the maps
    // do not provide yet (rescue, beat sync, verse, searchlight hiding) are run here with their own pictures, and picture steps
    // show a short drawing. A real mistake shows "다시 하기" and restarts in front of the same step; the third one grows the demo
    // window into the joint comparison. The bootstrap ticks it before the session moves.
    public sealed class TutorialDirector : MonoBehaviour
    {
        // The lesson shows (and its action counts) from this far ahead.
        public const float ShowDistance = 14f;
        public const float RetrySeconds = 1.6f, DoneSeconds = 2.5f, CheckSeconds = 1.5f, PictureSeconds = 4.5f, ReachSeconds = .4f, AlarmSeconds = 1.6f, ZooRunSeconds = 2f, ZooCueDistance = 12f;
        private RunSession session;
        private ChunkSpawner map;
        private Func<bool> poseReady, visible;
        private Action<float> restart;
        private Action finished;
        private HudSkin skin;
        private readonly List<ObstacleController> lesson = new List<ObstacleController>(3);
        private int seenMisses;
        private float retryAt = -1, doneAt = -1, forgiveUntilZ = -1, advanceAt = -1, passedAt = -100;
        private string cue;
        // Why the last try failed (shown under "다시!"), and why a waiting step is stuck (under its instruction).
        private string retryReason, stallReason;
        private float stallFor;
        public TutorialScript Script { get; private set; }
        public bool Active => Script != null && session != null && session.IsTutorial;
        // Distance to the current lesson (obstacle or fork decision); infinity when none is in sight.
        public float LessonDistance { get; private set; } = float.PositiveInfinity;
        // The current lesson is in view and not done yet.
        public bool Waiting { get; private set; }
        public bool Retrying => retryAt >= 0;
        public string Message { get; private set; }
        // The big call on screen ("↑  점프!", "←  옆으로 피하기  →", ...), null while a timed call is not due yet.
        public string Cue => cue;
        // The X pause is judged during its step (the bootstrap leaves the gesture off in the other steps).
        public bool PauseGestureOpen => Active && Script.Current == TutorialStep.PauseX;
        // The run's 3, 2, 1 is on screen (set by the bootstrap): nothing is judged under it (review 2-3).
        public Func<bool> Counting;
        // A move the demo monkey has no clip for, shown large as the bottom cue's picture (TutorialScript.Picture).
        public CueAction? Picture => Active && Waiting && !Retrying && doneAt < 0 && !Script.Finished ? TutorialScript.Picture(Script.Current, Script.Style) : null;
        // Inputs of the camera and pace lessons (set by the bootstrap): the body framed head to ankles (waist up for the
        // upper body), steps a minute, the speed share from the cadence.
        public Func<bool> Framed;
        // No camera or model (developer tests, a missing webcam): the camera and pace lessons pass at once instead of waiting forever.
        public Func<bool> NoCamera;
        public Func<float> StepsPerMinute, PaceScale;
        public float RunCadence = 100f;
        // The rescue reach comes from the run (pose or Q and E).
        // Sound hook: a beat tick. A passed step makes no sound and no sparkle (owner 2026-12-02): only the small check and
        // the count in the header.
        public Action Beat;
        // The mirror monkey window (character clip); null keeps it hidden.
        public TutorialDemo Demo;
        // The real zoo (song, notes, lion and mirror) for chapter 2.
        public ZooMapView Zoo;
        // The player's joints (null without a tracked camera), calibrated pose and thresholds, for the joint comparison that
        // joins the follow-along view.
        public Func<PoseFrame> MyPose;
        public Func<PoseBaseline> MyBaseline;
        public Func<MotionTuning> Tuning;
        private readonly PoseFrame reference = new PoseFrame();
        // Seconds the camera lesson waits for a framed body, the pace lesson for a held pace.
        public const float FramedSeconds = 3f, PacedSeconds = 5f;
        private float framedFor, pacedFor, reachFor, pictureFor;
        private bool pauseSeen, wasJumping, stationBegun;
        private int bigAtStart, lastTick;

        public void Configure(RunSession run, ChunkSpawner spawner, Func<bool> calibrated, Action<float> restartAt, Action complete, Func<bool> canDraw)
        {
            session = run; map = spawner; poseReady = calibrated; restart = restartAt; finished = complete; visible = canDraw;
        }
        public void Begin(TutorialChapter chapter, PlayStyle style, bool forks, bool shortVersion = false)
        {
            Script = new TutorialScript(chapter, style, forks, shortVersion); TutorialCourse.Script = Script; seenMisses = session.TutorialMisses;
            retryAt = doneAt = forgiveUntilZ = advanceAt = -1; passedAt = -100; retryReason = null;
            ResetStation(); Waiting = false; LessonDistance = float.PositiveInfinity; Message = null; cue = null;
        }
        public void End() { if (Zoo != null) Zoo.StopPractice(); TutorialCourse.Script = null; Demo?.Show(null); Script = null; Waiting = false; retryAt = doneAt = forgiveUntilZ = advanceAt = -1; Message = cue = retryReason = stallReason = null; if (session != null) { session.SpeedScale = 1; session.TutorialChaseLesson = false; session.ChaseHeld = false; } }
        // The player paused (X gesture or Esc) while the pause step waits: it passes when play goes on again.
        public void NotifyPaused(PauseReason reason)
        {
            if (Active && Script.Current == TutorialStep.PauseX && (reason == PauseReason.Gesture || reason == PauseReason.Key)) pauseSeen = true;
        }
        private void ResetStation()
        {
            framedFor = pacedFor = reachFor = pictureFor = stallFor = 0; pauseSeen = wasJumping = stationBegun = false; lastTick = -1; stallReason = null;
            if (session != null) { staggersAt = session.Staggers; lungesAt = session.Lunges; }
        }
        // The chase lessons pass on a new stagger (the banana) or a new lunge (the alarm) since the station began.
        private int staggersAt, lungesAt;

        public void Tick(float now)
        {
            if (!Active || session.Flow.State != GameFlowState.Running || session.Paused) return;
            var runner = session.Runner;
            // The chase lessons let the banana stagger the runner for real (the bar shows the chaser coming).
            session.TutorialChaseLesson = Script.Condition == TutorialPass.Warned;
            if (doneAt >= 0) { session.SpeedScale = .5f; if (now - doneAt >= DoneSeconds) { var done = finished; End(); done?.Invoke(); } return; }
            if (retryAt >= 0)
            {
                session.SpeedScale = 0;
                if (now < retryAt) return;
                retryAt = -1; Waiting = false; Message = retryReason = null; session.SpeedScale = 1; ResetStation();
                restart?.Invoke(TutorialCourse.RestartZ(Script.Current));
                seenMisses = session.TutorialMisses; return;
            }
            if (advanceAt >= 0)
            {
                // The alarm lesson rang: a moment under the light, then the hiding lesson starts in front of the same door.
                session.SpeedScale = 0;
                if (now < advanceAt) return;
                advanceAt = -1; session.SpeedScale = 1; ResetStation();
                restart?.Invoke(TutorialCourse.RestartZ(Script.Current));
                seenMisses = session.TutorialMisses; return;
            }
            // Under the 3, 2, 1 nothing counts yet (review 2-3).
            bool counting = Counting != null && Counting();
            if (counting) seenMisses = session.TutorialMisses;
            if (session.TutorialMisses > seenMisses)
            {
                // A slip inside the chunk of a lesson already passed (an early jump landing on its crate) is forgiven.
                if (runner.Z < forgiveUntilZ) seenMisses = session.TutorialMisses;
                else
                {
                    // The prison search's alarm: the light found the player standing.
                    if (Script.Current == TutorialStep.Hide) retryReason = "빛이 올 때 일어섰어요";
                    Miss(now); return;
                }
            }
            session.SpeedScale = 1;
            var step = Script.Current;
            // While the tutorial keeps the player waiting at a spot the chaser waits too (review 2-8); the zoo's song holds its
            // own lion (ZooMapView).
            if (Script.Chapter != TutorialChapter.Zoo) session.ChaseHeld = TutorialScript.Waits(step);
            Demo?.Show(TutorialScript.DemoClip(step, Script.Style));
            switch (Script.Condition)
            {
                case TutorialPass.Framed:
                    // Head to ankles (waist up for the upper body) in view for three seconds in a row.
                    session.SpeedScale = 0; Waiting = true; cue = TutorialScript.Title(step);
                    Message = TutorialScript.Instruction(step, Script.Style);
                    if (NoCamera != null && NoCamera()) { Next(now); return; }
                    framedFor = Framed == null || Framed() ? framedFor + Time.deltaTime : 0;
                    if (Framed == null || framedFor >= FramedSeconds) Next(now);
                    return;
                case TutorialPass.Calibrated:
                    session.SpeedScale = 0; Waiting = true; Message = TutorialScript.Instruction(step, Script.Style);
                    if (poseReady == null || poseReady()) Next(now);
                    return;
                case TutorialPass.Paced:
                {
                    // Run in place (F and J in turn on the keys): five seconds at a running pace pass.
                    // The runner waits at the end of the pace chunk.
                    if (NoCamera != null && NoCamera() && PlayStyleInfo.UsesCamera(Script.Style)) { Next(now); return; }
                    Hold(step); Waiting = true; cue = TutorialScript.Title(step, Script.Style);
                    Message = TutorialScript.Instruction(step, Script.Style);
                    float spm = StepsPerMinute?.Invoke() ?? 0;
                    bool paced = spm >= RunCadence;
                    pacedFor = paced ? pacedFor + Time.deltaTime : Mathf.Max(0, pacedFor - Time.deltaTime);
                    if (StepsPerMinute == null || pacedFor >= PacedSeconds) { Next(now); return; }
                    TickStall(step);
                    return;
                }
                case TutorialPass.Warned:
                    TickWarned(step, now);
                    return;
                case TutorialPass.Paused:
                    Hold(step); Waiting = true; cue = null; Message = TutorialScript.Instruction(step, Script.Style);
                    if (pauseSeen) { Next(now); return; }
                    TickStall(step);
                    return;
                case TutorialPass.Station:
                    // While the zoo song plays it moves the runner.
                    if (Zoo == null || !Zoo.Chase.Practice) Hold(step);
                    Waiting = true; cue = null; Message = TutorialScript.Instruction(step, Script.Style);
                    // The search is called once the runner has stopped at the door (review 2-4); on the way there nothing
                    // new shows.
                    if (step == TutorialStep.Hide && !session.Prison.Holding) { Waiting = false; Message = null; }
                    TickStation(step, now);
                    return;
                case TutorialPass.ObstaclePassed when step == TutorialStep.Banana:
                {
                    FindBananas();
                    if (peels.Count == 0) { Hide(); return; }
                    // The warning lesson's peel is behind a banana retry's start: only the peels ahead count.
                    bool passed = true; FloorItemController ahead = null;
                    foreach (var peel in peels)
                    {
                        if (peel.Passed || peel.transform.position.z < runner.Z - 1f) continue;
                        passed = false; ahead ??= peel;
                    }
                    if (passed) { Next(now); return; }
                    LessonDistance = ahead.transform.position.z - runner.Z;
                    Show(LessonDistance <= ShowDistance, false, now);
                    return;
                }
                case TutorialPass.ForkChosen:
                {
                    var plan = RouteSurface.ActivePlan;
                    LessonDistance = TutorialCourse.ForkDecisionZ - runner.Z;
                    if (plan == null || !plan.Extended) { Next(now); return; }
                    if (plan.ForkLocked(runner.Z)) { if (plan.ChoiceAt(RouteSurface.SequenceAt(runner.Z)) != 0) Next(now); else Miss(now); return; }
                    // The lean counts anywhere in the fork window.
                    bool open = plan.ForkWindow(runner.Z);
                    Show(open || LessonDistance <= ShowDistance, open && TutorialScript.Performed(step, runner), now);
                    return;
                }
                case TutorialPass.ObstaclePassed when step == TutorialStep.Stair:
                {
                    // The whole stair chunk is the lesson (review 2-3): it passes at the top, not on the first knee step. Standing
                    // still on the steps is a miss (the stair judge) and restarts the step. Nothing shows under the 3, 2, 1.
                    float start = TutorialCourse.PrisonStairChunk * RouteSurface.Length;
                    if (runner.Z >= start + RouteSurface.Length) { Next(now); return; }
                    // Should the run-up be over before the count is (a slow first frame), the runner waits at the stairs' foot.
                    if (counting && runner.Z >= start - 1f) session.SpeedScale = 0;
                    LessonDistance = start + StairJudge.From + 1f - runner.Z;
                    Show(!counting && LessonDistance <= ShowDistance, false, now);
                    return;
                }
                case TutorialPass.ObstaclePassed when step == TutorialStep.Laser:
                {
                    // The real corridor after the cell (PrisonLasers.Tutorial): both beams passed without a touch pass it. A touch
                    // is a counted miss (RunSession) and restarts the lesson at the corridor's start.
                    float start = TutorialCourse.PrisonCorridorChunk * RouteSurface.Length;
                    var beams = PrisonLasers.Tutorial;
                    if (runner.Z > start + beams[beams.Length - 1].Z + 1f) { Next(now); return; }
                    int next = 0;
                    while (next < beams.Length - 1 && start + beams[next].Z < runner.Z) next++;
                    var beam = beams[next];
                    LessonDistance = start + beam.Z - runner.Z;
                    if (LessonDistance > ShowDistance) { Hide(); return; }
                    Demo?.Show(TutorialScript.LaserDemoClip(beam.Kind, Script.Style));
                    var action = beam.Kind == LaserKind.Ankle ? ActionCuePresenter.CueAction.Jump : beam.Kind == LaserKind.Chest ? ActionCuePresenter.CueAction.Crouch : ActionCuePresenter.CueAction.Lane;
                    Waiting = true;
                    cue = ActionCuePresenter.CueDue(session, Script.Style, action, LessonDistance) ? ActionCuePresenter.CueText(action) : null;
                    Message = TutorialScript.LaserInstruction(beam.Kind, Script.Style);
                    return;
                }
                case TutorialPass.ObstaclePassed:
                {
                    FindLesson();
                    if (lesson.Count == 0) { Hide(); return; }
                    bool passed = true; foreach (var hazard in lesson) passed &= hazard.Passed;
                    if (passed) { Next(now); return; }
                    LessonDistance = lesson[0].transform.position.z - runner.Z;
                    Show(LessonDistance <= ShowDistance, TutorialScript.Performed(step, runner), now);
                    return;
                }
            }
        }

        // The four stations the director runs itself.
        private void TickStation(TutorialStep step, float now)
        {
            var runner = session.Runner;
            // The runner must stand at the station's spot first.
            if (step != TutorialStep.Hide && runner.Z < TutorialCourse.HoldZ(Script.Chapter, step) - .5f) return;
            bool jumping = runner.Y > .01f, jumpEdge = jumping && !wasJumping; wasJumping = jumping;
            if (NoCamera != null && NoCamera() && PlayStyleInfo.UsesCamera(Script.Style)) { Next(now); return; }
            switch (step)
            {
                case TutorialStep.Rescue:
                    // One arm out toward the wall for a moment (the run's own reach: pose or Q and E): the stuck monkey pops out.
                    reachFor = session.MineRescue.Reaching(-1) || session.MineRescue.Reaching(1) ? reachFor + Time.deltaTime : 0;
                    if (reachFor >= ReachSeconds)
                    {
                        foreach (var monkey in FindObjectsByType<StuckMonkeyView>(FindObjectsSortMode.None)) if (monkey.gameObject.activeInHierarchy && monkey.Sequence == TutorialCourse.RescueChunk) monkey.Rescue();
                        Next(now);
                        return;
                    }
                    TickStall(step);
                    return;
                case TutorialStep.ZooRun:
                case TutorialStep.Fence:
                case TutorialStep.Bars:
                case TutorialStep.Cage:
                    // The short zoo course runs through these lessons (ZooMapView judges the fences, bars and the cage). Another
                    // try at the cage starts a short course with the cage alone.
                    if (!stationBegun)
                    {
                        bool cageOnly = step == TutorialStep.Cage && (Zoo == null || !Zoo.Chase.Practice);
                        if (Zoo == null || !Zoo.Chase.Practice && !Zoo.StartPractice(0f, cageOnly ? NoObstacles : TutorialCourse.ZooObstacles, cageOnly ? TutorialCourse.ZooCageRetry : TutorialCourse.ZooCages)) { Next(now); return; }
                        stationBegun = true;
                    }
                    if (!Zoo.Chase.Practice || !Zoo.Chase.Active) { Miss(now); return; }
                    if (step == TutorialStep.ZooRun)
                    {
                        // No fence is judged before the run passes (review 2-6): the runner waits short of the first fence's call.
                        float first = float.PositiveInfinity;
                        for (int i = 0; i < Zoo.Chase.Obstacles.Count; i++) if (!Zoo.Chase.IsJudged(i)) first = Mathf.Min(first, Zoo.Chase.Obstacles[i].Distance - Zoo.Chase.Distance);
                        if (first <= ZooCueDistance + 6f) session.SpeedScale = 0;
                        // Two seconds at a running pace (F and J in turn on the keys).
                        float spm = StepsPerMinute?.Invoke() ?? RunCadence;
                        pacedFor = spm >= RunCadence ? pacedFor + Time.deltaTime : Mathf.Max(0, pacedFor - Time.deltaTime);
                        if (pacedFor >= ZooRunSeconds) Next(now);
                        return;
                    }
                    if (step == TutorialStep.Cage)
                    {
                        // Reach toward the cage as it comes by: the door opening passes, passing it shut is another try.
                        var rescue = Zoo.Chase.Rescue;
                        if (rescue.Cages.Count == 0) { Next(now); return; }
                        if (rescue.WasRescued(0)) { Next(now); return; }
                        if (rescue.IsJudged(0)) { Miss(now); return; }
                        LessonDistance = rescue.Cages[0].Distance - Zoo.Chase.Distance;
                        cue = LessonDistance <= ZooCueDistance ? ActionCueText.Word(CueAction.ReachRight, PlayStyle.FullBody) : null;
                        return;
                    }
                    // Only this lesson's kind counts: one passed is the lesson, one missed is another try.
                    var kind = step == TutorialStep.Fence ? ZooNoteKind.Jump : ZooNoteKind.ArmsUp;
                    var chase = Zoo.Chase; float ahead = float.PositiveInfinity;
                    for (int i = 0; i < chase.Obstacles.Count; i++)
                    {
                        if (chase.Obstacles[i].Kind != kind) continue;
                        if (chase.WasHit(i)) { Next(now); return; }
                        if (chase.IsJudged(i)) { Miss(now); return; }
                        ahead = Mathf.Min(ahead, chase.Obstacles[i].Distance - chase.Distance);
                    }
                    LessonDistance = ahead;
                    // The bars cue shows where an arms-up starts to count (ZooChase.ArmsUpAhead).
                    cue = ahead <= (step == TutorialStep.Fence ? ZooCueDistance : ZooChase.ArmsUpAhead) ? (step == TutorialStep.Fence ? "점프!" : "만세!") : null;
                    return;
                case TutorialStep.Rearview:
                    // One look at the real lion in the mirror while the song goes on.
                    if (!stationBegun) { if (Zoo != null) Zoo.ShowLion(); stationBegun = true; }
                    cue = null;
                    pictureFor += Time.deltaTime;
                    if (pictureFor >= PictureSeconds) Next(now);
                    return;
                case TutorialStep.Hide:
                    // The real cell door and searchlight (PrisonStage, PrisonCourse): the lock opening passes it; the light going by
                    // with the door shut (or the alarm, which is a counted miss) means another try.
                    if (session.Prison.Opened[0]) { Next(now); return; }
                    if (session.Prison.Phase == PrisonPhase.Flat && runner.Z > TutorialCourse.PrisonCellChunk * RouteSurface.Length + PrisonCourse.DoorZ + 1f) { retryReason = "자물쇠가 덜 열렸어요"; Miss(now); return; }
                    // Hidden but too shallow to fill the lock in time (review 1-9; PrisonCourse: depth .67 just makes it).
                    if (session.Prison.Holding && session.Prison.Hidden && session.HideDepth >= 0f && session.HideDepth < DeepHide) cue = "더 깊이!";
                    return;
            }
        }
        // The chase lessons ("slow lets it come, a hit makes you stagger"): one stagger taken on purpose (the first banana), or
        // the warden's lunge (standing under the searchlight). Getting past without it is another try.
        private void TickWarned(TutorialStep step, float now)
        {
            var runner = session.Runner;
            if (step == TutorialStep.WarnRule ? session.Staggers > staggersAt : session.Lunges > lungesAt) { Next(now); return; }
            cue = step == TutorialStep.WarnRule ? "바나나 밟기!" : "일어서기!";
            if (step == TutorialStep.WarnRule)
            {
                FindBananas();
                if (peels.Count == 0) { Hide(); return; }
                if (peels[0].Passed) { Miss(now); return; }
                LessonDistance = peels[0].transform.position.z - runner.Z;
                if (LessonDistance > ShowDistance) { Hide(); return; }
            }
            else
            {
                float door = TutorialCourse.PrisonCellChunk * RouteSurface.Length + PrisonCourse.DoorZ;
                if (session.Prison.Phase == PrisonPhase.Flat && runner.Z > door + 1f) { Miss(now); return; }
                LessonDistance = door - runner.Z;
            }
            Waiting = true; Message = TutorialScript.Instruction(step, Script.Style);
        }
        // A crouch this deep fills the cell's lock before the light has passed (PrisonCourse.DepthBase, DepthGain).
        public const float DeepHide = .7f;
        // A waiting step not done after StallSeconds at its spot (camera styles): one failure that opens the follow-along
        // view, and the reason it is stuck under the instruction (review 2-7).
        private void TickStall(TutorialStep step)
        {
            if (!PlayStyleInfo.UsesCamera(Script.Style) || !TutorialScript.Waits(step) || session.SpeedScale > 0) return;
            stallFor += Time.deltaTime;
            if (stallFor < TutorialScript.StallSeconds) return;
            stallFor = 0; Script.Stall();
            stallReason = TutorialScript.StallReason(step, Script.Style, MyPose?.Invoke());
        }
        // One tick sound per interval from the start of a beat lesson.
        private void TickBeats(float now, double start, double interval)
        {
            int n = (int)Math.Floor((now - start) / interval);
            if (n != lastTick && n >= 0) { lastTick = n; Beat?.Invoke(); }
        }
        // While the lesson is in view its instruction shows and its action completes it.
        private void Show(bool inView, bool performed, float now)
        {
            if (!inView) { Hide(); return; }
            if (performed) { Next(now); return; }
            var step = Script.Current;
            Waiting = true;
            var call = ActionCuePresenter.Find(session, map, Script.Style);
            if (TutorialScript.Timed(step))
            {
                // Jump and crouch: the big call and the instruction wait for the action's timing.
                cue = call;
                Message = call != null ? TutorialScript.Instruction(step, Script.Style) : TutorialScript.Prepare(step, Script.Style);
            }
            else
            {
                cue = call ?? TutorialScript.Title(step);
                Message = TutorialScript.Instruction(step, Script.Style);
            }
        }
        // The pace lessons and stations keep the runner at their spot until they pass (the speed gauge still follows the steps).
        private static readonly ZooObstacle[] NoObstacles = new ZooObstacle[0];
        private void Hold(TutorialStep step) { session.SpeedScale = session.Runner.Z >= TutorialCourse.HoldZ(Script.Chapter, step) ? 0 : 1; }
        private readonly List<FloorItemController> peels = new List<FloorItemController>(2);
        private void FindBananas()
        {
            peels.Clear();
            if (map == null) return;
            foreach (var item in map.Active)
            {
                if (item.Chunk.Sequence != TutorialCourse.BananaChunk || !item.Chunk.gameObject.activeSelf) continue;
                foreach (var peel in item.Chunk.DynamicFloorItems) if (peel != null && peel.gameObject.activeSelf && peel.Kind == FloorItemKind.BananaPeel) peels.Add(peel);
            }
            peels.Sort((a, b) => a.transform.position.z.CompareTo(b.transform.position.z));
        }
        private void Hide() { LessonDistance = float.PositiveInfinity; Waiting = false; Message = null; cue = null; }
        private void Next(float now)
        {
            var step = Script.Current;
            int chunk = TutorialCourse.ChunkOf(step);
            // Slips are forgiven only in the chunk of an obstacle lesson just passed (not after the running lesson).
            if (chunk >= 0 && !TutorialScript.Waits(step)) forgiveUntilZ = Mathf.Max(forgiveUntilZ, (chunk + 1) * RouteSurface.Length);
            ResetStation();
            Script.Pass(); Waiting = false; LessonDistance = float.PositiveInfinity; session.SpeedScale = 1; cue = null;
            Message = Script.Finished ? TutorialScript.Instruction(TutorialStep.Done, Script.Style) : null;
            // Every pass: the count goes up at once with a small check beside it, without a sound, a flash or a word.
            passedAt = Time.realtimeSinceStartup;
            if (Script.Finished) doneAt = now;
            if (step == TutorialStep.AlarmRule && !Script.Finished) advanceAt = now + AlarmSeconds;
        }
        private void Miss(float now)
        {
            seenMisses = session.TutorialMisses; Script.Fail(); retryAt = now + RetrySeconds;
            Waiting = false; session.SpeedScale = 0; cue = null; Message = "다시 하기";
            if (Zoo != null) Zoo.StopPractice();
        }
        // Active hazards of this step's lesson chunk (one lane block or one full row).
        private void FindLesson()
        {
            lesson.Clear();
            int sequence = TutorialCourse.ChunkOf(Script.Current);
            if (map == null || sequence < 0) return;
            foreach (var item in map.Active)
            {
                if (item.Chunk.Sequence != sequence || !item.Chunk.gameObject.activeSelf) continue;
                Collect(item.Chunk.Obstacles); Collect(item.Chunk.ExerciseObstacles); Collect(item.Chunk.DynamicObstacles);
            }
        }
        private void Collect(IList<ObstacleController> hazards)
        {
            if (hazards == null) return;
            foreach (var hazard in hazards) if (hazard != null && hazard.gameObject.activeSelf) lesson.Add(hazard);
        }

        private void OnGUI()
        {
            if (!Active || session.Flow.State != GameFlowState.Running || session.Paused || (visible != null && !visible())) return;
            if (Event.current.type != EventType.Repaint) return;
            skin ??= new HudSkin();
            var old = GUI.matrix; GUI.matrix = ViewportLayout.GuiMatrix; GUI.depth = -5;
            var step = Script.Current;
            // The step's title and its place in the chapter (no separators between the two).
            // The count is the lessons done: it goes up the moment one passes, with a small green check beside it (owner
            // 2026-12-02: no "좋아요!", no sound, no sparkle).
            var header = new Rect(440, 92, 400, 56);
            float since = Time.realtimeSinceStartup - passedAt;
            bool check = since >= 0 && since < CheckSeconds;
            skin.Card(header, Palette.A(Palette.Ground, .85f));
            GUI.color = Palette.Gold;
            GUI.Label(new Rect(header.x, header.y + 2, header.width, 32), step == TutorialStep.Done ? "다 했어요" : TutorialScript.Title(step, Script.Style), skin.Centered(24, FontStyle.Bold));
            GUI.color = Palette.Sand;
            int total = Script.Steps.Count - 1;
            GUI.Label(new Rect(header.x, header.y + 30, header.width, 24), TutorialScript.ChapterTitle(Script.Chapter) + "  " + Mathf.Min(Script.Index, total) + " / " + total, skin.Centered(16, FontStyle.Bold));
            if (check) Check(new Rect(header.xMax - 40, header.y + 31, 22, 20), Mathf.Clamp01((CheckSeconds - since) / .3f));
            // Mistakes and the finish fill the banner; a lesson in view shows its call (when due) with the instruction below.
            string big = Retrying ? "다시!" : Script.Finished ? Message : Waiting ? cue : null;
            bool entry = Zoo != null && Zoo.Chase.Practice && (Zoo.Chase.Phase == ZooPhase.Cut || Zoo.Chase.Phase == ZooPhase.Shout);
            if (big != null && !entry)
            {
                var banner = new Rect(240, 160, 800, 110);
                skin.Card(banner, Palette.A(Palette.Ground, .88f));
                GUI.color = Retrying ? new Color(1, .7f, .3f) : Palette.Gold;
                GUI.Label(banner, big, skin.Centered(58, FontStyle.Bold));
            }
            // The zoo's entry cut and its shout keep the middle of the screen to themselves.
            if (!entry && !Retrying && !Script.Finished && !string.IsNullOrEmpty(Message))
            {
                var line = new Rect(240, 276, 800, 46);
                skin.Card(line, Palette.A(Palette.Ground, .82f));
                GUI.color = Palette.Cream; GUI.Label(line, Message, skin.Centered(24, FontStyle.Bold));
                // A stuck waiting step says why (review 2-7), under the pace gauge and the reach bar.
                if (!string.IsNullOrEmpty(stallReason)) Reason(new Rect(340, 410, 600, 40), stallReason);
            }
            // The failed try's reason, under "다시!" (review 1-9).
            if (!entry && Retrying && !string.IsNullOrEmpty(retryReason)) Reason(new Rect(340, 276, 600, 40), retryReason);
            if (!Retrying) DrawStation(step);
            DrawDemo();
            GUI.color = Color.white; GUI.matrix = old;
        }
        private void Reason(Rect line, string text)
        {
            skin.Card(line, Palette.A(Palette.Ground, .82f));
            GUI.color = new Color(1, .7f, .3f); GUI.Label(line, text, skin.Centered(21, FontStyle.Bold));
        }
        // The small check beside the count: two strokes drawn rotated in the HUD plane.
        private static void Check(Rect r, float alpha)
        {
            GUI.color = new Color(.45f, 1f, .6f, alpha);
            Stroke(new Vector2(r.x + r.width * .05f, r.y + r.height * .55f), new Vector2(r.x + r.width * .38f, r.yMax - r.height * .05f), 4f);
            Stroke(new Vector2(r.x + r.width * .34f, r.yMax - r.height * .05f), new Vector2(r.xMax, r.y + r.height * .05f), 4f);
        }
        private static void Stroke(Vector2 from, Vector2 to, float thick)
        {
            var d = to - from; float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            var keep = GUI.matrix;
            GUI.matrix = keep * Matrix4x4.TRS(from, Quaternion.Euler(0, 0, angle), Vector3.one);
            GUI.DrawTexture(new Rect(0, -thick * .5f, d.magnitude, thick), Texture2D.whiteTexture);
            GUI.matrix = keep;
        }
        private void DrawStation(TutorialStep step)
        {
            float now = Time.realtimeSinceStartup;
            switch (step)
            {
                case TutorialStep.Cadence: DrawPace(); break;
                case TutorialStep.Rescue: TutorialPictures.Reach(skin, Mathf.Clamp01(reachFor / ReachSeconds)); break;
            }
        }
        // The pace lesson gauge: the speed share from the cadence (70 % walking to 130 % sprinting) and the steps a minute.
        private void DrawPace()
        {
            var box = new Rect(440, 336, 400, 64);
            skin.Card(box, Palette.A(Palette.Ground, .85f));
            float scale = PaceScale?.Invoke() ?? 1, spm = StepsPerMinute?.Invoke() ?? 0;
            var track = new Rect(box.x + 16, box.y + 38, box.width - 32, 12);
            GUI.color = new Color(1, 1, 1, .2f); GUI.DrawTexture(track, Texture2D.whiteTexture);
            GUI.color = spm >= RunCadence ? new Color(.45f, 1f, .6f) : Palette.Gold;
            GUI.DrawTexture(new Rect(track.x, track.y, track.width * Mathf.InverseLerp(.7f, 1.3f, scale), track.height), Texture2D.whiteTexture);
            GUI.color = Palette.Cream;
            GUI.Label(new Rect(box.x, box.y + 4, box.width, 30), "분당 " + Mathf.RoundToInt(spm) + "걸음", skin.Centered(19, FontStyle.Bold));
        }
        // The mirror monkey: the character clip in the bottom-left, flipped like a mirror; after three misses of one step it grows
        // into the follow-along view.
        private void DrawDemo()
        {
            var texture = Demo?.Texture;
            bool follow = Script.FollowAlong;
            // A move without a demo clip (its picture shows at the bottom): the joint comparison alone, where the window would be.
            if (texture == null) { if (follow && TutorialScript.Picture(Script.Current, Script.Style).HasValue) DrawJoints(new Rect(24, 330, 430, 360)); return; }
            // The zoo's rear-view mirror takes the bottom left: the demo moves up while it shows.
            bool mirror = Zoo != null && Zoo.Chase.MirrorVisible;
            var frame = follow ? new Rect(24, mirror ? 130 : 330, 330, 360) : new Rect(24, mirror ? 244 : 474, 210, 230);
            skin.Card(frame, Palette.A(Palette.Ground, .9f));
            GUI.color = follow ? Palette.Gold : Palette.Cream;
            GUI.Label(new Rect(frame.x, frame.y + 2, frame.width, 26), follow ? "따라 하기" : "시범", skin.Centered(follow ? 22 : 17, FontStyle.Bold));
            GUI.color = Color.white;
            float side = frame.width - 12;
            // Mirrored: the monkey raises the arm that the player sees on the same side of the picture.
            GUI.DrawTextureWithTexCoords(new Rect(frame.x + 6, frame.y + 30, side, Mathf.Min(side, frame.height - 36)), texture, new Rect(1, 0, -1, 1));
            if (follow) DrawJoints(new Rect(frame.xMax + 12, frame.y, 430, frame.height));
        }
        // The joint comparison is on screen (the follow-along view of a step that has one), where the HUD notice would sit.
        public bool ComparingJoints => Active && Script != null && !Script.Finished && Script.FollowAlong && (Demo?.Texture != null || TutorialScript.Picture(Script.Current, Script.Style).HasValue) && JointDemo.Compares(Script.Current);
        // After three misses: the reference stick figure doing the lesson next to the player's own joints, each with the
        // line the classifier uses (the player's from their calibration; green once crossed).
        private void DrawJoints(Rect panel)
        {
            var step = Script.Current;
            if (!JointDemo.Compares(step)) return;
            var tuning = Tuning?.Invoke() ?? new MotionTuning();
            skin.Card(panel, Palette.A(Palette.Ground, .9f));
            GUI.color = Palette.Gold; GUI.Label(new Rect(panel.x, panel.y + 2, panel.width, 26), JointDemo.Title, skin.Centered(20, FontStyle.Bold));
            float w = (panel.width - 18) * .5f, h = panel.height - 66;
            var left = new Rect(panel.x + 6, panel.y + 32, w, h); var right = new Rect(left.xMax + 6, left.y, w, h);
            var refBase = JointDemo.ReferenceBaseline(Script.Style);
            JointDemo.Reference(step, Script.Style, Time.realtimeSinceStartup, reference);
            var refLine = JointDemo.Target(step, refBase, tuning);
            Figure(left, reference, refLine, JointDemo.Crossed(step, refBase, tuning, reference));
            var mine = MyPose?.Invoke(); var myBase = MyBaseline != null ? MyBaseline() : default;
            if (mine != null && mine.HasPose) Figure(right, mine, JointDemo.Target(step, myBase, tuning), JointDemo.Crossed(step, myBase, tuning, mine));
            else { skin.Card(right, new Color(0, 0, 0, .35f)); GUI.color = Palette.Sand; GUI.Label(right, "카메라에 내 몸이\n보이면 여기에 나와요", skin.Centered(16, FontStyle.Normal)); }
            GUI.color = Palette.Cream;
            GUI.Label(new Rect(left.x, left.yMax + 2, w, 24), JointDemo.ReferenceLabel, skin.Centered(18, FontStyle.Bold));
            GUI.Label(new Rect(right.x, right.yMax + 2, w, 24), JointDemo.MineLabel, skin.Centered(18, FontStyle.Bold));
            GUI.color = Color.white;
        }
        private static readonly Color BoneColor = new Color(.3f, 1f, .55f), JointColor = new Color(1f, .85f, .2f), LineColor = new Color(1f, .78f, .2f), CrossedColor = new Color(.35f, 1f, .5f);
        // One stick figure in a cell, fitted to the frame's aspect, with its target line and the line's label.
        private void Figure(Rect cell, PoseFrame f, TargetLine line, bool crossed)
        {
            skin.Card(cell, new Color(0, 0, 0, .35f));
            float aspect = f.Aspect > 0 ? f.Aspect : 1;
            var view = cell.width / cell.height > aspect ? new Rect(cell.center.x - cell.height * aspect * .5f, cell.y, cell.height * aspect, cell.height)
                : new Rect(cell.x, cell.center.y - cell.width / aspect * .5f, cell.width, cell.width / aspect);
            if (Event.current.type == EventType.Repaint)
            {
                if (line.Shown)
                {
                    GUI.color = crossed ? CrossedColor : LineColor;
                    if (line.Vertical)
                    {
                        foreach (float x in new[] { line.At, line.Other }) if (x >= 0 && x <= 1) GUI.DrawTexture(new Rect(view.x + x * view.width - 1.5f, view.y, 3, view.height), Texture2D.whiteTexture);
                    }
                    else if (line.At >= 0 && line.At <= 1) GUI.DrawTexture(new Rect(view.x, view.y + line.At * view.height - 1.5f, view.width, 3), Texture2D.whiteTexture);
                }
                GUI.color = BoneColor;
                for (int b = 0; b < PoseJoint.Bones.GetLength(0); b++)
                {
                    var p = f.Points[PoseJoint.Bones[b, 0]]; var q = f.Points[PoseJoint.Bones[b, 1]];
                    if (p.Visibility < .5f || q.Visibility < .5f) continue;
                    for (int s = 0; s <= 8; s++) { float t = s / 8f; Dot(view, Mathf.Lerp(p.X, q.X, t), Mathf.Lerp(p.Y, q.Y, t), 4); }
                }
                GUI.color = JointColor;
                for (int i = 11; i < 29; i++) if (f.Points[i].Visibility >= .5f) Dot(view, f.Points[i].X, f.Points[i].Y, 7);
                if (f.Points[0].Visibility >= .5f) Dot(view, f.Points[0].X, f.Points[0].Y, 10);
            }
            if (line.Shown)
            {
                GUI.color = crossed ? CrossedColor : LineColor;
                // The line turns green once crossed; no praise word (owner 2026-12-02, review 3-8).
                GUI.Label(new Rect(cell.x, cell.y + 4, cell.width, 22), line.Label, skin.Centered(15, FontStyle.Bold));
            }
            GUI.color = Color.white;
        }
        private static void Dot(Rect view, float x, float y, float size)
        {
            if (x < 0 || x > 1 || y < 0 || y > 1) return;
            GUI.DrawTexture(new Rect(view.x + x * view.width - size * .5f, view.y + y * view.height - size * .5f, size, size), Texture2D.whiteTexture);
        }
        private void OnDestroy() { skin?.Dispose(); TutorialPictures.Dispose(); }
    }
}

using System;
using System.Collections.Generic;
using Mongscape.Domain;
using Mongscape.Presentation.Map;
using UnityEngine;

namespace Mongscape.Presentation
{
    // Runs one tutorial chapter (plan 6-1b) on the ordinary run at full speed. Course lessons (lane, jump, crouch, bananas, stair,
    // broken rail, cart fork, lasers) show as they come into view; the move to make is the run's own bottom cue (ActionCueView,
    // tutorial fix 2, review 1-4) and the top keeps the step's title and one line. Stations that the maps do not provide (the
    // rescue stop, the zoo practice) are run here. A real mistake shows "다시!" with the reason and restarts in front of the same
    // step; the third one grows the demo window into the joint comparison. The bootstrap ticks it before the session moves.
    //
    // The step title (owner, review 1-1): each new step shows its title large in the middle for a moment, then it flies to the
    // top right and stays there as a small chip (title, chapter count, the check of a passed step), clear of the score, the
    // monkeys, the chase bar, the stair gauge, the pose window and the bottom cue. It waits for the 3, 2, 1 (review 3-5).
    public sealed class TutorialDirector : MonoBehaviour
    {
        // The lesson shows (and its action counts) from this far ahead.
        public const float ShowDistance = 14f;
        public const float RetrySeconds = 1.6f, CheckSeconds = 1.5f, PictureSeconds = 4.5f, ReachSeconds = .4f, AlarmSeconds = 1.6f, ZooRunSeconds = 2f, ZooCueDistance = 12f;
        // The warning rule's picture after the first banana (review 1-2), and how long the end screen's runner slows down.
        public const float RuleSeconds = 2.6f, EndSlowSeconds = 1f, OneArmSeconds = 1.2f;
        private RunSession session;
        private ChunkSpawner map;
        private Func<bool> poseReady, visible;
        private Action<float> restart;
        private Action<bool> finished;
        private HudSkin skin;
        private readonly List<ObstacleController> lesson = new List<ObstacleController>(3);
        private int seenMisses;
        private float retryAt = -1, doneAt = -1, forgiveUntilZ = -1, advanceAt = -1, passedAt = -100, ruleAt = -1, oneArmUntil = -1;
        private string cue;
        // A lesson's cue the run's course finder cannot see (the zoo practice, the rescue stop), shown at the bottom.
        private CueAction? stationCue;
        // Why the last try failed (shown under "다시!"), and why a waiting step is stuck (under its instruction).
        private string retryReason, stallReason;
        private float stallFor;
        // The end screen's choice (true: the next chapter), carried out on the next tick.
        private bool? endChoice;
        public TutorialScript Script { get; private set; }
        public bool Active => Script != null && session != null && session.IsTutorial;
        // Distance to the current lesson (obstacle or fork decision); infinity when none is in sight.
        public float LessonDistance { get; private set; } = float.PositiveInfinity;
        // The current lesson is in view and not done yet.
        public bool Waiting { get; private set; }
        public bool Retrying => retryAt >= 0;
        // The chapter is over and its end screen (next chapter or menu) is up.
        public bool EndOpen => Active && doneAt >= 0;
        // The warning rule's picture is up (the runner waits).
        public bool RuleShowing => Active && ruleAt >= 0;
        public string Message { get; private set; }
        // The call of the lesson ahead once it is due ("↑  점프!", ...), null before; the bottom cue shows the move itself.
        public string Cue => cue;
        // The reason under "다시!".
        public string RetryReason => retryReason;
        // The X pause (and the out-of-view pause) in every step as in a real run (owner 2026-12-04: a player far from the
        // keys could not stop the tutorial), with the same hold, ring and arm-swing rule. Off on the camera and calibration
        // lessons, under the 3, 2, 1, on "다시!" and on the end screen.
        public bool PauseGestureOpen => Active && !Script.Finished && doneAt < 0 && !Retrying && !(Counting != null && Counting())
            && Script.Condition != TutorialPass.Framed && Script.Condition != TutorialPass.Calibrated;
        // The run's 3, 2, 1 is on screen (set by the bootstrap): nothing is judged under it (review 2-3).
        public Func<bool> Counting;
        // A move the demo monkey has no clip for, shown large as the bottom cue's picture (TutorialScript.Picture).
        public CueAction? Picture => Active && Waiting && !Retrying && doneAt < 0 && ruleAt < 0 && !Script.Finished ? TutorialScript.Picture(Script.Current, Script.Style) : null;
        // The keys after three misses of a step: its key cap large at the bottom while the lesson waits (review 3-8).
        public bool KeyHelp => Active && Script.Style == PlayStyle.Keyboard && Script.FollowAlong && !Script.Finished;
        public CueAction? BottomCue => !Active || Retrying || doneAt >= 0 || ruleAt >= 0 || Script.Finished ? null
            : stationCue ?? (KeyHelp && Waiting ? TutorialScript.KeyCue(Script.Current) : null);
        // Inputs of the camera and pace lessons (set by the bootstrap): the body framed head to ankles (waist up for the
        // upper body), steps a minute, the speed share from the cadence.
        public Func<bool> Framed;
        // No camera or model (developer tests, a missing webcam): the camera and pace lessons pass at once instead of waiting forever.
        public Func<bool> NoCamera;
        public Func<float> StepsPerMinute, PaceScale;
        public float RunCadence = 100f;
        // Steps counted so far (pose steps, arm swings or F and J in turn; set by the bootstrap): the running lesson passes on
        // RunSteps of them, however slow (owner 2026-12-04: a held pace of 100 a minute was too hard at the expo).
        public Func<int> StepCount;
        public const int RunSteps = 16;
        // Steps counted in the running lesson so far (never goes down).
        public int RunStepsDone { get; private set; }
        private int lastStepTotal = -1;
        // Sound hook: a beat tick. A passed step makes no sound and no sparkle (owner 2026-12-02): only the small check and
        // the count in the chip.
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
        // Seconds the camera lesson waits for a framed body.
        public const float FramedSeconds = 3f;
        private float framedFor, pacedFor, reachFor, pictureFor;
        private bool pauseSeen, wasJumping, stationBegun;
        private int lastTick;
        // The rescue's second part: one more wall monkey on the run (review 1-5), judged by the run's MineRescueJudge.
        private bool rescueRunning;
        private int rescuedAt, missedAt;

        public void Configure(RunSession run, ChunkSpawner spawner, Func<bool> calibrated, Action<float> restartAt, Action<bool> complete, Func<bool> canDraw)
        {
            session = run; map = spawner; poseReady = calibrated; restart = restartAt; finished = complete; visible = canDraw;
        }
        public void Begin(TutorialChapter chapter, PlayStyle style, bool forks, bool shortVersion = false)
        {
            Script = new TutorialScript(chapter, style, forks, shortVersion); TutorialCourse.Script = Script; seenMisses = session.TutorialMisses;
            retryAt = doneAt = forgiveUntilZ = advanceAt = ruleAt = oneArmUntil = -1; passedAt = -100; retryReason = null; endChoice = null;
            titleIndex = chipIndex = -1; rescueRunning = false;
            ResetStation(); Waiting = false; LessonDistance = float.PositiveInfinity; Message = null; cue = null;
        }
        public void End()
        {
            if (Zoo != null) Zoo.StopPractice();
            TutorialCourse.Script = null; Demo?.Show(null); Script = null; Waiting = false; retryAt = doneAt = forgiveUntilZ = advanceAt = ruleAt = -1;
            Message = cue = retryReason = stallReason = null; stationCue = null; endChoice = null; rescueRunning = false;
            if (session != null) { session.SpeedScale = 1; session.TutorialChaseLesson = false; session.ChaseHeld = false; }
        }
        // The end screen's buttons (and tests): the next chapter, or back to the menu.
        public void Choose(bool next) { if (EndOpen) endChoice = next && NextChapter.HasValue; }
        // The chapter the end screen offers next (none after the last).
        public TutorialChapter? NextChapter => Script == null || Script.Chapter == TutorialChapter.Prison ? (TutorialChapter?)null : Script.Chapter + 1;
        // The bottom cue's tutorial part, each frame (the bootstrap passes the run HUD's cue director).
        public void ApplyCues(ActionCueDirector cues)
        {
            if (cues == null) return;
            cues.TutorialPicture = Picture; cues.TutorialCue = Picture.HasValue ? null : BottomCue; cues.TutorialLarge = KeyHelp;
            cues.TutorialQuiet = Active && (Retrying || doneAt >= 0 || ruleAt >= 0);
        }
        // The player paused (X gesture or Esc) while the pause step waits: it passes when play goes on again.
        public void NotifyPaused(PauseReason reason)
        {
            if (Active && Script.Current == TutorialStep.PauseX && (reason == PauseReason.Gesture || reason == PauseReason.Key)) pauseSeen = true;
        }
        private void ResetStation()
        {
            framedFor = pacedFor = reachFor = pictureFor = stallFor = 0; pauseSeen = wasJumping = stationBegun = false; lastTick = -1; stallReason = null; stationCue = null;
            RunStepsDone = 0; lastStepTotal = -1;
            if (session != null) { staggersAt = session.Staggers; lungesAt = session.Lunges; rescuedAt = session.MineRescue.Rescued; missedAt = session.MineRescue.Missed; }
        }
        // The chase lessons pass on a new stagger (the banana) or a new lunge (the alarm) since the station began.
        private int staggersAt, lungesAt;

        public void Tick(float now)
        {
            if (!Active || session.Flow.State != GameFlowState.Running || session.Paused) return;
            var runner = session.Runner;
            // The chase lessons let the banana stagger the runner for real (the bar shows the chaser coming).
            session.TutorialChaseLesson = Script.Condition == TutorialPass.Warned;
            if (doneAt >= 0)
            {
                // The end screen: the runner slows to a stop under it and the chaser waits; a choice ends the chapter.
                session.SpeedScale = now - doneAt < EndSlowSeconds ? .5f : 0f; session.ChaseHeld = true;
                // The hand cursor holds its buttons here, once a frame after the bootstrap fed it (not in OnGUI, where the
                // order of the HUD's pass and this screen's decided whether a hold counted).
                if (!endChoice.HasValue && NextChapter.HasValue && GesturePointer.Dwell(EndNextRect, "tutorial-next")) Choose(true);
                else if (!endChoice.HasValue && GesturePointer.Dwell(NextChapter.HasValue ? EndMenuRect : EndOnlyMenuRect, "tutorial-menu")) Choose(false);
                if (endChoice.HasValue) { bool next = endChoice.Value; var done = finished; End(); done?.Invoke(next); }
                return;
            }
            if (retryAt >= 0)
            {
                session.SpeedScale = 0;
                if (now < retryAt) return;
                retryAt = -1; Waiting = false; Message = retryReason = null; session.SpeedScale = 1;
                restart?.Invoke(rescueRunning && Script.Current == TutorialStep.Rescue ? TutorialCourse.RescueRunRestartZ : TutorialCourse.RestartZ(Script.Current));
                ResetStation(); seenMisses = session.TutorialMisses; return;
            }
            if (advanceAt >= 0)
            {
                // The alarm lesson rang: a moment under the light, then the hiding lesson starts in front of the same door.
                session.SpeedScale = 0;
                if (now < advanceAt) return;
                advanceAt = -1; session.SpeedScale = 1;
                restart?.Invoke(TutorialCourse.RestartZ(Script.Current));
                ResetStation(); seenMisses = session.TutorialMisses; return;
            }
            if (ruleAt >= 0)
            {
                // The first banana staggered the runner: the warning rule's picture, the runner and the chaser wait (review 1-2).
                session.SpeedScale = 0; session.ChaseHeld = true; seenMisses = session.TutorialMisses;
                if (now - ruleAt < RuleSeconds) return;
                ruleAt = -1; session.SpeedScale = 1;
            }
            // Under the 3, 2, 1 nothing counts yet (review 2-3).
            bool counting = Counting != null && Counting();
            if (counting) seenMisses = session.TutorialMisses;
            if (session.TutorialMisses > seenMisses)
            {
                // A slip inside the chunk of a lesson already passed (an early jump landing on its crate) is forgiven.
                if (runner.Z < forgiveUntilZ) seenMisses = session.TutorialMisses;
                else { Miss(now); return; }
            }
            session.SpeedScale = 1; stationCue = null;
            var step = Script.Current;
            // While the tutorial keeps the player waiting at a spot the chaser waits too (review 2-8); the zoo's song holds its
            // own lion (ZooMapView).
            if (Script.Chapter != TutorialChapter.Zoo) session.ChaseHeld = TutorialScript.Waits(step);
            Demo?.Show(TutorialScript.DemoClip(step, Script.Style));
            switch (Script.Condition)
            {
                case TutorialPass.Framed:
                    // Head to ankles (shoulders up for the upper body) in view for three seconds in a row.
                    session.SpeedScale = 0; Waiting = true; cue = null;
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
                    // Run in place (F and J in turn on the keys): RunSteps steps pass, at any pace; the count never goes down.
                    // Nothing counts under the 3, 2, 1. The runner waits at the end of the pace chunk.
                    if (NoCamera != null && NoCamera() && PlayStyleInfo.UsesCamera(Script.Style)) { Next(now); return; }
                    Hold(step); Waiting = true; cue = null;
                    Message = TutorialScript.Instruction(step, Script.Style);
                    if (StepCount == null) { Next(now); return; }
                    int total = StepCount();
                    if (lastStepTotal >= 0 && !counting) RunStepsDone = Mathf.Min(RunSteps, RunStepsDone + Mathf.Max(0, total - lastStepTotal));
                    lastStepTotal = total;
                    if (RunStepsDone >= RunSteps) { Next(now); return; }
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
                    // While the zoo song plays it moves the runner; the rescue's wall monkey on the run lets it go on.
                    if ((Zoo == null || !Zoo.Chase.Practice) && !(step == TutorialStep.Rescue && rescueRunning)) Hold(step);
                    Waiting = true; cue = null; Message = TutorialScript.Instruction(step, Script.Style);
                    // The search is called once the runner has stopped at the door (review 2-4); on the way there nothing
                    // new shows.
                    if (step == TutorialStep.Hide && !session.Prison.Holding) { Waiting = false; Message = null; }
                    TickStation(step, now);
                    // The call (tests and dev tools read it; the bottom cue draws it).
                    if (Active && Script.Current == step && Retrying == false) cue = stationCue.HasValue && step != TutorialStep.Rescue ? ActionCueText.Word(stationCue.Value, Script.Style) : null;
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
                    markedPeel = ahead;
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
                case TutorialPass.ObstaclePassed when step == TutorialStep.Rail:
                {
                    // One broken rail on the cart (review 1-8): crossing it leaning away from the missing side passes; crossing it
                    // upright is the run's own broken-rail failure, a counted miss.
                    var gap = FindRailGap();
                    if (gap == null) { Hide(); return; }
                    if (gap.Passed) { Next(now); return; }
                    LessonDistance = gap.transform.position.z - runner.Z;
                    Show(LessonDistance <= ShowDistance, false, now);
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
                    // The real corridor after the cell (PrisonLasers.Tutorial: a beam to jump, one to duck, one sweeping to step
                    // out of). All passed without a touch pass it; a touch is a counted miss and restarts at the corridor's start.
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
                    // Judged, not only passed: under easy judging a missed crate or pipe waits for a late jump or crouch
                    // (EasyWindow.Late) before it counts as a hit, and the lesson must not pass in that wait (QA 2026-12-04).
                    bool passed = true; foreach (var hazard in lesson) passed &= hazard.Judged;
                    if (passed) { Next(now); return; }
                    LessonDistance = lesson[0].transform.position.z - runner.Z;
                    Show(LessonDistance <= ShowDistance, TutorialScript.Performed(step, runner), now);
                    return;
                }
            }
        }

        // The stations the director runs itself.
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
                    // Both arms out is the T, not the reach: say "한 팔만!" for a moment (review 3-2).
                    if (PlayStyleInfo.UsesCamera(Script.Style) && TutorialScript.BothArmsOut(MyPose?.Invoke())) oneArmUntil = now + OneArmSeconds;
                    if (rescueRunning) { TickRescueRun(now); return; }
                    // One arm out toward the wall for a moment (the run's own reach: pose or Q and E): the stuck monkey pops out.
                    stationCue = CueAction.ReachRight;
                    if (now < oneArmUntil) Message = TutorialScript.OneArm;
                    reachFor = session.MineRescue.Reaching(-1) || session.MineRescue.Reaching(1) ? reachFor + Time.deltaTime : 0;
                    if (reachFor >= ReachSeconds)
                    {
                        foreach (var monkey in FindObjectsByType<StuckMonkeyView>(FindObjectsSortMode.None)) if (monkey.gameObject.activeInHierarchy && monkey.Sequence == TutorialCourse.RescueChunk) monkey.Rescue();
                        // Then one more on the run (review 1-5): the runner goes on, the step is not passed yet.
                        rescueRunning = true; reachFor = 0; stallFor = 0; stallReason = null;
                        rescuedAt = session.MineRescue.Rescued; missedAt = session.MineRescue.Missed; passedAt = Time.realtimeSinceStartup;
                        session.SpeedScale = 1;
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
                        stationCue = LessonDistance <= ZooCueDistance ? CueAction.ReachRight : (CueAction?)null;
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
                    bool due = ahead <= (step == TutorialStep.Fence ? ZooCueDistance : ZooChase.ArmsUpAhead);
                    stationCue = due ? (step == TutorialStep.Fence ? CueAction.Jump : CueAction.ArmsUp) : (CueAction?)null;
                    return;
                case TutorialStep.Rearview:
                    // One look at the real lion in the mirror while the song goes on.
                    if (!stationBegun) { if (Zoo != null) Zoo.ShowLion(); stationBegun = true; }
                    pictureFor += Time.deltaTime;
                    if (pictureFor >= PictureSeconds) Next(now);
                    return;
                case TutorialStep.Hide:
                    // The real cell door and searchlight (PrisonStage, PrisonCourse): the lock opening passes it; the light going by
                    // with the door shut (or the alarm, which is a counted miss) means another try.
                    if (session.Prison.Opened[0]) { Next(now); return; }
                    if (session.Prison.Phase == PrisonPhase.Flat && runner.Z > TutorialCourse.PrisonCellChunk * RouteSurface.Length + PrisonCourse.DoorZ + 1f) { retryReason = "자물쇠가 덜 열렸어요"; Miss(now); return; }
                    // Hidden but too shallow to fill the lock in time (review 1-9; PrisonCourse: depth .67 just makes it).
                    if (session.Prison.Holding && session.Prison.Hidden && session.HideDepth >= 0f && session.HideDepth < DeepHide) Message = "더 깊이 숙여요";
                    return;
            }
        }
        // The rescue's wall monkey on the run: the real judge rescues it (in its lane, the arm out within the last second) or
        // counts it missed, which is another try from just before it.
        private void TickRescueRun(float now)
        {
            var runner = session.Runner;
            Message = now < oneArmUntil ? TutorialScript.OneArm : TutorialScript.RescueRunInstruction(Script.Style);
            LessonDistance = MineRescuePlan.RouteZ(TutorialCourse.RescueRunChunk) - runner.Z;
            if (session.MineRescue.Rescued > rescuedAt) { Next(now); return; }
            if (session.MineRescue.Missed > missedAt)
            {
                retryReason = runner.Lane != TutorialCourse.RescueRunSide ? "오른쪽 길이 아니었어요" : TutorialScript.MissReason(TutorialStep.Rescue, Script.Style);
                Miss(now);
            }
        }
        // The chase lesson ("slow lets it come, a hit makes you stagger"): one stagger taken on purpose (the first banana).
        // Getting past without it is another try. (AlarmRule, the warden's lunge, is no longer in a chapter.)
        private void TickWarned(TutorialStep step, float now)
        {
            var runner = session.Runner;
            if (step == TutorialStep.WarnRule ? session.Staggers > staggersAt : session.Lunges > lungesAt) { Next(now); return; }
            cue = null;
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
        // While the lesson is in view its instruction shows and its action completes it.
        private void Show(bool inView, bool performed, float now)
        {
            if (!inView) { Hide(); return; }
            if (performed) { Next(now); return; }
            var step = Script.Current;
            Waiting = true;
            var call = ActionCuePresenter.Find(session, map, Script.Style);
            cue = call;
            // Jump and crouch: the instruction names the coming move until the action's timing is due (review 3-9).
            Message = TutorialScript.Timed(step) && call == null ? TutorialScript.Prepare(step, Script.Style) : TutorialScript.Instruction(step, Script.Style);
        }
        // The pace lessons and stations keep the runner at their spot until they pass (the speed gauge still follows the steps).
        private static readonly ZooObstacle[] NoObstacles = new ZooObstacle[0];
        private void Hold(TutorialStep step) { session.SpeedScale = session.Runner.Z >= TutorialCourse.HoldZ(Script.Chapter, step) ? 0 : 1; }
        private readonly List<FloorItemController> peels = new List<FloorItemController>(2);
        // The banana to dodge, marked on screen (review 3-4).
        private FloorItemController markedPeel;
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
        private CartRailGap FindRailGap()
        {
            if (map == null) return null;
            foreach (var item in map.Active)
            {
                if (item.Chunk.Sequence != TutorialCourse.RailChunk || !item.Chunk.gameObject.activeSelf || item.Chunk.RailGaps == null) continue;
                foreach (var gap in item.Chunk.RailGaps) if (gap != null && gap.gameObject.activeInHierarchy) return gap;
            }
            return null;
        }
        private void Hide() { LessonDistance = float.PositiveInfinity; Waiting = false; Message = null; cue = null; markedPeel = null; }
        private void Next(float now)
        {
            var step = Script.Current;
            int chunk = TutorialCourse.ChunkOf(step);
            // Slips are forgiven only in the chunk of an obstacle lesson just passed (not after the running lesson).
            if (chunk >= 0 && !TutorialScript.Waits(step)) forgiveUntilZ = Mathf.Max(forgiveUntilZ, (chunk + 1) * RouteSurface.Length);
            Script.Pass(); ResetStation(); rescueRunning = false; markedPeel = null;
            Waiting = false; LessonDistance = float.PositiveInfinity; session.SpeedScale = 1; cue = null; Message = null;
            // Every pass: the count goes up at once with a small check beside it, without a sound, a flash or a word.
            passedAt = Time.realtimeSinceStartup;
            if (Script.Finished) doneAt = now;
            // The first banana took: the warning rule's picture before the second (review 1-2).
            else if (step == TutorialStep.WarnRule) ruleAt = now;
            if (step == TutorialStep.AlarmRule && !Script.Finished) advanceAt = now + AlarmSeconds;
        }
        private void Miss(float now)
        {
            var step = Script.Current;
            retryReason ??= TutorialScript.MissReason(step, Script.Style, step == TutorialStep.Laser ? CrossedBeam() : null);
            seenMisses = session.TutorialMisses; Script.Fail(); retryAt = now + RetrySeconds;
            Waiting = false; session.SpeedScale = 0; cue = null; Message = "다시 하기"; markedPeel = null; stationCue = null;
            if (Zoo != null) Zoo.StopPractice();
        }
        // The laser the runner crossed last (the one that was touched).
        private LaserKind? CrossedBeam()
        {
            float start = TutorialCourse.PrisonCorridorChunk * RouteSurface.Length; LaserKind? kind = null;
            foreach (var beam in PrisonLasers.Tutorial) if (start + beam.Z <= session.Runner.Z + .5f) kind = beam.Kind;
            return kind;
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

        // ---- Drawing (1280x720 HUD plane) ----

        // The title large in the middle, and the chip it flies into at the top right: right of the monkeys and the chase bar
        // (which end at x 853), above the distance badge and the pose window (bottom right), where the ranking strip of a real
        // run sits (the tutorial has none). The middle card stays above the pace gauge and below the stair gauge.
        public static readonly Rect TitleRect = new Rect(340, 204, 600, 120), ChipRect = new Rect(936, 24, 320, 64);
        // "다시!" and its reason, the instruction line and its note, the stuck reason.
        public static readonly Rect RetryRect = new Rect(340, 160, 600, 110), ReasonRect = new Rect(340, 276, 600, 40), LineRect = new Rect(290, 276, 700, 46),
            NoteRect = new Rect(340, 326, 600, 34), AnyTimeRect = new Rect(340, 366, 600, 34), StallRect = new Rect(340, 428, 600, 40);
        // The follow-along view (review 3-8): the demo on the left and the joint comparison on the right, both off the track's
        // middle and above the bottom cue.
        public static readonly Rect FollowDemoRect = new Rect(24, 180, 260, 300), FollowJointsRect = new Rect(870, 100, 386, 340);
        // The step whose title is in the middle or on its way (-1: none yet), when it started, and the step the chip shows.
        private int titleIndex = -1, chipIndex = -1;
        private float titleAt;
        // A step's title starts once nothing else holds the middle: the 3, 2, 1, the warning picture, "다시!".
        private void UpdateTitle(float now, bool counting)
        {
            if (Script.Finished) return;
            if (titleIndex != Script.Index)
            {
                if (counting || ruleAt >= 0 || Retrying) return;
                titleIndex = Script.Index; titleAt = now;
            }
            // A mistake while the title is still in the middle sends it to the chip at once.
            if (Retrying && !TutorialTitleCard.Arrived(now - titleAt)) titleAt = now - TutorialTitleCard.HoldSeconds - TutorialTitleCard.FlySeconds;
            if (TutorialTitleCard.Arrived(now - titleAt)) chipIndex = titleIndex;
        }
        // The title card is in the middle (or flying): the instruction waits under it.
        private bool TitleCentred(float now) => titleIndex == Script.Index && !TutorialTitleCard.Arrived(now - titleAt);

        private void OnGUI()
        {
            if (!Active || session.Flow.State != GameFlowState.Running || session.Paused || (visible != null && !visible())) return;
            skin ??= new HudSkin();
            var old = GUI.matrix; GUI.matrix = ViewportLayout.GuiMatrix; GUI.depth = -5;
            if (doneAt >= 0) { DrawEnd(); GUI.color = Color.white; GUI.matrix = old; return; }
            if (Event.current.type != EventType.Repaint) { GUI.matrix = old; return; }
            float now = Time.realtimeSinceStartup;
            bool counting = Counting != null && Counting();
            UpdateTitle(now, counting);
            var step = Script.Current;
            DrawChip(now);
            bool centred = TitleCentred(now);
            bool entry = Zoo != null && Zoo.Chase.Practice && (Zoo.Chase.Phase == ZooPhase.Cut || Zoo.Chase.Phase == ZooPhase.Shout);
            if (ruleAt >= 0) DrawRule(now);
            else if (Retrying)
            {
                skin.Card(RetryRect, Palette.A(Palette.Ground, .88f));
                GUI.color = new Color(1, .7f, .3f); GUI.Label(RetryRect, "다시!", skin.Centered(58, FontStyle.Bold));
                // The failed try's reason, under "다시!" (review 2-12).
                if (!entry && !string.IsNullOrEmpty(retryReason)) Reason(ReasonRect, retryReason);
            }
            // The zoo's entry cut and its shout keep the middle of the screen to themselves; the 3, 2, 1 too (review 3-5).
            else if (!entry && !counting && !centred && !Script.Finished && !string.IsNullOrEmpty(Message))
            {
                skin.Card(LineRect, Palette.A(Palette.Ground, .82f));
                GUI.color = Palette.Cream; GUI.Label(LineRect, Message, skin.Centered(24, FontStyle.Bold));
                var note = TutorialScript.Note(step, Script.Style);
                if (!string.IsNullOrEmpty(note) && Waiting)
                {
                    skin.Card(NoteRect, Palette.A(Palette.Ground, .72f));
                    GUI.color = Palette.Sand; GUI.Label(NoteRect, note, skin.Centered(19, FontStyle.Bold));
                }
                var anyTime = TutorialScript.AnyTimeNote(step, Script.Style);
                if (!string.IsNullOrEmpty(anyTime) && Waiting)
                {
                    skin.Card(AnyTimeRect, Palette.A(Palette.Ground, .72f));
                    GUI.color = Palette.Sand; GUI.Label(AnyTimeRect, anyTime, skin.Centered(19, FontStyle.Bold));
                }
                // A stuck waiting step says why (review 2-7), under the pace gauge and the reach bar.
                if (!string.IsNullOrEmpty(stallReason)) Reason(StallRect, stallReason);
            }
            if (!Retrying && ruleAt < 0)
            {
                DrawStation(step);
                if (step == TutorialStep.Banana && Waiting && markedPeel != null) MarkPeel(markedPeel.transform.position, now);
            }
            if (ruleAt < 0) DrawDemo();
            if (centred && !counting && !entry) DrawTitle(now);
            GUI.color = Color.white; GUI.matrix = old;
        }
        private string CountLine(int done) => TutorialScript.ChapterTitle(Script.Chapter) + "  " + done + " / " + (Script.Steps.Count - 1);
        private int Done => Mathf.Min(Script.Index, Script.Steps.Count - 1);
        // The title in the middle, then on its way to the chip (scaled down around its centre), fading into the chip's text.
        private void DrawTitle(float now)
        {
            float p = TutorialTitleCard.Progress(now - titleAt);
            var from = TitleRect.center; var to = ChipRect.center;
            float s = Mathf.Lerp(1f, ChipRect.height / TitleRect.height, p);
            var keep = GUI.matrix;
            GUI.matrix = keep * Matrix4x4.TRS(new Vector3(Mathf.Lerp(from.x, to.x, p), Mathf.Lerp(from.y, to.y, p), 0), Quaternion.identity, new Vector3(s, s, 1));
            var card = new Rect(-TitleRect.width * .5f, -TitleRect.height * .5f, TitleRect.width, TitleRect.height);
            skin.Card(card, Palette.A(Palette.Ground, .88f));
            float big = 1f - Mathf.Clamp01((p - .6f) / .4f);
            string title = TutorialScript.Title(Script.Current, Script.Style);
            GUI.color = Palette.A(Palette.Gold, big); GUI.Label(new Rect(card.x, card.y + 4, card.width, 78), title, skin.Centered(58, FontStyle.Bold));
            GUI.color = Palette.A(Palette.Sand, big); GUI.Label(new Rect(card.x, card.y + 80, card.width, 32), CountLine(Done), skin.Centered(22, FontStyle.Bold));
            GUI.matrix = keep;
        }
        // The chip: the title of the step it shows, the chapter count, and the check for a moment after a pass.
        private void DrawChip(float now)
        {
            if (chipIndex < 0 || chipIndex >= Script.Steps.Count) return;
            skin.Card(ChipRect, Palette.A(Palette.Ground, .85f));
            GUI.color = Palette.Gold;
            GUI.Label(new Rect(ChipRect.x, ChipRect.y + 2, ChipRect.width, 34), TutorialScript.Title(Script.Steps[chipIndex], Script.Style), skin.Centered(24, FontStyle.Bold));
            GUI.color = Palette.Sand;
            GUI.Label(new Rect(ChipRect.x, ChipRect.y + 35, ChipRect.width, 24), CountLine(Done), skin.Centered(16, FontStyle.Bold));
            float since = now - passedAt;
            if (since >= 0 && since < CheckSeconds) Check(new Rect(ChipRect.xMax - 40, ChipRect.y + 37, 22, 20), Mathf.Clamp01((CheckSeconds - since) / .3f));
        }
        // The warning rule after the first banana (review 1-2): the four pictures, one line, and an arrow to the chase bar.
        private void DrawRule(float now)
        {
            float t = now - ruleAt;
            float pulse = .6f + .4f * Mathf.Sin(t * 8f);
            // The chase bar (RunHudView: 640, 124, 640 x 80 at 1080p) framed, with the arrow up to it.
            var bar = new Rect(418, 84, 444, 54);
            GUI.color = new Color(1f, .82f, .25f, pulse);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width, 4), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(bar.x, bar.yMax - 4, bar.width, 4), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(bar.x, bar.y, 4, bar.height), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(bar.xMax - 4, bar.y, 4, bar.height), Texture2D.whiteTexture);
            float lift = 6f * Mathf.Sin(t * 6f);
            Stroke(new Vector2(640, 244 + lift), new Vector2(640, 150 + lift), 8f);
            Stroke(new Vector2(640, 146 + lift), new Vector2(618, 172 + lift), 8f); Stroke(new Vector2(640, 146 + lift), new Vector2(662, 172 + lift), 8f);
            var line = new Rect(340, 254, 600, 50);
            skin.Card(line, Palette.A(Palette.Ground, .88f));
            GUI.color = Palette.Cream; GUI.Label(line, TutorialScript.RuleLine, skin.Centered(28, FontStyle.Bold));
            TutorialPictures.WarnRule(skin, t);
        }
        // A red arrow bobbing over the banana to dodge (review 3-4).
        private static void MarkPeel(Vector3 world, float now)
        {
            var eye = Camera.main;
            if (eye == null) return;
            var screen = eye.WorldToScreenPoint(world + Vector3.up * .5f);
            if (screen.z <= 0f) return;
            var at = ViewportLayout.GuiMatrix.inverse.MultiplyPoint3x4(new Vector3(screen.x, Screen.height - screen.y, 0f));
            float bob = 8f * Mathf.Sin(now * 7f);
            var tip = new Vector2(at.x, at.y - 10f + bob);
            GUI.color = new Color(1f, .3f, .25f, .95f);
            Stroke(tip + new Vector2(0, -56), tip + new Vector2(0, -8), 8f);
            Stroke(tip, tip + new Vector2(-18, -22), 8f); Stroke(tip, tip + new Vector2(18, -22), 8f);
        }
        // The end screen's panel and buttons (1280x720 plane); tests point the hand cursor at them.
        public static readonly Rect EndPanelRect = new Rect(390, 150, 500, 290), EndNextRect = new Rect(420, 316, 210, 72),
            EndMenuRect = new Rect(650, 316, 210, 72), EndOnlyMenuRect = new Rect(510, 316, 260, 72);
        // Tests: pass every step left, which opens the end screen.
        public void PassAllForTests() { while (Active && !Script.Finished) Next(Time.realtimeSinceStartup); }
        // Tests and tools: pass the steps before this one and start it in front of its spot, as after a retry.
        public void SkipToForTests(TutorialStep step)
        {
            while (Active && !Script.Finished && Script.Current != step) Next(Time.realtimeSinceStartup);
            if (!Active || Script.Current != step) return;
            ruleAt = advanceAt = -1; restart?.Invoke(TutorialCourse.RestartZ(step)); ResetStation(); seenMisses = session.TutorialMisses;
        }
        // The end of the chapter (review 2-11): the next chapter opened, and two buttons (Enter or Space: next, Esc: menu; a
        // hand held over a button works as on the menus).
        private void DrawEnd()
        {
            var next = NextChapter;
            var e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space) { Choose(next.HasValue); e.Use(); }
                else if (e.keyCode == KeyCode.Escape) { Choose(false); e.Use(); }
            }
            var panel = EndPanelRect;
            var nextButton = EndNextRect;
            var menuButton = next.HasValue ? EndMenuRect : EndOnlyMenuRect;
            if (e.type == EventType.Repaint)
            {
                skin.Card(panel, Palette.A(Palette.Ground, .92f));
                GUI.color = Palette.Gold; GUI.Label(new Rect(panel.x, panel.y + 26, panel.width, 64), TutorialScript.ChapterTitle(Script.Chapter) + " 끝", skin.Centered(46, FontStyle.Bold));
                GUI.color = Palette.Cream;
                GUI.Label(new Rect(panel.x, panel.y + 104, panel.width, 44), next.HasValue ? (int)next.Value + 1 + "장 열림" : "튜토리얼 끝", skin.Centered(30, FontStyle.Bold));
                GUI.color = Palette.Sand;
                GUI.Label(new Rect(panel.x, panel.y + 250, panel.width, 26), next.HasValue ? "Enter 다음 장    Esc 메뉴" : "Enter 메뉴", skin.Centered(16, FontStyle.Normal));
            }
            if (next.HasValue && EndButton(nextButton, "다음 장", true, "tutorial-next")) Choose(true);
            if (EndButton(menuButton, "메뉴", !next.HasValue, "tutorial-menu")) Choose(false);
            // The hand cursor and its ring over this panel: the HUD draws them before this screen (GUI.depth -5 is on top),
            // so under the panel the player could not see where the hand pointed (owner 2026-12-04).
            GesturePointer.Draw();
        }
        private bool EndButton(Rect r, string label, bool primary, string id)
        {
            if (Event.current.type == EventType.Repaint)
            {
                skin.Card(r, primary ? Palette.Gold : Palette.A(Palette.Wood, .95f));
                GUI.color = primary ? Palette.Outline : Palette.Cream; GUI.Label(r, label, skin.Centered(30, FontStyle.Bold));
            }
            // The mouse; the hand holds these buttons in Tick (GesturePointer.Dwell).
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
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
            switch (step)
            {
                case TutorialStep.Cadence: DrawPace(); break;
                case TutorialStep.Rescue: if (!rescueRunning) TutorialPictures.Reach(skin, Mathf.Clamp01(reachFor / ReachSeconds)); break;
            }
        }
        // The running lesson gauge: the steps counted so far out of RunSteps, filling up (under the instruction and its note).
        public static readonly Rect PaceRect = new Rect(440, 368, 400, 54);
        private void DrawPace()
        {
            var box = PaceRect;
            skin.Card(box, Palette.A(Palette.Ground, .85f));
            var track = new Rect(box.x + 16, box.y + 34, box.width - 32, 12);
            GUI.color = new Color(1, 1, 1, .2f); GUI.DrawTexture(track, Texture2D.whiteTexture);
            GUI.color = RunStepsDone >= RunSteps ? new Color(.45f, 1f, .6f) : Palette.Gold;
            GUI.DrawTexture(new Rect(track.x, track.y, track.width * RunStepsDone / RunSteps, track.height), Texture2D.whiteTexture);
            GUI.color = Palette.Cream;
            GUI.Label(new Rect(box.x, box.y + 3, box.width, 28), TutorialScript.StepCountLine(RunStepsDone, RunSteps), skin.Centered(20, FontStyle.Bold));
        }
        // The mirror monkey: the character clip in the bottom-left, flipped like a mirror; after three misses of one step it grows
        // into the follow-along view (the demo on the left, the joint comparison on the right).
        private void DrawDemo()
        {
            var texture = Demo?.Texture;
            bool follow = Script.FollowAlong;
            // A move without a demo clip (its picture shows at the bottom): the joint comparison alone.
            if (texture == null) { if (follow && TutorialScript.Picture(Script.Current, Script.Style).HasValue) DrawJoints(FollowJointsRect); return; }
            // The zoo's rear-view mirror takes the bottom left: the small demo moves up while it shows.
            bool mirror = Zoo != null && Zoo.Chase.MirrorVisible;
            var frame = follow ? FollowDemoRect : new Rect(24, mirror ? 244 : 474, 210, 230);
            skin.Card(frame, Palette.A(Palette.Ground, .9f));
            GUI.color = follow ? Palette.Gold : Palette.Cream;
            GUI.Label(new Rect(frame.x, frame.y + 2, frame.width, 26), follow ? "따라 하기" : "시범", skin.Centered(follow ? 22 : 17, FontStyle.Bold));
            GUI.color = Color.white;
            float side = frame.width - 12;
            // Mirrored: the monkey raises the arm that the player sees on the same side of the picture.
            GUI.DrawTextureWithTexCoords(new Rect(frame.x + 6, frame.y + 30, side, Mathf.Min(side, frame.height - 36)), texture, new Rect(1, 0, -1, 1));
            if (follow) DrawJoints(FollowJointsRect);
        }
        // The joint comparison is on screen (the follow-along view of a step that has one).
        public bool ComparingJoints => Active && Script != null && !Script.Finished && Script.FollowAlong && (Demo?.Texture != null || TutorialScript.Picture(Script.Current, Script.Style).HasValue) && JointDemo.Compares(Script.Current);
        // After three misses: the reference stick figure doing the lesson next to the player's own joints, each with the
        // line the classifier uses (the player's from their calibration; green once crossed). The upper body draws the upper
        // body only (review 3-8).
        private void DrawJoints(Rect panel)
        {
            var step = Script.Current;
            if (!JointDemo.Compares(step)) return;
            var tuning = Tuning?.Invoke() ?? new MotionTuning();
            bool upper = Script.Style == PlayStyle.UpperBody;
            skin.Card(panel, Palette.A(Palette.Ground, .9f));
            GUI.color = Palette.Gold; GUI.Label(new Rect(panel.x, panel.y + 2, panel.width, 26), JointDemo.Title, skin.Centered(20, FontStyle.Bold));
            float w = (panel.width - 18) * .5f, h = panel.height - 90;
            var left = new Rect(panel.x + 6, panel.y + 56, w, h); var right = new Rect(left.xMax + 6, left.y, w, h);
            var refBase = JointDemo.ReferenceBaseline(Script.Style);
            JointDemo.Reference(step, Script.Style, Time.realtimeSinceStartup, reference);
            var refLine = JointDemo.Target(step, refBase, tuning);
            Figure(left, reference, refLine, JointDemo.Crossed(step, refBase, tuning, reference), upper);
            var mine = MyPose?.Invoke(); var myBase = MyBaseline != null ? MyBaseline() : default;
            bool mineCrossed = mine != null && mine.HasPose && JointDemo.Crossed(step, myBase, tuning, mine);
            if (mine != null && mine.HasPose) Figure(right, mine, JointDemo.Target(step, myBase, tuning), mineCrossed, upper);
            else { skin.Card(right, new Color(0, 0, 0, .35f)); GUI.color = Palette.Sand; GUI.Label(right, "카메라에 내 몸이\n보이면 여기에 나와요", skin.Centered(16, FontStyle.Normal)); }
            // What to do with the line, once over both figures (the cells are too narrow for it): green once the player's own
            // joints cross it, no praise word (owner 2026-12-02, review 3-8).
            if (refLine.Shown)
            {
                GUI.color = mineCrossed ? CrossedColor : LineColor;
                GUI.Label(new Rect(panel.x, panel.y + 28, panel.width, 26), YellowLine(refLine.Label), skin.Centered(18, FontStyle.Bold));
            }
            GUI.color = Palette.Cream;
            GUI.Label(new Rect(left.x, left.yMax + 2, w, 24), JointDemo.ReferenceLabel, skin.Centered(18, FontStyle.Bold));
            GUI.Label(new Rect(right.x, right.yMax + 2, w, 24), JointDemo.MineLabel, skin.Centered(18, FontStyle.Bold));
            GUI.color = Color.white;
        }
        private static readonly Color BoneColor = new Color(.3f, 1f, .55f), JointColor = new Color(1f, .85f, .2f), LineColor = new Color(1f, .78f, .2f), CrossedColor = new Color(.35f, 1f, .5f);
        // Joints from the knees down (BlazePose 25 to 32), left out of the upper body's figures.
        private const int FirstLegJoint = 25;
        // One stick figure in a cell, fitted to the frame's aspect, with its target line and the line's label ("노란 선", review 3-12).
        private void Figure(Rect cell, PoseFrame f, TargetLine line, bool crossed, bool upper)
        {
            skin.Card(cell, new Color(0, 0, 0, .35f));
            float aspect = f.Aspect > 0 ? f.Aspect : 1;
            var view = cell.width / cell.height > aspect ? new Rect(cell.center.x - cell.height * aspect * .5f, cell.y, cell.height * aspect, cell.height)
                : new Rect(cell.x, cell.center.y - cell.width / aspect * .5f, cell.width, cell.width / aspect);
            int last = upper ? FirstLegJoint : 29;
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
                    int i0 = PoseJoint.Bones[b, 0], i1 = PoseJoint.Bones[b, 1];
                    if (upper && (i0 >= FirstLegJoint || i1 >= FirstLegJoint)) continue;
                    var p = f.Points[i0]; var q = f.Points[i1];
                    if (p.Visibility < .5f || q.Visibility < .5f) continue;
                    for (int s = 0; s <= 8; s++) { float t = s / 8f; Dot(view, Mathf.Lerp(p.X, q.X, t), Mathf.Lerp(p.Y, q.Y, t), 4); }
                }
                GUI.color = JointColor;
                for (int i = 11; i < last; i++) if (f.Points[i].Visibility >= .5f) Dot(view, f.Points[i].X, f.Points[i].Y, 7);
                if (f.Points[0].Visibility >= .5f) Dot(view, f.Points[0].X, f.Points[0].Y, 10);
            }
            GUI.color = Color.white;
        }
        // The joint labels name "선"; the screen calls it the yellow line (review 3-12).
        public static string YellowLine(string label) => string.IsNullOrEmpty(label) || label.Contains("노란 선") ? label : label.Replace("선 ", "노란 선 ");
        private static void Dot(Rect view, float x, float y, float size)
        {
            if (x < 0 || x > 1 || y < 0 || y > 1) return;
            GUI.DrawTexture(new Rect(view.x + x * view.width - size * .5f, view.y + y * view.height - size * .5f, size, size), Texture2D.whiteTexture);
        }
        private void OnDestroy() { skin?.Dispose(); TutorialPictures.Dispose(); }
    }
}

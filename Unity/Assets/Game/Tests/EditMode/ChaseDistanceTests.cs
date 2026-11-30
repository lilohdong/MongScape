using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // Distance chase (owner 2026-11-30): one distance to the section's chaser, no warnings. Numbers: ChaseTuning.
    public sealed class ChaseDistanceTests
    {
        private const float L = RouteSurface.Length;
        private static readonly MotionTuning Tuning = new MotionTuning();
        private static RunSession Running()
        {
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            run.Runner.SetStartZ(5f); run.Tick(.01f);
            return run;
        }
        private static RoutePlan Choose(SectionKind kind)
        {
            var plan = new RoutePlan(new RunConfig(), 5); int lane = 0;
            for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(CartFork.FirstChunk, l)) == kind) lane = l;
            plan.UpdateChoice(CartFork.Decision + 1, lane); return plan;
        }
        // Runs in place on the first mine chunk (no cart, no stairs) at a pace for some seconds, optionally with a cadence.
        private static void Run(RunSession run, float seconds, float pace, float? spm = null, float z = 5f)
        {
            for (float t = 0; t < seconds - 1e-4f && run.Flow.State == GameFlowState.Running; t += .1f)
            {
                run.CadenceScale = pace; run.CadenceMeasured = spm.HasValue; run.StepsPerMinute = spm ?? 0f;
                run.Runner.SetStartZ(z); run.Tick(.1f);
            }
        }
        [TearDown] public void ClearPlan() => RouteSurface.UsePlan(null);

        [Test] public void TheChaseStartsAtTheStartGapWithNoWarnings()
        {
            var run = Running();
            Assert.AreEqual(ChaseTuning.StartGap, run.ChaseGap, .2f);
            Assert.AreEqual(ChaserKind.Police, run.Chaser.Kind);
        }
        [Test] public void RunningSlowlyEndsInTheCapture()
        {
            var run = Running();
            Run(run, 30f, CadencePace.Walk);
            Assert.AreEqual(GameFlowState.Caught, run.Flow.State, "Walking all the time lets the police catch up");
            Assert.AreEqual(CaptureReason.Chased, run.Reason); Assert.AreEqual(ChaserKind.Police, run.CaughtBy);
        }
        // High knees in place (owner 2026-11-30): the pace never drops below running, and the chase uses that same pace.
        // The first 20 s at 150 a minute set a fast chaser (119 %); then 8 s of high knees at 90 a minute.
        [Test] public void HighKneesKeepTheRunningPaceInTheChase()
        {
            (RunSession run, CadencePace pace) Play(bool highKnees)
            {
                var run = Running(); var pace = new CadencePace();
                void Step(float spm, bool knees)
                {
                    pace.Tick(.1f, true, spm, Tuning, CadencePace.Target(Tuning), true, false, knees); run.ApplyPace(pace);
                    run.CadenceMeasured = true; run.StepsPerMinute = spm; run.Runner.SetStartZ(5f); run.Tick(.1f);
                }
                for (float t = 0; t < 20f; t += .1f) Step(150f, false);
                for (float t = 0; t < 8f && run.Flow.State == GameFlowState.Running; t += .1f) Step(90f, highKnees);
                return (run, pace);
            }
            var knees = Play(true); var plain = Play(false);
            Assert.AreEqual(CadencePace.Run, knees.pace.Scale, 1e-4, "High knees at 90 a minute: the running pace");
            Assert.AreEqual(CadencePace.Run, knees.run.CadenceScale, 1e-4, "The run (speed and chase) takes the same pace");
            Assert.AreEqual(GameFlowState.Running, knees.run.Flow.State, "Still ahead of the chaser after 8 s");
            Assert.AreEqual(GameFlowState.Caught, plain.run.Flow.State, "The same 90 a minute without high knees is caught");
        }
        [Test] public void RunningFastOpensTheGapUpToTheMax()
        {
            var run = Running(); float start = run.ChaseGap;
            Run(run, 2f, CadencePace.Sprint);
            Assert.Greater(run.ChaseGap, start, "A sprint opens the gap");
            Run(run, 20f, CadencePace.Sprint);
            Assert.AreEqual(ChaseTuning.MaxGap, run.ChaseGap, 1e-4, "Never more than the max gap");
            Assert.AreEqual(GameFlowState.Running, run.Flow.State);
        }
        [Test] public void AHitStaggersAndThePursuerComesWithoutAnyOtherPenalty()
        {
            var run = Running(); Run(run, 3f, 1f); float before = run.ChaseGap;
            Assert.IsTrue(run.Hit(true)); Assert.IsTrue(run.Runner.Stumbling);
            Assert.AreEqual(ChaseTuning.StaggerPace, run.Runner.SpeedMultiplier, 1e-5, "Almost stopped while staggering");
            Assert.IsFalse(run.Hit(true), "Two pieces of one row are one stagger");
            Run(run, ChaseTuning.StaggerSeconds + .1f, 1f);
            Assert.IsFalse(run.Runner.Stumbling, "The stagger lasts StaggerSeconds");
            Assert.Less(run.ChaseGap, before - 3f, "The chaser came closer by what the stagger cost");
            Assert.AreEqual(1, run.Staggers); Assert.AreEqual(GameFlowState.Running, run.Flow.State, "One hit is never a capture by itself");
        }
        [Test] public void TwoOrThreeHitsInARowCatchEvenWhileSprinting()
        {
            var run = Running();
            // A runner whose usual cadence is a good jog (130 steps a minute): the chaser keeps up at its share of that.
            Run(run, ChaseTuning.BaselineSeconds, 1.15f, 130f);
            Assert.IsTrue(run.Pursuit.BaselineReady); Assert.AreEqual(130f, run.Pursuit.BaselineSpm, .5f);
            Run(run, 20f, CadencePace.Sprint);
            Assert.AreEqual(ChaseTuning.MaxGap, run.ChaseGap, 1e-3, "Sprinting from the full gap");
            int hits = 0;
            for (; hits < 3 && run.Flow.State == GameFlowState.Running; hits++) { run.Hit(true); Run(run, 1.2f, CadencePace.Sprint); }
            Assert.AreEqual(GameFlowState.Caught, run.Flow.State, "Three hits in a row catch even a sprinter at the full gap");
            Assert.LessOrEqual(hits, 3);
            var two = Running(); Run(two, ChaseTuning.BaselineSeconds, 1.15f, 130f); Run(two, 20f, CadencePace.Sprint);
            for (int i = 0; i < 2; i++) { two.Hit(true); Run(two, 1.2f, CadencePace.Sprint); }
            Assert.AreEqual(GameFlowState.Running, two.Flow.State, "Two hits from the full gap leave a little room");
            Assert.Less(two.ChaseGap, ChaseTuning.ShowGap, "but the chaser is right there");
        }
        [Test] public void ABananaStaggersInsteadOfAWarning()
        {
            var run = Running(); float before = run.ChaseGap;
            Assert.IsTrue(run.Slip(SlipSource.Banana)); Assert.IsTrue(run.Runner.Stumbling); Assert.AreEqual(SlipSource.Banana, run.LastSlipSource);
            Run(run, 1f, 1f); Assert.Less(run.ChaseGap, before);
            Assert.IsTrue(run.Slip(SlipSource.Floor)); Assert.IsTrue(run.Runner.Slowing, "A floor hazard still only slows");
        }
        [Test] public void AMissedKneeBeatStallsTheClimbAndLetsTheChaserCome()
        {
            float stairZ = 4 * L + 2.5f; // the authored lap's stair chunk (type 7), at the start of its judged span
            Assert.IsTrue(RouteSurface.IsStair(RouteSurface.TypeAt(4)));
            var stepping = Running(); var missing = Running();
            stepping.Runner.SetStartZ(stairZ); missing.Runner.SetStartZ(stairZ); stepping.Tick(.01f); missing.Tick(.01f);
            float a = stepping.ChaseGap, b = missing.ChaseGap; bool steppingStalled = false;
            for (int i = 0; i < 30; i++)
            {
                if (i % 4 == 0) stepping.Runner.Command(MotionCommand.KneeStep);
                foreach (var run in new[] { stepping, missing }) { run.CadenceScale = 1f; run.Tick(.1f); }
                steppingStalled |= stepping.StairStalled;
            }
            Assert.IsTrue(missing.StairStalled, "Still on the stairs, the beat late"); Assert.IsFalse(steppingStalled);
            Assert.Less(missing.CurrentSpeed, stepping.CurrentSpeed * .3f, "A late knee beat hardly climbs");
            Assert.GreaterOrEqual(stepping.ChaseGap, a, "Keeping the knee beat holds the chaser off");
            Assert.Less(missing.ChaseGap, b - 6f, "Missing the beat lets the chaser come about 4 m a second");
        }
        [Test] public void TheChaserTakesTheRunnersUsualCadenceBetweenAFloorAndACeiling()
        {
            var slow = new ChaseDistance(); for (int i = 0; i < 300; i++) slow.Observe(.1f, 40f);
            Assert.IsTrue(slow.BaselineReady); Assert.AreEqual(40f, slow.MeasuredSpm, .01f);
            Assert.AreEqual(ChaseTuning.BaselineMinSpm, slow.BaselineSpm, "Running slowly at the start does not make the chaser slow");
            var fast = new ChaseDistance(); for (int i = 0; i < 300; i++) fast.Observe(.1f, 230f);
            Assert.AreEqual(ChaseTuning.BaselineMaxSpm, fast.BaselineSpm, "A very fast start does not make the chaser unbeatable");
            Assert.Less(fast.ChaserPace(0f, Tuning), CadencePace.Sprint, "A sprint still outruns the fastest chaser");
            var mid = new ChaseDistance(); for (int i = 0; i < 100; i++) mid.Observe(.1f, 120f);
            Assert.IsFalse(mid.BaselineReady); Assert.AreEqual(ChaseTuning.BaselineMinSpm, mid.BaselineSpm, "Until 20 s are measured the floor applies");
            for (int i = 0; i < 100; i++) mid.Observe(.1f, 120f);
            for (int i = 0; i < 100; i++) mid.Observe(.1f, 60f);
            Assert.AreEqual(120f, mid.BaselineSpm, .01f, "Only the first 20 s count");
            Assert.AreEqual(CadencePace.Factor(120f, Tuning) * ChaseTuning.ChaserShare, mid.ChaserPace(0f, Tuning), 1e-5);
        }
        [Test] public void TheChaserGetsALittleFasterWithDistanceUpToItsMax()
        {
            var chase = new ChaseDistance(); for (int i = 0; i < 300; i++) chase.Observe(.1f, 120f);
            float start = chase.ChaserPace(0f, Tuning), later = chase.ChaserPace(1000f, Tuning);
            Assert.AreEqual(start * (1f + ChaseTuning.ChaserRampPerKm), later, 1e-4);
            Assert.AreEqual(ChaseTuning.ChaserPaceMax, chase.ChaserPace(100000f, Tuning), 1e-5);
        }
        [Test] public void FasterCadenceIsAlwaysALittleFaster()
        {
            float previous = CadencePace.Factor(0f, Tuning);
            for (int spm = 75; spm <= 160; spm += 5) { float f = CadencePace.Factor(spm, Tuning); Assert.Greater(f, previous, "No flat stretch at " + spm); previous = f; }
            Assert.AreEqual(CadencePace.Run, CadencePace.Factor(Tuning.RunCadence, Tuning), 1e-5);
        }
        [Test] public void TheTutorialNeverCatches()
        {
            var run = new RunSession(new RunConfig()) { IsTutorial = true };
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            Run(run, 40f, CadencePace.Walk);
            Assert.AreEqual(GameFlowState.Running, run.Flow.State); Assert.AreEqual(ChaseTuning.TutorialFloor, run.ChaseGap, 1e-4);
        }
        [Test] public void AShieldPushesTheChaserBackRightBeforeTheCapture()
        {
            var run = Running(); run.Items.Activate(ItemKind.Shield);
            for (int i = 0; i < 400 && run.ShieldSaves == 0; i++) Run(run, .1f, CadencePace.Walk);
            Assert.AreEqual(1, run.ShieldSaves); Assert.IsFalse(run.Items.IsActive(ItemKind.Shield));
            Assert.Greater(run.ChaseGap, ChaseTuning.ShieldPush, "Pushed back from the trigger gap");
            Assert.AreEqual(GameFlowState.Running, run.Flow.State);
        }
        [Test] public void SharpEarsHearTheChaserComingFromFartherAway()
        {
            var run = Running(); Assert.AreEqual(ChaseTuning.CueGap, run.CueGap);
            var levels = new TraitLevels(); levels.Set(TraitId.SharpEars, 2); run.ApplyTraits(levels.ForRun());
            Assert.AreEqual(ChaseTuning.CueGap + 2 * ChaseTuning.SharpEarsGap, run.CueGap);
            Assert.IsFalse(run.ChaserCloseCue);
            for (int i = 0; i < 100 && !run.ChaserCloseCue; i++) Run(run, .1f, CadencePace.Walk);
            Assert.IsTrue(run.ChaserCloseCue); Assert.LessOrEqual(run.ChaseGap, run.CueGap);
            Assert.Greater(run.ChaseGap, ChaseTuning.ShowGap, "Heard before the chaser is seen");
        }
        [Test] public void ThickFurSkipsTheFirstStagger()
        {
            var run = Running(); var levels = new TraitLevels(); levels.Set(TraitId.ThickFur, 1); run.ApplyTraits(levels.ForRun());
            Assert.IsFalse(run.Hit(true)); Assert.IsFalse(run.Runner.Stumbling);
            Assert.IsTrue(run.Hit(true)); Assert.IsTrue(run.Runner.Stumbling);
        }
        [Test] public void TheSearchlightAlarmIsTheWardenLunging()
        {
            RouteSurface.UsePlan(Choose(SectionKind.Prison));
            var run = Running(); run.Runner.SetStartZ(CartFork.DestinationChunk * L + 1f); run.Tick(.01f);
            Assert.AreEqual(ChaserKind.Warden, run.Chaser.Kind);
            float before = run.ChaseGap; run.Lunge();
            Assert.AreEqual(before - ChaseTuning.AlarmLunge, run.ChaseGap, 1e-4); Assert.AreEqual(1, run.Lunges);
            run.Lunge(); run.Lunge();
            Assert.AreEqual(GameFlowState.Caught, run.Flow.State); Assert.AreEqual(ChaserKind.Warden, run.CaughtBy);
        }
        [Test] public void EverySectionStartsItsOwnChaseAndTheCartRests()
        {
            RouteSurface.UsePlan(Choose(SectionKind.Zoo));
            var run = Running();
            run.Pursuit.Move(-6f); Assert.Less(run.ChaseGap, ChaseTuning.StartGap);
            run.Runner.SetStartZ(CartFork.DestinationChunk * L + 1f); run.Tick(.01f);
            Assert.AreEqual(SectionKind.Zoo, run.Section.Kind); Assert.AreEqual(ChaserKind.Lion, run.Chaser.Kind);
            Assert.AreEqual(ChaseTuning.StartGap, run.ChaseGap, .1f, "The lion starts at the start gap");
            var cart = Running(); float gap = cart.ChaseGap;
            for (int i = 0; i < 20; i++) { cart.CadenceScale = CadencePace.Walk; cart.Runner.SetStartZ(L + 5f); cart.Tick(.1f); }
            Assert.IsTrue(cart.Runner.Riding); Assert.AreEqual(gap, cart.ChaseGap, 1e-4, "No chase on the cart");
        }
        [Test] public void TheZooLionFollowsTheDistanceAndRoarsOnceWhenClose()
        {
            var zoo = new ZooChase(); int roars = 0; zoo.RoarStarted += () => roars++;
            zoo.Start(new[] { new ZooObstacle(100f, ZooNoteKind.Jump) }, 0f, 540f, false);
            zoo.Tick(ZooChase.CutSeconds + ZooChase.ShoutSeconds + .1f, 1f, .2f);
            Assert.AreEqual(.2f, zoo.Lion, 1e-5); Assert.IsFalse(zoo.MirrorVisible);
            zoo.Tick(.1f, 2f, ZooChase.MirrorAt + .01f); Assert.IsTrue(zoo.MirrorVisible); Assert.AreEqual(0, roars);
            zoo.Tick(.1f, 3f, ZooChase.RoarAt + .01f); zoo.Tick(.1f, 4f, ZooChase.RoarAt + .05f);
            Assert.AreEqual(1, roars); Assert.IsTrue(zoo.Roaring);
            zoo.Tick(.1f, 120f, .5f);
            Assert.AreEqual(1, zoo.Misses, "A fence passed without a jump is a miss (the view staggers the runner)");
        }
    }
}

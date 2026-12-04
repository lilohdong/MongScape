using Mongscape.Domain;
using NUnit.Framework;
using System.Linq;

namespace Mongscape.Tests
{
    public sealed class PrisonCourseTests
    {
        private const float Dt = .05f;
        // Branch index of set s's cell chunk.
        private static int Cell(int set) => PrisonCourse.CellIndex(set);

        // Runs one hold at set s's door with a fixed posture until the hold ends (or maxSeconds).
        private static void Hold(PrisonCourse course, int set, bool hidden, float depth, float maxSeconds = 20f)
        {
            course.Tick(Dt, Cell(set), 5f, false, 0f);
            Assert.AreEqual(PrisonPhase.Approach, course.Phase);
            for (float t = 0; t < maxSeconds; t += Dt)
            {
                course.Tick(Dt, Cell(set), PrisonCourse.DoorZ, hidden, depth);
                if (course.Phase != PrisonPhase.Hold) return;
            }
        }

        [Test] public void BranchFollowsTheFixedSetOrder()
        {
            Assert.AreEqual(17, PrisonCourse.Chunks.Length);
            Assert.AreEqual(3, PrisonCourse.CorridorChunks, "the laser corridor is three chunks");
            int n = PrisonCourse.SetLength;
            for (int s = 0; s < PrisonCourse.Sets; s++)
            {
                Assert.IsTrue(RouteSurface.IsStair(PrisonCourse.Chunks[s * n]), "set " + s + " starts with stairs");
                Assert.AreEqual(PrisonPhase.Stairs, PrisonCourse.PhaseOf(s * n, 10f, out int set)); Assert.AreEqual(s, set);
                Assert.AreEqual(PrisonPhase.Approach, PrisonCourse.PhaseOf(s * n + 1, 3f, out _));
                Assert.AreEqual(PrisonPhase.Hold, PrisonCourse.PhaseOf(s * n + 1, PrisonCourse.DoorZ, out _));
                for (int c = 0; c < PrisonCourse.CorridorChunks; c++)
                {
                    Assert.AreEqual(PrisonPhase.Flat, PrisonCourse.PhaseOf(s * n + 2 + c, 3f, out _));
                    Assert.IsFalse(RouteSurface.IsStair(PrisonCourse.Chunks[s * n + 2 + c]));
                    Assert.AreEqual(c * RouteSurface.Length + 3f, PrisonCourse.CorridorZ(s * n + 2 + c, 3f, out int cs), 1e-4f); Assert.AreEqual(s, cs);
                }
                Assert.Less(PrisonCourse.CorridorZ(s * n + 1, 3f, out _), 0f, "the cell chunk is not corridor");
            }
            Assert.AreEqual(PrisonPhase.Roof, PrisonCourse.PhaseOf(PrisonCourse.RoofIndex, 0f, out _));
            Assert.AreEqual(PrisonPhase.Roof, PrisonCourse.PhaseOf(PrisonCourse.RoofIndex + 1, 0f, out _));
            Assert.AreEqual(PrisonCourse.RoofIndex + 2, PrisonCourse.Chunks.Length, "the roof and the exit close the branch");
            Assert.AreEqual(PrisonPhase.None, PrisonCourse.PhaseOf(-1, 0f, out _));
            Assert.IsFalse(RouteSurface.IsStair(PrisonCourse.Chunks[1]));
        }

        [Test] public void HideGetsLongerAndStairBeatFasterEachVisit()
        {
            Assert.AreEqual(2.5f, PrisonCourse.HideSecondsFor(1));
            Assert.AreEqual(3f, PrisonCourse.HideSecondsFor(2));
            Assert.AreEqual(3.5f, PrisonCourse.HideSecondsFor(3));
            Assert.AreEqual(3.5f, PrisonCourse.HideSecondsFor(5));
            Assert.AreEqual(1.5f, PrisonCourse.LeadSeconds, 1e-5f, "half a second of blackout, then a second of warning");
            Assert.AreEqual(PrisonCourse.BlackoutSeconds + PrisonCourse.WarnSeconds, PrisonCourse.LeadSeconds, 1e-5f);
            Assert.Greater(PrisonCourse.StairGapScale(1), PrisonCourse.StairGapScale(2));
            Assert.Greater(PrisonCourse.StairGapScale(2), PrisonCourse.StairGapScale(3));
            // At most .9 of the gap (owner 2026-12-04: .8 matched the owner's own slowest knee beat).
            Assert.AreEqual(.9f, PrisonCourse.StairGapScale(3), 1e-5f); Assert.AreEqual(.9f, PrisonCourse.StairGapScale(6), 1e-5f);
        }

        [Test] public void RunnerStopsAtTheDoorUntilTheLightHasPassed()
        {
            var course = new PrisonCourse(); course.Begin(1);
            Assert.AreEqual(PrisonCourse.DoorZ, course.Tick(Dt, Cell(0), 4f, false, 0f));
            Assert.AreEqual(PrisonCourse.ApproachSpeed, course.Speed);
            float seconds = 0; int started = 0; course.HoldStarted += _ => started++;
            while (seconds < 30f)
            {
                float limit = course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, true, 1f);
                if (course.Phase != PrisonPhase.Hold) { Assert.AreEqual(float.MaxValue, limit); break; }
                Assert.AreEqual(0f, course.Speed); Assert.AreEqual(PrisonCourse.DoorZ, limit);
                seconds += Dt;
            }
            Assert.AreEqual(1, started);
            Assert.AreEqual(PrisonCourse.LeadSeconds + PrisonCourse.HideSecondsFor(1), seconds, .11f);
            // The rest of the cell chunk is walked, the door does not stop the runner again.
            Assert.AreEqual(float.MaxValue, course.Tick(Dt, Cell(0), 13f, false, 0f));
            Assert.AreEqual(PrisonPhase.Flat, course.Phase);
        }

        [Test] public void DeepSquatOpensTheCellShallowDuckOnlyHides()
        {
            var course = new PrisonCourse(); course.Begin(1);
            int opened = 0, alarms = 0; course.CellOpened += _ => opened++; course.Alarm += _ => alarms++;
            Hold(course, 0, true, 1f);
            Assert.AreEqual(1, opened); Assert.IsTrue(course.Opened[0]); Assert.AreEqual(0, alarms);
            Hold(course, 1, true, .3f);
            Assert.AreEqual(1, opened, "a shallow duck hides but does not pick the lock"); Assert.AreEqual(0, alarms);
            Assert.IsFalse(course.Opened[1]);
            Assert.AreEqual(1, course.Rescued);
        }

        [Test] public void DeepSquatFillsBeforeTheLightHasPassed()
        {
            foreach (int visit in new[] { 1, 2, 3 })
            {
                var course = new PrisonCourse(); course.Begin(visit);
                float openedAt = -1, t = 0; course.CellOpened += _ => openedAt = t;
                course.Tick(Dt, Cell(0), 5f, false, 0f);
                for (; t < 20f && (course.Phase == PrisonPhase.Hold || t == 0); t += Dt) course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, true, 1f);
                Assert.Greater(openedAt, 0f, "visit " + visit);
                Assert.Less(openedAt, course.HideSeconds + PrisonCourse.LeadSeconds - .5f, "visit " + visit);
            }
        }

        [Test] public void DexterityOpensTheLockSooner()
        {
            float OpenedAt(float bonus)
            {
                var course = new PrisonCourse { LockBonus = bonus }; course.Begin(1);
                float openedAt = -1, t = 0; course.CellOpened += _ => openedAt = t;
                course.Tick(Dt, Cell(0), 5f, false, 0f);
                for (; t < 20f && openedAt < 0; t += Dt) course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, true, 1f);
                return openedAt;
            }
            float plain = OpenedAt(0f), skilled = OpenedAt(.3f);
            Assert.Greater(skilled, 0f); Assert.Less(skilled, plain * .8f, "Dexterity Lv3: 30% faster");
        }

        [Test] public void KeyboardFillsAtTheBaseRate()
        {
            var course = new PrisonCourse(); course.Begin(1);
            Hold(course, 0, true, -1f);
            Assert.IsTrue(course.Opened[0]);
        }

        [Test] public void StandingUnderTheLightRingsTheAlarmAndTheWardenChasesTheNextStairs()
        {
            var course = new PrisonCourse(); course.Begin(1);
            int alarmSet = -1; course.Alarm += s => alarmSet = s;
            course.Tick(Dt, Cell(0), 5f, false, 0f);
            // Crouched through the lead, then up while the light is on.
            for (float t = 0; t < PrisonCourse.LeadSeconds + .5f; t += Dt) course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, true, .3f);
            Assert.AreEqual(PrisonPhase.Hold, course.Phase);
            for (int i = 0; i < 20 && alarmSet < 0; i++) course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, false, 0f);
            Assert.AreEqual(0, alarmSet);
            Assert.AreEqual(1, course.Alarms); Assert.IsTrue(course.Spotted[0]); Assert.IsFalse(course.Opened[0]);
            Assert.AreEqual(0f, course.LockGauge, "the lock resets");
            Assert.AreEqual(PrisonPhase.Flat, course.Phase, "the runner walks on");
            Assert.AreEqual(1, course.ChasedSet);
            course.Tick(Dt, PrisonCourse.SetLength, 10f, false, 0f);
            Assert.IsTrue(course.WardenChasing);
            course.Tick(Dt, PrisonCourse.SetLength * 2, 10f, false, 0f);
            Assert.IsFalse(course.WardenChasing, "only the next stairs");
        }

        [Test] public void StandingBeforeTheLightArrivesIsSafe()
        {
            var course = new PrisonCourse(); course.Begin(1);
            int alarms = 0; course.Alarm += _ => alarms++;
            course.Tick(Dt, Cell(0), 5f, false, 0f);
            for (float t = 0; t < PrisonCourse.LeadSeconds - .1f; t += Dt) course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, false, 0f);
            Assert.AreEqual(0, alarms);
            // A single dropped frame under the light is no alarm either.
            for (float t = 0; t < .5f; t += Dt) course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, true, 1f);
            course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, false, 1f);
            course.Tick(Dt, Cell(0), PrisonCourse.DoorZ, true, 1f);
            Assert.AreEqual(0, alarms);
        }

        [Test] public void PerfectEscapeFreesOneMoreMonkeyOnTheRoof()
        {
            var course = new PrisonCourse(); course.Begin(1);
            int roof = 0; course.RoofRescue += () => roof++;
            for (int s = 0; s < PrisonCourse.Sets; s++) Hold(course, s, true, 1f);
            Assert.AreEqual(3, course.Rescued);
            course.Tick(Dt, PrisonCourse.RoofIndex, 1f, false, 0f); course.Tick(Dt, PrisonCourse.RoofIndex + 1, 1f, false, 0f);
            Assert.AreEqual(1, roof); Assert.AreEqual(4, course.Rescued);
        }

        [Test] public void AnAlarmCostsTheRoofBonus()
        {
            var course = new PrisonCourse(); course.Begin(1);
            int roof = 0; course.RoofRescue += () => roof++;
            Hold(course, 0, true, 1f);
            Hold(course, 1, true, 1f);
            // Third set: the cell opens, then the runner stands up under the light.
            course.Tick(Dt, Cell(2), 5f, false, 0f);
            while (!course.Opened[2]) course.Tick(Dt, Cell(2), PrisonCourse.DoorZ, true, 1f);
            for (int i = 0; i < 20 && course.Phase == PrisonPhase.Hold; i++) course.Tick(Dt, Cell(2), PrisonCourse.DoorZ, false, 0f);
            Assert.AreEqual(1, course.Alarms); Assert.AreEqual(3, course.Rescued);
            Assert.AreEqual(-1, course.ChasedSet, "no stairs after the last set");
            course.Tick(Dt, PrisonCourse.RoofIndex, 1f, false, 0f);
            Assert.AreEqual(0, roof); Assert.AreEqual(3, course.Rescued);
        }

        [Test] public void SpeedsFollowThePhase()
        {
            var course = new PrisonCourse(); course.Begin(1);
            course.Tick(Dt, 0, 5f, false, 0f); Assert.AreEqual(PrisonCourse.StairSpeed, course.Speed);
            course.Tick(Dt, 2, 5f, false, 0f); Assert.AreEqual(PrisonCourse.FlatSpeed, course.Speed);
            course.Tick(Dt, PrisonCourse.RoofIndex, 5f, false, 0f); Assert.IsNull(course.Speed);
            course.Tick(Dt, -1, 5f, false, 0f); Assert.IsNull(course.Speed); Assert.AreEqual(PrisonPhase.None, course.Phase);
        }

        // ---- In a run (RunSession + RoutePlan) ----
        private const float L = RouteSurface.Length;
        private static RunSession PrisonRun()
        {
            var plan = new RoutePlan(new RunConfig(), 3);
            int lane = -1;
            for (int l = -1; l <= 1; l++) if (plan.DestinationFor(CartFork.FirstChunk, l) == 0) lane = l;
            plan.UpdateChoice(CartFork.Decision + 1, lane);
            RouteSurface.UsePlan(plan);
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.IntroTimeline);
            run.Flow.Transition(GameFlowState.FirstPersonTakeover); run.Flow.Transition(GameFlowState.Running);
            run.Runner.SetStartZ(CartFork.DestinationChunk * L + .5f);
            return run;
        }
        private static float PrisonEnd => (CartFork.DestinationChunk + PrisonCourse.Chunks.Length) * L;
        // Plays the prison with the keyboard: knee steps on the stairs (unless skipped), S at the doors (unless standing).
        private static void Play(RunSession run, System.Func<RunSession, bool> step, System.Func<RunSession, bool> hide, System.Action<RunSession> each = null, float until = -1f, bool lasers = true)
        {
            for (int i = 0; i < 6000 && run.Runner.Z < (until > 0f ? until : PrisonEnd) && run.Flow.State == GameFlowState.Running; i++)
            {
                if (StairJudge.StepDue(run.Runner) && step(run)) run.Runner.Command(MotionCommand.KneeStep);
                if (run.Prison.Holding && hide(run)) run.Runner.Command(MotionCommand.Crouch);
                if (lasers) ClearLasers(run);
                run.Tick(Dt);
                each?.Invoke(run);
            }
        }

        // Jumps the ankle beams and ducks the chest beams of the laser corridor just before them.
        private static void ClearLasers(RunSession run)
        {
            int sequence = RouteSurface.SequenceAt(run.Runner.Z);
            float z = PrisonCourse.CorridorZ(PrisonCourse.BranchIndex(RouteSurface.ActivePlan, sequence), run.Runner.Z - sequence * L, out _);
            if (z < 0f) return;
            foreach (var beam in PrisonLasers.Layout(run.Prison.Visit))
            {
                float ahead = beam.Z - z;
                if (ahead <= 0f || ahead > 1.2f) continue;
                if (beam.Kind == LaserKind.Ankle && ahead < .8f) run.Runner.Command(MotionCommand.Jump);
                if (beam.Kind == LaserKind.Chest) run.Runner.Command(MotionCommand.Crouch);
            }
        }

        [Test] public void LaserLayoutsKeepTheGapAndFitTheCorridor()
        {
            for (int visit = 1; visit <= 3; visit++)
            {
                var beams = PrisonLasers.Layout(visit);
                Assert.AreEqual(visit + 2, beams.Length, "visit " + visit);
                for (int i = 0; i < beams.Length; i++)
                {
                    Assert.Greater(beams[i].Z, 0f); Assert.Less(beams[i].Z, PrisonLasers.Length);
                    if (i > 0) Assert.GreaterOrEqual(beams[i].Z - beams[i - 1].Z, PrisonLasers.MinGap);
                }
                bool sweep = System.Array.Exists(beams, b => b.Kind == LaserKind.Sweep);
                Assert.AreEqual(visit >= 2, sweep, "the side-to-side beam comes from visit 2");
            }
        }

        [Test] public void EachBeamIsClearedByItsOwnMove()
        {
            var ankle = new LaserBeam(10f, LaserKind.Ankle); var chest = new LaserBeam(10f, LaserKind.Chest); var sweep = new LaserBeam(10f, LaserKind.Sweep);
            Assert.IsTrue(PrisonLasers.Touches(ankle, false, true, 0f, 0f)); Assert.IsFalse(PrisonLasers.Touches(ankle, true, false, 0f, 0f));
            Assert.IsTrue(PrisonLasers.Touches(chest, true, false, 0f, 0f)); Assert.IsFalse(PrisonLasers.Touches(chest, false, true, 0f, 0f));
            // At time 0 the sweep stands on the centre lane: the centre is touched, a lane over is clear.
            Assert.IsTrue(PrisonLasers.Touches(sweep, true, true, 0f, 0f));
            Assert.IsFalse(PrisonLasers.Touches(sweep, false, false, 2.2f, 0f));
        }

        // A long run's late distance curve (12 m/s on foot, the game settings), the fork taking `kind`: the runner starts in
        // the cart before the fork and walks off it at full curve speed into the chosen map.
        private static RunSession LateRunInto(SectionKind kind)
        {
            var config = new RunConfig { SpeedCurve = true, ExtendedRoutes = true, RunSpeedMax = 12f };
            var plan = new RoutePlan(config, 3);
            int lane = 0;
            for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(CartFork.FirstChunk, l)) == kind) lane = l;
            plan.UpdateChoice(CartFork.Decision + 1, lane);
            RouteSurface.UsePlan(plan);
            var run = new RunSession(config);
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.IntroTimeline);
            run.Flow.Transition(GameFlowState.FirstPersonTakeover); run.Flow.Transition(GameFlowState.Running);
            run.Score.Advance(100000f);
            run.Runner.SetStartZ((CartFork.DestinationChunk - 2) * L + .5f);
            return run;
        }

        [Test] public void FirstStairsAfterALateFastRunClimbAtTheStairSpeed()
        {
            try
            {
                var run = LateRunInto(SectionKind.Prison);
                float firstStairs = CartFork.DestinationChunk * L, top = 0f, climbing = 0f, before = 0f;
                for (int i = 0; i < 2000 && run.Runner.Z < firstStairs + StairJudge.To && run.Flow.State == GameFlowState.Running; i++)
                {
                    if (StairJudge.StepDue(run.Runner)) run.Runner.Command(MotionCommand.KneeStep);
                    if (run.Runner.Z < firstStairs) before = System.Math.Max(before, run.CurrentSpeed);
                    bool onSteps = run.Runner.Z >= firstStairs + StairJudge.From;
                    run.Tick(Dt);
                    if (onSteps) { climbing += Dt; top = System.Math.Max(top, run.CurrentSpeed); }
                }
                Assert.AreEqual(GameFlowState.Running, run.Flow.State);
                Assert.Greater(before, 10f, "the run came in at the late curve speed");
                Assert.LessOrEqual(top, PrisonCourse.StairSpeed + .01f, "no carried speed on the first stairs");
                // 20 m of judged steps at 2.4 m/s: about 8 s, as on the first visit of a short run.
                Assert.Greater(climbing, 7.5f);
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void EnteringTheZooAfterALateFastRunStartsAtTheZooSpeed()
        {
            try
            {
                var run = LateRunInto(SectionKind.Zoo);
                float entry = CartFork.DestinationChunk * L, before = 0f, after = 0f;
                for (int i = 0; i < 2000 && run.Runner.Z < entry + 6f && run.Flow.State == GameFlowState.Running; i++)
                {
                    bool inside = run.Section.Kind == SectionKind.Zoo && !run.Runner.Riding;
                    if (!inside) before = System.Math.Max(before, run.CurrentSpeed);
                    else after = System.Math.Max(after, run.CurrentSpeed);
                    run.Tick(Dt);
                }
                Assert.Greater(before, 10f, "the run came in at the late curve speed");
                Assert.Greater(after, 0f);
                Assert.LessOrEqual(after, run.Config.BaseSpeed + .01f, "the zoo starts at its own base speed");
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void KeyboardEscapeOpensEveryCellAndTheRoof()
        {
            try
            {
                var run = PrisonRun();
                int holds = 0; float heldAt = -1; bool moved = false;
                run.Prison.HoldStarted += _ => { holds++; heldAt = run.Runner.Z; };
                Play(run, _ => true, _ => true, r => { if (r.Prison.Holding && heldAt > 0 && System.Math.Abs(r.Runner.Z - heldAt) > .01f) moved = true; });
                Assert.AreEqual(GameFlowState.Running, run.Flow.State);
                Assert.GreaterOrEqual(run.Runner.Z, PrisonEnd);
                Assert.AreEqual(3, holds, "one hold per set");
                Assert.IsFalse(moved, "the runner stands still at the door");
                Assert.AreEqual(4, run.Prison.Rescued, "three cells and the roof");
                Assert.AreEqual(0, run.Lunges);
                Assert.AreEqual(0, run.LaserTouches, "every beam cleared");
                // Roughly 3 x (10 s stairs + 4 s search + 9 s corridor) plus the roof.
                Assert.Greater(run.Elapsed, 60f); Assert.Less(run.Elapsed, 110f);
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void TheAlarmIsTheWardenLungingCloser()
        {
            try
            {
                var run = PrisonRun();
                float before = -1f;
                run.Prison.Alarm += _ => before = run.ChaseGap + ChaseTuning.AlarmLunge;
                Play(run, _ => true, r => r.Prison.Set != 0);
                Assert.AreEqual(1, run.Prison.Alarms); Assert.AreEqual(1, run.Lunges);
                Assert.Greater(before, 0f);
                Assert.AreEqual(GameFlowState.Running, run.Flow.State, "One lunge alone is no capture");
                Assert.AreEqual(2, run.Prison.Rescued, "the spotted cell stays shut, no roof");
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void MissingTheKneeBeatOnThePrisonStairsLetsTheWardenCatchUp()
        {
            try
            {
                var run = PrisonRun();
                bool stalled = false;
                Play(run, r => r.Prison.Set != 0, _ => true, r => stalled |= r.StairStalled && r.Prison.Phase == PrisonPhase.Stairs);
                Assert.IsTrue(stalled, "the climb stalls");
                Assert.AreEqual(GameFlowState.Caught, run.Flow.State);
                Assert.AreEqual(ChaserKind.Warden, run.CaughtBy);
                Assert.AreEqual(0, run.Prison.Set, "caught on the first stairs");
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void PrisonChunksHaveNoHazards()
        {
            var plan = new RoutePlan(new RunConfig(), 3);
            int lane = -1;
            for (int l = -1; l <= 1; l++) if (plan.DestinationFor(CartFork.FirstChunk, l) == 0) lane = l;
            plan.UpdateChoice(CartFork.Decision + 1, lane);
            for (int i = 0; i < PrisonCourse.Chunks.Length; i++)
            {
                Assert.AreEqual(i, PrisonCourse.BranchIndex(plan, CartFork.DestinationChunk + i));
                Assert.AreEqual(PrisonCourse.Chunks[i], plan.TypeAt(CartFork.DestinationChunk + i));
            }
            Assert.AreEqual(-1, PrisonCourse.BranchIndex(plan, CartFork.DestinationChunk - 1));
            Assert.AreEqual(-1, PrisonCourse.BranchIndex(plan, CartFork.DestinationChunk + PrisonCourse.Chunks.Length));
            Assert.AreEqual(CartFork.DestinationChunk + PrisonCourse.Chunks.Length, plan.LapChunks(0), "the prison lap is the mine start and the 17 prison chunks");
            var layout = new ObstacleLayout();
            var slots = new System.Collections.Generic.List<ObstacleSlot>();
            for (int i = 0; i < 6; i++) slots.Add(new ObstacleSlot(i < 3 ? ObstacleKind.Crate : ObstacleKind.Pipe, i % 3 - 1, i < 3 ? 7 : 19, true));
            layout.Plan(new System.Random(1), 4, 9, slots, new System.Collections.Generic.List<LanePlacement>(), new HazardOdds(1, 1, 1, 1), true, false);
            layout.ClearHazards();
            Assert.IsFalse(layout.Slots.Contains(true)); Assert.AreEqual(0, layout.Blockers.Count); Assert.AreEqual(0, layout.Bananas.Count); Assert.IsFalse(layout.Animal);
        }

        [Test] public void PrisonArtResolvesEveryPiece()
        {
            var art = Mongscape.Presentation.Map.PrisonArt.Load();
            Assert.IsNotNull(art, "Resources/" + Mongscape.Presentation.Map.PrisonArt.ResourcePath);
            Assert.IsNotNull(art.CellDoor); Assert.IsNotNull(art.Searchlight);
            Assert.IsNotNull(art.CellDoorMotion); Assert.IsNotNull(art.SearchlightMotion);
            Assert.IsNotNull(art.LockClick); Assert.IsNotNull(art.LockOpen); Assert.IsNotNull(art.MonkeyRescue);
        }

        [Test] public void TheChaseDistanceStandsStillThroughTheSearch()
        {
            try
            {
                var run = PrisonRun();
                float at = -1f; bool changed = false; int held = 0;
                Play(run, _ => true, _ => true, r =>
                {
                    if (!r.Prison.Holding) { at = -1f; return; }
                    if (at < 0f) at = r.ChaseGap; else changed |= System.Math.Abs(r.ChaseGap - at) > 1e-4f;
                    held++;
                });
                Assert.Greater(held, 3 * (int)(PrisonCourse.LeadSeconds / Dt), "three searches");
                Assert.IsFalse(changed, "the warden neither comes nor falls back while the lights are out");
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void SeenInTheSearchTheWardenComesFourMetres()
        {
            try
            {
                var run = PrisonRun();
                // The chase stands still through the search, so the gap a tick before the alarm is the gap before the lunge.
                float last = run.ChaseGap, drop = -1f;
                // Hidden through the blackout and the warning, then up while the light is on.
                Play(run, _ => true, r => r.Prison.HoldClock < r.Prison.Lead, r => { if (r.Prison.Alarms > 0 && drop < 0f) drop = last - r.ChaseGap; last = r.ChaseGap; },
                    (CartFork.DestinationChunk + PrisonCourse.CorridorIndex(0)) * L);
                Assert.AreEqual(1, run.Prison.Alarms);
                // The lunge, plus at most the chaser's own step over the alarm's tick (the search ends with it).
                Assert.GreaterOrEqual(drop, ChaseTuning.AlarmLunge - .05f); Assert.LessOrEqual(drop, ChaseTuning.AlarmLunge + .8f);
                Assert.AreEqual(GameFlowState.Running, run.Flow.State);
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void ATouchedBeamStaggersAndBringsTheWardenTwoMetres()
        {
            try
            {
                var run = PrisonRun();
                float gapBefore = 0f; int touchedSet = -1; var drops = new System.Collections.Generic.List<float>();
                run.LaserTouched += (set, beam) => { gapBefore = run.ChaseGap; touchedSet = set; };
                int seen = 0;
                Play(run, _ => true, _ => true, r => { if (r.LaserTouches > seen) { seen = r.LaserTouches; drops.Add(gapBefore - r.ChaseGap); } },
                    (CartFork.DestinationChunk + PrisonCourse.CorridorIndex(0) + PrisonCourse.CorridorChunks) * L, lasers: false);
                Assert.AreEqual(PrisonLasers.Layout(1).Length, run.LaserTouches, "every beam of the first corridor touched");
                Assert.AreEqual(0, touchedSet);
                Assert.AreEqual(run.LaserTouches, run.Staggers); Assert.AreEqual(run.LaserTouches, run.Lunges);
                // The lunge plus the chaser's own step over the tick of the touch.
                foreach (float d in drops) { Assert.GreaterOrEqual(d, PrisonLasers.HitLunge - .05f); Assert.LessOrEqual(d, PrisonLasers.HitLunge + .8f); }
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void NoBeamIsJudgedWhileStaggering()
        {
            try
            {
                var run = PrisonRun();
                float beam = (CartFork.DestinationChunk + PrisonCourse.CorridorIndex(0)) * L + PrisonLasers.Layout(1)[0].Z;
                Play(run, _ => true, _ => true, null, beam - .4f);
                Assert.AreEqual(0, run.LaserTouches);
                Assert.IsTrue(run.Stagger());
                for (int i = 0; i < 40 && run.Runner.Z < beam + 1f; i++) run.Tick(Dt);
                Assert.Greater(run.Runner.Z, beam, "the runner staggered across the beam");
                Assert.AreEqual(0, run.LaserTouches, "a stagger already running: the beam is not judged");
            }
            finally { RouteSurface.UsePlan(null); }
        }

        [Test] public void TheSweepAlwaysLeavesTwoLanesClear()
        {
            var sweep = new LaserBeam(10f, LaserKind.Sweep);
            for (float t = 0f; t < PrisonLasers.SweepPeriod; t += .02f)
            {
                int touched = 0;
                for (int lane = -1; lane <= 1; lane++) if (PrisonLasers.Touches(sweep, true, true, lane * new RunConfig().LaneSpacing, t)) touched++;
                Assert.LessOrEqual(touched, 1, "t " + t);
            }
            // Jumping or ducking does not clear it: only the side-step does.
            Assert.IsTrue(PrisonLasers.Touches(sweep, true, true, PrisonLasers.SweepX(.7f), .7f));
        }

        [Test] public void TutorialCorridorHasThreeBeamsAndATouchIsACountedMiss()
        {
            TutorialCourse.Script = new TutorialScript(TutorialChapter.Prison, PlayStyle.Keyboard);
            try
            {
                CollectionAssert.AreEqual(PrisonCourse.Chunks.Take(PrisonCourse.SetLength), TutorialCourse.PrisonLap.Skip(TutorialCourse.PrisonLead), "the tutorial is the first set after its run-up");
                RouteSurface.UsePlan(TutorialCourse.Plan(new RunConfig(), TutorialChapter.Prison));
                var run = new RunSession(new RunConfig()) { IsTutorial = true };
                run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.IntroTimeline);
                run.Flow.Transition(GameFlowState.FirstPersonTakeover); run.Flow.Transition(GameFlowState.Running);
                run.Runner.SetStartZ(TutorialCourse.RestartZ(TutorialStep.Laser));
                Assert.AreEqual(3, run.Prison.Lasers.Length);
                Assert.AreEqual(LaserKind.Ankle, run.Prison.Lasers[0].Kind); Assert.AreEqual(LaserKind.Chest, run.Prison.Lasers[1].Kind);
                Assert.AreEqual(LaserKind.Sweep, run.Prison.Lasers[2].Kind, "one sweep to step out of (review 1-8)");
                float end = TutorialCourse.PrisonCorridorChunk * L + PrisonLasers.Tutorial[1].Z + 1f;
                for (int i = 0; i < 600 && run.Runner.Z < end; i++) run.Tick(Dt);
                Assert.AreEqual(2, run.LaserTouches); Assert.AreEqual(2, run.TutorialMisses);
                Assert.AreEqual(0, run.Lunges, "the tutorial never brings the warden");
                Assert.AreEqual(GameFlowState.Running, run.Flow.State);
            }
            finally { TutorialCourse.Script = null; RouteSurface.UsePlan(null); }
        }

        [Test] public void BeginClearsTheVisit()
        {
            var course = new PrisonCourse(); course.Begin(1);
            Hold(course, 0, true, 1f);
            course.Begin(2);
            Assert.AreEqual(0, course.Rescued); Assert.IsFalse(course.Opened[0]); Assert.AreEqual(3f, course.HideSeconds);
            Assert.AreEqual(-1, course.ChasedSet);
        }
    }
}

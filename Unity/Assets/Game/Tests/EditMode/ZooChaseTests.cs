using System.Collections.Generic;
using System.IO;
using Mongscape.Domain;
using Mongscape.Infrastructure;
using NUnit.Framework;
using UnityEngine;

namespace Mongscape.Tests
{
    public sealed class ZooChaseTests
    {
        private static readonly string[] ChartNames = { "easy_a", "easy_b", "normal_a", "normal_b", "hard_a", "hard_b" };
        private static ZooBeatmap Chart(string name) =>
            ZooBeatmap.Parse(File.ReadAllText(Path.Combine(UnityEngine.Application.dataPath, "Game/Content/Audio/Music/Zoo/zoo_chase_v1." + name + ".beatmap.json")));
        // A fence at 40 m and a set of bars at 60 m.
        private static List<ZooObstacle> Two() => new List<ZooObstacle> { new ZooObstacle(40f, ZooNoteKind.Jump), new ZooObstacle(60f, ZooNoteKind.ArmsUp) };
        private static ZooChase Started(List<ZooObstacle> course = null) { var c = new ZooChase(); c.Start(course ?? Two(), 100f); return c; }
        // One 0.02 s frame at the zoo base speed, the lion at a closeness from the run's distance chase.
        private static void Step(ZooChase c, float closeness = 0f) => c.Tick(.02f, c.Distance + c.BaseSpeed * .02f, closeness);
        private static void Run(ZooChase c, float seconds, float closeness = 0f) { for (float t = 0; t < seconds - 1e-4f; t += .02f) Step(c, closeness); }
        private static void RunTo(ZooChase c, float distance, float closeness = 0f) { for (int i = 0; i < 100000 && c.Active && c.Distance < distance; i++) Step(c, closeness); }
        private static RoutePlan ZooPlan(RunConfig config)
        {
            var plan = new RoutePlan(config, 5);
            plan.SetBranchLayout(SectionKind.Zoo, lap => ZooChase.Branch());
            int lane = 0; for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(CartFork.FirstChunk, l)) == SectionKind.Zoo) lane = l;
            plan.UpdateChoice(CartFork.Decision + 1, lane);
            return plan;
        }

        [Test] public void AllSixChartsParseWithTheirTierAndNotes()
        {
            foreach (var name in ChartNames)
            {
                var map = Chart(name);
                Assert.AreEqual(160f, map.Bpm, .01f, name);
                Assert.AreEqual(name.StartsWith("easy") ? ZooTier.Easy : name.StartsWith("hard") ? ZooTier.Hard : ZooTier.Normal, map.Tier, name);
                Assert.AreEqual(name.StartsWith("easy") ? 25 : name.StartsWith("hard") ? 47 : 36, map.Notes.Count, name);
                foreach (var note in map.Notes)
                {
                    Assert.AreEqual(note.Beat * .375f, note.Time, .001f);
                    Assert.IsFalse(note.Time < 3f || note.Time >= map.BreakStart && note.Time < map.BreakEnd || note.Time >= 57f, name + " note in intro, break or exit");
                }
            }
        }
        [Test] public void VisitPicksTheTierAndAChartInsideIt()
        {
            var charts = new List<ZooBeatmap>(); foreach (var name in ChartNames) charts.Add(Chart(name));
            Assert.AreEqual(ZooTier.Easy, ZooBeatmap.TierForVisit(1)); Assert.AreEqual(ZooTier.Normal, ZooBeatmap.TierForVisit(2));
            Assert.AreEqual(ZooTier.Hard, ZooBeatmap.TierForVisit(3)); Assert.AreEqual(ZooTier.Hard, ZooBeatmap.TierForVisit(7));
            var seen = new HashSet<string>(); var random = new System.Random(4);
            for (int i = 0; i < 40; i++) { var pick = ZooBeatmap.Pick(charts, 2, random); Assert.AreEqual(ZooTier.Normal, pick.Tier); seen.Add(pick.Chart); }
            Assert.AreEqual(2, seen.Count, "Both normal charts come up");
            Assert.IsNull(ZooBeatmap.Pick(new List<ZooBeatmap>(), 1, random));
        }
        [Test] public void TheRoarLastsItsTimePlusAnyLead()
        {
            Assert.AreEqual(ZooChase.RoarSeconds, ZooChase.RoarLeadFor(0f), 1e-4f);
            Assert.AreEqual(2.1f, ZooChase.RoarLeadFor(.6f), 1e-4f);
        }
        [Test] public void TheLionBreaksOutRunsAndRoarsWhenClose()
        {
            var c = Started(new List<ZooObstacle>());
            Assert.AreEqual(LionAction.CageBreakout, c.ActionAt(.9f));
            Run(c, 2.1f); Assert.AreEqual(LionAction.Run, c.ActionAt(.9f));
            Run(c, 1.2f, .3f); Assert.AreEqual(LionAction.Run, c.ActionAt(.9f));
            Step(c, ZooChase.RoarAt + .01f); Assert.AreEqual(LionAction.Roar, c.ActionAt(.9f));
            Run(c, ZooChase.RoarSeconds + .1f, ZooChase.RoarAt + .01f); Assert.AreEqual(LionAction.Run, c.ActionAt(.9f), "One roar, then it runs on");
        }
        [Test] public void ThePracticeCourseHasBothKindsAndTheLionStaysBelowItsCap()
        {
            var course = ZooChase.Layout(ZooPractice.Length, 1, new System.Random(3), false);
            Assert.Greater(course.Count, 3);
            Assert.IsTrue(course.Exists(o => o.Kind == ZooNoteKind.Jump) && course.Exists(o => o.Kind == ZooNoteKind.ArmsUp), "Both kinds");
            Assert.AreEqual(5, ZooPractice.PassHits(8));
            var c = new ZooChase { Practice = true }; c.Start(course, 0f, ZooPractice.Length, false);
            Run(c, 40f, 1f);
            Assert.AreEqual(course.Count, c.Hits + c.Misses);
            Assert.AreEqual(ZooPractice.LionCap, c.Lion, 1e-4f);
        }
        [Test] public void NothingIsJudgedDuringTheCutAndTheShout()
        {
            var c = Started(); Assert.AreEqual(ZooPhase.Cut, c.Phase);
            Assert.AreEqual(-1, c.Input(ZooNoteKind.Jump));
            Run(c, 2.1f, .5f); Assert.AreEqual(ZooPhase.Shout, c.Phase); Assert.AreEqual(0f, c.Lion);
            Run(c, 1f, .5f); Assert.AreEqual(ZooPhase.Song, c.Phase);
            Assert.IsTrue(c.InGrace, "One second of grace after the cut (the run holds its chase)");
            Run(c, 1f, .5f); Assert.AreEqual(.5f, c.Lion, 1e-4f, "The lion follows the run's distance");
        }
        [Test] public void ObstaclesPassByDistanceGenerously()
        {
            var c = Started();
            RunTo(c, 40f - ZooChase.Ahead + .5f);
            Assert.AreEqual(-1, c.Input(ZooNoteKind.ArmsUp), "Wrong kind");
            Assert.AreEqual(0, c.Input(ZooNoteKind.Jump), "Several metres early still passes the fence"); Assert.AreEqual(1, c.Hits);
            RunTo(c, 70f);
            Assert.AreEqual(1, c.Misses, "The arms-up was never made");
        }
        [Test] public void TheBarsCountFromWhereTheirCueShows()
        {
            var c = Started();
            RunTo(c, 60f - ZooChase.ArmsUpAhead + .5f);
            Assert.AreEqual(-1, c.Input(ZooNoteKind.Jump), "Too far for a fence");
            Assert.AreEqual(1, c.Input(ZooNoteKind.ArmsUp), "Hands raised at the 만세 cue pass the bars");
        }
        [Test] public void ArmsRaisedEarlyAndHeldPassTheBars()
        {
            // Hands up 20 m before the bars and held: the pose input repeats the arms-up, so the bars pass once in reach.
            var c = Started(new List<ZooObstacle> { new ZooObstacle(60f, ZooNoteKind.ArmsUp) });
            var output = new PoseGameInput(); var source = new PoseCommandSource(output, () => 0, () => false); source.Reset(0);
            RunTo(c, 40f); Assert.AreEqual(ZooPhase.Song, c.Phase);
            var reading = new MotionReading { ArmsUp = true, ArmsUpEdge = true };
            double now = 0; int dropped = 0, hit = -1; float hitAhead = 0f;
            for (int i = 0; i < 1000 && c.Active && c.Distance < 62f && hit < 0; i++)
            {
                source.Feed(reading, now); reading.ArmsUpEdge = false;
                while (output.TryRead(out var command))
                {
                    if (command != MotionCommand.ArmsUp || hit >= 0) continue;
                    int judged = c.Input(ZooNoteKind.ArmsUp);
                    if (judged < 0) dropped++; else { hit = judged; hitAhead = 60f - c.Distance; }
                }
                Step(c); now += .02;
            }
            Assert.AreEqual(0, hit); Assert.AreEqual(1, c.Hits); Assert.AreEqual(0, c.Misses);
            Assert.Greater(dropped, 0, "The raise itself came before the bars were in reach");
            Assert.Greater(hitAhead, ZooChase.ArmsUpAhead - 2f, "The held raise counts as soon as the bars are in reach");
            // Hands down: no more arms-up.
            source.Feed(new MotionReading(), now + 1); Assert.IsFalse(output.TryRead(out _));
        }
        [Test] public void AMissedFenceIsAMissAndAPassChangesNothingElse()
        {
            var c = Started(); RunTo(c, 45f, .2f);
            Assert.AreEqual(1, c.Misses); Assert.AreEqual(.2f, c.Lion, 1e-4f, "The miss staggers the runner (ZooMapView); the lion follows the distance");
            RunTo(c, 59f, .2f); c.Input(ZooNoteKind.ArmsUp);
            Assert.AreEqual(1, c.Hits); Assert.AreEqual(.2f, c.Lion, 1e-4f);
        }
        [Test] public void TheGateStretchHasNoObstacles()
        {
            var c = Started(new List<ZooObstacle>()); Run(c, 4f);
            RunTo(c, c.GateStart + 1f); Assert.IsTrue(c.InGate, "The run's chaser sprints here (ChaseTuning.GatePace)");
            var course = ZooChase.Layout(ZooChase.CourseLength, 2, new System.Random(1));
            foreach (var o in course) Assert.IsFalse(o.Distance > c.GateStart - 1f && o.Distance < c.GateEnd + 1f, "No fence or bar in the gate stretch");
            foreach (var o in course) Assert.IsTrue(o.Distance >= ZooChase.StartClear && o.Distance <= ZooChase.CourseLength - ZooChase.EndClear);
        }
        // Owner 2026-12-04: the jumps are a falling tree, an elephant's trunk and a giraffe's neck, mixed evenly, all judged and
        // recorded as the one Jump.
        [Test] public void TheJumpsMixTheTreeTheTrunkAndTheNeckEvenly()
        {
            for (int visit = 1; visit <= 3; visit++)
                for (int seed = 0; seed < 200; seed++)
                {
                    var course = ZooChase.Layout(ZooChase.CourseLength, visit, new System.Random(seed));
                    var looks = new List<ZooJumpLook>();
                    foreach (var o in course) if (o.Kind == ZooNoteKind.Jump) looks.Add(o.Look);
                    Assert.Greater(looks.Count, 3, "visit " + visit + " seed " + seed);
                    for (int i = 1; i < looks.Count; i++) Assert.AreNotEqual(looks[i - 1], looks[i], "No look twice in a row, seed " + seed);
                    // Every round of three shows all three looks, so no look is ever more than one ahead of another.
                    for (int i = 0; i + 3 <= looks.Count; i += 3) CollectionAssert.AreEquivalent(new[] { ZooJumpLook.Tree, ZooJumpLook.Trunk, ZooJumpLook.Neck }, looks.GetRange(i, 3));
                    int[] count = new int[3]; foreach (var l in looks) count[(int)l]++;
                    Assert.LessOrEqual(Mathf.Max(count[0], Mathf.Max(count[1], count[2])) - Mathf.Min(count[0], Mathf.Min(count[1], count[2])), 1);
                }
        }
        [Test] public void EveryJumpLookIsJudgedAsTheSameJump()
        {
            foreach (ZooJumpLook look in System.Enum.GetValues(typeof(ZooJumpLook)))
            {
                var hit = Started(new List<ZooObstacle> { new ZooObstacle(40f, ZooNoteKind.Jump, look) }); Run(hit, 4f);
                RunTo(hit, 40f - ZooChase.Ahead + 1f);
                Assert.AreEqual(0, hit.Input(ZooNoteKind.Jump), look.ToString()); Assert.AreEqual(1, hit.Hits);
                var missed = Started(new List<ZooObstacle> { new ZooObstacle(40f, ZooNoteKind.Jump, look) }); Run(missed, 4f);
                Assert.AreEqual(-1, missed.Input(ZooNoteKind.ArmsUp));
                RunTo(missed, 40f + ZooChase.Behind + 1f); Assert.AreEqual(1, missed.Misses, look.ToString());
            }
        }
        [Test] public void TheLionStaysOutOfTheMirrorWhileFar()
        {
            var c = Started(new List<ZooObstacle>()); Run(c, 4f, .2f);
            Assert.IsFalse(c.MirrorVisible);
            Step(c, ZooChase.MirrorAt);
            Assert.IsTrue(c.MirrorVisible);
        }
        [Test] public void TheCourseEndEndsTheChase()
        {
            var c = Started(new List<ZooObstacle>()); RunTo(c, ZooChase.CourseLength + 1f);
            Assert.AreEqual(ZooPhase.Done, c.Phase); Assert.IsFalse(c.MirrorVisible);
        }
        [Test] public void TheZooBranchFitsTheCourseAndHasOneLaneWithoutStairs()
        {
            var config = new RunConfig { ExtendedRoutes = true };
            var plan = ZooPlan(config);
            int zooChunks = 0; for (int i = CartFork.DestinationChunk; i < plan.LapChunks(0); i++) if (plan.TypeAt(i) == 12) zooChunks++;
            Assert.GreaterOrEqual(zooChunks * RouteSurface.Length, ZooChase.CourseLength);
            Assert.AreEqual(3, plan.TypeAt(plan.LapChunks(0) - 1));
            for (int i = 0; i < plan.LapChunks(0); i++) Assert.IsFalse(RouteSurface.IsStair(plan.TypeAt(i)));
            RouteSurface.UsePlan(plan);
            try
            {
                var runner = new RunnerController(config);
                runner.SetStartZ((CartFork.DestinationChunk + 2) * RouteSurface.Length);
                Assert.IsTrue(runner.OneLane);
                runner.Command(MotionCommand.Left); runner.Command(MotionCommand.ArmsUp); runner.Command(MotionCommand.Jump);
                Assert.AreEqual(0, runner.Lane); Assert.AreEqual(1, runner.ArmsUpCommands); Assert.AreEqual(1, runner.JumpCommands);
            }
            finally { RouteSurface.UsePlan(null); }
        }
        [Test] public void TheLaneLockLiftsOnTheReturnChunkWhileTheZooSectionGoesOn()
        {
            var config = new RunConfig { ExtendedRoutes = true };
            var plan = ZooPlan(config);
            int last = plan.LapChunks(0) - 1, lastZoo = last - 1;
            Assert.AreEqual(3, plan.TypeAt(last)); Assert.AreEqual(12, plan.TypeAt(lastZoo));
            RouteSurface.UsePlan(plan);
            try
            {
                // The last zoo chunk still locks the lane.
                var runner = new RunnerController(config);
                runner.SetStartZ(lastZoo * RouteSurface.Length + 1f);
                Assert.IsTrue(runner.OneLane);
                runner.Command(MotionCommand.Right); Assert.AreEqual(0, runner.Lane);
                // Running on into the return chunk: the section is still the zoo branch, but the track has three lanes again.
                runner.Tick(.5f, 2 * RouteSurface.Length);
                Assert.AreEqual(last, RouteSurface.SequenceAt(runner.Z));
                var span = SectionSpan.At(plan, RouteSurface.SequenceAt(runner.Z));
                Assert.AreEqual(SectionKind.Zoo, span.Kind); Assert.IsTrue(span.Branch);
                Assert.IsFalse(runner.OneLane);
                runner.Command(MotionCommand.Right); Assert.AreEqual(1, runner.Lane);
                runner.Command(MotionCommand.Left); runner.Command(MotionCommand.Left); Assert.AreEqual(-1, runner.Lane);
            }
            finally { RouteSurface.UsePlan(null); }
        }
        [Test] public void TheZooSpeedIsTheBaseSpeedTimesTheRunningPace()
        {
            var config = new RunConfig { ExtendedRoutes = true };
            RouteSurface.UsePlan(ZooPlan(config));
            try
            {
                var run = new RunSession(config);
                run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.IntroTimeline);
                run.Flow.Transition(GameFlowState.FirstPersonTakeover); run.Flow.Transition(GameFlowState.Running);
                run.Runner.SetStartZ(CartFork.DestinationChunk * RouteSurface.Length + 1); run.Tick(.01f);
                Assert.AreEqual(SectionKind.Zoo, run.Section.Kind);
                run.SectionSpeed = 9f; run.CadenceScale = .7f;
                for (int i = 0; i < 200; i++) run.Tick(.02f);
                Assert.AreEqual(9f * .7f, run.CurrentSpeed, .05f);
                run.CadenceScale = 1.3f;
                for (int i = 0; i < 200; i++) run.Tick(.02f);
                Assert.AreEqual(9f * 1.3f, run.CurrentSpeed, .05f);
            }
            finally { RouteSurface.UsePlan(null); }
        }
        [Test] public void FootSpeedNeverPassesTheCap()
        {
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.IntroTimeline);
            run.Flow.Transition(GameFlowState.FirstPersonTakeover); run.Flow.Transition(GameFlowState.Running);
            run.Score.Advance(5000f); run.CadenceScale = CadencePace.Sprint;
            for (int i = 0; i < 300; i++) run.Tick(.02f);
            Assert.LessOrEqual(run.CurrentSpeed, RunSession.MaxFootSpeed + .01f);
        }
        [Test] public void FAndJInTurnCountStepsButOneKeyRepeatedDoesNot()
        {
            var keys = new KeyStepCadence();
            double t = 0;
            for (int i = 0; i < 6; i++) { Assert.IsTrue(keys.Press(i % 2, t)); t += .4; }
            Assert.AreEqual(6 * 60f / KeyStepCadence.Window, keys.StepsPerMinute(t - .4), .01f);
            var same = new KeyStepCadence(); Assert.IsTrue(same.Press(0, 0)); Assert.IsFalse(same.Press(0, .2)); Assert.IsFalse(same.Press(0, .4));
            // The running lesson counts the steps (F and J in turn only).
            Assert.AreEqual(6, keys.Count); Assert.AreEqual(1, same.Count);
            Assert.AreEqual(20f, same.StepsPerMinute(.5), .01f);
            Assert.AreEqual(0f, keys.StepsPerMinute(t + 10), "Old steps drop out");
            // Steady F J at 2 steps a second is a run (about 120 a minute): the same pace as running in place.
            var run = new KeyStepCadence(); double r = 0; for (int i = 0; i < 30; i++) { run.Press(i % 2, r); r += .5; }
            float share = CadencePace.Factor(run.StepsPerMinute(r - .5), new MotionTuning()); Assert.GreaterOrEqual(share, CadencePace.Run - .01f); Assert.Less(share, CadencePace.Sprint);
        }
    }
}

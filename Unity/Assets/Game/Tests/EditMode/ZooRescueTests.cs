using System;
using System.Collections.Generic;
using Mongscape.Application;
using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // Monkey cages by the zoo fence (team 2026-12-01): reach toward the cage's side to open it, like the mine wall monkeys.
    public sealed class ZooRescueTests
    {
        private static ZooChase Started(IList<ZooCage> cages)
        {
            var c = new ZooChase(); c.Start(new List<ZooObstacle>(), 100f, ZooChase.CourseLength, true, cages);
            return c;
        }
        // Runs at the base speed to a distance, reaching toward a side wherever reachAt says so.
        private static void RunTo(ZooChase c, float distance, Func<float, bool> reachAt = null, int side = 1)
        {
            int reaching = 0;
            c.Rescue.Reaching = s => reaching != 0 && s == reaching;
            for (int i = 0; i < 100000 && c.Active && c.Distance < distance; i++)
            {
                reaching = reachAt != null && reachAt(c.Distance) ? side : 0;
                c.Tick(.02f, c.Distance + c.BaseSpeed * .02f, 0f, c.BaseSpeed);
            }
        }

        [Test] public void EachVisitHasTwoOrThreeCagesOutsideTheEntryTheGateAndTheExit()
        {
            float length = ZooChase.CourseLength, gateStart = ZooChase.GateStartOf(length), gateEnd = ZooChase.GateEndOf(length);
            for (int seed = 0; seed < 200; seed++)
            {
                var cages = ZooRescuePlan.Layout(length, new Random(seed));
                Assert.That(cages.Count, Is.InRange(ZooRescuePlan.MinCages, ZooRescuePlan.MaxCages), "seed " + seed);
                for (int i = 0; i < cages.Count; i++)
                {
                    var cage = cages[i];
                    Assert.GreaterOrEqual(cage.Distance, ZooChase.StartClear + 10f, "Not in the entry");
                    Assert.LessOrEqual(cage.Distance, length - ZooChase.EndClear, "Not in the exit");
                    Assert.IsFalse(cage.Distance >= gateStart - 8f && cage.Distance <= gateEnd + 8f, "Not in the iron gate stretch");
                    Assert.IsTrue(cage.Side == -1 || cage.Side == 1);
                    if (i > 0) Assert.GreaterOrEqual(cage.Distance - cages[i - 1].Distance, ZooRescuePlan.MinSpacing);
                }
            }
        }
        [Test] public void FencesAndBarsKeepEightMetresFromEveryCage()
        {
            for (int visit = 1; visit <= 4; visit++)
                for (int seed = 0; seed < 100; seed++)
                {
                    var random = new Random(seed);
                    var cages = ZooRescuePlan.Layout(ZooChase.CourseLength, random);
                    var course = ZooChase.Layout(ZooChase.CourseLength, visit, random, true, cages);
                    Assert.Greater(course.Count, 8, "The course still has its fences and bars");
                    foreach (var o in course)
                        foreach (var cage in cages)
                            Assert.GreaterOrEqual(Math.Abs(o.Distance - cage.Distance), 8f, "visit " + visit + " seed " + seed);
                }
        }
        [Test] public void ReachingTowardTheCageInTheLastSecondOpensIt()
        {
            var c = Started(new[] { new ZooCage(80f, 1) });
            int opened = -1; c.Rescue.Judged += (i, rescued) => { if (rescued) opened = i; };
            RunTo(c, 90f, d => d >= 80f - ZooRescueJudge.WindowAhead(c.BaseSpeed) + 1f, 1);
            Assert.AreEqual(0, opened); Assert.IsTrue(c.Rescue.WasRescued(0)); Assert.AreEqual(1, c.Rescue.Rescued);
        }
        [Test] public void TheOtherArmOrAnEarlyReachDoesNotOpenIt()
        {
            var wrong = Started(new[] { new ZooCage(80f, 1) });
            RunTo(wrong, 90f, d => d >= 75f, -1);
            Assert.IsFalse(wrong.Rescue.WasRescued(0), "The arm toward the other fence");
            var early = Started(new[] { new ZooCage(80f, -1) });
            RunTo(early, 90f, d => d >= 60f && d < 80f - ZooRescueJudge.WindowAhead(early.BaseSpeed) - 4f, -1);
            Assert.IsFalse(early.Rescue.WasRescued(0), "Lowered again before the last second");
            Assert.IsTrue(early.Rescue.IsJudged(0));
        }
        [Test] public void AMissedCageHasNoPenalty()
        {
            var c = Started(new[] { new ZooCage(80f, 1) });
            RunTo(c, 90f);
            Assert.AreEqual(1, c.Rescue.Missed); Assert.AreEqual(0, c.Misses, "Not a missed obstacle (no stagger)"); Assert.AreEqual(0f, c.Lion);
        }
        [Test] public void TheCallItemOpensTheCageWithoutReaching()
        {
            var c = Started(new[] { new ZooCage(80f, -1) }); c.Rescue.CallActive = () => true;
            RunTo(c, 90f);
            Assert.IsTrue(c.Rescue.WasRescued(0));
        }
        [Test] public void AZooCageMonkeyGoesHomeWithTheRun()
        {
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            Assert.IsTrue(run.Rescue(RescueSource.ZooCage));
            Assert.AreEqual(1, run.Troop.FromSource(RescueSource.ZooCage)); Assert.AreEqual(1, run.MonkeysEarned, "Shown on the result screen");
            Assert.AreEqual(1, AccountRun.Create(run, PlayStyle.Keyboard, run.MonkeysEarned).coins, "Uploaded with the run as its monkeys");
        }

        // Distance chase: reaching never changes the runner's speed by itself; feet slowing while the arm is out let the lion
        // come closer (left as it is: the choice to rescue or not).
        [Test] public void ReachingKeepsTheSpeedButSlowFeetLetTheLionCome()
        {
            var config = new RunConfig { ExtendedRoutes = true };
            var plan = new RoutePlan(config, 5);
            plan.SetBranchLayout(SectionKind.Zoo, lap => ZooChase.Branch());
            int lane = 0; for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(CartFork.FirstChunk, l)) == SectionKind.Zoo) lane = l;
            plan.UpdateChoice(CartFork.Decision + 1, lane);
            RouteSurface.UsePlan(plan);
            try
            {
                RunSession Play(bool reach, float pace)
                {
                    var run = new RunSession(config);
                    run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.IntroTimeline);
                    run.Flow.Transition(GameFlowState.FirstPersonTakeover); run.Flow.Transition(GameFlowState.Running);
                    run.Runner.SetStartZ(CartFork.DestinationChunk * RouteSurface.Length + 1); run.Tick(.01f);
                    for (int i = 0; i < 150; i++)
                    {
                        run.SectionSpeed = 9f; run.CadenceScale = i < 50 ? 1f : pace;
                        if (reach && i >= 50) run.Command(MotionCommand.ReachRight);
                        run.Tick(.02f);
                    }
                    return run;
                }
                var plain = Play(false, 1f); var reaching = Play(true, 1f); var slow = Play(true, .7f);
                Assert.AreEqual(SectionKind.Zoo, plain.Section.Kind);
                Assert.IsTrue(reaching.MineRescue.Reaching(1));
                Assert.AreEqual(plain.CurrentSpeed, reaching.CurrentSpeed, 1e-4, "A reach does not slow the runner");
                Assert.AreEqual(plain.Runner.Z, reaching.Runner.Z, 1e-3);
                Assert.AreEqual(plain.ChaseGap, reaching.ChaseGap, 1e-3);
                Assert.Less(slow.CurrentSpeed, reaching.CurrentSpeed);
                Assert.Less(slow.ChaseGap, reaching.ChaseGap, "Feet slowing while reaching let the lion come");
            }
            finally { RouteSurface.UsePlan(null); }
        }
        [Test] public void TheTutorialCageIsClearOfItsFencesAndBars()
        {
            foreach (var cage in TutorialCourse.ZooCages)
            {
                Assert.Less(cage.Distance, ZooPractice.Length - 20f);
                foreach (var o in TutorialCourse.ZooObstacles) Assert.GreaterOrEqual(Math.Abs(o.Distance - cage.Distance), ZooRescuePlan.ObstacleClear);
            }
        }
    }
}

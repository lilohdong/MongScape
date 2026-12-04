using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // Exhibition 2026-12-03: a rail chosen at the fork goes at once. A lean held CartFork.HoldSeconds inside the window locks the
    // rail and the cart rushes to the split; upright, the default rail still locks at Decision at the usual speed.
    public sealed class ForkRushTests
    {
        private static RunSession Running(RoutePlan plan)
        {
            RouteSurface.UsePlan(plan);
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            return run;
        }
        // Ticks like the game: the run, then the map's own lock at Decision (ChunkSpawner.Tick).
        private static float RideTo(RunSession run, float z, float maxSeconds = 30f, System.Action<RunSession> each = null)
        {
            float t = 0;
            while (run.Runner.Z < z && t < maxSeconds)
            {
                run.Tick(.02f); t += .02f;
                RouteSurface.ActivePlan.UpdateChoice(run.Runner.Z, run.Runner.Lane);
                each?.Invoke(run);
            }
            return t;
        }

        [TearDown] public void NoPlan() => RouteSurface.UsePlan(null);

        [Test] public void TheRushRisesAfterTheLockAndIsBackToOneAtTheSplit()
        {
            Assert.AreEqual(1f, CartFork.Rush(100, 100), 1e-4f);
            Assert.AreEqual(1f, CartFork.Rush(99, 100), 1e-4f, "not before the lock");
            Assert.AreEqual(CartFork.RushPeak, CartFork.Rush(122, 100), .01f);
            Assert.AreEqual(1f, CartFork.Rush(CartFork.SplitEnd - .001f, 100), .01f);
            Assert.AreEqual(1f, CartFork.Rush(CartFork.SplitEnd + 2, 100), 1e-4f);
            Assert.AreEqual(1f, CartFork.Rush(110, -1), 1e-4f, "no early lock");
            float last = CartFork.Rush(100, 100);
            for (float d = 100.25f; d < CartFork.SplitEnd; d += .25f)
            {
                float now = CartFork.Rush(d, 100);
                Assert.Less(Mathf(now - last), .12f, "smooth at " + d); last = now;
            }
        }
        private static float Mathf(float v) => System.Math.Abs(v);

        [Test] public void AHeldLeanLocksAtOnceAndTheCartRushesToTheSplit()
        {
            var plan = new RoutePlan(new RunConfig(), 3); var run = Running(plan);
            var upright = new RoutePlan(new RunConfig(), 3); var calm = Running(upright);
            calm.Runner.SetStartZ(CartFork.Start + 4); float plain = RideTo(calm, CartFork.SplitEnd);
            Assert.AreEqual(0, upright.ChoiceAt(5), "upright: the default (middle) rail");
            Assert.IsFalse(upright.LockedEarly(5));

            RouteSurface.UsePlan(plan);
            run.Runner.SetStartZ(CartFork.Start + 4); run.Tick(.02f);
            Assert.IsTrue(plan.ChoiceOpen(run.Runner.Z));
            run.Runner.Command(MotionCommand.Left);
            int laneAfter = 99; float lockedAt = -1, top = 0, startGap = run.ChaseGap, startDistance = run.Score.Distance, startZ = run.Runner.Z;
            float t = .02f + RideTo(run, CartFork.SplitEnd, 30, r =>
            {
                if (lockedAt < 0 && plan.ForkLocked(r.Runner.Z)) { lockedAt = plan.LapDistance(r.Runner.Z); r.Runner.Command(MotionCommand.Right); laneAfter = r.Runner.Lane; }
                top = System.Math.Max(top, r.ForkRush);
            });
            Assert.Greater(lockedAt, 0, "locked");
            Assert.Less(lockedAt, CartFork.Start + 4 + 5f, "locked within the hold, long before Decision");
            Assert.AreEqual(-1, plan.ChoiceAt(5), "the leaned rail");
            Assert.AreEqual(-1, laneAfter, "a lean the other way after the lock changes nothing");
            Assert.IsTrue(plan.LockedEarly(5));
            Assert.Greater(top, 2f, "rushes at about RushPeak");
            Assert.Less(t, plain * .65f, "reaches the split much sooner: " + t + " s against " + plain + " s");
            Assert.AreEqual(run.Runner.Z - startZ, run.Score.Distance - startDistance, .001f, "the distance is the metres ridden");
            Assert.AreEqual(startGap, run.ChaseGap, 1e-4f, "the chase holds on the cart");
            Assert.AreEqual(1f, run.ForkRush, 1e-4f, "back to the walking pace off the cart");
        }

        [Test] public void AShortLeanBackToUprightDoesNotLock()
        {
            var plan = new RoutePlan(new RunConfig(), 3); var run = Running(plan);
            run.Runner.SetStartZ(CartFork.Start + 2); run.Tick(.02f);
            run.Runner.Command(MotionCommand.Right);
            for (int i = 0; i < 6; i++) run.Tick(.02f);
            run.Runner.Command(MotionCommand.Center);
            RideTo(run, CartFork.Decision - .5f);
            Assert.IsFalse(plan.ForkLocked(run.Runner.Z), "a lean under HoldSeconds is still a preview");
            RideTo(run, CartFork.Decision + 1);
            Assert.IsTrue(plan.ForkLocked(run.Runner.Z)); Assert.AreEqual(0, plan.ChoiceAt(5)); Assert.IsFalse(plan.LockedEarly(5));
            Assert.AreEqual(1f, run.ForkRush, 1e-4f, "the default rail goes at the usual speed");
        }

        [Test] public void TheClosedRailNeverLocksEarly()
        {
            var plan = new RoutePlan(new RunConfig(), 2);
            plan.UpdateChoice(plan.LapStart(0) * RouteSurface.Length + CartFork.Decision + .5f, 1);
            int fork = plan.LapStart(1) + CartFork.FirstChunk; int blocked = plan.BlockedLane(fork);
            Assert.AreNotEqual(RoutePlan.NoBlockedLane, blocked);
            float z = plan.LapStart(1) * RouteSurface.Length + CartFork.Start + 5;
            if (blocked != 0) Assert.IsFalse(plan.ChooseEarly(z, blocked));
            Assert.IsFalse(plan.ChooseEarly(z, 0), "upright waits for Decision");
            Assert.IsFalse(plan.ForkLocked(z));
            int open = blocked == -1 ? 1 : -1;
            Assert.IsTrue(plan.ChooseEarly(z, open)); Assert.AreEqual(open, plan.ChoiceAt(fork));
            Assert.IsFalse(plan.ChooseEarly(z + 1, -open), "locked once");
        }

        [Test] public void TheCartFollowsTheChosenRailWithoutAJumpAtTheLock()
        {
            var plan = new RoutePlan(new RunConfig(), 3); var run = Running(plan);
            run.Runner.SetStartZ(CartFork.Start + 4); run.Tick(.02f);
            run.Runner.Command(MotionCommand.Right);
            float last = float.NaN;
            RideTo(run, CartFork.SplitEnd - .5f, 30, r =>
            {
                RouteSurface.Sample(r.Runner.Z, out float x, out _);
                float world = x + r.Runner.WorldLaneOffset;
                if (!float.IsNaN(last)) Assert.Less(Mathf(world - last), .25f, "no sideways jump at " + r.Runner.Z);
                last = world;
            });
            Assert.IsTrue(plan.LockedEarly(5));
            RouteSurface.Sample(run.Runner.Z, out float end, out _);
            Assert.AreEqual(CartFork.Offset(plan.LapDistance(run.Runner.Z), 1), end, .05f, "on the right rail");
        }
    }
}

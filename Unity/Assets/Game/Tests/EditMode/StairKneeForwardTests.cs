using System;
using System.Collections.Generic;
using System.Linq;
using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // The stairs' forward knee (owner 2026-12-04, expo): a knee lifted straight ahead, fast and bouncing like a run, seen
    // by a webcam above the hips hardly rises on screen; BlazePose's depth reads it (MotionTuning.StairKneeForward). Built
    // on the synthetic stair set (SyntheticStairKnees.cs), so these show the rule on scripted geometry, not real people.
    public sealed class StairKneeForwardTests
    {
        private static MotionTuning Tuning(Judging judging, bool forward = true)
        {
            var tuning = new MotionTuning().ForJudging(judging);
            if (!forward) tuning.StairKneeForward = 0;
            return tuning;
        }

        // Knee step times on the stairs (they are on from run.StairsFrom, the calibration before that is flat).
        private static List<double> KneeSteps(SyntheticPoseMatrix.StairRun run, MotionTuning tuning, bool stairs = true)
        {
            var classifier = new MotionClassifier(tuning); classifier.SetStyle(PlayStyle.FullBody);
            var smoother = new LandmarkSmoother(); var frame = new PoseFrame(); var steps = new List<double>(); bool on = false;
            foreach (var source in run.Recording.Frames)
            {
                frame.CopyFrom(source);
                bool want = stairs && frame.Time >= run.StairsFrom; if (want != on) { classifier.SetStairs(want); on = want; }
                if (frame.HasPose) smoother.Apply(frame, tuning);
                if (classifier.Update(frame).KneeStep && frame.Time >= run.StairsFrom) steps.Add(frame.Time);
            }
            return steps;
        }

        private static SyntheticPoseMatrix.StairRun Lifts(float camera, float angle, int seed = 1) => SyntheticPoseMatrix.BuildStair(new SyntheticPoseMatrix.StairCase
        {
            Move = SyntheticPoseMatrix.StairMove.KneeLift, Style = SyntheticPoseMatrix.LiftStyle.Forward, Beat = SyntheticPoseMatrix.StairBeat.Bouncy,
            CamHeight = camera, Angle = angle, Seed = seed,
        });

        // Lifts with a knee step in them, and the longest wait between steps over the lifting.
        private static (int read, double gap) Read(SyntheticPoseMatrix.StairRun run, List<double> steps)
        {
            int read = run.Lifts.Count(l => steps.Any(s => s >= l.Start && s <= l.End + .1));
            double gap = 0, prev = run.Lifts[0].Start;
            foreach (var s in steps) { gap = Math.Max(gap, s - prev); prev = s; }
            return (read, Math.Max(gap, run.Lifts[run.Lifts.Count - 1].End - prev));
        }

        [TestCase(1.2f, 30f, Judging.Normal), TestCase(1.2f, 45f, Judging.Normal), TestCase(1.5f, 30f, Judging.Normal), TestCase(1.5f, 45f, Judging.Normal)]
        [TestCase(1.2f, 30f, Judging.Easy), TestCase(1.2f, 45f, Judging.Easy), TestCase(1.5f, 30f, Judging.Easy), TestCase(1.5f, 45f, Judging.Easy)]
        public void BouncyKneesLiftedStraightAheadClimbTheStairsFromAHighWebcam(float camera, float angle, Judging judging)
        {
            // Three people (the set's own landmark and depth noise differs for each), 150 lifts a minute: at least 4 lifts
            // in 5 are steps. The on-screen rise alone (before 2026-12-04) read fewer: under half in the normal judging
            // (easy's feet in turn already caught some).
            for (int seed = 1; seed <= 3; seed++)
            {
                var run = Lifts(camera, angle, seed);
                var (read, _) = Read(run, KneeSteps(run, Tuning(judging)));
                var (before, _) = Read(run, KneeSteps(run, Tuning(judging, forward: false)));
                Assert.GreaterOrEqual(read, run.Lifts.Count * .8, "lifts read, seed " + seed);
                Assert.Less(before, read, "read without the depth, seed " + seed);
                if (judging == Judging.Normal) Assert.Less(before, run.Lifts.Count / 2, "read without the depth, seed " + seed);
            }
        }

        [TestCase(SyntheticPoseMatrix.StairMove.Stand, 1.2f), TestCase(SyntheticPoseMatrix.StairMove.Stand, 1.5f)]
        [TestCase(SyntheticPoseMatrix.StairMove.Crouch, 1.2f), TestCase(SyntheticPoseMatrix.StairMove.Crouch, 1.5f)]
        [TestCase(SyntheticPoseMatrix.StairMove.WalkInPlace, 1.2f), TestCase(SyntheticPoseMatrix.StairMove.WalkInPlace, 1.5f)]
        [TestCase(SyntheticPoseMatrix.StairMove.Twist, 1.2f), TestCase(SyntheticPoseMatrix.StairMove.KneeBend, 1.5f)]
        public void StandingSquattingWalkingAndTurningGetNoMoreStepsFromTheDepth(SyntheticPoseMatrix.StairMove move, float camera)
        {
            // Six people each; the depth adds no step to what the on-screen rise reads (squatting brings both knees forward,
            // walking in place kicks the heel back, turning moves a knee with its own hip). Easy may read fewer: a foot that
            // only looks higher because the other came forward is no longer a step.
            for (int seed = 1; seed <= 6; seed++)
            {
                var run = SyntheticPoseMatrix.BuildStair(new SyntheticPoseMatrix.StairCase { Move = move, CamHeight = camera, Seed = seed });
                foreach (var judging in new[] { Judging.Normal, Judging.Easy })
                    Assert.LessOrEqual(KneeSteps(run, Tuning(judging)).Count, KneeSteps(run, Tuning(judging, forward: false)).Count, move + " seed " + seed + " " + judging);
            }
        }

        [TestCase(SyntheticPoseMatrix.StairMove.Stand, 1.2f), TestCase(SyntheticPoseMatrix.StairMove.Stand, 1.5f)]
        [TestCase(SyntheticPoseMatrix.StairMove.Crouch, 1.5f)]
        public void StandingStillAndSquattingClimbNoStair(SyntheticPoseMatrix.StairMove move, float camera)
        {
            // A calm recording (the set's landmark noise drops a knee now and then; this seed has none of those on the stairs).
            var run = SyntheticPoseMatrix.BuildStair(new SyntheticPoseMatrix.StairCase { Move = move, CamHeight = camera, Seed = 3 });
            CollectionAssert.IsEmpty(KneeSteps(run, Tuning(Judging.Normal)));
        }

        [Test]
        public void OffTheStairsTheDepthReadsNothing()
        {
            // The flat judging is unchanged: the same forward lifts with the stairs off step exactly as without the depth.
            var run = Lifts(1.5f, 45f);
            foreach (var judging in new[] { Judging.Normal, Judging.Easy })
                CollectionAssert.AreEqual(KneeSteps(run, Tuning(judging, forward: false), stairs: false), KneeSteps(run, Tuning(judging), stairs: false));
        }

        [Test]
        public void RecordingsWithoutDepthReadAsBefore()
        {
            // Old recordings and estimators that leave z at 0: the forward knee never fires.
            var run = Lifts(1.5f, 45f);
            foreach (var frame in run.Recording.Frames) for (int i = 0; i < PoseFrame.Count; i++) { var p = frame.Points[i]; p.Z = 0; frame.Points[i] = p; }
            CollectionAssert.AreEqual(KneeSteps(run, Tuning(Judging.Normal, forward: false)), KneeSteps(run, Tuning(Judging.Normal)));
        }
    }
}

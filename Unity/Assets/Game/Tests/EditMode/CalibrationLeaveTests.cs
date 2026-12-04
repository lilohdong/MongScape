using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // Leaving the calibration screen without the keyboard (owner 2026-12-04): the X held a second, and after StuckSeconds a
    // line that says what keeps the frame from finishing.
    public sealed class CalibrationLeaveTests
    {
        // A standing body facing the camera (CalibrationGateTests' stick body); crossed: the wrists swapped in front of the chest.
        static PoseFrame Body(bool crossed = false, float dy = 0)
        {
            var f = new PoseFrame { HasPose = true, Aspect = 4f / 3f };
            void P(int i, float x, float y)
            {
                float Y = y + dy; bool inside = x >= 0 && x <= 1 && Y >= 0 && Y <= 1;
                f.Points[i] = new PoseLandmark { X = x, Y = Y, Visibility = inside ? .95f : .1f };
            }
            P(0, .5f, .2f); P(11, .435f, .31f); P(12, .565f, .31f); P(13, .41f, .45f); P(14, .59f, .45f); P(15, .4f, .58f); P(16, .6f, .58f);
            P(23, .46f, .58f); P(24, .54f, .58f); P(25, .455f, .75f); P(26, .545f, .75f); P(27, .45f, .91f); P(28, .55f, .91f);
            if (crossed) { P(13, .42f, .42f); P(14, .58f, .42f); P(15, .54f, .4f); P(16, .46f, .4f); }
            return f;
        }

        [Test] public void TheXHeldASecondLeavesAndAShortOneDoesNot()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, false);
            Assert.IsTrue(CalibrationGate.Crossed(Body(true)));
            Assert.IsFalse(CalibrationGate.Crossed(Body()), "the arms down are no X");
            double t = 0;
            for (; t < .6; t += 1 / 30.0) gate.Update(Body(true), 0, false, t);
            Assert.IsFalse(gate.Left, "0.6 s is not enough");
            Assert.Greater(gate.CrossProgress, .5f);
            gate.Update(Body(), 0, false, t); t += 1 / 30.0;
            Assert.AreEqual(0, gate.CrossProgress, "uncrossing starts the hold again");
            double crossedAt = t;
            while (!gate.Left && t < crossedAt + 2) { gate.Update(Body(true), 0, false, t); t += 1 / 30.0; }
            Assert.IsTrue(gate.Left);
            Assert.AreEqual(CalibrationGate.CrossSeconds, t - crossedAt, .1, "after the pause gesture's one second");
            gate.ClearLeave();
            Assert.IsFalse(gate.Left);
        }

        [Test] public void AfterTwentySecondsItSaysWhatIsWrong()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, false);
            // Sitting: the head and the hands in, the legs under the picture.
            var sitting = Body(dy: .2f);
            double t = 0;
            for (; t < 19.9; t += .5) gate.Update(sitting, 0, false, t);
            Assert.IsFalse(gate.Stuck(19.9), "not before 20 s");
            gate.Update(sitting, 0, false, 20.1);
            Assert.IsTrue(gate.Stuck(20.1));
            Assert.AreEqual(CalibrationProblem.TooClose, gate.Problem, "feet cut at the bottom: too close, as the distance call says");
            // Standing in the picture but off the foot spots: the feet are named.
            var gate2 = new CalibrationGate(); gate2.Begin(PlayStyle.FullBody, false);
            var raised = Body(); raised.Points[PoseJoint.LeftAnkle].Y = raised.Points[PoseJoint.RightAnkle].Y = .7f;
            gate2.Update(raised, 0, false, 0);
            Assert.AreEqual(CalibrationProblem.Feet, gate2.Problem);
            var gate3 = new CalibrationGate(); gate3.Begin(PlayStyle.FullBody, false);
            gate3.Update(null, 0, false, 0);
            Assert.AreEqual(CalibrationProblem.NoBody, gate3.Problem);
            // Finished in time: never stuck.
            var gate4 = new CalibrationGate(); gate4.Begin(PlayStyle.FullBody, true);
            for (t = 0; t < 2 && gate4.Step != CalibrationStep.Ok; t += 1 / 30.0) gate4.Update(Body(), 0, false, t);
            Assert.AreEqual(CalibrationStep.Ok, gate4.Step);
            Assert.IsFalse(gate4.Stuck(30));
        }
    }
}

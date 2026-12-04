using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // The calibration screen's steps (docs/BODY_TRACKING.md "시작과 보정").
    public sealed class CalibrationGateTests
    {
        // A standing body facing the camera, feet in the picture; shift moves it sideways, zoom grows it from the middle.
        static PoseFrame Body(float shift = 0, float zoom = 1, float dy = 0)
        {
            var f = new PoseFrame { HasPose = true, Aspect = 4f / 3f };
            void P(int i, float x, float y)
            {
                float X = .5f + (x - .5f) * zoom + shift, Y = .55f + (y - .55f) * zoom + dy;
                bool inside = X >= 0 && X <= 1 && Y >= 0 && Y <= 1;
                f.Points[i] = new PoseLandmark { X = X, Y = Y, Visibility = inside ? .95f : .1f };
            }
            P(0, .5f, .2f); P(11, .435f, .31f); P(12, .565f, .31f); P(13, .41f, .45f); P(14, .59f, .45f); P(15, .4f, .58f); P(16, .6f, .58f);
            P(23, .46f, .58f); P(24, .54f, .58f); P(25, .455f, .75f); P(26, .545f, .75f); P(27, .45f, .91f); P(28, .55f, .91f);
            return f;
        }

        [Test] public void PartsLightOnlyNearTheirOwnSpotAndTheRingWaitsForTheWholeBody()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, false);
            gate.Update(Body(shift: -.3f), 0, false, 0);
            Assert.AreEqual(0, gate.LitCount, "standing outside the frame lights nothing, even with the hands in the picture");
            var cheer = Body();
            foreach (int j in new[] { PoseJoint.LeftWrist, PoseJoint.RightWrist }) cheer.Points[j].Y = .1f;
            gate.Update(cheer, 0, false, .05);
            Assert.AreEqual(CalibrationStep.Framing, gate.Step);
            Assert.IsTrue(gate.IsLit(CalibrationPart.Head) && gate.IsLit(CalibrationPart.LeftFoot) && gate.IsLit(CalibrationPart.RightFoot));
            Assert.IsFalse(gate.IsLit(CalibrationPart.LeftHand) || gate.IsLit(CalibrationPart.RightHand), "hands up are not on the hand spots");
            gate.Update(Body(), 0, false, .1);
            Assert.IsTrue(gate.AllIn);
            Assert.AreEqual(CalibrationStep.Holding, gate.Step);
        }

        [Test] public void ASmallBodyIsAskedToComeCloser()
        {
            Assert.AreEqual(DistanceState.TooFar, CalibrationGate.Check(Body(zoom: .6f), PlayStyle.FullBody));
            Assert.AreEqual(DistanceState.Ok, CalibrationGate.Check(Body(zoom: .8f), PlayStyle.FullBody));
        }

        [Test] public void TheStartCountShowsEachNumberForAboutEightTenths()
        {
            Assert.AreEqual(2.4f, Mongscape.Presentation.StartCount.Seconds, 1e-4);
            Assert.AreEqual(3, Mongscape.Presentation.StartCount.Number(2.4f));
            Assert.AreEqual(3, Mongscape.Presentation.StartCount.Number(1.61f));
            Assert.AreEqual(2, Mongscape.Presentation.StartCount.Number(1.6f));
            Assert.AreEqual(1, Mongscape.Presentation.StartCount.Number(.01f));
            Assert.AreEqual(0, Mongscape.Presentation.StartCount.Number(0));
        }

        [Test] public void StandingStillHalfASecondStartsTheMeasurementThenOk()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, false);
            bool restarted = false; double t = 0;
            for (; t < .49; t += 1 / 30.0) restarted |= gate.Update(Body(), 0, false, t);
            Assert.IsFalse(restarted, "no measurement before half a second of standing still");
            restarted = gate.Update(Body(), 0, false, .51);
            Assert.IsTrue(restarted, "the ring starts the classifier's measurement");
            Assert.AreEqual(CalibrationStep.Filling, gate.Step);
            gate.Update(Body(), .5f, false, 1.0);
            Assert.AreEqual(.5f, gate.Gauge, 1e-4);
            gate.Update(Body(), 1, true, 1.5);
            Assert.AreEqual(CalibrationStep.Ok, gate.Step);
            gate.Update(Body(), 1, true, 1.51 + CalibrationGate.OkSeconds + CalibrationGate.FlySeconds);
            Assert.AreEqual(CalibrationStep.Done, gate.Step);
            Assert.LessOrEqual(CalibrationGate.HoldSeconds + 1 + CalibrationGate.OkSeconds + CalibrationGate.FlySeconds, 2.3, "about 2 s standing still (owner 2026-12-04)");
        }

        // Owner 2026-12-04: a little wobble while the ring fills only pauses it (the classifier skips those frames); a big
        // move starts the hold again.
        [Test] public void ASmallMoveWhileFillingKeepsTheRingABigOneStartsOver()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, false);
            double t = 0; for (; t < .6; t += 1 / 30.0) gate.Update(Body(), 0, false, t);
            Assert.AreEqual(CalibrationStep.Filling, gate.Step);
            Assert.IsFalse(gate.Update(Body(shift: .05f), .4f, false, .7), "no new measurement for a small move");
            Assert.AreEqual(CalibrationStep.Filling, gate.Step); Assert.AreEqual(.4f, gate.Gauge, 1e-4);
            gate.Update(Body(shift: .09f), .5f, false, .8);
            Assert.AreEqual(CalibrationStep.Holding, gate.Step, "a big move"); Assert.AreEqual(0, gate.Gauge);
        }

        [Test] public void LeavingTheFrameStartsAgain()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, false);
            for (double t = 0; t < 1.2; t += 1 / 30.0) gate.Update(Body(), .2f, false, t);
            Assert.AreEqual(CalibrationStep.Filling, gate.Step);
            gate.Update(Body(shift: .35f), .3f, false, 1.25);
            Assert.AreEqual(CalibrationStep.Framing, gate.Step);
            Assert.AreEqual(0, gate.Gauge);
            gate.Update(Body(), .3f, false, 1.3);
            Assert.AreEqual(CalibrationStep.Holding, gate.Step, "back in: the hold starts over");
        }

        [Test] public void MovingRestartsTheHold()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, false);
            gate.Update(Body(), 0, false, 0);
            gate.Update(Body(), 0, false, .4);
            Assert.IsFalse(gate.Update(Body(shift: .04f), 0, false, .42), "a sway does not start the hold over");
            gate.Update(Body(shift: .09f), 0, false, .45);
            Assert.IsFalse(gate.Update(Body(shift: .09f), 0, false, .9), "the half second counts from a big move");
            Assert.IsTrue(gate.Update(Body(shift: .09f), 0, false, .96));
        }

        [Test] public void TooCloseAndTooFarShowAfterAMoment()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, false);
            gate.Update(Body(zoom: 1.5f), 0, false, 0);
            Assert.AreEqual(DistanceState.Ok, gate.Distance, "not on the first frame");
            gate.Update(Body(zoom: 1.5f), 0, false, .5);
            Assert.AreEqual(DistanceState.TooClose, gate.Distance);
            Assert.AreEqual(CalibrationStep.Framing, gate.Step);
            gate.Update(Body(zoom: .4f), 0, false, .6); gate.Update(Body(zoom: .4f), 0, false, 1.1);
            Assert.AreEqual(DistanceState.TooFar, gate.Distance);
            gate.Update(Body(), 0, false, 1.2);
            Assert.AreEqual(DistanceState.Ok, gate.Distance, "good again at once");
        }

        [Test] public void OffToOneSideIsNotTooClose()
        {
            Assert.AreEqual(DistanceState.Ok, CalibrationGate.Check(Body(shift: -.3f), PlayStyle.FullBody));
        }

        [Test] public void QuickRepeatIsAHalfSecondRingWithoutMeasuring()
        {
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.FullBody, true);
            Assert.IsFalse(gate.Update(Body(), 0, false, 0), "the baseline is kept");
            Assert.AreEqual(CalibrationStep.Filling, gate.Step);
            gate.Update(Body(), 0, false, .25);
            Assert.AreEqual(.5f, gate.Gauge, .01);
            gate.Update(Body(), 0, false, .51);
            Assert.AreEqual(CalibrationStep.Ok, gate.Step);
        }

        [Test] public void UpperBodyNeedsTheHeadAndShouldersOnly()
        {
            var f = Body(zoom: 1.9f, dy: .25f);
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.UpperBody, false);
            gate.Update(f, 0, false, 0);
            Assert.AreEqual(3, CalibrationGate.PartsFor(PlayStyle.UpperBody).Length);
            Assert.IsTrue(gate.AllIn, "feet and hands out of view do not matter");
        }

        [Test] public void UpperBodyTooNearForTheElbowsSaysStepBackButGoesOn()
        {
            // Shoulders over CloseShoulderShare of the picture width (about 42% here): the T's elbows would leave the picture.
            var near = Body(zoom: 3.2f, dy: .72f);
            Assert.Greater(System.Math.Abs(near.Points[PoseJoint.LeftShoulder].X - near.Points[PoseJoint.RightShoulder].X), CalibrationGate.CloseShoulderShare);
            var gate = new CalibrationGate(); gate.Begin(PlayStyle.UpperBody, false);
            bool restarted = false;
            for (double t = 0; t < 1.2; t += 1 / 30.0) restarted |= gate.Update(near, 0, false, t);
            Assert.AreEqual(DistanceState.TooClose, gate.Distance, "the distance icon says 조금 뒤로");
            Assert.IsTrue(restarted, "the measurement still starts: a hint, not a block");
            Assert.AreEqual(CalibrationStep.Filling, gate.Step);
            // At the frame's own shoulder spots (about 33% of the width) all is well; the full body never asks this.
            var fit = new CalibrationGate(); fit.Begin(PlayStyle.UpperBody, false);
            for (double t = 0; t < 1.2; t += 1 / 30.0) fit.Update(Body(zoom: 2.5f, dy: .56f), 0, false, t);
            Assert.AreEqual(DistanceState.Ok, fit.Distance);
            Assert.IsFalse(CalibrationGate.TooNearForElbows(near, PlayStyle.FullBody));
        }
    }
}

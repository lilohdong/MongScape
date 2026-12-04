using System;
using System.Collections.Generic;
using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // Steps a minute from the knees, the jump's knee symmetry and the per-person bounce line, camera framing.
    public sealed class CadenceAndJumpTests
    {
        // Same stick body as BodyTrackingTests, with separate ankles (the standing torso is .27 image units).
        private sealed class Body { public float Dy, KneeL, KneeR, AnkleL, AnkleR, Dx; public bool Head = true, Feet = true; }
        private static PoseFrame Frame(Body b, double time)
        {
            var frame = new PoseFrame { HasPose = true, Time = time, Aspect = 4f / 3f };
            void Set(int i, float x, float y, float v = .95f) => frame.Points[i] = new PoseLandmark { X = x + b.Dx, Y = y, Visibility = v };
            for (int i = 0; i < PoseFrame.Count; i++) Set(i, .5f, .5f, .2f);
            float sy = .35f + b.Dy, hy = .62f + b.Dy;
            Set(0, .5f, .25f + b.Dy, b.Head ? .95f : .1f); Set(11, .44f, sy); Set(12, .56f, sy);
            Set(15, .41f, .6f + b.Dy); Set(16, .59f, .6f + b.Dy);
            Set(23, .46f, hy); Set(24, .54f, hy);
            Set(25, .46f, .78f + b.Dy - b.KneeL); Set(26, .54f, .78f + b.Dy - b.KneeR);
            float feet = b.Feet ? .95f : .1f;
            Set(27, .46f, .93f + b.Dy - b.AnkleL, feet); Set(28, .54f, .93f + b.Dy - b.AnkleR, feet);
            return frame;
        }
        private static MotionClassifier Calibrated(MotionTuning tuning = null)
        {
            var classifier = new MotionClassifier(tuning ?? new MotionTuning()); classifier.SetStyle(PlayStyle.FullBody);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body(), i / 30.0));
            Assert.IsTrue(classifier.Calibrated);
            return classifier;
        }
        // Running in place: one knee up per step, the body rising by bounce while it is up (a step needs the body to bob).
        private static Body Pace(double t, double stepsPerMinute, float knee = .045f, float bounce = .006f)
        {
            double phase = t * stepsPerMinute / 60; int step = (int)Math.Floor(phase);
            float lift = (float)Math.Sin(Math.PI * (phase - step));
            var body = new Body { Dy = -bounce * lift };
            // The foot rises more than the knee in a real step (the shin swings back): 2.5 x, not 0.8 x as before 2026-11-30.
            if (step % 2 == 0) { body.KneeL = knee * lift; body.AnkleL = knee * 2.5f * lift; } else { body.KneeR = knee * lift; body.AnkleR = knee * 2.5f * lift; }
            return body;
        }
        private static int Run(MotionClassifier classifier, Func<double, Body> script, double from, double to)
        {
            int jumps = 0;
            for (double t = from; t < to; t += 1 / 30.0) if (classifier.Update(Frame(script(t), 1 + t)).JumpEdge) jumps++;
            return jumps;
        }

        // With the feet out of the picture the steps come from the knees and the body's bob: knees swapping with a bob are
        // steps, knees swapping on a still body are not (bent knees standing).
        [Test] public void WithoutTheFeetStepsNeedTheKneesAndTheBob()
        {
            Body NoFeet(Body b) { b.Feet = false; return b; }
            var running = Calibrated();
            Run(running, t => NoFeet(Pace(t, 130)), 0, 5);
            Assert.AreEqual(130, running.StepsPerMinute, 130 * .05, "knees and bob");
            var bending = Calibrated();
            Run(bending, t => NoFeet(Pace(t, 130, .045f, 0f)), 0, 5);
            Assert.AreEqual(0, bending.StepsPerMinute, "knees alone, the body still");
        }
        // A fast rise with one foot kicked up (the first stride of a run: a third of a torso over the other foot, under the
        // running line) is not a jump: a jump lifts both feet.
        [Test] public void AFastRiseWithOneFootUpIsNoJump()
        {
            var classifier = Calibrated();
            Assert.AreEqual(0, Run(classifier, t => t < .1 ? new Body() : t < .3 ? new Body { AnkleL = .088f } : new Body { Dy = -.06f, AnkleL = .088f }, 0, 1.5));
            Assert.AreEqual(1, Run(Calibrated(), t => t < .2 ? new Body() : t < .6 ? new Body { Dy = -.06f } : new Body(), 0, 1.5), "both feet up: a jump");
        }

        // Running in place as in the owner's clip (2026-11-30, 17.9-21.1 s): a step every 0.45 s, the hips drop while one foot
        // swings up and rise 0.26 torso in the flight with both feet down. lowFoot: how far the right foot swings (0.005 lifts
        // too little to count a step, like a tired leg), from 3 s on.
        private static Body Bouncy(double t, float lowFoot)
        {
            double phase = t / .45; int step = (int)Math.Floor(phase); double p = phase - step;
            var body = new Body();
            if (p < .5)
            {
                float s = (float)Math.Sin(Math.PI * p / .5); body.Dy = .01f * s;
                if (step % 2 == 0) body.AnkleL = .08f * s; else body.AnkleR = (t < 3 ? .08f : lowFoot) * s;
            }
            else body.Dy = -.07f * (float)Math.Sin(Math.PI * (p - .5) / .5);
            return body;
        }
        [Test] public void RunningBouncesStayRunningWhenOneFootLiftsTooLittleToCount()
        {
            var classifier = Calibrated();
            Assert.AreEqual(0, Run(classifier, t => Bouncy(t, .005f), 0, 6), "the hips keep bouncing each step: no jumps");
            var old = Calibrated(new MotionTuning { BounceHoldSeconds = 0 });
            Assert.Greater(Run(old, t => Bouncy(t, .005f), 0, 6), 0, "without the bounce hold the uncounted bounces read as jumps");
        }
        // A walker with a weaker leg: the left foot clears AnkleStepLift, the right one rises only 60 % of that. Walking in place
        // alternates, so the weak steps count too; with the weak foot at 30 % (a raised heel) they do not.
        [Test] public void AWeakerLegStillCountsItsSteps()
        {
            Body Walk(double t, float weak)
            {
                double phase = t * 96 / 60; int step = (int)Math.Floor(phase); float lift = (float)Math.Sin(Math.PI * (phase - step));
                return step % 2 == 0 ? new Body { KneeL = .03f * lift, AnkleL = .08f * lift } : new Body { KneeR = .03f * lift * weak, AnkleR = .08f * lift * weak };
            }
            var walker = Calibrated(); Run(walker, t => Walk(t, .6f), 0, 8);
            Assert.AreEqual(96, walker.StepsPerMinute, 96 * .1, "both legs step " + walker.StepsPerMinute + " n=" + walker.StepCount);
            var old = Calibrated(new MotionTuning { WeakFootShare = 99 }); Run(old, t => Walk(t, .6f), 0, 5);
            Assert.AreEqual(0, old.StepsPerMinute, "the weak foot alone never clears the lift line");
            var heel = Calibrated(); Run(heel, t => Walk(t, .3f), 0, 5);
            Assert.Less(heel.StepsPerMinute, 96 * .6f, "a raised heel on the other side is not a step");
        }
        // High knees in place: each knee comes up past 60 % of the thigh (the thigh is 0.16 of the picture here) at 90 a minute.
        // Knees at jogging height, or high knees slower than HighKneeMinCadence, are not high knees.
        [Test] public void HighKneesAreKneesNearLevelAtACadence()
        {
            Body Knees(double t, double spm, float knee)
            {
                double phase = t * spm / 60; int step = (int)Math.Floor(phase); float lift = (float)Math.Sin(Math.PI * (phase - step));
                return step % 2 == 0 ? new Body { KneeL = knee * lift, AnkleL = knee * lift } : new Body { KneeR = knee * lift, AnkleR = knee * lift };
            }
            bool During(double spm, float knee)
            {
                var c = Calibrated(); bool on = false;
                for (double t = 0; t < 6; t += 1 / 30.0) { c.Update(Frame(Knees(t, spm, knee), 1 + t)); if (t > 4) on |= c.HighKneeRunning; }
                return on;
            }
            Assert.IsTrue(During(90, .13f), "high knees at 90 a minute");
            Assert.IsFalse(During(90, .06f), "knees at jogging height");
            Assert.IsFalse(During(55, .13f), "slow knee raises under the cadence floor");
        }
        // The first step of a run lifts one foot while the hips are still down; a jump's wind-up keeps both feet down.
        [Test] public void ARunStartingWithOneFootIsNoJump()
        {
            Body Start(double t, float firstFoot) => t < .2 ? new Body() : t < .35 ? new Body { AnkleR = firstFoot } : t < .6 ? new Body { Dy = -.05f } : new Body();
            Assert.AreEqual(0, Run(Calibrated(), t => Start(t, .03f), 0, 1.5), "one foot first: a running step");
            Assert.AreEqual(1, Run(Calibrated(), t => Start(t, 0f), 0, 1.5), "both feet down, then up together: a jump");
        }

        [TestCase(90, CadenceStage.Walk)] [TestCase(125, CadenceStage.Run)] [TestCase(170, CadenceStage.Sprint)]
        public void StepsPerMinuteFollowTheAlternatingKneesOverThreeSeconds(double pace, CadenceStage stage)
        {
            var classifier = Calibrated();
            Run(classifier, t => Pace(t, pace), 0, 5);
            Assert.AreEqual(pace, classifier.StepsPerMinute, pace * .05, "A steady pace reads its own rate");
            Assert.AreEqual(stage, classifier.CadenceStage);
        }
        [Test] public void FullBodyKneeStepsDoNotHoldBackTheXPause()
        {
            // Jogging in place (knees and bob) the whole time; from 2 s the wrists cross in front of the chest.
            var classifier = Calibrated();
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            var flow = new PauseFlow(); bool stepping = true; double pausedAt = -1;
            for (double t = 0; t < 4.5 && !run.Paused; t += 1 / 30.0)
            {
                var body = Pace(t, 125); var frame = Frame(body, 1 + t);
                if (t >= 2)
                {
                    frame.Points[PoseJoint.LeftWrist] = new PoseLandmark { X = .57f, Y = .45f + body.Dy, Visibility = .95f };
                    frame.Points[PoseJoint.RightWrist] = new PoseLandmark { X = .43f, Y = .45f + body.Dy, Visibility = .95f };
                }
                classifier.Update(frame);
                if (t >= 2) stepping &= classifier.CadenceStage != CadenceStage.Standing;
                flow.Tick(run, 1 / 30.0, true, true, classifier.Reading.ArmsCrossed, classifier.StepsBlockPause);
                if (run.Paused) pausedAt = t;
            }
            Assert.IsTrue(stepping, "The feet kept running in place");
            Assert.IsTrue(run.Paused, "The X pauses while jogging"); Assert.AreEqual(PauseReason.Gesture, flow.Reason);
            Assert.Less(pausedAt, 2 + PauseFlow.GestureHold + .3);
        }
        [Test] public void CadenceStagesSplitAtOneHundredAndOneHundredFifty()
        {
            var tuning = new MotionTuning();
            Assert.AreEqual(CadenceStage.Standing, Cadence.Stage(0, tuning));
            Assert.AreEqual(CadenceStage.Walk, Cadence.Stage(100, tuning));
            Assert.AreEqual(CadenceStage.Run, Cadence.Stage(101, tuning));
            Assert.AreEqual(CadenceStage.Run, Cadence.Stage(149, tuning));
            Assert.AreEqual(CadenceStage.Sprint, Cadence.Stage(150, tuning));
        }
        [Test] public void StoppingDropsTheCadenceToStanding()
        {
            var classifier = Calibrated();
            Run(classifier, t => Pace(t, 140), 0, 4);
            Run(classifier, t => new Body(), 4, 4.6);
            Assert.Greater(classifier.StepsPerMinute, 0f, "The rate falls off, it does not vanish at once");
            Assert.Less(classifier.StepsPerMinute, 140f);
            Run(classifier, t => new Body(), 4.6, 6);
            Assert.AreEqual(0f, classifier.StepsPerMinute); Assert.AreEqual(CadenceStage.Standing, classifier.CadenceStage);
        }
        [Test] public void KneesMovingInTheAirAreNotSteps()
        {
            var classifier = Calibrated();
            // Five jumps, each with the knees swapping twice while airborne.
            Run(classifier, t =>
            {
                double p = t % 1.0; bool air = p >= .3 && p < .7;
                var body = new Body { Dy = air ? -.09f : 0, AnkleL = air ? .06f : 0, AnkleR = air ? .06f : 0 };
                if (air) { if (p < .45) body.KneeL = .03f; else if (p >= .55) body.KneeR = .03f; }
                return body;
            }, 0, 5);
            Assert.AreEqual(0f, classifier.StepsPerMinute);
        }
        [Test] public void ARiseWithOneKneeUpIsARunningStepNotAJump()
        {
            // Hips and shoulders up a third of the torso (well past the jump line), feet off the ground, but one knee high.
            Func<double, Body> lopsided = t => t >= .2 && t < .6 ? new Body { Dy = -.09f, KneeL = .07f, AnkleL = .08f, AnkleR = .04f } : new Body();
            Assert.AreEqual(0, Run(Calibrated(), lopsided, 0, 1.2));
            Func<double, Body> level = t => t >= .2 && t < .6 ? new Body { Dy = -.09f, KneeL = .02f, KneeR = .02f, AnkleL = .06f, AnkleR = .06f } : new Body();
            Assert.AreEqual(1, Run(Calibrated(), level, 0, 1.2));
            // The old rule (no symmetry check) took the lopsided rise as a jump.
            Assert.AreEqual(1, Run(Calibrated(new MotionTuning { JumpKneeSymmetry = 99 }), lopsided, 0, 1.2));
        }
        [Test] public void WhileRunningTheJumpLineRisesWithThePlayersOwnBounce()
        {
            var tuning = new MotionTuning();
            var classifier = Calibrated(tuning);
            Assert.AreEqual(tuning.JumpRise, classifier.JumpThreshold, 1e-4, "Standing: the plain jump line");
            // Bouncing 0.15 torso a step (0.04 image units). The standing line drifts toward the running posture, so the
            // bounce reads as the rise above that.
            Run(classifier, t => Pace(t, 150, .06f, .04f), 0, 6);
            Assert.Greater(classifier.Bounce, .065f); Assert.Less(classifier.Bounce, .15f);
            Assert.AreEqual(Math.Max(tuning.JumpRise, classifier.Bounce * tuning.JumpBounceFactor), classifier.JumpThreshold, 1e-4);
            Assert.Greater(classifier.JumpThreshold, tuning.JumpRise);
            // A level-kneed hop that clears the plain line but stays inside the running one is no jump.
            Assert.AreEqual(0, Run(classifier, t => new Body { Dy = -.07f, AnkleL = .05f, AnkleR = .05f }, 6, 6.3), "Inside the running bounce");
            Assert.AreEqual(1, Run(Calibrated(tuning), t => t >= .2 && t < .5 ? new Body { Dy = -.046f, AnkleL = .05f, AnkleR = .05f } : new Body(), 0, 1), "A hop past the plain line standing is a jump");
            // A real jump while running still counts.
            var running = Calibrated(tuning);
            Run(running, t => Pace(t, 150, .06f, .04f), 0, 6);
            Assert.AreEqual(1, Run(running, t => t >= 6.1 && t < 6.45 ? new Body { Dy = -.12f, AnkleL = .08f, AnkleR = .08f } : Pace(t, 150, .06f, .04f), 6, 7.5));
        }
        [Test] public void AHeavySprintBouncePastTheOldLineIsNoJump()
        {
            // Bouncing 0.17 torso on every step, above the plain 0.15 jump line.
            Func<double, Body> sprint = t => Pace(t, 175, .07f, .045f);
            Assert.AreEqual(0, Run(Calibrated(), sprint, 0, 20));
            // The old rule: no knee or foot symmetry, no running bounce line, no running floor.
            Assert.Greater(Run(Calibrated(new MotionTuning { JumpKneeSymmetry = 99, JumpAnkleSymmetry = 99, JumpBounceFactor = 0, RunningJumpFloor = 0, BounceHoldSeconds = 0, JumpWindupSeconds = 0 }), sprint, 0, 20), 10, "The old rule fired on the bounce");
        }
        [Test] public void MovingDuringCalibrationIsReportedAndRestartsIt()
        {
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.FullBody);
            for (int i = 0; i < 10; i++) classifier.Update(Frame(new Body(), i / 30.0));
            Assert.Greater(classifier.CalibrationProgress, 0f); Assert.IsFalse(classifier.CalibrationMoving);
            classifier.Update(Frame(new Body { Dx = .1f }, 10 / 30.0));
            Assert.IsTrue(classifier.CalibrationMoving); Assert.Less(classifier.CalibrationProgress, .1f);
            for (int i = 11; i < 40; i++) classifier.Update(Frame(new Body { Dx = .1f }, i / 30.0));
            Assert.IsTrue(classifier.Calibrated); Assert.IsFalse(classifier.CalibrationMoving);
        }

        // Owner 2026-12-04: a small move (between CalibrationStillness and CalibrationRestart) pauses the measurement and it
        // goes on from where it was; staying away CalibrationPauseSeconds starts it over.
        [Test] public void ASmallMoveDuringCalibrationPausesItInsteadOfStartingOver()
        {
            var tuning = new MotionTuning { CalibrationFrames = 24 };
            var classifier = new MotionClassifier(tuning); classifier.SetStyle(PlayStyle.FullBody);
            double t = 0; void Feed(Body b, int frames) { for (int i = 0; i < frames; i++, t += 1 / 30.0) classifier.Update(Frame(b, t)); }
            Feed(new Body(), 15);
            float before = classifier.CalibrationProgress;
            // .05 image units is about .19 torso: past the still limit (.15), short of a restart (.3).
            Feed(new Body { Dx = .05f }, 6);
            // The smoothed joints take a frame or two to get there; those still count.
            Assert.GreaterOrEqual(classifier.CalibrationProgress, before, "paused, not restarted");
            Assert.LessOrEqual(classifier.CalibrationProgress, before + 3 / 30f, "and not filling while away");
            Assert.IsTrue(classifier.CalibrationMoving);
            Feed(new Body(), 15);
            Assert.IsTrue(classifier.Calibrated, "15 + 15 calm frames (24 needed), the moved ones skipped");
            Assert.AreEqual(.5f, classifier.Baseline(4f / 3f).CentreX, .003f, "the moved frames are not in the baseline");

            classifier.Recalibrate(); t += 1;
            Feed(new Body(), 15);
            Feed(new Body { Dx = .05f }, 40);
            Assert.Less(classifier.CalibrationProgress, .55f, "settled somewhere else for over a second: measured again from there");
        }

        // Owner 2026-12-04: a shorter measurement (24 frames instead of 45) must not make the baseline noticeably noisier. 200
        // measurements each with landmark jitter (BlazePose wobbles by about 1-2 pixels of 640: .003), standing still or
        // swaying .03 image units (about a tenth of a torso) at .6 Hz from a random phase; the spread is in torso lengths
        // (.27 image units), far under the move lines (JumpRise .15, CrouchDrop .4, LaneEnter .65). Swaying, most of the
        // spread is where in the sway the measurement fell, the same with 45 frames.
        [Test] public void TwentyFourFramesKeepTheBaselineAsSteadyAsFortyFive()
        {
            float Spread(int frames, float wobble, out float seconds)
            {
                var rng = new System.Random(7); double sumY = 0, sumY2 = 0, sumX = 0, sumX2 = 0, time = 0; const int runs = 200;
                float Gauss() => (float)(Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble()));
                for (int r = 0; r < runs; r++)
                {
                    var classifier = new MotionClassifier(new MotionTuning { CalibrationFrames = frames }); classifier.SetStyle(PlayStyle.FullBody);
                    double phase = rng.NextDouble() * 2 * Math.PI; int n = 0;
                    for (; !classifier.Calibrated && n < 300; n++)
                    {
                        double t = n / 30.0;
                        var f = Frame(new Body { Dx = wobble * (float)Math.Sin(2 * Math.PI * .6 * t + phase) }, t);
                        for (int i = 0; i < PoseFrame.Count; i++) { var p = f.Points[i]; p.X += .003f * Gauss(); p.Y += .003f * Gauss(); f.Points[i] = p; }
                        classifier.Update(f);
                    }
                    Assert.IsTrue(classifier.Calibrated, frames + " frames, wobble " + wobble);
                    time += n / 30.0;
                    var b = classifier.Baseline(4f / 3f);
                    sumY += b.ShoulderY; sumY2 += b.ShoulderY * (double)b.ShoulderY; sumX += b.CentreX; sumX2 += b.CentreX * (double)b.CentreX;
                }
                seconds = (float)(time / runs);
                double sy = Math.Sqrt(Math.Max(0, sumY2 / runs - Math.Pow(sumY / runs, 2))), sx = Math.Sqrt(Math.Max(0, sumX2 / runs - Math.Pow(sumX / runs, 2)));
                return (float)Math.Max(sy, sx) / .27f;
            }
            foreach (float wobble in new[] { 0f, .03f })
            {
                float old = Spread(45, wobble, out float oldSeconds), now = Spread(24, wobble, out float nowSeconds);
                TestContext.WriteLine("wobble " + wobble + ": 45 frames spread " + old.ToString("0.0000") + " torso in " + oldSeconds.ToString("0.00") + " s, 24 frames " + now.ToString("0.0000") + " torso in " + nowSeconds.ToString("0.00") + " s");
                Assert.Less(now, wobble > 0 ? .1f : .005f, "the baseline spread stays far under the move lines");
                Assert.Less(now, old * 1.5f + .001f, "no more than the square root of 45/24 noisier");
            }
        }

        [Test] public void CameraFramingAsksForTheWholeBody()
        {
            Assert.AreEqual(FramingIssue.Ok, CameraFraming.Check(Frame(new Body(), 0), PlayStyle.FullBody));
            Assert.AreEqual(FramingIssue.StepBack, CameraFraming.Check(Frame(new Body { Feet = false }, 0), PlayStyle.FullBody));
            Assert.AreEqual(FramingIssue.HeadCut, CameraFraming.Check(Frame(new Body { Head = false }, 0), PlayStyle.FullBody));
            Assert.AreEqual(FramingIssue.StepBack, CameraFraming.Check(Frame(new Body { Dy = .1f }, 0), PlayStyle.FullBody), "Ankles below the picture");
            Assert.AreEqual(FramingIssue.MoveRight, CameraFraming.Check(Frame(new Body { Dx = -.33f }, 0), PlayStyle.FullBody));
            Assert.AreEqual(FramingIssue.MoveLeft, CameraFraming.Check(Frame(new Body { Dx = .33f }, 0), PlayStyle.FullBody));
            Assert.AreEqual(FramingIssue.NoBody, CameraFraming.Check(new PoseFrame(), PlayStyle.FullBody));
            // The upper body only needs the head and shoulders; the keyboard needs nothing.
            Assert.AreEqual(FramingIssue.Ok, CameraFraming.Check(Frame(new Body { Feet = false }, 0), PlayStyle.UpperBody));
            Assert.AreEqual(FramingIssue.Ok, CameraFraming.Check(new PoseFrame(), PlayStyle.Keyboard));
            // Too far: a small figure.
            var far = Frame(new Body(), 0);
            for (int i = 0; i < PoseFrame.Count; i++) { var p = far.Points[i]; p.Y = .4f + (p.Y - .5f) * .4f; far.Points[i] = p; }
            Assert.AreEqual(FramingIssue.StepCloser, CameraFraming.Check(far, PlayStyle.FullBody));
            Assert.AreEqual("발끝까지 보이게 한 걸음 뒤로 가 주세요", CameraFraming.Hint(FramingIssue.StepBack, PlayStyle.FullBody));
        }
        [Test] public void FullBodyFramingLeavesRoomOverTheHeadForRaisedHands()
        {
            // The whole body shows but the nose is near the top edge: raised hands would leave the picture.
            Assert.AreEqual(FramingIssue.HeadRoom, CameraFraming.Check(Frame(new Body { Dy = -.12f }, 0), PlayStyle.FullBody));
            Assert.AreEqual("두 손을 들어도 보이게 한 걸음 뒤로 가 주세요", CameraFraming.Hint(FramingIssue.HeadRoom, PlayStyle.FullBody));
            Assert.AreEqual(FramingIssue.Ok, CameraFraming.Check(Frame(new Body { Dy = -.05f }, 0), PlayStyle.FullBody), "A little higher still fits");
            Assert.AreEqual(FramingIssue.Ok, CameraFraming.Check(Frame(new Body { Dy = -.12f }, 0), PlayStyle.UpperBody), "The upper body is not checked");
        }
        [Test] public void FramingHintHoldsBeforeChanging()
        {
            var guide = new FramingGuide();
            guide.Update(Frame(new Body(), 0), PlayStyle.FullBody, 0);
            Assert.AreEqual(FramingIssue.NoBody, guide.Issue, "A new reading waits");
            guide.Update(Frame(new Body(), .5), PlayStyle.FullBody, .5);
            Assert.AreEqual(FramingIssue.Ok, guide.Issue);
            guide.Update(Frame(new Body { Feet = false }, .6), PlayStyle.FullBody, .6);
            guide.Update(Frame(new Body(), .7), PlayStyle.FullBody, .7);
            guide.Update(Frame(new Body { Feet = false }, .8), PlayStyle.FullBody, .8);
            Assert.AreEqual(FramingIssue.Ok, guide.Issue, "A flicker does not change it");
            guide.Update(Frame(new Body { Feet = false }, 1.3), PlayStyle.FullBody, 1.3);
            Assert.AreEqual(FramingIssue.StepBack, guide.Issue);
        }
    }
}

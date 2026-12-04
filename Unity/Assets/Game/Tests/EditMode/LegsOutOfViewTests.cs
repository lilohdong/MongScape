using System;
using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // Full body with the legs out of the picture (owner 2026-12-04: sitting at a desk, the legs under it, the skeleton's legs
    // drew a zigzag and the tutorial's running in place passed): BlazePose still guesses the knees and the feet, sometimes
    // sure of them. A guess outside the picture is never seen, one that flickers is not either, and without the legs no
    // step, jump or crouch is read. With the legs in view the steps count as before.
    public sealed class LegsOutOfViewTests
    {
        // The stick body of CadenceAndJumpTests (standing torso .27 picture heights). legsOut: the knees and feet guessed
        // LegsDown under where they are (out of the picture), as sure as the rest (visibility .95), in a zigzag.
        private sealed class Body { public float Dy, KneeL, KneeR, AnkleL, AnkleR; public bool LegsOut; public float LegVisibility = .95f; public float Zig; }
        private const float LegsDown = .45f;
        private static PoseFrame Frame(Body b, double time)
        {
            var frame = new PoseFrame { HasPose = true, Time = time, Aspect = 4f / 3f };
            void Set(int i, float x, float y, float v = .95f) => frame.Points[i] = new PoseLandmark { X = x, Y = y, Visibility = v };
            for (int i = 0; i < PoseFrame.Count; i++) Set(i, .5f, .5f, .2f);
            float sy = .35f + b.Dy, hy = .62f + b.Dy, down = b.LegsOut ? LegsDown : 0f, v = b.LegVisibility;
            Set(0, .5f, .25f + b.Dy); Set(11, .44f, sy); Set(12, .56f, sy);
            Set(13, .42f, .48f + b.Dy); Set(14, .58f, .48f + b.Dy); Set(15, .41f, .6f + b.Dy); Set(16, .59f, .6f + b.Dy);
            Set(23, .46f, hy); Set(24, .54f, hy);
            Set(25, .46f + b.Zig, .78f + b.Dy - b.KneeL + down, v); Set(26, .54f - b.Zig, .78f + b.Dy - b.KneeR + down, v);
            Set(27, .46f - b.Zig, .93f + b.Dy - b.AnkleL + down, v); Set(28, .54f + b.Zig, .93f + b.Dy - b.AnkleR + down, v);
            return frame;
        }
        private static MotionClassifier Calibrated()
        {
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.FullBody);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body(), i / 30.0));
            Assert.IsTrue(classifier.Calibrated);
            return classifier;
        }
        // Running in place: one knee and its foot up per step, the body bobbing (CadenceAndJumpTests.Pace).
        private static Body Pace(double t, double stepsPerMinute)
        {
            double phase = t * stepsPerMinute / 60; int step = (int)Math.Floor(phase);
            float lift = (float)Math.Sin(Math.PI * (phase - step));
            var body = new Body { Dy = -.006f * lift };
            if (step % 2 == 0) { body.KneeL = .045f * lift; body.AnkleL = .11f * lift; } else { body.KneeR = .045f * lift; body.AnkleR = .11f * lift; }
            return body;
        }
        private struct Tally { public int Steps, Jumps; public bool Crouched; }
        private static Tally Run(MotionClassifier c, Func<double, Body> script, double from, double to)
        {
            var tally = new Tally(); int before = c.StepCount;
            for (double t = from; t < to; t += 1 / 30.0)
            {
                var r = c.Update(Frame(script(t), 1 + t));
                if (r.JumpEdge) tally.Jumps++;
                tally.Crouched |= r.Crouch;
            }
            tally.Steps = c.StepCount - before;
            return tally;
        }

        [Test] public void GuessedLegsOutOfThePictureCountNoStepJumpOrCrouch()
        {
            var c = Calibrated();
            // Sitting down at the desk: the legs leave the picture; a second to settle.
            Run(c, t => new Body { LegsOut = true }, 0, 1);
            Assert.IsFalse(c.LegsInView);
            // The guessed knees and feet swap in a zigzag with the body bobbing (arms pumping at the desk), a hop of the
            // hips and shoulders, then a dip of the shoulders.
            var t1 = Run(c, t => { var b = Pace(t, 150); b.LegsOut = true; b.Zig = (int)(t * 15) % 2 == 0 ? .03f : -.03f; return b; }, 1, 6);
            var t2 = Run(c, t => new Body { LegsOut = true, Dy = t < 6.2 ? 0 : t < 6.6 ? -.06f : 0 }, 6, 7.5);
            var t3 = Run(c, t => new Body { LegsOut = true, Dy = t < 7.7 ? 0 : t < 8.6 ? .1f : 0 }, 7.5, 9.5);
            Assert.AreEqual(0, t1.Steps + t2.Steps + t3.Steps, "no steps from guessed legs");
            Assert.AreEqual(0, t1.Jumps + t2.Jumps + t3.Jumps, "no jump");
            Assert.IsFalse(t1.Crouched || t2.Crouched || t3.Crouched, "no crouch");
            // Standing back up: the legs in view again and the steps count.
            Run(c, t => new Body(), 9.5, 10.5);
            Assert.IsTrue(c.LegsInView);
            var back = Run(c, t => Pace(t, 130), 10.5, 15.5);
            Assert.Greater(back.Steps, 8, "130 a minute for 5 s with the legs in view (about 11)");
            Assert.AreEqual(130, c.StepsPerMinute, 130 * .08);
        }

        [Test] public void LegsThatFlickerOverTheVisibilityLineCountNoSteps()
        {
            var c = Calibrated();
            // In the picture (behind the desk), the guess's visibility swinging around the line every other frame.
            int frame = 0;
            Func<double, Body> flicker = t =>
            {
                var b = Pace(t, 150); frame++;
                b.LegVisibility = frame % 5 < 2 ? .55f : .4f; b.Zig = frame % 2 == 0 ? .03f : -.03f; return b;
            };
            // The first second still has the calibration's last frames (legs seen) in the window.
            Run(c, flicker, 0, 1);
            var tally = Run(c, flicker, 1, 6);
            Assert.IsFalse(c.LegsInView);
            Assert.AreEqual(0, tally.Steps, "a guess seen in 2 of 5 frames counts no steps");
        }

        [Test] public void LegsWithAShortDropoutStillCount()
        {
            var c = Calibrated();
            // A foot and a knee losing confidence for a few frames now and then (motion blur) keep the legs in view.
            int frame = 0;
            var tally = Run(c, t => { var b = Pace(t, 130); frame++; if (frame % 40 < 5) b.LegVisibility = .35f; return b; }, 0, 6);
            Assert.IsTrue(c.LegsInView);
            Assert.AreEqual(130, c.StepsPerMinute, 130 * .08);
            Assert.Greater(tally.Steps, 10, "about 13 in 6 s");
        }
    }
}

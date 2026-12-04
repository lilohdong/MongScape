using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Mongscape.Domain;
using Mongscape.Infrastructure;
using NUnit.Framework;

namespace Mongscape.Tests
{
    public sealed class BodyTrackingTests
    {
        // Synthetic standing body in normalised image coordinates; offsets move parts of it.
        // Lean tilts the upper body sideways: shoulders, head and arms move, hips and feet stay.
        // Roll tilts the shoulder line: the +X shoulder drops by Roll and the other one rises by Roll, the centre stays.
        private sealed class Body { public float Dx, Dy, Lean, Roll, Shoulder, Hip, KneeL, KneeR, Ankle, WristL = .6f, WristR = .6f, OutL, OutR; public bool Legs = true, Knees = true;
            // Elbows (unseen unless Elbows): ElbowOut sideways past the shoulders, at height ElbowY. HandsOff: the wrists off the picture.
            public bool Elbows, HandsOff; public float ElbowY = .35f, ElbowOut; }
        private static PoseFrame Frame(Body b, double time)
        {
            var frame = new PoseFrame { HasPose = true, Time = time, Aspect = 4f / 3f };
            void Set(int i, float x, float y, float v = .95f) => frame.Points[i] = new PoseLandmark { X = x + b.Dx, Y = y, Visibility = v };
            for (int i = 0; i < PoseFrame.Count; i++) Set(i, .5f, .5f, .2f);
            float sy = .35f + b.Dy + b.Shoulder, hy = .62f + b.Dy + b.Hip, legs = b.Legs ? .95f : .1f, l = b.Lean;
            Set(0, .5f + l, .25f + b.Dy + b.Shoulder); Set(11, .44f + l, sy - b.Roll); Set(12, .56f + l, sy + b.Roll);
            Set(23, .46f, hy, legs); Set(24, .54f, hy, legs);
            float knees = b.Knees ? legs : .1f;
            Set(25, .46f, .78f + b.Dy + b.Hip * .5f - b.KneeL, knees); Set(26, .54f, .78f + b.Dy + b.Hip * .5f - b.KneeR, knees);
            Set(27, .46f, .93f + b.Dy - b.Ankle, legs); Set(28, .54f, .93f + b.Dy - b.Ankle, legs);
            Set(15, .41f + l - b.OutL, b.WristL + b.Dy, b.HandsOff ? .1f : .95f); Set(16, .59f + l + b.OutR, b.WristR + b.Dy, b.HandsOff ? .1f : .95f);
            if (b.Elbows) { Set(13, .44f + l - b.ElbowOut, b.ElbowY + b.Dy); Set(14, .56f + l + b.ElbowOut, b.ElbowY + b.Dy); }
            return frame;
        }
        private static List<string> Play(PlayStyle style, Func<double, Body> script, double seconds, Func<double, bool> cart = null, bool stairs = false)
        {
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(style);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body { Legs = style == PlayStyle.FullBody }, i / 30.0));
            Assert.AreEqual(PoseStatus.Tracking, classifier.Status);
            var events = new List<string>(); int lane = 0; bool crouch = false;
            for (double t = 0; t < seconds; t += 1 / 30.0)
            {
                var body = script(t); body.Legs = style == PlayStyle.FullBody;
                classifier.SetCart(cart != null && cart(t)); classifier.SetStairs(stairs);
                var r = classifier.Update(Frame(body, 1 + t));
                if (r.Lane != lane) { events.Add("lane" + r.Lane); lane = r.Lane; }
                if (r.JumpEdge) events.Add("jump");
                if (r.Crouch != crouch) { events.Add(r.Crouch ? "crouch" : "stand"); crouch = r.Crouch; }
                if (r.KneeStep) events.Add("knee");
                if (r.ArmsCrossed && !events.Contains("x")) events.Add("x");
            }
            return events;
        }
        private static bool In(double t, double a, double b) => t >= a && t < b;

        [Test] public void FullBodyStepsSelectLanesAndReturnToCentre()
        {
            CollectionAssert.AreEqual(new[] { "lane-1", "lane0" }, Play(PlayStyle.FullBody, t => new Body { Dx = In(t, .2, .8) ? -.14f : 0 }, 1.5));
            CollectionAssert.AreEqual(new[] { "lane-1", "lane1", "lane0" }, Play(PlayStyle.FullBody, t => new Body { Dx = In(t, .2, .6) ? -.14f : In(t, .6, 1) ? .14f : 0 }, 1.5));
        }
        [Test] public void OnFootOnlyASideStepChangesLaneNotALean()
        {
            // Shoulders well over to the left (about 20 degrees) with the hips in place: still the centre lane.
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body { Lean = In(t, .2, .8) ? -.09f : 0 }, 1.5));
        }
        [Test] public void InTheCartOnlyALeanTiltsItNotASideStep()
        {
            Func<double, bool> riding = t => true;
            CollectionAssert.AreEqual(new[] { "lane-1", "lane0" }, Play(PlayStyle.FullBody, t => new Body { Lean = In(t, .2, .8) ? -.07f : 0 }, 1.5, riding));
            CollectionAssert.AreEqual(new[] { "lane1", "lane0" }, Play(PlayStyle.FullBody, t => new Body { Lean = In(t, .2, .8) ? .07f : 0 }, 1.5, riding));
            // A whole-body step into the side zone keeps the shoulders over the hips: the cart stays upright.
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body { Dx = In(t, .2, .8) ? -.14f : 0 }, 1.5, riding));
            // A small sway is not a lean.
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body { Lean = In(t, .2, .8) ? -.03f : 0 }, 1.5, riding));
            // Ducking in the cart with a little sideways wobble stays a duck.
            CollectionAssert.AreEqual(new[] { "crouch", "stand" }, Play(PlayStyle.FullBody, t => { bool duck = In(t, .2, 1.2); return new Body { Shoulder = duck ? .1f : 0, Hip = duck ? .04f : 0, Lean = duck ? .03f : 0 }; }, 2, riding));
        }
        [Test] public void BoardingAndLeavingTheCartRereadsTheZone()
        {
            // Standing in the left zone on foot, then boarding upright: the cart reads centre at once, and stepping back on foot reads left again.
            CollectionAssert.AreEqual(new[] { "lane-1", "lane0", "lane-1" }, Play(PlayStyle.FullBody, t => new Body { Dx = t > .2 ? -.14f : 0 }, 2, t => In(t, .7, 1.4)));
            // Leaning in the cart, then leaving it upright: back on foot the hips are centred.
            CollectionAssert.AreEqual(new[] { "lane1", "lane0" }, Play(PlayStyle.FullBody, t => new Body { Lean = .07f }, 1.5, t => t < .7));
        }
        [Test] public void UpperBodyLeansTheSameOnFootAndInTheCart()
        {
            CollectionAssert.AreEqual(new[] { "lane-1", "lane0" }, Play(PlayStyle.UpperBody, t => new Body { Dx = In(t, .2, .8) ? -.10f : 0 }, 1.3, t => true));
        }
        // Half the height change between the shoulders for a shoulder line tilted this many degrees (shoulders .16 apart in aspect units).
        private static float Roll(double degrees) => (float)(.12 * 4 / 3 * Math.Tan(degrees * Math.PI / 180) / 2);
        [Test] public void UpperBodyTiltingTheShouldersChangesLaneOnFootAndInTheCart()
        {
            CollectionAssert.AreEqual(new[] { "lane1", "lane0" }, Play(PlayStyle.UpperBody, t => new Body { Roll = In(t, .2, .8) ? Roll(15) : 0 }, 1.3));
            CollectionAssert.AreEqual(new[] { "lane-1", "lane0" }, Play(PlayStyle.UpperBody, t => new Body { Roll = In(t, .2, .8) ? -Roll(15) : 0 }, 1.3, t => true));
        }
        [Test] public void UpperBodySmallShoulderTiltStaysInTheCentre()
        {
            Assert.IsEmpty(Play(PlayStyle.UpperBody, t => new Body { Roll = In(t, .2, .8) ? Roll(8) : 0 }, 1.3));
        }
        [Test] public void UpperBodyShoulderTiltWhileRaisingOneHandIsNotALean()
        {
            Assert.IsEmpty(Play(PlayStyle.UpperBody, t => new Body { Roll = In(t, .2, .8) ? Roll(15) : 0, WristL = In(t, .15, .85) ? .2f : .6f }, 1.3));
        }
        [Test] public void UpperBodyShoulderTiltFromBigArmPumpsIsNotALean()
        {
            // The shoulder on the side of the raised arm lifts with each pump.
            var events = Play(PlayStyle.UpperBody, t => { int s = (int)(t / .3) % 2; bool on = In(t, .2, 1.8); return new Body { WristL = on ? (s == 0 ? .4f : .62f) : .6f, WristR = on ? (s == 1 ? .4f : .62f) : .6f, Roll = on ? (s == 0 ? Roll(15) : -Roll(15)) : 0 }; }, 2.0);
            Assert.IsFalse(events.Exists(e => e.StartsWith("lane")), string.Join(",", events));
        }
        [Test] public void FullBodyCalibrationWaitsUntilBothKneesAreInView()
        {
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.FullBody);
            for (int i = 0; i < 60; i++) classifier.Update(Frame(new Body { Knees = false }, i / 30.0));
            Assert.IsFalse(classifier.Calibrated, "No calibration without the knees");
            Assert.AreEqual(PoseStatus.Calibrating, classifier.Status); Assert.IsTrue(classifier.KneesMissing); Assert.AreEqual(0f, classifier.CalibrationProgress);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body(), 2 + i / 30.0));
            Assert.IsTrue(classifier.Calibrated); Assert.IsFalse(classifier.KneesMissing);
            // The upper body ignores the legs.
            var upper = new MotionClassifier(new MotionTuning()); upper.SetStyle(PlayStyle.UpperBody);
            for (int i = 0; i < 30; i++) upper.Update(Frame(new Body { Knees = false }, i / 30.0));
            Assert.IsTrue(upper.Calibrated); Assert.IsFalse(upper.KneesMissing);
        }
        [Test] public void UpperBodyCalibratedShoulderTiltIsTheCentre()
        {
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.UpperBody);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body { Legs = false, Roll = Roll(15) }, i / 30.0));
            Assert.AreEqual(PoseStatus.Tracking, classifier.Status);
            for (double t = 0; t < 1; t += 1 / 30.0) Assert.AreEqual(0, classifier.Update(Frame(new Body { Legs = false, Roll = Roll(15) }, 1 + t)).Lane, "The calibrated posture is upright");
            int lane = 0; for (double t = 1; t < 2; t += 1 / 30.0) lane = classifier.Update(Frame(new Body { Legs = false }, 1 + t)).Lane;
            Assert.AreEqual(-1, lane, "Straightening a calibrated tilt is a lean the other way");
        }
        [TestCase(true, 1920, 1080, 1920, 1080)] [TestCase(true, 2560, 1440, 1920, 1080)] [TestCase(true, 1366, 768, 1366, 768)]
        [TestCase(false, 2560, 1440, 1920, 1080)] [TestCase(false, 1920, 1080, 1728, 972)] [TestCase(true, 0, 0, 1920, 1080)]
        public void OutputIsFullHdOrFitsASmallerDisplay(bool fullscreen, int displayWidth, int displayHeight, int width, int height)
        {
            OutputResolution.Choose(fullscreen, displayWidth, displayHeight, out int w, out int h);
            Assert.AreEqual(width, w); Assert.AreEqual(height, h);
        }
        [Test] public void SmallShiftsStayInTheCentreZone()
        {
            // A third of a torso (the old lane line) is a sway, not a move into the side zone.
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body { Dx = In(t, .2, .8) ? -.08f : 0 }, 1.5));
            Assert.IsEmpty(Play(PlayStyle.UpperBody, t => new Body { Dx = In(t, .2, .8) ? -.06f : 0 }, 1.3));
        }
        [Test] public void DipBeforeJumpIsNotASlideAndRepeatedJumpsAllCount()
        {
            CollectionAssert.AreEqual(new[] { "jump" }, Play(PlayStyle.FullBody, t => new Body { Dy = In(t, .2, .3) ? .085f : In(t, .3, .6) ? -.06f : 0, Ankle = In(t, .3, .6) ? .06f : 0 }, 1.5));
            var three = Play(PlayStyle.FullBody, t => { double p = (t - .2) % .5; bool up = t > .2 && t < 1.6 && p < .28; return new Body { Dy = up ? -.06f : 0, Ankle = up ? .06f : 0 }; }, 1.8);
            Assert.AreEqual(3, three.FindAll(e => e == "jump").Count);
            Assert.IsFalse(three.Contains("crouch"));
        }
        [Test] public void KneeBendBeforeJumpIsNotACrouch()
        {
            // 0.25 s knee bend (shoulders down a third of the torso), then take-off: one jump, no crouch.
            CollectionAssert.AreEqual(new[] { "jump" }, Play(PlayStyle.FullBody, t => new Body { Dy = In(t, .2, .45) ? .09f : In(t, .45, .75) ? -.06f : 0, Ankle = In(t, .45, .75) ? .06f : 0 }, 1.5));
            // A deeper wind-up that already confirmed as a crouch is cancelled by the take-off, which still counts. The wind-up
            // bends the knees with the feet on the floor (the crouch is measured from the feet since the distance work); the
            // take-off ends the crouch and counts the jump (in the same frame or the next, either order).
            var windUp = Play(PlayStyle.FullBody, t => new Body { Shoulder = In(t, .2, .55) ? .13f : 0, Hip = In(t, .2, .55) ? .05f : 0, Dy = In(t, .55, .85) ? -.06f : 0, Ankle = In(t, .55, .85) ? .06f : 0 }, 1.5);
            Assert.AreEqual("crouch", windUp[0]); CollectionAssert.AreEquivalent(new[] { "crouch", "jump", "stand" }, windUp);
        }
        [Test] public void HipsThatStayHighAreNotStillInTheAir()
        {
            // The whole body jumps up in the picture and stays there (the camera knocked a little): after a second the player
            // counts as standing again, the baseline follows, and a real jump a while later still counts.
            var events = Play(PlayStyle.FullBody, t => new Body { Dy = t < .2 ? 0 : In(t, 6.5, 6.85) ? -.15f : -.06f }, 7.5);
            Assert.AreEqual(2, events.Count(e => e == "jump"), string.Join(",", events));
        }
        [Test] public void LowHopLandingIsNotACrouch()
        {
            // Hips rise 0.10 torso (under the jump line), then the landing bends well past the crouch line for 0.3 s.
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body { Dy = In(t, .2, .45) ? -.027f : In(t, .45, .75) ? .13f : 0 }, 1.5));
        }
        [Test] public void RealCrouchHeldHalfASecondCountsOnce()
        {
            // Shoulders down half a torso for 0.5 s, the feet on the floor.
            CollectionAssert.AreEqual(new[] { "crouch", "stand" }, Play(PlayStyle.FullBody, t => new Body { Shoulder = In(t, .2, .7) ? .135f : 0, Hip = In(t, .2, .7) ? .05f : 0 }, 1.5));
            // The whole body sliding down the picture, feet and all, is the camera or the player moving, not a crouch.
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body { Dy = In(t, .2, .7) ? .135f : 0 }, 1.5));
        }
        [Test] public void HeldCrouchIsAHeldActionAndAlternatingKneesAreSteps()
        {
            CollectionAssert.AreEqual(new[] { "crouch", "stand" }, Play(PlayStyle.FullBody, t => new Body { Shoulder = In(t, .2, 1.2) ? .12f : 0, Hip = In(t, .2, 1.2) ? .04f : 0 }, 1.6));
            Assert.AreEqual(5, Play(PlayStyle.FullBody, t => { int s = (int)((t - .2) / .3) % 2; bool on = In(t, .2, 1.6); return new Body { KneeL = on && s == 0 ? .09f : 0, KneeR = on && s == 1 ? .09f : 0 }; }, 1.8).Count(e => e == "knee"));
        }
        [Test] public void StandingStillAndJoggingInPlaceTriggerNothing()
        {
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body(), 3));
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => { int s = (int)(t / .3) % 2; return new Body { KneeL = s == 0 ? .025f : 0, KneeR = s == 1 ? .025f : 0 }; }, 3));
        }
        // Arms-up (zoo squeeze note, plan 5-1): both wrists over the head in both styles, one edge per raise.
        [TestCase(PlayStyle.FullBody)][TestCase(PlayStyle.UpperBody)]
        public void ArmsUpIsOneEdgePerRaiseInBothStyles(PlayStyle style)
        {
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(style);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body { Legs = style == PlayStyle.FullBody }, i / 30.0));
            int edges = 0; bool held = false;
            for (double t = 0; t < 2.4; t += 1 / 30.0)
            {
                bool up = In(t, .2, .7) || In(t, 1.4, 1.9);
                var r = classifier.Update(Frame(new Body { Legs = style == PlayStyle.FullBody, WristL = up ? .08f : .6f, WristR = up ? .08f : .6f }, 1 + t));
                if (r.ArmsUpEdge) edges++;
                if (In(t, .5, .6)) held |= r.ArmsUp;
            }
            Assert.AreEqual(2, edges); Assert.IsTrue(held);
            var one = new MotionClassifier(new MotionTuning()); one.SetStyle(style);
            for (int i = 0; i < 30; i++) one.Update(Frame(new Body { Legs = style == PlayStyle.FullBody }, i / 30.0));
            int oneHand = 0;
            for (double t = 0; t < 1.2; t += 1 / 30.0) if (one.Update(Frame(new Body { Legs = style == PlayStyle.FullBody, WristL = In(t, .2, .8) ? .08f : .6f }, 1 + t)).ArmsUpEdge) oneHand++;
            Assert.AreEqual(0, oneHand, "One hand up is a reach, not an arms-up");
        }
        // Hands raised past the top of the picture fade out (full body view): the elbows over the head carry the arms-up.
        [Test] public void HandsLostOffTheTopWithElbowsOverTheHeadReadAsArmsUp()
        {
            // Elbows (13, 14) and wrists (15, 16) placed by height and confidence on the standing body (nose at .25).
            PoseFrame Arms(double time, float elbowY, float elbowVis, float wristY, float wristVis)
            {
                var f = Frame(new Body(), time);
                f.Points[13] = new PoseLandmark { X = .43f, Y = elbowY, Visibility = elbowVis }; f.Points[14] = new PoseLandmark { X = .57f, Y = elbowY, Visibility = elbowVis };
                f.Points[15] = new PoseLandmark { X = .43f, Y = wristY, Visibility = wristVis }; f.Points[16] = new PoseLandmark { X = .57f, Y = wristY, Visibility = wristVis };
                return f;
            }
            MotionClassifier Calibrated()
            {
                var c = new MotionClassifier(new MotionTuning()); c.SetStyle(PlayStyle.FullBody);
                for (int i = 0; i < 30; i++) c.Update(Frame(new Body(), i / 30.0));
                return c;
            }
            // Raise: the hands rise faint toward the top edge, then leave it; the elbows end up over the head.
            var raise = Calibrated(); int edges = 0; bool held = true; double t = 1;
            for (int i = 0; i < 6; i++, t += 1 / 30.0) edges += raise.Update(Arms(t, .3f, .9f, .3f, .5f)).ArmsUpEdge ? 1 : 0;
            for (int i = 0; i < 6; i++, t += 1 / 30.0) edges += raise.Update(Arms(t, .2f, .9f, .12f, .45f)).ArmsUpEdge ? 1 : 0;
            for (int i = 0; i < 20; i++, t += 1 / 30.0) { var r = raise.Update(Arms(t, .18f, .9f, -.03f, .05f)); edges += r.ArmsUpEdge ? 1 : 0; held &= r.ArmsUp; }
            Assert.AreEqual(1, edges); Assert.IsTrue(held, "Held while the hands stay off the top");
            for (int i = 0; i < 10; i++, t += 1 / 30.0) raise.Update(Arms(t, .45f, .9f, .6f, .9f));
            Assert.IsFalse(raise.Reading.ArmsUp, "Arms down releases it");
            // Elbows only at shoulder height with the hands unseen (hands on the head, arms out): not an arms-up.
            var low = Calibrated(); t = 1;
            for (int i = 0; i < 20; i++, t += 1 / 30.0) Assert.IsFalse(low.Update(Arms(t, .34f, .9f, -.03f, .05f)).ArmsUp);
            // Neither the hands nor the elbows seen: nothing.
            var unseen = Calibrated(); t = 1;
            for (int i = 0; i < 20; i++, t += 1 / 30.0) Assert.IsFalse(unseen.Update(Arms(t, .18f, .1f, -.03f, .05f)).ArmsUp);
        }
        [Test] public void UpperBodyUsesLeanHandsDuckAndArmPumps()
        {
            CollectionAssert.AreEqual(new[] { "lane-1", "lane0" }, Play(PlayStyle.UpperBody, t => new Body { Dx = In(t, .2, .8) ? -.10f : 0 }, 1.3));
            // The jump is the T pose: both arms out at shoulder height (plan 5-1).
            CollectionAssert.AreEqual(new[] { "jump" }, Play(PlayStyle.UpperBody, t => In(t, .2, .6) ? new Body { WristL = .36f, WristR = .36f, OutL = .17f, OutR = .17f } : new Body(), 1.2));
            CollectionAssert.DoesNotContain(Play(PlayStyle.UpperBody, t => new Body { WristL = In(t, .2, .6) ? .08f : .6f, WristR = In(t, .2, .6) ? .08f : .6f }, 1.2), "jump", "Both hands up is the arms-up move, not the jump");
            CollectionAssert.DoesNotContain(Play(PlayStyle.UpperBody, t => In(t, .2, .6) ? new Body { WristL = .36f, OutL = .17f } : new Body(), 1.2), "jump", "One arm out is the reach");
            CollectionAssert.AreEqual(new[] { "crouch", "stand" }, Play(PlayStyle.UpperBody, t => new Body { Shoulder = In(t, .2, 1) ? .07f : 0 }, 1.4));
            Assert.AreEqual(0, Play(PlayStyle.UpperBody, t => { int s = (int)(t / .3) % 2; bool on = In(t, .2, 1.8); return new Body { WristL = on ? (s == 0 ? .4f : .62f) : .6f, WristR = on ? (s == 1 ? .4f : .62f) : .6f }; }, 2.0).Count(e => e == "knee"), "Arm swings are steps; the stair exercise is the pull-down (exercise plan 6)");
        }
        [Test] public void UpperBodyTJumpReadsTheElbowsHeldAMoment()
        {
            // In front of a laptop the hands of a T leave the picture (owner 2026-12-02): both elbows out level is the jump.
            Body ElbowT(bool on) => on ? new Body { Elbows = true, ElbowOut = .1f, HandsOff = true } : new Body { Elbows = true, ElbowY = .5f };
            CollectionAssert.AreEqual(new[] { "jump" }, Play(PlayStyle.UpperBody, t => ElbowT(In(t, .2, .7)), 1.2));
            // Passing level for a tenth of a second (an arm on its way up or down) is no jump: the T holds UpperTHoldSeconds.
            CollectionAssert.DoesNotContain(Play(PlayStyle.UpperBody, t => ElbowT(In(t, .2, .3)), 1.0), "jump", "a quick pass");
            // A stretch: arms up, then lowered out to the sides through a T. Within UpperTAfterArmsUpSeconds of arms up it is no jump.
            Body Stretch(double t) => In(t, .2, .7) ? new Body { WristL = .08f, WristR = .08f } : In(t, .7, 1.1) ? new Body { Elbows = true, ElbowOut = .1f, WristL = .36f, WristR = .36f, OutL = .17f, OutR = .17f } : new Body { Elbows = true, ElbowY = .5f };
            CollectionAssert.DoesNotContain(Play(PlayStyle.UpperBody, Stretch, 1.6), "jump", "lowering the arms from overhead");
        }
        [TestCase(PlayStyle.FullBody)] [TestCase(PlayStyle.UpperBody)]
        public void ArmsCrossedInFrontOfTheChestReadAsTheX(PlayStyle style)
        {
            // Wrists swapped past each other at chest height: the X pause gesture (plan 6-7a).
            CollectionAssert.Contains(Play(style, t => In(t, .2, 1.2) ? new Body { WristL = .45f, WristR = .45f, OutL = -.15f, OutR = -.15f } : new Body(), 1.4), "x");
            CollectionAssert.DoesNotContain(Play(style, t => new Body { WristL = .45f, WristR = .45f, OutL = -.05f, OutR = -.05f }, 1.4), "x", "Hands together but not crossed");
            CollectionAssert.DoesNotContain(Play(style, t => In(t, .2, .6) ? new Body { WristL = .36f, WristR = .36f, OutL = .17f, OutR = .17f } : new Body(), 1.2), "x", "The T is not the X");
        }
        [Test] public void UpperBodyArmSwingsThroughAnXDoNotPauseUntilTheyStop()
        {
            // Arms swinging up and down in turn with the wrists crossed over (each frame reads as an X) until 2.5 s, then the X held still.
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.UpperBody);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body { Legs = false }, i / 30.0));
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            var flow = new PauseFlow(); bool crossedWhileSwinging = false; double pausedAt = -1;
            for (double t = 0; t < 6 && !run.Paused; t += 1 / 30.0)
            {
                int s = (int)(t / .3) % 2; bool swing = t < 2.5;
                var body = new Body { Legs = false, OutL = -.15f, OutR = -.15f, WristL = swing ? (s == 0 ? .4f : .55f) : .45f, WristR = swing ? (s == 1 ? .4f : .55f) : .45f };
                var r = classifier.Update(Frame(body, 1 + t));
                if (swing && t > 1) { Assert.IsTrue(classifier.StepsBlockPause, "Arm swings are the upper-body steps"); crossedWhileSwinging |= r.ArmsCrossed; }
                flow.Tick(run, 1 / 30.0, true, true, r.ArmsCrossed, classifier.StepsBlockPause);
                if (run.Paused) pausedAt = t;
            }
            Assert.IsTrue(crossedWhileSwinging, "The swing passes through an X");
            Assert.IsTrue(run.Paused, "Once the arms stop, the held X pauses"); Assert.AreEqual(PauseReason.Gesture, flow.Reason);
            Assert.Greater(pausedAt, 2.5, "No pause while the arms were swinging");
        }
        [Test] public void AReachingArmHoldsTheUpperBodyLane()
        {
            // The shoulder line tilts while one arm reaches out: the lane stays (plan 3-0, 5-1).
            CollectionAssert.DoesNotContain(Play(PlayStyle.UpperBody, t => In(t, .2, 1) ? new Body { Roll = .03f, WristR = .36f, OutR = .17f } : new Body(), 1.4), "lane1");
            CollectionAssert.DoesNotContain(Play(PlayStyle.UpperBody, t => In(t, .2, 1) ? new Body { Roll = -.03f, WristR = .36f, OutR = .17f } : new Body(), 1.4), "lane-1");
            CollectionAssert.Contains(Play(PlayStyle.UpperBody, t => new Body { Dx = In(t, .2, .8) ? -.10f : 0 }, 1.3), "lane-1", "Without a reach the lean still moves");
        }
        [Test] public void SmallArmSwingsAreRunningNotKneeSteps()
        {
            var events = Play(PlayStyle.UpperBody, t => { int s = (int)(t / .3) % 2; bool on = In(t, .2, 1.8); return new Body { WristL = on ? (s == 0 ? .53f : .6f) : .6f, WristR = on ? (s == 1 ? .53f : .6f) : .6f }; }, 2.0);
            CollectionAssert.DoesNotContain(events, "knee");
        }
        // Lifts the left (-1) or right (1) knee during each [from, to) window.
        private static Func<double, Body> KneeLifts(params (double from, double to, int side)[] lifts) => t =>
        {
            var body = new Body();
            foreach (var lift in lifts) if (In(t, lift.from, lift.to)) { if (lift.side < 0) body.KneeL = .09f; else body.KneeR = .09f; }
            return body;
        };
        [Test] public void HoldingOneKneeUpForSecondsIsASingleKneeStep()
        {
            CollectionAssert.AreEqual(new[] { "knee" }, Play(PlayStyle.FullBody, KneeLifts((.2, 3.2, -1)), 3.6));
        }
        [Test] public void AlternatingKneeLiftsAreOneKneeStepEach()
        {
            CollectionAssert.AreEqual(new[] { "knee", "knee", "knee", "knee" }, Play(PlayStyle.FullBody, KneeLifts((.2, .6, -1), (.8, 1.2, 1), (1.4, 1.8, -1), (2.0, 2.4, 1)), 2.8));
        }
        [Test] public void OnTheStairsASmallerKneeLiftIsAStepButNotOffThem()
        {
            // About .18 torsos (a 30 degree lift seen from a high webcam): over StairKneeLift .15, under HighKneeLift .20.
            Func<double, Body> small = t => { var b = new Body(); bool on = In(t, .2, 2.6); int s = (int)((t - .2) / .6) % 2; if (on && In((t - .2) % .6, 0, .4)) { if (s == 0) b.KneeL = .05f; else b.KneeR = .05f; } return b; };
            Assert.AreEqual(4, Play(PlayStyle.FullBody, small, 3, stairs: true).Count(e => e == "knee"));
            Assert.AreEqual(0, Play(PlayStyle.FullBody, small, 3).Count(e => e == "knee"));
            var tuning = new MotionTuning(); Assert.Less(tuning.StairKneeLift, tuning.HighKneeLift);
        }
        [Test] public void LiftingTheSameKneeAgainIsNotANewKneeStep()
        {
            CollectionAssert.AreEqual(new[] { "knee" }, Play(PlayStyle.FullBody, KneeLifts((.2, .6, -1), (.8, 1.2, -1), (1.4, 1.8, -1)), 2.2));
            CollectionAssert.AreEqual(new[] { "knee", "knee" }, Play(PlayStyle.FullBody, KneeLifts((.2, .6, -1), (.8, 1.2, -1), (1.4, 1.8, 1)), 2.2));
        }
        [Test] public void KneeLiftsWhileAirborneAreIgnored()
        {
            CollectionAssert.AreEqual(new[] { "jump" }, Play(PlayStyle.FullBody, t =>
            {
                var body = new Body { Dy = In(t, .2, .3) ? .085f : In(t, .3, .6) ? -.06f : 0, Ankle = In(t, .3, .6) ? .06f : 0 };
                if (In(t, .35, .55)) body.KneeL = .09f;
                return body;
            }, 1.5));
        }
        [Test] public void OnStairsHoppingHighKneesAreKneeStepsAndNeverJumps()
        {
            // The same hop as above while one knee is up: on stairs the jump reading is off, so the knee counts.
            Func<double, Body> hop = t =>
            {
                var body = new Body { Dy = In(t, .2, .3) ? .085f : In(t, .3, .6) ? -.06f : 0, Ankle = In(t, .3, .6) ? .06f : 0 };
                if (In(t, .35, .55)) body.KneeL = .09f;
                return body;
            };
            CollectionAssert.AreEqual(new[] { "knee" }, Play(PlayStyle.FullBody, hop, 1.5, stairs: true));
            // Stepping toward the camera (the whole body rising in the image) while marching keeps counting steps.
            var events = Play(PlayStyle.FullBody, t => { int s = (int)((t - .2) / .3) % 2; bool on = In(t, .2, 1.6);
                return new Body { Dy = on ? -.07f : 0, Ankle = on ? .06f : 0, KneeL = on && s == 0 ? .09f : 0, KneeR = on && s == 1 ? .09f : 0 }; }, 1.8, stairs: true);
            CollectionAssert.DoesNotContain(events, "jump"); Assert.GreaterOrEqual(events.Count(e => e == "knee"), 4);
        }
        [Test] public void ShortDropoutKeepsTrackingAndVanishingWhileDuckingCountsAsDuck()
        {
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.UpperBody);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body { Legs = false }, i / 30.0));
            classifier.Update(new PoseFrame { HasPose = false, Time = 1.1 });
            Assert.AreEqual(PoseStatus.Tracking, classifier.Status, "A brief dropout must not cancel tracking");
            classifier.Update(Frame(new Body { Legs = false }, 1.2));
            // Start ducking, then the body leaves the camera view mid-duck.
            for (int i = 0; i < 4; i++) classifier.Update(Frame(new Body { Legs = false, Shoulder = .04f }, 1.3 + i / 30.0));
            var reading = classifier.Update(new PoseFrame { HasPose = false, Time = 1.5 });
            Assert.IsTrue(reading.Crouch); Assert.AreEqual(PoseStatus.Tracking, classifier.Status);
            reading = classifier.Update(new PoseFrame { HasPose = false, Time = 3.5 });
            Assert.IsFalse(reading.Crouch); Assert.AreEqual(PoseStatus.Searching, classifier.Status);
        }
        [Test] public void SmootherSuppressesJitterButFollowsRealMoves()
        {
            var smoother = new LandmarkSmoother(); var tuning = new MotionTuning();
            var random = new Random(3); double raw = 0, smooth = 0; float last = 0;
            for (int i = 0; i < 90; i++)
            {
                float dx = (float)(random.NextDouble() - .5) * .01f;
                var frame = Frame(new Body { Dx = dx }, i / 30.0); smoother.Apply(frame, tuning);
                if (i > 15) { raw += dx * dx; smooth += Math.Pow(frame.Points[11].X - .44f, 2); }
            }
            Assert.Less(smooth, raw * .5, "Standing jitter should at least halve");
            for (int i = 0; i < 15; i++) { var frame = Frame(new Body { Dx = -.1f }, 3 + i / 30.0); smoother.Apply(frame, tuning); last = frame.Points[11].X; }
            Assert.Less(Math.Abs(last - .34f), .01f, "A real step must arrive within half a second");
        }
        [Test] public void NoisyDucksDoNotLeakIntoLaneOrJump()
        {
            var random = new Random(11);
            float Noise() => (float)(random.NextDouble() - .5f) * .06f;
            // Upper body: ducking sways the shoulders and drops the nose under the raised-hands line.
            var upper = Play(PlayStyle.UpperBody, t => { bool duck = In(t, .2, 1.2); return new Body { Shoulder = duck ? .09f : 0, Dx = duck ? Noise() : 0, WristL = duck ? .45f : .6f, WristR = duck ? .45f : .6f }; }, 2);
            CollectionAssert.AreEqual(new[] { "crouch", "stand" }, upper);
            var full = Play(PlayStyle.FullBody, t => { bool duck = In(t, .2, 1.2); return new Body { Shoulder = duck ? .1f : 0, Hip = duck ? .04f : 0, Dx = duck ? Noise() : 0 }; }, 2);
            CollectionAssert.AreEqual(new[] { "crouch", "stand" }, full);
        }
        [Test] public void OneFrameSwayDoesNotChangeLane()
        {
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body { Dx = In(t, .5, .55) ? -.16f : 0 }, 1.2));
        }
        // Time of the first lane change while the body follows the script (30 fps), or -1.
        private static double FirstLaneChange(MotionTuning tuning, Func<double, Body> script, double seconds)
        {
            var classifier = new MotionClassifier(tuning); classifier.SetStyle(PlayStyle.FullBody);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body(), i / 30.0));
            for (double t = 0; t < seconds; t += 1 / 30.0) if (classifier.Update(Frame(script(t), 1 + t)).Lane != 0) return t;
            return -1;
        }
        [Test] public void AMovingSideStepIsReadAheadOfTheBody()
        {
            // A side step over 0.3 s into the left zone.
            Func<double, Body> step = t => new Body { Dx = -.14f * (float)Math.Max(0, Math.Min(1, (t - .2) / .3)) };
            double predicted = FirstLaneChange(new MotionTuning(), step, 1.5);
            double plain = FirstLaneChange(new MotionTuning { LanePredictSeconds = 0 }, step, 1.5);
            Assert.Greater(predicted, 0); Assert.Greater(plain, 0);
            Assert.Less(predicted, plain - .02, "Reading the lane ahead must change it sooner");
        }
        [Test] public void AFastStepThatStopsShortOfTheZoneKeepsTheCentre()
        {
            // About 0.6 torso lengths aside (the zone starts at 0.65) in 0.1 s, then standing there.
            Assert.IsEmpty(Play(PlayStyle.FullBody, t => new Body { Dx = .12f * (float)Math.Max(0, Math.Min(1, (t - .2) / .1)) }, 1.5));
        }
        [Test] public void SettingsPresetsChangeGraphicsOnlyAndClampKeepsValuesSafe()
        {
            var settings = new UserSettings { MusicVolume = .2f, LaneSensitivity = 1.2f };
            settings.ApplyPreset(QualityPreset.Low);
            Assert.AreEqual(.7f, settings.RenderScale, .001f); Assert.AreEqual(ShadowSetting.Off, settings.Shadows); Assert.IsFalse(settings.AmbientOcclusion); Assert.AreEqual(30, settings.FrameCap);
            Assert.AreEqual(.2f, settings.MusicVolume, .001f); Assert.AreEqual(1.2f, settings.LaneSensitivity, .001f);
            settings.RenderScale = 3; settings.FrameCap = 45; settings.LaneSensitivity = 9; settings.CameraDevice = null; settings.Clamp();
            Assert.AreEqual(1f, settings.RenderScale); Assert.AreEqual(60, settings.FrameCap); Assert.AreEqual(1.4f, settings.LaneSensitivity, .001f); Assert.AreEqual("", settings.CameraDevice);
        }
        [Test] public void LostPoseRecalibratesAfterTimeout()
        {
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.FullBody);
            for (int i = 0; i < 30; i++) classifier.Update(Frame(new Body(), i / 30.0));
            Assert.AreEqual(PoseStatus.Tracking, classifier.Status);
            classifier.Update(new PoseFrame { HasPose = false, Time = 2 }); Assert.AreEqual(PoseStatus.Tracking, classifier.Status, "Grace period");
            classifier.Update(new PoseFrame { HasPose = false, Time = 2.6 }); Assert.AreEqual(PoseStatus.Searching, classifier.Status);
            classifier.Update(new PoseFrame { HasPose = false, Time = 6 });
            classifier.Update(Frame(new Body(), 6.1)); Assert.AreEqual(PoseStatus.Calibrating, classifier.Status);
        }
        // Camera stand-in for PoseTracker: one scripted frame per Tick time.
        private sealed class FakeEstimator : IPoseEstimator
        {
            public Func<double, PoseFrame> Script;
            private double now, taken = -1;
            public PoseStatus Status => PoseStatus.Tracking;
            public string Message => "";
            public UnityEngine.Texture CameraTexture => null;
            public string Diagnostics => "";
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }
            public void Tick(double time) { now = time; }
            public bool TryTakeFrame(PoseFrame target) { if (now == taken) return false; taken = now; target.CopyFrom(Script(now)); return true; }
        }
        [Test] public void TrackerReportsHiddenKneesUntilTheFullBodyCalibrationCompletes()
        {
            var previous = PoseEstimatorRegistry.Factory; bool knees = false;
            var camera = new FakeEstimator { Script = t => Frame(new Body { Knees = knees }, t) };
            PoseEstimatorRegistry.Factory = _ => camera;
            var tracker = new PoseTracker(new PoseGameInput(), new PoseCameraOptions(), new MotionTuning(), () => 0, () => false);
            try
            {
                tracker.SetStyle(PlayStyle.FullBody);
                double t = 0; void Run(double seconds) { for (double end = t + seconds; t < end; t += 1 / 30.0) tracker.Tick(t, false); }
                Run(2); Assert.AreEqual(PoseStatus.Calibrating, tracker.Status); Assert.IsTrue(tracker.KneesMissing);
                knees = true; Run(1.5); Assert.AreEqual(PoseStatus.Tracking, tracker.Status); Assert.IsFalse(tracker.KneesMissing);
            }
            finally { tracker.Dispose(); PoseEstimatorRegistry.Factory = previous; }
        }
        // The calibration screen tells its own measurement from one the classifier takes by itself (owner 2026-12-04): each
        // finished measurement counts one; out of view longer than LostSeconds drops the baseline (Calibrated false), and the
        // classifier's own measurement on the way back counts again, so 다시 하기 no longer keeps it with the short ring.
        [Test] public void TrackerCountsEveryFinishedMeasurementSoTheCalibrationScreenKnowsItsOwn()
        {
            var previous = PoseEstimatorRegistry.Factory; bool person = true;
            var camera = new FakeEstimator { Script = t => person ? Frame(new Body(), t) : new PoseFrame { HasPose = false, Time = t } };
            PoseEstimatorRegistry.Factory = _ => camera;
            var tracker = new PoseTracker(new PoseGameInput(), new PoseCameraOptions(), new MotionTuning(), () => 0, () => false);
            try
            {
                tracker.SetStyle(PlayStyle.FullBody);
                double t = 0; void Run(double seconds) { for (double end = t + seconds; t < end; t += 1 / 30.0) tracker.Tick(t, false); }
                Assert.AreEqual(0, tracker.Calibrations); Assert.IsFalse(tracker.Calibrated);
                Run(1.5); Assert.IsTrue(tracker.Calibrated); Assert.AreEqual(1, tracker.Calibrations);
                int measured = tracker.Calibrations;
                person = false; Run(1); Assert.IsTrue(tracker.Calibrated, "a short loss keeps the baseline");
                person = true; Run(1); Assert.AreEqual(measured, tracker.Calibrations, "and measures nothing");
                person = false; Run(3); Assert.IsFalse(tracker.Calibrated, "out of view longer than LostSeconds");
                person = true; Run(1.5); Assert.IsTrue(tracker.Calibrated); Assert.AreEqual(measured + 1, tracker.Calibrations, "the classifier's own measurement counts");
                tracker.Recalibrate(); Run(1.5); Assert.AreEqual(measured + 2, tracker.Calibrations);
            }
            finally { tracker.Dispose(); PoseEstimatorRegistry.Factory = previous; }
        }
        [Test] public void PoseCommandsStepTowardTheZoneAndUseAbsoluteLeanInTheCart()
        {
            var output = new PoseGameInput(); int lane = 0; bool cart = false;
            var source = new PoseCommandSource(output, () => lane, () => cart); source.Reset(0);
            source.Feed(new MotionReading { Lane = 1 }, 0);
            Assert.IsTrue(output.TryRead(out var command)); Assert.AreEqual(MotionCommand.Right, command); lane = 1;
            source.Feed(new MotionReading { Lane = -1 }, .1);
            Assert.IsTrue(output.TryRead(out command)); Assert.AreEqual(MotionCommand.Left, command);
            Assert.IsTrue(output.TryRead(out command)); Assert.AreEqual(MotionCommand.Left, command); lane = -1;
            cart = true; source.Feed(new MotionReading { Lane = 0 }, .2);
            Assert.IsTrue(output.TryRead(out command)); Assert.AreEqual(MotionCommand.Center, command);
            source.Feed(new MotionReading { Lane = 0, Crouch = true }, .3); source.Feed(new MotionReading { Lane = 0, Crouch = true }, .35);
            Assert.IsTrue(output.TryRead(out command)); Assert.AreEqual(MotionCommand.Crouch, command); Assert.IsFalse(output.TryRead(out _));
        }
        [Test] public void PoseCommandsResyncTheLaneWhenTheZooLockLifts()
        {
            var output = new PoseGameInput(); int lane = 0; bool locked = true;
            var source = new PoseCommandSource(output, () => lane, () => false, () => locked); source.Reset(0);
            // A step to the right inside the zoo's one lane: no lane command (the runner would drop it).
            source.Feed(new MotionReading { Lane = 1 }, 0); source.Feed(new MotionReading { Lane = 1 }, .1);
            Assert.IsFalse(output.TryRead(out _));
            // The lock lifts while the body still stands right: the runner is sent there once.
            locked = false; source.Feed(new MotionReading { Lane = 1 }, .2);
            Assert.IsTrue(output.TryRead(out var command)); Assert.AreEqual(MotionCommand.Right, command); Assert.IsFalse(output.TryRead(out _));
            lane = 1; source.Feed(new MotionReading { Lane = 1 }, .3);
            Assert.IsFalse(output.TryRead(out _), "Standing still after the resync sends nothing more");
            source.Feed(new MotionReading { Lane = -1 }, .4);
            Assert.IsTrue(output.TryRead(out command)); Assert.AreEqual(MotionCommand.Left, command);
            Assert.IsTrue(output.TryRead(out command)); Assert.AreEqual(MotionCommand.Left, command);
            // Standing in the centre zone when the lock lifts on a centred runner sends nothing.
            lane = 0; locked = true; source.Feed(new MotionReading { Lane = 0 }, .5);
            locked = false; source.Feed(new MotionReading { Lane = 0 }, .6);
            Assert.IsFalse(output.TryRead(out _));
        }
        [Test] public void BufferedJumpRunsOnLandingOnlyWhenEnabled()
        {
            var runner = new RunnerController(new RunConfig { InputBufferSeconds = .2f });
            runner.Command(MotionCommand.Jump); for (int i = 0; i < 13; i++) runner.Tick(.05f, 0);
            Assert.Greater(runner.Y, 0f); runner.Command(MotionCommand.Jump);
            for (int i = 0; i < 4 && runner.Y > 0; i++) runner.Tick(.05f, 0);
            for (int i = 0; i < 2; i++) runner.Tick(.05f, 0);
            Assert.Greater(runner.Y, .3f, "The jump pressed just before landing must start on landing");
        }
        [Test] public void CallLastsItsTraitSecondsAndTheShieldIsHeldUntilUsed()
        {
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            Assert.AreEqual("부르는 소리", ItemCatalog.Get(ItemKind.Call).Name);
            run.Items.Activate(ItemKind.Call); Assert.IsTrue(run.CallActive); Assert.AreEqual(6f, run.Items.Remaining(ItemKind.Call), 1e-4);
            run.Tick(6.01f); Assert.IsFalse(run.CallActive);
            var levels = new TraitLevels(); levels.Set(TraitId.Call, 2); run.ApplyTraits(levels.ForRun());
            run.Items.Activate(ItemKind.Call); Assert.AreEqual(10f, run.Items.Remaining(ItemKind.Call), 1e-4, "Call Lv2 lasts longer");
            run.Items.Activate(ItemKind.Shield); run.Tick(100f); Assert.IsTrue(run.Items.IsActive(ItemKind.Shield), "The shield has no timer");
            run.Hit(true); Assert.AreEqual(GameFlowState.Running, run.Flow.State); Assert.AreEqual(0, run.ShieldSaves, "A hit only staggers");
            Assert.IsTrue(run.Items.IsActive(ItemKind.Shield), "The shield waits for the chaser");
        }
        [Test] public void ShieldPushesTheChaserButNotABrokenRail()
        {
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            run.Items.Activate(ItemKind.Shield);
            Assert.IsTrue(run.Slip(SlipSource.Banana)); Assert.AreEqual(0, run.ShieldSaves); Assert.IsTrue(run.Items.IsActive(ItemKind.Shield), "A banana staggers; the shield waits");
            run.Pursuit.Move(-(run.ChaseGap - 1f)); run.Tick(.1f);
            Assert.AreEqual(1, run.ShieldSaves); Assert.IsFalse(run.Items.IsActive(ItemKind.Shield)); Assert.Greater(run.ChaseGap, ChaseTuning.ShieldPush, "Pushed back");
            Assert.AreEqual(GameFlowState.Running, run.Flow.State);
            run.Items.Activate(ItemKind.Shield);
            Assert.IsTrue(run.Fail(CaptureReason.BrokenRail)); Assert.AreEqual(GameFlowState.Caught, run.Flow.State); Assert.AreEqual(CaptureReason.BrokenRail, run.Reason);
            Assert.IsTrue(run.Items.IsActive(ItemKind.Shield), "A broken rail ignores the shield and leaves it unused.");
        }
        [Test] public void LeaderboardRanksByScoreOverallAndPerDay()
        {
            var today = DateTime.Now; var yesterday = today.AddDays(-1);
            var board = new Leaderboard();
            const PlayStyle full = PlayStyle.FullBody; const int mode = (int)full;
            var old = new RankingEntry { Name = "Old", Distance = 300, Score = 1200, ScoreVersion = RunScore.Version, Mode = mode, Ticks = yesterday.Ticks };
            var a = new RankingEntry { Name = "A", Distance = 300, Score = 900, ScoreVersion = RunScore.Version, Mode = mode, Ticks = today.Ticks };
            var b = new RankingEntry { Name = "B", Distance = 500, Score = 500, ScoreVersion = RunScore.Version, Mode = mode, Ticks = today.Ticks + 1 };
            var tie = new RankingEntry { Name = "Tie", Distance = 900, Score = 900, ScoreVersion = RunScore.Version, Mode = mode, Ticks = today.Ticks + 2 };
            Assert.AreEqual(1, board.Add(old)); Assert.AreEqual(2, board.Add(a)); Assert.AreEqual(3, board.Add(b)); Assert.AreEqual(3, board.Add(tie));
            Assert.AreEqual(2, board.RankOf(a, false, full), "Score decides the rank, not distance; a tie goes to the earlier run");
            Assert.AreEqual(4, board.RankOf(b, false, full));
            Assert.AreEqual(1, board.RankOf(a, true, full), "Yesterday's run does not count for today");
            CollectionAssert.AreEqual(new[] { "A", "Tie", "B" }, board.View(true, today, full).ConvertAll(e => e.Name));
        }
        [Test] public void OlderScoreVersionsAreKeptButNotRanked()
        {
            var today = DateTime.Now;
            var board = new Leaderboard();
            const PlayStyle keys = PlayStyle.Keyboard;
            var legacy = new RankingEntry { Name = "Legacy", Distance = 5000, Score = 50000, Style = "키보드", Ticks = today.Ticks };
            var current = new RankingEntry { Name = "Now", Distance = 100, Score = 120, ScoreVersion = RunScore.Version, Mode = (int)keys, Ticks = today.Ticks + 1 };
            board.Load(new[] { legacy, current });
            Assert.AreEqual(1, legacy.ScoreVersion, "Records saved before the version field load as version 1");
            Assert.AreEqual(2, board.All.Count, "Older records are not deleted");
            CollectionAssert.AreEqual(new[] { "Now" }, board.View(false, today, keys).ConvertAll(e => e.Name));
            CollectionAssert.AreEqual(new[] { "Now" }, board.View(true, today, keys).ConvertAll(e => e.Name));
            Assert.AreEqual(0, board.RankOf(legacy, false, keys)); Assert.AreEqual(1, board.RankOf(current, false, keys));
            Assert.AreEqual(0, board.Add(new RankingEntry { Name = "Old", Score = 99999, ScoreVersion = 1, Mode = (int)keys, Ticks = today.Ticks + 2 }));
            Assert.AreEqual(1, board.Add(new RankingEntry { Name = "Best", Score = 121, ScoreVersion = RunScore.Version, Mode = (int)keys, Ticks = today.Ticks + 3 }));
        }
        [Test] public void BestScoreIsPerPlayStyleAndIgnoresOlderVersions()
        {
            var board = new Leaderboard(); long t = DateTime.Now.Ticks;
            board.Add(new RankingEntry { Name = "A", Score = 900, ScoreVersion = RunScore.Version, Style = "전신", Ticks = t });
            board.Add(new RankingEntry { Name = "B", Score = 1500, ScoreVersion = RunScore.Version, Style = "전신", Ticks = t + 1 });
            board.Add(new RankingEntry { Name = "A", Score = 700, ScoreVersion = RunScore.Version, Style = "키보드", Ticks = t + 2 });
            board.Add(new RankingEntry { Name = "A", Score = 99999, ScoreVersion = 1, Style = "전신", Ticks = t + 3 });
            Assert.AreEqual(1500, board.BestScore("전신")); Assert.AreEqual(900, board.BestScore("전신", "A"));
            Assert.AreEqual(700, board.BestScore("키보드")); Assert.AreEqual(0, board.BestScore("상체"));
        }
        [Test] public void PlayerStorePersistsRecordsAndStats()
        {
            string root = Path.Combine(Path.GetTempPath(), "muhanok-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new PlayerProgressStore(root);
                long now = DateTime.Now.Ticks;
                Assert.AreEqual(1, store.Record(new RankingEntry { Name = "탈옥왕", Distance = 120, Score = 120, ScoreVersion = RunScore.Version, Mode = (int)PlayStyle.UpperBody, Kcal = 12.5, Ticks = now }, 12.5));
                Assert.AreEqual(1, store.Record(new RankingEntry { Name = "탈옥왕", Distance = 340, Score = 340, ScoreVersion = RunScore.Version, Mode = (int)PlayStyle.UpperBody, Kcal = 30, Ticks = now + 1 }, 30));
                var reopened = new PlayerProgressStore(root);
                CollectionAssert.AreEqual(new[] { 340f, 120f }, new List<RankingEntry>(reopened.Board.All).ConvertAll(e => e.Distance));
                Assert.AreEqual(2, reopened.Stats.Runs); Assert.AreEqual(460, reopened.Stats.TotalDistance, .01f);
                Assert.AreEqual(42.5, reopened.Stats.TotalKcal, .01); Assert.GreaterOrEqual(reopened.Stats.BestDistance, 340);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
        [Test] public void AbandoningARunReturnsToTitleWithoutAResult()
        {
            var flow = new GameFlowController();
            flow.Transition(GameFlowState.TitleIdle); flow.Transition(GameFlowState.LoadingIntro); flow.Transition(GameFlowState.Running);
            Assert.IsTrue(flow.Transition(GameFlowState.Retry)); Assert.IsTrue(flow.Transition(GameFlowState.TitleIdle));
        }
    }
}

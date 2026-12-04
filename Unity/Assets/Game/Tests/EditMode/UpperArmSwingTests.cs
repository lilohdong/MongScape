using System;
using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // QA 2026-12-04 (tutorial, upper body, easy): swinging the arms alone passed the jump and crouch steps. Running in place
    // with the upper body is the arm swing; it must never read a jump (T), a crouch or a reach, under either judging, at a
    // laptop or at a webcam, also when the arm coming up flares out to the side. A real T or duck in the swing still reads.
    public sealed class UpperArmSwingTests
    {
        private struct Counts { public int Jumps, Crouches, Reaches; }

        // 3 s standing, then 30 s of arm swing; scene "+T" holds a T for .8 s at 12 s, "+duck" ducks for 1 s at 12 s.
        private static Counts Run(MotionTuning tuning, bool laptop, bool sloppy, string extra)
        {
            var classifier = new MotionClassifier(tuning); classifier.SetStyle(PlayStyle.UpperBody);
            var smoother = new LandmarkSmoother(); var frame = new PoseFrame(); var counts = new Counts();
            bool crouched = false; int reach = 0;
            for (int i = 0; i < 33 * 30; i++)
            {
                double t = i / 30.0;
                bool tpose = extra == "T" && t >= 12 && t < 12.8; float bend = extra == "duck" && t >= 12 && t < 13 ? (laptop ? 1.7f : 1f) : 0f;
                frame.CopyFrom(AuditBody(t, laptop, t >= 3, 0, 1, tpose, bend, sloppy));
                smoother.Apply(frame, tuning); var read = classifier.Update(frame);
                if (!classifier.Calibrated) continue;
                if (read.JumpEdge) counts.Jumps++;
                if (read.Crouch && !crouched) counts.Crouches++; crouched = read.Crouch;
                if (read.Reach != 0 && reach == 0) counts.Reaches++; reach = read.Reach;
            }
            return counts;
        }

        [Test] public void ArmSwingReadsNoJumpCrouchOrReach([Values(Judging.Normal, Judging.Easy)] Judging judging, [Values(false, true)] bool laptop, [Values(false, true)] bool sloppy)
        {
            var counts = Run(new MotionTuning().ForJudging(judging), laptop, sloppy, "");
            Assert.AreEqual(0, counts.Jumps, "jumps"); Assert.AreEqual(0, counts.Crouches, "crouches"); Assert.AreEqual(0, counts.Reaches, "reaches");
        }

        [Test] public void TInTheSwingStillJumps([Values(Judging.Normal, Judging.Easy)] Judging judging, [Values(false, true)] bool laptop, [Values(false, true)] bool sloppy)
        {
            var counts = Run(new MotionTuning().ForJudging(judging), laptop, sloppy, "T");
            Assert.AreEqual(1, counts.Jumps, "jumps"); Assert.AreEqual(0, counts.Crouches, "crouches");
        }

        [Test] public void DuckInTheSwingStillCrouches([Values(Judging.Normal, Judging.Easy)] Judging judging, [Values(false, true)] bool sloppy)
        {
            var counts = Run(new MotionTuning().ForJudging(judging), false, sloppy, "duck");
            Assert.AreEqual(1, counts.Crouches, "crouches"); Assert.AreEqual(0, counts.Jumps, "jumps");
        }

        // The tutorial audit's fake upper body (RuntimeTutorialAudit, local): standing 3 s, then the arm swing (1.2 Hz) for 30 s.
        private static PoseFrame AuditBody(double t, bool compact, bool swing, float phase, float amp, bool tpose = false, float bend = 0, bool sloppy = false)
        {
            float scale = compact ? 1.71f : 1f, cx = .5f, cy = compact ? .55f : .5f, aspect = 16f / 9f;
            var b = new (float x, float y)[33];
            void S(int i, float x, float y) => b[i] = (x, y);
            S(0, 0, -.22f); S(1, -.02f, -.25f); S(2, -.035f, -.25f); S(3, -.05f, -.25f); S(4, .02f, -.25f); S(5, .035f, -.25f); S(6, .05f, -.25f);
            S(7, -.075f, -.23f); S(8, .075f, -.23f); S(9, -.025f, -.19f); S(10, .025f, -.19f); S(11, -.18f, 0); S(12, .18f, 0);
            for (int side = -1; side <= 1; side += 2)
            {
                float shx = .18f * side; (float, float) E(float ox, float oy) => (shx + ox * side, oy);
                (float x, float y) el, wr;
                if (tpose) { el = E(compact ? .22f : .30f, 0); wr = E(compact ? .40f : .57f, -.01f); }
                else if (!swing) { el = E(.02f, .28f); wr = E(.03f, .53f); }
                else
                {
                    float sn = (float)Math.Sin(t * Math.PI * 2 * 1.2 + phase) * side * amp;
                    if (compact) { el = E(.08f, .20f + .05f * sn); wr = E(.04f, .27f + .12f * sn); }
                    else { el = E(.03f, .26f + .07f * sn); wr = E(.06f, .40f + .17f * sn); }
                    // Sloppy: the arm coming up flares out to the side and up (elbow out to shoulder height), the shoulder dips.
                    if (sloppy) { float k = Math.Max(0f, -sn); el = (el.x + side * .14f * k, el.y - .24f * k); wr = (wr.x + side * .22f * k, wr.y - .30f * k); }
                }
                int ei = side < 0 ? 13 : 14, wi = side < 0 ? 15 : 16;
                b[ei] = el; b[wi] = wr;
            }
            var lw = b[15]; var rw = b[16];
            S(17, lw.x - .02f, lw.y + .05f); S(18, rw.x + .02f, rw.y + .05f); S(19, lw.x, lw.y + .06f); S(20, rw.x, rw.y + .06f); S(21, lw.x + .02f, lw.y + .04f); S(22, rw.x - .02f, rw.y + .04f);
            S(23, -.10f, .52f); S(24, .10f, .52f); S(25, -.10f, .97f); S(26, .10f, .97f); S(27, -.10f, 1.40f); S(28, .10f, 1.40f);
            S(29, -.11f, 1.43f); S(30, .11f, 1.43f); S(31, -.08f, 1.47f); S(32, .08f, 1.47f);
            if (bend > 0) for (int i = 0; i <= 22; i++) b[i].y += (i <= 10 ? .2f : .16f) * bend;
            if (sloppy && swing) { float dip = .06f * (float)Math.Abs(Math.Sin(t * Math.PI * 2 * 1.2)); for (int i = 0; i <= 22; i++) b[i].y += dip; }
            var f = new PoseFrame { HasPose = true, Time = t, Aspect = aspect };
            for (int i = 0; i < 33; i++)
            {
                float X = cx + b[i].x * scale / aspect, Y = cy + b[i].y * scale; bool inside = X >= 0 && X <= 1 && Y >= 0 && Y <= 1;
                f.Points[i] = new PoseLandmark { X = X, Y = Y, Visibility = inside ? .95f : .1f };
            }
            return f;
        }
    }
}

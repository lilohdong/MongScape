using System;
using System.Collections.Generic;
using Mongscape.Domain;

namespace Mongscape.Tests
{
    // Knee lifts on the stairs (owner 2026-12-04, at the expo): people lift the knee straight ahead, fast and bouncing like a
    // run, and that was not read; lifted out to the side it was. The same stick person and webcam as the matrix, aimed at the
    // middle of the body from 0.9 to 1.6 m high, lifting the knee straight ahead (Forward) or out to the side (Splay), slowly
    // (Slow) or fast with a hop and the standing knee giving at each landing (Bouncy), the thigh 30 to 75 degrees up.
    // The other moves are what must never climb a stair: standing, squatting, jumping, swaying, turning the body, walking
    // in place or about, bending the knees in turn and raising the heels.
    public static partial class SyntheticPoseMatrix
    {
        public enum StairMove { KneeLift, Stand, Crouch, Jump, Sway, Twist, WalkInPlace, WalkAround, KneeBend, HeelRaise }
        public enum LiftStyle { Forward, Splay }
        public enum StairBeat { Slow, Bouncy }

        public sealed class StairCase
        {
            public string Name;
            public StairMove Move;
            public LiftStyle Style;
            public StairBeat Beat;
            public float CamHeight, Angle, Height = 1.7f, Distance = 2.5f;
            public int Seed;
        }

        // A built stair recording: the stairs are on from StairsFrom; each lift is one (start, end) window.
        public sealed class StairRun
        {
            public PoseRecording Recording;
            public double StairsFrom, End;
            public readonly List<(double Start, double End)> Lifts = new List<(double, double)>();
        }

        public static readonly float[] StairCamHeights = { .9f, 1.1f, 1.3f, 1.6f };
        public static readonly float[] StairAngles = { 30, 45, 60, 75 };
        private static readonly float[] StairBodies = { 1.55f, 1.7f, 1.85f };

        public static List<StairCase> StairCases()
        {
            var cases = new List<StairCase>(); int n = 0;
            foreach (LiftStyle style in Enum.GetValues(typeof(LiftStyle)))
                foreach (StairBeat beat in Enum.GetValues(typeof(StairBeat)))
                    foreach (float cam in StairCamHeights)
                        foreach (float angle in StairAngles)
                            for (int body = 0; body < StairBodies.Length; body++)
                            {
                                var c = new StairCase { Move = StairMove.KneeLift, Style = style, Beat = beat, CamHeight = cam, Angle = angle, Height = StairBodies[body], Distance = body == 1 ? 3f : 2.5f, Seed = 7000 + n++ };
                                c.Name = StairName(c); cases.Add(c);
                            }
            foreach (StairMove move in Enum.GetValues(typeof(StairMove)))
            {
                if (move == StairMove.KneeLift) continue;
                foreach (float cam in StairCamHeights)
                    for (int body = 0; body < StairBodies.Length; body++)
                    {
                        var c = new StairCase { Move = move, CamHeight = cam, Height = StairBodies[body], Distance = body == 1 ? 3f : 2.5f, Seed = 8000 + n++ };
                        c.Name = StairName(c); cases.Add(c);
                    }
            }
            return cases;
        }

        private static string StairName(StairCase c) => "stair-" + c.Move.ToString().ToLowerInvariant()
            + (c.Move == StairMove.KneeLift ? "-" + c.Style.ToString().ToLowerInvariant() + "-" + c.Beat.ToString().ToLowerInvariant() + "-" + (int)c.Angle + "deg" : "")
            + "-cam" + ((int)Math.Round(c.CamHeight * 100)) + "-" + (int)Math.Round(c.Height * 100) + "cm-" + ((int)Math.Round(c.Distance * 10)).ToString("00");

        public static StairRun BuildStair(StairCase c)
        {
            var random = new Random(c.Seed);
            var run = new StairRun();
            double start = CalibrationSeconds + 1;
            run.StairsFrom = start - .5;
            var tl = new Timeline();
            float k = c.Height / 1.7f;
            double t = start, seconds = 10;
            switch (c.Move)
            {
                case StairMove.KneeLift:
                    {
                        bool bouncy = c.Beat == StairBeat.Bouncy;
                        // Slow: about 80 lifts a minute, each knee held up a moment. Bouncy: 150 a minute like running in
                        // place, a hop over each lift and the standing knee giving about 20 degrees at each landing.
                        double period = bouncy ? .4 : .75;
                        float asym = (float)(random.NextDouble() * .2 - .1);
                        int i = 0;
                        for (double at = t; at + period <= t + seconds; at += period * (1 + .04 * Gauss(random)), i++)
                        {
                            bool left = i % 2 == 0;
                            float angle = c.Angle * (1 + (left ? asym : -asym)) * (1 + .06f * Gauss(random));
                            double len = period;
                            float splay = c.Style == LiftStyle.Splay ? 40 : 0;
                            tl.Add(at, len, (lt, p) =>
                            {
                                double u = lt / len;
                                float e = bouncy ? (float)Math.Sin(Math.PI * u) : Envelope(lt, len * .35, len * .2, len * .35);
                                // The shin hangs about straight down under a slow lift; a running lift tucks the heel under.
                                float thigh = angle * e, flex = thigh * (bouncy ? 1.3f : 1.05f);
                                if (left) { p.ThighL = thigh; p.KneeFlexL = flex; p.SplayL = splay; } else { p.ThighR = thigh; p.KneeFlexR = flex; p.SplayR = splay; }
                                if (bouncy)
                                {
                                    // Off the floor in the middle of the lift, landing at its ends on a giving knee.
                                    p.Lift += .045f * k * (float)Math.Max(0, Math.Sin(Math.PI * (u - .2) / .6));
                                    p.Squat += 20 * (float)Math.Max(0, Math.Cos(Math.PI * u / .25)) + 20 * (float)Math.Max(0, Math.Cos(Math.PI * (1 - u) / .25));
                                    float swing = (float)Math.Sin(Math.PI * (u + (left ? 0 : 1))) * .8f; p.SwingL += swing; p.SwingR -= swing;
                                }
                            });
                            run.Lifts.Add((at, at + len));
                        }
                        break;
                    }
                case StairMove.Stand: break;
                case StairMove.Crouch:
                    t += Crouch(tl, t, 70, 35, .9, .8, .7) + 1.2;
                    t += Crouch(tl, t, 110, 40, .5, 1.0, .5) + 1.2;
                    Crouch(tl, t, 90, 30, .25, .6, .25);
                    break;
                case StairMove.Jump:
                    t += Jump(tl, t, .06f * c.Height, 25, 15) + 1.2;
                    t += Jump(tl, t, .18f * c.Height, 35, 40) + 1.2;
                    t += Jump(tl, t, .12f * c.Height, 30, 25) + .5;
                    Jump(tl, t, .12f * c.Height, 30, 60);
                    break;
                case StairMove.Sway:
                    tl.Add(t, seconds, (lt, p) => { float s = (float)Math.Sin(2 * Math.PI * .6 * lt); p.X += .08f * k * s; p.SideLean += 7 * s; });
                    break;
                case StairMove.Twist:
                    tl.Add(t, seconds, (lt, p) => { p.Yaw += 28 * (float)Math.Sin(2 * Math.PI * .7 * lt); });
                    break;
                case StairMove.WalkInPlace: Run(tl, t, seconds, SpecOf(Gait.Walk).Scaled(random, .1f), c.Height, random); break;
                case StairMove.WalkAround:
                    // Walking a metre toward the camera and back, the legs stepping and the arms swinging.
                    Run(tl, t, seconds, SpecOf(Gait.Walk).Scaled(random, .1f), c.Height, random);
                    tl.Add(t, seconds, (lt, p) => { p.Z -= .5f * (float)(1 - Math.Cos(2 * Math.PI * lt / 5)); });
                    break;
                case StairMove.KneeBend: Run(tl, t, seconds, SpecOf(Gait.KneeBend).Scaled(random, .1f), c.Height, random); break;
                case StairMove.HeelRaise: Run(tl, t, seconds, SpecOf(Gait.HeelRaise).Scaled(random, .1f), c.Height, random); break;
            }
            double end = start + seconds + 1.5;
            Alive(tl, end, random, .5f);
            run.End = end;

            var rec = new PoseRecording();
            rec.Meta["source"] = PoseRecording.SourceSynthetic;
            rec.Meta["style"] = PlayStyle.FullBody.ToString();
            rec.Meta["camera"] = "640x480@30";
            rec.Meta["model"] = "synthetic-3d";
            rec.Meta["person"] = "script";
            rec.Meta["note"] = "계단 무릎 합성 " + c.Name + ": 3D 막대 몸을 핀홀 카메라로 투영. 실제 인식 정확도가 아님";
            var body = new Body(c.Height);
            // Aimed at the middle of the body.
            var cam = new Cam { Height = c.CamHeight, Pitch = (float)Math.Atan2(.5f * c.Height - c.CamHeight, c.Distance) };
            var noise = new Noise { ZRandom = new Random(c.Seed * 7 + 1) };
            for (int f = 0; f * (1 / Fps) < end; f++)
            {
                double time = f / Fps;
                var p = new Pose { Z = c.Distance, Height = body.H };
                foreach (var move in tl.Moves) move(time, p);
                rec.Frames.Add(Frame(p, body, cam, time, .006f, random, noise, out _, out _));
            }
            run.Recording = rec;
            return run;
        }
    }
}

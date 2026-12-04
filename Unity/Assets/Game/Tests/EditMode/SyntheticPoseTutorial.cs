using System;
using System.Collections.Generic;
using Mongscape.Domain;

namespace Mongscape.Tests
{
    // The full-body tutorial chapters 1 to 3 played through in order (owner 2026-12-04: does the X pause, now open in every
    // tutorial step, start by itself?): running in place, side steps and leans (lane, banana, fork, rail), jump, crouch,
    // the rescue's one-arm reach to each wall, the zoo run with a fence jump, arms up under the bars (and down again), the
    // reach toward the cage, knee lifts on the stairs, the long hide crouch, standing under the alarm, the laser jump and
    // duck, and a sprint. No X anywhere: every X reading here is a false one.
    public static partial class SyntheticPoseMatrix
    {
        private static Timeline TutorialMoves(Case c, Random random, double start)
        {
            var tl = new Timeline();
            float tempo = c.Tempo, h = c.Height;
            double t = start;
            // Chapter 1: running in place, lane, jump, crouch.
            var jog = SpecOf(Gait.Jog).Scaled(random, .1f);
            int spm = Run(tl, t, 8, jog, h, random); tl.Label(PoseAction.Run, t, t + 8, spm); t += 8 + 1;
            t += SideStep(tl, t, -.3f * h, 1.0 * tempo) + 1;
            t += SideStep(tl, t, .3f * h, 1.0 * tempo) + 1;
            t += Jump(tl, t, .14f * h, 30, 30) + 1.2;
            t += Crouch(tl, t, 90, 35, .4 * tempo, .9 * tempo, .4 * tempo) + 1.2;
            // The rescue: one arm out sideways to each wall, the other hanging.
            t += Reach(tl, t, true, 90, 0, tempo) + 1;
            t += Reach(tl, t, false, 90, 0, tempo) + 1;
            // Banana and fork: side steps; the rail: a lean to the right.
            t += SideStep(tl, t, .3f * h, .8 * tempo) + .8;
            t += Lean(tl, t, 15, tempo) + .8;
            t += Lean(tl, t, -15, tempo) + 1;
            // Chapter 2: the zoo run, a fence jump while running, arms up under the bars, the reach toward the cage.
            spm = Run(tl, t, 6, jog, h, random); tl.Label(PoseAction.Run, t, t + 6, spm); t += 6;
            t += Jump(tl, t, .15f * h, 30, 30) + .6;
            for (int i = 0; i < 2; i++)
            {
                double rise = .35 * tempo, hold = .8 * tempo;
                tl.Add(t, rise * 2 + hold, (lt, p) => { float e = Envelope(lt, rise, hold, rise); p.UpL += e; p.UpR += e; });
                tl.Label(PoseAction.ArmsUp, t, t + rise + hold);
                t += rise * 2 + hold + 1.2;
            }
            t += Reach(tl, t, false, 60, 60, tempo) + 1;
            t += Reach(tl, t, true, 60, 60, tempo) + 1;
            // Chapter 3: knee lifts on the stairs, the long hide, the alarm (standing), the laser (jump, then duck), a sprint.
            var knees = SpecOf(Gait.HighKnee).Scaled(random, .1f);
            spm = Run(tl, t, 8, knees, h, random); tl.Label(PoseAction.Knee, t, t + 8, (int)Math.Round(spm * 8 / 60.0)); tl.Label(PoseAction.Stairs, t, t + 8); t += 8 + 1;
            t += Crouch(tl, t, 100, 40, .4 * tempo, 3.0, .4 * tempo) + 1;
            tl.Label(PoseAction.Stand, t, t + 2); t += 2.5;
            t += Jump(tl, t, .14f * h, 30, 30) + .5;
            t += Crouch(tl, t, 90, 35, .3, .8, .3) + 1;
            var sprint = SpecOf(Gait.Sprint).Scaled(random, .1f);
            spm = Run(tl, t, 6, sprint, h, random); tl.Label(PoseAction.Sprint, t, t + 6, spm); t += 6 + 2;
            tl.End = t;
            return tl;
        }
        // One arm out to its side (abduction, degrees) and a little forward (flex), the other hanging, held for a second.
        private static double Reach(Timeline tl, double start, bool right, float abd, float flex, double tempo)
        {
            double rise = .35 * tempo, hold = 1.0 * tempo;
            tl.Add(start, rise * 2 + hold, (t, p) =>
            {
                float e = Envelope(t, rise, hold, rise);
                p.ArmW = Math.Max(p.ArmW, e);
                if (right) { p.AbdR = abd * e + 6; p.FlexR = flex * e; p.ElbowR = 10; p.AbdL = 6; p.ElbowL = 12; }
                else { p.AbdL = abd * e + 6; p.FlexL = flex * e; p.ElbowL = 10; p.AbdR = 6; p.ElbowR = 12; }
            });
            return rise * 2 + hold;
        }
        // The trunk leaned sideways (degrees, positive to the right) and back.
        private static double Lean(Timeline tl, double start, float degrees, double tempo)
        {
            double rise = .3 * tempo, hold = .9 * tempo;
            tl.Add(start, rise * 2 + hold, (t, p) => { p.SideLean += degrees * Envelope(t, rise, hold, rise); });
            return rise * 2 + hold;
        }
        // The tutorial run set: heights 130 to 190 cm at readable distances, still or wandering, all three camera set-ups,
        // fast, normal and slow moves, centred or toward the edge.
        public static List<Case> TutorialCases()
        {
            var list = new List<Case>();
            float[] heights = { 1.30f, 1.50f, 1.70f, 1.90f }, distances = { 1.8f, 2.6f, 3.6f }, tempos = { .8f, 1f, 1.25f };
            int n = 0;
            foreach (var hh in heights) foreach (var d in distances) foreach (var m in new[] { Motion.Still, Motion.Wander })
                        foreach (CameraSetup cam in Enum.GetValues(typeof(CameraSetup))) foreach (var tempo in tempos)
                            {
                                var c = new Case { Script = Script.Tutorial, Height = hh, Distance = d, Motion = m, Camera = cam, Tempo = tempo,
                                    Placement = n % 4 == 3 ? Placement.Edge : Placement.Centre, Seed = 9100 + n };
                                c.Name = "tutorial-" + c.Axis("height") + "-" + c.Axis("distance") + "-" + m + "-" + cam + "-" + c.Axis("tempo") + "-" + c.Placement;
                                list.Add(c); n++;
                            }
            return list;
        }
    }
}

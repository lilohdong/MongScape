using System;
using System.Collections.Generic;
using Mongscape.Domain;

namespace Mongscape.Tests
{
    // Upper-body set (2026-12-02, the elbow T jump and reach): the same stick person, seated in front of a laptop or a webcam
    // further away, doing each upper-body move and each non-move a few times. Each trial is labelled with its kind so a
    // harness can count what the classifier read in it (the T jump, the reach, arms up, the X, a lane, a duck, steps).
    public static partial class SyntheticPoseMatrix
    {
        public sealed class UpperCase
        {
            public string Name;
            public float Height, Distance, HFov, CamOffset;
            public float AspectRatio = 4f / 3f;
            public bool Laptop;
            public int Seed;
        }
        public sealed class UpperTrial { public string Kind; public double Start, End; public bool Stairs; }

        public static readonly string[] UpperKinds =
        {
            "T", "W", "ReachL", "ReachR", "ArmsUp", "PullDown", "PullDownNoStairs", "Swing", "Cross", "LeanL", "LeanR", "Duck",
            "Stretch", "HeadHands", "ArmFold", "Scratch", "Still",
        };

        // Laptop: 45 to 75 cm, 60 to 78 degrees across, the camera at eye level or a little under it. Normal: a webcam 1 to
        // 1.6 m away. Heights 155 to 185 cm (shoulders 34 to 41 cm, arms 50 to 59 cm).
        public static List<UpperCase> UpperCases(bool laptop)
        {
            var list = new List<UpperCase>();
            float[] heights = { 1.55f, 1.70f, 1.85f };
            float[] dists = laptop ? new[] { .45f, .60f, .75f } : new[] { 1.0f, 1.3f, 1.6f };
            float[] fovs = laptop ? new[] { 60f, 70f, 78f } : new[] { 60f, 70f };
            float[] offsets = { 0f, -.12f };
            int n = 0;
            foreach (var h in heights) foreach (var d in dists) foreach (var f in fovs) foreach (var o in offsets)
                    {
                        var c = new UpperCase { Height = h, Distance = d, HFov = f, CamOffset = o, Laptop = laptop, Seed = (laptop ? 7000 : 8000) + n++ };
                        c.Name = (laptop ? "laptop" : "normal") + "-" + (int)Math.Round(h * 100) + "-" + (int)Math.Round(d * 100) + "cm-" + f + "deg-" + (o == 0 ? "eye" : "below");
                        list.Add(c);
                    }
            return list;
        }

        private sealed class UpperMove { public double Start, Length; public Action<double, Pose> Apply; }

        public static List<PoseFrame> BuildUpper(UpperCase c, out List<UpperTrial> trials)
        {
            var random = new Random(c.Seed);
            var body = new Body(c.Height);
            float aspect = c.AspectRatio;
            var cam = new Cam { Aspect = aspect, Upper = true };
            cam.Focal = aspect * .5 / Math.Tan(c.HFov * Math.PI / 360);
            // Camera at the eyes' height (or under it), turned so the shoulders sit a little under the middle of the picture
            // (players tilt the screen until they see themselves in the calibration frame).
            var rest = new Pose { Z = c.Distance, Height = c.Height };
            var j0 = Joints(rest, body);
            float eye = j0[PoseJoint.Nose].Y + .02f * c.Height;
            cam.Height = eye + c.CamOffset;
            float shY = (j0[PoseJoint.LeftShoulder].Y + j0[PoseJoint.RightShoulder].Y) * .5f, shZ = j0[PoseJoint.LeftShoulder].Z;
            double phi = Math.Atan2(shY - cam.Height, shZ);
            cam.Pitch = (float)(phi - Math.Atan(-(c.Laptop ? .07 : .02) / cam.Focal));

            var moves = new List<UpperMove>();
            trials = new List<UpperTrial>();
            var kinds = new List<string>();
            foreach (var k in UpperKinds) for (int i = 0; i < 4; i++) kinds.Add(k);
            for (int i = kinds.Count - 1; i > 0; i--) { int r = random.Next(i + 1); var x = kinds[i]; kinds[i] = kinds[r]; kinds[r] = x; }
            double t = CalibrationSeconds + 1;
            float R(double a, double b) => (float)(a + (b - a) * random.NextDouble());
            foreach (var kind in kinds)
            {
                double len = AddUpper(moves, kind, t, R);
                trials.Add(new UpperTrial { Kind = kind, Start = t, End = t + len, Stairs = kind == "PullDown" });
                t += len + R(1.6, 2.3);
            }
            double end = t + 1;
            double sway = .18 + random.NextDouble() * .12, breath = .22 + random.NextDouble() * .08, phase = random.NextDouble() * 6;
            var noise = new Noise();
            var frames = new List<PoseFrame>();
            for (int f = 0; f / Fps < end; f++)
            {
                double time = f / Fps;
                // Seated rest: hands on the desk in front, elbows bent.
                var p = new Pose { Z = c.Distance, Height = c.Height, ArmW = 1, AbdL = 6, AbdR = 6, FlexL = 25, FlexR = 25, ElbowL = 65, ElbowR = 65 };
                p.X += .012f * (float)Math.Sin(2 * Math.PI * sway * time + phase);
                p.SideLean += 1.2f * (float)Math.Sin(2 * Math.PI * sway * time + phase + 1);
                p.Breath += .004f * (float)Math.Sin(2 * Math.PI * breath * time);
                p.Nod += 3f * (float)Math.Sin(2 * Math.PI * .13 * time + phase);
                foreach (var m in moves) if (time >= m.Start && time < m.Start + m.Length) m.Apply(time - m.Start, p);
                frames.Add(Frame(p, body, cam, time, .006f, random, noise, out _, out _));
            }
            return frames;
        }

        // Shoulder width as a share of the picture width at rest (the first frame two seconds in with a body).
        public static float UpperShoulderShare(List<PoseFrame> frames)
        {
            foreach (var f in frames)
                if (f.Time >= 2 && f.HasPose) return Math.Abs(f.Points[PoseJoint.LeftShoulder].X - f.Points[PoseJoint.RightShoulder].X);
            return 0;
        }

        // What the classifier read in the trials of one kind ("gap": the rests between trials, one per gap). Each count is
        // the trials that read it at least once; Steps is the total. Correct: the trials that read the kind's own move
        // (on the right side for a reach or a lean); kinds with no move of their own keep it at 0.
        public sealed class UpperCount
        {
            public int Trials, Correct, Jump, Reach, ArmsUp, Cross, Lane, Crouch, Steps;
            public void Add(UpperCount o) { Trials += o.Trials; Correct += o.Correct; Jump += o.Jump; Reach += o.Reach; ArmsUp += o.ArmsUp; Cross += o.Cross; Lane += o.Lane; Crouch += o.Crouch; Steps += o.Steps; }
        }
        // The kinds that have a move of their own to read.
        public static bool UpperHasTarget(string kind) => kind == "T" || kind.StartsWith("Reach") || kind == "ArmsUp" || kind == "PullDown" || kind == "Swing" || kind == "Cross" || kind.StartsWith("Lean") || kind == "Duck";

        // Runs one upper-body case through the landmark smoother and the classifier (as PoseInput does) and counts per kind.
        public static Dictionary<string, UpperCount> ScoreUpper(UpperCase c, out bool calibrated, MotionTuning tuning = null)
        {
            var frames = BuildUpper(c, out var trials);
            return ScoreUpper(frames, trials, out calibrated, tuning);
        }
        public static Dictionary<string, UpperCount> ScoreUpper(List<PoseFrame> frames, List<UpperTrial> trials, out bool calibrated, MotionTuning tuning = null)
        {
            tuning = tuning ?? new MotionTuning();
            var cls = new MotionClassifier(tuning);
            cls.SetStyle(PlayStyle.UpperBody);
            var smoother = new LandmarkSmoother();
            var frame = new PoseFrame();
            var hit = new Dictionary<int, UpperCount>();
            var signs = new Dictionary<int, (int reach, int lane)>();
            int prevReach = 0, prevLane = 0, prevSteps = 0; bool prevCross = false, prevCrouch = false;
            calibrated = false;
            foreach (var source in frames)
            {
                frame.CopyFrom(source);
                if (frame.HasPose) smoother.Apply(frame, tuning);
                double time = frame.Time;
                int ti = trials.FindIndex(t => time >= t.Start - .1 && time < t.End + .5);
                cls.SetStairs(trials.Exists(t => t.Stairs && time >= t.Start - .3 && time < t.End + .3));
                var r = cls.Update(frame);
                if (cls.Calibrated) calibrated = true;
                if (time >= CalibrationSeconds + .8)
                {
                    int key = ti >= 0 ? ti : -2 - trials.FindLastIndex(t => t.End + .5 <= time);
                    if (!hit.TryGetValue(key, out var n)) hit[key] = n = new UpperCount { Trials = 1 };
                    signs.TryGetValue(key, out var sg);
                    if (r.JumpEdge) n.Jump = 1;
                    if (r.Reach != 0 && prevReach == 0) { n.Reach = 1; if (sg.reach == 0) sg.reach = r.Reach; }
                    if (r.ArmsUpEdge) n.ArmsUp = 1;
                    if (r.ArmsCrossed && !prevCross) n.Cross = 1;
                    if (r.Lane != prevLane && r.Lane != 0) { n.Lane = 1; if (sg.lane == 0) sg.lane = r.Lane; }
                    if (r.Crouch && !prevCrouch) n.Crouch = 1;
                    n.Steps += cls.StepCount - prevSteps;
                    signs[key] = sg;
                }
                prevReach = r.Reach; prevLane = r.Lane; prevSteps = cls.StepCount; prevCross = r.ArmsCrossed; prevCrouch = r.Crouch;
            }
            var per = new Dictionary<string, UpperCount>();
            foreach (var kv in hit)
            {
                string kind = kv.Key >= 0 ? trials[kv.Key].Kind : "gap";
                var n = kv.Value; var sg = signs[kv.Key];
                switch (kind)
                {
                    case "T": n.Correct = n.Jump; break;
                    case "ReachL": n.Correct = sg.reach < 0 ? 1 : 0; break;
                    case "ReachR": n.Correct = sg.reach > 0 ? 1 : 0; break;
                    case "ArmsUp": n.Correct = n.ArmsUp; break;
                    case "PullDown": n.Correct = n.Steps >= 4 ? 1 : 0; break;
                    case "Swing": n.Correct = n.Steps >= 2 ? 1 : 0; break;
                    case "Cross": n.Correct = n.Cross; break;
                    case "LeanL": n.Correct = sg.lane < 0 ? 1 : 0; break;
                    case "LeanR": n.Correct = sg.lane > 0 ? 1 : 0; break;
                    case "Duck": n.Correct = n.Crouch; break;
                }
                if (!per.TryGetValue(kind, out var total)) per[kind] = total = new UpperCount();
                total.Add(n);
            }
            return per;
        }

        // Moves the arms from the rest toward the target angles by e (0..1) for one side (0 left, 1 right).
        private static void ArmTo(Pose p, int side, float e, float abd, float flex, float elbow)
        {
            if (side == 0) { p.AbdL += (abd - p.AbdL) * e; p.FlexL += (flex - p.FlexL) * e; p.ElbowL += (elbow - p.ElbowL) * e; }
            else { p.AbdR += (abd - p.AbdR) * e; p.FlexR += (flex - p.FlexR) * e; p.ElbowR += (elbow - p.ElbowR) * e; }
        }

        private static double AddUpper(List<UpperMove> moves, string kind, double start, Func<double, double, float> R)
        {
            void Add(double len, Action<double, Pose> a) => moves.Add(new UpperMove { Start = start, Length = len, Apply = a });
            switch (kind)
            {
                case "T":
                    {
                        float rise = R(.3, .5), hold = R(.6, 1.0), lag = R(0, .12);
                        float aL = R(80, 100), aR = R(80, 100), el = R(0, 25), fl = R(0, 20);
                        double len = rise + hold + .4 + lag;
                        Add(len, (lt, p) => { ArmTo(p, 0, Envelope(lt, rise, hold, .4), aL, fl, el); ArmTo(p, 1, Envelope(lt - lag, rise, hold, .4), aR, fl, el); });
                        return len;
                    }
                case "W":
                    {
                        float rise = R(.3, .5), hold = R(.6, 1.0), lag = R(0, .12);
                        // W: elbows out a little under the shoulders, forearms upright, hands by the head.
                        float aL = R(62, 78), aR = R(62, 78), el = R(100, 115), fl = R(0, 10);
                        double len = rise + hold + .4 + lag;
                        Add(len, (lt, p) => { p.BendUp = true; ArmTo(p, 0, Envelope(lt, rise, hold, .4), aL, fl, el); ArmTo(p, 1, Envelope(lt - lag, rise, hold, .4), aR, fl, el); });
                        return len;
                    }
                case "ReachL": case "ReachR":
                    {
                        int side = kind == "ReachL" ? 0 : 1;
                        float rise = R(.3, .5), hold = R(.6, 1.0), a = R(80, 100), el = R(0, 20), fl = R(0, 25);
                        double len = rise + hold + .4;
                        Add(len, (lt, p) => ArmTo(p, side, Envelope(lt, rise, hold, .4), a, fl, el));
                        return len;
                    }
                case "ArmsUp":
                    {
                        float rise = R(.35, .55), hold = R(.6, 1.0), a = R(160, 178), el = R(5, 25), lag = R(0, .1);
                        double len = rise + hold + .45 + lag;
                        Add(len, (lt, p) => { ArmTo(p, 0, Envelope(lt, rise, hold, .45), a, 0, el); ArmTo(p, 1, Envelope(lt - lag, rise, hold, .45), a, 0, el); });
                        return len;
                    }
                case "PullDown": case "PullDownNoStairs":
                    {
                        // Lat pull-down: hands up, then elbows pulled down and out to the sides (hands by the shoulders), four times.
                        float upA = R(160, 175), downA = R(35, 55), downE = R(110, 135), go = R(.4, .55);
                        double cycle = 2 * go + .4, len = .4 + 4 * cycle + .4;
                        Add(len, (lt, p) =>
                        {
                            if (lt < .4) { float e = Smooth(lt / .4); ArmTo(p, 0, e, upA, 0, 10); ArmTo(p, 1, e, upA, 0, 10); return; }
                            double u = lt - .4;
                            if (u >= 4 * cycle) { float e = 1 - Smooth((u - 4 * cycle) / .4); ArmTo(p, 0, e, upA, 0, 10); ArmTo(p, 1, e, upA, 0, 10); return; }
                            double q = u % cycle; float d;
                            if (q < go) d = Smooth(q / go); else if (q < go + .2) d = 1; else if (q < 2 * go + .2) d = 1 - Smooth((q - go - .2) / go); else d = 0;
                            float a = upA + (downA - upA) * d, el = 10 + (downE - 10) * d;
                            ArmTo(p, 0, 1, a, 0, el); ArmTo(p, 1, 1, a, 0, el);
                        });
                        return len;
                    }
                case "Swing":
                    {
                        float amp = R(35, 60), hz = R(1.1f, 1.6f); double len = 3.2;
                        Add(len, (lt, p) =>
                        {
                            float e = Envelope(lt, .3, len - .6, .3), s = (float)Math.Sin(2 * Math.PI * hz * lt);
                            ArmTo(p, 0, e, 12, 20 + amp * s, 90); ArmTo(p, 1, e, 12, 20 - amp * s, 90);
                        });
                        return len;
                    }
                case "Cross": case "ArmFold":
                    {
                        float hold = kind == "Cross" ? R(.8, 1.2) : R(2.0, 2.6), w = kind == "Cross" ? 1f : .8f;
                        double len = .4 + hold + .4;
                        Add(len, (lt, p) => { float e = Envelope(lt, .4, hold, .4) * w; p.CrossL += e; p.CrossR += e; p.ArmW = 1 - e; });
                        return len;
                    }
                case "LeanL": case "LeanR":
                    {
                        float sgn = kind == "LeanL" ? -1 : 1, deg = R(14, 22), hold = R(.8, 1.2);
                        double len = .4 + hold + .4;
                        Add(len, (lt, p) => { float e = Envelope(lt, .4, hold, .4); p.SideLean += sgn * deg * e; p.ShoulderRoll += sgn * deg * e; p.X += sgn * .03f * e; });
                        return len;
                    }
                case "Duck":
                    {
                        float deg = R(28, 40), hold = R(.6, 1.0);
                        double len = .3 + hold + .4;
                        Add(len, (lt, p) => { float e = Envelope(lt, .3, hold, .4); p.Lean += deg * e; });
                        return len;
                    }
                case "Stretch":
                    {
                        // 기지개: arms overhead, then lowered slowly out to the sides (passing a T) back to rest.
                        float a = R(160, 175), hold = R(.8, 1.4);
                        double up = .6, down = R(1.0, 1.6), len = up + hold + down;
                        Add(len, (lt, p) =>
                        {
                            if (lt < up) { float e = Smooth(lt / up); ArmTo(p, 0, e, a, 0, 10); ArmTo(p, 1, e, a, 0, 10); p.Nod -= 10 * e; return; }
                            if (lt < up + hold) { ArmTo(p, 0, 1, a, 0, 10); ArmTo(p, 1, 1, a, 0, 10); p.Nod -= 10; return; }
                            float d = Smooth((lt - up - hold) / down);
                            // Down the sides: the angle goes from overhead to hanging, the hands out wide.
                            ArmTo(p, 0, 1, a + (6 - a) * d, 0, 10 + 30 * d); ArmTo(p, 1, 1, a + (6 - a) * d, 0, 10 + 30 * d);
                        });
                        return len;
                    }
                case "HeadHands":
                    {
                        float hold = R(1.5, 2.2), a = R(95, 115), el = R(140, 155);
                        double len = .6 + hold + .5;
                        Add(len, (lt, p) => { float e = Envelope(lt, .6, hold, .5); ArmTo(p, 0, e, a, -10, el); ArmTo(p, 1, e, a, -10, el); });
                        return len;
                    }
                case "Scratch":
                    {
                        float hold = R(1.0, 1.6);
                        double len = .5 + hold + .5;
                        Add(len, (lt, p) => { float e = Envelope(lt, .5, hold, .5); p.ScratchR += e; p.ArmW = 1 - e * .5f; });
                        return len;
                    }
                default: return 5;
            }
        }
    }
}

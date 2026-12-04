using System;
using System.Collections.Generic;
using Mongscape.Domain;

namespace Mongscape.Tests
{
    // The extreme synthetic set (docs/POSE_RECORDINGS.md): a 3D stick person seen through a pinhole webcam, built from the
    // product of several axes so the classifier meets every combination at once: body height (child to tall adult), camera
    // distance (cut off to tiny), walking toward or away from the camera, standing at the side or half out of the picture,
    // a camera low and tilted up or high and tilted down, small and slow or deep and fast moves, standing still with sway,
    // breathing and scratching (nothing may be recognised there), and one person replaced by another without calibrating.
    // Every recording carries its labels. Recordings are built in memory (hundreds of them); MONGSCAPE_WRITE_POSE_MATRIX=1
    // with the test ExtremeSyntheticSetCanBeWritten writes them to disk for a look. They are "source=synthetic":
    // their scores show how the rules hold up on scripted geometry, not how well real people are recognised.
    public static partial class SyntheticPoseMatrix
    {
        public const double Fps = 30;
        public const float Aspect = 4f / 3f;
        // Vertical field of view of a common USB webcam at 4:3 (about 60 degrees across).
        public const double VerticalFovDegrees = 45;
        private static readonly double Focal = .5 / Math.Tan(VerticalFovDegrees * Math.PI / 360);

        public enum Motion { Still, InSlow, InFast, OutSlow, OutFast, Wander }
        public enum Script { Moves, Calm, Run, Arms, Swap, Pace, Tutorial }
        // Running in place (Script.Pace), one gait per recording, labelled with its true steps a minute.
        //   Walk 95, Jog 135, Shuffle 175 (low knees, quick), HighKnee 160 (thighs near level), Sprint 185,
        //   JogJump 135 with a jump every 3 s, KneeBend and HeelRaise: standing, knees bent or heels raised in turn (0 steps).
        public enum Gait { Walk, Jog, Shuffle, HighKnee, Sprint, JogJump, KneeBend, HeelRaise }
        public enum CameraSetup { Level, LowUp, HighDown }
        public enum Placement { Centre, Edge, HalfOut }

        public sealed class Case
        {
            public string Name;
            public Script Script;
            public float Height, Distance;
            public Motion Motion;
            public CameraSetup Camera;
            public Placement Placement;
            // Moves: 1 normal, under 1 faster (and smaller), over 1 slower (and bigger).
            public float Tempo = 1f;
            // Swap: the person who comes in second, and where they stand.
            public float Height2, Distance2;
            public Gait Gait;
            public float Jitter = .006f;
            public int Seed;
            // The validation set (ValidationCases): other seeds, heights, distances and camera heights than the tuning set.
            public bool Validation;
            // Camera height (m) and tilt (degrees, up positive) when set; otherwise the CameraSetup's numbers.
            public float CamHeight = float.NaN, CamPitch;
            // Set by Build: the whole body in the picture and big enough for at least 90% of the frames, not half out to the
            // side. The subset the game is meant to read well; the rest is where the distance icon should be showing.
            public bool Readable;
            public string Axis(string axis)
            {
                switch (axis)
                {
                    case "script": return Script.ToString();
                    case "gait": return Script == Script.Pace ? Gait.ToString() : "";
                    case "height": return ((int)Math.Round(Height * 100)) + "cm";
                    case "distance": return Distance.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "m";
                    case "motion": return Motion.ToString();
                    case "camera": return Camera.ToString() + (float.IsNaN(CamHeight) ? "" : "@" + CamHeight.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "m");
                    case "placement": return Placement.ToString();
                    case "tempo": return Tempo < 1 ? "fast" : Tempo > 1 ? "slow" : "normal";
                    default: return "";
                }
            }
        }

        public static readonly float[] Heights = { 1.10f, 1.30f, 1.50f, 1.70f, 1.90f };
        public static readonly float[] Distances = { 1.2f, 1.8f, 2.6f, 3.6f, 5.0f };

        // Every case: four scripts times heights times distances times depth motions (600), the camera, the placement and the
        // tempo rotating through the product so each value meets every other axis, plus the person swaps.
        public static List<Case> Cases()
        {
            var cases = new List<Case>();
            var scripts = new[] { Script.Moves, Script.Calm, Script.Run, Script.Arms };
            var motions = (Motion[])Enum.GetValues(typeof(Motion));
            int n = 0;
            for (int s = 0; s < scripts.Length; s++)
                for (int h = 0; h < Heights.Length; h++)
                    for (int d = 0; d < Distances.Length; d++)
                        for (int m = 0; m < motions.Length; m++)
                        {
                            var c = new Case
                            {
                                Script = scripts[s], Height = Heights[h], Distance = Distances[d], Motion = motions[m],
                                Camera = (CameraSetup)((h + d + m) % 3), Placement = (Placement)((s + h * 2 + m) % 3),
                                Tempo = new[] { 1f, .7f, 1.4f }[(d + m + s) % 3], Seed = 1000 + n,
                            };
                            // Half out of the picture is a stress case; keep most of the set inside it.
                            if (c.Placement == Placement.HalfOut && (h + d) % 2 == 0) c.Placement = Placement.Centre;
                            c.Name = Name(c); cases.Add(c); n++;
                        }
            // Running in place: every gait at every height and depth motion, the distance and the camera rotating.
            var gaits = (Gait[])Enum.GetValues(typeof(Gait));
            for (int g = 0; g < gaits.Length; g++)
                for (int h = 0; h < Heights.Length; h++)
                    for (int m = 0; m < motions.Length; m++)
                    {
                        var c = new Case
                        {
                            Script = Script.Pace, Gait = gaits[g], Height = Heights[h], Distance = new[] { 2.2f, 2.8f, 3.4f }[(g + h + m) % 3], Motion = motions[m],
                            Camera = (CameraSetup)((g + h * 2 + m) % 3), Placement = (g + m) % 4 == 3 ? Placement.Edge : Placement.Centre, Seed = 3000 + n,
                        };
                        c.Name = Name(c); cases.Add(c); n++;
                    }
            // A person walks off and another comes in at once (no calibration): every pair of a tall and a short height.
            for (int a = 0; a < Heights.Length; a++)
                for (int b = 0; b < Heights.Length; b++)
                {
                    if (a == b) continue;
                    var c = new Case
                    {
                        Script = Script.Swap, Height = Heights[a], Height2 = Heights[b], Distance = 2.6f, Distance2 = new[] { 2.0f, 2.6f, 3.2f }[(a + b) % 3],
                        Motion = Motion.Still, Camera = (CameraSetup)((a + b) % 3), Placement = Placement.Centre, Seed = 5000 + n,
                    };
                    c.Name = Name(c); cases.Add(c); n++;
                }
            return cases;
        }

        // The validation set: the same scripts and gaits, but heights, distances, camera heights and tilts that the tuning set
        // never uses, other tempos and other seeds. Only scored at the end of a tuning round (docs/POSE_RECORDINGS.md).
        public static readonly float[] ValidationHeights = { 1.20f, 1.40f, 1.60f, 1.80f, 1.97f };
        public static readonly float[] ValidationDistances = { 1.5f, 2.2f, 3.0f, 4.2f, 5.5f };
        private static readonly float[,] ValidationCameras = { { .75f, 2f }, { .25f, 7f }, { 1.55f, -10f } };
        public static List<Case> ValidationCases()
        {
            var cases = new List<Case>();
            var scripts = new[] { Script.Moves, Script.Calm, Script.Run, Script.Arms };
            var motions = (Motion[])Enum.GetValues(typeof(Motion));
            int n = 0;
            void Camera(Case c, int i) { c.Camera = (CameraSetup)i; c.CamHeight = ValidationCameras[i, 0]; c.CamPitch = ValidationCameras[i, 1]; }
            for (int s = 0; s < scripts.Length; s++)
                for (int h = 0; h < ValidationHeights.Length; h++)
                    for (int d = 0; d < ValidationDistances.Length; d++)
                        for (int m = 0; m < motions.Length; m++)
                        {
                            var c = new Case
                            {
                                Script = scripts[s], Height = ValidationHeights[h], Distance = ValidationDistances[d], Motion = motions[m], Validation = true,
                                Placement = (Placement)((s + h + 2 * m + 1) % 3), Tempo = new[] { .8f, 1f, 1.25f }[(d + 2 * m + s) % 3], Seed = 200000 + n,
                            };
                            Camera(c, (h + 2 * d + m + 1) % 3);
                            if (c.Placement == Placement.HalfOut && (h + d) % 2 == 1) c.Placement = Placement.Centre;
                            c.Name = Name(c); cases.Add(c); n++;
                        }
            var gaits = (Gait[])Enum.GetValues(typeof(Gait));
            for (int g = 0; g < gaits.Length; g++)
                for (int h = 0; h < ValidationHeights.Length; h++)
                    for (int m = 0; m < motions.Length; m++)
                    {
                        var c = new Case
                        {
                            Script = Script.Pace, Gait = gaits[g], Height = ValidationHeights[h], Distance = new[] { 2.0f, 2.5f, 3.1f }[(g + 2 * h + m) % 3], Motion = motions[m], Validation = true,
                            Placement = (g + m) % 4 == 1 ? Placement.Edge : Placement.Centre, Seed = 230000 + n,
                        };
                        Camera(c, (g + h + 2 * m) % 3);
                        c.Name = Name(c); cases.Add(c); n++;
                    }
            for (int a = 0; a < ValidationHeights.Length; a++)
                for (int b = 0; b < ValidationHeights.Length; b++)
                {
                    if (a == b) continue;
                    var c = new Case
                    {
                        Script = Script.Swap, Height = ValidationHeights[a], Height2 = ValidationHeights[b], Distance = 2.4f, Distance2 = new[] { 1.9f, 2.4f, 3.0f }[(a + b) % 3],
                        Motion = Motion.Still, Placement = Placement.Centre, Validation = true, Seed = 260000 + n,
                    };
                    Camera(c, (a + 2 * b) % 3);
                    c.Name = Name(c); cases.Add(c); n++;
                }
            return cases;
        }

        private static string Name(Case c) => (c.Validation ? "val-" : "") + "matrix-" + c.Script.ToString().ToLowerInvariant() + (c.Script == Script.Pace ? "-" + c.Gait.ToString().ToLowerInvariant() : "") + "-" + (int)Math.Round(c.Height * 100)
            + (c.Script == Script.Swap ? "to" + (int)Math.Round(c.Height2 * 100) : "") + "-" + ((int)Math.Round(c.Distance * 10)).ToString("00")
            + "-" + c.Motion.ToString().ToLowerInvariant() + "-" + c.Camera.ToString().ToLowerInvariant() + "-" + c.Placement.ToString().ToLowerInvariant()
            + (c.Tempo < 1 ? "-fast" : c.Tempo > 1 ? "-slow" : "");

        // ---- Pose model ----

        // One instant of the stick person, in metres and degrees. Root X/Z is where the feet stand (Z = distance from the camera).
        private sealed class Pose
        {
            public float X, Z, Lift;
            // Both knees bent with the feet planted (a squat), and the trunk bent forward.
            public float Squat, Lean, SideLean;
            // One thigh raised forward (running in place, high knees), degrees.
            public float ThighL, ThighR;
            // Both shins pulled up in the air (a tucked jump), degrees of knee bend.
            public float Tuck;
            public float Breath, Nod, KneeSoft;
            // Heels raised (ankle up, metres) with the toes on the floor.
            public float HeelL, HeelR;
            // A raised leg's knee bend (degrees between thigh and shin; 0 = the old default of 1.3 x the thigh angle), and a
            // planted leg's knee bent forward with the heel up (degrees; standing and bending the knees in turn).
            public float KneeFlexL, KneeFlexR, BendL, BendR;
            // Arms: 0 hanging; the weights blend toward each preset.
            public float UpL, UpR, CrossL, CrossR, ScratchL, ScratchR, SwingL, SwingR;
            // Upper body set: arms by angle (degrees), blended over the presets by ArmW. Abd: up the side in the frontal plane
            // (0 hanging, 90 out level, 180 overhead); Flex: forward toward the camera; Elbow: forearm bent toward up.
            public float ArmW, AbdL, AbdR, FlexL, FlexR, ElbowL, ElbowR, ShoulderRoll;
            // The elbow bends straight toward up (the W: forearms upright).
            public bool BendUp;
            public bool Absent;
            public float Height = 1.7f;
            // A raised thigh turned outward from straight ahead (degrees; 0 lifts it toward the camera), and the whole body
            // turned about the hips (degrees, positive brings the left side toward the camera).
            public float SplayL, SplayR, Yaw;
        }

        private sealed class Body
        {
            public float H, AnkleH, Shin, Thigh, HipH, Torso, Neck, ShoulderHalf, HipHalf, UpperArm, Forearm;
            public Body(float height)
            {
                H = height;
                // Children have shorter legs and a bigger head for their height.
                float child = Math.Max(0f, Math.Min(1f, (1.5f - height) / .4f));
                AnkleH = .039f * height;
                float knee = (.285f - .015f * child) * height, hip = (.53f - .03f * child) * height, shoulder = (.818f - .02f * child) * height, nose = (.93f - .03f * child) * height;
                Shin = knee - AnkleH; Thigh = hip - knee; HipH = hip; Torso = shoulder - hip; Neck = nose - shoulder;
                ShoulderHalf = .11f * height; HipHalf = .08f * height; UpperArm = .17f * height; Forearm = .15f * height;
            }
        }

        // 3D joints: x to the player's right, y up, z away from the camera.
        private struct V { public float X, Y, Z; public V(float x, float y, float z) { X = x; Y = y; Z = z; } }

        private static V[] Joints(Pose p, Body b)
        {
            var j = new V[PoseFrame.Count];
            float sq = Rad(p.Squat + p.KneeSoft), shinTilt = sq * .45f, thighTilt = sq * .55f;
            // Planted leg height of the hips over the ankles.
            float hipY = b.AnkleH + b.Shin * (float)Math.Cos(shinTilt) + b.Thigh * (float)Math.Cos(thighTilt) + p.Lift;
            float kneeFwd = b.Shin * (float)Math.Sin(shinTilt), hipBack = b.Thigh * (float)Math.Sin(thighTilt) - kneeFwd;
            // Forward is toward the camera: smaller z.
            float hipZ = p.Z + hipBack;
            var hipC = new V(p.X, hipY, hipZ);
            float lean = Rad(p.Lean), side = Rad(p.SideLean);
            var shC = new V(hipC.X + b.Torso * (float)Math.Sin(side), hipC.Y + b.Torso * (float)Math.Cos(lean) * (float)Math.Cos(side) + p.Breath, hipC.Z - b.Torso * (float)Math.Sin(lean));
            float nod = lean + Rad(p.Nod);
            j[PoseJoint.Nose] = new V(shC.X + b.Neck * (float)Math.Sin(side), shC.Y + b.Neck * (float)Math.Cos(nod), shC.Z - b.Neck * (float)Math.Sin(nod) - .05f * b.H);
            for (int i = 1; i <= 10; i++) j[i] = new V(j[0].X + (i <= 5 ? -.02f : .02f) * b.H * (i % 5 == 0 ? 2 : 1), j[0].Y + (i <= 8 ? .02f : -.02f) * b.H, j[0].Z + .01f);
            // Upper body set: a sideways lean also tips the shoulder line (positive drops the right shoulder).
            float roll = Rad(p.ShoulderRoll), rc = (float)Math.Cos(roll), rs = (float)Math.Sin(roll);
            j[PoseJoint.LeftShoulder] = new V(shC.X - b.ShoulderHalf * rc, shC.Y + b.ShoulderHalf * rs, shC.Z);
            j[PoseJoint.RightShoulder] = new V(shC.X + b.ShoulderHalf * rc, shC.Y - b.ShoulderHalf * rs, shC.Z);
            j[PoseJoint.LeftHip] = new V(hipC.X - b.HipHalf, hipC.Y, hipC.Z);
            j[PoseJoint.RightHip] = new V(hipC.X + b.HipHalf, hipC.Y, hipC.Z);
            for (int s = 0; s < 2; s++)
            {
                int sign = s == 0 ? -1 : 1;
                int hip = s == 0 ? PoseJoint.LeftHip : PoseJoint.RightHip, knee = s == 0 ? PoseJoint.LeftKnee : PoseJoint.RightKnee, ankle = s == 0 ? PoseJoint.LeftAnkle : PoseJoint.RightAnkle;
                float thigh = Rad(s == 0 ? p.ThighL : p.ThighR), flex = Rad(s == 0 ? p.KneeFlexL : p.KneeFlexR), bend = Rad(s == 0 ? p.BendL : p.BendR);
                var h = j[hip];
                if (thigh > 0 || flex > 0)
                {
                    // Swing leg: the thigh forward by its angle, the shin at (thigh - knee bend) from straight down (negative is
                    // behind the knee: the heel kicking up).
                    if (flex <= 0) flex = thigh * 1.3f;
                    // A splayed lift swings in a plane turned outward from straight ahead (the knee goes out to the side).
                    float splay = Rad(s == 0 ? p.SplayL : p.SplayR), ox = sign * (float)Math.Sin(splay), oz = (float)Math.Cos(splay);
                    var k = new V(h.X + ox * b.Thigh * (float)Math.Sin(thigh), h.Y - b.Thigh * (float)Math.Cos(thigh), h.Z - oz * b.Thigh * (float)Math.Sin(thigh));
                    float shin = thigh - flex;
                    j[knee] = k; j[ankle] = new V(k.X + ox * b.Shin * (float)Math.Sin(shin), k.Y - b.Shin * (float)Math.Cos(shin), k.Z - oz * b.Shin * (float)Math.Sin(shin));
                }
                else if (p.Tuck > 0 || p.Lift > .01f)
                {
                    // In the air: the shins swing back by the tuck.
                    float t = Rad(p.Tuck);
                    var k = new V(h.X + sign * .01f * b.H, h.Y - b.Thigh * (float)Math.Cos(t * .6f), h.Z - b.Thigh * (float)Math.Sin(t * .6f));
                    j[knee] = k; j[ankle] = new V(k.X, k.Y - b.Shin * (float)Math.Cos(t * .5f), k.Z + b.Shin * (float)Math.Sin(t * .5f));
                }
                else
                {
                    // Planted: ankle on the floor under the hip, knee forward and a little outward when squatting. A knee bent on
                    // its own (toes down, heel up) tips the shin forward and drops that side of the pelvis a little.
                    var a = new V(p.X + sign * b.HipHalf, b.AnkleH + Math.Max(0, p.Lift) + (s == 0 ? p.HeelL : p.HeelR), p.Z);
                    j[ankle] = a;
                    float tilt = shinTilt + bend * .6f, fwd = b.Shin * (float)Math.Sin(tilt);
                    j[knee] = new V(a.X + sign * .35f * fwd, a.Y + b.Shin * (float)Math.Cos(tilt), a.Z - fwd);
                    if (bend > 0) j[hip] = new V(h.X, h.Y - b.Thigh * (1 - (float)Math.Cos(bend * .5f)) - b.Shin * (1 - (float)Math.Cos(bend * .6f)) + (s == 0 ? p.HeelL : p.HeelR) * .5f, h.Z);
                }
            }
            for (int s = 0; s < 2; s++)
            {
                int sign = s == 0 ? -1 : 1;
                var sh = j[s == 0 ? PoseJoint.LeftShoulder : PoseJoint.RightShoulder];
                float up = s == 0 ? p.UpL : p.UpR, cross = s == 0 ? p.CrossL : p.CrossR, scratch = s == 0 ? p.ScratchL : p.ScratchR, swing = s == 0 ? p.SwingL : p.SwingR;
                float rest = Math.Max(0, 1 - up - cross - scratch);
                float H = b.H;
                // Presets relative to the shoulder (x outward for this side, y up, z toward the camera).
                float ex = rest * .02f + up * .06f + cross * .03f + scratch * .0f;
                float ey = rest * -.17f + up * .15f + cross * -.12f + scratch * -.10f;
                float ez = rest * 0f + up * 0f + cross * .08f + scratch * .12f;
                float wx = rest * .03f + up * .08f + cross * -(.11f + .05f) + scratch * -.19f;
                float wy = rest * -.32f + up * .31f + cross * -.08f + scratch * -.05f;
                float wz = rest * .02f + up * 0f + cross * .2f + scratch * .1f;
                // Running arm swing: forward and up, elbow bent.
                ez += swing * .08f; ey += Math.Abs(swing) * .03f; wz += swing * .2f; wy += swing * .12f + Math.Abs(swing) * .08f;
                var el = new V(sh.X + sign * ex * H, sh.Y + ey * H, sh.Z - ez * H);
                var w = new V(sh.X + sign * wx * H, sh.Y + wy * H, sh.Z - wz * H);
                if (p.ArmW > 0)
                {
                    float abd = Rad(s == 0 ? p.AbdL : p.AbdR), flex = Rad(s == 0 ? p.FlexL : p.FlexR), bendE = Rad(s == 0 ? p.ElbowL : p.ElbowR);
                    // Upper arm: abducted in the frontal plane, then turned forward about the shoulder axis.
                    float ux = sign * (float)Math.Sin(abd), uy0 = -(float)Math.Cos(abd);
                    float uy = uy0 * (float)Math.Cos(flex), uz = uy0 * (float)Math.Sin(flex);
                    // Forearm: the elbow bends toward forward for a hanging arm, toward up for an arm out level, toward the
                    // back of the head for an arm overhead (the reference blends up and forward by the abduction).
                    float rx = 0, ry = p.BendUp ? 1f : (float)Math.Sin(abd), rz = p.BendUp ? 0f : -(float)Math.Cos(abd);
                    float ru = rx * ux + ry * uy + rz * uz;
                    float qx = rx - ru * ux, qy = ry - ru * uy, qz = rz - ru * uz;
                    float ql = (float)Math.Sqrt(qx * qx + qy * qy + qz * qz);
                    if (ql < .05f) { qx = 0; qy = 1; qz = 0; } else { qx /= ql; qy /= ql; qz /= ql; }
                    float cb = (float)Math.Cos(bendE), sb = (float)Math.Sin(bendE);
                    float fx = cb * ux + sb * qx, fy = cb * uy + sb * qy, fz = cb * uz + sb * qz;
                    var e2 = new V(sh.X + b.UpperArm * ux, sh.Y + b.UpperArm * uy, sh.Z + b.UpperArm * uz);
                    var w2 = new V(e2.X + b.Forearm * fx, e2.Y + b.Forearm * fy, e2.Z + b.Forearm * fz);
                    float a = Math.Min(1f, p.ArmW);
                    el = new V(el.X + (e2.X - el.X) * a, el.Y + (e2.Y - el.Y) * a, el.Z + (e2.Z - el.Z) * a);
                    w = new V(w.X + (w2.X - w.X) * a, w.Y + (w2.Y - w.Y) * a, w.Z + (w2.Z - w.Z) * a);
                }
                j[s == 0 ? PoseJoint.LeftElbow : PoseJoint.RightElbow] = el;
                j[s == 0 ? PoseJoint.LeftWrist : PoseJoint.RightWrist] = w;
                // Hand points around the wrist.
                for (int i = 0; i < 3; i++) j[(s == 0 ? 17 : 18) + i * 2] = new V(w.X + sign * .01f * H, w.Y - .03f * H, w.Z);
            }
            // Feet points next to the ankles.
            for (int s = 0; s < 2; s++)
            {
                var a = j[s == 0 ? PoseJoint.LeftAnkle : PoseJoint.RightAnkle];
                j[s == 0 ? 29 : 30] = new V(a.X, a.Y - .02f * b.H, a.Z + .03f * b.H);
                j[s == 0 ? 31 : 32] = new V(a.X, a.Y - .035f * b.H, a.Z - .08f * b.H);
            }
            if (p.Yaw != 0)
            {
                // The body turned about a vertical line through the hips.
                float yc = (float)Math.Cos(Rad(p.Yaw)), ys = (float)Math.Sin(Rad(p.Yaw));
                for (int i = 0; i < j.Length; i++) { float dx = j[i].X - hipC.X, dz = j[i].Z - hipC.Z; j[i] = new V(hipC.X + dx * yc - dz * ys, j[i].Y, hipC.Z + dx * ys + dz * yc); }
            }
            return j;
        }

        private sealed class Cam
        {
            public float Height, Pitch;
            // Picture aspect and focal length (picture heights); the matrix's webcam unless an upper-body case sets its own.
            public float Aspect = SyntheticPoseMatrix.Aspect;
            public double Focal = SyntheticPoseMatrix.Focal;
            // Upper body: the landmark error scales with the shoulders, not the (cut off) body height.
            public bool Upper;
            public Cam() { }
            public Cam(Case c) : this(c.Camera)
            {
                if (!float.IsNaN(c.CamHeight)) { Height = c.CamHeight; Pitch = Rad(c.CamPitch); }
            }
            public Cam(CameraSetup setup)
            {
                switch (setup)
                {
                    case CameraSetup.LowUp: Height = .4f; Pitch = Rad(10); break;
                    case CameraSetup.HighDown: Height = 1.9f; Pitch = Rad(-15); break;
                    default: Height = 1f; Pitch = 0; break;
                }
            }
            // Image point (0..1, x to the player's right in the mirror view, y down) and whether it is in front of the camera.
            public bool Project(V p, out float x, out float y)
            {
                double yr = p.Y - Height, zr = p.Z;
                double c = Math.Cos(Pitch), s = Math.Sin(Pitch);
                double y2 = yr * c - zr * s, z2 = zr * c + yr * s;
                if (z2 < .1) { x = y = .5f; return false; }
                x = (float)((Aspect * .5 + Focal * p.X / z2) / Aspect);
                y = (float)(.5 - Focal * y2 / z2);
                return true;
            }
            // Distance along the view axis (metres).
            public double Depth(V p) { double yr = p.Y - Height; return p.Z * Math.Cos(Pitch) + yr * Math.Sin(Pitch); }
            // Half the picture width in metres at distance z (level).
            public float HalfWidthAt(float z) => (float)(Aspect * .5 / Focal * z);
        }

        // ---- Scripts ----

        private sealed class Timeline
        {
            public readonly List<PoseLabel> Labels = new List<PoseLabel>();
            public readonly List<Action<double, Pose>> Moves = new List<Action<double, Pose>>();
            public double End;
            // A move from start for seconds; apply gets the local time.
            public void Add(double start, double seconds, Action<double, Pose> apply)
            {
                Moves.Add((t, p) => { if (t >= start && t < start + seconds) apply(t - start, p); });
                End = Math.Max(End, start + seconds);
            }
            public void Label(PoseAction action, double start, double end, int count = 1) => Labels.Add(new PoseLabel { Action = action, Start = start, End = end, Count = count });
        }

        // Rise up to 1 and back: ramp in, hold, ramp out (smooth).
        private static float Envelope(double t, double rampIn, double hold, double rampOut)
        {
            if (t < 0) return 0;
            if (t < rampIn) return Smooth(t / rampIn);
            t -= rampIn; if (t < hold) return 1;
            t -= hold; if (t < rampOut) return 1 - Smooth(t / rampOut);
            return 0;
        }
        private static float Smooth(double x) { x = Math.Max(0, Math.Min(1, x)); return (float)(x * x * (3 - 2 * x)); }

        // A crouch: knees bend and the trunk bends forward. Returns its length.
        private static double Crouch(Timeline tl, double start, float knee, float lean, double down, double hold, double up)
        {
            tl.Add(start, down + hold + up, (t, p) => { float e = Envelope(t, down, hold, up); p.Squat += knee * e; p.Lean += lean * e; });
            tl.Label(PoseAction.Crouch, start, start + down + hold + up);
            return down + hold + up;
        }

        // A jump: a short dip, the flight (hips rise by rise metres), a landing dip. Returns its length.
        private static double Jump(Timeline tl, double start, float rise, float dipKnee = 30, float tuck = 25)
        {
            double dip = .18, flight = 2 * Math.Sqrt(2 * rise / 9.81), land = .2;
            tl.Add(start, dip + flight + land, (t, p) =>
            {
                if (t < dip) { float e = (float)Math.Sin(Math.PI * t / dip); p.Squat += dipKnee * e; p.Lean += 8 * e; }
                else if (t < dip + flight)
                {
                    double s = (t - dip) / flight;
                    p.Lift += (float)(4 * rise * s * (1 - s)); p.Tuck += tuck * (float)Math.Sin(Math.PI * s);
                }
                else { float e = (float)Math.Sin(Math.PI * (t - dip - flight) / land); p.Squat += dipKnee * .8f * e; p.Lean += 6 * e; }
            });
            tl.Label(PoseAction.Jump, start + dip * .5, start + dip + flight + land * .5);
            return dip + flight + land;
        }

        // A side step of metres sideways, held, and back.
        private static double SideStep(Timeline tl, double start, float metres, double hold)
        {
            double move = .3;
            tl.Add(start, move * 2 + hold, (t, p) => { p.X += metres * Envelope(t, move, hold, move); });
            tl.Label(metres < 0 ? PoseAction.SideLeft : PoseAction.SideRight, start, start + move + hold * .5);
            return move * 2 + hold;
        }

        // A gait in place, from exercise science ranges (docs/reports/POSE_EXTREME_SYNTHETIC.md "가짜 몸의 근거"):
        //   Hip: peak thigh angle (hip flexion) of the swing leg. Knee: peak knee bend in swing (the heel kick).
        //   Bounce: vertical travel of the body (m, for a 170 cm person, scaled by height); Stance: share of a step with the
        //   foot down (over 0.5 the body is highest at mid-stance like walking, under it lowest like running, with a flight).
        //   Arm: arm swing (0..1). Heel and Bend: standing fakes (heel up, knee bent forward with the toes down).
        public sealed class GaitSpec
        {
            public float Cadence, Hip, Knee, Bounce, Stance = .4f, Arm = .7f, Heel, Bend;
            public GaitSpec Scaled(Random random, float spread)
            {
                float F() => 1 + spread * (float)(random.NextDouble() * 2 - 1);
                return new GaitSpec { Cadence = Cadence * (1 + spread * .3f * (float)(random.NextDouble() * 2 - 1)), Hip = Hip * F(), Knee = Knee * F(), Bounce = Bounce * F(), Stance = Stance, Arm = Arm * F(), Heel = Heel * F(), Bend = Bend * F() };
            }
        }
        public static GaitSpec SpecOf(Gait gait)
        {
            switch (gait)
            {
                case Gait.Walk: return new GaitSpec { Cadence = 95, Hip = 40, Knee = 65, Bounce = .02f, Stance = .62f, Arm = .45f };
                case Gait.Jog: case Gait.JogJump: return new GaitSpec { Cadence = 135, Hip = 50, Knee = 95, Bounce = .07f, Stance = .42f, Arm = .7f };
                case Gait.Shuffle: return new GaitSpec { Cadence = 178, Hip = 18, Knee = 80, Bounce = .04f, Stance = .4f, Arm = .5f };
                case Gait.HighKnee: return new GaitSpec { Cadence = 165, Hip = 85, Knee = 100, Bounce = .08f, Stance = .38f, Arm = .9f };
                case Gait.Sprint: return new GaitSpec { Cadence = 185, Hip = 65, Knee = 115, Bounce = .08f, Stance = .34f, Arm = 1f };
                case Gait.KneeBend: return new GaitSpec { Cadence = 170, Bend = 35, Heel = .035f, Arm = .3f };
                default: return new GaitSpec { Cadence = 160, Heel = .045f, Bend = 8, Arm = .2f };
            }
        }

        // Running (or walking, or faking it) in place. Each person differs: left and right lift differ by up to 12%, every step
        // lasts its own time (stride time varies by about 3%), and the lift fades by up to 15% over the bout (tiring).
        // Returns the real steps a minute.
        private static int Run(Timeline tl, double start, double seconds, GaitSpec spec, float height, Random random)
        {
            float k = height / 1.7f, asym = (float)(random.NextDouble() * .24 - .12), fade = (float)(random.NextDouble() * .15);
            var steps = new List<double> { 0 };
            double period = 60 / spec.Cadence;
            while (steps[steps.Count - 1] < seconds + period) steps.Add(steps[steps.Count - 1] + period * (1 + .03 * Gauss(random)));
            bool fake = spec.Hip <= 0;
            tl.Add(start, seconds, (t, p) =>
            {
                int i = steps.FindLastIndex(x => x <= t); if (i < 0 || i >= steps.Count - 1) return;
                double u = (t - steps[i]) / (steps[i + 1] - steps[i]);
                bool left = i % 2 == 0;
                float side = left ? 1 + asym : 1 - asym, tire = 1 - fade * (float)(t / seconds);
                float lift = (float)Math.Sin(Math.PI * u), kick = (float)Math.Sin(Math.PI * Math.Min(1, u * 1.25));
                if (fake)
                {
                    if (left) { p.BendL += spec.Bend * lift * side; p.HeelL += spec.Heel * k * lift * side; }
                    else { p.BendR += spec.Bend * lift * side; p.HeelR += spec.Heel * k * lift * side; }
                }
                else
                {
                    float hip = spec.Hip * lift * side * tire, knee = Math.Max(hip, spec.Knee * kick * side * tire);
                    if (left) { p.ThighL = hip; p.KneeFlexL = knee; } else { p.ThighR = hip; p.KneeFlexR = knee; }
                    // Body height over a step: the stance leg carries it from touchdown (u = 0) through mid-stance.
                    double mid = spec.Stance * .5;
                    float wave = (float)(.5 - .5 * Math.Cos(2 * Math.PI * (u - mid)));
                    p.Lift += spec.Stance > .5f ? -spec.Bounce * k * wave : spec.Bounce * k * wave * tire;
                }
                float swing = (float)Math.Sin(Math.PI * (i + u)) * spec.Arm;
                p.SwingL += swing; p.SwingR -= swing;
            });
            return (int)Math.Round(60 * (steps.Count - 1) / steps[steps.Count - 1]);
        }

        // Standing life: sway side to side, breathing, a nod now and then, knees softening a little.
        private static void Alive(Timeline tl, double end, Random random, float amount)
        {
            double sway = .18 + random.NextDouble() * .12, breath = .22 + random.NextDouble() * .08, phase = random.NextDouble() * 6;
            tl.Add(0, end, (t, p) =>
            {
                p.X += amount * .025f * (float)Math.Sin(2 * Math.PI * sway * t + phase);
                p.SideLean += amount * 1.5f * (float)Math.Sin(2 * Math.PI * sway * t + phase + 1);
                p.Breath += amount * .006f * (float)Math.Sin(2 * Math.PI * breath * t);
                p.Nod += amount * 4f * (float)Math.Sin(2 * Math.PI * .13 * t + phase);
                p.KneeSoft += amount * 4f * (float)(1 + Math.Sin(2 * Math.PI * .07 * t + phase));
            });
        }

        public const double CalibrationSeconds = 3;

        private static Timeline Moves(Case c, Random random, double start)
        {
            var tl = new Timeline();
            float tempo = c.Tempo, size = c.Tempo < 1 ? .85f : c.Tempo > 1 ? 1.15f : 1f, h = c.Height;
            double t = start;
            // Small and slow crouch: knees about 70 degrees, trunk 35.
            t += Crouch(tl, t, 70 * size, 35 * size, .9 * tempo, .8 * tempo, .7 * tempo) + 1.4 * tempo;
            // Deep squat.
            t += Crouch(tl, t, 110, 40, .5 * tempo, 1.0 * tempo, .5 * tempo) + 1.4 * tempo;
            // Low jump (hips up about 6% of the height) and high jump (18%).
            t += Jump(tl, t, .06f * h * size, 25, 15) + 1.4 * tempo;
            t += Jump(tl, t, .18f * h * size, 35, 40) + 1.4 * tempo;
            // Side steps: about a third of the height sideways.
            t += SideStep(tl, t, -.3f * h * size, 1.2 * tempo) + 1.2 * tempo;
            t += SideStep(tl, t, .3f * h * size, 1.2 * tempo) + 1.2 * tempo;
            // Fast in a row: two jumps, a quick duck, a jump right after it.
            t += Jump(tl, t, .12f * h, 30, 25) + .45 * tempo;
            t += Jump(tl, t, .12f * h, 30, 25) + .9 * tempo;
            t += Crouch(tl, t, 90, 35, .25, .6, .25) + .35;
            t += Jump(tl, t, .12f * h, 30, 25) + 2.5;
            tl.End = t;
            return tl;
        }

        private static Timeline Calm(Case c, Random random, double start)
        {
            var tl = new Timeline();
            double end = start + 22;
            // Scratching: one hand to the other arm, then the other hand to the face, a weight shift between.
            tl.Add(start + 3, 3, (t, p) => { float e = Envelope(t, .5, 2, .5); p.ScratchR += e; p.Nod += 6 * e; });
            tl.Add(start + 8, 2, (t, p) => { p.X += .05f * Envelope(t, .6, .8, .6); });
            tl.Add(start + 12, 3, (t, p) => { float e = Envelope(t, .5, 2, .5); p.ScratchL += e * .8f; });
            tl.Add(start + 17, 2.5, (t, p) => { p.KneeSoft += 12 * Envelope(t, .8, .9, .8); });
            tl.Label(PoseAction.Stand, start, end);
            tl.End = end;
            return tl;
        }

        private static Timeline Running(Case c, Random random, double start)
        {
            var tl = new Timeline();
            double t = start;
            var jog = SpecOf(Gait.Jog).Scaled(random, .1f); jog.Cadence = 130 * (1 + .03f * (float)(random.NextDouble() * 2 - 1));
            int spm = Run(tl, t, 7, jog, c.Height, random); tl.Label(PoseAction.Run, t, t + 7, spm); t += 7;
            t += Jump(tl, t, .15f * c.Height, 30, 30) + .6;
            var sprint = SpecOf(Gait.Sprint).Scaled(random, .1f); sprint.Cadence = 176 * (1 + .03f * (float)(random.NextDouble() * 2 - 1));
            spm = Run(tl, t, 7, sprint, c.Height, random); tl.Label(PoseAction.Sprint, t, t + 7, spm); t += 7;
            t += Jump(tl, t, .15f * c.Height, 30, 30) + .6;
            tl.Label(PoseAction.Stand, t, t + 3); t += 3;
            tl.End = t;
            return tl;
        }

        private static Timeline Arms(Case c, Random random, double start)
        {
            var tl = new Timeline();
            double t = start;
            for (int i = 0; i < 3; i++)
            {
                double rise = .4 * c.Tempo, hold = .9 * c.Tempo;
                tl.Add(t, rise * 2 + hold, (lt, p) => { float e = Envelope(lt, rise, hold, rise); p.UpL += e; p.UpR += e; });
                tl.Label(PoseAction.ArmsUp, t, t + rise + hold);
                t += rise * 2 + hold + 1.5;
            }
            for (int i = 0; i < 2; i++)
            {
                tl.Add(t, 2.1, (lt, p) => { float e = Envelope(lt, .4, 1.3, .4); p.CrossL += e; p.CrossR += e; });
                tl.Label(PoseAction.Cross, t, t + 1.7);
                t += 2.1 + 1.5;
            }
            t += Crouch(tl, t, 95, 35, .4, .9, .4) + 1.4;
            t += Jump(tl, t, .12f * c.Height, 30, 25) + 2.5;
            tl.End = t;
            return tl;
        }

        // One gait in place for 10 s (labelled with its true steps a minute), then standing (0).
        private static Timeline PaceGait(Case c, Random random, double start)
        {
            var tl = new Timeline();
            double t = start, run = 10;
            var spec = SpecOf(c.Gait).Scaled(random, .1f);
            // The stage a gait belongs to: under 100 steps a minute walking, from 150 sprinting, fakes standing.
            PoseAction Stage(int spm) => spec.Hip <= 0 ? PoseAction.Stand : spm >= 150 ? PoseAction.Sprint : spm > 100 ? PoseAction.Run : PoseAction.Walk;
            if (c.Gait == Gait.JogJump)
            {
                for (int i = 0; i < 3; i++)
                {
                    int spm = Run(tl, t, 3.5, spec, c.Height, random); tl.Label(Stage(spm), t, t + 3.5, spm); t += 3.5;
                    t += Jump(tl, t, .15f * c.Height, 30, 30);
                }
                run = 0;
            }
            else
            {
                int spm = Run(tl, t, run, spec, c.Height, random);
                if (spec.Hip <= 0) tl.Label(PoseAction.Stand, t, t + run); else tl.Label(Stage(spm), t, t + run, spm);
            }
            t += run;
            tl.Label(PoseAction.Stand, t + .5, t + 3); t += 3;
            tl.End = t;
            return tl;
        }

        // ---- Build ----

        public static void Build(Case c, out PoseRecording recording, out List<PoseLabel> labels)
        {
            var random = new Random(c.Seed);
            var cam = new Cam(c);
            double start = CalibrationSeconds + .5;
            Timeline tl;
            Timeline second = null;
            double swapAt = -1;
            switch (c.Script)
            {
                case Script.Moves: tl = Moves(c, random, start); break;
                case Script.Tutorial: tl = TutorialMoves(c, random, start); break;
                case Script.Calm: tl = Calm(c, random, start); break;
                case Script.Run: tl = Running(c, random, start); break;
                case Script.Arms: tl = Arms(c, random, start); break;
                case Script.Pace: tl = PaceGait(c, random, start); break;
                case Script.Swap:
                    {
                        // The first person plays a little, walks off to the side; the second steps in at once and plays without a calibration.
                        tl = new Timeline();
                        double t = start;
                        t += Jump(tl, t, .15f * c.Height) + 1.5;
                        t += Crouch(tl, t, 95, 35, .4, .8, .4) + 1.5;
                        swapAt = t;
                        var two = new Case { Height = c.Height2, Tempo = 1 };
                        // The newcomer stands two seconds (the baseline follows them), then moves.
                        second = Moves(two, random, swapAt + 2.5);
                        second.Labels.Insert(0, new PoseLabel { Action = PoseAction.Stand, Start = swapAt + .5, End = swapAt + 2.5 });
                        break;
                    }
                default: throw new ArgumentException("script");
            }
            double end = Math.Max(tl.End, second?.End ?? 0) + .5;
            Alive(tl, end, random, c.Script == Script.Calm ? 1f : .5f);
            if (second != null) Alive(second, end, random, .5f);

            recording = new PoseRecording();
            recording.Meta["source"] = PoseRecording.SourceSynthetic;
            recording.Meta["style"] = PlayStyle.FullBody.ToString();
            recording.Meta["camera"] = "640x480@30";
            recording.Meta["model"] = "synthetic-3d";
            recording.Meta["person"] = "script";
            recording.Meta["note"] = "극단 합성 세트 " + c.Name + ": 3D 막대 몸을 핀홀 카메라로 투영. 실제 인식 정확도가 아님";

            var body = new Body(c.Height);
            var body2 = second != null ? new Body(c.Height2) : null;
            float half = cam.HalfWidthAt(c.Distance);
            float x0 = c.Placement == Placement.Edge ? .55f * half : c.Placement == Placement.HalfOut ? .92f * half : 0f;
            if (random.Next(2) == 0) x0 = -x0;
            var near = new List<bool>(); var far = new List<bool>(); var times = new List<double>(); int lost = 0;
            var noise = new Noise { ZRandom = new Random(c.Seed * 7 + 1) };
            for (int f = 0; f * (1 / Fps) < end; f++)
            {
                double t = f / Fps;
                bool swapped = second != null && t >= swapAt;
                var b = swapped ? body2 : body;
                var p = new Pose { X = x0, Z = swapped ? c.Distance2 : Depth(c, t, start, random), Height = b.H };
                // The swap: the first walks out sideways over a second, the picture is empty a moment, the second appears.
                if (second != null && t >= swapAt - 1 && t < swapAt) p.X += (float)((t - swapAt + 1) * 1.5 * half);
                if (second != null && t >= swapAt && t < swapAt + .3) p.Absent = true;
                foreach (var move in (swapped ? second : tl).Moves) move(t, p);
                var frame = Frame(p, b, cam, t, c.Jitter, random, noise, out bool isNear, out bool isFar);
                recording.Frames.Add(frame);
                times.Add(t); near.Add(isNear); far.Add(isFar);
                // No face and no shoulder in the picture (cut off): the lost-tracking screen's case, not readable either.
                if (!frame.HasPose && !p.Absent) lost++;
            }
            labels = new List<PoseLabel>(tl.Labels);
            if (second != null)
            {
                labels.RemoveAll(l => l.Start >= swapAt - 1); labels.AddRange(second.Labels);
                // Walking off to the right is a real side step on the way out.
                labels.Add(new PoseLabel { Action = PoseAction.SideRight, Start = swapAt - 1, End = swapAt });
            }
            // Distance labels from the geometry: too close (a part of the body cut off) or too far (the body small).
            // Readable: never off the picture or too small for more than 0.3 s at a time, and under 5% of the frames in all
            // (a high jump may lift the head out for a moment). The distance icon must stay off in these.
            int off = 0, spell = 0, longest = 0;
            for (int i = 0; i < near.Count; i++) { bool o = near[i] || far[i] || (!recording.Frames[i].HasPose && !(second != null && times[i] >= swapAt && times[i] < swapAt + .3)); if (o) { off++; spell++; longest = Math.Max(longest, spell); } else spell = 0; }
            c.Readable = c.Placement != Placement.HalfOut && off <= near.Count / 20 && longest <= .3 * Fps;
            AddRuns(labels, PoseAction.TooClose, times, near);
            AddRuns(labels, PoseAction.TooFar, times, far);
            labels.Sort((a, b) => a.Start.CompareTo(b.Start));
        }

        // Walking toward or away from the camera after the calibration.
        private static float Depth(Case c, double t, double start, Random random)
        {
            double z0 = c.Distance, since = Math.Max(0, t - start);
            double z;
            switch (c.Motion)
            {
                // Slow: 1 m toward (or away from) the camera over 4 s, then a quicker step back to the start (1 s), again and again.
                case Motion.InSlow: z = z0 + .5 - Saw(since, 4, 1); break;
                case Motion.OutSlow: z = z0 - .5 + Saw(since, 4, 1); break;
                // Fast: 0.9 m in 0.8 s, then back slowly over 5 s.
                case Motion.InFast: z = z0 + .45 - .9 / 1.0 * Saw(since, .8, 5); break;
                case Motion.OutFast: z = z0 - .45 + .9 / 1.0 * Saw(since, .8, 5); break;
                case Motion.Wander: z = z0 + .5 * Math.Sin(2 * Math.PI * since / 6); break;
                default: z = z0; break;
            }
            return (float)Math.Max(.8, Math.Min(6.5, z));
        }

        // 0 to 1 m over rise seconds, back to 0 over fall seconds, repeated.
        private static double Saw(double t, double rise, double fall)
        {
            double p = t % (rise + fall);
            return p < rise ? Smooth(p / rise) : 1 - Smooth((p - rise) / fall);
        }

        // Body share of the picture height under which the person is too far to read well (CameraDistance uses the same rule:
        // nose to the lower ankle, or the shoulder width times ShoulderToBody when that is larger, so a crouch is not "far").
        public const float FarShare = .33f, ShoulderToBody = 3.6f;

        // Landmark error like a BlazePose landmark model: jitter that drifts over a few frames (not white), more on fast
        // limbs, and now and then a limb joint whose confidence drops for a few frames while its guess wanders.
        private sealed class Noise
        {
            public readonly float[] X = new float[PoseFrame.Count], Y = new float[PoseFrame.Count], LastX = new float[PoseFrame.Count], LastY = new float[PoseFrame.Count];
            public readonly int[] Drop = new int[PoseFrame.Count];
            public bool Started;
            // Depth error, from its own random stream so the x and y error stay as they were before depth was written.
            public readonly float[] Z = new float[PoseFrame.Count];
            public Random ZRandom = new Random(4711);
        }
        // Depth like BlazePose's z: toward the camera is negative, the hips' midpoint is 0, in picture widths like x. Its
        // size against x is not well known: the owner's clip (knee analysis 2026-12-04) reads a knee lifted forward about
        // 4 times as far as the geometry, so the set uses ZGain 4 (QA runs 2 and 6 too). ZNoise is the depth error as a
        // share of the body's picture height (the owner standing: the knees' forward gap within .37 torsos 95% of the time).
        public static float ZGain = 4f, ZNoise = .03f;
        private static PoseFrame Frame(Pose p, Body b, Cam cam, double time, float jitter, Random random, Noise noise, out bool near, out bool far)
        {
            // The camera's own picture aspect (the upper-body set sets its own; the matrix webcam is 4:3).
            float Aspect = cam.Aspect;
            var frame = new PoseFrame { HasPose = !p.Absent, Time = time, Aspect = Aspect };
            near = far = false;
            if (p.Absent) return frame;
            var joints = Joints(p, b);
            var xs = new float[PoseFrame.Count]; var ys = new float[PoseFrame.Count]; var front = new bool[PoseFrame.Count];
            for (int i = 0; i < PoseFrame.Count; i++) front[i] = cam.Project(joints[i], out xs[i], out ys[i]);
            var hipMid = new V((joints[PoseJoint.LeftHip].X + joints[PoseJoint.RightHip].X) * .5f, (joints[PoseJoint.LeftHip].Y + joints[PoseJoint.RightHip].Y) * .5f, (joints[PoseJoint.LeftHip].Z + joints[PoseJoint.RightHip].Z) * .5f);
            double hipDepth = Math.Max(.1, cam.Depth(hipMid)), zPerMetre = ZGain * cam.Focal / hipDepth / Aspect;
            float nose = ys[PoseJoint.Nose], ankle = Math.Max(ys[PoseJoint.LeftAnkle], ys[PoseJoint.RightAnkle]);
            float span = ankle - nose;
            if (cam.Upper) span = Math.Abs(xs[PoseJoint.LeftShoulder] - xs[PoseJoint.RightShoulder]) * Aspect * ShoulderToBody;
            // The landmark model's error is a share of the body box.
            float sigma = jitter * Math.Max(.1f, span);
            bool In(int i) => front[i] && xs[i] >= .01f && xs[i] <= .99f && ys[i] >= .01f && ys[i] <= .99f;
            // BlazePose needs the face or the shoulders to find a person.
            if (!(In(PoseJoint.LeftShoulder) || In(PoseJoint.RightShoulder)) && !In(PoseJoint.Nose)) { frame.HasPose = false; return frame; }
            near = !In(PoseJoint.Nose) || !In(PoseJoint.LeftAnkle) || !In(PoseJoint.RightAnkle);
            float shoulders = Math.Abs(xs[PoseJoint.LeftShoulder] - xs[PoseJoint.RightShoulder]) * Aspect;
            far = !near && Math.Max(span, shoulders * ShoulderToBody) < FarShare;
            frame.ObjectScale = Math.Min(1f, span * 1.1f);
            for (int i = 0; i < PoseFrame.Count; i++)
            {
                // Fast joints blur: up to twice the jitter at a body height a second.
                float speed = noise.Started ? (float)Math.Sqrt((xs[i] - noise.LastX[i]) * (xs[i] - noise.LastX[i]) + (ys[i] - noise.LastY[i]) * (ys[i] - noise.LastY[i])) * (float)Fps / Math.Max(.1f, span) : 0;
                noise.LastX[i] = xs[i]; noise.LastY[i] = ys[i];
                float level = sigma * (i >= 13 ? 1.5f : 1f) * (1 + Math.Min(1f, speed));
                // Drifting error: each frame keeps 70% of the last one.
                noise.X[i] = .7f * noise.X[i] + .714f * level * Gauss(random); noise.Y[i] = .7f * noise.Y[i] + .714f * level * Gauss(random);
                bool inside = In(i);
                // Joints off the picture are still guessed by the model, with a low visibility.
                float v = inside ? .93f + (float)random.NextDouble() * .06f : .05f + (float)random.NextDouble() * .2f;
                // Near the picture edge the visibility falls off.
                if (inside) { float edge = Math.Min(Math.Min(xs[i], 1 - xs[i]), Math.Min(ys[i], 1 - ys[i])); if (edge < .04f) v *= .6f + 10 * edge; }
                // A limb end (elbows, wrists, hands, knees, ankles, feet) loses confidence for 2 to 8 frames about once every 8 s.
                if (i >= 13 && i != PoseJoint.LeftHip && i != PoseJoint.RightHip && noise.Drop[i] == 0 && random.NextDouble() < .004) noise.Drop[i] = 2 + random.Next(7);
                float ex = noise.X[i], ey = noise.Y[i];
                if (noise.Drop[i] > 0) { noise.Drop[i]--; v = Math.Min(v, .3f + (float)random.NextDouble() * .25f); ex += 3 * level * Gauss(random); ey += 3 * level * Gauss(random); }
                noise.Z[i] = .7f * noise.Z[i] + .714f * ZNoise * Math.Max(.1f, span) / Aspect * Gauss(noise.ZRandom);
                float z = (float)((cam.Depth(joints[i]) - hipDepth) * zPerMetre) + noise.Z[i];
                frame.Points[i] = new PoseLandmark { X = xs[i] + ex, Y = ys[i] + ey, Z = z, Visibility = Math.Min(1f, v) };
            }
            noise.Started = true;
            return frame;
        }

        private static void AddRuns(List<PoseLabel> labels, PoseAction action, List<double> times, List<bool> flags)
        {
            int startIndex = -1;
            for (int i = 0; i <= flags.Count; i++)
            {
                bool on = i < flags.Count && flags[i];
                if (on && startIndex < 0) startIndex = i;
                if (!on && startIndex >= 0) { labels.Add(new PoseLabel { Action = action, Start = times[startIndex], End = times[i - 1] }); startIndex = -1; }
            }
        }

        private static float Gauss(Random random) { double u1 = 1 - random.NextDouble(), u2 = random.NextDouble(); return (float)(Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2)); }
        private static float Rad(float degrees) => degrees * (float)Math.PI / 180f;
    }
}

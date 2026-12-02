using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Mongscape.Domain;
using Mongscape.Infrastructure;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // The extreme synthetic set (SyntheticPoseMatrix, docs/POSE_RECORDINGS.md): hundreds of scripted 3D bodies seen at every
    // distance, height, camera tilt and side position, walking toward or away from the camera while they move. The full
    // set is scored into Logs/PoseScorecardExtreme.md; the readable part (whole body in the picture, big enough) must stay
    // well recognised with almost no false recognitions.
    public sealed class SyntheticPoseMatrixTests
    {
        public static string ReportPath => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../Logs/PoseScorecardExtreme.md"));

        private static PoseScorecard.Result Run(SyntheticPoseMatrix.Case c)
        {
            SyntheticPoseMatrix.Build(c, out var recording, out var labels);
            return PoseScorecard.Score(c.Name, recording, labels);
        }
        private static SyntheticPoseMatrix.Case Case(SyntheticPoseMatrix.Script script, float height, float distance, SyntheticPoseMatrix.Motion motion,
            SyntheticPoseMatrix.CameraSetup camera = SyntheticPoseMatrix.CameraSetup.Level, int seed = 7)
            => new SyntheticPoseMatrix.Case { Name = "test", Script = script, Height = height, Distance = distance, Motion = motion, Camera = camera, Seed = seed };
        private static int False(PoseScorecard.Result r, PoseAction action) => r.Lines.TryGetValue(action, out var line) ? line.False : 0;
        private static int Hits(PoseScorecard.Result r, PoseAction action) => r.Lines.TryGetValue(action, out var line) ? line.Hits : 0;

        [Test] public void TheSetIsBigAndEveryRecordingIsLabelled()
        {
            var cases = SyntheticPoseMatrix.Cases();
            Assert.GreaterOrEqual(cases.Count, 600);
            Assert.AreEqual(cases.Count, cases.Select(c => c.Name).Distinct().Count(), "names are unique");
            foreach (var c in cases.Where((c, i) => i % 37 == 0))
            {
                SyntheticPoseMatrix.Build(c, out var recording, out var labels);
                Assert.IsTrue(recording.Synthetic, c.Name);
                Assert.Greater(recording.Frames.Count, 300, c.Name);
                Assert.IsNotEmpty(labels.Where(l => l.Action != PoseAction.TooClose && l.Action != PoseAction.TooFar), c.Name + " has action labels");
            }
        }

        // Standing still while walking a metre toward or away from the camera, quickly or slowly: nothing happens.
        [TestCase(SyntheticPoseMatrix.Motion.InFast)][TestCase(SyntheticPoseMatrix.Motion.OutFast)]
        [TestCase(SyntheticPoseMatrix.Motion.InSlow)][TestCase(SyntheticPoseMatrix.Motion.OutSlow)][TestCase(SyntheticPoseMatrix.Motion.Wander)]
        public void WalkingTowardOrAwayFromTheCameraIsNeitherAJumpNorACrouch(SyntheticPoseMatrix.Motion motion)
        {
            foreach (var camera in new[] { SyntheticPoseMatrix.CameraSetup.Level, SyntheticPoseMatrix.CameraSetup.LowUp, SyntheticPoseMatrix.CameraSetup.HighDown })
            {
                var r = Run(Case(SyntheticPoseMatrix.Script.Calm, 1.7f, 3f, motion, camera));
                Assert.AreEqual(0, False(r, PoseAction.Jump), camera + " jump");
                Assert.AreEqual(0, False(r, PoseAction.Crouch), camera + " crouch");
                Assert.AreEqual(0, False(r, PoseAction.SideLeft) + False(r, PoseAction.SideRight), camera + " lane");
            }
        }

        // Moving while walking toward the camera: the jumps and crouches still count, nothing extra.
        [Test] public void MovesStillCountWhileWalkingTowardTheCamera()
        {
            var r = Run(Case(SyntheticPoseMatrix.Script.Moves, 1.6f, 2.8f, SyntheticPoseMatrix.Motion.Wander));
            Assert.GreaterOrEqual(Hits(r, PoseAction.Jump), 4, "jumps");
            Assert.GreaterOrEqual(Hits(r, PoseAction.Crouch), 3, "crouches");
            Assert.AreEqual(0, False(r, PoseAction.Jump) + False(r, PoseAction.Crouch), "false jumps or crouches");
        }

        // Someone clearly smaller or bigger comes back after a short gap: the classifier re-takes the baseline at once.
        [Test] public void AnotherBodyAfterAGapIsRebaselinedAtOnce()
        {
            var c = new SyntheticPoseMatrix.Case { Name = "swap", Script = SyntheticPoseMatrix.Script.Swap, Height = 1.9f, Height2 = 1.2f, Distance = 2.6f, Distance2 = 2.6f, Seed = 5 };
            SyntheticPoseMatrix.Build(c, out var recording, out _);
            var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.FullBody);
            var smoother = new LandmarkSmoother(); var frame = new PoseFrame(); var tuning = new MotionTuning();
            bool gap = false, rebased = false;
            foreach (var source in recording.Frames)
            {
                frame.CopyFrom(source); if (frame.HasPose) smoother.Apply(frame, tuning);
                classifier.Update(frame);
                if (!frame.HasPose && classifier.Calibrated) gap = true;
                if (gap && classifier.Debug.Rebasing) rebased = true;
            }
            Assert.IsTrue(gap, "the swap has a gap"); Assert.IsTrue(rebased, "the newcomer was re-baselined");
        }

        // A tall player leaves and a child steps in at once (no calibration): the baseline is re-taken from the child.
        [TestCase(1.9f, 1.1f)][TestCase(1.1f, 1.7f)]
        public void AnotherPersonIsReadWithoutANewCalibration(float first, float second)
        {
            var c = new SyntheticPoseMatrix.Case { Name = "swap", Script = SyntheticPoseMatrix.Script.Swap, Height = first, Height2 = second, Distance = 2.6f, Distance2 = 2.6f, Seed = 3 };
            var r = Run(c);
            Assert.GreaterOrEqual(Hits(r, PoseAction.Jump), 5, "jumps of both people");
            Assert.GreaterOrEqual(Hits(r, PoseAction.Crouch), 4, "crouches of both people");
            Assert.LessOrEqual(False(r, PoseAction.Jump) + False(r, PoseAction.Crouch), 1);
        }

        // After the calibration the player shifts a little to the side (inside the centre zone) and stands still: the
        // baseline slowly follows. With both hands held over the head (a move) it stays where it was.
        [Test] public void TheBaselineFollowsAPlayerStandingStillButNotOneMoving()
        {
            float Moved(bool armsUp)
            {
                SyntheticPoseMatrix.Build(Case(SyntheticPoseMatrix.Script.Calm, 1.7f, 2.8f, SyntheticPoseMatrix.Motion.Still), out var recording, out _);
                var classifier = new MotionClassifier(new MotionTuning()); classifier.SetStyle(PlayStyle.FullBody);
                var smoother = new LandmarkSmoother(); var frame = new PoseFrame(); var tuning = new MotionTuning();
                float start = float.NaN;
                foreach (var source in recording.Frames)
                {
                    if (source.Time > 20) break;
                    frame.CopyFrom(source);
                    if (frame.Time > 4)
                    {
                        // Shifted .03 of the picture width (about a fifth of a torso), standing still there.
                        for (int i = 0; i < PoseFrame.Count; i++) frame.Points[i].X += .03f;
                        if (armsUp) foreach (int w in new[] { PoseJoint.LeftWrist, PoseJoint.RightWrist }) frame.Points[w].Y = frame.Points[PoseJoint.Nose].Y - .08f;
                    }
                    smoother.Apply(frame, tuning);
                    classifier.Update(frame);
                    if (classifier.Calibrated && float.IsNaN(start) && frame.Time > 3.5) start = classifier.Baseline(frame.Aspect).CentreX;
                }
                Assert.AreEqual(0, classifier.Reading.Lane, "the shift stays inside the centre zone");
                return (classifier.Baseline(4f / 3f).CentreX - start) / .03f;
            }
            float still = Moved(false), moving = Moved(true);
            Assert.Greater(still, .5f, "standing still: the baseline came at least half way (" + still + ")");
            Assert.Less(moving, .1f, "hands up: the baseline stayed (" + moving + ")");
        }

        [Test] public void DistanceIconShowsWhenCutOffOrSmall()
        {
            DistanceState Seen(float height, float distance)
            {
                SyntheticPoseMatrix.Build(Case(SyntheticPoseMatrix.Script.Calm, height, distance, SyntheticPoseMatrix.Motion.Still), out var recording, out _);
                var guide = new DistanceGuide();
                foreach (var f in recording.Frames) guide.Update(f, PlayStyle.FullBody, f.Time);
                return guide.State;
            }
            Assert.AreEqual(DistanceState.TooClose, Seen(1.7f, 1.2f), "head and feet cut off");
            Assert.AreEqual(DistanceState.Ok, Seen(1.7f, 2.8f));
            Assert.AreEqual(DistanceState.TooFar, Seen(1.1f, 5f), "a child far away");
            Assert.AreEqual(DistanceState.Ok, CameraDistance.Check(null, PlayStyle.Keyboard));
            // The icon waits 0.8 s before it shows and goes 0.3 s after the problem is gone.
            var guide2 = new DistanceGuide(); var near = new PoseFrame { HasPose = true }; var good = new PoseFrame { HasPose = true };
            SyntheticPoseMatrix.Build(Case(SyntheticPoseMatrix.Script.Calm, 1.7f, 1.2f, SyntheticPoseMatrix.Motion.Still), out var closeRec, out _);
            SyntheticPoseMatrix.Build(Case(SyntheticPoseMatrix.Script.Calm, 1.7f, 2.8f, SyntheticPoseMatrix.Motion.Still), out var goodRec, out _);
            near.CopyFrom(closeRec.Frames[10]); good.CopyFrom(goodRec.Frames[10]);
            Assert.AreEqual(DistanceState.Ok, guide2.Update(near, PlayStyle.FullBody, 0)); Assert.AreEqual(DistanceState.Ok, guide2.Update(near, PlayStyle.FullBody, .7));
            Assert.AreEqual(DistanceState.TooClose, guide2.Update(near, PlayStyle.FullBody, .85));
            Assert.AreEqual(DistanceState.TooClose, guide2.Update(good, PlayStyle.FullBody, .9)); Assert.AreEqual(DistanceState.Ok, guide2.Update(good, PlayStyle.FullBody, 1.25));
        }

        // The whole set: writes Logs/PoseScorecardExtreme.md and holds it to its targets (ExtremeShortfalls).
        [Test] public void ExtremeSetScorecard()
        {
            var results = ScoreAll();
            string report = Report(results);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, report);
            TestContext.WriteLine(report);
            var shortfalls = ExtremeShortfalls(results);
            Assert.IsEmpty(shortfalls, string.Join("\n", shortfalls));
        }

        public static List<(SyntheticPoseMatrix.Case Case, PoseScorecard.Result Result)> ScoreAll(MotionTuning tuning = null)
        {
            var results = new List<(SyntheticPoseMatrix.Case, PoseScorecard.Result)>();
            foreach (var c in SyntheticPoseMatrix.Cases())
            {
                SyntheticPoseMatrix.Build(c, out var recording, out var labels);
                results.Add((c, PoseScorecard.Score(c.Name, recording, labels, tuning)));
            }
            return results;
        }

        public static string Report(List<(SyntheticPoseMatrix.Case Case, PoseScorecard.Result Result)> results)
        {
            var all = results.Select(x => x.Result).ToList(); var readable = results.Where(x => x.Case.Readable).Select(x => x.Result).ToList();
            var text = new StringBuilder("# [합성] 극단 가짜 녹화 점수표 (실제 정확도 아님)\n\n");
            text.AppendLine("## 전체 " + all.Count + "개\n");
            PoseScorecard.TotalTable(text, all, "[합성] ");
            text.AppendLine("\n제자리 달리기 중 잘못된 점프: " + all.Sum(r => r.JumpsWhileRunning) + "회\n");
            text.AppendLine("## 읽을 수 있는 거리 " + readable.Count + "개 (몸 전체가 화면 안에 90% 이상, 반쯤 나간 경우 제외)\n");
            PoseScorecard.TotalTable(text, readable, "[합성] ");
            text.AppendLine("\n## 제자리 달리기 걸음새별 (읽을 수 있는 거리)\n");
            foreach (var gait in (SyntheticPoseMatrix.Gait[])Enum.GetValues(typeof(SyntheticPoseMatrix.Gait)))
            {
                text.AppendLine("### " + gait + "\n");
                PoseScorecard.TotalTable(text, results.Where(x => x.Case.Readable && x.Case.Script == SyntheticPoseMatrix.Script.Pace && x.Case.Gait == gait).Select(x => x.Result), "[합성] ");
                text.AppendLine();
            }
            return text.ToString();
        }

        // Every target the set misses (empty when all hold). The floors sit a little under today's results, so a change
        // that makes recognition worse fails here; known weak spots (KneeBend, Shuffle) are held at today's level.
        public static List<string> ExtremeShortfalls(List<(SyntheticPoseMatrix.Case Case, PoseScorecard.Result Result)> results)
        {
            var misses = new List<string>();
            void AtLeast(string what, double value, double floor) { if (double.IsNaN(value) || value < floor) misses.Add(what + " " + (value * 100).ToString("0.0") + "% < " + (floor * 100).ToString("0") + "%"); }
            var readable = results.Where(x => x.Case.Readable).Select(x => x.Result).ToList();
            var total = PoseScorecard.Total(readable);
            double Acc(SortedDictionary<PoseAction, PoseScorecard.Line> t, PoseAction a) => t.TryGetValue(a, out var l) ? l.Accuracy : double.NaN;
            foreach (var (action, floor) in new[] { (PoseAction.Jump, .85), (PoseAction.Crouch, .9), (PoseAction.SideLeft, .9), (PoseAction.SideRight, .9), (PoseAction.ArmsUp, .9), (PoseAction.Cross, .9) })
                AtLeast("[합성] " + PoseScorecard.Korean(action), Acc(total, action), floor);
            int wrong = PoseScorecard.EventActions.Sum(a => total.TryGetValue(a, out var l) ? l.False : 0);
            // One left (an arms-up while turning); a running bounce read as a jump under a tilted camera makes it two.
            if (wrong > 1) misses.Add("[합성] false recognitions in the readable set: " + wrong + " > 1");
            // The distance icon never shows where the whole body is in view and big enough.
            int icon = results.Where(x => x.Case.Readable).Sum(x => (x.Result.Lines.TryGetValue(PoseAction.TooClose, out var c) ? c.Correct + c.FalseFrames : 0) + (x.Result.Lines.TryGetValue(PoseAction.TooFar, out var f) ? f.Correct + f.FalseFrames : 0));
            if (icon > 0) misses.Add("distance icon showed in the readable set for " + icon + " frames");
            int calm = results.Where(x => x.Case.Readable && x.Case.Script == SyntheticPoseMatrix.Script.Calm).Sum(x => PoseScorecard.EventActions.Sum(a => x.Result.Lines.TryGetValue(a, out var l) ? l.False : 0));
            if (calm > 0) misses.Add("[합성] standing still (sway, breathing, scratching) recognised something: " + calm);
            var everything = PoseScorecard.Total(results.Select(x => x.Result));
            AtLeast("too close icon", Acc(everything, PoseAction.TooClose), .8);
            AtLeast("too far icon", Acc(everything, PoseAction.TooFar), .8);
            // Running in place, readable: the pace stage of each gait (standing still for the two fakes).
            // Walking in place stays lower on purpose (docs/reports/POSE_ROUND2.md: a high camera hides part of a small foot
            // lift, and a lower line would count raised heels as steps); the floor holds it at today's level.
            foreach (var (gait, action, floor) in new[] { (SyntheticPoseMatrix.Gait.Walk, PoseAction.Walk, .65), (SyntheticPoseMatrix.Gait.Jog, PoseAction.Run, .95), (SyntheticPoseMatrix.Gait.JogJump, PoseAction.Run, .9),
                (SyntheticPoseMatrix.Gait.Sprint, PoseAction.Sprint, .95), (SyntheticPoseMatrix.Gait.HighKnee, PoseAction.Sprint, .95), (SyntheticPoseMatrix.Gait.HeelRaise, PoseAction.Stand, .95),
                (SyntheticPoseMatrix.Gait.KneeBend, PoseAction.Stand, .95), (SyntheticPoseMatrix.Gait.Shuffle, PoseAction.Sprint, .95) })
            {
                var t = PoseScorecard.Total(results.Where(x => x.Case.Readable && x.Case.Script == SyntheticPoseMatrix.Script.Pace && x.Case.Gait == gait).Select(x => x.Result));
                AtLeast("[합성] " + gait + " " + PoseScorecard.Korean(action), Acc(t, action), floor);
            }
            return misses;
        }

        // MONGSCAPE_WRITE_POSE_MATRIX=1 writes every recording and its labels to Unity/Logs/PoseMatrix (not committed: about
        // 600 files) for a look or for the Pose Scorecard menu; otherwise nothing is written.
        [Test] public void ExtremeSyntheticSetCanBeWritten()
        {
            if (Environment.GetEnvironmentVariable("MONGSCAPE_WRITE_POSE_MATRIX") != "1") { Assert.Pass("Set MONGSCAPE_WRITE_POSE_MATRIX=1 to write the set"); return; }
            string folder = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../Logs/PoseMatrix"));
            Directory.CreateDirectory(folder);
            foreach (var c in SyntheticPoseMatrix.Cases())
            {
                SyntheticPoseMatrix.Build(c, out var recording, out var labels);
                PoseRecordingFiles.Write(Path.Combine(folder, c.Name + PoseRecordingFiles.GzipExtension), recording);
                PoseRecordingFiles.WriteLabels(Path.Combine(folder, c.Name + PoseRecordingFiles.LabelsExtension), labels);
            }
        }

        // The upper-body set (SyntheticPoseMatrixUpper, owner 2026-12-02): seated in front of a laptop (45 to 75 cm) or a
        // webcam 1 to 1.6 m away, each move four times among the others. The T jump and the reach read the elbows, so they
        // work at the laptop once the shoulders fit CalibrationGate.CloseShoulderShare; the moves that pass a T on the way
        // (arms up, a stretch, hands behind the head, the pull-down) stay no jump and the T stays no reach.
        private static Dictionary<string, SyntheticPoseMatrix.UpperCount> UpperTotals(bool laptop, bool fitOnly)
        {
            var total = new Dictionary<string, SyntheticPoseMatrix.UpperCount>();
            foreach (var c in SyntheticPoseMatrix.UpperCases(laptop))
            {
                var frames = SyntheticPoseMatrix.BuildUpper(c, out var trials);
                if (fitOnly && SyntheticPoseMatrix.UpperShoulderShare(frames) > CalibrationGate.CloseShoulderShare) continue;
                var per = SyntheticPoseMatrix.ScoreUpper(frames, trials, out bool calibrated);
                Assert.IsTrue(calibrated, c.Name + " calibrates");
                foreach (var kv in per)
                {
                    if (!total.TryGetValue(kv.Key, out var t)) total[kv.Key] = t = new SyntheticPoseMatrix.UpperCount();
                    t.Add(kv.Value);
                }
            }
            return total;
        }
        private static double Share(Dictionary<string, SyntheticPoseMatrix.UpperCount> d, string kind, Func<SyntheticPoseMatrix.UpperCount, int> what)
            => d.TryGetValue(kind, out var t) && t.Trials > 0 ? (double)what(t) / t.Trials : 0;

        [TestCase(false, .95, .95)][TestCase(true, .7, .7)]
        public void UpperBodySetReadsTheElbowTAndTheReachWithoutOverlap(bool laptop, double tFloor, double reachFloor)
        {
            var d = UpperTotals(laptop, fitOnly: laptop);
            string set = laptop ? "laptop" : "normal";
            Assert.GreaterOrEqual(Share(d, "T", n => n.Correct), tFloor, set + " T jump");
            Assert.GreaterOrEqual(Share(d, "ReachL", n => n.Correct), reachFloor, set + " reach left");
            Assert.GreaterOrEqual(Share(d, "ReachR", n => n.Correct), reachFloor, set + " reach right");
            Assert.GreaterOrEqual(Share(d, "ArmsUp", n => n.Correct), .95, set + " arms up");
            Assert.GreaterOrEqual(Share(d, "PullDown", n => n.Correct), .9, set + " pull-down steps");
            Assert.LessOrEqual(Share(d, "T", n => n.Reach), .03, set + " the T is no reach");
            foreach (var kind in new[] { "ReachL", "ReachR", "ArmsUp", "PullDown", "PullDownNoStairs", "Swing", "Cross", "LeanL", "LeanR", "Duck", "Stretch", "HeadHands", "Still", "ArmFold", "Scratch", "gap" })
                Assert.LessOrEqual(Share(d, kind, n => n.Jump), .03, set + " " + kind + " is no jump");
            foreach (var kind in new[] { "ArmsUp", "Cross", "LeanL", "LeanR", "Duck", "Still", "ArmFold", "Scratch", "gap" })
                Assert.LessOrEqual(Share(d, kind, n => n.Reach), .03, set + " " + kind + " is no reach");
            // Ceilings at today's level (2026-12-02), all lower than with the wrist rules: the pull-down, a stretch, hands behind the
            // head and the arm swing pass one arm out now and then.
            Assert.LessOrEqual(Share(d, "PullDown", n => n.Reach), .45, set + " pull-down reach");
            Assert.LessOrEqual(Share(d, "Stretch", n => n.Reach), .2, set + " stretch reach");
            Assert.LessOrEqual(Share(d, "HeadHands", n => n.Reach), .2, set + " hands behind the head reach");
            Assert.LessOrEqual(Share(d, "Swing", n => n.Reach), .1, set + " swing reach");
        }
    }
}

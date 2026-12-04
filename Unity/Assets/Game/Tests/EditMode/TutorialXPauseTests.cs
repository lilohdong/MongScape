using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // The X pause in every tutorial step (owner 2026-12-04) must not start by itself while the lessons are played: the
    // synthetic body plays the full-body chapters 1 to 3 (SyntheticPoseMatrix.TutorialMoves) and the upper-body move set,
    // and each frame goes through the game's pause rule (PauseFlow: the X held a second, upper body not while the arms swing).
    // MONGSCAPE_XPAUSE_REPORT names a file for the counts.
    public sealed class TutorialXPauseTests
    {
        private sealed class Count { public int Cases, Uncalibrated, Pauses, CrossEdges; public double Seconds, LongestCross; public readonly List<string> Where = new List<string>(), Lost = new List<string>(); }

        private static RunSession Running()
        {
            var run = new RunSession(new RunConfig());
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            return run;
        }

        // Runs the frames through the smoother, the classifier and the pause rule; returns the times of gesture pauses.
        private static List<double> Pauses(IEnumerable<PoseFrame> frames, PlayStyle style, Func<double, bool> stairs, out bool calibrated, out int edges, out double longest)
        {
            var tuning = new MotionTuning();
            var cls = new MotionClassifier(tuning); cls.SetStyle(style);
            var smoother = new LandmarkSmoother(); var frame = new PoseFrame();
            var run = Running(); var flow = new PauseFlow(); var hits = new List<double>();
            double last = double.NaN, crossSince = -1; bool crossed = false; calibrated = false; edges = 0; longest = 0;
            foreach (var source in frames)
            {
                frame.CopyFrom(source);
                double t = frame.Time;
                cls.SetStairs(stairs(t));
                if (frame.HasPose) smoother.Apply(frame, tuning);
                var r = cls.Update(frame);
                double dt = double.IsNaN(last) ? 1 / 30.0 : t - last; last = t;
                if (!cls.Calibrated) continue;
                calibrated = true;
                if (r.ArmsCrossed && !crossed) { edges++; crossSince = t; }
                if (r.ArmsCrossed) longest = Math.Max(longest, t - crossSince);
                crossed = r.ArmsCrossed;
                flow.Tick(run, dt, true, cls.Status == PoseStatus.Tracking, r.ArmsCrossed, cls.StepsBlockPause);
                if (run.Paused) { if (flow.Reason == PauseReason.Gesture) hits.Add(t); flow.ResumeNow(run); }
            }
            return hits;
        }

        [Test]
        public void TheFullBodyTutorialMovesNeverPauseByThemselves()
        {
            var all = new Count(); var byHeight = new SortedDictionary<string, Count>();
            foreach (var c in SyntheticPoseMatrix.TutorialCases())
            {
                SyntheticPoseMatrix.Build(c, out var recording, out var labels);
                var hits = Pauses(recording.Frames, PlayStyle.FullBody, t => labels.Any(l => l.Action == PoseAction.Stairs && t >= l.Start && t <= l.End), out bool calibrated, out int edges, out double longest);
                foreach (var n in new[] { all, Get(byHeight, c.Axis("height") + " " + c.Axis("distance")) })
                {
                    n.Cases++; n.Seconds += recording.Duration; n.CrossEdges += edges; n.LongestCross = Math.Max(n.LongestCross, longest);
                    if (!calibrated) { n.Uncalibrated++; n.Lost.Add(c.Name); }
                    n.Pauses += hits.Count;
                    foreach (var h in hits) n.Where.Add(c.Name + " @" + h.ToString("0.0") + "s " + What(labels, h));
                }
            }
            var text = new StringBuilder("## 전신 튜토리얼 1~3장 합성 (" + all.Cases + "개, " + (all.Seconds / 60).ToString("0") + "분)\n\n");
            text.AppendLine("| 키 거리 | 경우 | X 오인식 시작 | 가장 긴 X | 잘못된 일시정지 |\n| --- | --- | --- | --- | --- |");
            foreach (var kv in byHeight) text.AppendLine("| " + kv.Key + " | " + kv.Value.Cases + " | " + kv.Value.CrossEdges + " | " + kv.Value.LongestCross.ToString("0.00") + "초 | " + kv.Value.Pauses + " |");
            text.AppendLine("| 합계 | " + all.Cases + " | " + all.CrossEdges + " | " + all.LongestCross.ToString("0.00") + "초 | " + all.Pauses + " |");
            foreach (var w in all.Where) text.AppendLine("- " + w);
            if (all.Lost.Count > 0) text.AppendLine("\n보정이 끝나지 않아 판정하지 않은 경우 " + all.Lost.Count + "개 (본게임도 보정 화면에서 멈춤):\n- " + string.Join("\n- ", all.Lost));
            // The positive control: the same body crossing its arms (the Arms script's two X, held 1.3 s) does pause.
            int control = 0, controlCases = 0;
            foreach (var hh in new[] { 1.3f, 1.5f, 1.7f, 1.9f })
            {
                var c = new SyntheticPoseMatrix.Case { Script = SyntheticPoseMatrix.Script.Arms, Height = hh, Distance = 2.6f, Motion = SyntheticPoseMatrix.Motion.Still, Camera = SyntheticPoseMatrix.CameraSetup.Level, Placement = SyntheticPoseMatrix.Placement.Centre, Seed = 9900 + controlCases, Name = "control" };
                SyntheticPoseMatrix.Build(c, out var recording, out var labels);
                var hits = Pauses(recording.Frames, PlayStyle.FullBody, _ => false, out _, out _, out _);
                controlCases++; if (hits.Count > 0 && hits.TrueForAll(h => labels.Exists(l => l.Action == PoseAction.Cross && h >= l.Start && h <= l.End + .6))) control++;
            }
            text.AppendLine("\n대조: 같은 합성 몸이 X를 1.3초 유지하면 " + controlCases + "명 중 " + control + "명이 일시정지됨.");
            Report(text.ToString());
            Assert.AreEqual(controlCases, control, "a real X still pauses (positive control)");
            Assert.LessOrEqual(all.Uncalibrated, all.Cases / 10, "most cases calibrate:\n" + string.Join("\n", all.Lost));
            Assert.AreEqual(0, all.Pauses, "the X paused the full-body tutorial by itself:\n" + string.Join("\n", all.Where));
        }

        // The upper body set's moves that a tutorial asks for (and the calm ones), laptop and webcam; the X itself and the
        // folded arms are counted but not part of the tutorial.
        [Test]
        public void TheUpperBodyTutorialMovesNeverPauseByThemselves()
        {
            var byKind = new SortedDictionary<string, Count>(); int cases = 0;
            foreach (var c in SyntheticPoseMatrix.UpperCases(true).Concat(SyntheticPoseMatrix.UpperCases(false)))
            {
                var frames = SyntheticPoseMatrix.BuildUpper(c, out var trials);
                var hits = Pauses(frames, PlayStyle.UpperBody, t => trials.Exists(x => x.Stairs && t >= x.Start - .3 && t < x.End + .3), out bool calibrated, out _, out _);
                Assert.IsTrue(calibrated, c.Name + " calibrates");
                cases++;
                foreach (var tr in trials) Get(byKind, tr.Kind).Cases++;
                foreach (var h in hits)
                {
                    var tr = trials.FirstOrDefault(x => h >= x.Start - .1 && h < x.End + .5);
                    var n = Get(byKind, tr?.Kind ?? "gap"); n.Pauses++; n.Where.Add(c.Name + " @" + h.ToString("0.0") + "s");
                }
            }
            var text = new StringBuilder("## 상체 동작 세트 (" + cases + "개 환경)\n\n| 동작 | 시도 | 일시정지 |\n| --- | --- | --- |\n");
            foreach (var kv in byKind) text.AppendLine("| " + kv.Key + " | " + kv.Value.Cases + " | " + kv.Value.Pauses + " |");
            Report(text.ToString());
            var wrong = byKind.Where(kv => kv.Key != "Cross" && kv.Key != "ArmFold").SelectMany(kv => kv.Value.Where.Select(w => kv.Key + " " + w)).ToList();
            Assert.IsEmpty(wrong, "the X paused an upper-body tutorial move by itself");
            Assert.Greater(byKind["Cross"].Pauses, 0, "a real X held a second still pauses");
        }

        private static Count Get(SortedDictionary<string, Count> d, string key) { if (!d.TryGetValue(key, out var c)) d[key] = c = new Count(); return c; }
        private static string What(List<PoseLabel> labels, double t) => string.Join(",", labels.Where(l => t >= l.Start - .5 && t <= l.End + .5).Select(l => l.Action.ToString()));
        private static void Report(string text)
        {
            TestContext.Out.WriteLine(text);
            var path = Environment.GetEnvironmentVariable("MONGSCAPE_XPAUSE_REPORT");
            if (!string.IsNullOrEmpty(path)) File.AppendAllText(path, text + "\n", Encoding.UTF8);
        }
    }
}

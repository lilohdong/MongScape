using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // Easy judging (owner 2026-12-04, docs/BODY_TRACKING.md "쉬움 판정"): only the reading is looser. The chaser, the stagger,
    // the obstacles, the cues and the score stay; easy runs rank apart.
    public sealed class EasyJudgingTests
    {
        [TearDown] public void ClearPlan() => RouteSurface.UsePlan(null);

        [Test] public void EasyValuesFollowThePlanTable()
        {
            var normal = new MotionTuning();
            var easy = normal.ForJudging(Judging.Easy);
            Assert.AreEqual(.12f, easy.JumpRise, 1e-5f); Assert.AreEqual(.85f, easy.JumpTakeOffSpeed, 1e-5f);
            Assert.AreEqual(.28f, easy.CrouchDrop, 1e-5f); Assert.AreEqual(.12f, easy.CrouchConfirmSeconds, 1e-5f); Assert.AreEqual(.25f, easy.UpperCrouchDrop, 1e-5f);
            Assert.AreEqual(.45f, easy.LaneEnter, 1e-5f); Assert.AreEqual(.55f, easy.UpperLaneEnter, 1e-5f); Assert.AreEqual(8f, easy.UpperLeanEnterDegrees, 1e-5f);
            Assert.AreEqual(.17f, easy.CartLeanEnter, 1e-5f);
            Assert.AreEqual(.30f, easy.UpperElbowOut, 1e-5f); Assert.AreEqual(.10f, easy.UpperTHoldSeconds, 1e-5f);
            Assert.AreEqual(1.15f, easy.ReachWidths, 1e-5f); Assert.AreEqual(.1f, easy.UpperHandsAboveNose, 1e-5f);
            Assert.AreEqual(.16f, easy.AnkleStepLift, 1e-5f); Assert.AreEqual(.045f, easy.StepLift, 1e-5f);
            Assert.AreEqual(85f, easy.RunCadence, 1e-5f); Assert.AreEqual(130f, easy.SprintCadence, 1e-5f);
            Assert.AreEqual(.12f, easy.StairKneeLift, 1e-5f); Assert.AreEqual(normal.HighKneeLift, easy.HighKneeLift, 1e-5f); Assert.IsTrue(easy.StairAnkleSteps);
            // The exits keep their share of the enter line, so a zone still holds against a small sway back.
            Assert.AreEqual(normal.LaneExit / normal.LaneEnter, easy.LaneExit / easy.LaneEnter, 1e-4f);
            Assert.AreEqual(normal.UpperLaneExit / normal.UpperLaneEnter, easy.UpperLaneExit / easy.UpperLaneEnter, 1e-4f);
            Assert.AreEqual(normal.CartLeanExit / normal.CartLeanEnter, easy.CartLeanExit / easy.CartLeanEnter, 1e-4f);
            // Everything else stays, and the source values are not touched.
            Assert.AreEqual(normal.HighKneeThighShare, easy.HighKneeThighShare); Assert.AreEqual(normal.JumpBounceFactor, easy.JumpBounceFactor);
            Assert.AreEqual(.15f, normal.JumpRise, 1e-5f); Assert.IsFalse(normal.StairAnkleSteps);
            Assert.AreEqual(UnityEngine.JsonUtility.ToJson(normal), UnityEngine.JsonUtility.ToJson(normal.ForJudging(Judging.Normal)), "normal judging is the values as they are");
        }

        [Test] public void TheKeyboardIsAlwaysNormal()
        {
            Assert.AreEqual(Judging.Easy, JudgingInfo.For(PlayStyle.FullBody, Judging.Easy));
            Assert.AreEqual(Judging.Easy, JudgingInfo.For(PlayStyle.UpperBody, Judging.Easy));
            Assert.AreEqual(Judging.Normal, JudgingInfo.For(PlayStyle.Keyboard, Judging.Easy));
            Assert.AreEqual(Judging.Normal, JudgingInfo.From(7)); Assert.AreEqual("쉬움", JudgingInfo.Label(Judging.Easy));
        }

        private static RunSession Running(Judging judging, int seed)
        {
            var run = new RunSession(new RunConfig()) { Judging = judging };
            RouteSurface.UsePlan(new RoutePlan(run.Config, seed));
            run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            return run;
        }

        // The run's rules do not look at the judging: with the same seed the route, the hazard odds and every chunk layout are
        // the same, and the same running gives the same chaser, distance and score.
        [Test] public void SameSeedSameObstaclesAndSameChase()
        {
            foreach (int seed in new[] { 723, 5, 91 })
            {
                var normal = Running(Judging.Normal, seed); var normalPlan = RouteSurface.ActivePlan;
                var easy = Running(Judging.Easy, seed); var easyPlan = RouteSurface.ActivePlan;
                for (int sequence = 0; sequence < 160; sequence++)
                {
                    Assert.AreEqual(normalPlan.TypeAt(sequence), easyPlan.TypeAt(sequence), "chunk type " + sequence);
                    float z = sequence * RouteSurface.Length + 5f;
                    RouteSurface.UsePlan(normalPlan); var a = normal.OddsAt(z);
                    RouteSurface.UsePlan(easyPlan); var b = easy.OddsAt(z);
                    Assert.AreEqual(a.Row, b.Row); Assert.AreEqual(a.Blocker, b.Blocker); Assert.AreEqual(a.DoubleBlocker, b.DoubleBlocker); Assert.AreEqual(a.Banana, b.Banana);
                    int type = normalPlan.TypeAt(sequence);
                    var la = new ObstacleLayout(); la.Plan(new Random(seed * 1000 + sequence), type, sequence, Slots(), Floor, a, true, false);
                    var lb = new ObstacleLayout(); lb.Plan(new Random(seed * 1000 + sequence), type, sequence, Slots(), Floor, b, true, false);
                    Assert.AreEqual(Describe(la), Describe(lb), "layout of chunk " + sequence);
                }
                // The same 40 s of running: 20 s at 130 a minute (the chaser's baseline), then 20 s at 100.
                RouteSurface.UsePlan(normalPlan);
                var tuning = new MotionTuning();
                for (int i = 0; i < 400; i++)
                {
                    float spm = i < 200 ? 130f : 100f;
                    foreach (var run in new[] { normal, easy })
                    {
                        run.CadenceScale = CadencePace.Factor(spm, tuning); run.CadenceMeasured = true; run.StepsPerMinute = spm;
                        run.Runner.SetStartZ(5f); run.Tick(.1f);
                    }
                    Assert.AreEqual(normal.ChaserPace, easy.ChaserPace, 1e-6f, "chaser pace at " + i);
                    Assert.AreEqual(normal.ChaseGap, easy.ChaseGap, 1e-5f, "chase gap at " + i);
                    Assert.AreEqual(normal.Flow.State, easy.Flow.State);
                }
                Assert.AreEqual(normal.Score.Score, easy.Score.Score); Assert.AreEqual(normal.Score.Distance, easy.Score.Distance, 1e-4f);
                Assert.AreEqual(normal.Motion.RunCadence, easy.Motion.RunCadence, "the chaser reads the normal values");
            }
        }
        // Six lane slots and six full rows (jump and duck), like an authored walk chunk, and two floor items.
        private static List<ObstacleSlot> Slots()
        {
            var slots = new List<ObstacleSlot>(12);
            for (int i = 0; i < 6; i++) slots.Add(new ObstacleSlot(i % 2 == 0 ? ObstacleKind.Crate : ObstacleKind.Barrier, i % 3 - 1, 7 + i / 3 * 12, false));
            for (int i = 0; i < 6; i++) slots.Add(new ObstacleSlot(i < 3 ? ObstacleKind.Crate : ObstacleKind.Pipe, i % 3 - 1, i < 3 ? 7 : 19, true));
            return slots;
        }
        private static readonly List<LanePlacement> Floor = new List<LanePlacement> { new LanePlacement(-1, 10), new LanePlacement(1, 17) };
        private static string Describe(ObstacleLayout layout)
        {
            var text = new StringBuilder(layout.Animal + " " + layout.Stair + " " + layout.SafeLane + " " + layout.RailGaps[0] + layout.RailGaps[1] + ":");
            for (int i = 0; i < layout.Slots.Count; i++) text.Append(layout.Slots[i] ? "1" : "0");
            text.Append(" f"); foreach (var on in layout.FloorItems) text.Append(on ? "1" : "0");
            foreach (var b in layout.Blockers) text.Append(" x" + b.Lane + "@" + b.Z.ToString("0.###"));
            foreach (var b in layout.Bananas) text.Append(" b" + b.Lane + "@" + b.Z.ToString("0.###"));
            return text.ToString();
        }

        // Jump obstacles: the take-off counts within the normal clear window widened by a quarter of it on each side.
        [Test] public void AJumpCountsInAWindowHalfAgainAsLong()
        {
            var config = new RunConfig();
            ActionTiming.JumpClearWindow(config, out float enter, out float exit);
            float extra = (exit - enter) * .25f;
            Assert.AreEqual(1.5f * (exit - enter), (exit + extra) - (enter - extra), 1e-5f);
            Assert.IsTrue(EasyWindow.JumpClears(config, (enter + exit) / 2));
            Assert.IsTrue(EasyWindow.JumpClears(config, exit + extra * .9f), "landing a little early still clears");
            Assert.IsFalse(EasyWindow.JumpClears(config, exit + extra * 1.1f));
            Assert.IsTrue(EasyWindow.JumpClears(config, enter - extra * .9f), "a jump a moment late still clears");
            Assert.IsFalse(EasyWindow.JumpClears(config, enter - extra * 1.1f));
            Assert.AreEqual(Math.Max(0f, extra - enter), EasyWindow.Late(ObstacleKind.Crate, config), 1e-5f);

            var runner = new RunnerController(config);
            runner.Command(MotionCommand.Jump);
            float t = 0f; while (t < exit + extra * .5f) { runner.Tick(.01f, 0f); t += .01f; }
            Assert.IsFalse(SafePatternValidator.Avoided(ObstacleKind.Crate, runner.Y, runner.Crouching), "normal judging: already under the clearance");
            Assert.IsTrue(runner.EasyClears(ObstacleKind.Crate, runner.Clock), "easy judging clears it");
            Assert.IsFalse(runner.EasyClears(ObstacleKind.Pipe, runner.Clock), "a jump is no crouch");
            while (t < exit + extra * 1.5f) { runner.Tick(.01f, 0f); t += .01f; }
            Assert.IsFalse(runner.EasyClears(ObstacleKind.Crate, runner.Clock));
        }

        // Crouch obstacles: the crouch counts a quarter of CrouchSeconds before it starts and after it ends.
        [Test] public void ACrouchCountsInAWindowHalfAgainAsLong()
        {
            var config = new RunConfig(); float extra = config.CrouchSeconds * .25f;
            var runner = new RunnerController(config);
            Assert.IsFalse(runner.EasyClears(ObstacleKind.Pipe, 0f), "no crouch yet");
            runner.Tick(.5f, 0f);
            float passed = runner.Clock;
            runner.Tick(extra * .8f, 0f); runner.Command(MotionCommand.Crouch);
            Assert.IsTrue(runner.EasyClears(ObstacleKind.Pipe, passed), "a crouch started just after reaching the pipe");
            Assert.AreEqual(extra, EasyWindow.Late(ObstacleKind.Pipe, config), 1e-5f);
            float started = runner.Clock;
            while (runner.Crouching) runner.Tick(.01f, 0f);
            float ended = runner.Clock;
            Assert.AreEqual(config.CrouchSeconds, ended - started, .02f);
            Assert.IsTrue(runner.EasyClears(ObstacleKind.Pipe, ended + extra * .9f), "just after standing up");
            Assert.IsFalse(runner.EasyClears(ObstacleKind.Pipe, ended + extra * 1.1f));
            Assert.IsFalse(runner.EasyClears(ObstacleKind.Pipe, started - extra * 1.1f));
            Assert.IsFalse(EasyWindow.Applies(ObstacleKind.Barrier), "lane blockers are passed by changing lanes, not by a window");
        }

        [Test] public void TheStairBeatHasMoreRoomAndThePrisonScaleStays()
        {
            var config = new RunConfig();
            var normal = new StairJudge(config); var easy = new StairJudge(config) { Easy = true };
            Assert.AreEqual(config.KneeStepGap, normal.Gap, 1e-5f); Assert.AreEqual(1.3f, easy.Gap, 1e-5f);
            normal.GapScale = easy.GapScale = PrisonCourse.StairGapScale(2);
            Assert.AreEqual(config.KneeStepGap * PrisonCourse.StairGapScale(2), normal.Gap, 1e-5f); Assert.AreEqual(1.3f * PrisonCourse.StairGapScale(2), easy.Gap, 1e-5f);
            var run = new RunSession(config) { Judging = Judging.Easy };
            Assert.IsTrue(run.Easy);
            run.Judging = Judging.Normal; Assert.IsFalse(run.Easy);
        }

        [Test] public void TheZooCountsFromHalfAgainAsFar()
        {
            var course = new List<ZooObstacle> { new ZooObstacle(40f, ZooNoteKind.Jump), new ZooObstacle(80f, ZooNoteKind.ArmsUp) };
            ZooChase Started(bool easy) { var c = new ZooChase { Easy = easy }; c.Start(course, 100f); return c; }
            void RunTo(ZooChase c, float distance) { for (int i = 0; i < 100000 && c.Active && c.Distance < distance; i++) c.Tick(.02f, c.Distance + c.BaseSpeed * .02f, 0f); }
            var normal = Started(false); var easy = Started(true);
            float at = 40f - ZooChase.Ahead * 1.4f;
            RunTo(normal, at); RunTo(easy, at);
            Assert.AreEqual(-1, normal.Input(ZooNoteKind.Jump), "too early for normal judging");
            Assert.AreEqual(0, easy.Input(ZooNoteKind.Jump), "easy judging counts from 1.5 times as far");
            at = 80f - ZooChase.ArmsUpAhead * 1.4f;
            RunTo(normal, at); RunTo(easy, at);
            Assert.AreEqual(-1, normal.Input(ZooNoteKind.ArmsUp)); Assert.AreEqual(1, easy.Input(ZooNoteKind.ArmsUp));
            // After the bars: normal judging has missed them past Behind, easy still takes a late arms-up.
            var lateNormal = Started(false); var lateEasy = Started(true);
            RunTo(lateNormal, 40f + ZooChase.Behind * 1.3f); RunTo(lateEasy, 40f + ZooChase.Behind * 1.3f);
            Assert.AreEqual(1, lateNormal.Misses); Assert.AreEqual(0, lateEasy.Misses);
            Assert.AreEqual(0, lateEasy.Input(ZooNoteKind.Jump));
        }

        private static (int Knee, int False) KneeSteps(string name, MotionTuning tuning)
        {
            SyntheticPoseRecordings.Build(name, out var recording, out var labels);
            var r = PoseScorecard.Score(name, recording, labels, tuning);
            return r.Lines.TryGetValue(PoseAction.Knee, out var line) ? (line.Hits, line.False) : (0, 0);
        }
        // Proposal 3 of the knee analysis: on the stairs easy judging also counts the feet in turn.
        [Test] public void EasyStairsCountTheFeetInTurn()
        {
            var normal = new MotionTuning(); var easy = normal.ForJudging(Judging.Easy);
            var feetNormal = KneeSteps("synthetic-stairs-feet-only", normal); var feetEasy = KneeSteps("synthetic-stairs-feet-only", easy);
            Assert.LessOrEqual(feetNormal.Knee, 2, "normal judging hardly climbs on the feet");
            Assert.GreaterOrEqual(feetEasy.Knee, 15, "easy judging climbs on the feet"); Assert.LessOrEqual(feetEasy.False, 1);
            var lowEasy = KneeSteps("synthetic-stairs-low-knees", easy);
            Assert.GreaterOrEqual(lowEasy.Knee, 15); Assert.LessOrEqual(lowEasy.False, 1, "a knee and its own foot are one step");
            var high = KneeSteps("synthetic-stairs", easy); Assert.GreaterOrEqual(high.Knee, 17); Assert.LessOrEqual(high.False, 1);
        }

        [Test] public void EasyRunsRankApartOnThisPc()
        {
            var board = new Leaderboard(); var now = DateTime.Now;
            RankingEntry Entry(int score, Judging judging) => new RankingEntry { Name = "p" + score, Score = score, Mode = 0, Style = "전신", Ticks = now.Ticks, ScoreVersion = RunScore.Version, Difficulty = (int)judging };
            var a = Entry(500, Judging.Normal); var b = Entry(900, Judging.Easy); var c = Entry(300, Judging.Easy);
            Assert.AreEqual(1, board.Add(a)); Assert.AreEqual(1, board.Add(b)); Assert.AreEqual(2, board.Add(c));
            CollectionAssert.AreEqual(new[] { a }, board.View(false, now, PlayStyle.FullBody));
            CollectionAssert.AreEqual(new[] { b, c }, board.View(false, now, PlayStyle.FullBody, Judging.Easy));
            Assert.AreEqual(500, board.BestScore("전신")); Assert.AreEqual(900, board.BestScore("전신", null, Judging.Easy));
            // Records saved before the field load as normal; an unknown value too.
            var json = "{\"Name\":\"old\",\"Score\":10,\"Mode\":0,\"ScoreVersion\":" + RunScore.Version + ",\"Ticks\":" + now.Ticks + "}";
            var old = UnityEngine.JsonUtility.FromJson<RankingEntry>(json); var odd = Entry(20, Judging.Normal); odd.Difficulty = 5;
            board.Load(new[] { a, b, c, old, odd });
            Assert.AreEqual(Judging.Normal, old.Judging); Assert.AreEqual(0, odd.Difficulty);
            Assert.AreEqual(3, board.View(false, now, PlayStyle.FullBody).Count); Assert.AreEqual(2, board.View(false, now, PlayStyle.FullBody, Judging.Easy).Count);
        }

        [Test] public void TheServerRecordCarriesTheJudging()
        {
            var run = new RunSession(new RunConfig()) { Judging = Judging.Easy };
            var record = Mongscape.Application.AccountRun.Create(run, PlayStyle.FullBody, 0);
            Assert.AreEqual(1, record.difficulty); StringAssert.Contains("\"difficulty\":1", UnityEngine.JsonUtility.ToJson(record));
            run.Judging = Judging.Normal; Assert.AreEqual(0, Mongscape.Application.AccountRun.Create(run, PlayStyle.FullBody, 0).difficulty);
            var stats = new Mongscape.Application.StatsReply { best_score = new[] { 100, 0, 0 }, easy_best = new[] { 300, 0, 0 } };
            Assert.AreEqual(100, stats.Best(0, Judging.Normal)); Assert.AreEqual(300, stats.Best(0, Judging.Easy));
        }

        // The before/after table for the report (MONGSCAPE_EASY_REPORT: the folder to write it to; Logs/EasyJudging.md always).
        // Standing still, running and the other moves must not be read as something else much more often under easy judging.
        [Test] public void EasyJudgingScorecard()
        {
            var normal = new MotionTuning(); var easy = normal.ForJudging(Judging.Easy);
            var text = new StringBuilder("# [합성] 쉬움 판정 전후 (실제 정확도 아님)\n\n걸음, 달리기, 전력은 각 판정의 기준 (보통 100/150, 쉬움 85/130 걸음/분)으로 채점했다.\n\n");
            var matrixNormal = SyntheticPoseMatrixTests.ScoreAll(normal); var matrixEasy = ScoreAll(easy);
            var limits = new List<string>();
            void Table(string title, IEnumerable<PoseScorecard.Result> before, IEnumerable<PoseScorecard.Result> after)
            {
                var a = PoseScorecard.Total(before); var b = PoseScorecard.Total(after);
                text.AppendLine("## " + title + "\n\n| 동작 | 보통 정답률 | 쉬움 정답률 | 보통 오검출 | 쉬움 오검출 |\n| --- | --- | --- | --- | --- |");
                foreach (var action in a.Keys.Union(b.Keys).Where(x => !PoseScorecard.IsDistance(x)))
                {
                    a.TryGetValue(action, out var la); b.TryGetValue(action, out var lb);
                    string Pct(PoseScorecard.Line l) => l == null || double.IsNaN(l.Accuracy) ? "-" : (l.Accuracy * 100).ToString("0.0") + "%";
                    string Wrong(PoseScorecard.Line l) => l == null || l.IsFrameScored ? "-" : l.False.ToString();
                    text.AppendLine("| " + PoseScorecard.Korean(action) + " | " + Pct(la) + " | " + Pct(lb) + " | " + Wrong(la) + " | " + Wrong(lb) + " |");
                }
                text.AppendLine();
            }
            int Wrongs(IEnumerable<PoseScorecard.Result> rs) => rs.Sum(r => PoseScorecard.EventActions.Sum(x => r.Lines.TryGetValue(x, out var l) ? l.False : 0));
            var readableNormal = matrixNormal.Where(x => x.Case.Readable).ToList(); var readableEasy = matrixEasy.Where(x => x.Case.Readable).ToList();
            Table("전신 극단 세트, 읽을 수 있는 거리 " + readableNormal.Count + "개", readableNormal.Select(x => x.Result), readableEasy.Select(x => x.Result));
            text.AppendLine("## 전신 오검출 (읽을 수 있는 거리, 다른 동작으로 잘못 읽은 횟수)\n\n| 장면 | 보통 | 쉬움 |\n| --- | --- | --- |");
            foreach (var script in new[] { SyntheticPoseMatrix.Script.Calm, SyntheticPoseMatrix.Script.Run, SyntheticPoseMatrix.Script.Pace, SyntheticPoseMatrix.Script.Moves, SyntheticPoseMatrix.Script.Arms })
            {
                int before = Wrongs(readableNormal.Where(x => x.Case.Script == script).Select(x => x.Result)), after = Wrongs(readableEasy.Where(x => x.Case.Script == script).Select(x => x.Result));
                text.AppendLine("| " + ScriptName(script) + " | " + before + " | " + after + " |");
                if (after > before + 3) limits.Add(script + " false recognitions " + before + " -> " + after);
            }
            int runJumpsBefore = readableNormal.Sum(x => x.Result.JumpsWhileRunning), runJumpsAfter = readableEasy.Sum(x => x.Result.JumpsWhileRunning);
            text.AppendLine("| 제자리 달리기 중 점프로 읽음 | " + runJumpsBefore + " | " + runJumpsAfter + " |\n");
            if (runJumpsAfter > runJumpsBefore + 3) limits.Add("jumps while running " + runJumpsBefore + " -> " + runJumpsAfter);

            var seedNames = SyntheticPoseRecordings.Names.Concat(SyntheticPoseRecordings.EasyNames).ToList();
            var seedBefore = new List<PoseScorecard.Result>(); var seedAfter = new List<PoseScorecard.Result>();
            text.AppendLine("## 짧은 합성 녹화 (쉬움용 셋 포함)\n\n| 녹화 | 보통 | 쉬움 |\n| --- | --- | --- |");
            foreach (var name in seedNames)
            {
                SyntheticPoseRecordings.Build(name, out var recording, out var labels);
                var a = PoseScorecard.Score(name, recording, labels, normal); var b = PoseScorecard.Score(name, recording, Paced(labels, easy), easy);
                seedBefore.Add(a); seedAfter.Add(b);
                text.AppendLine("| " + name + " | " + Summary(a) + " | " + Summary(b) + " |");
            }
            text.AppendLine();
            Table("짧은 합성 녹화 합계", seedBefore, seedAfter);

            // Upper body (laptop and normal webcam): the trials of each kind read as their own move, and the false moves.
            var upperNormal = new Dictionary<string, SyntheticPoseMatrix.UpperCount>(); var upperEasy = new Dictionary<string, SyntheticPoseMatrix.UpperCount>();
            foreach (var c in SyntheticPoseMatrix.UpperCases(true).Concat(SyntheticPoseMatrix.UpperCases(false)))
            {
                var frames = SyntheticPoseMatrix.BuildUpper(c, out var trials);
                Add(upperNormal, SyntheticPoseMatrix.ScoreUpper(frames, trials, out _, normal));
                Add(upperEasy, SyntheticPoseMatrix.ScoreUpper(frames, trials, out _, easy));
            }
            text.AppendLine("## 상체 세트 (노트북, 웹캠)\n\n| 동작 | 보통 정답 | 쉬움 정답 | 보통 다른 동작 | 쉬움 다른 동작 |\n| --- | --- | --- | --- | --- |");
            foreach (var kind in SyntheticPoseMatrix.UpperKinds)
            {
                if (!upperNormal.TryGetValue(kind, out var a) || !upperEasy.TryGetValue(kind, out var b)) continue;
                string Share(SyntheticPoseMatrix.UpperCount u) => SyntheticPoseMatrix.UpperHasTarget(kind) ? (u.Correct * 100.0 / Math.Max(1, u.Trials)).ToString("0.0") + "%" : "-";
                int OtherA = Other(kind, a), OtherB = Other(kind, b);
                text.AppendLine("| " + kind + " | " + Share(a) + " | " + Share(b) + " | " + OtherA + "/" + a.Trials + " | " + OtherB + "/" + b.Trials + " |");
                if (!SyntheticPoseMatrix.UpperHasTarget(kind) && OtherB > OtherA + Math.Max(3, a.Trials / 20)) limits.Add("upper " + kind + " false moves " + OtherA + " -> " + OtherB);
            }
            string report = text.ToString();
            string path = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../Logs/EasyJudging.md"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, report);
            string extra = Environment.GetEnvironmentVariable("MONGSCAPE_EASY_REPORT");
            if (!string.IsNullOrEmpty(extra)) { Directory.CreateDirectory(extra); File.WriteAllText(Path.Combine(extra, "EasyJudging.md"), report); }
            TestContext.WriteLine(report);
            Assert.IsEmpty(limits, string.Join("\n", limits));
            // Easy judging catches at least as much as normal on the readable set.
            var tn = PoseScorecard.Total(readableNormal.Select(x => x.Result)); var te = PoseScorecard.Total(readableEasy.Select(x => x.Result));
            foreach (var action in new[] { PoseAction.Jump, PoseAction.Crouch, PoseAction.SideLeft, PoseAction.SideRight })
                Assert.GreaterOrEqual(te[action].Accuracy, tn[action].Accuracy - .01, action + " is not read less often");
        }
        // Easy judging moves the pace lines (85 and 130 steps a minute): a 90-step jog is 달리기 there. The pace labels that carry
        // their true steps a minute are read against the easy lines, so the table scores the stage the easy run shows.
        private static List<PoseLabel> Paced(List<PoseLabel> labels, MotionTuning tuning)
        {
            foreach (var label in labels)
            {
                if (label.Action == PoseAction.Stand || !PoseScorecard.IsPaceAction(label.Action) || label.Count <= 1) continue;
                var stage = Cadence.Stage(label.Count, tuning);
                label.Action = stage == CadenceStage.Sprint ? PoseAction.Sprint : stage == CadenceStage.Run ? PoseAction.Run : PoseAction.Walk;
            }
            return labels;
        }
        private static List<(SyntheticPoseMatrix.Case Case, PoseScorecard.Result Result)> ScoreAll(MotionTuning tuning)
        {
            var results = new List<(SyntheticPoseMatrix.Case, PoseScorecard.Result)>();
            foreach (var c in SyntheticPoseMatrix.Cases())
            {
                SyntheticPoseMatrix.Build(c, out var recording, out var labels);
                results.Add((c, PoseScorecard.Score(c.Name, recording, Paced(labels, tuning), tuning)));
            }
            return results;
        }
        private static string ScriptName(SyntheticPoseMatrix.Script s) => s == SyntheticPoseMatrix.Script.Calm ? "서 있기 (흔들기, 숨쉬기, 긁기)" : s == SyntheticPoseMatrix.Script.Run ? "뛰기 (제자리 달리기 + 동작)"
            : s == SyntheticPoseMatrix.Script.Pace ? "제자리 걸음새 (걷기부터 전력까지, 가짜 걸음)" : s == SyntheticPoseMatrix.Script.Moves ? "점프, 숙이기, 옆으로" : "팔 동작";
        private static string Summary(PoseScorecard.Result r)
        {
            var parts = new List<string>();
            foreach (var line in r.Lines.Values)
            {
                if (PoseScorecard.IsDistance(line.Action) || double.IsNaN(line.Accuracy)) continue;
                parts.Add(PoseScorecard.Korean(line.Action) + " " + (line.Accuracy * 100).ToString("0") + "%" + (line.IsFrameScored || line.False == 0 ? "" : " (오검출 " + line.False + ")"));
            }
            return string.Join(", ", parts);
        }
        private static void Add(Dictionary<string, SyntheticPoseMatrix.UpperCount> total, Dictionary<string, SyntheticPoseMatrix.UpperCount> one)
        {
            foreach (var pair in one) { if (!total.TryGetValue(pair.Key, out var t)) total[pair.Key] = t = new SyntheticPoseMatrix.UpperCount(); t.Add(pair.Value); }
        }
        // Trials that read some move other than their own (steps aside: the swing is a step).
        private static int Other(string kind, SyntheticPoseMatrix.UpperCount u)
        {
            int n = 0;
            if (kind != "T") n = Math.Max(n, u.Jump);
            if (!kind.StartsWith("Reach")) n = Math.Max(n, u.Reach);
            if (kind != "ArmsUp" && kind != "PullDown") n = Math.Max(n, u.ArmsUp);
            if (kind != "Cross") n = Math.Max(n, u.Cross);
            if (!kind.StartsWith("Lean")) n = Math.Max(n, u.Lane);
            if (kind != "Duck") n = Math.Max(n, u.Crouch);
            return n;
        }
    }
}

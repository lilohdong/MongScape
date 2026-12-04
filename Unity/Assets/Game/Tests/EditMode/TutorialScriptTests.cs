using System.Linq;
using Mongscape.Domain;
using NUnit.Framework;

namespace Mongscape.Tests
{
    public sealed class TutorialScriptTests
    {
        static TutorialStep[] Of(TutorialChapter chapter, PlayStyle style, bool forks = true, bool shortVersion = false)
            => new TutorialScript(chapter, style, forks, shortVersion).Steps.ToArray();

        [Test]
        public void ChaptersListTheirStepsAndFollowThePlayStyle()
        {
            CollectionAssert.AreEqual(new[] { TutorialStep.Cadence, TutorialStep.Lane, TutorialStep.Jump, TutorialStep.Crouch, TutorialStep.Rescue,
                TutorialStep.WarnRule, TutorialStep.Banana, TutorialStep.PauseX, TutorialStep.Rail, TutorialStep.Fork, TutorialStep.Done }, Of(TutorialChapter.Basics, PlayStyle.FullBody),
                "The calibration screen before the run replaces the camera check and calibration steps");
            CollectionAssert.AreEqual(Of(TutorialChapter.Basics, PlayStyle.FullBody), Of(TutorialChapter.Basics, PlayStyle.UpperBody));
            CollectionAssert.AreEqual(new[] { TutorialStep.Cadence, TutorialStep.Lane, TutorialStep.Jump, TutorialStep.Crouch, TutorialStep.Rescue, TutorialStep.WarnRule, TutorialStep.Banana, TutorialStep.PauseX, TutorialStep.Rail, TutorialStep.Fork, TutorialStep.Done },
                Of(TutorialChapter.Basics, PlayStyle.Keyboard), "Keyboard play runs with F and J too; Esc is the pause");
            Assert.AreEqual("F와 J 번갈아 누르기", TutorialScript.Instruction(TutorialStep.Cadence, PlayStyle.Keyboard));
            Assert.AreEqual("달리기", TutorialScript.Title(TutorialStep.Cadence, PlayStyle.Keyboard)); Assert.AreEqual("제자리 달리기", TutorialScript.Title(TutorialStep.Cadence, PlayStyle.FullBody));
            CollectionAssert.DoesNotContain(Of(TutorialChapter.Basics, PlayStyle.Keyboard, false), TutorialStep.Fork, "A route without forks has no lean lesson");
            CollectionAssert.AreEqual(new[] { TutorialStep.ZooRun, TutorialStep.Fence, TutorialStep.Bars, TutorialStep.Cage, TutorialStep.Rearview, TutorialStep.Done }, Of(TutorialChapter.Zoo, PlayStyle.FullBody));
            CollectionAssert.AreEqual(new[] { TutorialStep.ZooRun, TutorialStep.Fence, TutorialStep.Bars, TutorialStep.Cage, TutorialStep.Rearview, TutorialStep.Done }, Of(TutorialChapter.Zoo, PlayStyle.Keyboard), "The keys run with F and J too");
            CollectionAssert.AreEqual(new[] { TutorialStep.Stair, TutorialStep.Hide, TutorialStep.Laser, TutorialStep.Done }, Of(TutorialChapter.Prison, PlayStyle.UpperBody), "One search, then the two lasers");
            CollectionAssert.AreEqual(new[] { TutorialStep.Rescue, TutorialStep.WarnRule, TutorialStep.Banana, TutorialStep.Done },
                Of(TutorialChapter.Basics, PlayStyle.FullBody, true, true), "The short version for members: rescue, banana and the warning rule"); 
            CollectionAssert.AreEqual(new[] { TutorialStep.Rescue, TutorialStep.WarnRule, TutorialStep.Banana, TutorialStep.Done }, Of(TutorialChapter.Basics, PlayStyle.Keyboard, true, true));
            CollectionAssert.AreEqual(Of(TutorialChapter.Zoo, PlayStyle.FullBody), Of(TutorialChapter.Zoo, PlayStyle.FullBody, true, true), "Only the basics have a short version");
        }

        [Test]
        public void EveryStepHasAOneLineVerbWithoutSeparators([Values] PlayStyle style)
        {
            foreach (TutorialChapter chapter in new[] { TutorialChapter.Basics, TutorialChapter.Zoo, TutorialChapter.Prison })
                foreach (var step in new TutorialScript(chapter, style).Steps)
                {
                    string title = TutorialScript.Title(step), line = TutorialScript.Instruction(step, style);
                    Assert.IsNotEmpty(title); Assert.IsNotEmpty(line);
                    Assert.IsFalse(line.Contains("\n") || line.Contains("·") || title.Contains("·"), step + ": one line, no middle dot");
                }
            Assert.IsFalse(TutorialScript.ChapterTitle(TutorialChapter.Zoo).Contains("·"));
        }

        [Test]
        public void TheMirrorMonkeyUsesTheElevenDemoClipsAndTheXAndTheT()
        {
            Assert.AreEqual(13, TutorialScript.AllClips.Length);
            Assert.IsNull(TutorialScript.DemoClip(TutorialStep.Jump, PlayStyle.Keyboard), "Keyboard play has no demo");
            Assert.IsNull(TutorialScript.DemoClip(TutorialStep.Camera, PlayStyle.FullBody)); Assert.IsNull(TutorialScript.DemoClip(TutorialStep.Calibrate, PlayStyle.FullBody));
            Assert.AreEqual("AN_Monkey_Demo_Jump", TutorialScript.DemoClip(TutorialStep.Jump, PlayStyle.FullBody));
            Assert.AreEqual("AN_Monkey_Demo_ArmsT", TutorialScript.DemoClip(TutorialStep.Jump, PlayStyle.UpperBody), "The upper body jumps with the T pose");
            Assert.AreEqual("AN_Monkey_Demo_ArmsCrossX", TutorialScript.DemoClip(TutorialStep.PauseX, PlayStyle.FullBody));
            var used = new System.Collections.Generic.HashSet<string>();
            foreach (PlayStyle style in new[] { PlayStyle.FullBody, PlayStyle.UpperBody })
                foreach (TutorialStep step in System.Enum.GetValues(typeof(TutorialStep))) { var clip = TutorialScript.DemoClip(step, style); if (clip != null) used.Add(clip.Substring(TutorialScript.ClipPrefix.Length)); }
            foreach (string clip in TutorialScript.AllClips.Where(c => !c.StartsWith("CartLean_") && c != "SideStep_R" && c != "ArmReach_L")) CollectionAssert.Contains(used, clip, clip + " is shown somewhere");
            var script = new TutorialScript(TutorialChapter.Basics, PlayStyle.FullBody);
            script.Fail(); script.Fail(); Assert.IsFalse(script.FollowAlong); script.Fail(); Assert.IsTrue(script.FollowAlong, "Three failures of one step open the joint comparison");
            script.Pass(); Assert.IsFalse(script.FollowAlong, "A new step starts small again");
            script.Stall(); Assert.IsTrue(script.FollowAlong, "A stuck waiting step opens the follow-along view at once"); Assert.AreEqual(4, script.TotalRetries);
        }

        [Test]
        public void TheUpperBodyArmSwingAndStairPullDownShowAPictureInsteadOfALegClip()
        {
            foreach (var step in new[] { TutorialStep.Cadence, TutorialStep.ZooRun })
            {
                Assert.IsNull(TutorialScript.DemoClip(step, PlayStyle.UpperBody), step + ": no leg running clip for the arm swing");
                Assert.AreEqual(CueAction.Swing, TutorialScript.Picture(step, PlayStyle.UpperBody));
                Assert.AreEqual(TutorialScript.ClipPrefix + "RunInPlace", TutorialScript.DemoClip(step, PlayStyle.FullBody));
            }
            Assert.IsNull(TutorialScript.DemoClip(TutorialStep.Stair, PlayStyle.UpperBody), "No knee clip for the pull-down");
            Assert.AreEqual(CueAction.Knees, TutorialScript.Picture(TutorialStep.Stair, PlayStyle.UpperBody), "The bottom cue's arms-up then pull-down picture");
            Assert.AreEqual("두 손 올렸다 당겨 내리기", TutorialScript.Instruction(TutorialStep.Stair, PlayStyle.UpperBody));
            Assert.AreEqual("깊이 숙여 버티기", TutorialScript.Instruction(TutorialStep.Hide, PlayStyle.UpperBody));
            Assert.IsNull(TutorialScript.Picture(TutorialStep.Stair, PlayStyle.FullBody)); Assert.IsNull(TutorialScript.Picture(TutorialStep.Cadence, PlayStyle.Keyboard));
        }

        [Test]
        public void TheRunningLessonCountsStepsWithAOneLineHowTo()
        {
            Assert.AreEqual("발을 번갈아 들어요", TutorialScript.Note(TutorialStep.Cadence, PlayStyle.FullBody));
            StringAssert.Contains("흔들", TutorialScript.Note(TutorialStep.Cadence, PlayStyle.UpperBody));
            StringAssert.Contains("누를", TutorialScript.Note(TutorialStep.Cadence, PlayStyle.Keyboard));
            Assert.AreEqual("걸음 0 / 16", TutorialScript.StepCountLine(0, 16));
            Assert.AreEqual(16, Mongscape.Presentation.TutorialDirector.RunSteps);
        }
        [Test]
        public void AStuckWaitingStepSaysWhatIsOutOfThePicture()
        {
            Assert.AreEqual("몸이 화면에 안 보여요", TutorialScript.StallReason(TutorialStep.Cadence, PlayStyle.UpperBody, null));
            var f = new PoseFrame { HasPose = true };
            for (int i = 0; i < PoseFrame.Count; i++) f.Points[i] = new PoseLandmark { X = .5f, Y = .5f, Visibility = 1 };
            Assert.AreEqual("팔을 번갈아 더 크게 흔들어요", TutorialScript.StallReason(TutorialStep.Cadence, PlayStyle.UpperBody, f));
            Assert.AreEqual("발을 번갈아 더 높이 들어요", TutorialScript.StallReason(TutorialStep.Cadence, PlayStyle.FullBody, f));
            f.Points[PoseJoint.LeftWrist] = new PoseLandmark { X = .4f, Y = 1.1f, Visibility = .1f };
            Assert.AreEqual("손목이 화면 밖이에요", TutorialScript.StallReason(TutorialStep.Cadence, PlayStyle.UpperBody, f));
            Assert.AreEqual("손목이 화면 밖이에요", TutorialScript.StallReason(TutorialStep.Rescue, PlayStyle.FullBody, f));
            f.Points[PoseJoint.LeftWrist] = new PoseLandmark { X = .4f, Y = .5f, Visibility = 1 };
            f.Points[PoseJoint.RightAnkle] = new PoseLandmark { X = .6f, Y = 1.05f, Visibility = .2f };
            Assert.AreEqual("발이 화면 밖이에요", TutorialScript.StallReason(TutorialStep.Cadence, PlayStyle.FullBody, f));
            Assert.IsTrue(TutorialScript.Waits(TutorialStep.Rescue) && TutorialScript.Waits(TutorialStep.PauseX) && !TutorialScript.Waits(TutorialStep.Jump));
        }

        [Test]
        public void EachStepAwaitsItsCommandAndPassCondition()
        {
            Assert.AreEqual(TutorialPass.Calibrated, TutorialScript.PassOf(TutorialStep.Calibrate));
            Assert.AreEqual(TutorialPass.ObstaclePassed, TutorialScript.PassOf(TutorialStep.Jump)); Assert.AreEqual(MotionCommand.Jump, TutorialScript.AwaitedOf(TutorialStep.Jump));
            Assert.AreEqual(MotionCommand.KneeStep, TutorialScript.AwaitedOf(TutorialStep.Stair));
            Assert.AreEqual(TutorialPass.ForkChosen, TutorialScript.PassOf(TutorialStep.Fork));
            foreach (var step in new[] { TutorialStep.Rescue, TutorialStep.ZooRun, TutorialStep.Fence, TutorialStep.Bars, TutorialStep.Cage, TutorialStep.Rearview, TutorialStep.Hide }) Assert.AreEqual(TutorialPass.Station, TutorialScript.PassOf(step));
            foreach (var step in new[] { TutorialStep.WarnRule, TutorialStep.AlarmRule }) Assert.AreEqual(TutorialPass.Warned, TutorialScript.PassOf(step));
            Assert.AreEqual(TutorialPass.Paused, TutorialScript.PassOf(TutorialStep.PauseX));
            Assert.IsTrue(TutorialScript.Accepts(TutorialStep.Lane, MotionCommand.Right)); Assert.IsTrue(TutorialScript.Accepts(TutorialStep.Fork, MotionCommand.Left));
            Assert.IsFalse(TutorialScript.Accepts(TutorialStep.Jump, MotionCommand.Crouch)); Assert.IsFalse(TutorialScript.Accepts(TutorialStep.Done, MotionCommand.Jump));
        }

        [Test]
        public void StepsAdvanceInOrderUntilDoneAndFailureRetriesTheSameStep()
        {
            var script = new TutorialScript(TutorialChapter.Basics, PlayStyle.Keyboard);
            Assert.AreEqual(TutorialStep.Cadence, script.Current);
            Assert.IsTrue(script.Pass()); Assert.AreEqual(TutorialStep.Lane, script.Current);
            Assert.IsTrue(script.Pass()); Assert.AreEqual(TutorialStep.Jump, script.Current);
            script.Fail(); script.Fail();
            Assert.AreEqual(TutorialStep.Jump, script.Current); Assert.AreEqual(2, script.Retries); Assert.AreEqual(2, script.TotalRetries);
            script.Pass(); Assert.AreEqual(TutorialStep.Crouch, script.Current); Assert.AreEqual(0, script.Retries); Assert.AreEqual(2, script.TotalRetries);
            while (!script.Finished) script.Pass();
            Assert.AreEqual(TutorialStep.Done, script.Current); Assert.IsFalse(script.Pass(), "Done is final");
        }

        [Test]
        public void TutorialSessionNeverEndsInACapture()
        {
            var run = new RunSession(new RunConfig()); run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            run.IsTutorial = true;
            Assert.IsTrue(run.Hit(true)); Assert.IsTrue(run.Fail(CaptureReason.BrokenRail));
            Assert.AreEqual(GameFlowState.Running, run.Flow.State); Assert.AreEqual(2, run.TutorialMisses); Assert.AreEqual(ChaseTuning.StartGap, run.ChaseGap);
            run.SpeedScale = 0; float z = run.Runner.Z; run.Tick(.5f); Assert.AreEqual(z, run.Runner.Z, "A held tutorial runner does not move");
            Assert.IsTrue(run.Slip(SlipSource.Banana)); Assert.AreEqual(3, run.TutorialMisses, "A banana in the tutorial is a counted miss"); Assert.AreEqual(GameFlowState.Running, run.Flow.State);
            run.IsTutorial = false; Assert.AreEqual(0, run.TutorialMisses);
            run.SpeedScale = 1; run.Tick(1f); Assert.IsTrue(run.Hit(true)); Assert.IsTrue(run.Runner.Stumbling, "Outside the tutorial a hit staggers");
        }

        [Test]
        public void BasicsCourseHasAWarmupLapThenTheFork()
        {
            var plan = TutorialCourse.Plan(new RunConfig());
            for (int i = 0; i < TutorialCourse.BasicsLap.Length; i++) Assert.AreEqual(TutorialCourse.BasicsLap[i], plan.TypeAt(i));
            for (int i = 0; i < TutorialCourse.ForkLapStart; i++) Assert.IsTrue(RouteSurface.IsMine(plan.TypeAt(i)), "The warm-up lap stays in the mine");
            Assert.AreEqual(1, plan.TypeAt(TutorialCourse.ForkLapStart + 1), "The cart follows the warm-up lap");
            Assert.AreEqual(TutorialCourse.ForkLapStart - 1, TutorialCourse.PauseChunk, "The pause spot closes the warm-up");
            Assert.AreEqual(TutorialHazard.LaneBlock, TutorialCourse.HazardAt(TutorialCourse.LaneChunk));
            Assert.AreEqual(TutorialHazard.JumpRow, TutorialCourse.HazardAt(TutorialCourse.JumpChunk)); Assert.AreEqual(TutorialHazard.CrouchRow, TutorialCourse.HazardAt(TutorialCourse.CrouchChunk));
            Assert.AreEqual(TutorialHazard.Bananas, TutorialCourse.HazardAt(TutorialCourse.BananaChunk)); Assert.AreEqual(TutorialHazard.Rescue, TutorialCourse.HazardAt(TutorialCourse.RescueChunk));
            Assert.Less(TutorialCourse.HoldZ(TutorialChapter.Basics, TutorialStep.Cadence), TutorialCourse.LaneChunk * RouteSurface.Length, "The pace lesson holds before the lane lesson");
            Assert.Less(TutorialCourse.RestartZ(TutorialStep.Jump), TutorialCourse.JumpChunk * RouteSurface.Length + 7, "Restart is in front of the step's obstacle");
            Assert.Greater(TutorialCourse.RestartZ(TutorialStep.Jump), TutorialCourse.LaneChunk * RouteSurface.Length + TutorialCourse.LaneBlockZ, "and past the previous one");
            Assert.Greater(TutorialCourse.RestartZ(TutorialStep.Fork), TutorialCourse.ForkLapStart * RouteSurface.Length, "A fork retry is on the cart");
            Assert.Less(TutorialCourse.RestartZ(TutorialStep.Fork), TutorialCourse.ForkLapStart * RouteSurface.Length + CartFork.Start, "and before the fork window");
            Assert.IsTrue(plan.ForkWindow(TutorialCourse.ForkLapStart * RouteSurface.Length + 110)); Assert.IsFalse(plan.ForkWindow(110), "The warm-up lap has no fork");
            plan.UpdateChoice(TutorialCourse.ForkDecisionZ, -1); Assert.IsTrue(plan.ForkLocked(TutorialCourse.ForkDecisionZ));
        }

        [Test]
        public void ZooAndPrisonCoursesStayInTheirMap()
        {
            var zoo = TutorialCourse.Plan(new RunConfig(), TutorialChapter.Zoo);
            TutorialCourse.Script = new TutorialScript(TutorialChapter.Zoo, PlayStyle.FullBody);
            try { for (int i = 0; i < TutorialCourse.ZooLap.Length; i++) { Assert.IsTrue(RouteSurface.IsZoo(zoo.TypeAt(i))); Assert.AreEqual(TutorialHazard.None, TutorialCourse.HazardAt(i), "No lesson obstacles in the zoo"); } }
            finally { TutorialCourse.Script = null; }
            var prison = TutorialCourse.Plan(new RunConfig(), TutorialChapter.Prison);
            Assert.AreEqual(7, prison.TypeAt(TutorialCourse.PrisonStairChunk), "The stair lesson is the prison stair chunk");
            Assert.IsTrue(RouteSurface.IsStair(prison.TypeAt(TutorialCourse.PrisonStairChunk)));
            Assert.AreEqual(TutorialCourse.PrisonStairChunk, TutorialCourse.ChunkOf(TutorialStep.Stair));
            Assert.Greater(TutorialCourse.HoldZ(TutorialChapter.Prison, TutorialStep.Hide), (TutorialCourse.PrisonStairChunk + 1) * RouteSurface.Length, "The searchlight waits after the stair");
            // Owner 2026-12-02: a short flat run in front of the stairs, about 3 to 4 s, so the 3, 2, 1 ends before them.
            for (int i = 0; i < TutorialCourse.PrisonLead; i++) Assert.IsFalse(RouteSurface.IsStair(prison.TypeAt(i)), "flat before the stairs");
            float runUp = TutorialCourse.PrisonStairChunk * RouteSurface.Length + StairJudge.From - TutorialCourse.StartZ(TutorialChapter.Prison);
            float seconds = runUp / new RunConfig().BaseSpeed;
            Assert.Greater(seconds, Mongscape.Presentation.StartCount.Seconds + 1f, "the stairs come after the 3, 2, 1"); Assert.LessOrEqual(seconds, 4.5f, "a short run");
            Assert.AreEqual(TutorialCourse.StartZ(TutorialChapter.Prison), TutorialCourse.RestartZ(TutorialStep.Stair), "a stair retry runs up again");
            Assert.AreEqual(0f, TutorialCourse.StartZ(TutorialChapter.Basics));
        }

        [Test]
        public void ChaptersOpenOneByOneAndAreSavedByOwner()
        {
            Assert.IsTrue(TutorialProgress.IsOpen(0, TutorialChapter.Basics)); Assert.IsFalse(TutorialProgress.IsOpen(0, TutorialChapter.Zoo)); Assert.IsFalse(TutorialProgress.IsOpen(0, TutorialChapter.Prison));
            int mask = TutorialProgress.Complete(0, TutorialChapter.Basics);
            Assert.IsTrue(TutorialProgress.IsOpen(mask, TutorialChapter.Zoo)); Assert.IsFalse(TutorialProgress.IsOpen(mask, TutorialChapter.Prison), "Chapter 3 needs chapter 2");
            mask = TutorialProgress.Complete(mask, TutorialChapter.Zoo);
            Assert.IsTrue(TutorialProgress.IsOpen(mask, TutorialChapter.Prison)); Assert.IsTrue(TutorialProgress.IsDone(mask, TutorialChapter.Basics), "A done chapter stays open for another go");
            Assert.AreEqual("잠김", TutorialProgress.State(0, TutorialChapter.Zoo)); Assert.AreEqual("열림", TutorialProgress.State(0, TutorialChapter.Basics)); Assert.AreEqual("완료", TutorialProgress.State(mask, TutorialChapter.Zoo));
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mongscape-tutmarks-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var store = new Mongscape.Infrastructure.PlayerProgressStore(root);
                Assert.AreEqual(0, store.TutorialChapters("guest")); store.MarkTutorial("guest", TutorialChapter.Basics); store.MarkTutorial("m1", TutorialChapter.Basics); store.MarkTutorial("m1", TutorialChapter.Zoo);
                Assert.AreEqual(1, store.TutorialChapters("guest")); Assert.AreEqual(3, store.TutorialChapters("m1"), "Each owner has their own chapters");
                Assert.AreEqual(3, new Mongscape.Infrastructure.PlayerProgressStore(root).TutorialChapters("m1"), "and they survive a restart");
            }
            finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true); }
        }

        [Test]
        public void OfferedOnceToEveryoneWhoHasNotFinishedTheBasics()
        {
            Assert.IsTrue(TutorialScript.ShouldOffer(false, false)); Assert.IsFalse(TutorialScript.ShouldOffer(true, false), "Finished basics are not offered again");
            Assert.IsFalse(TutorialScript.ShouldOffer(false, true), "Once per session");
            Assert.IsTrue(TutorialScript.ShouldOfferUpdate(true, true, false, false)); Assert.IsFalse(TutorialScript.ShouldOfferUpdate(true, true, true, false));
            Assert.IsFalse(TutorialScript.ShouldOfferUpdate(false, false, false, false), "Guests get the full chapter screen instead");
        }

        static PoseFrame Frame(float leftWristX, float rightWristX, float wristY)
        {
            var f = new PoseFrame { HasPose = true, Aspect = 1 };
            void Set(int joint, float x, float y) => f.Points[joint] = new PoseLandmark { X = x, Y = y, Visibility = 1 };
            Set(PoseJoint.Nose, .5f, .17f); Set(PoseJoint.LeftShoulder, .43f, .28f); Set(PoseJoint.RightShoulder, .57f, .28f);
            Set(PoseJoint.LeftWrist, leftWristX, wristY); Set(PoseJoint.RightWrist, rightWristX, wristY);
            return f;
        }

        [Test]
        public void ArmPoseReadsTheHandsUp()
        {
            Assert.IsTrue(ArmPose.HandsUp(Frame(.4f, .6f, .05f))); Assert.IsFalse(ArmPose.HandsUp(Frame(.4f, .6f, .5f)));
            Assert.IsFalse(ArmPose.HandsUp(Frame(.2f, .8f, .3f)), "The T pose has the hands level with the shoulders");
        }

        [Test]
        public void BeatSyncMeasuresTheMedianDelayOfFourJumps()
        {
            var sync = new BeatSync(); sync.Begin(10);
            Assert.AreEqual(-1, sync.BeatAt(10)); Assert.AreEqual(0, sync.BeatAt(sync.BeatTime(0) + .1));
            Assert.IsFalse(sync.Jump(sync.BeatTime(0) - .6), "A jump far from every beat does not count");
            Assert.IsTrue(sync.Jump(sync.BeatTime(0) + .10)); Assert.IsTrue(sync.Jump(sync.BeatTime(1) + .14)); Assert.IsTrue(sync.Jump(sync.BeatTime(2) + .06)); Assert.IsFalse(sync.Done);
            Assert.IsFalse(sync.Jump(sync.BeatTime(2) + .07), "A beat counts once");
            Assert.IsTrue(sync.Jump(sync.BeatTime(3) + .12)); Assert.IsTrue(sync.Done);
            Assert.AreEqual(.11, sync.Offset, 1e-6, "Median of .06 .10 .12 .14");
            var late = new BeatSync(); late.Begin(0); Assert.IsFalse(late.Over(late.BeatTime(3))); Assert.IsTrue(late.Over(late.BeatTime(3) + BeatSync.Window + .01));
            Assert.AreEqual(0, late.Offset);
        }



        [Test]
        public void ThePrisonChapterRunsTheRealFirstSetOfThePrisonBranch()
        {
            Assert.AreEqual(-1, PrisonCourse.BranchIndex(null, 0), "Outside the prison chapter the plan decides");
            TutorialCourse.Script = new TutorialScript(TutorialChapter.Prison, PlayStyle.Keyboard);
            try
            {
                int lead = TutorialCourse.PrisonLead;
                Assert.AreEqual(lead, PrisonCourse.BranchStart(null, lead + 2)); Assert.AreEqual(lead, PrisonCourse.BranchStart(null, 0), "the run-up places the door ahead too");
                Assert.AreEqual(1, PrisonCourse.BranchIndex(null, lead + 1)); Assert.AreEqual(-1, PrisonCourse.BranchIndex(null, 0), "the run-up is outside the branch");
                Assert.AreEqual(-1, PrisonCourse.BranchIndex(null, TutorialCourse.PrisonLap.Length));
                Assert.AreEqual(lead + PrisonCourse.SetLength, TutorialCourse.PrisonLap.Length, "The run-up, then set one of the branch, corridor included");
                for (int i = 0; i < PrisonCourse.SetLength; i++) Assert.AreEqual(PrisonCourse.Chunks[i], TutorialCourse.PrisonLap[lead + i], "Same chunks as set one of the branch");
                Assert.AreEqual(PrisonCourse.CorridorIndex(0), TutorialCourse.PrisonCorridorChunk - lead);
                Assert.AreEqual(2, PrisonCourse.CorridorZ(TutorialCourse.PrisonCorridorChunk - lead, 2f, out _), 1e-4f, "The laser lesson restarts in the corridor");
                Assert.AreEqual(TutorialCourse.PrisonCorridorChunk * RouteSurface.Length + 2f, TutorialCourse.RestartZ(TutorialStep.Laser), 1e-4f);
                Assert.AreEqual(TutorialPass.ObstaclePassed, TutorialScript.PassOf(TutorialStep.Laser));
                Assert.AreEqual(TutorialScript.ClipPrefix + "ArmsT", TutorialScript.LaserDemoClip(LaserKind.Ankle, PlayStyle.UpperBody), "Upper body: the T jumps");
                Assert.AreEqual(TutorialScript.ClipPrefix + "HalfSquat", TutorialScript.LaserDemoClip(LaserKind.Chest, PlayStyle.UpperBody));
                Assert.AreEqual("상체 앞으로 숙이기", TutorialScript.LaserInstruction(LaserKind.Chest, PlayStyle.UpperBody));
                Assert.AreEqual(PrisonPhase.Hold, PrisonCourse.PhaseOf(TutorialCourse.PrisonCellChunk - lead, PrisonCourse.DoorZ, out _));
            }
            finally { TutorialCourse.Script = null; }
        }

        [Test]
        public void TheStepTitleWaitsInTheMiddleThenFliesToTheChip()
        {
            Assert.AreEqual(0f, TutorialTitleCard.Progress(0f)); Assert.AreEqual(0f, TutorialTitleCard.Progress(TutorialTitleCard.HoldSeconds - .01f), "about 1.2 s large in the middle");
            Assert.AreEqual(1.2f, TutorialTitleCard.HoldSeconds, 1e-4f);
            float mid = TutorialTitleCard.Progress(TutorialTitleCard.HoldSeconds + TutorialTitleCard.FlySeconds * .5f);
            Assert.AreEqual(.5f, mid, 1e-3f); Assert.Less(TutorialTitleCard.Progress(TutorialTitleCard.HoldSeconds + .05f), .1f, "eases out of the middle");
            Assert.AreEqual(1f, TutorialTitleCard.Progress(TutorialTitleCard.HoldSeconds + TutorialTitleCard.FlySeconds)); Assert.IsTrue(TutorialTitleCard.Arrived(TutorialTitleCard.HoldSeconds + TutorialTitleCard.FlySeconds));
            Assert.AreEqual(1f, TutorialTitleCard.Progress(TutorialTitleCard.HoldSeconds, true), "reduced motion moves at once");
            Assert.LessOrEqual(TutorialTitleCard.HoldSeconds + TutorialTitleCard.FlySeconds, 2f, "short");
            // The chip sits right of the chase bar (RunHudView 640..1280 of 1920) and above the distance badge; the middle card
            // stays clear of the pace gauge (y 336).
            var chip = Mongscape.Presentation.TutorialDirector.ChipRect; var middle = Mongscape.Presentation.TutorialDirector.TitleRect;
            Assert.Greater(chip.x, 1280f / 1.5f); Assert.LessOrEqual(chip.xMax, 1280f - 16f); Assert.Less(chip.yMax, 100f);
            Assert.LessOrEqual(middle.yMax, 336f); Assert.AreEqual(chip.height / middle.height, chip.width / middle.width, .01f, "the card shrinks into the chip without stretching");
        }

        [Test]
        public void WordingFollowsTheReview()
        {
            Assert.AreEqual("어깨까지 보이게 앉기", TutorialScript.Instruction(TutorialStep.Camera, PlayStyle.UpperBody), "3-11");
            Assert.AreEqual("숨기", TutorialScript.Title(TutorialStep.Hide)); Assert.AreEqual("몸 재기", TutorialScript.Title(TutorialStep.Calibrate), "3-12");
            Assert.AreEqual("바나나 밟아 보기", TutorialScript.Title(TutorialStep.WarnRule), "3-4");
            Assert.AreEqual("한 팔만 옆으로", TutorialScript.Instruction(TutorialStep.Rescue, PlayStyle.UpperBody), "3-2");
            Assert.AreEqual("곧 점프! 준비", TutorialScript.Prepare(TutorialStep.Jump, PlayStyle.FullBody), "3-9"); Assert.AreEqual("곧 숙이기! 준비", TutorialScript.Prepare(TutorialStep.Crouch, PlayStyle.Keyboard));
            StringAssert.Contains("이어 하기", TutorialScript.Note(TutorialStep.PauseX, PlayStyle.UpperBody), "3-10: how a pause goes on (the tutorial pause screen's button)");
            // Owner 2026-12-04: the pause lesson says the pause and its 그만하기 work in every step.
            Assert.AreEqual("언제든 X로 멈추고 그만둘 수 있어요", TutorialScript.AnyTimeNote(TutorialStep.PauseX, PlayStyle.FullBody));
            Assert.AreEqual("언제든 X로 멈추고 그만둘 수 있어요", TutorialScript.AnyTimeNote(TutorialStep.PauseX, PlayStyle.UpperBody));
            StringAssert.Contains("Esc", TutorialScript.AnyTimeNote(TutorialStep.PauseX, PlayStyle.Keyboard));
            Assert.IsNull(TutorialScript.AnyTimeNote(TutorialStep.Jump, PlayStyle.FullBody));
            StringAssert.Contains("포효", TutorialScript.Note(TutorialStep.Rearview, PlayStyle.FullBody), "1-8");
            Assert.AreEqual("맞거나 느리면 다가와요", TutorialScript.RuleLine, "1-2");
            Assert.AreEqual("손목을 노란 선 밖으로", Mongscape.Presentation.TutorialDirector.YellowLine("손목을 선 밖으로"), "3-12");
            Assert.AreEqual("노란 선 위로", Mongscape.Presentation.TutorialDirector.YellowLine("노란 선 위로"));
            foreach (PlayStyle style in System.Enum.GetValues(typeof(PlayStyle)))
                foreach (TutorialChapter chapter in new[] { TutorialChapter.Basics, TutorialChapter.Zoo, TutorialChapter.Prison })
                    foreach (var step in new TutorialScript(chapter, style).Steps)
                    {
                        if (step == TutorialStep.Done) continue;
                        string reason = TutorialScript.MissReason(step, style), note = TutorialScript.Note(step, style);
                        Assert.IsNotEmpty(reason, step + ": every retry says why (2-12)");
                        Assert.IsFalse(reason.Contains("·") || (note ?? "").Contains("·"), "no middle dot");
                    }
            Assert.AreEqual("덜 숙였어요", TutorialScript.MissReason(TutorialStep.Laser, PlayStyle.FullBody, LaserKind.Chest));
            Assert.AreEqual(CueAction.Side, TutorialScript.KeyCue(TutorialStep.Lane)); Assert.AreEqual(CueAction.LeanRight, TutorialScript.KeyCue(TutorialStep.Rail));
        }

        [Test]
        public void BothArmsOutIsTheTNotTheReach()
        {
            Assert.IsTrue(TutorialScript.BothArmsOut(Frame(.2f, .8f, .28f)), "both wrists out level");
            Assert.IsFalse(TutorialScript.BothArmsOut(Frame(.4f, .85f, .28f)), "one arm out is the reach");
            // By the elbows, the hands off the picture (a laptop).
            var g = Frame(.2f, .8f, .28f);
            g.Points[PoseJoint.LeftElbow] = new PoseLandmark { X = .33f, Y = .29f, Visibility = 1 }; g.Points[PoseJoint.RightElbow] = new PoseLandmark { X = .67f, Y = .29f, Visibility = 1 };
            g.Points[PoseJoint.LeftWrist] = new PoseLandmark { X = -.05f, Y = .3f, Visibility = .1f }; g.Points[PoseJoint.RightWrist] = new PoseLandmark { X = 1.05f, Y = .3f, Visibility = .1f };
            Assert.IsTrue(TutorialScript.BothArmsOut(g));
            Assert.IsFalse(TutorialScript.BothArmsOut(null));
        }

        [Test]
        public void TheUpperBodyJumpLineIsReadByTheElbows()
        {
            var tuning = new MotionTuning(); var b = JointDemo.ReferenceBaseline(PlayStyle.UpperBody);
            var line = JointDemo.Target(TutorialStep.Jump, b, tuning);
            Assert.AreEqual(JointDemo.UpperJumpLabel, line.Label); StringAssert.Contains("팔꿈치", line.Label);
            var t = JointDemo.Reference(TutorialStep.Jump, PlayStyle.UpperBody, JointDemo.LoopSeconds * .5);
            Assert.IsTrue(JointDemo.Crossed(TutorialStep.Jump, b, tuning, t), "the reference T crosses its own line");
            Assert.IsFalse(JointDemo.Crossed(TutorialStep.Jump, b, tuning, JointDemo.Reference(TutorialStep.Jump, PlayStyle.UpperBody, 0)), "standing does not");
        }

        [Test]
        public void TheBasicsCourseHasAWallMonkeyOnTheRunAndOneBrokenRail()
        {
            Assert.AreEqual(TutorialCourse.RescueChunk + 1, TutorialCourse.RescueRunChunk); Assert.AreEqual(TutorialCourse.RescueRunChunk + 1, TutorialCourse.BananaChunk);
            Assert.AreEqual(TutorialHazard.WallMonkey, TutorialCourse.HazardAt(TutorialCourse.RescueRunChunk));
            var plan = TutorialCourse.Plan(new RunConfig());
            Assert.IsFalse(MineRescuePlan.At(plan, TutorialCourse.RescueRunChunk, out _), "outside a tutorial the plan decides (no fork in the warm-up)");
            TutorialCourse.Script = new TutorialScript(TutorialChapter.Basics, PlayStyle.Keyboard);
            try
            {
                Assert.IsTrue(MineRescuePlan.At(plan, TutorialCourse.RescueRunChunk, out int side)); Assert.AreEqual(TutorialCourse.RescueRunSide, side);
                Assert.IsFalse(MineRescuePlan.At(plan, TutorialCourse.RescueChunk, out _), "the stop's monkey is the director's, not the judge's");
                Assert.Less(MineRescuePlan.RouteZ(TutorialCourse.RescueRunChunk), TutorialCourse.RestartZ(TutorialStep.WarnRule), "a banana retry starts past the wall monkey");
                Assert.Less(TutorialCourse.RescueRunRestartZ, MineRescuePlan.RouteZ(TutorialCourse.RescueRunChunk) - 10f, "a rescue retry on the run starts well before it");
                Assert.Greater(TutorialCourse.RescueRunRestartZ, MineRescuePlan.RouteZ(TutorialCourse.RescueChunk), "and past the stop's monkey");
                Assert.AreEqual(TutorialHazard.RailGap, TutorialCourse.HazardAt(TutorialCourse.RailChunk));
                Assert.IsTrue(RouteSurface.IsCartType(plan.TypeAt(TutorialCourse.RailChunk)) && RouteSurface.IsCartType(plan.TypeAt(TutorialCourse.RailChunk - 1)), "on the cart, past the boarding chunk");
                Assert.Less(TutorialCourse.RailChunk * RouteSurface.Length + ObstacleLayout.RailGapZ[TutorialCourse.RailWindow], TutorialCourse.ForkLapStart * RouteSurface.Length + CartFork.Start, "before the fork");
                Assert.Less(TutorialCourse.RestartZ(TutorialStep.Rail), TutorialCourse.RailChunk * RouteSurface.Length);
                Assert.Greater(TutorialCourse.RestartZ(TutorialStep.Fork), TutorialCourse.RailChunk * RouteSurface.Length + ObstacleLayout.RailGapZ[TutorialCourse.RailWindow], "a fork retry starts past the rail");
                Assert.AreEqual(TutorialCourse.RailChunk, TutorialCourse.ChunkOf(TutorialStep.Rail));
            }
            finally { TutorialCourse.Script = null; }
            TutorialCourse.Script = new TutorialScript(TutorialChapter.Zoo, PlayStyle.Keyboard);
            try { Assert.IsFalse(MineRescuePlan.At(plan, TutorialCourse.RescueRunChunk, out _), "only the basics"); } finally { TutorialCourse.Script = null; }
        }

        [Test]
        public void TheTutorialWallMonkeyStandsInTheRescueChunk()
        {
            Assert.AreEqual(TutorialHazard.Rescue, TutorialCourse.HazardAt(TutorialCourse.RescueChunk));
            Assert.AreEqual(TutorialCourse.RescueChunk, TutorialCourse.ChunkOf(TutorialStep.Rescue));
            Assert.Greater(MineRescuePlan.RouteZ(TutorialCourse.RescueChunk), TutorialCourse.HoldZ(TutorialChapter.Basics, TutorialStep.Rescue), "The runner waits in front of the monkey");
            var judge = new MineRescueJudge(); judge.Reach(1); Assert.IsTrue(judge.Reaching(1)); judge.Advance(.5f); Assert.IsFalse(judge.Reaching(1), "A reach expires once the clock runs");
        }
    }
}

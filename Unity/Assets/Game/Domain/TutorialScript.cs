using System;
using System.Collections.Generic;

namespace Mongscape.Domain
{
    // What the tutorial offer asks: nothing, the chapter screen ("튜토리얼 할까요?"), or the short basics chapter for earlier members.
    public enum TutorialOffer { None, Full, Short }

    // Plan 6-1b: the tutorial is three chapters. A visit plays one chapter and goes back to the menu.
    public enum TutorialChapter { Basics, Zoo, Prison }

    // Basics (mine): running in place (F and J on the keys), lane, jump, crouch, rescue (standing, then one more wall monkey on the
    // run), the warning (step on the first banana and see the chaser come), the banana (dodge the second), the X pause, a broken
    // rail on the cart (tutorial fix 2, review 1-8: the ride after the fork is no cart, so the rail comes just before it), cart fork. Zoo (a short course on the real zoo map): run (F and J on the keys), jump a fence, arms up under the bars, reach to a monkey cage,
    // the lion's mirror. Prison (remake 2026-12-01): one stair, one blackout search (hide through the flashlights and open the
    // cell), two lasers (jump the ankle beam, duck the chest beam). AlarmRule is the earlier prison chapter's step, kept for
    // the enum's order and no longer in a chapter.
    public enum TutorialStep { Camera, Calibrate, Cadence, Lane, Jump, Crouch, Rescue, Banana, WarnRule, PauseX, Fork, ZooRun, Fence, Bars, Rearview, Stair, Hide, AlarmRule, Laser, Cage, Rail, Done }

    // What a step waits for: a framed body, a calibrated body, a held pace, a lesson obstacle (or both bananas, or the stair)
    // passed cleanly, a lean at the cart fork, a station the director runs itself (rescue, beat sync, verse, hiding),
    // one real warning taken on purpose, or the pause (gesture or Esc).
    public enum TutorialPass { Framed, Calibrated, Paced, ObstaclePassed, ForkChosen, Station, Warned, Paused, None }

    // The lesson hazards of the course; every random hazard, item and coin is removed.
    public enum TutorialHazard { None, LaneBlock, JumpRow, CrouchRow, Rescue, Bananas, WallMonkey, RailGap }

    // Lessons for one chapter and play style. Steps the style lacks are left out (plan 6-3): keyboard play needs no camera
    // check or calibration (the keys are shown instead of a demo) and runs with F and J. The camera check and calibration are
    // no longer chapter steps (tutorial fix 2026-12-02, review 2-1, 2-2): every camera run passes the calibration screen
    // (CalibrationGate) before its 3, 2, 1, so the two stay in the enum only. Members who finished the earlier tutorial get a
    // short basics chapter once: only what this update changed (rescue, banana and warning rule).
    public sealed class TutorialScript
    {
        private readonly List<TutorialStep> steps = new List<TutorialStep>(12);
        public TutorialChapter Chapter { get; }
        public PlayStyle Style { get; }
        public bool Short { get; }
        public IReadOnlyList<TutorialStep> Steps => steps;
        public int Index { get; private set; }
        public TutorialStep Current => steps[Index];
        public bool Finished => Current == TutorialStep.Done;
        // Retries of the current step and of the whole chapter.
        public int Retries { get; private set; }
        public int TotalRetries { get; private set; }
        // From this many retries of one step, the demo window grows into the joint comparison (plan 6-0).
        public const int FollowAlongRetries = 3;
        public bool FollowAlong => Retries >= FollowAlongRetries;
        public static readonly TutorialStep[] UpdateSteps = { TutorialStep.Rescue, TutorialStep.WarnRule, TutorialStep.Banana };

        public TutorialScript(TutorialChapter chapter, PlayStyle style, bool forks = true, bool shortVersion = false)
        {
            Chapter = chapter; Style = style; Short = shortVersion && chapter == TutorialChapter.Basics;
            bool camera = PlayStyleInfo.UsesCamera(style);
            foreach (var step in StepsOf(chapter))
            {
                if (!camera && (step == TutorialStep.Camera || step == TutorialStep.Calibrate)) continue;
                if (step == TutorialStep.Fork && !forks) continue;
                if (Short && Array.IndexOf(UpdateSteps, step) < 0) continue;
                steps.Add(step);
            }
            steps.Add(TutorialStep.Done);
        }
        public static IReadOnlyList<TutorialStep> StepsOf(TutorialChapter chapter) => chapter == TutorialChapter.Zoo ? ZooSteps : chapter == TutorialChapter.Prison ? PrisonSteps : BasicsSteps;
        private static readonly TutorialStep[] BasicsSteps = { TutorialStep.Cadence, TutorialStep.Lane, TutorialStep.Jump, TutorialStep.Crouch,
            TutorialStep.Rescue, TutorialStep.WarnRule, TutorialStep.Banana, TutorialStep.PauseX, TutorialStep.Rail, TutorialStep.Fork };
        private static readonly TutorialStep[] ZooSteps = { TutorialStep.ZooRun, TutorialStep.Fence, TutorialStep.Bars, TutorialStep.Cage, TutorialStep.Rearview };
        private static readonly TutorialStep[] PrisonSteps = { TutorialStep.Stair, TutorialStep.Hide, TutorialStep.Laser };
        public bool Has(TutorialStep step) => steps.Contains(step);
        // The step's pass condition was met: the next lesson starts with a fresh retry count.
        public bool Pass() { if (Finished) return false; Index++; Retries = 0; return true; }
        // A mistake restarts the same step.
        public void Fail() { if (Finished) return; Retries++; TotalRetries++; }
        // A waiting step (running in place, rescue, pause) that has not happened for StallSeconds counts as one failure and
        // opens the follow-along view at once (review 2-7): the player is stuck, not careless.
        public const float StallSeconds = 10f;
        public void Stall() { if (Finished) return; Retries = Math.Max(Retries + 1, FollowAlongRetries); TotalRetries++; }
        // The steps that wait for the player in place (no course obstacle and no "다시" of their own).
        public static bool Waits(TutorialStep step) => step == TutorialStep.Camera || step == TutorialStep.Cadence || step == TutorialStep.Rescue || step == TutorialStep.PauseX;
        public TutorialPass Condition => PassOf(Current);

        public static TutorialPass PassOf(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.Camera: return TutorialPass.Framed;
                case TutorialStep.Calibrate: return TutorialPass.Calibrated;
                case TutorialStep.Cadence: return TutorialPass.Paced;
                case TutorialStep.Fork: return TutorialPass.ForkChosen;
                case TutorialStep.Rescue: case TutorialStep.ZooRun: case TutorialStep.Fence: case TutorialStep.Bars: case TutorialStep.Cage: case TutorialStep.Rearview: case TutorialStep.Hide: return TutorialPass.Station;
                case TutorialStep.WarnRule: case TutorialStep.AlarmRule: return TutorialPass.Warned;
                case TutorialStep.PauseX: return TutorialPass.Paused;
                case TutorialStep.Done: return TutorialPass.None;
                default: return TutorialPass.ObstaclePassed;
            }
        }
        // Lane, banana and fork steps accept either side (Left stands for both).
        public static MotionCommand? AwaitedOf(TutorialStep step) => step == TutorialStep.Lane || step == TutorialStep.Fork || step == TutorialStep.Banana ? MotionCommand.Left
            : step == TutorialStep.Jump ? MotionCommand.Jump : step == TutorialStep.Crouch ? MotionCommand.Crouch : step == TutorialStep.Stair ? MotionCommand.KneeStep : (MotionCommand?)null;
        public static bool Accepts(TutorialStep step, MotionCommand command)
        {
            if (step == TutorialStep.Lane || step == TutorialStep.Fork || step == TutorialStep.Banana) return command == MotionCommand.Left || command == MotionCommand.Right;
            var awaited = AwaitedOf(step);
            return awaited.HasValue && awaited.Value == command;
        }
        // The runner already shows the awaited action (from any input source).
        public static bool Performed(TutorialStep step, RunnerController runner)
        {
            switch (step)
            {
                case TutorialStep.Lane: return runner.Lane != TutorialCourse.BlockedLane;
                case TutorialStep.Jump: return runner.Y > .01f;
                case TutorialStep.Crouch: return runner.Crouching;
                case TutorialStep.Stair: return runner.KneeStepping;
                case TutorialStep.Fork: return runner.Lane != 0;
                default: return false;
            }
        }

        // Why a waiting step is stuck (review 2-7), in one line: the body or the joints the move needs out of the picture, or
        // else what the move needs. frame is the player's tracked joints (null without a tracked camera).
        public static string StallReason(TutorialStep step, PlayStyle style, PoseFrame frame)
        {
            bool upper = style == PlayStyle.UpperBody;
            if (frame == null || !frame.HasPose) return "몸이 화면에 안 보여요";
            bool arms = upper || step == TutorialStep.Rescue || step == TutorialStep.PauseX;
            if (arms && (!InView(frame, PoseJoint.LeftWrist) || !InView(frame, PoseJoint.RightWrist))) return "손목이 화면 밖이에요";
            if (arms && (!InView(frame, PoseJoint.LeftElbow) || !InView(frame, PoseJoint.RightElbow))) return "팔꿈치가 화면 밖이에요";
            if (!upper && step == TutorialStep.Cadence)
            {
                if (!InView(frame, PoseJoint.LeftAnkle) || !InView(frame, PoseJoint.RightAnkle)) return "발이 화면 밖이에요";
                if (!InView(frame, PoseJoint.LeftKnee) || !InView(frame, PoseJoint.RightKnee)) return "무릎이 화면 밖이에요";
            }
            switch (step)
            {
                case TutorialStep.Cadence: return upper ? "팔을 번갈아 더 크게 흔들어요" : "발을 번갈아 더 높이 들어요";
                case TutorialStep.Rescue: return "한 팔만 옆으로 쭉 뻗어요";
                case TutorialStep.PauseX: return "두 팔을 가슴 앞에서 X로 겹쳐요";
                default: return "몸 전체가 보이게 서요";
            }
        }
        private static bool InView(PoseFrame f, int joint)
        {
            var p = f.Points[joint];
            return p.Visibility >= .5f && p.X >= 0f && p.X <= 1f && p.Y >= 0f && p.Y <= 1f;
        }
        // The running lesson's count line ("걸음 3 / 16").
        public static string StepCountLine(int done, int needed) => "걸음 " + done + " / " + needed;
        // The keyboard runs with F and J, not in place.
        public static string Title(TutorialStep step, PlayStyle style) => step == TutorialStep.Cadence && style == PlayStyle.Keyboard ? "달리기" : Title(step);
        public static string ChapterTitle(TutorialChapter chapter) => chapter == TutorialChapter.Zoo ? "동물원 연습" : chapter == TutorialChapter.Prison ? "감옥 연습" : "기본";
        public static string Title(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.Camera: return "카메라 확인"; case TutorialStep.Calibrate: return "몸 재기"; case TutorialStep.Cadence: return "제자리 달리기";
                case TutorialStep.Lane: return "옆으로 가기"; case TutorialStep.Jump: return "점프"; case TutorialStep.Crouch: return "숙이기";
                case TutorialStep.Rescue: return "구출"; case TutorialStep.Banana: return "바나나"; case TutorialStep.WarnRule: return "바나나 밟아 보기";
                case TutorialStep.PauseX: return "일시정지"; case TutorialStep.Fork: return "갈림길"; case TutorialStep.ZooRun: return "달리기";
                case TutorialStep.Fence: return "넘기"; case TutorialStep.Bars: return "창살"; case TutorialStep.Cage: return "원숭이 우리"; case TutorialStep.Rearview: return "사자"; case TutorialStep.Stair: return "계단";
                case TutorialStep.Hide: return "숨기"; case TutorialStep.AlarmRule: return "경보"; case TutorialStep.Laser: return "레이저"; case TutorialStep.Rail: return "끊긴 레일"; default: return "완료";
            }
        }
        // One verb line per step (plan 6-0, writing rules: no separators). The keyboard line only names the keys.
        public static string Instruction(TutorialStep step, PlayStyle style)
        {
            bool keys = style == PlayStyle.Keyboard, upper = style == PlayStyle.UpperBody;
            switch (step)
            {
                case TutorialStep.Camera: return upper ? "어깨까지 보이게 앉기" : "발끝까지 보이게 서기";
                case TutorialStep.Calibrate: return "가만히 서기";
                case TutorialStep.Cadence: return keys ? "F와 J 번갈아 누르기" : upper ? "팔 번갈아 흔들기" : "제자리에서 달리기";
                case TutorialStep.Lane: return keys ? "A 또는 D 누르기" : upper ? "어깨 옆으로 기울이기" : "옆으로 크게 한 걸음";
                case TutorialStep.Jump: return keys ? "Space 누르기" : upper ? "두 팔 옆으로 쫙 펴기" : "점프하기";
                case TutorialStep.Crouch: return keys ? "S 누르고 있기" : upper ? "상체 앞으로 숙이기" : "무릎 굽혀 숙이기";
                case TutorialStep.Rescue: return keys ? "Q 또는 E 누르기" : upper ? "한 팔만 옆으로" : "벽 쪽으로 한 팔 뻗기";
                case TutorialStep.Banana: return keys ? "A 또는 D로 표시한 바나나 피하기" : upper ? "기울여서 표시한 바나나 피하기" : "옆으로 가서 표시한 바나나 피하기";
                case TutorialStep.PauseX: return keys ? "Esc 누르기" : "두 팔을 X로 겹치기";
                case TutorialStep.Fork: return keys ? "A 또는 D 누르기" : "몸 기울여 길 고르기";
                case TutorialStep.ZooRun: return keys ? "F와 J 번갈아 누르기" : upper ? "팔 번갈아 흔들기" : "제자리에서 달리기";
                case TutorialStep.Fence: return keys ? "Space로 넘기" : upper ? "두 팔 옆으로 쫙 펴기" : "점프해서 넘기";
                case TutorialStep.Bars: return keys ? "W로 만세" : "두 팔 위로 만세";
                case TutorialStep.Cage: return keys ? "E 누르기" : upper ? "오른팔 옆으로 뻗기" : "우리 쪽으로 손 뻗기";
                case TutorialStep.Stair: return keys ? "W 번갈아 누르기" : upper ? "두 손 올렸다 당겨 내리기" : "제자리에서 걷듯 무릎 들기";
                case TutorialStep.Hide: return keys ? "S 누르고 버티기" : upper ? "깊이 숙여 버티기" : "숙여서 버티기";
                case TutorialStep.Rearview: return "백미러로 사자 보기";
                case TutorialStep.WarnRule: return "가운데 바나나를 그대로 밟기";
                case TutorialStep.AlarmRule: return keys ? "S 떼고 서 있기" : "서서 기다리기";
                case TutorialStep.Laser: return keys ? "Space로 넘고 S로 숙이기" : upper ? "두 팔 펴서 넘고 상체 숙이기" : "점프로 넘고 숙여서 지나가기";
                case TutorialStep.Rail: return keys ? "D 눌러 오른쪽으로 기울이기" : "몸을 오른쪽으로 기울이기";
                default: return "다 했어요";
            }
        }
        // A second, smaller line under the instruction for the steps that need a rule said once (tutorial fix 2): what the
        // banana does, how a pause goes on again (review 3-10), what the lion's roar means (review 1-8), which rail is broken.
        public static string Note(TutorialStep step, PlayStyle style)
        {
            switch (step)
            {
                // The running lesson counts steps (owner 2026-12-04): what makes one.
                case TutorialStep.Cadence: return style == PlayStyle.Keyboard ? "한 번 누를 때마다 한 걸음" : style == PlayStyle.UpperBody ? "한 번 흔들 때마다 한 걸음" : "발을 번갈아 들어요";
                case TutorialStep.WarnRule: return "밟으면 넘어지고 추격자가 다가와요";
                case TutorialStep.PauseX: return style == PlayStyle.Keyboard ? "멈춘 뒤 Esc를 다시 누르면 이어 가요" : "멈춘 뒤 손을 '이어 하기' 위에 올려 이어 가기";
                case TutorialStep.Rearview: return "가까우면 포효, 닿으면 잡혀요";
                case TutorialStep.Rail: return "왼쪽 레일이 끊겼어요";
                // The upper-body reach needs the other arm in view (MotionClassifier.OtherArmSeen).
                case TutorialStep.Rescue: return style == PlayStyle.UpperBody ? "다른 팔은 화면 안에 두기" : null;
                default: return null;
            }
        }
        // The pause lesson's last line (owner 2026-12-04): the pause works in every step, and its screen ends the tutorial.
        public static string AnyTimeNote(TutorialStep step, PlayStyle style) => step != TutorialStep.PauseX ? null
            : style == PlayStyle.Keyboard ? "언제든 Esc로 멈추고 그만둘 수 있어요" : "언제든 X로 멈추고 그만둘 수 있어요";
        // The rescue's second part (review 1-5): one more wall monkey on the run, judged like the real run (MineRescueJudge),
        // in the right wall, so the runner moves to the right lane first.
        public static string RescueRunInstruction(PlayStyle style) => style == PlayStyle.Keyboard ? "D로 오른쪽 길에 가서 E 누르기"
            : style == PlayStyle.UpperBody ? "오른쪽 길에서 오른팔만 옆으로" : "오른쪽 길에서 벽 쪽으로 한 팔 뻗기";
        // Both arms out at the rescue (review 3-2): the reach is one arm.
        public const string OneArm = "한 팔만!";
        // Under the warning rule's picture after the first banana (review 1-2).
        public const string RuleLine = "맞거나 느리면 다가와요";
        // Both arms out to opposite sides at about shoulder height: the T, not the one-arm reach. An arm is out by its elbow
        // (half a shoulder width out from its own shoulder, about level, as the classifier reads the T) or by its wrist (more
        // than one shoulder width out from the shoulder centre).
        public static bool BothArmsOut(PoseFrame f)
        {
            if (f == null || !f.HasPose) return false;
            var ls = f.Points[PoseJoint.LeftShoulder]; var rs = f.Points[PoseJoint.RightShoulder];
            if (ls.Visibility < .5f || rs.Visibility < .5f) return false;
            float width = Math.Abs(rs.X - ls.X), centre = (ls.X + rs.X) * .5f, shoulderY = (ls.Y + rs.Y) * .5f;
            if (width < 1e-3f) return false;
            int Side(PoseLandmark shoulder, PoseLandmark elbow, PoseLandmark wrist)
            {
                if (elbow.Visibility >= .5f)
                {
                    float dx = Math.Abs(elbow.X - shoulder.X), dy = Math.Abs(elbow.Y - shoulder.Y);
                    if (dx >= width * .45f && dy <= dx * .7f) return Math.Sign(elbow.X - centre);
                }
                if (wrist.Visibility >= .5f && Math.Abs(wrist.X - centre) > width * 1.1f && Math.Abs(wrist.Y - shoulderY) < width * .9f) return Math.Sign(wrist.X - centre);
                return 0;
            }
            int left = Side(ls, f.Points[PoseJoint.LeftElbow], f.Points[PoseJoint.LeftWrist]), right = Side(rs, f.Points[PoseJoint.RightElbow], f.Points[PoseJoint.RightWrist]);
            return left != 0 && right != 0 && left != right;
        }
        // Why the last try failed, one line under "다시!" (review 2-12), for every step. laser: the beam just crossed (laser step).
        public static string MissReason(TutorialStep step, PlayStyle style, LaserKind? laser = null)
        {
            bool keys = style == PlayStyle.Keyboard, upper = style == PlayStyle.UpperBody;
            switch (step)
            {
                case TutorialStep.Lane: return "막힌 길에 부딪혔어요";
                case TutorialStep.Jump: case TutorialStep.Fence: return upper ? "팔 벌리기가 늦었어요" : "점프가 늦었어요";
                case TutorialStep.Crouch: return "숙이기가 늦었어요";
                case TutorialStep.Rescue: case TutorialStep.Cage: return "손이 늦었어요";
                case TutorialStep.Banana: return "바나나를 밟았어요";
                case TutorialStep.WarnRule: return "바나나를 비켜 갔어요";
                case TutorialStep.Fork: return "길을 안 골랐어요";
                case TutorialStep.Rail: return "덜 기울였어요";
                case TutorialStep.Bars: return "만세가 늦었어요";
                case TutorialStep.ZooRun: return "멈췄어요";
                case TutorialStep.Stair: return keys ? "W가 멈췄어요" : upper ? "팔이 멈췄어요" : "무릎이 멈췄어요";
                case TutorialStep.Hide: return "빛이 올 때 일어섰어요";
                case TutorialStep.Laser:
                    return laser == LaserKind.Chest ? "덜 숙였어요" : laser == LaserKind.Sweep ? "빔을 못 비켰어요" : upper ? "팔 벌리기가 늦었어요" : "점프가 늦었어요";
                default: return "부딪혔어요";
            }
        }
        // The bottom cue of a step (keyboard follow-along shows its key large, review 3-8); null when the step has none.
        public static CueAction? KeyCue(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.Cadence: case TutorialStep.ZooRun: return CueAction.Swing;
                case TutorialStep.Lane: case TutorialStep.Banana: return CueAction.Side;
                case TutorialStep.Jump: case TutorialStep.Fence: return CueAction.Jump;
                case TutorialStep.Crouch: case TutorialStep.Hide: return CueAction.Crouch;
                case TutorialStep.Rescue: case TutorialStep.Cage: return CueAction.ReachRight;
                case TutorialStep.Fork: return CueAction.Fork;
                case TutorialStep.Rail: return CueAction.LeanRight;
                case TutorialStep.Bars: return CueAction.ArmsUp;
                case TutorialStep.Stair: return CueAction.Knees;
                default: return null;
            }
        }
        // The laser lesson names the move of the beam ahead: the ankle beam is jumped (the T in the upper body), the chest beam
        // ducked under (the upper body bent), the sweep side-stepped.
        public static string LaserInstruction(LaserKind kind, PlayStyle style)
        {
            bool keys = style == PlayStyle.Keyboard, upper = style == PlayStyle.UpperBody;
            if (kind == LaserKind.Ankle) return keys ? "Space로 넘기" : upper ? "두 팔 옆으로 쫙 펴기" : "점프해서 넘기";
            if (kind == LaserKind.Chest) return keys ? "S 누르고 지나가기" : upper ? "상체 앞으로 숙이기" : "무릎 굽혀 숙이기";
            return keys ? "A 또는 D로 비키기" : upper ? "어깨 옆으로 기울이기" : "옆으로 크게 한 걸음";
        }
        public static string LaserDemoClip(LaserKind kind, PlayStyle style)
        {
            if (style == PlayStyle.Keyboard) return null;
            bool upper = style == PlayStyle.UpperBody;
            return ClipPrefix + (kind == LaserKind.Ankle ? upper ? "ArmsT" : "Jump" : kind == LaserKind.Chest ? "HalfSquat" : upper ? "CartLean_R" : "SideStep_R");
        }
        // Jump and crouch are timed: the call waits for the moment acting clears the obstacle (ActionTiming); before that the
        // line only prepares the player.
        public static bool Timed(TutorialStep step) => step == TutorialStep.Jump || step == TutorialStep.Crouch;
        // Before the call: the coming move by name (review 3-9), not a bare "준비하기".
        public static string Prepare(TutorialStep step, PlayStyle style) => step == TutorialStep.Jump ? (style == PlayStyle.UpperBody ? "곧 팔 벌리기! 준비" : "곧 점프! 준비")
            : step == TutorialStep.Crouch ? "곧 숙이기! 준비" : Instruction(step, style);

        // The demo clip of the mirror monkey (plan 6-0): the 11 demo motions of art round 2 plus the X and the T of the pause and
        // upper-body jump; null when there is none (keyboard play has no demo, the camera check and calibration need none).
        public const string ClipPrefix = "AN_Monkey_Demo_";
        public static readonly string[] AllClips = { "RunInPlace", "SideStep_L", "SideStep_R", "Jump", "HalfSquat", "ArmReach_L", "ArmReach_R", "CartLean_L", "CartLean_R", "HandsUp", "HighKnee", "ArmsCrossX", "ArmsT" };
        public static string DemoClip(TutorialStep step, PlayStyle style)
        {
            if (style == PlayStyle.Keyboard || Picture(step, style).HasValue) return null;
            bool upper = style == PlayStyle.UpperBody;
            string clip;
            switch (step)
            {
                case TutorialStep.Cadence: clip = "RunInPlace"; break;
                case TutorialStep.Lane: clip = upper ? "CartLean_R" : "SideStep_R"; break;
                case TutorialStep.Banana: clip = "SideStep_L"; break;
                case TutorialStep.Jump: clip = upper ? "ArmsT" : "Jump"; break;
                case TutorialStep.Crouch: clip = "HalfSquat"; break;
                case TutorialStep.Rescue: clip = "ArmReach_R"; break;
                case TutorialStep.PauseX: clip = "ArmsCrossX"; break;
                case TutorialStep.Fork: clip = "CartLean_L"; break;
                case TutorialStep.Rail: clip = "CartLean_R"; break;
                case TutorialStep.ZooRun: clip = "RunInPlace"; break;
                case TutorialStep.Fence: clip = upper ? "ArmsT" : "Jump"; break;
                case TutorialStep.Bars: clip = "HandsUp"; break;
                case TutorialStep.Cage: clip = "ArmReach_R"; break;
                case TutorialStep.Stair: clip = "HighKnee"; break;
                case TutorialStep.Hide: clip = "HalfSquat"; break;
                default: return null;
            }
            return ClipPrefix + clip;
        }
        // Moves the monkey has no clip for (review 1-6, 1-7): the upper body's arm swing (running) and its stair pull-down
        // (both hands up, then pulled down). The demo window stays shut and the bottom cue's picture shows instead, large.
        public static CueAction? Picture(TutorialStep step, PlayStyle style)
        {
            if (style != PlayStyle.UpperBody) return null;
            if (step == TutorialStep.Cadence || step == TutorialStep.ZooRun) return CueAction.Swing;
            if (step == TutorialStep.Stair) return CueAction.Knees;
            return null;
        }

        // Offered once per session to everyone who has not finished the basics chapter (guests: on this PC; members: on the account).
        public static bool ShouldOffer(bool basicsDone, bool offeredThisSession) => !offeredThisSession && !basicsDone;
        // Members who finished the earlier tutorial are offered the short basics chapter once (remembered on this PC).
        public static bool ShouldOfferUpdate(bool member, bool earlierDone, bool updateSeen, bool offeredThisSession) => !offeredThisSession && member && earlierDone && !updateSeen;
    }

    // The new step's title (owner, review 1-1): large in the middle for HoldSeconds, then it flies up to the top-right chip in
    // FlySeconds. Progress is 0 in the middle and 1 in the chip, eased in and out so it leaves quickly and settles.
    public static class TutorialTitleCard
    {
        public const float HoldSeconds = 1.2f, FlySeconds = .4f;
        public static float Progress(float since, bool reducedMotion = false)
        {
            if (since < HoldSeconds) return 0f;
            if (reducedMotion) return 1f;
            if (Arrived(since)) return 1f;
            float t = Math.Min(1f, (since - HoldSeconds) / FlySeconds);
            return t < .5f ? 4f * t * t * t : 1f - (float)Math.Pow(-2f * t + 2f, 3) * .5f;
        }
        public static bool Arrived(float since, bool reducedMotion = false) => since >= HoldSeconds + (reducedMotion ? 0f : FlySeconds) - 1e-4f;
    }

    // Which chapters are done (a bit each, saved by owner: the account id, or "guest" for this PC). Chapter 2 opens after 1, 3 after 2.
    public static class TutorialProgress
    {
        public const string GuestOwner = "guest";
        public static bool IsDone(int mask, TutorialChapter chapter) => (mask & (1 << (int)chapter)) != 0;
        public static bool IsOpen(int mask, TutorialChapter chapter) => chapter == TutorialChapter.Basics || IsDone(mask, chapter - 1);
        public static int Complete(int mask, TutorialChapter chapter) => mask | (1 << (int)chapter);
        // Locked, open and done as the chapter cards show them.
        public static string State(int mask, TutorialChapter chapter) => IsDone(mask, chapter) ? "완료" : IsOpen(mask, chapter) ? "열림" : "잠김";
    }

    // The fixed tutorial maps: chapter 1 is a warm-up lap in the mine without a fork that holds the lessons, then an ordinary lap
    // whose cart fork is the last lesson; chapters 2 and 3 are short stretches of the zoo and of the prison corridor.
    // Positions are route z in metres.
    public static class TutorialCourse
    {
        public const int Seed = 723, BlockedLane = 0;
        // Mine only: start, the pace chunk (cadence holds here), lane, jump, slide, the rescue spot, the wall monkey on the run,
        // bananas, the pause spot.
        public static readonly int[] BasicsLap = { 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        // Long enough for the song's verse and the look in the mirror at song speed.
        public static readonly int[] ZooLap = { 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12 };
        // A short flat corridor in front of the prison (PrisonLead chunks outside the branch: the base speed, nothing judged),
        // then the first set of the real prison branch (PrisonCourse): the stair chunk (type 7), the cell chunk with its door
        // and flashlights (type 4), the laser corridor (PrisonLasers.Tutorial: three beams). Owner 2026-12-02: the chapter no
        // longer starts on the stairs; the 3, 2, 1 runs on the flat and the stairs come a moment after it.
        public const int PrisonLead = 2;
        public static readonly int[] PrisonLap = { 4, 5, 7, 4, 5, 4, 5 };
        public const int PaceChunk = 1, LaneChunk = 2, JumpChunk = 3, CrouchChunk = 4, RescueChunk = 5, RescueRunChunk = 6, BananaChunk = 7, PauseChunk = 8;
        // The running wall monkey stands in the right wall (MineRescuePlan.MonkeyZ into its chunk); the broken rail is the
        // second window of the third chunk of the fork lap (the second cart chunk: the boarding chunk has no gap), its left
        // rail missing, so the cart leans right.
        public const int RescueRunSide = 1, RailMissing = -1, RailWindow = 1;
        public static int RailChunk => ForkLapStart + 2;
        public static float RescueRunRestartZ => RescueRunChunk * RouteSurface.Length + 2f;
        // The basics chapter's wall monkey on the run (MineRescuePlan.At asks here while a tutorial runs): the judge and the cue
        // of the real run see it, nothing else of the plan.
        public static bool WallMonkeyAt(int sequence, out int side)
        {
            side = 0;
            if (!Basics || !On(TutorialStep.Rescue) || sequence != RescueRunChunk) return false;
            side = RescueRunSide; return true;
        }
        public const int PrisonStairChunk = PrisonLead, PrisonCellChunk = PrisonLead + 1, PrisonCorridorChunk = PrisonLead + 2, RescueSide = 1;
        // Where the prison chapter starts (and its stair lesson restarts): PrisonRunUp metres of flat before the stair chunk,
        // about four seconds at the base speed (2.4 s of it under the 3, 2, 1).
        public const float PrisonRunUp = 36f;
        public static float PrisonStartZ => PrisonStairChunk * RouteSurface.Length - PrisonRunUp;
        public static float StartZ(TutorialChapter chapter) => chapter == TutorialChapter.Prison ? PrisonStartZ : 0f;
        public const float LaneBlockZ = 12f;
        // The stations hold the runner here until they pass: end of the pace chunk (basics), the zoo and the prison after the stair.
        public static float HoldZ(TutorialChapter chapter, TutorialStep step)
        {
            if (chapter == TutorialChapter.Zoo) return 1 * RouteSurface.Length;
            if (chapter == TutorialChapter.Prison) return (PrisonCellChunk + 1) * RouteSurface.Length + 4f;
            return step == TutorialStep.Cadence ? (PaceChunk + 1) * RouteSurface.Length - 4f
                : step == TutorialStep.Rescue ? RescueChunk * RouteSurface.Length + 14f
                : (PauseChunk) * RouteSurface.Length + 10f;
        }
        // Two peels in the blocked lane of the banana chunk: step on the first (the warning), aside for the second.
        public static readonly float[] BananaZ = { 6f, 18f };
        // The prison chapter is the real branch (PrisonCourse); this tells it where the first set starts.
        public static bool PrisonChapter => Script != null && Script.Chapter == TutorialChapter.Prison;
        // Branch index of a route chunk in the prison chapter (-1 on the flat in front of it).
        public static int PrisonIndex(int sequence) => PrisonChapter && sequence >= PrisonLead && sequence < PrisonLap.Length ? sequence - PrisonLead : -1;
        public static int ForkLapStart => BasicsLap.Length;
        public static float ForkDecisionZ => ForkLapStart * RouteSurface.Length + CartFork.Decision;
        // The zoo chapter's course (metres from its start): two fallen trees to jump, then two bars, so each lesson meets its own kind.
        public static readonly ZooObstacle[] ZooObstacles = { new ZooObstacle(56f, ZooNoteKind.Jump, ZooJumpLook.Tree), new ZooObstacle(82f, ZooNoteKind.Jump, ZooJumpLook.Tree),
            new ZooObstacle(110f, ZooNoteKind.ArmsUp), new ZooObstacle(136f, ZooNoteKind.ArmsUp) };
        // Then one monkey cage by the right fence (the keys: E), well clear of the last bars.
        public static readonly ZooCage[] ZooCages = { new ZooCage(162f, 1) };
        // Another try at the cage: a short course with the cage alone, past the entry cut.
        public static readonly ZooCage[] ZooCageRetry = { new ZooCage(ZooRescuePlan.EntryClear, 1) };
        public static int[] LapOf(TutorialChapter chapter) => chapter == TutorialChapter.Zoo ? ZooLap : chapter == TutorialChapter.Prison ? PrisonLap : BasicsLap;
        public static RoutePlan Plan(RunConfig config, TutorialChapter chapter = TutorialChapter.Basics) => RoutePlan.Tutorial(config, Seed, LapOf(chapter));
        // The lessons of the current script; every hazard when none is set.
        public static TutorialScript Script;
        private static bool Basics => Script == null || Script.Chapter == TutorialChapter.Basics;
        private static bool On(TutorialStep step) => Script == null || Script.Has(step);
        public static TutorialHazard HazardAt(int sequence)
        {
            if (!Basics) return TutorialHazard.None;
            return sequence == LaneChunk && On(TutorialStep.Lane) ? TutorialHazard.LaneBlock
                : sequence == JumpChunk && On(TutorialStep.Jump) ? TutorialHazard.JumpRow : sequence == CrouchChunk && On(TutorialStep.Crouch) ? TutorialHazard.CrouchRow
                : sequence == RescueChunk && On(TutorialStep.Rescue) ? TutorialHazard.Rescue : sequence == RescueRunChunk && On(TutorialStep.Rescue) ? TutorialHazard.WallMonkey
                : sequence == BananaChunk && On(TutorialStep.Banana) ? TutorialHazard.Bananas : sequence == RailChunk && On(TutorialStep.Rail) ? TutorialHazard.RailGap : TutorialHazard.None;
        }
        public static int ChunkOf(TutorialStep step) => step == TutorialStep.Cadence ? PaceChunk : step == TutorialStep.Lane ? LaneChunk
            : step == TutorialStep.Jump ? JumpChunk : step == TutorialStep.Crouch ? CrouchChunk : step == TutorialStep.Rescue ? RescueChunk
            : step == TutorialStep.Banana ? BananaChunk : step == TutorialStep.Stair ? PrisonStairChunk : step == TutorialStep.Rail ? RailChunk : -1;
        // Restart point after a mistake: past the previous lesson, well before this one.
        public static float RestartZ(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.Cadence: return PaceChunk * RouteSurface.Length;
                case TutorialStep.Lane: return LaneChunk * RouteSurface.Length - 4f;
                case TutorialStep.Jump: return JumpChunk * RouteSurface.Length - 8f;
                case TutorialStep.Crouch: return CrouchChunk * RouteSurface.Length - 8f;
                case TutorialStep.Rescue: return RescueChunk * RouteSurface.Length;
                // Past the running wall monkey (MonkeyZ 21 into the chunk before), in front of the first peel.
                case TutorialStep.WarnRule: return BananaChunk * RouteSurface.Length - 2f;
                // Past the first peel (stepped on already), in front of the second.
                case TutorialStep.Banana: return BananaChunk * RouteSurface.Length + BananaZ[0] + 2f;
                // On the flat in front of the stair, with time to read the call.
                case TutorialStep.Stair: return PrisonStartZ;
                // On the cart, before the broken rail.
                case TutorialStep.Rail: return (ForkLapStart + 1) * RouteSurface.Length + 2f;
                // On the cart past the broken rail, before the fork window.
                case TutorialStep.Fork: return (ForkLapStart + 3) * RouteSurface.Length + 2f;
                case TutorialStep.ZooRun: case TutorialStep.Fence: case TutorialStep.Bars: case TutorialStep.Cage: case TutorialStep.Rearview: return HoldZ(TutorialChapter.Zoo, step);
                case TutorialStep.Hide: return PrisonCellChunk * RouteSurface.Length + 2f;
                case TutorialStep.AlarmRule: return PrisonCellChunk * RouteSurface.Length + 2f;
                // At the corridor's start, the first beam ahead.
                case TutorialStep.Laser: return PrisonCorridorChunk * RouteSurface.Length + 2f;
                default: return 2f;
            }
        }
    }
}

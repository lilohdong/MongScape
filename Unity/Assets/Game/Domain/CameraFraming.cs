namespace Mongscape.Domain
{
    // What is wrong with how the player stands in the camera view, most important first.
    public enum FramingIssue { Ok, NoBody, StepBack, HeadCut, StepCloser, MoveLeft, MoveRight, HeadRoom }

    // Camera setup check before a run: the full body must show from the head to the ankles, about 2-3 m from a camera
    // at waist height; the upper body from the head to the waist. Reads one raw pose frame (mirror view, 0..1).
    public static class CameraFraming
    {
        // A joint counts when it is this confident and inside the picture by this margin.
        public const float Visible = .5f, Edge = .02f;
        // Head to ankle shorter than this share of the picture height: too far away.
        public const float MinBodyHeight = .45f;
        // Full body: room over the nose for both hands raised (the zoo arms-up), as a share of the head-to-ankle height.
        // Raised wrists reach about a quarter of it over the nose; with this much room the elbows and the start of the raise
        // stay in view, and MotionClassifier reads hands lost off the top from the elbows.
        public const float HeadRoomShare = .2f;
        // The hips (upper body: shoulders) outside this middle band: off to one side.
        public const float SideBand = .25f;

        public static FramingIssue Check(PoseFrame frame, PlayStyle style)
        {
            if (frame == null || !frame.HasPose || style == PlayStyle.Keyboard) return style == PlayStyle.Keyboard ? FramingIssue.Ok : FramingIssue.NoBody;
            var p = frame.Points;
            if (!In(p[PoseJoint.LeftShoulder]) || !In(p[PoseJoint.RightShoulder])) return FramingIssue.NoBody;
            bool head = In(p[PoseJoint.Nose]);
            float centre;
            if (style == PlayStyle.FullBody)
            {
                bool hips = In(p[PoseJoint.LeftHip]) && In(p[PoseJoint.RightHip]);
                bool feet = hips && In(p[PoseJoint.LeftKnee]) && In(p[PoseJoint.RightKnee]) && In(p[PoseJoint.LeftAnkle]) && In(p[PoseJoint.RightAnkle]);
                // Feet out of the picture: the player stands too close (or the camera points too high); stepping back fixes both.
                if (!feet) return FramingIssue.StepBack;
                if (!head) return FramingIssue.HeadCut;
                float ankle = (p[PoseJoint.LeftAnkle].Y + p[PoseJoint.RightAnkle].Y) * .5f;
                if (ankle - p[PoseJoint.Nose].Y < MinBodyHeight) return FramingIssue.StepCloser;
                if (p[PoseJoint.Nose].Y - Edge < HeadRoomShare * (ankle - p[PoseJoint.Nose].Y)) return FramingIssue.HeadRoom;
                centre = (p[PoseJoint.LeftHip].X + p[PoseJoint.RightHip].X) * .5f;
            }
            else
            {
                if (!head) return FramingIssue.HeadCut;
                centre = (p[PoseJoint.LeftShoulder].X + p[PoseJoint.RightShoulder].X) * .5f;
            }
            // Mirror view: X grows to the player's right, so a body on the left of the picture moves right.
            if (centre < SideBand) return FramingIssue.MoveRight;
            if (centre > 1 - SideBand) return FramingIssue.MoveLeft;
            return FramingIssue.Ok;
        }

        public static string Hint(FramingIssue issue, PlayStyle style)
        {
            switch (issue)
            {
                case FramingIssue.NoBody: return "카메라 앞 2~3m에 서 주세요";
                case FramingIssue.StepBack: return "발끝까지 보이게 한 걸음 뒤로 가 주세요";
                case FramingIssue.HeadCut: return style == PlayStyle.FullBody ? "머리까지 보이게 카메라를 허리 높이에 두세요" : "머리까지 보이게 조금 뒤로 앉아 주세요";
                case FramingIssue.StepCloser: return "한 걸음 앞으로 와 주세요";
                case FramingIssue.HeadRoom: return "두 손을 들어도 보이게 한 걸음 뒤로 가 주세요";
                case FramingIssue.MoveLeft: return "왼쪽으로 조금 옮겨 주세요";
                case FramingIssue.MoveRight: return "오른쪽으로 조금 옮겨 주세요";
                default: return null;
            }
        }

        private static bool In(PoseLandmark p) => p.Visibility >= Visible && p.X >= Edge && p.X <= 1 - Edge && p.Y >= Edge && p.Y <= 1 - Edge;
    }

    // In play (after calibration) the player only gets a small icon, no text: too close (a part of the body that the
    // style reads is cut off by the picture edge) or too far (the body is small in the picture, so joints get noisy).
    public enum DistanceState { Ok, TooClose, TooFar }

    public static class CameraDistance
    {
        // Full body: nose to the lower ankle under this share of the picture height is too far (a 170 cm adult at about
        // 5 m with a common webcam, a 110 cm child at about 3.3 m). A crouch shortens that, so the shoulder width times
        // ShoulderToBody (about the standing body for the width) counts when larger. Upper body: the shoulders narrower
        // than FarShoulderShare of the picture height.
        public const float FarBodyShare = .33f, ShoulderToBody = 3.6f, FarShoulderShare = .07f;

        public static DistanceState Check(PoseFrame frame, PlayStyle style)
        {
            if (frame == null || !frame.HasPose || style == PlayStyle.Keyboard) return DistanceState.Ok;
            var p = frame.Points;
            // Nobody to speak of: the calibration and search screens say so already.
            if (p[PoseJoint.LeftShoulder].Visibility < CameraFraming.Visible && p[PoseJoint.RightShoulder].Visibility < CameraFraming.Visible && p[PoseJoint.Nose].Visibility < CameraFraming.Visible) return DistanceState.Ok;
            if (style == PlayStyle.UpperBody)
            {
                if (!In(p[PoseJoint.Nose]) || !In(p[PoseJoint.LeftShoulder]) || !In(p[PoseJoint.RightShoulder])) return DistanceState.TooClose;
                float width = System.Math.Abs(p[PoseJoint.LeftShoulder].X - p[PoseJoint.RightShoulder].X) * frame.Aspect;
                return width < FarShoulderShare ? DistanceState.TooFar : DistanceState.Ok;
            }
            if (!In(p[PoseJoint.Nose]) || !In(p[PoseJoint.LeftAnkle]) || !In(p[PoseJoint.RightAnkle])) return DistanceState.TooClose;
            float ankle = System.Math.Max(p[PoseJoint.LeftAnkle].Y, p[PoseJoint.RightAnkle].Y);
            float shoulders = System.Math.Abs(p[PoseJoint.LeftShoulder].X - p[PoseJoint.RightShoulder].X) * frame.Aspect;
            return System.Math.Max(ankle - p[PoseJoint.Nose].Y, shoulders * ShoulderToBody) < FarBodyShare ? DistanceState.TooFar : DistanceState.Ok;
        }

        // A joint counts as inside when it is seen and not on the picture edge (a cut-off joint is guessed at the edge).
        private static bool In(PoseLandmark p) => p.Visibility >= CameraFraming.Visible && p.X >= CameraFraming.Edge && p.X <= 1 - CameraFraming.Edge && p.Y >= CameraFraming.Edge && p.Y <= 1 - CameraFraming.Edge;
    }

    // Keeps the distance icon calm: it appears after the state held for ShowSeconds (0.8 s since 2026-11-30, a quick step
    // in and out never shows it) and goes after Ok held for HideSeconds,
    // so a jump that takes the head out of the picture for a moment does not flash it.
    public sealed class DistanceGuide
    {
        public const double ShowSeconds = .8, HideSeconds = .3;
        private DistanceState candidate;
        private double candidateSince = -1;
        public DistanceState State { get; private set; }
        public void Reset() { State = candidate = DistanceState.Ok; candidateSince = -1; }
        public DistanceState Update(PoseFrame frame, PlayStyle style, double now)
        {
            var state = CameraDistance.Check(frame, style);
            if (state == State) { candidate = state; candidateSince = now; return State; }
            if (state != candidate || candidateSince < 0) { candidate = state; candidateSince = now; }
            if (now - candidateSince >= (state == DistanceState.Ok ? HideSeconds : ShowSeconds)) State = state;
            return State;
        }
    }

    // Keeps the shown hint steady: a new issue replaces the current one only after holding for HoldSeconds.
    public sealed class FramingGuide
    {
        public const double HoldSeconds = .4;
        private FramingIssue candidate;
        private double candidateSince = -1;
        public FramingIssue Issue { get; private set; } = FramingIssue.NoBody;
        public void Reset() { Issue = candidate = FramingIssue.NoBody; candidateSince = -1; }
        public FramingIssue Update(PoseFrame frame, PlayStyle style, double now)
        {
            var issue = CameraFraming.Check(frame, style);
            if (issue == Issue) { candidate = issue; candidateSince = now; return Issue; }
            if (issue != candidate || candidateSince < 0) { candidate = issue; candidateSince = now; }
            if (now - candidateSince >= HoldSeconds) Issue = issue;
            return Issue;
        }
    }
}

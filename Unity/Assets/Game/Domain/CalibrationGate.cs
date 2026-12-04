using System;

namespace Mongscape.Domain
{
    // The calibration screen before a camera run (owner 2026-12-01), also used by the tutorial and the result screen's 보정:
    //   Framing  - a dashed person frame over the big camera view; head, hands and feet (upper body: head and shoulders)
    //              light up one by one as they come inside it. Too close or too far shows the distance icon.
    //   Holding  - the whole body is in: stay in place for HoldSeconds.
    //   Filling  - a ring fills while the classifier measures the standing pose (CalibrationFrames, about 1 s); a small
    //              move only pauses it (MotionClassifier skips those frames). Leaving the frame starts again from Framing;
    //              a big move (StillShare) starts the hold again.
    //   Ok       - "OK!" for OkSeconds, then the camera window flies to its in-play corner for FlySeconds.
    // Owner 2026-12-04: standing still takes about 2 s in all (0.5 hold, about 1 measuring, 0.6 OK and flight), a little
    // wobble under 3 s: only a big move starts over, a sway pauses the measurement.
    //   Done     - the caller starts the one 3, 2, 1.
    // Quick (the same person, still measured from the last run, presses 다시 하기): no hold, a QuickFillSeconds ring on the
    // clock and no new measurement (the baseline keeps following the player by itself, BODY_TRACKING "자동 기준 재조정").
    // Leaving it (owner 2026-12-04: the hand pointer was off on this screen and only Esc left it, so a player too far away or
    // out of the frame was stuck): the hand held on its 돌아가기 button (CalibrationView, LeaveSeconds) or the X held
    // CrossSeconds (the pause gesture). After StuckSeconds without "OK!" the screen says what is wrong (Problem) and lights
    // 돌아가기.
    public enum CalibrationStep { Off, Framing, Holding, Filling, Ok, Done }
    public enum CalibrationProblem { None, NoBody, TooClose, TooFar, Head, Hands, Feet, Shoulders, Moving }
    public enum CalibrationPart { Head, LeftHand, RightHand, LeftFoot, RightFoot, LeftShoulder, RightShoulder }

    public sealed class CalibrationGate
    {
        public const double HoldSeconds = .5, QuickFillSeconds = .5, OkSeconds = .25, FlySeconds = .35, DistanceHoldSeconds = .4;
        public const double StuckSeconds = 20, LeaveSeconds = 1.5, CrossSeconds = PauseFlow.GestureHold;
        // The X: the wrists crossed past each other by CrossOverlap shoulder widths in front of the chest (MotionClassifier's
        // X, read from the raw frame: the classifier has no baseline yet on this screen).
        public const float CrossOverlap = .17f, CrossBelow = 1.6f;
        // Moving more than this from where the hold began (torso lengths; upper body: shoulder widths) starts the hold again,
        // also while the ring fills and in the short ring. A smaller sway only pauses the classifier's measurement (owner
        // 2026-12-04: it used to be .15 and a slight wobble never finished).
        public const float StillShare = .35f;
        // A part lights only near its own spot on the frame (Spot): seen this well, inside the picture, and within Near
        // (picture heights; upper body NearUpper) of the spot. A body off to one side lights nothing.
        public const float Visible = .5f, Edge = .02f, Near = .14f, NearUpper = .2f;
        // Full body: nose to ankle under this share of the picture height is too small for the frame: "한 걸음 앞으로".
        public const float FarBody = .5f;
        // Upper body: shoulders wider than this share of the picture width sit too close for the elbow T (owner 2026-12-02):
        // the elbows of a T leave the picture. The distance icon then says "조금 뒤로", but the calibration goes on (the
        // upper body is still played right in front of a laptop). About 70 cm with a 70 degree camera, 61 cm at 78 degrees.
        public const float CloseShoulderShare = .38f;

        static readonly CalibrationPart[] FullParts = { CalibrationPart.Head, CalibrationPart.LeftHand, CalibrationPart.RightHand, CalibrationPart.LeftFoot, CalibrationPart.RightFoot };
        static readonly CalibrationPart[] UpperParts = { CalibrationPart.Head, CalibrationPart.LeftShoulder, CalibrationPart.RightShoulder };
        public static CalibrationPart[] PartsFor(PlayStyle style) => style == PlayStyle.UpperBody ? UpperParts : FullParts;
        public static int Joint(CalibrationPart part)
        {
            switch (part)
            {
                case CalibrationPart.LeftHand: return PoseJoint.LeftWrist;
                case CalibrationPart.RightHand: return PoseJoint.RightWrist;
                case CalibrationPart.LeftFoot: return PoseJoint.LeftAnkle;
                case CalibrationPart.RightFoot: return PoseJoint.RightAnkle;
                case CalibrationPart.LeftShoulder: return PoseJoint.LeftShoulder;
                case CalibrationPart.RightShoulder: return PoseJoint.RightShoulder;
                default: return PoseJoint.Nose;
            }
        }

        readonly bool[] lit = new bool[7];
        double holdSince = -1, fillSince = -1, okAt = -1, distanceSince = -1, crossSince = -1, begunAt = double.NaN;
        float anchorX, anchorY;
        DistanceState distanceCandidate;

        public CalibrationStep Step { get; private set; } = CalibrationStep.Off;
        public PlayStyle Style { get; private set; } = PlayStyle.FullBody;
        public bool Quick { get; private set; }
        // The ring, 0..1.
        public float Gauge { get; private set; }
        // Too close or too far, held DistanceHoldSeconds so it does not flicker.
        public DistanceState Distance { get; private set; }
        public bool Active => Step != CalibrationStep.Off && Step != CalibrationStep.Done;
        public bool IsLit(CalibrationPart part) => lit[(int)part];
        public int LitCount { get { int n = 0; foreach (var p in PartsFor(Style)) if (lit[(int)p]) n++; return n; } }
        public bool AllIn => LitCount == PartsFor(Style).Length;
        // What keeps it from finishing now, for the line after StuckSeconds.
        public CalibrationProblem Problem { get; private set; } = CalibrationProblem.NoBody;
        // Open StuckSeconds without "OK!" (counted from its first frame).
        public bool Stuck(double now) => Active && Step != CalibrationStep.Ok && !double.IsNaN(begunAt) && now - begunAt >= StuckSeconds;
        // The X held: 0..1 while it fills; Left once it is full (the caller leaves the screen).
        public float CrossProgress { get; private set; }
        public bool Left { get; private set; }
        // Seconds since "OK!" (negative before).
        public double SinceOk(double now) => okAt < 0 ? -1 : now - okAt;
        // 0 while "OK!" holds, then up to 1 as the camera window reaches its corner.
        public float Fly(double now) => okAt < 0 ? 0 : (float)Math.Max(0, Math.Min(1, (now - okAt - OkSeconds) / FlySeconds));

        public void Begin(PlayStyle style, bool quick)
        {
            Style = style; Quick = quick; Step = CalibrationStep.Framing; Gauge = 0; Distance = distanceCandidate = DistanceState.Ok;
            holdSince = fillSince = okAt = distanceSince = crossSince = -1; begunAt = double.NaN; Array.Clear(lit, 0, lit.Length);
            Problem = CalibrationProblem.NoBody; CrossProgress = 0; Left = false;
        }
        public void Stop() { Step = CalibrationStep.Off; Gauge = 0; okAt = -1; Array.Clear(lit, 0, lit.Length); CrossProgress = 0; crossSince = -1; }
        // The X's hold starts again (after the screen was left, or paused over).
        public void ClearLeave() { Left = false; crossSince = -1; CrossProgress = 0; }
        // Review captures and tests: the screen as if open since the given time.
        public void PreviewSince(double since) => begunAt = since;
        // Review captures only: jump to a step with the parts as given.
        public void Preview(CalibrationStep step, float gauge, double okAt = -1) { Step = step; Gauge = gauge; this.okAt = okAt; }

        // One pose frame (or none). baselineProgress/baselineDone: the classifier's measurement of the standing pose.
        // Returns true when the caller must start that measurement again now (the ring begins).
        public bool Update(PoseFrame frame, float baselineProgress, bool baselineDone, double now)
        {
            if (!Active) return false;
            if (Step == CalibrationStep.Ok)
            {
                if (now - okAt >= OkSeconds + FlySeconds) Step = CalibrationStep.Done;
                return false;
            }
            if (double.IsNaN(begunAt)) begunAt = now;
            bool body = frame != null && frame.HasPose;
            bool crossed = body && Crossed(frame);
            if (!crossed) { crossSince = -1; CrossProgress = 0; }
            else
            {
                if (crossSince < 0) crossSince = now;
                CrossProgress = (float)Math.Min(1, (now - crossSince) / CrossSeconds);
                if (CrossProgress >= 1) Left = true;
            }
            Array.Clear(lit, 0, lit.Length);
            if (body) foreach (var part in PartsFor(Style)) lit[(int)part] = Lit(part, frame.Points[Joint(part)], frame.Aspect, Style);
            var distance = body ? Check(frame, Style) : DistanceState.Ok;
            UpdateDistance(distance == DistanceState.Ok && body && TooNearForElbows(frame, Style) ? DistanceState.TooClose : distance, now);
            Problem = !body ? CalibrationProblem.NoBody : Distance == DistanceState.TooClose ? CalibrationProblem.TooClose
                : Distance == DistanceState.TooFar ? CalibrationProblem.TooFar : FirstMissing();
            if (!body || !AllIn || Check(frame, Style) != DistanceState.Ok)
            {
                Step = CalibrationStep.Framing; Gauge = 0; holdSince = fillSince = -1;
                return false;
            }
            Anchor(frame, Style, out float x, out float y, out float scale);
            if (holdSince < 0 || Math.Abs(x - anchorX) > StillShare * scale || Math.Abs(y - anchorY) > StillShare * scale)
            {
                anchorX = x; anchorY = y; holdSince = now;
                if (Step == CalibrationStep.Filling) { Step = CalibrationStep.Holding; Gauge = 0; fillSince = -1; }
            }
            if (Step != CalibrationStep.Filling)
            {
                Step = CalibrationStep.Holding;
                if (now - holdSince < (Quick ? 0 : HoldSeconds)) return false;
                Step = CalibrationStep.Filling; fillSince = now; Gauge = 0;
                return !Quick;
            }
            Gauge = Quick ? (float)Math.Min(1, (now - fillSince) / QuickFillSeconds) : Math.Min(1, baselineProgress);
            if (Quick ? Gauge >= 1 : baselineDone) { Step = CalibrationStep.Ok; Gauge = 1; okAt = now; }
            return false;
        }

        CalibrationProblem FirstMissing()
        {
            foreach (var part in PartsFor(Style))
            {
                if (lit[(int)part]) continue;
                switch (part)
                {
                    case CalibrationPart.Head: return CalibrationProblem.Head;
                    case CalibrationPart.LeftFoot: case CalibrationPart.RightFoot: return CalibrationProblem.Feet;
                    case CalibrationPart.LeftShoulder: case CalibrationPart.RightShoulder: return CalibrationProblem.Shoulders;
                    default: return CalibrationProblem.Hands;
                }
            }
            return CalibrationProblem.Moving;
        }

        // Both wrists seen, crossed past each other (their order flipped from the shoulders') by CrossOverlap shoulder widths,
        // from just above the shoulder line to CrossBelow widths under it and within a width of the body's middle.
        public static bool Crossed(PoseFrame frame)
        {
            if (frame == null || !frame.HasPose) return false;
            var p = frame.Points; float k = frame.Aspect > 0 ? frame.Aspect : 1;
            PoseLandmark ls = p[PoseJoint.LeftShoulder], rs = p[PoseJoint.RightShoulder], lw = p[PoseJoint.LeftWrist], rw = p[PoseJoint.RightWrist];
            if (ls.Visibility < Visible || rs.Visibility < Visible || lw.Visibility < Visible || rw.Visibility < Visible) return false;
            float shoulders = (ls.X - rs.X) * k, wrists = (lw.X - rw.X) * k;
            float width = (float)Math.Sqrt(shoulders * shoulders + (ls.Y - rs.Y) * (ls.Y - rs.Y));
            if (width < 1e-4f || Math.Sign(shoulders) == 0 || Math.Sign(wrists) == Math.Sign(shoulders) || Math.Abs(wrists) / width < CrossOverlap) return false;
            float midX = (ls.X + rs.X) * .5f * k, midY = (ls.Y + rs.Y) * .5f;
            foreach (var w in new[] { lw, rw })
            {
                float down = (w.Y - midY) / width;
                if (down < -.3f || down > CrossBelow || Math.Abs(w.X * k - midX) / width > 1f) return false;
            }
            return true;
        }

        void UpdateDistance(DistanceState state, double now)
        {
            if (state != distanceCandidate) { distanceCandidate = state; distanceSince = now; }
            if (state == Distance) return;
            if (state == DistanceState.Ok || now - distanceSince >= DistanceHoldSeconds) Distance = state;
        }

        // Too close only when the head or a foot leaves the picture at the top or the bottom (a body off to one side is
        // just out of the frame, not close); too far by the in-play rule (CameraDistance).
        public static DistanceState Check(PoseFrame frame, PlayStyle style)
        {
            if (frame == null || !frame.HasPose) return DistanceState.Ok;
            var p = frame.Points;
            bool shoulders = p[PoseJoint.LeftShoulder].Visibility >= Visible && p[PoseJoint.RightShoulder].Visibility >= Visible;
            if (!shoulders) return DistanceState.Ok;
            float mid = (p[PoseJoint.LeftShoulder].X + p[PoseJoint.RightShoulder].X) * .5f;
            if (mid < .25f || mid > .75f) return DistanceState.Ok;
            bool headCut = p[PoseJoint.Nose].Visibility < Visible || p[PoseJoint.Nose].Y < Edge;
            bool feetCut = style != PlayStyle.UpperBody && (Cut(p[PoseJoint.LeftAnkle]) || Cut(p[PoseJoint.RightAnkle]));
            if (headCut || feetCut) return DistanceState.TooClose;
            if (CameraDistance.Check(frame, style) == DistanceState.TooFar) return DistanceState.TooFar;
            if (style != PlayStyle.UpperBody && Math.Max(p[PoseJoint.LeftAnkle].Y, p[PoseJoint.RightAnkle].Y) - p[PoseJoint.Nose].Y < FarBody) return DistanceState.TooFar;
            return DistanceState.Ok;
        }
        // Upper body only, a hint and no block: the shoulders take more than CloseShoulderShare of the picture width.
        public static bool TooNearForElbows(PoseFrame frame, PlayStyle style)
        {
            if (style != PlayStyle.UpperBody || frame == null || !frame.HasPose) return false;
            var ls = frame.Points[PoseJoint.LeftShoulder]; var rs = frame.Points[PoseJoint.RightShoulder];
            return ls.Visibility >= Visible && rs.Visibility >= Visible && Math.Abs(ls.X - rs.X) > CloseShoulderShare;
        }
        static bool Cut(PoseLandmark l) => l.Visibility < Visible || l.Y > 1 - Edge;

        // Where each part belongs on the frame: dx from the picture middle in picture heights (+ to the player's right in
        // the mirror view, like landmark X), y from the top. CalibrationView draws the frame and its markers from these.
        public static void Spot(CalibrationPart part, PlayStyle style, out float dx, out float y)
        {
            bool upper = style == PlayStyle.UpperBody;
            switch (part)
            {
                case CalibrationPart.LeftHand: dx = -.135f; y = .6f; return;
                case CalibrationPart.RightHand: dx = .135f; y = .6f; return;
                case CalibrationPart.LeftFoot: dx = -.055f; y = .93f; return;
                case CalibrationPart.RightFoot: dx = .055f; y = .93f; return;
                case CalibrationPart.LeftShoulder: dx = -.22f; y = .5f; return;
                case CalibrationPart.RightShoulder: dx = .22f; y = .5f; return;
                default: dx = 0; y = upper ? .24f : .165f; return;
            }
        }
        public static bool Lit(CalibrationPart part, PoseLandmark l, float aspect, PlayStyle style)
        {
            if (l.Visibility < Visible || l.X < Edge || l.X > 1 - Edge || l.Y < Edge || l.Y > 1 - Edge) return false;
            Spot(part, style, out float dx, out float y);
            float ex = (l.X - .5f) * aspect - dx, ey = l.Y - y, near = style == PlayStyle.UpperBody ? NearUpper : Near;
            return ex * ex + ey * ey <= near * near;
        }

        // Where the body is (shoulder middle) and its size, for the stillness check.
        static void Anchor(PoseFrame frame, PlayStyle style, out float x, out float y, out float scale)
        {
            var p = frame.Points;
            var ls = p[PoseJoint.LeftShoulder]; var rs = p[PoseJoint.RightShoulder];
            x = (ls.X + rs.X) * .5f * frame.Aspect; y = (ls.Y + rs.Y) * .5f;
            float width = Math.Abs(ls.X - rs.X) * frame.Aspect;
            if (style == PlayStyle.UpperBody) { scale = Math.Max(.02f, width); return; }
            float hip = (p[PoseJoint.LeftHip].Y + p[PoseJoint.RightHip].Y) * .5f;
            scale = Math.Max(.02f, Math.Max(Math.Abs(hip - y), width));
        }
    }
}

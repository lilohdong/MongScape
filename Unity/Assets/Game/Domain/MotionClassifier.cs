using System;

namespace Mongscape.Domain
{
    // Turns pose frames into game intent for one play style.
    // Lanes follow body position (left zone / centre / right zone) with hysteresis, so two lanes is simply a bigger step
    // and returning to the centre returns the runner. Jump is an edge; crouch and high knee are held states.
    // Full body: on foot the zone is where the hips stand (side step); in the cart it is how far the shoulders tilt over the hips.
    public sealed class MotionClassifier
    {
        private MotionTuning tuning;
        // The values given (easy or normal) and, under easy judging, the normal ones read while the body is too close or too
        // far for the camera (CameraDistance; QA 2026-12-04: half out of the picture or small, the easy lines read moves
        // nobody made). EasyFramedSeconds after the body is back in range the easy values return.
        private readonly MotionTuning given;
        private double outOfRangeAt = -10, offSince = -1;
        private readonly float[] px = new float[PoseFrame.Count], py = new float[PoseFrame.Count], pz = new float[PoseFrame.Count], vis = new float[PoseFrame.Count];
        private bool smoothed;
        private PlayStyle style = PlayStyle.FullBody;
        // Riding the cart, and whether the zone must be re-read at once because the measure just changed.
        private bool cart, cartChanged;
        // Baseline (calibrated standing pose).
        private bool calibrated;
        private int samples;
        private float bCx, bSy, bHy, bScale, bKneeL, bKneeR, bAnkle, bNose, bTilt, bRoll, bFoot, bKneeY, bWidthRatio = float.NaN;
        private float sumCx, sumSy, sumHy, sumScale, sumKneeL, sumKneeR, sumAnkle, sumNose, sumTilt, sumRoll, sumFoot, sumKneeY, sumWidth, sumHeight;
        // Full body: how far each knee and ankle stood toward the camera from its own hip at the calibration (picture heights,
        // BlazePose's depth), for the stairs' forward knee lift (MotionTuning.StairKneeForward).
        private float bFwdKneeL, bFwdKneeR, bFwdAnkleL, bFwdAnkleR, sumFwdKneeL, sumFwdKneeR, sumFwdAnkleL, sumFwdAnkleR;
        private int ankleSamples, noseSamples, kneeSamples;
        // Full body seen at another distance (docs/BODY_TRACKING.md "거리"): the live body size (torso units, the larger of the
        // torso and the shoulder width times its calibrated ratio, so a forward bend or a quarter turn does not shrink it) and
        // its ratio to the calibrated size. Walking toward the camera scales the picture of the body around the camera's
        // horizon row, so the calibrated pose is compared at today's size (Expect) instead of where it stood in the picture.
        private float size, sizeRatio = 1f;
        // The horizon row: the middle of the picture for a level camera, higher for a camera tilted down, lower for one tilted
        // up. Learnt while the player stands calmly at different sizes (LearnHorizon) and kept across recalibrations (same
        // camera). The snapshot is the calibrated pose the learning compares with (never drifted).
        private float HorizonY = .5f, horizonNum, horizonWeight;
        private float refScale, refSy, refHy, refFoot = float.NaN;
        private bool refPending;
        // Recent sizes, for the jump's size check (a jump does not change the size; a step toward the camera does).
        private readonly double[] sizeTimes = new double[40];
        private readonly float[] sizeValues = new float[40];
        private int sizeIndex;
        // The hips last near the ground (a jump leaves it fast), the rises of the last frame (for the rise speed), and a
        // quick re-baseline after the body came back changed (another person stepped in).
        private double lastGrounded = -10, rebaseUntil = -10, airborneSince = -10;
        private float lastHipRise, lastShoulderRise, lastSize, takeOffSpeed, easyTakeOffSpeed, gateSize;
        // How fast the hips and shoulders move (smoothed), their last place, and when they last moved.
        // When both knees and both ankles were last seen clearly: a joint that fades for a few frames (motion blur) keeps
        // its last good place for JointHoldSeconds instead of switching the crouch and step measures over.
        private double kneesSeenAt = -10, anklesSeenAt = -10, crossedAt = -10, feetApartAt = -10, bounceAt = -10, feetUnevenAt = -10;
        private float feetDiff = float.NaN, bobNoise, jumpHipFloor, jumpShoulderFloor;

        private readonly float[] calmRise = new float[10];
        private int calmIndex;
        // The hold is for a joint blurred for a few frames, not for one that left the picture (its last place would stay).
        private bool KneesUsable => KneesSeen || !outside[PoseJoint.LeftKnee] && !outside[PoseJoint.RightKnee] && lastFrameTime - kneesSeenAt < tuning.JointHoldSeconds;
        private bool AnklesUsable => AnklesSeen || !outside[PoseJoint.LeftAnkle] && !outside[PoseJoint.RightAnkle] && lastFrameTime - anklesSeenAt < tuning.JointHoldSeconds;
        private readonly bool[] outside = new bool[PoseFrame.Count];
        // Full body: the legs in view (owner 2026-12-04, sitting at a desk with the legs out of the picture: guessed legs drew
        // a zigzag and counted the tutorial's steps). A knee or an ankle outside the picture is not seen however sure BlazePose
        // is of its guess (Smooth), and the legs are in view while both knees or both ankles were seen in at least
        // LegsSeenShare of the frames of the last LegsWindowSeconds: a guess that flickers over the line is not. Without
        // them no step, jump or crouch is read (a held crouch stays until it ends as usual).
        public const float LegsSeenShare = .6f, LegsOutside = .01f;
        public const double LegsWindowSeconds = 1;
        private readonly double[] legTimes = new double[48];
        private readonly bool[] legSeen = new bool[48];
        private int legIndex;
        public bool LegsInView { get; private set; } = true;
        private void UpdateLegs(double now)
        {
            legTimes[legIndex] = now; legSeen[legIndex] = KneesSeen || AnklesSeen; legIndex = (legIndex + 1) % legTimes.Length;
            int frames = 0, seen = 0;
            for (int i = 0; i < legTimes.Length; i++)
            {
                if (legTimes[i] < 0 || now - legTimes[i] > LegsWindowSeconds || legTimes[i] > now) continue;
                frames++; if (legSeen[i]) seen++;
            }
            LegsInView = frames == 0 || seen >= frames * LegsSeenShare;
        }
        private static bool Outside(PoseLandmark p) => p.X < -LegsOutside || p.X > 1 + LegsOutside || p.Y < -LegsOutside || p.Y > 1 + LegsOutside;
        // Calibrated right ankle minus left ankle (picture rows): the feet's own height difference standing.
        private float bAnkleSkew = float.NaN, sumSkew;
        private const int StillFrames = 16;
        private readonly float[][] stillHistory = { new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8], new float[8] };
        private readonly double[] stillTimes = { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 };
        private int stillIndex;
        private double movingAt = -10;
        // Tracking state.
        private double lostSince = -1, crouchPendingSince = -1, crouchSince = -10, landingUntil, lastKneeStep = -10, lastStep = -10, lastJump = -10, lastLaneChange = -10, pumpUntil;
        private bool airborne, hopping, handsUp, duckOnLoss;
        // Full body: which knee crossed the lift line last (-1 left, 1 right, 0 none) and which knees are above it now.
        private int kneeSide;
        private bool kneeUpL, kneeUpR;
        // Stairs: each knee's forward lift toward the camera (MotionTuning.StairKneeForward).
        private readonly ForwardKnee forwardL = new ForwardKnee(), forwardR = new ForwardKnee();
        // One knee's forward lift on the stairs (MotionTuning.StairKneeForward), in torsos toward the camera over standing.
        // From WatchShare of the line on its way up the knee is watched: its foot staying behind (under StairAnkleForwardShare
        // of the knee's way) for KickSeconds is a heel kicked back (walking in place), and the knee does not count until it
        // is back under half the line. Over the line with the foot along for two frames, clear of the other knee, it is up.
        private sealed class ForwardKnee
        {
            private const float WatchShare = .6f;
            private const double KickSeconds = .06;
            public bool Kicked;
            private double behindSince = -1, overSince = -1;
            public void Reset(bool kicked) { Kicked = kicked; behindSince = overSince = -1; }
            public bool Up(float fwd, float other, float foot, double now, float line, float share)
            {
                if (fwd < line * .5f) Kicked = false;
                bool watched = fwd > line * WatchShare && fwd - other > line * WatchShare * .8f;
                bool behind = watched && foot <= fwd * share;
                if (!behind) behindSince = -1; else if (behindSince < 0) behindSince = now;
                if (behind && now - behindSince >= KickSeconds) Kicked = true;
                bool over = fwd > line && fwd - other > line * .8f && !behind && !Kicked;
                if (!over) { overSince = -1; return false; }
                if (overSince < 0) { overSince = now; return false; }
                return true;
            }
        }
        // Easy judging on the stairs (MotionTuning.StairAnkleSteps): which foot is up over the other now.
        private bool footUpL, footUpR;
        private const double KneeStepActiveSeconds = .7;
        // Previous full-body frame, for the rise speed of shoulders and hips.
        private double lastTrackTime = -1;
        private float lastSy, lastHy;
        // How far the last tracked frame was toward a duck (1 = threshold); a loss after a dip counts as ducking.
        private float dropRatio;
        private double actionLockUntil, laneCandidateSince;
        private int laneCandidate;
        private bool Locked(double now) => now < actionLockUntil;
        private bool ActionSeen(int i) => vis[i] >= tuning.ActionVisibility;
        private void Lock(double now, double seconds) { if (now + seconds > actionLockUntil) actionLockUntil = now + seconds; }
        private int stepSign, pumpSign;
        // Step times for the cadence: enough slots for 3 s of the fastest sprint (about 240 steps a minute).
        private readonly double[] stepTimes = new double[16];
        private int stepIndex;
        // Running bounce: the highest hip rise since the last step, and its running average over the steps (body units).
        private float stepPeakRise, stepLowRise, bounce;
        private bool bounceHigh, footRearmed;
        private float otherPeak;
        private double otherPeakAt, footUpAt = -10;
        private float footNoise;
        private readonly float[] calmFeet = new float[10];
        // While running, a jump is measured from the running floor: the lowest hips and shoulders of the last 0.8 s (a tilted
        // camera can leave the whole run a little over the standing baseline).
        private readonly float[] floorHip = new float[24], floorShoulder = new float[24];
        private int floorIndex;
        private bool stepPeakValid, jumpedSinceStep;
        // Full body: how far the hips and the shoulders went up and down since the last knee swap (body units). A step of
        // running in place moves the whole body; knees bent in turn or heels raised while standing do not (QA 2026-11-25).
        private float bodyRise, bobLow, bobHigh;
        private bool bobValid, bodyRiseValid;
        // Calibration: when moving last restarted it, and the latest frame time.
        private double calibrationBrokeAt = -10, lastFrameTime, calibrationPausedSince = -1;
        public PoseStatus Status { get; private set; } = PoseStatus.Searching;
        public bool Calibrated => calibrated;
        // The calibrated standing pose in PoseFrame units (X as a share of the picture width at this aspect), for the
        // tutorial's joint comparison; not valid before calibration.
        public PoseBaseline Baseline(float aspect)
        {
            if (!calibrated || aspect <= 0) return default;
            // The full body's baseline as it looks at the player's current distance.
            float k = style == PlayStyle.UpperBody ? 1f : sizeRatio;
            float knee = float.IsNaN(bKneeL) ? float.NaN : (bKneeL + bKneeR) * .5f * k;
            return new PoseBaseline(style, ExpectX(bCx, aspect, k) / aspect, ExpectY(bSy, k), ExpectY(bHy, k), bScale * k, knee, float.IsNaN(bNose) ? bNose : ExpectY(bNose, k), aspect);
        }
        // What the classifier sees this frame (development builds draw it with F8): see MotionDebug.
        public readonly MotionDebug Debug = new MotionDebug();
        // Full body calibration is waiting because a knee is out of view.
        public bool KneesMissing { get; private set; }
        public float CalibrationProgress => calibrated ? 1f : Math.Min(1f, samples / (float)Math.Max(1, tuning.CalibrationFrames));
        public readonly MotionReading Reading = new MotionReading();
        // Steps a minute from the alternating knees (arm swings for the upper body) over the last 3 s; jumps do not count.
        public float StepsPerMinute { get; private set; }
        // High knees in place right now (MotionTuning.HighKneeThighShare and the rest): the pace does not drop below running.
        public bool HighKneeRunning { get; private set; }
        // The highest knee of the current step as a share of the thigh, and the run of high-knee steps.
        private float stepKneePeak; private int highKneeSteps; private double lastHighKneeStep = -10;
        public CadenceStage CadenceStage => Cadence.Stage(StepsPerMinute, tuning);
        // Running in place holds back the X pause only in the upper body: there the steps are arm swings, which can pass through
        // an X, and crossing the arms stops them. Full-body steps come from the knees and the body's bob, so a player jogging
        // in place can still pause with the X (QA: the X never paused while the feet kept stepping).
        public bool StepsBlockPause => style == PlayStyle.UpperBody && CadenceStage != CadenceStage.Standing;
        // Every step counted since the classifier was made (never reset, so a recalibration does not lose the run's tally).
        public int StepCount { get; private set; }
        // The player's running bounce (hip rise per step, body units) and the jump line in use right now.
        public float Bounce => bounce;
        public float JumpThreshold => JumpLine(lastFrameTime);
        // Calibration just restarted or waits because the player moved (for "움직이지 마세요").
        public bool CalibrationMoving => !calibrated && lastFrameTime - calibrationBrokeAt < .5;
        public PlayStyle Style => style;
        public MotionClassifier(MotionTuning motionTuning) { tuning = given = motionTuning ?? new MotionTuning(); for (int i = 0; i < legTimes.Length; i++) legTimes[i] = -1; }
        // Easy judging reads with the normal values while the body is out of the camera's range (see given).
        private void ChooseValues(PoseFrame frame, double now)
        {
            if (!given.EasyJudging) { tuning = given; return; }
            // Out of range for EasyOutOfRangeSeconds in a row (a jump lifting the head out for a moment is not).
            if (CameraDistance.Check(frame, style) == DistanceState.Ok) offSince = -1;
            else { if (offSince < 0) offSince = now; if (now - offSince >= given.EasyOutOfRangeSeconds) outOfRangeAt = now; }
            if (now - outOfRangeAt >= given.EasyFramedSeconds) { tuning = given; return; }
            if (tuning == given) tuning = given.NormalView();
        }
        public void SetStyle(PlayStyle next) { style = next; Recalibrate(); }
        // Boarding or leaving the cart switches the full body from side steps to leaning (and back).
        public void SetCart(bool riding) { if (riding == cart) return; cart = riding; cartChanged = true; }
        // On (or right before) a stair chunk: only knee steps matter there (stairs carry no hazards), so the jump reading is off.
        // Hopping high knees and stepping toward or away from the camera move the hips in the image and used to read as
        // "airborne", which blocked every knee step.
        private bool stairs;
        public void SetStairs(bool on) { stairs = on; if (on) airborne = hopping = false; }
        // A duck row is just ahead: a jump there would run into it, so the jump line rises (JumpDuckFactor).
        private bool duckAhead;
        public void SetDuckAhead(bool on) { duckAhead = on; }
        public void Recalibrate()
        {
            calibrated = false; samples = 0; smoothed = false; Reading.Clear(); airborne = hopping = handsUp = armsOut = duckOnLoss = false; tSince = tOffSince = reachSince = -1; armsUpAt = -10; reachRaw = 0; jumpBigDone = kneeBigDone = laneBigDone = pullUp = pullDownBig = false; dropRatio = 0; actionLockUntil = 0; laneCandidate = 0;
            crouchPendingSince = -1; crouchSince = -10; lastTrackTime = -1; laneLastTime = -1; lastKneeStep = -10; kneeSide = 0; kneeUpL = kneeUpR = footUpL = footUpR = false; forwardL.Reset(false); forwardR.Reset(false); pumpUntil = 0; stepSign = pumpSign = 0; StepsPerMinute = 0; HighKneeRunning = false; stepKneePeak = 0; highKneeSteps = 0; lastHighKneeStep = -10;
            Array.Clear(stepTimes, 0, stepTimes.Length); stepIndex = 0; lastStep = -10; bounce = 0; stepPeakValid = jumpedSinceStep = bobValid = bodyRiseValid = false; calibrationBrokeAt = -10; calibrationPausedSince = -1;
            Array.Clear(sizeTimes, 0, sizeTimes.Length); sizeIndex = 0; gateSize = 0; airborneSince = -10; sizeRatio = 1f; size = lastSize = 0; lastGrounded = rebaseUntil = -10; lastHipRise = lastShoulderRise = 0; bWidthRatio = float.NaN; for (int i = 0; i < StillFrames; i++) stillTimes[i] = -1; movingAt = -10; kneesSeenAt = anklesSeenAt = crossedAt = feetApartAt = bounceAt = feetUnevenAt = -10; bounceHigh = footRearmed = false; otherPeak = 0; footUpAt = -10; footNoise = 0; Array.Clear(calmFeet, 0, calmFeet.Length); feetDiff = float.NaN; bobNoise = 0; bAnkleSkew = float.NaN; Array.Clear(footHistory, 0, footHistory.Length);
            for (int i = 0; i < legTimes.Length; i++) legTimes[i] = -1;
            LegsInView = true;
            Status = PoseStatus.Calibrating;
        }

        public MotionReading Update(PoseFrame frame)
        {
            Reading.JumpEdge = false; Reading.KneeStep = false; Reading.BigJump = Reading.BigKnee = Reading.BigLane = false; Reading.ArmsUpEdge = false;
            double now = frame.Time; lastFrameTime = now;
            ChooseValues(frame, now);
            if (!frame.HasPose || !Smooth(frame) || !RequiredVisible())
            {
                laneLastTime = -1;
                if (lostSince < 0) { lostSince = now; duckOnLoss = calibrated && Status == PoseStatus.Tracking && dropRatio > .5f; }
                double lost = now - lostSince;
                if (calibrated && lost <= tuning.LostGraceSeconds && !duckOnLoss) return Reading;
                if (calibrated && duckOnLoss && lost <= tuning.DuckHoldSeconds) { Reading.Crouch = true; Reading.Active = true; Status = PoseStatus.Tracking; return Reading; }
                if (now - lostSince > tuning.LostSeconds && calibrated) Recalibrate();
                Status = PoseStatus.Searching; Reading.Crouch = Reading.Active = Reading.ArmsCrossed = false; crouchPendingSince = -1; kneeSide = 0; kneeUpL = kneeUpR = footUpL = footUpR = false;
                return Reading;
            }
            // Landmarks right after re-acquiring the body jump around; ignore actions for a moment.
            if (lostSince >= 0 && calibrated)
            {
                Lock(now, tuning.ReacquireLockSeconds);
                // Back at a clearly different size: most likely someone else stepped in. Re-take the baseline from them.
                if (style != PlayStyle.UpperBody && lastSize > 0 && Math.Abs(BodySize() / lastSize - 1) > tuning.SwapSizeChange) StartRebase(now);
            }
            lostSince = -1;
            if (!calibrated) { Calibrate(frame.Aspect, now); return Reading; }
            Status = PoseStatus.Tracking;
            UpdateReach();
            if (style == PlayStyle.UpperBody) TrackUpper(frame.Aspect, now); else TrackFull(frame.Aspect, now);
            UpdateArmsUp();
            UpdateCadence(now);
            // The X holds through a short gap (a wrist fading for a few frames) so one X is one X.
            if (ArmsCrossed()) { crossedAt = now; Reading.ArmsCrossed = true; }
            else if (Reading.ArmsCrossed && now - crossedAt > tuning.CrossHoldSeconds) Reading.ArmsCrossed = false;
            Reading.Active = now - lastStep < .8 || now - lastJump < 1 || Reading.Crouch || now - lastKneeStep < KneeStepActiveSeconds || now - lastLaneChange < 1 || now < pumpUntil;
            return Reading;
        }

        // The X: the wrists have swapped sides (crossed past each other by a sixth of the shoulder width), both in front of the
        // chest (from just above the shoulder line to well below it) and near the body's centre line.
        private bool ArmsCrossed()
        {
            if (!ActionSeen(PoseJoint.LeftWrist) || !ActionSeen(PoseJoint.RightWrist)) return false;
            float width = ShoulderWidth; if (width < 1e-4f) return false;
            float shoulders = px[PoseJoint.LeftShoulder] - px[PoseJoint.RightShoulder], wrists = px[PoseJoint.LeftWrist] - px[PoseJoint.RightWrist];
            if (Math.Sign(shoulders) == 0 || Math.Sign(wrists) == Math.Sign(shoulders) || Math.Abs(wrists) / width < tuning.CrossOverlap) return false;
            foreach (int wrist in new[] { PoseJoint.LeftWrist, PoseJoint.RightWrist })
            {
                float down = (py[wrist] - ShoulderY) / width;
                if (down < -.3f || down > tuning.CrossBelowShoulder || Math.Abs(px[wrist] - ShoulderX) / width > 1f) return false;
            }
            return true;
        }
        // Arms-up in both styles: both wrists over the calibrated head height (the live nose drops when ducking). A hand raised
        // past the top of the picture fades out (QA: the full body view cuts the wrists off): it still counts when its elbow is
        // seen over the head and the hand was last seen above that elbow. Released when a hand (or, with the hand gone, its
        // elbow) comes back under the shoulders, so holding the pose is one edge.
        private void UpdateArmsUp()
        {
            // The full body compares with the calibrated head seen at the player's current distance.
            float k = style == PlayStyle.UpperBody ? 1f : sizeRatio;
            float head = !float.IsNaN(bNose) ? ExpectY(bNose, k) : ExpectY(bSy, k) - bScale * k, above = tuning.UpperHandsAboveNose * bScale * k;
            bool up = ArmUp(PoseJoint.LeftWrist, PoseJoint.LeftElbow, head, above) && ArmUp(PoseJoint.RightWrist, PoseJoint.RightElbow, head, above);
            if (up && !Reading.ArmsUp) { Reading.ArmsUp = true; Reading.ArmsUpEdge = true; }
            else if (!up && Reading.ArmsUp && (ArmDown(PoseJoint.LeftWrist, PoseJoint.LeftElbow) || ArmDown(PoseJoint.RightWrist, PoseJoint.RightElbow))) Reading.ArmsUp = false;
        }
        private bool ArmUp(int wrist, int elbow, float head, float above) => ActionSeen(wrist)
            ? py[wrist] < head - above
            : ActionSeen(elbow) && py[elbow] < head && py[wrist] < py[elbow];
        private bool ArmDown(int wrist, int elbow) => ActionSeen(wrist) ? py[wrist] > ShoulderY : !ActionSeen(elbow) || py[elbow] > ShoulderY;
        private bool Smooth(PoseFrame frame)
        {
            float a = smoothed ? Clamp(tuning.Smoothing, .05f, 1f) : 1f;
            for (int i = 0; i < PoseFrame.Count; i++)
            {
                var p = frame.Points[i];
                if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsInfinity(p.X) || float.IsInfinity(p.Y)) return false;
                // Full body: a knee, ankle or foot outside the picture is a guess, never seen (LegsInView).
                outside[i] = style != PlayStyle.UpperBody && i >= PoseJoint.LeftKnee && Outside(p);
                float v = outside[i] ? 0f : p.Visibility;
                // Faint joints keep their last position instead of jumping to a guess.
                if (!smoothed || v >= MinVisibility * .6f) { px[i] += (p.X * frame.Aspect - px[i]) * a; py[i] += (p.Y - py[i]) * a; pz[i] += ((float.IsNaN(p.Z) || float.IsInfinity(p.Z) ? 0f : p.Z * frame.Aspect) - pz[i]) * a; }
                vis[i] = v;
            }
            smoothed = true; return true;
        }
        private float MinVisibility => style == PlayStyle.UpperBody ? tuning.UpperMinVisibility : tuning.MinVisibility;
        private bool Seen(int i) => vis[i] >= MinVisibility;
        private bool RequiredVisible() => style == PlayStyle.UpperBody
            ? Seen(PoseJoint.LeftShoulder) && Seen(PoseJoint.RightShoulder)
            : Seen(PoseJoint.LeftShoulder) && Seen(PoseJoint.RightShoulder) && Seen(PoseJoint.LeftHip) && Seen(PoseJoint.RightHip);

        private float ShoulderX => (px[PoseJoint.LeftShoulder] + px[PoseJoint.RightShoulder]) * .5f;
        private float ShoulderY => (py[PoseJoint.LeftShoulder] + py[PoseJoint.RightShoulder]) * .5f;
        private float HipX => (px[PoseJoint.LeftHip] + px[PoseJoint.RightHip]) * .5f;
        private float HipY => (py[PoseJoint.LeftHip] + py[PoseJoint.RightHip]) * .5f;
        private float ShoulderWidth => Distance(PoseJoint.LeftShoulder, PoseJoint.RightShoulder);
        private float Torso => (float)Math.Sqrt((ShoulderX - HipX) * (ShoulderX - HipX) + (ShoulderY - HipY) * (ShoulderY - HipY));
        private float Distance(int a, int b) => (float)Math.Sqrt((px[a] - px[b]) * (px[a] - px[b]) + (py[a] - py[b]) * (py[a] - py[b]));
        // The full body follows where the hips stand: stepping into the side zone changes lane, leaning the shoulders
        // alone does not. The upper body only has the shoulders.
        private float CentreX => style == PlayStyle.UpperBody ? ShoulderX : HipX;
        // Sideways offset of the shoulders over the hips (raw, divide by the body scale): the cart lean.
        private float Tilt => ShoulderX - HipX;
        private float CurrentScale => style == PlayStyle.UpperBody ? ShoulderWidth : Torso;
        // Shoulder line tilt in degrees, positive when the shoulder further along +X is lower (a lean toward +X).
        // The slope does not depend on which shoulder is which, so a mirrored camera reads the same.
        private float Roll
        {
            get
            {
                float dx = px[PoseJoint.RightShoulder] - px[PoseJoint.LeftShoulder];
                if (Math.Abs(dx) < 1e-4f) return 0f;
                return (float)(Math.Atan((py[PoseJoint.RightShoulder] - py[PoseJoint.LeftShoulder]) / dx) * 180 / Math.PI);
            }
        }
        private bool KneesSeen => Seen(PoseJoint.LeftKnee) && Seen(PoseJoint.RightKnee);
        private bool AnklesSeen => Seen(PoseJoint.LeftAnkle) && Seen(PoseJoint.RightAnkle);
        private float AnkleY => (py[PoseJoint.LeftAnkle] + py[PoseJoint.RightAnkle]) * .5f;
        // The lower ankle in the picture: the foot on the ground while the other one is lifted.
        private float FootY => Math.Max(py[PoseJoint.LeftAnkle], py[PoseJoint.RightAnkle]);
        // The floor under the player: the lowest foot over the last half second (both feet leave it while running or jumping).
        private readonly float[] footHistory = new float[16];
        private int footIndex;
        private float GroundY { get { float g = FootY; foreach (float f in footHistory) if (f > g) g = f; return g; } }
        private void RememberFoot() { footHistory[footIndex] = AnklesSeen ? FootY : 0; footIndex = (footIndex + 1) % footHistory.Length; }
        private float KneeY => (py[PoseJoint.LeftKnee] + py[PoseJoint.RightKnee]) * .5f;
        // Full-body size now (torso units, see size).
        // The torso's height (not its length: a sideways lean must not grow it) or the shoulder width times its calibrated
        // ratio, whichever is larger (a forward bend shortens the torso, a quarter turn narrows the shoulders).
        private float BodySize() => float.IsNaN(bWidthRatio) ? Torso : Math.Max(Math.Abs(HipY - ShoulderY), ShoulderWidth * bWidthRatio);
        // A calibrated picture row or column as it would look with the body at k times its calibrated size: the picture
        // grows around the horizon row and the centre column. The horizon is the picture's middle for a level camera.
        private float ExpectY(float baseline, float k) => HorizonY + (baseline - HorizonY) * k;
        private static float ExpectX(float baseline, float aspect, float k) => aspect * .5f + (baseline - aspect * .5f) * k;
        private float ExpectY(float baseline) => ExpectY(baseline, sizeRatio);
        private float KneeDrop(int knee, int hip) => py[knee] - py[hip];
        // How far a joint stands toward the camera from its own hip (picture heights; turning the body moves both alike).
        private float Forward(int joint, int hip) => pz[hip] - pz[joint];

        private void Calibrate(float aspect, double now)
        {
            Status = PoseStatus.Calibrating;
            float scale = CurrentScale;
            if (scale < .02f) { samples = 0; return; }
            // Full body play reads knees (high knee, crouch); a calibration without both knees in view does not count.
            KneesMissing = style == PlayStyle.FullBody && !KneesSeen;
            if (KneesMissing) { samples = 0; return; }
            // The baseline must be a calm standing pose (owner 2026-12-04): a small move away from the samples so far skips the
            // frame and the measurement waits (the ring pauses); a big one, or staying away CalibrationPauseSeconds, starts over.
            if (samples > 0)
            {
                float meanX = sumCx / samples, meanY = sumSy / samples, meanScale = sumScale / samples;
                // How far off, as a share of each check's own still limit (1 = the limit).
                float off = Math.Max(Math.Abs(CentreX - meanX), Math.Abs(ShoulderY - meanY)) / (tuning.CalibrationStillness * meanScale);
                // The full body's centre is the hips only; a shoulder sway counts too, or it becomes the cart's "upright" lean.
                if (style != PlayStyle.UpperBody) off = Math.Max(off, Math.Abs(Tilt / scale - sumTilt / samples) / tuning.CalibrationStillness);
                // The upper body's lean is also the shoulder tilt: a rocking shoulder line counts too.
                else off = Math.Max(off, Math.Abs(Roll - sumRoll / samples) / (tuning.UpperLeanEnterDegrees * .5f));
                float restart = tuning.CalibrationRestart / Math.Max(1e-4f, tuning.CalibrationStillness);
                if (off > 1)
                {
                    calibrationBrokeAt = now;
                    if (calibrationPausedSince < 0) calibrationPausedSince = now;
                    if (off <= restart && now - calibrationPausedSince < tuning.CalibrationPauseSeconds) return;
                    samples = 0;
                }
                calibrationPausedSince = -1;
            }
            if (samples == 0) { calibrationPausedSince = -1; sumCx = sumSy = sumHy = sumScale = sumKneeL = sumKneeR = sumAnkle = sumNose = sumTilt = sumRoll = sumFoot = sumKneeY = sumWidth = sumHeight = sumSkew = 0; ankleSamples = noseSamples = kneeSamples = 0; sumFwdKneeL = sumFwdKneeR = sumFwdAnkleL = sumFwdAnkleR = 0; }
            samples++;
            sumCx += CentreX; sumSy += ShoulderY; sumScale += scale; sumWidth += ShoulderWidth; sumHeight += Math.Abs(HipY - ShoulderY);
            // Standing straight is rarely exactly upright to the camera; the cart lean is measured from this posture.
            if (style != PlayStyle.UpperBody) { sumHy += HipY; sumTilt += Tilt / scale; } else sumRoll += Roll;
            if (KneesSeen && style != PlayStyle.UpperBody) { sumKneeL += KneeDrop(PoseJoint.LeftKnee, PoseJoint.LeftHip); sumKneeR += KneeDrop(PoseJoint.RightKnee, PoseJoint.RightHip); sumKneeY += KneeY; kneeSamples++; }
            if (AnklesSeen && style != PlayStyle.UpperBody) { sumAnkle += AnkleY; sumFoot += FootY; sumSkew += py[PoseJoint.RightAnkle] - py[PoseJoint.LeftAnkle]; ankleSamples++; }
            if (KneesSeen && AnklesSeen && style != PlayStyle.UpperBody)
            {
                sumFwdKneeL += Forward(PoseJoint.LeftKnee, PoseJoint.LeftHip); sumFwdKneeR += Forward(PoseJoint.RightKnee, PoseJoint.RightHip);
                sumFwdAnkleL += Forward(PoseJoint.LeftAnkle, PoseJoint.LeftHip); sumFwdAnkleR += Forward(PoseJoint.RightAnkle, PoseJoint.RightHip);
            }
            if (Seen(PoseJoint.Nose)) { sumNose += py[PoseJoint.Nose]; noseSamples++; }
            if (samples < tuning.CalibrationFrames) return;
            bCx = sumCx / samples; bSy = sumSy / samples; bHy = sumHy / samples; bScale = sumScale / samples; bTilt = sumTilt / samples; bRoll = sumRoll / samples;
            bKneeL = kneeSamples > 0 ? sumKneeL / kneeSamples : float.NaN; bKneeR = kneeSamples > 0 ? sumKneeR / kneeSamples : float.NaN;
            bAnkle = ankleSamples > 0 ? sumAnkle / ankleSamples : float.NaN; bNose = noseSamples > 0 ? sumNose / noseSamples : float.NaN;
            bAnkleSkew = ankleSamples > 0 ? sumSkew / ankleSamples : float.NaN;
            bFoot = ankleSamples > 0 ? sumFoot / ankleSamples : float.NaN; bKneeY = kneeSamples > 0 ? sumKneeY / kneeSamples : float.NaN;
            bWidthRatio = style != PlayStyle.UpperBody && sumWidth > 0 ? sumHeight / sumWidth : float.NaN;
            // The knees and ankles were in view for every sample here (the knees are required, the ankles nearly always).
            float zs = Math.Max(1, Math.Min(kneeSamples, ankleSamples));
            bFwdKneeL = sumFwdKneeL / zs; bFwdKneeR = sumFwdKneeR / zs; bFwdAnkleL = sumFwdAnkleL / zs; bFwdAnkleR = sumFwdAnkleR / zs;
            size = lastSize = bScale; sizeRatio = 1f; refPending = true;
            calibrated = true; Reading.Clear(); Status = PoseStatus.Tracking;
        }

        private float Scale() => Clamp(CurrentScale, bScale * .6f, bScale * 1.6f);

        // Sideways speed of the lane offset (body units per second), for reading the lane slightly ahead.
        private float laneSpeed, laneLastOffset;
        private double laneLastTime = -1;
        private float LaneLead(float offset, double now)
        {
            double dt = now - laneLastTime;
            if (laneLastTime < 0 || dt <= 0 || dt > .25) laneSpeed = 0;
            else laneSpeed += ((float)((offset - laneLastOffset) / dt) - laneSpeed) * .5f;
            laneLastTime = now; laneLastOffset = offset;
            return Clamp(laneSpeed * tuning.LanePredictSeconds, -tuning.LanePredictMax, tuning.LanePredictMax);
        }

        private void UpdateLane(float offset, float enter, float exit, double now, bool locked)
        {
            offset += LaneLead(offset, now);
            int lane = Reading.Lane;
            if (lane == 0) { if (offset < -enter) lane = -1; else if (offset > enter) lane = 1; }
            else if (lane < 0) { if (offset > -exit) lane = offset > enter ? 1 : 0; }
            else if (offset < exit) lane = offset < -enter ? -1 : 0;
            // While locked, or until the new zone has held for a moment, the lane does not change.
            if (locked || lane == Reading.Lane) { laneCandidate = Reading.Lane; return; }
            if (lane != laneCandidate) { laneCandidate = lane; laneCandidateSince = now; return; }
            if (now - laneCandidateSince < tuning.LaneHoldSeconds) return;
            Reading.Lane = lane; lastLaneChange = now; laneBigDone = false;
        }

        private void TrackFull(float aspect, double now)
        {
            // The body's size now and against the calibration: walking toward the camera is not a jump, walking away not a crouch.
            if (KneesSeen) kneesSeenAt = now;
            if (AnklesSeen) anklesSeenAt = now;
            UpdateLegs(now);
            Debug.LegsInView = LegsInView;
            RememberFoot();
            float raw = BodySize();
            // A body twice as big or half as big from one frame to the next is another person, not a step.
            if (lastSize > 0 && Math.Abs(raw / lastSize - 1) > tuning.SwapSizeJump && now - lastTrackTime < .2) { StartRebase(now); size = raw; }
            // The size is smoothed: a step toward the camera takes a good part of a second, and shoulder jitter on a small,
            // far body would otherwise move every point measured against the horizon.
            else size = size > 0 ? size + (raw - size) * tuning.SizeSmoothing : raw;
            sizeRatio = Clamp(size / Math.Max(1e-4f, bScale), .4f, 2.5f);
            lastSize = raw;
            // The jump's size check reads a less smoothed size, so the start of a step toward the camera shows at once.
            gateSize = gateSize > 0 && now - lastTrackTime < .2 ? gateSize + (raw - gateSize) * .4f : raw;
            sizeTimes[sizeIndex] = now; sizeValues[sizeIndex] = gateSize; sizeIndex = (sizeIndex + 1) % sizeTimes.Length;
            float scale = size;
            Debug.Size = sizeRatio; Debug.KneeAngle = KneeAngle();
            if (now < rebaseUntil)
            {
                // Re-taking the baseline: follow the new body quickly, read nothing.
                DriftFull(aspect, now, tuning.RebaseDrift);
                Reading.Crouch = false; airborne = hopping = false; crouchPendingSince = -1; dropRatio = 0; laneLastTime = -1;
                lastTrackTime = now; lastHipRise = lastShoulderRise = 0; lastGrounded = now;
                Debug.Rebasing = true;
                return;
            }
            Debug.Rebasing = false;
            if (refPending) { refPending = false; refScale = bScale; refSy = bSy; refHy = bHy; refFoot = bFoot; }
            // On foot: where the hips stand. In the cart: how far the shoulders tilt over the hips; stepping aside does nothing.
            float offset = cart ? Tilt / scale - bTilt : (CentreX - ExpectX(bCx, aspect, sizeRatio)) / scale;
            float enter = cart ? tuning.CartLeanEnter : tuning.LaneEnter, exit = cart ? tuning.CartLeanExit : tuning.LaneExit;
            // The crouch is measured in live torso lengths like before (a bent trunk shortens it, so a duck reads a little deeper).
            float drop = CrouchDropNow(Clamp(Torso, scale * .6f, scale * 1.6f)), hipRise = (ExpectY(bHy) - HipY) / scale, shoulderRise = (ExpectY(bSy) - ShoulderY) / scale;
            // Rise speed of the slower of shoulders and hips, in body units per second.
            double dt = now - lastTrackTime;
            float riseSpeed = lastTrackTime >= 0 && dt > 0 && dt < .2 ? Math.Min(shoulderRise - lastShoulderRise, hipRise - lastHipRise) / (float)dt : 0f;
            lastTrackTime = now; lastHipRise = hipRise; lastShoulderRise = shoulderRise;
            dropRatio = drop / tuning.CrouchDrop;
            // A fresh crouch may be a jump wind-up; it keeps the lane until the cancel window has passed.
            bool windUp = now - crouchSince < tuning.CrouchJumpCancelSeconds;
            // A dip moves the shoulders; it must not read as a sideways step.
            bool laneLocked = Locked(now) || airborne || Reading.Crouch || windUp || dropRatio > .6f;
            // Boarding or leaving: read the zone afresh, the other measure's zone means nothing here.
            // Mid-jump or crouching the body is not settled, so it starts from the centre and the usual hold applies from there.
            if (cartChanged) { cartChanged = false; laneLastTime = -1; Reading.Lane = laneCandidate = !laneLocked && Math.Abs(offset) > enter ? Math.Sign(offset) : 0; }
            UpdateLane(offset, enter, exit, now, laneLocked);
            bool feetUp = !AnklesSeen || float.IsNaN(bAnkle) || (ExpectY(bAnkle) - AnkleY) / scale > tuning.JumpRise * .5f;
            // One foot above the other (body units, + when the left one is higher); NaN without the feet. While the feet keep
            // swapping (running in place) the jump line is at least RunningJumpFloor: a running bounce is big.
            feetDiff = !stairs && AnklesUsable && !float.IsNaN(bAnkleSkew) ? ((py[PoseJoint.RightAnkle] - py[PoseJoint.LeftAnkle]) - bAnkleSkew * sizeRatio) / scale : float.NaN;
            if (!float.IsNaN(feetDiff) && Math.Abs(feetDiff) > tuning.AnkleStepLift * 2) feetApartAt = now;
            bool feetLevel = float.IsNaN(feetDiff) || Math.Abs(feetDiff) <= tuning.JumpAnkleSymmetry;
            // One foot up while the hips are still down: a step (the start of a run), not a jump's wind-up.
            // The limit is at least JumpWindupSymmetry and clears the feet's own jitter while standing still (footNoise).
            if (!airborne && !float.IsNaN(feetDiff) && Math.Abs(feetDiff) > Math.Max(tuning.JumpWindupSymmetry, footNoise * tuning.FootNoiseFactor)
                && hipRise - jumpHipFloor < tuning.JumpRise * .4f) feetUnevenAt = now;
            bool bothFeetWindUp = airborne || now - feetUnevenAt > tuning.JumpWindupSeconds;
            // Running in place bounces the hips; while running the jump line sits well above the player's own bounce.
            float jumpLine = JumpLine(now);
            if (now - feetApartAt < .5) jumpLine = Math.Max(jumpLine, tuning.RunningJumpFloor);
            // A jump lifts both knees together; a running step has one knee up.
            bool kneesLevel = !KneesSeen || !ActionSeen(PoseJoint.LeftKnee) || !ActionSeen(PoseJoint.RightKnee) || float.IsNaN(bKneeL)
                || Math.Abs(KneeLift(PoseJoint.LeftKnee, PoseJoint.LeftHip, bKneeL, scale) - KneeLift(PoseJoint.RightKnee, PoseJoint.RightHip, bKneeR, scale)) <= tuning.JumpKneeSymmetry;
            // A jump leaves the ground fast and keeps the body's size; walking toward or away from the camera moves the hips in
            // the picture slowly and changes the size.
            // The ground line stays the normal one under easy judging: a lower one misses the dip before a running jump, and
            // the take-off window runs out before the jump (QA 2026-12-04).
            float sizeChange = SizeChange(now, tuning.JumpSizeWindow);
            bool drifting = !airborne && (sizeChange > tuning.EasyJumpSizeChange || now - crouchEndAt < tuning.EasyJumpAfterCrouchSeconds);
            if (hipRise < Stricter(tuning.JumpRise, tuning.StrictJumpRise) * .4f) { lastGrounded = now; takeOffSpeed = easyTakeOffSpeed = 0; }
            else { takeOffSpeed = Math.Max(takeOffSpeed, riseSpeed); if (!drifting) easyTakeOffSpeed = Math.Max(easyTakeOffSpeed, riseSpeed); }
            // Easy judging (QA 2026-12-04): its lower jump line and take-off speed only while the body keeps its size and not just
            // after a crouch; drifting toward or away from the camera or standing up takes the normal ones. Normal: no change.
            // A take-off speed reached while drifting or standing up (the body rising out of a crouch) only counts against the
            // normal take-off line, also once the drift ends (QA 2026-12-04: standing up toward the camera, then a jump read at
            // the easy line with the hips going down).
            float takeOffLine = drifting ? Stricter(tuning.JumpTakeOffSpeed, tuning.StrictJumpTakeOffSpeed) : tuning.JumpTakeOffSpeed;
            if (drifting && tuning.StrictJumpRise > 0) jumpLine = Math.Max(jumpLine, tuning.StrictJumpRise * (duckAhead ? tuning.JumpDuckFactor : 1f));
            float speed = tuning.StrictJumpTakeOffSpeed > 0 ? Math.Max(easyTakeOffSpeed, takeOffSpeed >= Stricter(tuning.JumpTakeOffSpeed, tuning.StrictJumpTakeOffSpeed) ? takeOffSpeed : 0f) : takeOffSpeed;
            bool takeOff = airborne || now - lastGrounded <= tuning.JumpRiseSeconds && speed >= takeOffLine;
            bool steadySize = airborne || sizeChange <= tuning.JumpSizeChange;
            floorHip[floorIndex] = hipRise; floorShoulder[floorIndex] = shoulderRise; floorIndex = (floorIndex + 1) % floorHip.Length;
            float hipFloor = 0, shoulderFloor = 0;
            if (Running(now) && !airborne)
            {
                hipFloor = float.MaxValue; shoulderFloor = float.MaxValue;
                for (int i = 0; i < floorHip.Length; i++) { hipFloor = Math.Min(hipFloor, floorHip[i]); shoulderFloor = Math.Min(shoulderFloor, floorShoulder[i]); }
                hipFloor = Math.Max(0, hipFloor); shoulderFloor = Math.Max(0, shoulderFloor);
            }
            if (!airborne) { jumpHipFloor = hipFloor; jumpShoulderFloor = shoulderFloor; }
            bool up = hipRise - jumpHipFloor > jumpLine && shoulderRise - jumpShoulderFloor > jumpLine * .8f && feetUp && kneesLevel && (feetLevel || airborne) && bothFeetWindUp && takeOff && steadySize;
            Debug.TakeOffSpeed = takeOffSpeed; Debug.HipRise = hipRise; Debug.Drop = drop; Debug.RiseSpeed = riseSpeed; Debug.JumpLine = jumpLine; Debug.SizeChange = sizeChange;
            // The body's rise: hips and shoulders together, lightly filtered so joint jitter does not read as a bounce. Only its
            // swing between knee swaps counts; it is measured against the baseline at today's size (walking toward or away
            // from the camera is not a bounce) in live torso lengths like before.
            float rawRise = ((ExpectY(bHy) + ExpectY(bSy)) - (HipY + ShoulderY)) * .5f / Clamp(Torso, scale * .6f, scale * 1.6f);
            bodyRise = bodyRiseValid ? bodyRise + (rawRise - bodyRise) * .5f : rawRise; bodyRiseValid = true;
            if (!bobValid) { bobLow = bobHigh = bodyRise; bobValid = true; }
            else { bobLow = Math.Min(bobLow, bodyRise); bobHigh = Math.Max(bobHigh, bodyRise); }
            if (airborne) jumpedSinceStep = true;
            else
            {
                stepPeakRise = stepPeakValid ? Math.Max(stepPeakRise, hipRise) : hipRise;
                stepLowRise = stepPeakValid ? Math.Min(stepLowRise, hipRise) : hipRise; stepPeakValid = true;
            }
            // Jump wins over a crouch that only just confirmed: the dip was the take-off. No refractory lock.
            if (up && Reading.Crouch && windUp) Reading.Crouch = false;
            if (stairs || !LegsInView) up = false;
            if (up && !airborne && now - lastJump > .25 && !Locked(now) && !Reading.Crouch)
            {
                Reading.JumpEdge = true; lastJump = now;
                // A dip right before take-off is part of the jump, not a slide.
                if (!Reading.Crouch) crouchPendingSince = -1;
            }
            // A running bounce: the hips rose past JumpRise over the running floor, stayed under the running line and came back
            // down. Marked on the way down, so the rise of a jump never raises its own line.
            if (up || airborne) bounceHigh = false;
            else if (Running(now) && hipRise - jumpHipFloor > tuning.JumpRise) bounceHigh = true;
            else if (bounceHigh && hipRise - jumpHipFloor < tuning.JumpRise * .4f) { bounceHigh = false; bounceAt = now; }
            if (up && !airborne) airborneSince = now;
            if (up) airborne = true;
            else if (airborne && hipRise - jumpHipFloor < tuning.JumpRise * .4f) { airborne = false; landingUntil = now + tuning.LandingGraceSeconds; }
            // Nobody stays in the air this long: the hips only look high (the body moved toward a tilted camera).
            if (airborne && now - airborneSince > tuning.MaxAirSeconds) { airborne = hopping = false; lastGrounded = now; takeOffSpeed = easyTakeOffSpeed = 0; }
            // A low hop never reaches the jump line; a fast rise still earns the landing grace once the hips settle.
            if (riseSpeed > tuning.JumpAttemptSpeed) hopping = true;
            else if (hopping && hipRise < tuning.JumpRise * .4f) { hopping = false; landingUntil = Math.Max(landingUntil, now + tuning.LandingGraceSeconds); }
            // Crouch: the body got shorter between the shoulders and the feet (bent knees, bent trunk). Knees bent well past
            // standing also count from a smaller drop.
            // Both knees bent (the straighter one too): one bent running leg is not a crouch.
            bool bentKnees = KneeAngleBoth() <= tuning.CrouchKneeAngle && now - lastStep > .5;
            // Easy judging (QA 2026-12-04): its lower line and shorter confirm only with a knee bent and no step going; a
            // straight-legged drop (walking toward or away from the camera, a running dip) takes the normal ones. Normal: no change.
            bool kneeBent = KneeAngle() <= tuning.CrouchKneeAngle && now - lastStep > .5;
            bool steadyBody = now - lastStep > .5 && SizeChange(now, tuning.EasyCrouchSteadySeconds) <= tuning.EasyCrouchSizeChange;
            float crouchLine = kneeBent || steadyBody ? tuning.CrouchDrop : Stricter(tuning.CrouchDrop, tuning.StrictCrouchDrop);
            float confirm = kneeBent ? tuning.CrouchConfirmSeconds : Stricter(tuning.CrouchConfirmSeconds, tuning.StrictCrouchConfirmSeconds);
            bool down = (drop > crouchLine || bentKnees && drop > tuning.CrouchDrop * tuning.CrouchKneeShare) && !airborne && now >= landingUntil && LegsInView;
            UpdateCrouch(down, drop < tuning.CrouchDrop * .65f && !bentKnees, now, confirm, tuning.CrouchJumpCancelSeconds);
            // Big: a half squat (knee angle, or the hips well down when the ankles are out of view).
            Reading.CrouchDeep = Reading.Crouch && (Debug.KneeAngle <= tuning.DeepKneeAngle || hipRise <= -tuning.DeepHipDrop);
            Reading.CrouchDepth = Depth(1.5f);
            // Big: hips and shoulders both over the jump line for a moment after take-off.
            if (!airborne) jumpBigDone = false;
            else if (!jumpBigDone && now - lastJump >= tuning.BigJumpAirSeconds && hipRise > jumpLine && shoulderRise > jumpLine) { jumpBigDone = true; Reading.BigJump = true; }
            // Big: the hips and the shoulders both moved a shoulder width or more (a side step, not a lean); on foot only.
            if (!cart && Reading.Lane != 0 && !laneBigDone && now - lastLaneChange < .5)
            {
                float width = ShoulderWidth * tuning.BigSideStepWidths, centre = ExpectX(bCx, aspect, sizeRatio);
                if (Math.Abs(HipX - centre) >= width && Math.Abs(ShoulderX - centre - bTilt * scale) >= width) { laneBigDone = true; Reading.BigLane = true; }
            }
            // High knee: one knee rises toward its hip; squats and tucks move both knees, so require asymmetry.
            Debug.KneeLift = 0f;
            if (KneesUsable && !float.IsNaN(bKneeL) && LegsInView)
            {
                float liftL = KneeLift(PoseJoint.LeftKnee, PoseJoint.LeftHip, bKneeL, scale);
                float liftR = KneeLift(PoseJoint.RightKnee, PoseJoint.RightHip, bKneeR, scale);
                if (bKneeL > 0 && bKneeR > 0) Debug.KneeLift = Math.Max(0f, Math.Max(liftL / (bKneeL * sizeRatio / scale), liftR / (bKneeR * sizeRatio / scale)));
                // How far each knee rose as a share of its thigh (the knee below the hip while standing), for high knees.
                if (!stairs && !airborne && bKneeL > 0 && bKneeR > 0)
                    stepKneePeak = Math.Max(stepKneePeak, Math.Max(liftL / (bKneeL * sizeRatio / scale), liftR / (bKneeR * sizeRatio / scale)));
                float diff = liftL - liftR;
                // A knee step is the rising edge of a knee crossing the lift line on the other side from the last one.
                // On the stairs a lower line (StairKneeLift): a high webcam shows little of a knee lift (owner 2026-12-04).
                float kneeLine = stairs ? tuning.StairKneeLift : tuning.HighKneeLift;
                bool upL = !airborne && liftL > kneeLine && diff > kneeLine * .7f;
                bool upR = !airborne && liftR > kneeLine && -diff > kneeLine * .7f;
                // On the stairs a knee lifted straight ahead comes mostly toward the camera and, from a webcam above the hips,
                // hardly rises on screen (owner 2026-12-04, expo). BlazePose's depth sees it: one knee StairKneeForward torsos
                // nearer the camera than standing, the other knee not, and that foot coming along (StairAnkleForwardShare of
                // the knee's way: the shin hangs under a lifted knee; a heel kicked back, a knee bent with the toes down,
                // a squat or a turn of the body do not do this).
                Debug.KneeForward = 0f;
                float towardL = 0f, towardR = 0f;
                float k = sizeRatio;
                float fwdL = (Forward(PoseJoint.LeftKnee, PoseJoint.LeftHip) - bFwdKneeL * k) / scale, fwdR = (Forward(PoseJoint.RightKnee, PoseJoint.RightHip) - bFwdKneeR * k) / scale;
                float ankleL = (Forward(PoseJoint.LeftAnkle, PoseJoint.LeftHip) - bFwdAnkleL * k) / scale, ankleR = (Forward(PoseJoint.RightAnkle, PoseJoint.RightHip) - bFwdAnkleR * k) / scale;
                // A knee never comes more than a few torsos forward (the owner's high knee: about 3); far more is depth in
                // other units (game recordings before 2026-12-04 kept BlazePose's crop pixels), so it is not read.
                bool depthSane = Math.Max(Math.Max(Math.Abs(fwdL), Math.Abs(fwdR)), Math.Max(Math.Abs(ankleL), Math.Abs(ankleR))) < 8f;
                if (stairs && tuning.StairKneeForward > 0 && AnklesUsable && !airborne && depthSane)
                {
                    float line = tuning.StairKneeForward, share = tuning.StairAnkleForwardShare;
                    Debug.KneeForward = fwdL - fwdR; towardL = fwdL; towardR = fwdR;
                    if (forwardL.Up(fwdL, fwdR, ankleL, now, line, share)) upL = true;
                    if (forwardR.Up(fwdR, fwdL, ankleR, now, line, share)) upR = true;
                }
                else
                {
                    // Without the feet (or in the air) a knee already forward is not seen rising: it must come back down
                    // before the depth counts it.
                    forwardL.Reset(stairs); forwardR.Reset(stairs);
                }
                if (upL && !kneeUpL && kneeSide != -1) { kneeSide = -1; EmitKneeStep(now); kneeBigDone = false; }
                if (upR && !kneeUpR && kneeSide != 1) { kneeSide = 1; EmitKneeStep(now); kneeBigDone = false; }
                // Big: the stepping knee comes up to hip height.
                float stepping = kneeSide < 0 ? liftL : liftR, thigh = (kneeSide < 0 ? bKneeL : bKneeR) * sizeRatio / scale;
                if (kneeSide != 0 && !kneeBigDone && now - lastKneeStep < KneeStepActiveSeconds && (kneeSide < 0 ? upL : upR) && stepping >= thigh * tuning.BigKneeHipRatio) { kneeBigDone = true; Reading.BigKnee = true; }
                kneeUpL = upL; kneeUpR = upR;
                // Easy judging on the stairs: a foot AnkleStepLift over the other, the other side from the last step, is a
                // step too (the knee shows little lift to a camera above the hips; knee analysis 2026-12-04, proposal 3).
                // It shares the knees' side, so one leg's knee and foot are one step.
                if (stairs && tuning.StairAnkleSteps && AnklesUsable && !float.IsNaN(bAnkleSkew))
                {
                    float feet = ((py[PoseJoint.RightAnkle] - py[PoseJoint.LeftAnkle]) - bAnkleSkew * sizeRatio) / scale;
                    // A foot lifted straight ahead comes toward the camera and, from above, looks lower than the standing one:
                    // while one knee is well forward, the other foot looking higher is not a step.
                    float ahead = tuning.StairKneeForward * .5f;
                    bool footL = feet > tuning.AnkleStepLift && !(ahead > 0 && towardR > ahead), footR = -feet > tuning.AnkleStepLift && !(ahead > 0 && towardL > ahead);
                    if (footL && !footUpL && kneeSide != -1) { kneeSide = -1; EmitKneeStep(now); kneeBigDone = false; }
                    if (footR && !footUpR && kneeSide != 1) { kneeSide = 1; EmitKneeStep(now); kneeBigDone = false; }
                    footUpL = footL; footUpR = footR;
                }
                else footUpL = footUpR = false;
                // Alternating small lifts are running in place. Knees moving in the air are not steps, and neither are knees
                // swapping while the hips and shoulders stay level (bent knees or raised heels standing still). On the stairs
                // a slow knee raise barely moves the body, so there the knees alone count.
                // Off the stairs, with the feet in view, a step is one foot clearly off the floor (AnkleStepLift body units
                // above the other) and then the other: knees bent in turn or heels raised leave the toes down and the ankles
                // low, while walking, jogging, shuffling and sprinting all lift the foot. Without the feet, the knees and the
                // body's bob as before.
                // Without the feet in view: the knees and the body's bob (over its own standing wobble), as before.
                float ankleDiff = feetDiff;
                int sign = 0; bool footStep = false;
                if (!float.IsNaN(ankleDiff) && Math.Abs(ankleDiff) > tuning.AnkleStepLift) { sign = Math.Sign(ankleDiff); footStep = true; }
                else if (float.IsNaN(ankleDiff) && Math.Abs(diff) > tuning.StepLift) sign = Math.Sign(diff);
                Debug.KneeDiff = float.IsNaN(ankleDiff) ? diff : ankleDiff; Debug.Bob = bobHigh - bobLow;
                // The other foot's highest lift since the last step, and whether the stepping foot came back down.
                if (!float.IsNaN(ankleDiff) && stepSign != 0 && -stepSign * ankleDiff > otherPeak) { otherPeak = -stepSign * ankleDiff; otherPeakAt = now; }
                if (float.IsNaN(ankleDiff) || Math.Abs(ankleDiff) < tuning.AnkleStepLift * .5f) footRearmed = true;
                // The same foot clearly up again while the other one rose only part of the way: a walker's weaker leg. Walking
                // in place alternates, so both steps count (the weaker one at its own peak).
                if (footStep && sign == stepSign && footRearmed && !airborne && otherPeak >= tuning.AnkleStepLift * tuning.WeakFootShare && now - footUpAt < 1.5)
                {
                    RegisterStep(otherPeakAt); RegisterStep(now); LearnBounce(); otherPeak = 0; footRearmed = false; bobValid = false; footUpAt = now;
                }
                if (sign != 0 && sign != stepSign)
                {
                    bool bounced = stairs || footStep || bobHigh - bobLow >= Math.Max(tuning.StepBob, bobNoise * tuning.BobNoiseFactor);
                    if (stepSign != 0 && !airborne && bounced) { RegisterStep(now); LearnBounce(); }
                    stepSign = sign; bobValid = false; otherPeak = 0; footRearmed = false; if (footStep) footUpAt = now;
                }
            }
            // Standing calmly: the baseline slowly follows the player (sway, a small step, another person, the camera nudged).
            // Still means no joint (hips, shoulders, knees, ankles) spanned more than StillMove body units over the last
            // 0.4 s: landmark jitter stays well under that, a step in place, a sway or a slow crouch does not. A held
            // crouch, raised arms or a side zone are moves and are not followed either.
            int count = AnklesSeen ? 8 : KneesSeen ? 6 : 4, slot = stillIndex % StillFrames;
            float[] row = stillHistory[slot];
            row[0] = HipX; row[1] = HipY; row[2] = ShoulderX; row[3] = ShoulderY;
            row[4] = py[PoseJoint.LeftKnee]; row[5] = py[PoseJoint.RightKnee]; row[6] = py[PoseJoint.LeftAnkle]; row[7] = py[PoseJoint.RightAnkle];
            stillTimes[slot] = now; stillIndex++;
            float span = 0;
            for (int j = 0; j < count; j++)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < StillFrames; i++) { if (stillTimes[i] < 0 || now - stillTimes[i] > .4) continue; lo = Math.Min(lo, stillHistory[i][j]); hi = Math.Max(hi, stillHistory[i][j]); }
                if (hi > lo) span = Math.Max(span, hi - lo);
            }
            if (span / scale > tuning.StillMove) movingAt = now;
            bool calm = Reading.Lane == 0 && !airborne && !hopping && !Reading.Crouch && crouchPendingSince < 0 && !Reading.ArmsUp
                && now - lastKneeStep >= KneeStepActiveSeconds && now - lastStep >= .8 && now - lastJump > 1 && now - movingAt >= tuning.StillSeconds;
            Debug.Following = calm;
            // How much the body's rise wobbles while standing still (landmark jitter): a bob must clear it to make a step.
            calmRise[calmIndex] = bodyRise; calmFeet[calmIndex] = float.IsNaN(feetDiff) ? 0 : Math.Abs(feetDiff); calmIndex = (calmIndex + 1) % calmRise.Length;
            if (calm && calmIndex == 0)
            {
                float lo = float.MaxValue, hi = float.MinValue; foreach (float r in calmRise) { lo = Math.Min(lo, r); hi = Math.Max(hi, r); }
                bobNoise = bobNoise <= 0 ? hi - lo : bobNoise + (hi - lo - bobNoise) * .2f;
                // The same for the feet: the largest gap between them over the last 10 still frames.
                float feet = 0; foreach (float f in calmFeet) feet = Math.Max(feet, f);
                footNoise = footNoise <= 0 ? feet : footNoise + (feet - footNoise) * .2f;
            }
            if (calm) DriftFull(aspect, now, tuning.BaselineDrift, Math.Abs(offset) < exit);
            // Standing (not necessarily still: walking toward the camera is fine), learn where the picture's fixed row is.
            // The baseline learns the same under both judgings (the normal crouch line; QA 2026-12-04).
            if (!airborne && !hopping && !Reading.Crouch && crouchPendingSince < 0 && Math.Abs(drop) < Stricter(tuning.CrouchDrop, tuning.StrictCrouchDrop) * .5f && now - lastStep >= .8 && now - lastKneeStep >= KneeStepActiveSeconds && now - lastJump > 1)
                LearnHorizon();
            Debug.Horizon = HorizonY;
        }

        // How much shorter the body got from the shoulders down to the feet than at the calibration (seen at today's size),
        // in body units. Bending the knees and the trunk both shorten it; a jump or a step toward the camera does not.
        // Without the feet in view the knees stand in; without those the shoulders' drop from where they should be.
        private float CrouchDropNow(float scale)
        {
            if (AnklesUsable && !float.IsNaN(bFoot)) return ((bFoot - bSy) * sizeRatio - (GroundY - ShoulderY)) / scale;
            if (KneesUsable && !float.IsNaN(bKneeY)) return ((bKneeY - bSy) * sizeRatio - (KneeY - ShoulderY)) / scale;
            return (ShoulderY - ExpectY(bSy)) / scale;
        }

        // The largest size change (share) between now and any frame of the last seconds.
        private float SizeChange(double now, double seconds)
        {
            float worst = 0;
            for (int i = 0; i < sizeTimes.Length; i++)
            {
                if (sizeTimes[i] <= 0 || now - sizeTimes[i] > seconds || sizeValues[i] <= 0) continue;
                worst = Math.Max(worst, Math.Abs(gateSize / sizeValues[i] - 1));
            }
            return worst;
        }

        private void StartRebase(double now) { rebaseUntil = now + tuning.RebaseSeconds; Lock(now, tuning.RebaseSeconds); refPending = true; }

        // A standing body at k times the snapshot's size shows each point y at H + (snapshot - H) * k, so H = (y - snapshot * k)
        // / (1 - k). Least squares over the shoulders, hips and feet, frames weighted by (1 - k) squared (the same size says
        // nothing), slowly forgetting; a weak prior holds the level camera's middle row until the player has moved.
        private void LearnHorizon()
        {
            if (refScale <= 0) return;
            float k = size / refScale, a = 1 - k;
            if (Math.Abs(a) < .03f) return;
            float num = a * (ShoulderY - refSy * k) + a * (HipY - refHy * k), weight = 2 * a * a;
            if (AnklesSeen && !float.IsNaN(refFoot)) { num += a * (FootY - refFoot * k); weight += a * a; }
            horizonNum = horizonNum * HorizonForget + num; horizonWeight = horizonWeight * HorizonForget + weight;
            HorizonY = Clamp((horizonNum + .5f * HorizonPrior) / (horizonWeight + HorizonPrior), -.6f, 1.6f);
        }
        private const float HorizonForget = .997f, HorizonPrior = .02f;

        // The full body's baseline follows the live body by share d, kept at the calibrated size (the live point brought back
        // to that size), so standing at another distance is not a change of pose.
        private void DriftFull(float aspect, double now, float d, bool sideways = true)
        {
            float k = sizeRatio;
            float Back(float y) => HorizonY + (y - HorizonY) / k;
            if (!sideways) { }
            else if (cart) bTilt += (Tilt / size - bTilt) * d * .5f; else bCx += (aspect * .5f + (CentreX - aspect * .5f) / k - bCx) * d * .5f;
            bSy += (Back(ShoulderY) - bSy) * d; bHy += (Back(HipY) - bHy) * d;
            if (AnklesSeen && !float.IsNaN(bAnkle)) { bAnkle += (Back(AnkleY) - bAnkle) * d; bFoot += (Back(FootY) - bFoot) * d; }
            if (KneesSeen && !float.IsNaN(bKneeY))
            {
                bKneeY += (Back(KneeY) - bKneeY) * d;
                // The knee lift line follows only a new body: a knee on its way up must never become the standing knee.
                if (now < rebaseUntil)
                {
                    bKneeL += (KneeDrop(PoseJoint.LeftKnee, PoseJoint.LeftHip) / k - bKneeL) * d; bKneeR += (KneeDrop(PoseJoint.RightKnee, PoseJoint.RightHip) / k - bKneeR) * d;
                    bFwdKneeL += (Forward(PoseJoint.LeftKnee, PoseJoint.LeftHip) / k - bFwdKneeL) * d; bFwdKneeR += (Forward(PoseJoint.RightKnee, PoseJoint.RightHip) / k - bFwdKneeR) * d;
                    bFwdAnkleL += (Forward(PoseJoint.LeftAnkle, PoseJoint.LeftHip) / k - bFwdAnkleL) * d; bFwdAnkleR += (Forward(PoseJoint.RightAnkle, PoseJoint.RightHip) / k - bFwdAnkleR) * d;
                }
            }
            if (Seen(PoseJoint.Nose) && !float.IsNaN(bNose)) bNose += (Back(py[PoseJoint.Nose]) - bNose) * d;
            // Another person (or the same one at a new spot for a long while): the size the rest is measured against follows too.
            float before = bScale;
            bScale += (size - bScale) * d * .5f;
            // Keep the picture positions at the new calibrated size.
            float r = bScale / before;
            bSy = HorizonY + (bSy - HorizonY) * r; bHy = HorizonY + (bHy - HorizonY) * r; bCx = aspect * .5f + (bCx - aspect * .5f) * r;
            if (!float.IsNaN(bAnkle)) { bAnkle = HorizonY + (bAnkle - HorizonY) * r; bFoot = HorizonY + (bFoot - HorizonY) * r; }
            if (!float.IsNaN(bKneeY)) { bKneeY = HorizonY + (bKneeY - HorizonY) * r; bKneeL *= r; bKneeR *= r; bFwdKneeL *= r; bFwdKneeR *= r; bFwdAnkleL *= r; bFwdAnkleR *= r; }
            if (!float.IsNaN(bNose)) bNose = HorizonY + (bNose - HorizonY) * r;
            sizeRatio = Clamp(size / bScale, .4f, 2.5f);
        }

        // One wrist far out to one side near shoulder height (plan 3-0). The image is mirrored like the screen, so the side is the
        // screen side where the monkey is. Upper body (owner 2026-12-02): an arm is also out by its level elbow when the wrist
        // is not (in front of a laptop the hand leaves the picture), and the reach holds UpperReachHoldSeconds first, so the
        // first arm up of a T is not a reach. Both arms out to opposite sides (the T) is no reach.
        private int reachRaw;
        private double reachSince = -1;
        private void UpdateReach()
        {
            float width = ShoulderWidth;
            if (width < 1e-4f) { Reading.Reach = reachRaw = 0; return; }
            int left = ReachSide(PoseJoint.LeftWrist, width), right = ReachSide(PoseJoint.RightWrist, width);
            if (style == PlayStyle.UpperBody)
            {
                // The reach by the elbow keeps the normal elbow line under easy judging (the easy one is for the T): an elbow
                // flung out with an arm swing was read as a reach, and the easy line caught no reach the normal one missed
                // (QA 2026-12-04). Normal judging: no change.
                float elbowOut = Stricter(tuning.UpperElbowOut, tuning.StrictUpperElbowOut);
                if (left == 0) left = ElbowSide(PoseJoint.LeftShoulder, PoseJoint.LeftElbow, PoseJoint.LeftWrist, width, tuning.ReachHeight, elbowOut);
                if (right == 0) right = ElbowSide(PoseJoint.RightShoulder, PoseJoint.RightElbow, PoseJoint.RightWrist, width, tuning.ReachHeight, elbowOut);
            }
            int raw = left != 0 && right != 0 ? (left == right ? left : 0) : left + right;
            if (style != PlayStyle.UpperBody) { Reading.Reach = raw; return; }
            // Exactly one arm: the other arm must be in view (its elbow or wrist), so a T with one hand off the picture
            // edge is no reach, and nothing while both arms are out (the T).
            if (raw != 0 && (armsOut || tSince >= 0 || !OtherArmSeen(raw))) raw = 0;
            if (raw != reachRaw || reachSince < 0) { reachRaw = raw; reachSince = lastFrameTime; }
            Reading.Reach = raw != 0 && lastFrameTime - reachSince >= tuning.UpperReachHoldSeconds ? raw : 0;
        }
        // The screen side (-1, +1) of an arm out level by its elbow (UpperElbowOut, UpperElbowUp/DownDegrees), or 0. A wrist in
        // view must not be back inside the elbow (a hand by the head) nor more than band widths off the shoulder line.
        private int ElbowSide(int shoulder, int elbow, int wrist, float width, float band) => ElbowSide(shoulder, elbow, wrist, width, band, tuning.UpperElbowOut);
        private int ElbowSide(int shoulder, int elbow, int wrist, float width, float band, float elbowOut)
        {
            if (!ActionSeen(elbow)) return 0;
            int side = Math.Sign(px[shoulder] - ShoulderX);
            if (side == 0) return 0;
            float dx = (px[elbow] - px[shoulder]) * side / width, dy = (py[shoulder] - py[elbow]) / width;
            if (dx < elbowOut || dy > dx * Tan(tuning.UpperElbowUpDegrees) || -dy > dx * Tan(tuning.UpperElbowDownDegrees)) return 0;
            if (ActionSeen(wrist) && ((px[wrist] - px[elbow]) * side / width < -.1f || Math.Abs(py[wrist] - ShoulderY) / width >= band)) return 0;
            return side;
        }
        // The arm on the other screen side from a reach: its elbow or wrist is in view.
        private bool OtherArmSeen(int side)
        {
            bool leftOther = Math.Sign(px[PoseJoint.LeftShoulder] - ShoulderX) != side;
            return leftOther ? ActionSeen(PoseJoint.LeftElbow) || ActionSeen(PoseJoint.LeftWrist) : ActionSeen(PoseJoint.RightElbow) || ActionSeen(PoseJoint.RightWrist);
        }
        private static float Tan(float degrees) => (float)Math.Tan(degrees * Math.PI / 180);
        private int ReachSide(int wrist, float width)
        {
            if (!ActionSeen(wrist)) return 0;
            float dx = px[wrist] - ShoulderX, dy = py[wrist] - ShoulderY;
            if (Math.Abs(dx) < tuning.ReachWidths * width || Math.Abs(dy) > tuning.ReachHeight * width) return 0;
            return Math.Sign(dx);
        }
        private void EmitKneeStep(double now) { Reading.KneeStep = true; lastKneeStep = now; }
        private bool jumpBigDone, kneeBigDone, laneBigDone, pullUp, pullDownBig;
        // Inner knee angle in degrees from hip-knee-ankle (the lower of both legs); 180 when the legs are not all in view.
        private float KneeAngleBoth()
        {
            if (!AnklesUsable || !KneesUsable) return 180f;
            return Math.Max(Angle(PoseJoint.LeftHip, PoseJoint.LeftKnee, PoseJoint.LeftAnkle), Angle(PoseJoint.RightHip, PoseJoint.RightKnee, PoseJoint.RightAnkle));
        }
        private float KneeAngle()
        {
            if (!AnklesSeen || !KneesSeen) return 180f;
            return Math.Min(Angle(PoseJoint.LeftHip, PoseJoint.LeftKnee, PoseJoint.LeftAnkle), Angle(PoseJoint.RightHip, PoseJoint.RightKnee, PoseJoint.RightAnkle));
        }
        private float Angle(int a, int b, int c)
        {
            float ax = px[a] - px[b], ay = py[a] - py[b], cx = px[c] - px[b], cy = py[c] - py[b];
            float la = (float)Math.Sqrt(ax * ax + ay * ay), lc = (float)Math.Sqrt(cx * cx + cy * cy);
            if (la < 1e-5f || lc < 1e-5f) return 180f;
            double cos = Math.Max(-1, Math.Min(1, (ax * cx + ay * cy) / (la * lc)));
            return (float)(Math.Acos(cos) * 180 / Math.PI);
        }
        // An arm is straight when shoulder to wrist is nearly the length of upper arm plus forearm; true when the elbow is not seen.
        private bool Straight(int shoulder, int elbow, int wrist)
            => !Seen(elbow) || Distance(shoulder, wrist) >= tuning.UpperStraightArm * (Distance(shoulder, elbow) + Distance(elbow, wrist));
        private float KneeLift(int knee, int hip, float baseline, float scale) => (baseline * sizeRatio - KneeDrop(knee, hip)) / scale;
        // Running: a step within the last 0.8 s. Standing still the jump line is JumpRise.
        // Running in place: a step in the last 0.8 s, or a running bounce within BounceHoldSeconds.
        private bool Running(double now) => now - lastStep < .8 || now - bounceAt < tuning.BounceHoldSeconds;
        private float JumpLine(double now) => (Running(now) ? Math.Max(tuning.JumpRise, bounce * tuning.JumpBounceFactor) : tuning.JumpRise) * (duckAhead ? tuning.JumpDuckFactor : 1f);
        // Each step closes one bounce: its highest hip rise feeds the running average. A step with a jump in it is not a bounce,
        // and a rise of more than three jump lines is a glitch, not running.
        private void LearnBounce()
        {
            // The bounce is the hips' travel within the step (top minus bottom), not their height over the standing baseline.
            if (stepPeakValid && !jumpedSinceStep && stepPeakRise - stepLowRise < tuning.JumpRise * 3)
                bounce += (Math.Max(0f, stepPeakRise - stepLowRise) - bounce) * tuning.BounceFollow;
            stepPeakValid = jumpedSinceStep = false;
        }

        // A wrist at least reach shoulder widths sideways from the shoulder centre (either side; the screen is mirrored).
        private bool Out(int wrist, float scale, float reach) => ActionSeen(wrist) && Math.Abs(px[wrist] - ShoulderX) / Math.Max(1e-4f, scale) >= reach;
        // One arm of the T: out level by its elbow, or (elbow not seen or not level) by the wrist far out on the shoulder band.
        private bool ArmOutT(int shoulder, int elbow, int wrist, float scale)
            => ElbowSide(shoulder, elbow, wrist, scale, tuning.UpperTBand) != 0
            || Out(wrist, scale, tuning.UpperTReach) && Math.Abs(py[wrist] - ShoulderY) / scale < tuning.UpperTBand;
        private bool armsOut;
        // The arms swing (running in place, upper body): a step, or the first swing of a run, within 0.8 s.
        private double pumpAt = -10;
        private bool Swinging(double now) => now - lastStep < .8 || now - pumpAt < .8;
        // Both arms out alike: the elbows (or the wrists, without the elbows) as far out and as high on both sides, within
        // UpperTSymmetry shoulder widths.
        private bool ArmsAlike(float scale)
        {
            bool elbows = ActionSeen(PoseJoint.LeftElbow) && ActionSeen(PoseJoint.RightElbow);
            int l = elbows ? PoseJoint.LeftElbow : PoseJoint.LeftWrist, r = elbows ? PoseJoint.RightElbow : PoseJoint.RightWrist;
            if (!ActionSeen(l) || !ActionSeen(r)) return false;
            float outL = Math.Abs(px[l] - ShoulderX) / scale, outR = Math.Abs(px[r] - ShoulderX) / scale;
            return Math.Abs(outL - outR) <= tuning.UpperTSymmetry && Math.Abs(py[l] - py[r]) / scale <= tuning.UpperTSymmetry;
        }
        // When the last crouch ended (easy judging's jump line, above).
        private double crouchEndAt = -10;
        // Both arms out since (kept through a drop up to UpperTHoldSeconds long), out of it since, and the last arms up.
        private double tSince = -1, tOffSince = -1, armsUpAt = -10;
        private void TrackUpper(float aspect, double now)
        {
            // The upper body leans the same way on foot and in the cart.
            cartChanged = false;
            // Leaning toward the camera widens the shoulders; the calibrated width keeps the lane scale steady.
            float scale = bScale;
            float offset = (CentreX - bCx) / scale;
            float drop = (ShoulderY - bSy) / scale;
            float noseDrop = Seen(PoseJoint.Nose) && !float.IsNaN(bNose) ? (py[PoseJoint.Nose] - bNose) / scale : 0f;
            bool noseDuck = noseDrop > tuning.UpperCrouchDrop * 1.3f;
            dropRatio = Math.Max(drop / tuning.UpperCrouchDrop, noseDrop / (tuning.UpperCrouchDrop * 1.3f));
            // Half way to the crouch line locks the other actions; the normal line under easy judging too, so the shoulders'
            // dip with an arm swing does not lock out the T (QA 2026-12-04).
            float lockLine = Stricter(tuning.UpperCrouchDrop, tuning.StrictUpperCrouchDrop);
            bool ducking = Reading.Crouch || crouchPendingSince >= 0 || Math.Max(drop / lockLine, noseDrop / (lockLine * 1.3f)) > .5f;
            if (ducking) Lock(now, tuning.RefractorySeconds);
            bool wristsSeen = ActionSeen(PoseJoint.LeftWrist) && ActionSeen(PoseJoint.RightWrist);
            // For the result's arm strength: the swing (wrists apart up and down) and, on the stairs, how far over the shoulders
            // the hands reach; and the forward bend.
            Debug.Drop = drop;
            Debug.ArmSize = !wristsSeen ? 0f : Math.Max(Math.Abs(py[PoseJoint.LeftWrist] - py[PoseJoint.RightWrist]) / scale,
                stairs ? Math.Max(0f, (ShoulderY - Math.Min(py[PoseJoint.LeftWrist], py[PoseJoint.RightWrist])) / scale) : 0f);
            // A sideways lean tilts the shoulder line too, and the tilt needs far less movement than shifting the shoulders
            // across. Raising a hand or a big arm pump lifts one shoulder, so the tilt is ignored then.
            bool handRising = ActionSeen(PoseJoint.LeftWrist) && py[PoseJoint.LeftWrist] < ShoulderY || ActionSeen(PoseJoint.RightWrist) && py[PoseJoint.RightWrist] < ShoulderY;
            bool bigPump = wristsSeen && Math.Abs(py[PoseJoint.LeftWrist] - py[PoseJoint.RightWrist]) / scale > tuning.ArmPumpAmplitude;
            float tilt = handRising || bigPump ? 0f : (Roll - bRoll) * tuning.UpperLaneEnter / Math.Max(.1f, tuning.UpperLeanEnterDegrees);
            float lean = Math.Abs(tilt) > Math.Abs(offset) ? tilt : offset;
            // A wrist far out to the side or an elbow out level (reaching, or a T jump) holds the lane where it is (plan 3-0, 5-1).
            bool reaching = Out(PoseJoint.LeftWrist, scale, tuning.UpperReachHold) || Out(PoseJoint.RightWrist, scale, tuning.UpperReachHold)
                || ElbowSide(PoseJoint.LeftShoulder, PoseJoint.LeftElbow, PoseJoint.LeftWrist, scale, tuning.UpperTBand) != 0
                || ElbowSide(PoseJoint.RightShoulder, PoseJoint.RightElbow, PoseJoint.RightWrist, scale, tuning.UpperTBand) != 0;
            if (!reaching) UpdateLane(lean, tuning.UpperLaneEnter, tuning.UpperLaneExit, now, Locked(now));
            // Big lean: the shoulder line tilts 20 degrees or more (or the shoulders shift half again past the lane line).
            if (Reading.Lane != 0 && !laneBigDone && now - lastLaneChange < .5 && (Math.Abs(Roll - bRoll) >= tuning.UpperBigLeanDegrees || Math.Abs(offset) >= tuning.UpperLaneEnter * 1.5f)) { laneBigDone = true; Reading.BigLane = true; }
            // Hands must rise above the calibrated head height; the live nose drops when ducking and would fake a jump.
            float head = !float.IsNaN(bNose) ? bNose : bSy - bScale;
            bool hands = wristsSeen && py[PoseJoint.LeftWrist] < head - tuning.UpperHandsAboveNose * scale && py[PoseJoint.RightWrist] < head - tuning.UpperHandsAboveNose * scale;
            // The jump is the T pose: both arms out to the sides at shoulder height (plan 5-1), by the elbows (owner 2026-12-02:
            // in front of a laptop the wrists leave the picture) or the wrists. Hands over the head are the zoo's arms-up move
            // and, on the stairs, the pull-down exercise; one arm out is the reach. Arms passing level on the way up or down
            // (arms up, a stretch, hands behind the head) are no T: both arms must stay out UpperTHoldSeconds, and not within
            // UpperTAfterArmsUpSeconds of arms up.
            if (handsUp || Reading.ArmsUp) armsUpAt = now;
            bool both = ArmOutT(PoseJoint.LeftShoulder, PoseJoint.LeftElbow, PoseJoint.LeftWrist, scale) && ArmOutT(PoseJoint.RightShoulder, PoseJoint.RightElbow, PoseJoint.RightWrist, scale)
                && now - armsUpAt >= tuning.UpperTAfterArmsUpSeconds;
            // Easy judging while the arms swing (steps going): the T also needs both arms out alike, left and right (an arm swung
            // out to the side and the other one coming back is no T; QA 2026-12-04). Normal judging: no change.
            bool stepping = Swinging(now);
            if (both && stepping && tuning.StrictUpperCrouchDrop > 0 && !ArmsAlike(scale)) both = false;
            if (both) { if (tSince < 0) tSince = now; tOffSince = -1; }
            else { if (tOffSince < 0) tOffSince = now; if (now - tOffSince > tuning.UpperTHoldSeconds) tSince = -1; }
            bool tPose = both && tSince >= 0 && now - tSince >= tuning.UpperTHoldSeconds;
            if (tPose && !armsOut && now - lastJump > .25 && !Locked(now) && !stairs) { Reading.JumpEdge = true; lastJump = now; crouchPendingSince = -1; }
            // Big jump: both arms straight out.
            if (tPose && !jumpBigDone && now - lastJump < .6 && Straight(PoseJoint.LeftShoulder, PoseJoint.LeftElbow, PoseJoint.LeftWrist) && Straight(PoseJoint.RightShoulder, PoseJoint.RightElbow, PoseJoint.RightWrist)) { jumpBigDone = true; Reading.BigJump = true; }
            if (tPose) armsOut = true;
            else if (tSince < 0) { armsOut = false; jumpBigDone = false; }
            if (hands) handsUp = true;
            else if (!wristsSeen || py[PoseJoint.LeftWrist] > ShoulderY || py[PoseJoint.RightWrist] > ShoulderY) handsUp = false;
            // Stair exercise (pull-down): hands over the head is one step, pulled down below the nose the next; below the shoulders is big.
            if (stairs && wristsSeen)
            {
                bool belowHead = py[PoseJoint.LeftWrist] > head && py[PoseJoint.RightWrist] > head;
                // Each way is also a step of the cadence: on the stairs the pull-down replaces the arm swing (QA 2026-11-25 H2).
                if (hands && !pullUp) { pullUp = true; pullDownBig = false; EmitKneeStep(now); RegisterStep(now); }
                else if (pullUp && belowHead) { pullUp = false; pullDownBig = true; EmitKneeStep(now); RegisterStep(now); }
                if (pullDownBig && py[PoseJoint.LeftWrist] > ShoulderY && py[PoseJoint.RightWrist] > ShoulderY) { pullDownBig = false; Reading.BigKnee = true; }
            }
            else pullUp = pullDownBig = false;
            // Easy judging while the arms swing: a lean under the normal line must hold UpperStepCrouchSeconds, so a dip of the
            // shoulders with a swing is no crouch (QA 2026-12-04). Over the normal line, or normal judging: no change.
            float upperConfirm = tuning.UpperCrouchConfirmSeconds;
            if (stepping && tuning.StrictUpperCrouchDrop > 0 && drop <= tuning.StrictUpperCrouchDrop && noseDrop <= tuning.StrictUpperCrouchDrop * 1.3f)
                upperConfirm = Math.Max(upperConfirm, tuning.UpperStepCrouchSeconds);
            UpdateCrouch((drop > tuning.UpperCrouchDrop || noseDuck) && !handsUp && !armsOut, drop < tuning.UpperCrouchDrop * .65f && !noseDuck, now, upperConfirm, 0f);
            // Deep lean forward: the shoulders down by a head (calibrated nose to shoulder line).
            float headSize = !float.IsNaN(bNose) ? bSy - bNose : bScale * .8f;
            Reading.CrouchDeep = Reading.Crouch && headSize > 0 && ShoulderY - bSy >= headSize;
            Reading.CrouchDepth = Depth(1f);
            // Alternating arm swings are the steps (running in place); the stair exercise is the pull-down above, so they never overlap.
            // A swing moves the whole arm: wrists flicked with the elbows still are not steps (QA 2026-11-25).
            if (wristsSeen && !handsUp && !armsOut && !reaching)
            {
                float diff = (py[PoseJoint.LeftWrist] - py[PoseJoint.RightWrist]) / scale;
                bool elbowsSeen = ActionSeen(PoseJoint.LeftElbow) && ActionSeen(PoseJoint.RightElbow);
                float elbowDiff = elbowsSeen ? (py[PoseJoint.LeftElbow] - py[PoseJoint.RightElbow]) / scale : diff;
                bool wholeArm = Math.Sign(elbowDiff) == Math.Sign(diff) && Math.Abs(elbowDiff) >= tuning.ArmSwingElbow;
                int sign = Math.Abs(diff) > tuning.ArmSwingAmplitude && wholeArm ? Math.Sign(diff) : 0;
                if (sign != 0 && sign != pumpSign)
                {
                    pumpAt = now;
                    if (pumpSign != 0) { RegisterStep(now); pumpUntil = now + .8; }
                    pumpSign = sign;
                }
            }
            if (Reading.Lane == 0 && !handsUp && !armsOut && !reaching && !Reading.Crouch && Math.Abs(lean) < tuning.UpperLaneExit * .5f) Drift();
        }

        // A crouch released within cancelSeconds of confirming ends without the refractory lock, so the jump it led into can count.
        // Crouch depth for the prison lock: .3 at the crouch line, rising to .7 at (1 + span) times the line, 1 when deep.
        private float Depth(float span)
            => !Reading.Crouch ? 0f : Reading.CrouchDeep ? 1f : .3f + .4f * Math.Max(0f, Math.Min(1f, (dropRatio - 1f) / span));
        private void UpdateCrouch(bool down, bool released, double now, float confirmSeconds, float cancelSeconds)
        {
            if (Reading.Crouch) { if (released) { Reading.Crouch = false; crouchEndAt = now; if (now - crouchSince >= cancelSeconds) Lock(now, tuning.RefractorySeconds); } return; }
            if (!down) { crouchPendingSince = -1; return; }
            if (crouchPendingSince < 0) crouchPendingSince = now;
            if (now - crouchPendingSince >= confirmSeconds) { Reading.Crouch = true; crouchPendingSince = -1; crouchSince = now; }
        }

        // Slowly follow a player who drifts while standing still, so the centre zone stays centred.
        private void Drift()
        {
            float d = tuning.BaselineDrift;
            // Only the measure in use follows the player: a long lean on foot must not move the cart's upright.
            if (style != PlayStyle.UpperBody && cart) bTilt += (Tilt / Scale() - bTilt) * d * .5f;
            else bCx += (CentreX - bCx) * d * .5f;
            if (style == PlayStyle.UpperBody) bRoll += (Roll - bRoll) * d * .5f;
            bSy += (ShoulderY - bSy) * d; bScale += (CurrentScale - bScale) * d;
            if (style != PlayStyle.UpperBody) bHy += (HipY - bHy) * d;
            if (AnklesSeen && !float.IsNaN(bAnkle)) bAnkle += (AnkleY - bAnkle) * d;
            if (Seen(PoseJoint.Nose) && !float.IsNaN(bNose)) bNose += (py[PoseJoint.Nose] - bNose) * d;
        }

        private const double StopSeconds = 1.2;
        private void RegisterStep(double now)
        {
            lastStep = now; StepCount++; stepTimes[stepIndex] = now; stepIndex = (stepIndex + 1) % stepTimes.Length;
            // A high-knee step: its knee came up near level. The run of them breaks on any lower step.
            if (stepKneePeak >= tuning.HighKneeThighShare) { highKneeSteps++; lastHighKneeStep = now; } else highKneeSteps = 0;
            stepKneePeak = 0;
        }
        // Average over the last 3 s: the step intervals inside the window, so a steady pace reads its true rate. After the
        // last step the rate falls off smoothly (the open interval up to now also counts) until the steps leave the window.
        private void UpdateCadence(double now)
        {
            int count = 0; double first = double.MaxValue, last = double.MinValue;
            foreach (double t in stepTimes)
            {
                if (t <= 0 || now - t >= Cadence.WindowSeconds || t > now) continue;
                count++; if (t < first) first = t; if (t > last) last = t;
            }
            // No step for StopSeconds: standing (slower than 50 a minute is not walking in place).
            if (count < 2 || last <= first || now - last > StopSeconds) { StepsPerMinute = 0; HighKneeRunning = false; return; }
            double rate = (count - 1) / (last - first), open = count / Math.Max(now - first, 1e-3);
            StepsPerMinute = (float)(60 * Math.Min(rate, open));
            HighKneeRunning = highKneeSteps >= 2 && now - lastHighKneeStep < tuning.HighKneeRunHoldSeconds && StepsPerMinute >= tuning.HighKneeMinCadence;
        }
        // Easy judging's value, or its normal value where one is kept (MotionTuning.Strict*; 0 none). Larger is stricter.
        private static float Stricter(float value, float strict) => strict > 0 ? Math.Max(value, strict) : value;
        private static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    }
}

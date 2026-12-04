using System;

namespace Mongscape.Domain
{
    // Z is the model's depth value as it comes out of the landmark network (relative to the hips, crop units); only the
    // pose recordings keep it, the classifier does not read it.
    public struct PoseLandmark { public float X, Y, Z, Visibility; }

    // BlazePose's 33 landmarks in the player's mirror view: X grows to the player's right, Y grows downward, both 0..1.
    public sealed class PoseFrame
    {
        public const int Count = 33;
        public readonly PoseLandmark[] Points = new PoseLandmark[Count];
        public float Aspect = 4f / 3f;
        public bool HasPose;
        public double Time;
        // Size of the tracked body region relative to the image height; used to scale the jitter filter.
        public float ObjectScale = .5f;
        public void CopyFrom(PoseFrame other)
        {
            Array.Copy(other.Points, Points, Count); Aspect = other.Aspect; HasPose = other.HasPose; Time = other.Time; ObjectScale = other.ObjectScale;
        }
    }

    public static class PoseJoint
    {
        public const int Nose = 0, LeftShoulder = 11, RightShoulder = 12, LeftElbow = 13, RightElbow = 14, LeftWrist = 15, RightWrist = 16;
        public const int LeftHip = 23, RightHip = 24, LeftKnee = 25, RightKnee = 26, LeftAnkle = 27, RightAnkle = 28;
        public static readonly int[,] Bones =
        {
            { 11, 12 }, { 11, 13 }, { 13, 15 }, { 12, 14 }, { 14, 16 }, { 11, 23 }, { 12, 24 }, { 23, 24 },
            { 23, 25 }, { 25, 27 }, { 24, 26 }, { 26, 28 }, { 0, 11 }, { 0, 12 },
        };
    }

    public enum PoseStatus { Off, Starting, NoCamera, NoModel, Searching, Calibrating, Tracking }

    public static class PoseStatusText
    {
        public static string Korean(PoseStatus status) =>
            status == PoseStatus.Off ? "카메라 꺼짐" : status == PoseStatus.Starting ? "카메라 준비 중" : status == PoseStatus.NoCamera ? "웹캠 없음"
            : status == PoseStatus.NoModel ? "포즈 모듈 없음" : status == PoseStatus.Searching ? "사람을 찾는 중" : status == PoseStatus.Calibrating ? "가만히 서 주세요 (자세 맞추는 중)" : "인식 완료";
    }

    [Serializable]
    public sealed class PoseCameraOptions
    {
        public string DeviceName = "";
        public int Width = 640, Height = 480, Fps = 30;
        public bool FullLandmarkModel = true;
        public float DetectionThreshold = .55f;
        // Upper bound on pose inferences per second; frees GPU time on integrated graphics.
        public float MaxInferenceRate = 30f;
        // Landmark passes in flight at once while tracking (1 = one at a time, 2 = overlap the GPU readback wait).
        public int PipelineDepth = 2;
        public bool ConvertToSrgb = false;
    }

    // Thresholds are in body units: torso length (shoulder centre to hip centre) for the full body,
    // shoulder width for the upper body. Both are measured in image-height units, so the camera aspect does not matter.
    [Serializable]
    public sealed class MotionTuning
    {
        public float MinVisibility = .5f, UpperMinVisibility = .3f, Smoothing = .85f;
        // One Euro filter (MediaPipe pose defaults): steady at rest, responsive when moving.
        public float FilterMinCutoff = .05f, FilterBeta = 80f, FilterDerivateCutoff = 1f;
        // Short dropouts keep the last reading; a body that vanishes while ducking counts as ducking.
        public float LostGraceSeconds = .5f, DuckHoldSeconds = 1.5f;
        // Gesture conflicts: a lane must hold briefly, actions need confident joints, and ducking or
        // re-acquiring the body blocks lane/jump for a moment so one movement is not read as several.
        public float LaneHoldSeconds = .15f, ActionVisibility = .6f, RefractorySeconds = .3f, ReacquireLockSeconds = .25f;
        public int CalibrationFrames = 20;
        // Calibration (owner 2026-12-04, faster): a frame further than CalibrationStillness (torso lengths; upper body
        // shoulder widths) from the samples so far is skipped and the measurement waits; further than CalibrationRestart,
        // or still away after CalibrationPauseSeconds (the player settled somewhere else), it starts over.
        public float CalibrationStillness = .15f, CalibrationRestart = .3f, CalibrationPauseSeconds = 1f;
        // Lanes are real zones: about a third of a stride sideways enters one, so a lean or sway stays in the centre.
        // On foot only the hips count (a side step); leaning the shoulders alone never changes lane.
        public float LaneEnter = .65f, LaneExit = .38f;
        // The lane reads where the body will be this far ahead (seconds), from its sideways speed, to hide camera and
        // inference delay. The lead is capped (body units) so jitter or a sudden stop cannot cross a zone on its own.
        public float LanePredictSeconds = .08f, LanePredictMax = .2f;
        // In the cart the feet stay put: the shoulders tilting over the hips (sideways offset / torso, about 15 degrees) lean it.
        public float CartLeanEnter = .25f, CartLeanExit = .14f;
        public float CrouchDrop = .40f, CrouchConfirmSeconds = .20f, LandingGraceSeconds = .3f;
        // A take-off this soon after a crouch confirms cancels it; a rise this fast (body units/s) is a jump attempt that earns the landing grace.
        public float CrouchJumpCancelSeconds = .35f, JumpAttemptSpeed = .8f;
        public float JumpRise = .15f;
        // A jump lifts both knees together; running in place lifts one at a time. Above this knee lift difference
        // (body units) a rise is not a jump.
        public float JumpKneeSymmetry = .12f;
        // While running, the jump line rises to this many times the player's own running bounce (hip rise per step),
        // never below JumpRise. The bounce follows the last steps (BounceFollow per step).
        public float JumpBounceFactor = 2f, BounceFollow = .2f;
        // Right before a duck row the jump line rises this many times, so a running bounce or a dip never reads as a jump there.
        public float JumpDuckFactor = 1.5f;
        // Steps per minute (both knees, last 3 s): up to RunCadence is walking, from SprintCadence sprinting.
        public float RunCadence = 100f, SprintCadence = 150f;
        // High knees in place (owner 2026-11-30): a step whose knee rose at least HighKneeThighShare of the thigh's length
        // (about 66 degrees of hip bend, the thigh near level), two such steps in a row, the last within HighKneeRunHoldSeconds,
        // at HighKneeMinCadence steps a minute or more: the pace is at least the running pace (CadencePace), like the stairs.
        // Slow lifts below the cadence floor do not count (no standing knee raises for full speed).
        public float HighKneeThighShare = .6f, HighKneeMinCadence = 60f, HighKneeRunHoldSeconds = 1.2f;
        public float HighKneeLift = .20f, StepLift = .06f;
        // The knee step line on the stairs (torsos over standing). Owner 2026-12-04: the webcam sits high to see the whole
        // body, and from above a 30 degree lift barely rises on screen, so the stairs take .15 (knee analysis: 11 of 12 lifts
        // with the camera at 1 to 1.2 m, no new steps standing, running or jumping). Off the stairs HighKneeLift stays.
        public float StairKneeLift = .15f;
        // On the stairs a knee also steps when it comes this far toward the camera (torsos over standing, BlazePose's
        // depth) while the other knee does not, and its ankle comes StairAnkleForwardShare of that way along: a knee
        // lifted straight ahead to a webcam above the hips barely rises on screen (owner 2026-12-04, expo). 0 turns it off.
        public float StairKneeForward = 1f, StairAnkleForwardShare = .6f;
        // A full body step also needs the hips and the shoulders to rise and fall this much (body units) between knee swaps;
        // knees bent in turn or raised heels while standing still are not running in place (stairs excepted).
        public float StepBob = .012f;
        public float UpperLaneEnter = .75f, UpperLaneExit = .42f, UpperCrouchDrop = .35f, UpperCrouchConfirmSeconds = .12f, UpperHandsAboveNose = .2f;
        // The upper body also leans by tilting the shoulder line (degrees from the calibrated tilt); the exit follows UpperLaneExit/Enter.
        public float UpperLeanEnterDegrees = 12f;
        // Big movements (exercise plan 6): passing stays as easy as before, these only add the in-game reward and +1 MET.
        // Full body: a crouch with the knee angle at or under DeepKneeAngle (half squat) or the hips down DeepHipDrop torsos;
        // a jump whose hips and shoulders both stay over the jump line for BigJumpAirSeconds; a knee lifted to BigKneeHipRatio
        // of the way to hip height; a side step moving hips and shoulders both BigSideStepWidths shoulder widths.
        public float DeepKneeAngle = 105f, DeepHipDrop = .35f, BigJumpAirSeconds = .2f, BigKneeHipRatio = .85f, BigSideStepWidths = 1f;
        // Upper body: arms straight above the head (elbow angle), shoulders down by a head (calibrated nose to shoulder line),
        // a lean of BigLeanDegrees. The stair exercise is a pull-down: hands over the head, then down below the nose (a step each
        // way); down below the shoulders is big.
        public float UpperStraightArm = .9f, UpperBigLeanDegrees = 20f;
        // Upper body jump = T pose (plan 5-1): both wrists out to the sides, at least UpperTReach shoulder widths from the
        // shoulder centre and within UpperTBand widths of the shoulder line. One wrist past UpperReachHold widths (reaching
        // for a monkey, or on the way into the T) holds the lane: the shoulder tilt of a reaching arm must not change lanes.
        public float UpperTReach = 1.4f, UpperTBand = .7f, UpperReachHold = 1.1f;
        // In front of a laptop the wrists of a T leave the picture (owner 2026-12-02), so an arm also counts as out by its
        // elbow: at least UpperElbowOut shoulder widths out from its own shoulder, the upper arm within UpperElbowUpDegrees
        // above or UpperElbowDownDegrees below level, and a wrist in view not back inside the elbow nor off the shoulder band.
        // The T needs both arms out together for UpperTHoldSeconds and does not count within UpperTAfterArmsUpSeconds of
        // arms up (lowering the arms out to the sides from overhead passes a T). One arm out is the reach (upper body: by the
        // wrist, or the elbow when the wrist is not seen), held UpperReachHoldSeconds, so the first arm of a T is not a reach.
        public float UpperElbowOut = .45f, UpperElbowUpDegrees = 35f, UpperElbowDownDegrees = 30f;
        public float UpperTHoldSeconds = .15f, UpperTAfterArmsUpSeconds = .6f, UpperReachHoldSeconds = .15f;
        // X pause gesture: the wrists crossed past each other by CrossOverlap shoulder widths, at most CrossBelowShoulder widths
        // below the shoulder line.
        public float CrossOverlap = .17f, CrossBelowShoulder = 1.6f;
        // Upper body steps: the wrists swing apart by ArmSwingAmplitude shoulder widths and the elbows go along by ArmSwingElbow
        // (a flick of the wrists is not a swing). Raised from .3 after QA 2026-11-25.
        public float ArmPumpAmplitude = .6f, ArmSwingAmplitude = .5f, ArmSwingElbow = .15f;
        public float LostSeconds = 2.5f, BaselineDrift = .01f;
        // Full body at another distance (docs/BODY_TRACKING.md "거리와 자동 기준"): a jump keeps the body's size, so a rise
        // while the size changed more than JumpSizeChange (share) within JumpSizeWindow seconds is walking toward or away
        // from the camera; a jump also leaves the ground fast, so the hips must cross the jump line within JumpRiseSeconds
        // of last being near the ground.
        public float JumpSizeChange = .08f, JumpSizeWindow = .3f, JumpRiseSeconds = .45f;
        // ... and at JumpTakeOffSpeed body units a second or faster at some point on the way up (a real take-off is 1.5 to 4).
        public float JumpTakeOffSpeed = 1f;
        // A jump lands within this many seconds; hips still "up" after that are not in the air.
        public float MaxAirSeconds = 1f;
        // Share of the way the body size follows each frame toward the measured one.
        public float SizeSmoothing = .15f;
        // A crouch also counts from CrouchKneeShare of CrouchDrop when the knees bend to CrouchKneeAngle degrees or less.
        public float CrouchKneeAngle = 150f, CrouchKneeShare = .7f;
        // The body coming back after a loss at a size off by more than SwapSizeChange, or jumping in size from one frame to
        // the next by more than SwapSizeJump, is most likely another person: for RebaseSeconds the baseline follows the body
        // by RebaseDrift a frame and no action is read.
        public float SwapSizeChange = .12f, SwapSizeJump = .25f, RebaseSeconds = 1f, RebaseDrift = .15f;
        // Standing still (no joint spanned more than StillMove body units over 0.4 s) for StillSeconds lets the baseline
        // follow by BaselineDrift a frame.
        public float StillMove = .12f, StillSeconds = .5f;
        // Full body with the feet in view (off the stairs): a step is a foot AnkleStepLift body units above the other, then the
        // other foot. Knees and ankles that fade keep their last good place for JointHoldSeconds; the X holds through a gap
        // of CrossHoldSeconds.
        public float AnkleStepLift = .18f, JointHoldSeconds = .6f, CrossHoldSeconds = .4f;
        // A foot over AnkleStepLift twice in a row while the other rose WeakFootShare of it in between: both are steps.
        public float WeakFootShare = .5f;
        // A jump lifts both feet together: no more than JumpAnkleSymmetry body units between them at take-off. While the
        // feet were swapping (one over twice AnkleStepLift) in the last half second, the jump line is at least RunningJumpFloor.
        public float JumpAnkleSymmetry = .3f, RunningJumpFloor = .35f;
        // A hip bounce over JumpRise that stays under the running jump line keeps the running jump line this long after it,
        // even when the steps stop counting (a foot lifting too little to count while the hips still bounce every step).
        public float BounceHoldSeconds = 1f;
        // A jump takes off from both feet: in the JumpWindupSeconds before the take-off, while the hips were still down, the feet
        // stayed within JumpWindupSymmetry body units of each other. The first steps of a run lift one foot first.
        // The limit also clears FootNoiseFactor times the feet's own jitter while standing still.
        public float JumpWindupSymmetry = .08f, JumpWindupSeconds = .3f, FootNoiseFactor = 3f;
        // A step without a clear foot lift also needs a bob over BobNoiseFactor times the bob's own wobble while standing still.
        public float BobNoiseFactor = 2f;
        // Mine rescue reach (plan 3-0): a wrist this many shoulder widths out to the side of the shoulder centre, and no more than
        // ReachHeight shoulder widths above or below the shoulder line. Both wrists out is a T (the upper-body jump), not a reach.
        public float ReachWidths = 1.2f, ReachHeight = .7f;
        // Easy judging only (docs/BODY_TRACKING.md "쉬움 판정"): on the stairs a foot lifted AnkleStepLift over the other, the
        // feet in turn, also counts as a knee step. Off in the normal values; Easy.Apply switches it on.
        public bool StairAnkleSteps;
        // Easy judging's fallback (QA 2026-12-04, owner: easy must not read moves nobody made): the normal values, kept here by
        // Easy.Apply, for the moments where the looser lines read a move that was not made. 0 (the normal judging) is no fallback.
        // Full body: a crouch takes the easy line and confirm only with a knee bent (CrouchKneeAngle) and no step going; a
        // straight-legged drop is the camera's view of walking toward or away from it, or a running dip. A jump takes the easy
        // line and take-off speed only while the body size changed no more than EasyJumpSizeChange (share) within
        // JumpSizeWindow and not within EasyJumpAfterCrouchSeconds of a crouch ending (standing up). The ground line, the
        // horizon learning and the other baselines keep the normal values, so both judgings measure from the same place.
        public float StrictCrouchDrop, StrictCrouchConfirmSeconds, StrictJumpRise, StrictJumpTakeOffSpeed;
        public float EasyJumpSizeChange = .04f, EasyJumpAfterCrouchSeconds = .5f, EasyCrouchSizeChange = .08f, EasyCrouchSteadySeconds = 1f;
        // Upper body: the reach by the elbow always takes the normal elbow line (StrictUpperElbowOut; the easy one is the T's),
        // and half the normal crouch line locks the other actions. While the arms swing (a swing or a step within 0.8 s) the T
        // also needs both arms out alike (UpperTSymmetry shoulder widths between the sides' reach and height), and a lean under
        // the normal crouch line (StrictUpperCrouchDrop) holds UpperStepCrouchSeconds before it is a crouch.
        public float StrictUpperElbowOut, StrictUpperCrouchDrop, UpperTSymmetry = .35f, UpperStepCrouchSeconds = .3f;
        // Easy judging only (set by Easy.Apply): the normal values it replaced, read while the body is too close to or too far
        // from the camera (CameraDistance) for EasyOutOfRangeSeconds in a row, and EasyFramedSeconds after (QA 2026-12-04: half out of the picture or small, the
        // easy lines read jumps, crouches, side steps and arms up nobody made). The pace lines stay easy.
        public bool EasyJudging;
        public EasyMotionValues NormalValues;
        public float EasyOutOfRangeSeconds = .3f, EasyFramedSeconds = .5f;
        // These values with the normal ones back in (no easy judging): what easy judging reads while out of range.
        public MotionTuning NormalView()
        {
            var copy = (MotionTuning)MemberwiseClone();
            if (!EasyJudging || NormalValues == null) return copy;
            // The pace lines stay (they set the runner's speed, they read no move).
            float run = RunCadence, sprint = SprintCadence;
            NormalValues.Values(copy);
            copy.RunCadence = run; copy.SprintCadence = sprint;
            copy.EasyJudging = false; copy.NormalValues = null;
            copy.StrictCrouchDrop = copy.StrictCrouchConfirmSeconds = copy.StrictJumpRise = copy.StrictJumpTakeOffSpeed = copy.StrictUpperElbowOut = copy.StrictUpperCrouchDrop = 0;
            return copy;
        }
        // The easy judging values (owner 2026-12-04), kept apart from the values above; ForJudging applies them to a copy.
        public EasyMotionValues Easy = new EasyMotionValues();
        // These values for a run's judging: the normal ones as they are, or a copy with the easy values in.
        public MotionTuning ForJudging(Judging judging)
        {
            var copy = (MotionTuning)MemberwiseClone();
            if (judging == Judging.Easy) (Easy ?? new EasyMotionValues()).Apply(copy);
            return copy;
        }
    }

    // Easy judging (owner 2026-12-04): only the reading is looser. The chaser, the stagger, the obstacles, the cues and the score
    // stay the same. The lane exits keep their share of the enter line, so the zones keep their hysteresis.
    [Serializable]
    public sealed class EasyMotionValues
    {
        // Plan table: JumpRise .10, JumpTakeOffSpeed .7, ReachWidths .9, AnkleStepLift .12. The synthetic sets read standing as
        // stepping (99.7% -> 90.9% standing), swings as reaches (7 -> 97 of 360) and 8 jumps that were not there, so these four
        // were raised until those came back near normal (owner 2026-12-04: adjust only the value that adds false reads).
        public float JumpRise = .12f, JumpTakeOffSpeed = .85f;
        public float CrouchDrop = .28f, CrouchConfirmSeconds = .12f, UpperCrouchDrop = .25f;
        public float LaneEnter = .45f, UpperLaneEnter = .55f, UpperLeanEnterDegrees = 8f, CartLeanEnter = .17f;
        // QA 2026-12-04 (easy must not read moves nobody made): the T hold back to the normal .15 (.10 read a stretch as a T 31%
        // and hands behind the head 17% of the time) and the reach line back to the normal 1.2 (1.15 read arm swings and
        // pull-downs as reaches); neither caught a T or a reach the normal values missed.
        public float UpperElbowOut = .30f, UpperTHoldSeconds = .15f;
        public float ReachWidths = 1.2f, UpperHandsAboveNose = .1f;
        public float AnkleStepLift = .16f, StepLift = .045f;
        public float RunCadence = 85f, SprintCadence = 130f;
        // The stair knee line only (StairKneeLift .15 normal); HighKneeLift off the stairs stays .20.
        public float StairKneeLift = .12f;
        public bool StairAnkleSteps = true;
        // Easy judging on t: the normal values kept (NormalValues, Strict*), then these values in.
        public void Apply(MotionTuning t)
        {
            t.NormalValues = Of(t); t.EasyJudging = true;
            t.StrictCrouchDrop = t.CrouchDrop; t.StrictCrouchConfirmSeconds = t.CrouchConfirmSeconds;
            t.StrictJumpRise = t.JumpRise; t.StrictJumpTakeOffSpeed = t.JumpTakeOffSpeed;
            t.StrictUpperElbowOut = t.UpperElbowOut; t.StrictUpperCrouchDrop = t.UpperCrouchDrop;
            Values(t);
        }
        // The values of t that easy judging changes.
        public static EasyMotionValues Of(MotionTuning t) => new EasyMotionValues
        {
            JumpRise = t.JumpRise, JumpTakeOffSpeed = t.JumpTakeOffSpeed, CrouchDrop = t.CrouchDrop, CrouchConfirmSeconds = t.CrouchConfirmSeconds,
            UpperCrouchDrop = t.UpperCrouchDrop, LaneEnter = t.LaneEnter, UpperLaneEnter = t.UpperLaneEnter, UpperLeanEnterDegrees = t.UpperLeanEnterDegrees,
            CartLeanEnter = t.CartLeanEnter, UpperElbowOut = t.UpperElbowOut, UpperTHoldSeconds = t.UpperTHoldSeconds, ReachWidths = t.ReachWidths,
            UpperHandsAboveNose = t.UpperHandsAboveNose, AnkleStepLift = t.AnkleStepLift, StepLift = t.StepLift, RunCadence = t.RunCadence,
            SprintCadence = t.SprintCadence, StairKneeLift = t.StairKneeLift, StairAnkleSteps = t.StairAnkleSteps,
        };
        // These values into t (the lane exits keep their share of the enter line).
        public void Values(MotionTuning t)
        {
            t.LaneExit *= LaneEnter / Math.Max(.01f, t.LaneEnter); t.LaneEnter = LaneEnter;
            t.UpperLaneExit *= UpperLaneEnter / Math.Max(.01f, t.UpperLaneEnter); t.UpperLaneEnter = UpperLaneEnter;
            t.CartLeanExit *= CartLeanEnter / Math.Max(.01f, t.CartLeanEnter); t.CartLeanEnter = CartLeanEnter;
            t.UpperLeanEnterDegrees = UpperLeanEnterDegrees;
            t.JumpRise = JumpRise; t.JumpTakeOffSpeed = JumpTakeOffSpeed;
            t.CrouchDrop = CrouchDrop; t.CrouchConfirmSeconds = CrouchConfirmSeconds; t.UpperCrouchDrop = UpperCrouchDrop;
            t.UpperElbowOut = UpperElbowOut; t.UpperTHoldSeconds = UpperTHoldSeconds;
            t.ReachWidths = ReachWidths; t.UpperHandsAboveNose = UpperHandsAboveNose;
            t.AnkleStepLift = AnkleStepLift; t.StepLift = StepLift;
            t.RunCadence = RunCadence; t.SprintCadence = SprintCadence;
            t.StairKneeLift = StairKneeLift; t.StairAnkleSteps = StairAnkleSteps;
        }
    }

    public enum CadenceStage { Standing, Walk, Run, Sprint }
    public static class Cadence
    {
        public const double WindowSeconds = 3;
        public static CadenceStage Stage(float stepsPerMinute, MotionTuning tuning)
        {
            tuning ??= new MotionTuning();
            if (stepsPerMinute <= 0) return CadenceStage.Standing;
            return stepsPerMinute >= tuning.SprintCadence ? CadenceStage.Sprint : stepsPerMinute > tuning.RunCadence ? CadenceStage.Run : CadenceStage.Walk;
        }
        public static string Korean(CadenceStage stage) => stage == CadenceStage.Walk ? "걷기" : stage == CadenceStage.Run ? "달리기" : stage == CadenceStage.Sprint ? "전력" : "서 있음";
    }

    // The full-body values behind the last reading, for the development build's F8 display (body units are torso lengths).
    public sealed class MotionDebug
    {
        // Body size against the calibration (1 = same distance), the lower knee angle in degrees (180 straight), the shortening
        // from shoulders to feet (crouch), the hip rise over the baseline and the jump line in use, the rise speed (body units
        // a second), the largest size change over the jump's size window.
        public float Size = 1f, KneeAngle = 180f, Drop, HipRise, JumpLine, RiseSpeed, SizeChange, TakeOffSpeed;
        // The learnt horizon row (picture height share; 0.5 for a level camera).
        public float Horizon = .5f;
        // Running in place: the knee lift difference (left minus right) and the body's bob since the last knee swap.
        public float KneeDiff, Bob;
        // On the stairs: the left knee's way toward the camera over standing minus the right one's (torsos, depth).
        public float KneeForward;
        // Full body: the knees or the ankles seen in the picture (MotionClassifier.LegsInView); without them no step, jump or crouch.
        public bool LegsInView = true;
        // The higher knee's lift as a share of its thigh (full body), and the arms' travel in torso units (upper body).
        public float KneeLift, ArmSize;
        // The baseline is following the player (standing calmly), or being re-taken after another body came in.
        public bool Following, Rebasing;
    }

    public sealed class MotionReading
    {
        public int Lane;
        public bool JumpEdge, KneeStep, Crouch, Active;
        // Big movements: one-frame edges for jump, knee step and lane change; CrouchDeep holds while the crouch is deep.
        public bool BigJump, BigKnee, BigLane, CrouchDeep;
        // Arms-up (zoo squeeze note, plan 5-1): both wrists over the head. ArmsUp holds, ArmsUpEdge is the frame it starts.
        public bool ArmsUp, ArmsUpEdge;
        // Both forearms crossed in front of the chest (the X pause gesture, plan 6-7a); holds while crossed.
        public bool ArmsCrossed;
        // How deep the held crouch is (prison hiding, plan 2-3a): 0 standing, about .3 just under the line, up to .7 lower,
        // 1 at a half squat (CrouchDeep).
        public float CrouchDepth;
        // One arm out to the side, held: -1 toward the screen's left, 1 toward its right, 0 none (the mine rescue).
        public int Reach;
        public void Clear() { Lane = 0; JumpEdge = KneeStep = Crouch = Active = BigJump = BigKnee = BigLane = CrouchDeep = ArmsCrossed = ArmsUp = ArmsUpEdge = false; CrouchDepth = 0f; Reach = 0; }
    }
}

using System;
using Mongscape.Core;

namespace Mongscape.Domain
{
    public enum GameFlowState { Boot, TitleIdle, IntroTimeline, FirstPersonTakeover, Running, Caught, Result, Retry, LoadingIntro }
    // ReachLeft/ReachRight: one arm out to that side of the screen (the mine rescue, plan 3-0), sent again while held.
    public enum MotionCommand { Center, Left, Right, Jump, Crouch, KneeStep, ReachLeft, ReachRight, ArmsUp }
    public enum ObstacleKind { Crate, Pipe, Barrier, Cart, Laser }
    // Chased: the section's chaser closed the distance to 0 (ChaseDistance). Collision is the operator's or a test's capture.
    public enum CaptureReason { Collision, BrokenRail, Chased }
    // What slowed the runner: a floor hazard slows, a banana or a solid hit (Collision) staggers, KneeMiss is a late knee beat.
    public enum SlipSource { Floor, Banana, KneeMiss, Collision }

    public sealed class GameFlowController
    {
        public GameFlowState State { get; private set; } = GameFlowState.Boot;
        public event Action<GameFlowState> Changed;
        public bool Transition(GameFlowState next)
        {
            bool valid = (State == GameFlowState.Boot && next == GameFlowState.TitleIdle)
                || (State == GameFlowState.TitleIdle && next == GameFlowState.IntroTimeline)
                || (State == GameFlowState.TitleIdle && next == GameFlowState.LoadingIntro)
                || (State == GameFlowState.LoadingIntro && next == GameFlowState.Running)
                || (State == GameFlowState.IntroTimeline && next == GameFlowState.FirstPersonTakeover)
                || (State == GameFlowState.FirstPersonTakeover && next == GameFlowState.Running)
                || (State == GameFlowState.Running && next == GameFlowState.Caught)
                || (State == GameFlowState.Caught && next == GameFlowState.Result)
                || (State == GameFlowState.Result && next == GameFlowState.Retry)
                // Leaving a run from the pause menu abandons it without a result.
                || (State == GameFlowState.Running && next == GameFlowState.Retry)
                || (State == GameFlowState.Retry && next == GameFlowState.TitleIdle);
            if (!valid) return false;
            State = next;
            Changed?.Invoke(State);
            return true;
        }
    }

    [Serializable]
    public sealed class RunConfig
    {
        public float LaneSpacing = 2.2f, LaneSeconds = .20f, BaseSpeed = 9f, MaxSpeed = 17f;
        public float JumpHeight = 1.8f, Gravity = 24f, CrouchSeconds = .8f;
        // A knee step keeps the runner climbing for this long; the next alternating step has to land inside it.
        public float KneeStepGap = 1f;
        // The same gap under easy judging (owner 2026-12-04); the prison's stair scale applies to it too.
        public float EasyKneeStepGap = 1.3f;
        public float LightHit = .18f, HeavyHit = .35f, Recovery = .018f, StumbleSeconds = .8f;
        public int CleanBonus = 25; // Unused since score v2; kept for saved settings.
        public float SlipSeconds = 2.4f, SlipSpeedMultiplier = .5f, CartSpeed = 9f;
        public float BananaCatchSeconds=1.2f;
        // Big movements (exercise plan 6): a jump goes this much higher, a deep slide lasts this much longer, a high knee step
        // on the stairs takes the police back this far (pressure units), a wide side step crosses in this share of the time.
        public float BigJumpHeight = 1.35f, DeepSlideFactor = 1.5f, BigKneeRelief = .08f, BigLaneTime = .5f;
        // Unused since warnings last until the map is left (plan 6-8); kept for saved settings.
        public float StrikeClearSeconds=8f;
        // After a warning (or a guard that took one) the runner is falling: for this long no new warning lands, so one hit
        // touching two pieces of a row, or a banana right behind it, is one warning.
        public float WarningGraceSeconds=1f;
        public float SpeedRampDistance = 120f;
        // Jump/slide pressed shortly before landing runs on landing. Zero keeps the strict legacy rule.
        public float InputBufferSeconds = 0f;
        // Speed curve (extended routes only): on foot and in the cart the speed follows the difficulty curve from the start
        // to the max value and changes smoothly at SpeedChangeRate; off, BaseSpeed/CartSpeed plus SpeedRampDistance apply.
        public bool SpeedCurve = false;
        public float RunSpeedStart = 6f, RunSpeedMax = 9.5f, CartSpeedStart = 5f, CartSpeedMax = 7f, SpeedChangeRate = 2.5f;
        public bool RandomizeLayout = false;
        public bool ExtendedRoutes = true;
        // Difficulty curve: nothing rises before the grace distance, everything reaches its max at the full distance.
        public float DifficultyGraceDistance = 150f, DifficultyFullDistance = 2000f;
        public float ObstacleChanceStart = .25f, ObstacleChanceMax = .9f;
        // Kept equal: a failed blocker roll gives the chunk full-width rows or an animal instead, so lowering it adds hazards.
        public float BlockerChanceStart = .72f, BlockerChanceMax = .72f;
        public float DoubleBlockerStart = .3f, DoubleBlockerMax = .85f;
        public float BananaChanceStart = .3f, BananaChanceMax = .82f;
    }

    // Per-chunk hazard odds: single-lane rows, a lane-blocker chunk, a blocker on both open lanes, a banana per lane.
    public readonly struct HazardOdds
    {
        public readonly float Row, Blocker, DoubleBlocker, Banana;
        public HazardOdds(float row, float blocker, float doubleBlocker, float banana) { Row = row; Blocker = blocker; DoubleBlocker = doubleBlocker; Banana = banana; }
    }

    public sealed class ScoreSystem
    {
        public float Distance { get; private set; }
        // Distance plus exercise (RunScore); rescued monkeys and clean passes do not score (plan 3-2).
        public int Score => RunScore.From(Distance, workout);
        // Obstacles and rail gaps cleared; kept for the record only.
        public int CleanPasses { get; private set; }
        private readonly WorkoutEstimate workout;
        public ScoreSystem(WorkoutEstimate runWorkout = null) { workout = runWorkout; }
        public void Advance(float metres) { Distance += Math.Max(0f, metres); }
        public void CleanPass() { CleanPasses++; }
        public void Reset() { Distance = 0f; CleanPasses = 0; }
    }

    public sealed class DifficultyDirector
    {
        public float Speed(float distance, RunConfig config, bool riding = false)
            => Math.Min(config.MaxSpeed, (riding ? config.CartSpeed : config.BaseSpeed)
                + Math.Max(0f, distance) / Math.Max(1f, config.SpeedRampDistance));
        // 0 until the grace distance, then a smoothstep that reaches 1 at the full distance.
        public float Progress(float distance, RunConfig config)
        {
            if (distance >= config.DifficultyFullDistance) return 1f;
            if (distance <= config.DifficultyGraceDistance) return 0f;
            float t = (distance - config.DifficultyGraceDistance) / (config.DifficultyFullDistance - config.DifficultyGraceDistance);
            return t * t * (3f - 2f * t);
        }
        public float Ramp(float start, float max, float distance, RunConfig config) => start + (max - start) * Progress(distance, config);
        public HazardOdds Odds(float distance, RunConfig config) => new HazardOdds(
            Ramp(config.ObstacleChanceStart, config.ObstacleChanceMax, distance, config),
            Ramp(config.BlockerChanceStart, config.BlockerChanceMax, distance, config),
            Ramp(config.DoubleBlockerStart, config.DoubleBlockerMax, distance, config),
            Ramp(config.BananaChanceStart, config.BananaChanceMax, distance, config));
    }

    public static class SafePatternValidator
    {
        // A complete row always reserves an empty lane. Rows are separated by 12m.
        public static bool IsSafe(int occupiedLaneMask) => (occupiedLaneMask & 7) != 7;
        public static bool Avoided(ObstacleKind kind, float height, bool crouch)
        {
            switch (kind)
            {
                case ObstacleKind.Crate: return height > .9f;
                case ObstacleKind.Pipe: return crouch;
                case ObstacleKind.Cart: return height > .9f;
                default: return false;
            }
        }
        public static bool IsActionRowSafe(int mask,ObstacleKind kind)=>IsSafe(mask)||kind==ObstacleKind.Crate||kind==ObstacleKind.Pipe;
    }

    public sealed class RunnerController
    {
        private readonly RunConfig config;
        private float laneFrom, laneTime, verticalSpeed, crouchLeft, stumbleLeft, slowLeft, jumpBuffer, crouchBuffer;
        // The runner has no clock of its own: it counts the time it was ticked.
        private float clock, lastKneeStep = NoKneeStep;
        private const float NoKneeStep = -100f;
        public int Lane { get; private set; }
        public float X { get; private set; }
        public float Y { get; private set; }
        public float Z { get; private set; }
        public bool Crouching => crouchLeft > 0f;
        // The slide was lengthened by a deep crouch (the far half of the under-bar coin line needs it).
        public bool DeepSliding => Crouching && deepSlide;
        private bool deepSlide;
        public float SinceKneeStep => clock - lastKneeStep;
        // Counts every accepted KneeStep (feedback such as footsteps and camera bob listens for changes).
        public int KneeSteps { get; private set; }
        public bool KneeStepping => SinceKneeStep < config.KneeStepGap;
        public bool Stumbling => stumbleLeft > 0f;
        public bool Riding => RouteSurface.IsCart(Z);
        public float CartLean=>Riding&&!(RouteSurface.ActivePlan?.RailChoiceLocked(Z)??false)?X/config.LaneSpacing:0;
        public float WorldLaneOffset=>Riding?(RouteSurface.ActivePlan?.CartLaneOffset(Z,X,CartLean*.16f)??CartLean*.16f):X;
        // A lean into a side rail held CartFork.HoldSeconds inside the open fork window: the choice locks now (RunSession).
        public bool ForkLeanHeld => Lane != 0 && laneTime >= CartFork.HoldSeconds && Riding && (RouteSurface.ActivePlan?.ChoiceOpen(Z) ?? false);
        public bool Slowing => slowLeft > 0;
        public float SlowRemaining => slowLeft;
        // Staggering (an obstacle, a banana) almost stops the runner; a floor slip slows it.
        public float SpeedMultiplier => stumbleLeft>0?ChaseTuning.StaggerPace:SlipMultiplier;
        public float SlipMultiplier => slowLeft>0?config.SlipSpeedMultiplier:1;
        public float StumbleRemaining => stumbleLeft;
        public RunnerController(RunConfig tuning) { config = tuning; Reset(); }
        // Every jump and arms-up command seen (the zoo judges them against its notes, even in the air).
        public int JumpCommands { get; private set; }
        public int ArmsUpCommands { get; private set; }
        // Easy judging (EasyWindow): the runner's clock, when the last jump took off and when the last crouch started and
        // ended (NoKneeStep: never). A crouch held on is one crouch.
        public float Clock => clock;
        public float JumpedAt { get; private set; } = NoKneeStep;
        public float CrouchStartedAt { get; private set; } = NoKneeStep;
        public float CrouchEndedAt { get; private set; } = NoKneeStep;
        private void BeginCrouch() { if (!Crouching) CrouchStartedAt = clock; crouchLeft = config.CrouchSeconds; }
        // Easy judging: a jump obstacle (crate, cart) or a crouch obstacle (pipe) reached at passedAt is cleared by a jump or a
        // crouch within the widened window, also one that comes up to EasyWindow.Late after it.
        public bool EasyClears(ObstacleKind kind, float passedAt)
        {
            if (kind == ObstacleKind.Crate || kind == ObstacleKind.Cart) return EasyWindow.JumpClears(config, passedAt - JumpedAt);
            if (kind != ObstacleKind.Pipe || CrouchStartedAt <= NoKneeStep) return false;
            float extra = EasyWindow.Extra(config.CrouchSeconds), end = Crouching ? float.MaxValue : CrouchEndedAt;
            return passedAt >= CrouchStartedAt - extra && (end >= float.MaxValue || passedAt <= end + extra);
        }
        // The zoo chunks have one lane (plan 1-1): lane commands are ignored there. The lock follows the chunk the runner is on,
        // not the zoo section, so it lifts on the three-lane return chunk that closes the zoo branch.
        public bool OneLane => RouteSurface.ActivePlan != null && RouteSurface.ActivePlan.Extended && !Riding
            && RouteSurface.IsZoo(RouteSurface.TypeAt(RouteSurface.SequenceAt(Z)));
        public void CenterLane() { if (Lane != 0) { laneFrom = X; laneTime = 0f; Lane = 0; } }
        public void Command(MotionCommand command)
        {
            if(RouteSurface.ActivePlan?.RailChoiceLocked(Z)??false)return;
            if (command == MotionCommand.Jump) JumpCommands++;
            if (command == MotionCommand.ArmsUp) { ArmsUpCommands++; return; }
            if ((command == MotionCommand.Left || command == MotionCommand.Right) && OneLane) return;
            int next = Lane;
            if (command == MotionCommand.Left) next = LaneRules.Move(Lane, -1);
            if (command == MotionCommand.Right) next = LaneRules.Move(Lane, 1);
            if(Riding && !(RouteSurface.ActivePlan?.ForkWindow(Z)??false))
            {
                if(command==MotionCommand.Left)next=-1;
                if(command==MotionCommand.Right)next=1;
                if(command==MotionCommand.Center)next=0;
            }
            else if(Riding&&command==MotionCommand.Center)next=0;
            next = SkipBlockedRail(next, command == MotionCommand.Center);
            if (next != Lane) { laneFrom = X; laneTime = 0f; Lane = next; }
            if (command == MotionCommand.Jump && !Riding)
            {
                if (Y <= .001f) StartJump();
                else jumpBuffer = config.InputBufferSeconds;
            }
            if (command == MotionCommand.Crouch)
            {
                if (Y <= .001f && verticalSpeed <= 0f) BeginCrouch();
                else crouchBuffer = config.InputBufferSeconds;
            }
            if (command == MotionCommand.KneeStep && !Riding) { lastKneeStep = clock; KneeSteps++; }
        }
        // Leans toward the closed rail of the fork (plan 3-2): the cart does not go; the view jolts and plays the blocked sound.
        public int BlockedLeans { get; private set; }
        // At the fork the previous lap's rail is closed: a lean into it stays put, a lean across a closed middle rail goes on
        // to the far one.
        private int SkipBlockedRail(int next, bool centre)
        {
            var plan = RouteSurface.ActivePlan;
            if (next == Lane || !Riding || plan == null || !plan.ForkWindow(Z)) return next;
            int sequence = RouteSurface.SequenceAt(Z);
            if (!plan.IsBlocked(sequence, next)) return next;
            int beyond = LaneRules.Move(next, Math.Sign(next - Lane));
            if (!centre && beyond != next && !plan.IsBlocked(sequence, beyond)) return beyond;
            BlockedLeans++;
            return Lane;
        }
        public void Stumble() { stumbleLeft = ChaseTuning.StaggerSeconds; }
        // A big jump while still rising: the arc reaches BigJumpHeight times the normal height.
        public bool BoostJump()
        {
            if (Riding || Y <= .001f || verticalSpeed <= 0f) return false;
            float apex = config.JumpHeight * config.BigJumpHeight;
            if (Y >= apex) return false;
            verticalSpeed = Math.Max(verticalSpeed, (float)Math.Sqrt(2f * config.Gravity * (apex - Y))); return true;
        }
        // A deep crouch keeps the slide going longer.
        public bool DeepSlide() { if (!Crouching) return false; crouchLeft = Math.Max(crouchLeft, config.CrouchSeconds * config.DeepSlideFactor); deepSlide = true; return true; }
        // A wide side step finishes the lane change sooner.
        public void HurryLane() { laneTime = Math.Max(laneTime, config.LaneSeconds * (1 - config.BigLaneTime)); }
        public float JumpApex => config.JumpHeight;
        public void Slip() { slowLeft = config.SlipSeconds; }
        public void SetStartZ(float z) { Z = z; }
        public void Tick(float dt, float speed)
        {
            if (dt <= 0f) return;
            if(RouteSurface.ActivePlan?.RailChoiceLocked(Z)??false)
            {
                Lane=RouteSurface.ActivePlan.ChoiceAt(RouteSurface.SequenceAt(Z));laneFrom=X=Lane*config.LaneSpacing;laneTime=1;
            }
            laneTime += dt;
            float t = Math.Min(1f, laneTime / Math.Max(.01f, config.LaneSeconds));
            t = t * t * (3f - 2f * t);
            X = laneFrom + (Lane * config.LaneSpacing - laneFrom) * t;
            // Analytic gravity keeps the arc stable even at low frame rates.
            Y = Math.Max(0f, Y + verticalSpeed * dt - config.Gravity * dt * dt * .5f);
            verticalSpeed = Y <= 0f ? Math.Max(0f, verticalSpeed - config.Gravity * dt) : verticalSpeed - config.Gravity * dt;
            if(Riding){Y=0;verticalSpeed=0;lastKneeStep=NoKneeStep;jumpBuffer=0;}
            if (Y <= .001f && verticalSpeed <= 0f)
            {
                if (jumpBuffer > 0f) { jumpBuffer = 0f; crouchBuffer = 0f; StartJump(); }
                else if (crouchBuffer > 0f) { crouchBuffer = 0f; BeginCrouch(); }
            }
            jumpBuffer = Math.Max(0f, jumpBuffer - dt);
            crouchBuffer = Math.Max(0f, crouchBuffer - dt);
            bool wasRiding=Riding;
            Z += speed * SpeedMultiplier * dt;
            if(wasRiding!=Riding){laneFrom=X;Lane=0;laneTime=0;}
            if(wasRiding&&!Riding&&(RouteSurface.ActivePlan?.Extended??false)){X=laneFrom=0;laneTime=1;}
            bool wasCrouching = Crouching;
            crouchLeft = Math.Max(0f, crouchLeft - dt);
            if (crouchLeft <= 0f) deepSlide = false;
            clock += dt;
            if (wasCrouching && !Crouching) CrouchEndedAt = clock;
            stumbleLeft = Math.Max(0f, stumbleLeft - dt);
            slowLeft = Math.Max(0f, slowLeft - dt);
        }
        private void StartJump()
        {
            if (Crouching) CrouchEndedAt = clock;
            JumpedAt = clock; crouchLeft = 0f; deepSlide = false;
            verticalSpeed = (float)Math.Sqrt(2f * config.Gravity * config.JumpHeight);
        }
        public void Reset() { deepSlide = false; Lane = 0; X = Y = 0f; Z = 2f; laneFrom = verticalSpeed = crouchLeft = stumbleLeft = slowLeft = jumpBuffer = crouchBuffer = 0f; laneTime = 1f; clock = 0f; lastKneeStep = NoKneeStep; KneeSteps = 0; BlockedLeans = 0; JumpedAt = CrouchStartedAt = CrouchEndedAt = NoKneeStep; }
    }

    public sealed class RunSession
    {
        public readonly GameFlowController Flow = new GameFlowController();
        // The one distance to the section's chaser (owner 2026-11-30): it opens and closes with the running pace against the
        // chaser's, a stagger or a late knee beat lets the chaser come, 0 is the capture. No warnings. Numbers: ChaseTuning.
        public readonly ChaseDistance Pursuit = new ChaseDistance();
        // Score reads Workout for the exercise part, so it is built in the constructor.
        public readonly ScoreSystem Score;
        public readonly DifficultyDirector Difficulty = new DifficultyDirector();
        public readonly RunnerController Runner;
        public readonly StairJudge Stair;
        // What the run records for the result's body axes (BodyScore).
        public readonly BodyLog Body = new BodyLog();
        // For the HUD: inside a stair chunk's judged span, how far along it is, and how close the next step is to being late.
        public bool InStair => Stair.InStair;
        public float StairProgress => Stair.StairProgress;
        public float KneeUrgency => Stair.KneeUrgency;
        public readonly RunConfig Config;
        public readonly WorkoutEstimate Workout=new WorkoutEstimate();
        public readonly PowerUpState Items=new PowerUpState();
        public bool Paused {get; set;}
        // Tutorial runs never end in a capture: a mistake is only counted and the tutorial restarts the step.
        public bool IsTutorial { get => tutorial; set { tutorial = value; TutorialMisses = 0; } }
        public int TutorialMisses {get;private set;}
        // The tutorial holds the runner (0) for its calibration step and a retry, and eases it (.5) at the finish; 1 = normal speed.
        public float SpeedScale {get;set;}=1f;
        private bool tutorial;
        // Demo invincibility (development builds only, toggled by the operator): no capture ends the run.
        // It survives Reset so it stays on across runs until switched off. Tutorial lessons still count mistakes.
        public bool Invincible {get;set;}
        // The tutorial's chase lesson: a banana staggers the runner for real (the bar shows the chaser coming) instead of
        // being a counted miss.
        public bool TutorialChaseLesson {get;set;}
        // Who caught the runner (valid in Caught and Result).
        public ChaserKind CaughtBy {get;private set;}
        // What caused the latest slowdown (sound feedback tells a banana from a floor slip).
        public SlipSource LastSlipSource {get;private set;}
        // The shield pushed the chaser back (sound and aura hooks).
        public int ShieldSaves {get;private set;}
        // Staggers this run (an obstacle, a missed fence or set of bars, a banana).
        public int Staggers {get;private set;}
        // The chaser lunged closer (the prison searchlight alarm).
        public int Lunges {get;private set;}
        private bool Curve => Config.SpeedCurve && Config.ExtendedRoutes;
        // Which map the runner is in (plan 3-3): the mine follows the distance curve, the zoo and the prison set their own speed.
        public readonly SectionTracker Sections = new SectionTracker();
        public SectionDef Section => Sections.Def;
        public ChaserDef Chaser => Sections.Chaser;
        // Base speed of a map that does not follow the distance curve: the zoo sets its base speed, the prison its set.
        // Unset falls back to BaseSpeed. Cleared at every section boundary.
        public float? SectionSpeed { get; set; }
        private bool Smoothed => Curve || !Section.UsesDistanceCurve;
        public float TargetSpeed => !Section.UsesDistanceCurve ? FixedSpeed : Curve ? CurveSpeed(Score.Distance, Runner.Riding) : Difficulty.Speed(Score.Distance, Config, Runner.Riding);
        private float FixedSpeed => Math.Max(0f, SectionSpeed ?? Config.BaseSpeed);
        // Hazard odds for a chunk starting at route position z: the distance curve in the mine, the starting odds elsewhere
        // (the zoo and the prison place their own rows; whatever random rows remain must not get harder with distance).
        public HazardOdds OddsAt(float z)
        {
            var def = SectionSpan.At(RouteSurface.ActivePlan, RouteSurface.SequenceAt(z)).Def;
            return Difficulty.Odds(def.UsesDistanceCurve ? z : 0f, Config);
        }
        public float CurrentSpeed => Flow.State == GameFlowState.Running && !Paused ? MoveSpeed * Runner.SpeedMultiplier * SpeedScale * StairFactor : 0f;
        // Every map on foot (the zoo too, owner 2026-11-27): the map's base speed times the cadence pace (CadencePace: 0.7
        // walking to 1.3 sprinting), at most MaxFootSpeed; the cart keeps its own speed.
        private float MoveSpeed => Runner.Riding ? (Smoothed ? smoothSpeed : TargetSpeed) * ForkRush : Math.Min(MaxFootSpeed, (Smoothed ? smoothSpeed : TargetSpeed) * CadenceScale);
        // A rail chosen early: the cart rushes to the split (CartFork.Rush); 1 everywhere else.
        public float ForkRush => Runner.Riding ? RouteSurface.ActivePlan?.ForkRush(Runner.Z) ?? 1f : 1f;
        // The top on-foot speed (m/s): the mine curve tops out at 17, so a sprint at the end never runs away.
        public const float MaxFootSpeed = 18f;
        // Set each frame from CadencePace (the running pace, F and J for the keyboard; 1 for a style without steps).
        public float CadenceScale { get; set; } = 1f;
        // Fed each frame with the cadence: steps a minute, and whether they were really measured (the camera sees the player,
        // or the F and J keys). The first ChaseTuning.BaselineSeconds of it set the chaser's speed.
        public float StepsPerMinute { get; set; }
        public bool CadenceMeasured { get; set; }
        public MotionTuning Motion { get; set; } = new MotionTuning();
        // The run's judging (owner 2026-12-04): easy reads the body more loosely (the pose input's own values), gives the
        // stair beat EasyKneeStepGap and widens the obstacle windows (EasyWindow). Motion above stays the normal values, so
        // the chaser is the same; the layout, the cues and the score do not look at it.
        public Judging Judging { get => judging; set { judging = value; Stair.Easy = value == Judging.Easy; } }
        private Judging judging;
        public bool Easy => judging == Judging.Easy;
        // Set by a map that holds its chaser back for a moment (the zoo's entry cut and shout).
        public bool ChaseHeld { get; set; }
        // A section's boost on the chaser's pace (the zoo's iron gate sprint); 1 = none. Cleared at every section boundary.
        public float ChaserBoost { get; set; } = 1f;
        // On a stair chunk with the knee beat late: the runner hardly climbs.
        public bool StairStalled => Stair.InStair && Stair.KneeUrgency >= 1f && !Runner.Riding;
        private float StairFactor => StairStalled ? ChaseTuning.StairStallPace : 1f;
        // The runner's pace against the chaser's (1 = the section's base speed): the cadence, a stagger, a slip, a stall.
        public float RunnerPace => CadenceScale * Runner.SpeedMultiplier * SpeedScale * StairFactor;
        public float ChaserPace => Stair.InStair ? Math.Min(ChaseTuning.StairChaserPace, BaseChaserPace) : BaseChaserPace * ChaserBoost;
        private float BaseChaserPace => Pursuit.ChaserPace(Score.Distance, Motion);
        // The chase moves now: running on foot, not paused, off the cart's rest, not held by the map or the prison door.
        public bool ChaseRunning => Flow.State == GameFlowState.Running && !Paused && !Runner.Riding && sinceCart >= ChaseTuning.OffCartRest
            && !ChaseHeld && !Prison.Holding && SpeedScale > 0f;
        public float ChaseGap => Pursuit.Gap;
        // The chaser is close enough to be seen behind the runner (and in the zoo mirror), and close enough for the red edges.
        public bool ChaserVisible => Flow.State == GameFlowState.Running && !Runner.Riding && Pursuit.Gap <= ChaseTuning.ShowGap;
        public bool ChaserDanger => ChaserVisible && Pursuit.Gap <= ChaseTuning.DangerGap;
        // The close cue (a sound): the chaser is coming and within CueGap, farther with the sharp ears trait.
        public float CueGap => ChaseTuning.CueGap + ChaseTuning.SharpEarsGap * Traits.Level(TraitId.SharpEars);
        public bool ChaserCloseCue => ChaseRunning && !tutorial && Pursuit.Rate < 0f && Pursuit.Gap <= CueGap;
        // On-foot speed expected at a route distance with the current cadence (a little faster, so hazards planned now still
        // keep their time gap if the player speeds up before reaching them).
        public float PlannedSpeed(float distance)
        {
            bool curveMap = SectionSpan.At(RouteSurface.ActivePlan, RouteSurface.SequenceAt(distance)).Def.UsesDistanceCurve;
            float speed = !curveMap ? (Section.UsesDistanceCurve ? Config.BaseSpeed : FixedSpeed) : Curve ? CurveSpeed(distance, false) : Difficulty.Speed(distance, Config);
            return speed * Math.Min(CadencePace.Sprint, CadenceScale + .3f);
        }
        public CaptureReason Reason {get;private set;}
        private float smoothSpeed, sinceCart = 1000f;
        // Set on the tick the runner enters another map: the next tick drops a faster carried speed to the new map's.
        private bool settleSpeed;
        private float lastHit = -100f, clock;
        // Seconds since the latest stagger, miss or capture.
        public float SinceHit => clock - lastHit;
        // Play time without pauses; shown to the player, not part of the score.
        public float Elapsed => clock;
        // Monkeys stuck in the mine walls (plan 3-0): reach toward them in their lane to rescue them.
        public readonly MineRescueJudge MineRescue = new MineRescueJudge();
        // A reach command from the keys or the pose (the other commands go to the runner).
        public void Command(MotionCommand command)
        {
            if (command == MotionCommand.ReachLeft) MineRescue.Reach(-1);
            else if (command == MotionCommand.ReachRight) MineRescue.Reach(1);
            else Runner.Command(command);
        }
        public RunSession(RunConfig config)
        {
            Config = config; Score = new ScoreSystem(Workout); Runner = new RunnerController(config); Stair = new StairJudge(config); smoothSpeed = TargetSpeed;
            // Every section has its own chaser: entering one starts its chase at the start gap.
            Sections.Entered += span => { ChaserBoost = 1f; if (Flow.State != GameFlowState.Caught) Pursuit.Restart(); };
            Sections.Entered += span => { if (span.Kind == SectionKind.Prison && span.Branch) Prison.Begin(span.Visit); };
            // A cell door and the roof bonus each free one monkey (plan 2-3a).
            Prison.CellOpened += _ => Rescue(RescueSource.PrisonLock);
            Prison.RoofRescue += () => Rescue(RescueSource.PrisonLock);
            // A mine wall monkey (plan 3-0): reached out to, or in the runner's lane while the call item lasts.
            MineRescue.CallActive = () => CallActive;
            MineRescue.RescuedAt += (sequence, side) => Rescue(CallActive ? RescueSource.Call : RescueSource.MineWall);
            // Seen by the searchlight (plan 2-3a): the warden lunges closer, rung by the alarm bell (ChaserDef.Warden).
            Prison.Alarm += set => Lunge();
        }
        // The prison branch (PrisonCourse): fixed sets of stairs, a searchlight hold at a cell door and a flat stretch.
        public readonly PrisonCourse Prison = new PrisonCourse();
        // Fed each frame by the input: crouched under the line (pose), and how deep (0..1). A negative depth is the keyboard:
        // holding S (the runner's crouch) hides and the lock fills at the base rate.
        public bool HidePose { get; set; }
        public float HideDepth { get; set; } = -1f;
        private bool Hiding => HideDepth < 0f ? Runner.Crouching : HidePose;
        // The prison remake's laser corridor (PrisonLasers): the corridor chunks after each cell. A touched beam is an alarm:
        // the runner staggers and the warden comes 2 m closer. While staggering no beam is judged (the mine obstacle rule).
        // In the tutorial's prison chapter a touch is a counted miss that restarts the laser lesson.
        public event Action<int, int> LaserTouched;
        public int LaserTouches { get; private set; }
        private void CheckLasers(float z0, float z1)
        {
            if (Runner.Stumbling || Runner.Riding || tutorial && !TutorialCourse.PrisonChapter) return;
            int sequence = RouteSurface.SequenceAt(z1);
            int branch = tutorial ? TutorialCourse.PrisonIndex(sequence) : PrisonCourse.BranchIndex(RouteSurface.ActivePlan, sequence);
            float c1 = PrisonCourse.CorridorZ(branch, z1 - sequence * RouteSurface.Length, out int set);
            if (c1 < 0f) return;
            float c0 = c1 - (z1 - z0);
            var beams = Prison.Lasers;
            int hit = PrisonLasers.Crossed(beams, c0, c1);
            // Easy judging: a jump or a crouch within the widened window (EasyWindow) also clears a low or a chest beam.
            bool air = Runner.Y > .15f || Easy && Runner.EasyClears(ObstacleKind.Crate, Runner.Clock);
            bool duck = Runner.Crouching || Easy && Runner.EasyClears(ObstacleKind.Pipe, Runner.Clock);
            if (hit < 0 || !PrisonLasers.Touches(beams[hit], air, duck, Runner.X, clock)) return;
            LaserTouches++; LaserTouched?.Invoke(set, hit);
            if (tutorial) { Hit(false); return; }
            Stagger(SlipSource.Collision); Lunge(PrisonLasers.HitLunge);
        }
        // How far the runner may move this tick: up to the prison door while it holds there.
        private float PrisonStep(float dt, float move)
        {
            int sequence = RouteSurface.SequenceAt(Runner.Z);
            int branch = tutorial ? TutorialCourse.PrisonIndex(sequence) : PrisonCourse.BranchIndex(RouteSurface.ActivePlan, sequence);
            float local = Runner.Z - sequence * RouteSurface.Length;
            float stop = Prison.Tick(dt, branch, local, branch >= 0 && Hiding, HideDepth);
            Stair.GapScale = branch >= 0 ? Prison.GapScale : 1f;
            // MET hints (plan 5-5): a half squat while hiding, fast stairs on later visits or with the warden close.
            var hints = Workout.Hints;
            hints.DeepCrouch = branch >= 0 && Prison.Holding && Hiding && HideDepth >= .9f;
            hints.FastStairs = branch >= 0 && Prison.Phase == PrisonPhase.Stairs && (ChaserVisible || Prison.Visit >= 2);
            Workout.Hints = hints;
            if (branch < 0) return move;
            SectionSpeed = Prison.Speed;
            // Stairs climb at the stair speed times the knee beat from their first step: a fast run before (the mine's late
            // distance curve, the flat stretch) must not carry the runner up the first steps (owner, 2026-11-30).
            if (Prison.Phase == PrisonPhase.Stairs && !Runner.Riding) { smoothSpeed = TargetSpeed; move = MoveSpeed * SpeedScale * StairFactor; }
            if (Prison.Holding)
            {
                smoothSpeed = 0f;
                // The body holds the hide; keep the runner's crouch (animation, camera) going with it. Only for the pose: the
                // keyboard's held S already repeats the crouch, and refreshing it here would keep a released S hidden forever.
                if (Hiding && HideDepth >= 0f) Runner.Command(MotionCommand.Crouch);
            }
            if (stop >= float.MaxValue || dt <= 0f) return move;
            float per = dt * Math.Max(.01f, Runner.SpeedMultiplier);
            return Math.Min(move, Math.Max(0f, stop - local) / per);
        }
        private float CurveSpeed(float distance, bool riding) => riding
            ? Difficulty.Ramp(Config.CartSpeedStart, Config.CartSpeedMax, distance, Config)
            : Difficulty.Ramp(Config.RunSpeedStart, Config.RunSpeedMax, distance, Config);
        public void Tick(float dt)
        {
            if (Flow.State != GameFlowState.Running || Paused) return;
            clock += dt;
            float target = TargetSpeed;
            smoothSpeed = smoothSpeed < target ? Math.Min(target, smoothSpeed + Config.SpeedChangeRate * dt) : Math.Max(target, smoothSpeed - Config.SpeedChangeRate * 1.6f * dt);
            // Entering another map on foot starts at that map's base speed, never above it (like the rest after the cart);
            // speeding up into a faster map stays smooth. A stair chunk climbs at its own speed from the first step.
            if (!Runner.Riding)
            {
                if (settleSpeed || RouteSurface.IsStair(RouteSurface.TypeAt(RouteSurface.SequenceAt(Runner.Z)))) smoothSpeed = Math.Min(smoothSpeed, target);
                settleSpeed = false;
            }
            Items.Tick(dt);
            float z = Runner.Z;
            // The pace over this tick: a stagger counts for the part of the tick it still lasts (a long tick is not all stagger).
            float stagger = dt > 0f ? Math.Min(1f, Runner.StumbleRemaining / dt) : 0f;
            float pace = CadenceScale * SpeedScale * StairFactor * Runner.SlipMultiplier * (1f - stagger * (1f - ChaseTuning.StaggerPace));
            Runner.Tick(dt, PrisonStep(dt, MoveSpeed * SpeedScale * StairFactor));
            // A lean held at the fork locks the rail at once (the chunks follow in ChunkSpawner.Tick, the cart rushes on).
            if (Runner.ForkLeanHeld) RouteSurface.ActivePlan.ChooseEarly(Runner.Z, Runner.Lane);
            CheckLasers(z, Runner.Z);
            Score.Advance(Runner.Z - z);
            var before = Sections.Current;
            Sections.Update(RouteSurface.ActivePlan, Runner.Z);
            if (!before.SameStay(Sections.Current))
            {
                SectionSpeed = null; settleSpeed |= before.Kind != Sections.Current.Kind;
                if (settleSpeed && !Runner.Riding) { smoothSpeed = Math.Min(smoothSpeed, TargetSpeed); settleSpeed = false; }
            }
            Workout.Section = Section.Kind;
            // The tutorial judges its own wall monkey the same way (MineRescuePlan.At knows the tutorial's monkeys only).
            MineRescue.Tick(dt, RouteSurface.ActivePlan, Runner.Z, Runner.Lane, MoveSpeed * Runner.SpeedMultiplier * SpeedScale, Runner.Riding);
            // Stair chunks: a late knee beat stalls the climb (StairStalled), so the chaser comes; in the tutorial it is also a
            // counted miss that restarts the step.
            int chunk = RouteSurface.SequenceAt(Runner.Z);
            bool onStair = RouteSurface.IsStair(RouteSurface.TypeAt(chunk));
            if (Stair.Tick(dt, onStair, Runner.Z - chunk * RouteSurface.Length, Runner))
            {
                LastSlipSource = SlipSource.KneeMiss;
                if (tutorial) { lastHit = clock; TutorialMisses++; }
            }
            TickChase(dt, pace);
        }
        private void TickChase(float dt, float runnerPace)
        {
            sinceCart = Runner.Riding ? 0f : Math.Min(1000f, sinceCart + Math.Max(0f, dt));
            if (Flow.State != GameFlowState.Running || !ChaseRunning) { Pursuit.Hold(); return; }
            if (CadenceMeasured && !Stair.InStair) Pursuit.Observe(dt, StepsPerMinute);
            Pursuit.Tick(dt, runnerPace, ChaserPace, ChaseFloor);
            AfterChaseMove();
        }
        // The tutorial and demo invincibility never reach 0.
        private float ChaseFloor => tutorial || Invincible ? ChaseTuning.TutorialFloor : 0f;
        private void AfterChaseMove()
        {
            GuardChase();
            if (Pursuit.Caught && !tutorial && !Invincible) Catch(CaptureReason.Chased);
        }
        // Rescued monkeys of this run (plan 4): the map rescues call Rescue, the troop view reads Troop.
        public readonly MonkeyTroop Troop = new MonkeyTroop();
        // The traits this run plays with (plan 4-1), fixed at its start by ApplyTraits; the tutorial plays without.
        public RunTraits Traits { get; private set; } = RunTraits.None;
        // Call after Reset when a run starts: fixes the traits and hands out the starting shield (Shield Lv3).
        public void ApplyTraits(RunTraits traits)
        {
            Traits = traits ?? RunTraits.None; Items.Traits = Traits; Prison.LockBonus = tutorial ? 0f : Traits.LockGaugeBonus; Prison.LeadBonus = tutorial ? 0f : Traits.WarningLeadSeconds; thickFurLeft = Traits.ThickFur; loyaltyLeft = Traits.Loyalty;
            if (Traits.StartsWithShield && !tutorial) Items.GiveStartingShield();
        }
        // A monkey joins the troop (a mine wall rescue, a prison lock, the call item). Ignored outside a running run and in the tutorial.
        public bool Rescue(RescueSource source, int count = 1)
        {
            if (Flow.State != GameFlowState.Running || tutorial || count <= 0) return false;
            Troop.Rescue(source, count); return true;
        }
        // While the call item lasts, a monkey in the runner's lane is rescued without reaching out (plan 3-0).
        public bool CallActive => Items.IsActive(ItemKind.Call);
        // Monkeys this run brings home: the kept troop plus the sweat trait's bonus for the run's moderate time.
        public int MonkeysEarned => Troop.Kept + (tutorial ? 0 : Traits.SweatMonkeys(Workout.GoalSeconds));
        public int LoyaltySaves { get; private set; }
        private bool thickFurLeft, loyaltyLeft;
        // The chaser is about to catch the runner (ShieldTriggerGap): a held shield pushes it back ShieldPush metres, then
        // once per run a following monkey stands in its way (Loyalty) and is taken away.
        private void GuardChase()
        {
            if (tutorial || Pursuit.Gap > ChaseTuning.ShieldTriggerGap) return;
            if (Items.ConsumeShield()) { ShieldSaves++; Pursuit.Move(ChaseTuning.ShieldPush); return; }
            if (loyaltyLeft && Troop.LoseOne()) { loyaltyLeft = false; LoyaltySaves++; Pursuit.Move(ChaseTuning.ShieldPush); }
        }
        // Thick fur: true once per run, for the first stagger, which then does not happen.
        private bool TakeThickFur() { if (!thickFurLeft) return false; thickFurLeft = false; return true; }
        // A solid obstacle: the runner staggers (Stagger). In the tutorial it is a counted miss that restarts the step.
        // Returns whether the hit counted.
        public bool Hit(bool heavy)
        {
            if (Flow.State != GameFlowState.Running || Paused) return false;
            if (tutorial) { Reason = CaptureReason.Collision; lastHit = clock; TutorialMisses++; return true; }
            if (Invincible) return false;
            return Stagger(SlipSource.Collision);
        }
        // The runner staggers and almost stops for ChaseTuning.StaggerSeconds (an obstacle, a missed zoo fence or set of bars, a
        // banana). There is no other penalty: the chaser comes closer by what the stagger costs. One that lands while the
        // runner is still staggering is the same one (a hit touching two pieces of a row). Thick fur: the run's first one
        // does not happen. Returns whether the runner staggered.
        public bool Stagger(SlipSource source = SlipSource.Collision)
        {
            if (Flow.State != GameFlowState.Running || Paused || Runner.Riding) return false;
            if (Invincible && !tutorial) return false;
            if (Runner.Stumbling) return false;
            lastHit = clock; LastSlipSource = source;
            if (!tutorial && TakeThickFur()) return false;
            Runner.Stumble(); Staggers++;
            return true;
        }
        // The chaser lunges closer (the prison alarm). It can be the capture.
        public void Lunge(float metres = ChaseTuning.AlarmLunge)
        {
            if (Flow.State != GameFlowState.Running || Paused) return;
            Lunges++;
            if (Invincible && !tutorial) return;
            Pursuit.Move(-Math.Max(0f, metres), ChaseFloor);
            AfterChaseMove();
        }
        // The cadence each frame: sets the running pace.
        public void ApplyPace(CadencePace pace) { CadenceScale = pace.Scale; }
        // Leaving a map: the next map's chaser starts at the start gap (Sections.Entered).
        public bool Fail(CaptureReason reason)
        {
            if (Flow.State != GameFlowState.Running || Paused) return false;
            if (tutorial) { Reason = reason; lastHit = clock; TutorialMisses++; return true; }
            if (Invincible) return false;
            Catch(reason);
            return true;
        }
        // Operator key (F7): ends the run as a capture by the map's chaser right away, even while invincible or shielded.
        // Tutorial lessons are left alone.
        public bool ForceCatch()
        {
            if (Flow.State != GameFlowState.Running || Paused || tutorial) return false;
            Catch(CaptureReason.Chased); return true;
        }
        private void Catch(CaptureReason reason)
        {
            Reason=reason; CaughtBy=Chaser.Kind;
            lastHit = clock;
            if (reason == CaptureReason.Chased) Pursuit.Move(-ChaseTuning.MaxGap);
            Runner.Stumble();
            Flow.Transition(GameFlowState.Caught);
        }
        // Floor hazards slow only. A banana staggers (Stagger); in the tutorial outside the chase lesson it is also a counted
        // miss that restarts the step.
        public bool Slip(SlipSource source=SlipSource.Floor)
        {
            if(Flow.State!=GameFlowState.Running||Paused||Runner.Riding||Invincible&&!tutorial)return false;
            if(source==SlipSource.Banana||source==SlipSource.Collision)
            {
                bool staggered=Stagger(source);
                if(tutorial&&!TutorialChaseLesson){lastHit=clock;TutorialMisses++;return true;}
                return staggered;
            }
            Runner.Slip();LastSlipSource=source;
            return true;
        }
        public enum BigMove { Jump, Crouch, Knee, Lane }
        // Big movements seen this run, by kind.
        public readonly int[] BigMoves = new int[4];
        // A big knee step pushes the chaser back this far (metres).
        public const float BigKneePush = 1f;
        // Applies a big movement's in-game effect. Returns whether the effect applied.
        public bool Big(BigMove move)
        {
            if (Flow.State != GameFlowState.Running || Paused) return false;
            bool applied = move == BigMove.Jump ? Runner.BoostJump() : move == BigMove.Crouch ? Runner.DeepSlide() : true;
            if (!applied) return false;
            if (move == BigMove.Knee) Pursuit.Move(BigKneePush);
            if (move == BigMove.Lane) Runner.HurryLane();
            BigMoves[(int)move]++;
            return true;
        }
        public void Reset() { Body.Reset(); Array.Clear(BigMoves, 0, BigMoves.Length); Troop.Reset(); LoyaltySaves = 0; thickFurLeft = Traits.ThickFur; loyaltyLeft = Traits.Loyalty; Runner.Reset(); Stair.Reset(); Pursuit.Reset(); Score.Reset(); Workout.Reset(); Items.Reset(); Paused=false; SpeedScale=1f; CadenceScale=1f; StepsPerMinute=0f; CadenceMeasured=false; ChaseHeld=false; ChaserBoost=1f; sinceCart=1000f; clock = 0f; lastHit = -100f; ShieldSaves=0; Staggers=0; Lunges=0; CaughtBy=ChaserKind.Police;Reason=CaptureReason.Collision; Sections.Reset(); SectionSpeed = null; Prison.Reset(); LaserTouches = 0; MineRescue.Reset(); Stair.GapScale = 1f; settleSpeed = false; HidePose = false; HideDepth = -1f; if (Traits.StartsWithShield && !tutorial) Items.GiveStartingShield(); smoothSpeed = TargetSpeed; }
    }
}

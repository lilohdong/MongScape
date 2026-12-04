using Mongscape.Application;
using System.Collections;
using Mongscape.Content;
using Mongscape.Domain;
using Mongscape.Infrastructure;
using Mongscape.Presentation;
using Mongscape.Presentation.Map;
using UnityEngine;
using UnityEngine.Timeline;

namespace Mongscape.Bootstrap
{
    public sealed partial class GameBootstrap : MonoBehaviour, IHudData, ISettingsHost, IIdentityData
    {
        public GameSettings Settings;
        public MongscapeMapChunk[] ChunkPrefabs;
        public GameObject MonkeyPrefab, PolicePrefab, CartPrefab, PickaxePrefab, IdeaPrefab, DustPrefab, HitPrefab;
        public FirstPersonCameraRig CameraRig;
        public Camera OutputCamera;
        public TimelineAsset IntroTimeline;
        public GameObject HandsPrefab;
        public Texture2D TitleLogo;
        public Texture2D LoadingImage;
        public GameObject CartRidePrefab;
        public bool StartSetupOpen=>hud!=null&&hud.SetupOpen;
        public bool IsLoading=>hud!=null&&hud.Loading;
        public bool IsRevealing=>hud!=null&&hud.Revealing;
        public RunSession Session { get; private set; }
        public ChunkSpawner Map { get; private set; }
        // Runtime decoration of the chunks (items, animals, the mine's stuck monkeys).
        public RuntimeContent Content { get; private set; }
        public IntroSequenceDirector Intro { get; private set; }
        public PoseTracker Pose { get; private set; }
        public PlayerProgressStore Store { get; private set; }
        public RunnerView Hero { get; private set; }
        private RunnerView guard;
        private KeyboardGameInput keyboard;
        private PoseGameInput poseInput;
        private InputRouter router;
        private HUDPresenter hud;
        private GameAudio audioPlayer;
        private ZooMapView zoo;
        private readonly StairCameraFx stairFx = new StairCameraFx();
        public StairCameraFx StairFx => stairFx;
        private float caughtTime, runFade, runStartedAt = -10, caughtAt = -10;
        private ParticleSystem dust, hit;
        private bool previousStumble;
        // Counts steps, jumps, crouches, knee steps and lane changes of the run for the result report.
        private readonly MoveTally moveTally = new MoveTally();
        // The result's body axes: the course watcher (side obstacles, obstacles met) and the pose edges last seen.
        private readonly BodyStatsObserver bodyWatch = new BodyStatsObserver();
        private double bodyKneeAt = double.NaN; private int bodySteps = -1;
        // Cadence -> runner speed and police (exercise plan 4); on for camera runs with the setup option on.
        private readonly CadencePace pace = new CadencePace();
        private bool cadenceRun;
        // Keyboard running: F and J in turn give the same steps a minute as running in place (no calories).
        private readonly KeyStepCadence keySteps = new KeyStepCadence();
        private bool keyRun;
        private float StepRate => keyRun ? KeyStepsOverride ?? keySteps.StepsPerMinute(Time.realtimeSinceStartupAsDouble) : Pose.StepsPerMinute;
        // Capture tools (no hands on the keys): a fixed keyboard steps a minute in place of F and J.
        public float? KeyStepsOverride { get; set; }
        // Steps counted so far (pose steps and arm swings, or F and J in turn; the override adds its own at its rate).
        private float overrideSteps;
        private int StepTotal => keyRun ? (KeyStepsOverride.HasValue ? (int)overrideSteps : keySteps.Count) : Pose.StepCount;
        private bool PaceTracked => keyRun || Pose.UsesCamera && Pose.Tracking;
        // Big movements (exercise plan 6).
        private int seenBigJumps, seenBigKnees, seenBigLanes;
        private bool wasDeep;
        private double bigUntil = -10, deepSince = -10;
        // Exercise plan 8: active seconds per course this run (for the weekly balance).
        private readonly double[] kindSeconds = new double[4];
        // Account and face login (AccountFlow); the account is the only source of the current player.
        public AccountFlow Accounts { get; private set; }
        public AccountSession Account => Accounts?.Account;
        // Run settings of the current or next run, taken from the account.
        // Runs started from the setup screen are recorded on the leaderboard.
        private PlayerProfile player = new PlayerProfile();
        public const string ExpiredNotice = AccountFlow.ExpiredNotice;
        private bool playerRun, bannerSounded, goSounded;
        // The end of a run (ranking, exercise record, member save) and the running ranking strip.
        public RunResults Results { get; private set; }
        private UserSettings userSettings, settingsDefaults;
        private GraphicsSettingsApplier graphics;
        private SettingsWindow settingsWindow;
        private TraitsWindow traitsWindow;
        private PerformanceOverlay overlay;
        // F8 pose judgement display; only created in Editor and development builds.
        private PoseDebugOverlay poseDebug;
        private FaceAvatarView faceAvatar;
        public ChaserCaptureSequence Capture { get; private set; }
        public PolicePursuitCue PursuitCue { get; private set; }
        private float guardDistance=15;
        private bool automated;
        private readonly AdaptivePerformance adaptive = new AdaptivePerformance();
        private UserSettings effectiveGraphics;
        private bool menuCamera;
        private PlayStyle cameraBeforeMenu;
        // Whether any webcam is plugged in; re-read every few seconds outside runs (never during play, enumeration can stall a frame).
        private bool cameraDetected, wasMenu;
        private double nextCameraScan;
        // Tutorial chapters on the ordinary run (GameBootstrap.Tutorial.cs).
        public TutorialDirector Tutorial { get; private set; }
        private void Awake()
        {
            var flags=System.Environment.GetCommandLineArgs();
            automated=System.Array.IndexOf(flags,"--mongscape-smoke")>=0||System.Array.IndexOf(flags,"--mongscape-uicapture")>=0
                ||System.Array.IndexOf(flags,"--mongscape-review")>=0||System.Array.IndexOf(flags,"--mongscape-tests")>=0
                ||System.Array.IndexOf(flags,"--mongscape-capture")>=0||System.Array.IndexOf(flags,"--mongscape-recording")>=0
                ||System.Array.IndexOf(flags,"--mongscape-exercise-review")>=0||System.Array.IndexOf(flags,"--mongscape-tutorial-review")>=0;
            Session = new RunSession(Settings != null ? JsonUtility.FromJson<RunConfig>(JsonUtility.ToJson(Settings.Run)) : new RunConfig());
            if (ChunkPrefabs == null || ChunkPrefabs.Length < 5 || CameraRig == null || OutputCamera == null)
            { Debug.LogError("GameScene requires content references. Run Mongscape/Build GameScene."); enabled = false; return; }
            keyboard = new KeyboardGameInput(); poseInput = new PoseGameInput(); router = new InputRouter(Session, keyboard, poseInput);
            Pose = new PoseTracker(poseInput, Settings != null ? Settings.Camera : null, Settings != null ? Settings.Motion : null, () => Session.Runner.Lane, () => Session.Runner.Riding&&!(RouteSurface.ActivePlan?.ForkWindow(Session.Runner.Z)??false), () => Session.Runner.Riding, OnOrBeforeStairs, () => Session.Runner.OneLane);
            Store = new PlayerProgressStore(DataRoot());
            Accounts = new AccountFlow(gameObject.AddComponent<LocalProfileClient>(), () => Pose.CameraTexture, () => Store,
                () => Session.Flow.State == GameFlowState.TitleIdle && !hud.Loading, ShowExpiredGate);
            Results = new RunResults(Accounts, () => Store);
            player = Account.Profile.Clone();
            Hero = CreateActor("CHR_Monkey_Prisoner", MonkeyPrefab);
            guard = CreateActor("CHR_Police_Officer", PolicePrefab);
            Capture=gameObject.AddComponent<ChaserCaptureSequence>();Capture.Configure(Session,Hero,guard);
            PursuitCue=gameObject.AddComponent<PolicePursuitCue>();PursuitCue.Configure(Session);
            faceAvatar=Hero.gameObject.AddComponent<FaceAvatarView>();
            Accounts.PlayerSwitched+=PlayerSwitched;
            gameObject.AddComponent<CartRideView>().Configure(Session,Hero,CartRidePrefab);
            gameObject.AddComponent<PowerUpAuraView>().Configure(Session,Hero);
            var troop = new GameObject("MonkeyTroop").AddComponent<MonkeyTroopView>(); troop.Configure(Session,Hero); troop.Scatter = () => Capture.ScatterSeconds;
            OutputCamera.GetComponent<CinematicFocus>()?.Configure(Session,Hero);
            var mapRoot = new GameObject("ChunkPool"); mapRoot.transform.SetParent(transform, false);
            Map = new ChunkSpawner(ChunkPrefabs, mapRoot.transform, Session, Settings != null ? Settings.Render : new RenderBudget());
            Content = new RuntimeContent(mapRoot.transform, RunItems, Settings != null ? Settings.ItemChancePerChunk : .35f) { Session = Session };
            Map.Decorator = new TutorialLayout(Content, Session);
            gameObject.AddComponent<ForkBlockedCue>().Configure(Session, Settings != null ? Settings.EffectsVolume : .7f);
            // Right before a duck row (about 1.2 s ahead) the jump line rises, so a running bounce cannot jump into the bar.
            Pose.DuckAhead = () => Session.Flow.State == GameFlowState.Running && !Session.Runner.Riding
                && Map.ActionAhead(HazardAction.Crouch, Session.Runner.Z, Mathf.Max(6f, Session.CurrentSpeed * 1.2f));
            CameraRig.Configure(OutputCamera);
            if(OutputCamera.GetComponent<GameViewport>()==null) OutputCamera.gameObject.AddComponent<GameViewport>();
            if (HandsPrefab != null)
            {
                var hands = Instantiate(HandsPrefab, OutputCamera.transform);
                hands.GetComponent<FirstPersonHands>().Configure(Session);
            }
            var cart = CreateProp("PROP_MineCart", CartPrefab, transform);
            var tool = CreateProp("PROP_Pickaxe", PickaxePrefab, Hero.ToolAnchor);
            tool.transform.localPosition = Hero.Humanoid ? Vector3.zero : new Vector3(.05f, -.35f, .35f);
            if(Hero.Humanoid) { tool.transform.localRotation=Quaternion.Euler(0,0,-90); tool.transform.localScale=Vector3.one*.75f; }
            var bulb = CreateProp("VFX_LightBulb_Idea", IdeaPrefab, Hero.transform); bulb.transform.localPosition = new Vector3(0, 2.4f, 0);
            if(Hero.Humanoid) bulb.transform.localScale=Vector3.one*.65f;
            dust = CreateProp("VFX_Dust_Run", DustPrefab, Hero.transform).GetComponentInChildren<ParticleSystem>();
            hit = CreateProp("VFX_Hit_Stumble", HitPrefab, Hero.transform).GetComponentInChildren<ParticleSystem>();
            var cartAudio = cart.GetComponent<AudioSource>();
            Intro = gameObject.AddComponent<IntroSequenceDirector>();
            Intro.Configure(Session, Hero, guard, CameraRig, cart.transform, tool.transform, bulb, cartAudio, IntroTimeline);
            hud = gameObject.AddComponent<HUDPresenter>();
            hud.Map=Map; hud.Data=this; hud.PoliceAlert=()=>PursuitCue.Visible;
            hud.Configure(Session, RetrySamePlayer);
            hud.TitleLogo = TitleLogo;
            hud.LoadingImage=LoadingImage; hud.BeginRun=StartPlayerRun; hud.PauseRun=TogglePause; hud.ToMenu=ExitToMenu; hud.Recalibrate=RecalibrateAndResume; hud.LeaveCalibration=LeaveCalibration; HookPause();
            hud.TextInput=KeyboardGameInput.SetTextInput; hud.Quit=QuitGame;
            hud.StartTutorial=StartTutorial; hud.OfferTutorial=OfferTutorial; hud.TutorialMask=()=>TutorialMask;
            SetupTutorial();
            audioPlayer = gameObject.AddComponent<GameAudio>();
            zoo = gameObject.AddComponent<ZooMapView>();
            audioPlayer.Configure(Session, Settings != null ? Settings.MusicVolume : .35f, Settings != null ? Settings.EffectsVolume : .7f); SetupTutorialAudio();
            audioPlayer.NewBest = () => Results != null && Results.LastNewBest;
            zoo.Configure(Session, audioPlayer, PauseControl); Tutorial.Zoo = zoo; hud.Cues.Zoo = zoo.Chase;
            hud.RankCracked = audioPlayer.Crack;
            // The prison's cell door and lock gauge (plan 2-3a); the prison remake's blackout search and laser corridor.
            var prisonStage = gameObject.AddComponent<PrisonStage>(); prisonStage.Configure(Session, audioPlayer);
            var prisonSearch = gameObject.AddComponent<PrisonSearchView>(); prisonSearch.Configure(Session, prisonStage, PolicePrefab);
            gameObject.AddComponent<PrisonLaserView>().Configure(Session, prisonSearch);
            SetupSettings();
            if(automated)player.Style=PlayStyle.Keyboard;
            Session.Flow.Changed += StateChanged;
            Session.Flow.Transition(GameFlowState.TitleIdle);
        }
        private void SetupSettings()
        {
            settingsDefaults = new UserSettings
            {
                MusicVolume = Settings != null ? Settings.MusicVolume : .35f, EffectsVolume = Settings != null ? Settings.EffectsVolume : .7f,
                LiteLandmarkModel = Settings != null && !Settings.Camera.FullLandmarkModel, CameraDevice = Settings != null ? Settings.Camera.DeviceName : "",
            };
            settingsDefaults.ApplyPreset(QualityPreset.Balanced);
            userSettings = UserSettingsStore.Load(settingsDefaults);
            graphics = new GraphicsSettingsApplier();
            overlay = gameObject.AddComponent<PerformanceOverlay>();
            // Pose diagnostics are a development tool (Editor and development builds); release builds never show them.
            // They also show the cadence and the jump line in use (body units), for checking the step and jump tuning live.
            overlay.PoseLine = () => Pose.UsesCamera && BuildInfo.DevelopmentTools ? Pose.Diagnostics + "  분당 " + Mathf.RoundToInt(Pose.StepsPerMinute) + "걸음 " + Cadence.Korean(Pose.CadenceStage)
                + "  들썩임 " + Pose.Bounce.ToString("0.00") + " 점프선 " + Pose.JumpThreshold.ToString("0.00") : "";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            poseDebug = gameObject.AddComponent<PoseDebugOverlay>();
            poseDebug.Text = PoseDebugText;
#endif
            overlay.QualityLine = () => "화질 " + userSettings.Preset + "  렌더 " + Mathf.RoundToInt((effectiveGraphics?.RenderScale ?? userSettings.RenderScale) * 100) + "%  그림자 " + (effectiveGraphics?.Shadows ?? userSettings.Shadows) + (userSettings.AutoPerformance ? "  자동 " + adaptive.Level : "") + (userSettings.FrameCap > 0 ? "  상한 " + userSettings.FrameCap : "");
            var window = new GameObject("SettingsWindow"); window.transform.SetParent(transform, false);
            settingsWindow = window.AddComponent<SettingsWindow>();
            settingsWindow.Configure(this);
            // The settings window's 자세 다시 맞추기 closes it and opens the calibration screen (RequestCalibration).
            settingsWindow.Closed += () => { hud.Hidden = false; if (calibrationAsked) { calibrationAsked = false; RequestCalibration(); } };
            hud.OpenSettings = OpenSettings;
            var traits = new GameObject("TraitsWindow"); traits.transform.SetParent(transform, false);
            traitsWindow = traits.AddComponent<TraitsWindow>();
            traitsWindow.Configure(this);
            traitsWindow.Closed += () => hud.Hidden = false;
            hud.OpenTraits = OpenTraits;
            ApplySettings(false);
        }
        public void OpenTraits()
        {
            if (traitsWindow == null || traitsWindow.IsOpen || hud.Loading || Session.Flow.State == GameFlowState.Running) return;
            hud.Hidden = true; traitsWindow.Open();
        }
        public void CloseTraits() { if (traitsWindow != null) traitsWindow.Close(); }
        public void OpenSettings()
        {
            if (settingsWindow == null || settingsWindow.IsOpen || hud.Loading) return;
            if (Session.Flow.State == GameFlowState.Running && !Session.Paused) TogglePause();
            hud.Hidden = true; settingsWindow.Open();
        }
        public void ApplySettings(bool save)
        {
            adaptive.Reset();
            effectiveGraphics=userSettings.Clone();
            graphics?.Apply(effectiveGraphics);
            if (Map != null) Map.DetailScale = userSettings.DetailDistance;
            audioPlayer?.SetVolumes(userSettings.MusicVolume, userSettings.EffectsVolume);
            Pose.Configure(userSettings.CameraDevice, userSettings.LiteLandmarkModel, userSettings.LaneSensitivity);
            Pose.SetInferenceRate(30);
            if (overlay != null) overlay.Visible = userSettings.PerformanceOverlay;
            HazardMarker.ThickOutline = userSettings.ColorBlind;
            if (hud != null && hud.RunModel != null) hud.RunModel.CameraEnabled = userSettings.InGameCamera;
            if (save) UserSettingsStore.Save(userSettings);
        }
        private RunnerView CreateActor(string id, GameObject prefab)
        {
            var root = new GameObject(id); root.transform.SetParent(transform, false);
            var visual = CreateProp("VisualRoot", prefab, root.transform);
            var view = root.AddComponent<RunnerView>(); view.Configure(visual); return view;
        }
        private static GameObject CreateProp(string id, GameObject prefab, Transform parent)
        {
            GameObject result = prefab != null ? Instantiate(prefab, parent) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            result.name = id; result.transform.SetParent(parent, false);
            if (prefab == null) { var collider = result.GetComponent<Collider>(); if (collider != null) collider.enabled = false; }
            return result;
        }
        public void StartIntro()
        {
            if (Session.Flow.Transition(GameFlowState.IntroTimeline)) Intro.Begin();
        }
        public bool MenuOpen=>hud!=null&&hud.MenuOpen;
        public void OpenMainMenu()
        {
            if(Session.Flow.State!=GameFlowState.TitleIdle||hud.Loading) return;
            hud.OpenMainMenu();
        }
        // After the title: face login, sign-up or guest play.
        public void OpenLogin()
        {
            if(Session.Flow.State!=GameFlowState.TitleIdle||hud.Loading) return;
            Accounts.ClearLoginNotice(); hud.OpenLogin();
        }
        // Straight to the run setup (tests).
        public void OpenStartSetup()
        {
            if(Session.Flow.State!=GameFlowState.TitleIdle||hud.Loading) return;
            hud.OpenSetup();
        }
        // Direct start (tests, tools): keeps the current play style and does not enter the leaderboard.
        public void BeginRun(string weight)
        {
            if(Session.Flow.State!=GameFlowState.TitleIdle||hud.Loading||!Session.Workout.SetWeight(weight)) return;
            menuCamera=false;
            playerRun=false; cadenceRun=false; keyRun=false; Results.ClearRace(); Session.Workout.Met=PlayStyleInfo.Met(player.Style);Session.Workout.Style=player.Style;
            UseJudging(player.Style);
            StartCoroutine(PrepareRun(723));
        }
        // Start from the setup screen: the run is recorded on the leaderboard, and the chosen play style
        // becomes the account's default.
        public void StartPlayerRun(PlayerProfile profile)
        {
            if(profile==null||Session.Flow.State!=GameFlowState.TitleIdle||hud.Loading) return;
            // A weight outside 10-350 kg (an old profile) never blocks the run: it counts as the 65 kg default.
            if(!Session.Workout.SetWeight(profile.Weight)) Session.Workout.SetWeight("");
            // No camera: a body style falls back to the keyboard for this run, and the saved default is left alone.
            if(!PlayableStyle(profile.Style)){profile.Style=PlayStyle.Keyboard;}
            else if(profile.Style!=Account.Settings.Style){var saved=Account.Settings;saved.Style=profile.Style;Accounts.SaveSettings(saved);}
            player=profile; playerRun=true; KeyboardGameInput.SetTextInput(false);
            // The best to beat is read before the run (and before its save).
            Accounts.RefreshMemberStats();
            Session.Workout.Met=PlayStyleInfo.Met(profile.Style);Session.Workout.Style=profile.Style;
            Session.Workout.SetGoal(profile.CalorieGoal);
            // The pace always follows the running in place (owner 2026-11-30: no fixed-speed option): the camera's cadence,
            // or F and J pressed in turn on the keys.
            keyRun = profile.Style == PlayStyle.Keyboard; keySteps.Reset(); stepSignal.Reset();
            cadenceRun = PlayStyleInfo.UsesCamera(profile.Style) || keyRun;
            UseJudging(profile.Style);
            Results.LoadRace(profile.Style, userSettings.RankStripMine, Session.Judging);
            menuCamera=false; Pose.SetStyle(profile.Style);
            StartCoroutine(PrepareRun(Settings != null && Settings.Run.RandomizeLayout ? Random.Range(1, int.MaxValue) : 723));
        }
        // The judging the next run plays with (the play style screen's choice; the keyboard is always normal): the session's
        // obstacle windows and stair beat, the pose thresholds and the running pace's cadence lines.
        private void UseJudging(PlayStyle style)
        {
            var judging = JudgingInfo.For(style, ((IHudData)this).Judging);
            Session.Judging = judging; Pose.SetJudging(judging);
            judgingMotion = Settings != null && Settings.Motion != null ? Settings.Motion.ForJudging(judging) : null;
            if (Tutorial != null) Tutorial.RunCadence = judgingMotion != null ? judgingMotion.RunCadence : 100f;
        }
        // The motion values of the run's judging, for the running pace (the chaser keeps the normal ones: Session.Motion).
        private MotionTuning judgingMotion;
        private MotionTuning RunMotion => judgingMotion ?? (Settings != null ? Settings.Motion : null);
        private IEnumerator PrepareRun(int seed)
        {
            Session.Flow.Transition(GameFlowState.LoadingIntro);
            hud.BeginLoading(); hud.LoadingProgress=.12f;
            // Every camera run opens the calibration screen (CalibrationGate, WaitForCalibration) before its one 3, 2, 1.
            // The same player still measured by that screen (다시 하기, nobody left the camera) gets the short ring and
            // keeps the baseline, which follows the player by itself anyway (BODY_TRACKING "자동 기준 재조정").
            // The measurement itself starts with the ring, as on every other path (OpenCalibrationScreen).
            bool quick = QuickCalibration;
            Calibration.Stop(); calibrationQuick = quick; runCalibrated = false; calibrationAtStart = true;
            yield return new WaitForSecondsRealtime(.25f);
            RouteSurface.UsePlan(Session.IsTutorial?TutorialCourse.Plan(Session.Config,tutorialChapter):new RoutePlan(Session.Config, seed));
            Session.ApplyTraits(Session.IsTutorial ? RunTraits.None : Account.TraitsForRun());
            ZooMapView.Register(RouteSurface.ActivePlan);
            Session.Reset(); moveTally.Reset(); bodyWatch.Reset(); bodyKneeAt = double.NaN; bodySteps = -1; pace.Reset(); ResetBigMoves(); System.Array.Clear(kindSeconds, 0, 4); keyboard.Clear(); poseInput.Clear(); hud.LoadingProgress=.42f;
            yield return new WaitForSecondsRealtime(.25f);
            Map.Reset(seed); Map.AnimateGates(Session.Runner.Z); hud.LoadingProgress=.78f;
            yield return new WaitForSecondsRealtime(.25f);
            Intro.PrepareGameplay(); hud.LoadingProgress=1;
            // The prison chapter starts on the flat in front of its stairs (TutorialCourse.StartZ), after the intro's own start.
            float tutorialStart = Session.IsTutorial ? TutorialCourse.StartZ(tutorialChapter) : 0f;
            if (tutorialStart > 0f) { Session.Runner.SetStartZ(tutorialStart); Map.Tick(tutorialStart); Map.AnimateGates(tutorialStart); Hero.Apply(Session.Runner); CameraRig.Takeover(Hero.Head); }
            yield return new WaitForSecondsRealtime(.25f);
            Session.Flow.Transition(GameFlowState.Running); hud.EndLoading();
            if (Pose.UsesCamera) OpenCalibrationScreen(calibrationQuick);
        }
        // Pause button, Esc and the settings window: pause, or count back in when paused (plan 6-7a).
        public void TogglePause()
        {
            if(Session.Flow.State!=GameFlowState.Running) return;
            // A pause over the calibration screen (Esc there) goes back to it without a count-in; a camera run whose
            // baseline is gone (out of view too long while paused) goes to the calibration screen.
            if (Session.Paused && !runCalibrated) { PauseControl.ResumeNow(Session); return; }
            if (Session.Paused && BaselineLost) { CalibrateRun(); return; }
            PauseControl.Toggle(Session);
        }
        // Pause screen "보정 다시": the calibration screen of the run start (frame, ring, OK), then the run's one 3, 2, 1.
        // Without a camera style it just counts back in.
        public void RecalibrateAndResume()
        {
            if (!Pose.UsesCamera || Session.Flow.State != GameFlowState.Running) { PauseControl.Resume(Session); return; }
            CalibrateRun();
        }
        // The pause flow drives Session.Paused; time stops while paused and the inputs start clean on both edges.
        public readonly PauseFlow PauseControl = new PauseFlow();
        private void HookPause()
        {
            PauseControl.Paused += reason => { Time.timeScale = 0; keyboard.Clear(); poseInput.Clear(); Tutorial?.NotifyPaused(reason); };
            PauseControl.Resumed += () => { Time.timeScale = 1; keyboard.Clear(); poseInput.Clear(); Pose.ResetCommands(); };
            PauseControl.Count += n => audioPlayer?.Countdown(false);
        }
        private void UpdateAdaptive(bool live)
        {
            if(automated || !userSettings.AutoPerformance)return;
            if(!adaptive.Tick(Time.unscaledDeltaTime,live && !hud.Revealing && UnityEngine.Application.isFocused,userSettings.FrameCap))return;
            adaptive.Apply(userSettings,effectiveGraphics);graphics.Apply(effectiveGraphics);
            Map.DetailScale=effectiveGraphics.DetailDistance;
            // Rate changes reuse the loaded model and do not restart the camera or invalidate calibration.
            Pose.SetInferenceRate(adaptive.Level>=2?20:30);
        }
        private void UpdateMenuCamera(bool menu)
        {
            bool accountCamera=Session.Flow.State==GameFlowState.TitleIdle&&hud.AccountPageOpen;
            // Every menu screen shows the webcam when one is plugged in, keyboard players included; hand pointing still follows the setting.
            bool handCamera=userSettings.HandMenus&&PlayStyleInfo.UsesCamera(player.Style);
            GesturePointer.Enabled=userSettings.HandMenus&&(handCamera||accountCamera);
            // A keyboard run's pause stays without the camera: opening it on every pause and closing it on resume hitches play.
            // The login, sign-up and face capture pages open it even before the device list shows one (some drivers list it late).
            bool keyboardPause=Session.Paused&&!PlayStyleInfo.UsesCamera(player.Style);
            bool needsCamera=!automated && menu && (accountCamera || cameraDetected && !keyboardPause);
            if(needsCamera && (!Pose.UsesCamera||accountCamera&&Pose.Style!=PlayStyle.UpperBody))
            {if(!menuCamera)cameraBeforeMenu=Pose.Style;menuCamera=true;Pose.SetStyle(PlayStyle.UpperBody);}
            else if(menuCamera && !needsCamera){menuCamera=false;Pose.SetStyle(cameraBeforeMenu);}
        }
        private void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            bool live = Session.Flow.State == GameFlowState.Running && !Session.Paused && !hud.Loading;
            bool menu=(Session.Flow.State==GameFlowState.TitleIdle || Session.Flow.State==GameFlowState.Result || Session.Paused || settingsWindow.IsOpen) && !hud.Loading && !hud.Revealing;
            // Re-read the device list on entering a menu, then every 5 s on calm menu screens only (not during play, pause, loading or reveal).
            bool calmMenu=menu&&!Session.Paused;
            if(menu&&!wasMenu || calmMenu&&now>=nextCameraScan){nextCameraScan=now+5;cameraDetected=!automated&&!CameraAccess.Disabled&&WebCamTexture.devices.Length>0;}
            wasMenu=menu;
            UpdateMenuCamera(menu);
            UpdateAdaptive(live);
            // No body commands while the calibration screen holds the run (the old baseline may still be in use until its ring).
            Pose.Tick(now, live && runCalibrated);
            TickCalibration(now);
            CalibrateAfterLoss();
            // The calibration screen takes the hand only on its 돌아가기 (owner 2026-12-04: with the hand off, only Esc left it).
            // Not gated on the classifier's baseline: logging out switches to the upper-body camera, which restarts it, and a
            // player reaching for a button never stands still long enough to finish it (the pointer checks pose freshness itself).
            GesturePointer.Feed(Pose.LastFrame,(menu||Tutorial!=null&&Tutorial.EndOpen||Calibration.Active)&&GesturePointer.Enabled&&Pose.CameraLive,now);
            OperatorKeys();
            if (Tutorial != null) Tutorial.ApplyCues(hud.Cues); else hud.Cues.TutorialPicture = hud.Cues.TutorialCue = null;
            if (Accounts.ExpiryPending && Session.Flow.State == GameFlowState.TitleIdle && !hud.Loading) Accounts.ApplyExpiry();
            TickInput();
            // Pause (plan 6-7a): out of view, the X held for a second (upper body: once the arm swings stop), Esc.
            if (Session.Flow.State == GameFlowState.Running && !hud.Loading && !hud.Revealing && (settingsWindow == null || !settingsWindow.IsOpen))
            {
                // The tutorial's end screen takes Esc for its menu button.
                if (KeyboardGameInput.PausePressed && !Tutorial.EndOpen) TogglePause();
                // Not while the calibration screen holds the run: measuring is not "tracking" yet, and that read as out of
                // view (a pause, then its count-in, then the run's own 3, 2, 1). The tutorial: every step but its camera and
                // calibration lessons, its 3, 2, 1, "다시!" and end screen (TutorialDirector.PauseGestureOpen).
                bool camera = Pose.UsesCamera && (!Tutorial.Active||Tutorial.PauseGestureOpen);
                if (runCalibrated) PauseControl.Tick(Session, Time.unscaledDeltaTime, camera, Pose.Tracking, Pose.Reading.ArmsCrossed, Pose.StepsBlockPause);
            }
            if (Session.Flow.State == GameFlowState.Caught && Time.timeScale < 1 && Time.realtimeSinceStartup - caughtAt > .7f) Time.timeScale = 1;
            if(Session.Paused||hud.Loading||hud.Revealing) return;
            float dt = Mathf.Min(Time.deltaTime, .1f);
            Intro.Tick(dt);
            if (Session.Flow.State == GameFlowState.IntroTimeline) hud.Fade = Mathf.Clamp01(1 - Intro.Elapsed * 3f);
            if (Session.Flow.State == GameFlowState.Running)
            {
                if (WaitForCalibration()) return;
                StartBannerSounds();
                Tutorial.Tick(Time.realtimeSinceStartup);
                Tutorial.ApplyCues(hud.Cues);
                // The finished tutorial has already gone back to the menu (Retry); nothing of the run may follow this frame.
                if (Session.Flow.State != GameFlowState.Running) return;
                // The cadence sets the pace on foot; below the target for 3 s the police close in, a full gauge in the mine is a warning.
                var course = MapCourse.KindAt(RouteSurface.ActivePlan, RouteSurface.SequenceAt(Session.Runner.Z));
                // Out of view the pace holds (speed, lag and police stay as they were); on the stairs it rests (QA 2026-11-25 M6, H2).
                if (keyRun)
                {
                    double stepAt = Time.realtimeSinceStartupAsDouble;
                    if (KeyboardGameInput.StepLeftPressed) keySteps.Press(0, stepAt);
                    if (KeyboardGameInput.StepRightPressed) keySteps.Press(1, stepAt);
                    if (KeyStepsOverride.HasValue) overrideSteps += KeyStepsOverride.Value / 60f * dt;
                }
                TickStepSignal();
                pace.Tick(dt, pace.OnFootActive(dt, Session.Runner.Riding) && cadenceRun, StepRate,
                    RunMotion, MapCourse.TargetCadence(course, RunMotion),
                    PaceTracked, OnOrBeforeStairs(), !keyRun && Pose.HighKneeRunning);
                Session.ApplyPace(pace);
                // The cadence the chaser's speed is measured from (the first 20 s on foot, ChaseTuning.BaselineSeconds).
                Session.StepsPerMinute = StepRate; Session.CadenceMeasured = cadenceRun && PaceTracked;
                if (Settings != null && Settings.Motion != null) Session.Motion = Settings.Motion;
                TickBigMoves();
                // Prison hiding (plan 2-3a): the body's held crouch and its depth; the keyboard (S) hides with the runner's crouch.
                bool hideBody = Pose.UsesCamera && Pose.Tracking;
                Session.HidePose = hideBody && Pose.Reading.Crouch; Session.HideDepth = hideBody ? Pose.Reading.CrouchDepth : -1f;
                // The zoo: fences and bars, and the lion following the run's distance chase.
                zoo.Tick(dt);
                float previousZ = Session.Runner.Z;
                Session.Tick(dt); Results.Race.Update(Session.Score.Score); Map.Tick(Session.Runner.Z); Hero.Apply(Session.Runner); Map.Evaluate(previousZ);
                bodyWatch.Tick(Session, Map, zoo.Chase);
                Map.AnimateGates(Session.Runner.Z);
                // Intensity MET of this moment from the cadence; no grace period after the last step (standing counts nothing).
                double clock=Time.realtimeSinceStartupAsDouble;
                int activity=clock-Pose.LastJumpTime<.65?1:Pose.Reading.Crouch?2:clock-Pose.LastKneeStepTime<.7?3:Pose.Reading.Lane!=0?4:0;
                bool tracked=Pose.UsesCamera&&Pose.Tracking;
                if(tracked) moveTally.Observe(clock,Pose.StepCount,Pose.LastJumpTime,Pose.Reading.Crouch,Pose.LastKneeStepTime,Pose.Reading.Lane,Session.Workout);
                if(tracked&&!Session.IsTutorial) ObserveBody(clock,dt);
                double activeBefore=Session.Workout.ActiveSeconds;
                Session.Workout.TickIntensity(dt,Session.Flow.State==GameFlowState.Running,tracked,Pose.CadenceStage,moveTally.Moving(clock),clock<bigUntil,activity);
                kindSeconds[(int)course]+=Session.Workout.ActiveSeconds-activeBefore;
                runFade += dt; hud.Fade = Mathf.Clamp01(runFade * 2f);
                if (dust != null && !dust.isPlaying) dust.Play();
                if (Session.Runner.Stumbling && !previousStumble && hit != null) hit.Play();
                previousStumble = Session.Runner.Stumbling;
                if (Session.Flow.State == GameFlowState.Running)
                {
                    // The chaser stands at the chase distance behind the runner, seen only when close (ChaseTuning.ShowGap).
                    float distance=Session.ChaserVisible?Mathf.Max(1.8f,Session.ChaseGap+1.8f):30f;
                    guardDistance=Mathf.MoveTowards(guardDistance,distance,dt*18);
                    guard.Pose(new Vector3(Session.Runner.X, 0, Session.Runner.Z-guardDistance), !Session.Runner.Riding);
                    guard.Play("AN_Guard_ChaseRun");
                    // One chaser per map (plan 6-8): behind the runner in the zoo there is only the lion.
                    guard.SetVisible(Session.Section.Kind != SectionKind.Zoo && Session.ChaserVisible);
                }
            }
            if (Session.Flow.State == GameFlowState.Caught)
            {
                caughtTime += Time.unscaledDeltaTime;
                if(Session.Reason==CaptureReason.BrokenRail)
                {
                    guard.SetVisible(false);
                    if(caughtTime>=1.6f)Session.Flow.Transition(GameFlowState.Result);
                }
                else
                {
                    guard.SetVisible(Session.CaughtBy != ChaserKind.Lion);
                    Capture.Tick(Time.unscaledDeltaTime);
                    if(Capture.Complete)Session.Flow.Transition(GameFlowState.Result);
                }
            }
        }
        // Camera play never starts a run before its own calibration: the calibration screen (CalibrationView) shows the big
        // camera, the frame, the ring, then "OK!" and the camera flying to its in-play corner; then the one 3, 2, 1 begins.
        // A missing camera or model does not hold the run; the keyboard goes straight to 3, 2, 1.
        // One calibration for every path (owner 2026-12-04): the run start and the tutorial (PrepareRun), the pause screen's
        // 보정 다시, R and the settings window's 자세 다시 맞추기 (RequestCalibration), a return after the baseline was lost
        // (CalibrateAfterLoss) and the result screen's 보정 (BeginCalibration) all open this screen, and its ring is the one
        // measurement (MotionClassifier, CalibrationFrames): nothing re-measures the standing pose without it.
        public readonly CalibrationGate Calibration = new CalibrationGate();
        private bool runCalibrated = true, calibrationQuick, calibrationAsked;
        // The calibration screen open is the run's first (PrepareRun), not one in the middle of the run.
        private bool calibrationAtStart;
        // The style and the classifier's measurement (PoseTracker.Calibrations) the screen last ended with: the short ring of
        // 다시 하기 keeps only that baseline, never one the classifier took by itself (after losing the player, a style change).
        private PlayStyle calibratedStyle = PlayStyle.Keyboard;
        private int screenCalibration = -1;
        private bool QuickCalibration => Pose.UsesCamera && Pose.Tracking && !Pose.LostSinceCalibration && Pose.Style == calibratedStyle && Pose.Calibrations == screenCalibration;
        private void OpenCalibrationScreen(bool quick) => Calibration.Begin(Pose.UsesCamera ? Pose.Style : player.Style, quick);
        // A camera run back on the calibration screen (paused or not), then its one 3, 2, 1.
        private void CalibrateRun()
        {
            runCalibrated = false; OpenCalibrationScreen(false);
            if (Session.Paused) PauseControl.ResumeNow(Session);
        }
        // R, the settings window's 자세 다시 맞추기 (and the old setup screen's): the calibration screen where there is one to
        // open (a camera run, the result screen); on the menus the next run start opens the full one.
        public void RequestCalibration()
        {
            if (settingsWindow != null && settingsWindow.IsOpen) { calibrationAsked = true; return; }
            if (!Pose.UsesCamera || hud.Loading || hud.Revealing) return;
            var state = Session.Flow.State;
            if (state == GameFlowState.Running) { if (runCalibrated) CalibrateRun(); }
            else if (state == GameFlowState.Result) hud.OpenCalibration();
            else calibratedStyle = PlayStyle.Keyboard;
        }
        // The classifier drops its baseline when the player is out of view longer than LostSeconds; in a camera run they are
        // measured again on the calibration screen once back in the picture (the pause screen hands over to it).
        private bool BaselineLost => Pose.UsesCamera && Pose.CameraLive && !Pose.Calibrated;
        private void CalibrateAfterLoss()
        {
            if (Session.Flow.State != GameFlowState.Running || !runCalibrated || hud.Loading || hud.Revealing || !BaselineLost || !Pose.LastFrame.HasPose) return;
            if (settingsWindow != null && settingsWindow.IsOpen) return;
            if (Session.Paused && PauseControl.Reason != PauseReason.LostTracking) return;
            CalibrateRun();
        }
        private bool WaitForCalibration()
        {
            if (runCalibrated) return false;
            runStartedAt = Time.realtimeSinceStartup;
            if (Calibration.Active && CameraWorking) return true;
            runCalibrated = true; calibrationAtStart = false; Calibration.Stop(); bannerSounded = goSounded = false; bannerNumber = 0; Pose.ResetCommands();
            return false;
        }
        private bool CameraWorking => Pose.UsesCamera && Pose.Status != PoseStatus.NoCamera && Pose.Status != PoseStatus.NoModel && Pose.Status != PoseStatus.Off;
        // The gate reads every frame of the run start or the result screen's 보정; it asks for the classifier's measurement
        // when its ring begins (not before: the baseline is taken inside the frame, standing still).
        private void TickCalibration(double now)
        {
            if (!Calibration.Active || hud.Loading || hud.Revealing || Session.Paused || settingsWindow != null && settingsWindow.IsOpen) return;
            var frame = Pose.UsesCamera && Pose.CameraLive ? Pose.LastFrame : null;
            if (Calibration.Update(frame, Pose.CalibrationProgress, Pose.Status == PoseStatus.Tracking, now)) Pose.Recalibrate();
            if (Calibration.Step == CalibrationStep.Ok) { calibratedStyle = Pose.Style; screenCalibration = Pose.Calibrations; }
            else if (Calibration.Left) LeaveCalibration();
        }
        // 돌아가기 on the calibration screen (the hand held on it, the mouse, the X held a second): the tutorial goes back to
        // its chapter screen, a run start to the play style screen, the result screen's 보정 to the result screen. One in
        // the middle of a run (보정 다시, R, back after a loss) pauses it, as Esc does there.
        public void LeaveCalibration()
        {
            Calibration.ClearLeave();
            if (hud.CalibrationOpen) { hud.CloseCalibration(); return; }
            if (Session.Flow.State != GameFlowState.Running || runCalibrated || !Calibration.Active || Session.Paused) return;
            if (Session.IsTutorial || calibrationAtStart)
            {
                bool tutorial = Session.IsTutorial; var style = player.Style;
                Calibration.Stop(); runCalibrated = true; calibrationAtStart = false;
                ExitToMenu();
                if (Session.Flow.State != GameFlowState.TitleIdle) return;
                if (tutorial) { player.Style = style; hud.ShowTutorialChoice(); }
                else hud.OpenSetup();
                return;
            }
            PauseControl.Toggle(Session);
        }

        // The result screen's 보정: the same screen, measured from scratch; it flies back to the result screen's camera corner.
        public void BeginCalibration() => OpenCalibrationScreen(false);
        private RunCalibrationState RunCalibration => runCalibrated || Session.Flow.State != GameFlowState.Running || hud.Loading ? RunCalibrationState.None
            : Calibration.Step == CalibrationStep.Ok ? RunCalibrationState.Done : RunCalibrationState.Measuring;
        // A beep on each of 3, 2, 1 and the go sound the moment the count reaches 0 (StartCount).
        private int bannerNumber;
        private void StartBannerSounds()
        {
            int n = StartCount.Number(StartBanner);
            if (n > 0 && n != bannerNumber) { bannerNumber = n; bannerSounded = true; audioPlayer.Countdown(false); }
            if (n == 0 && bannerSounded && !goSounded) { goSounded = true; audioPlayer.Countdown(true); }
        }
        private void OperatorKeys()
        {
            if (KeyboardGameInput.SettingsPressed) { if (settingsWindow != null && settingsWindow.IsOpen) settingsWindow.Close(true); else OpenSettings(); }
            if (KeyboardGameInput.OverlayPressed) { userSettings.PerformanceOverlay = !userSettings.PerformanceOverlay; ApplySettings(true); }
            if (settingsWindow != null && settingsWindow.IsOpen) return;
            // R opens the calibration screen (not while a guest types a name on the result screen).
            if (KeyboardGameInput.RecalibratePressed && !hud.MenuOpen && !(Session.Flow.State == GameFlowState.Result && hud.AsksGuestName)) RequestCalibration();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // F6: record the camera's joint coordinates for the recognition scorecard (never images).
            if (KeyboardGameInput.PoseRecordPressed) TogglePoseRecording();
            // Demo invincibility: the HUD shows a small "무적 모드 켜짐" note in the bottom-left corner while it is on; the log records each switch.
            if (KeyboardGameInput.InvinciblePressed) { Session.Invincible = !Session.Invincible; Debug.Log("Invincible " + (Session.Invincible ? "on" : "off")); }
            // F7: the operator ends the run as a capture now (invincible or not), so a demo run can be closed into the results.
            if (KeyboardGameInput.ForceCatchPressed && Session.ForceCatch()) Debug.Log("Run ended by the operator (F7).");
            // F8: the pose judgement values on screen (docs/BODY_TRACKING.md).
            if (KeyboardGameInput.PoseDebugPressed && poseDebug != null) poseDebug.Visible = !poseDebug.Visible;
#endif
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The F8 box: what the full-body judgement sees right now (body units are torso lengths).
        private string PoseDebugText()
        {
            if (!Pose.UsesCamera) return "F8 판정 표시: 카메라 방식에서만 나옵니다";
            var d = Pose.MotionDebug; var t = Pose.Tuning;
            string distance = Pose.Distance == DistanceState.TooClose ? "너무 가까움" : Pose.Distance == DistanceState.TooFar ? "너무 멂" : "좋음";
            if (Pose.Style != PlayStyle.FullBody) return string.Join("\n", "F8 판정 (상체)", "거리 " + distance, "무릎 각도와 몸 크기 판정은 전신 방식에서만 씁니다");
            if (Pose.Status != PoseStatus.Tracking) return string.Join("\n", "F8 판정 (전신)", "거리 " + distance, "상태 " + PoseStatusText.Korean(Pose.Status));
            string baseline = d.Rebasing ? "새 사람에 맞추는 중" : d.Following ? "가만히 서 있어 천천히 따라가는 중" : "고정 (움직이는 중)";
            return string.Join("\n",
                "F8 판정 (전신, 몸통 길이 단위)",
                "거리 " + distance + "   몸 크기 " + d.Size.ToString("0.00") + "배 (보정 대비)",
                "무릎 각도 " + d.KneeAngle.ToString("0") + "도   숙임 " + d.Drop.ToString("0.00") + " (선 " + t.CrouchDrop.ToString("0.00") + ", 무릎 " + t.CrouchKneeAngle.ToString("0") + "도 이하면 " + (t.CrouchDrop * t.CrouchKneeShare).ToString("0.00") + ")",
                "엉덩이 상승 " + d.HipRise.ToString("0.00") + " (선 " + d.JumpLine.ToString("0.00") + ")   상승 속도 " + d.RiseSpeed.ToString("0.0") + "/초 (점프 " + t.JumpTakeOffSpeed.ToString("0.0") + " 이상)",
                "크기 변화 " + (d.SizeChange * 100).ToString("0") + "% (점프는 " + (t.JumpSizeChange * 100).ToString("0") + "% 이하)   지평선 " + d.Horizon.ToString("0.00"),
                "기준 " + baseline + (d.LegsInView ? "" : "   다리 안 보임 (걸음, 점프, 숙이기 안 셈)"));
        }
#endif
        internal HUDPresenter Hud => hud;
        internal RankRace Race => Results.Race;
        // Recordings go to <persistent data>/PoseRecordings; copy them (with filled-in labels) to Tools/QA/PoseRecordings/team.
        public static string PoseRecordingFolder => System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "PoseRecordings");
        private void TogglePoseRecording()
        {
            if (Pose.Recording) { string path = Pose.StopRecording(); Debug.Log("Pose recording saved: " + path + " (" + Pose.RecordedFrames + " frames)"); return; }
            if (!BuildInfo.DevelopmentTools || !Pose.UsesCamera) return;
            string name = Pose.StartRecording(PoseRecordingFolder);
            if (name != null) Debug.Log("Pose recording started: " + name);
        }
        // Development builds can keep player data in another folder (--mongscape-data <dir>) for captures and tests.
        // The result's body axes from the pose (BodyLog): each crouch's depth, knee lifts on the stairs (upper body: arm pulls
        // and swings), and the pace on foot outside the cart and the stairs.
        private void ObserveBody(double clock, float dt)
        {
            var body = Session.Body; var seen = Pose.MotionDebug;
            bool stairs = OnOrBeforeStairs();
            bool first = bodySteps < 0;
            bool knee = !first && Pose.LastKneeStepTime > bodyKneeAt, step = !first && Pose.StepCount > bodySteps;
            bodyKneeAt = Pose.LastKneeStepTime; bodySteps = Pose.StepCount;
            body.Crouch(Pose.Reading.Crouch, seen.Drop);
            if (Pose.Style == PlayStyle.UpperBody) body.Limb(clock, step || knee && stairs, seen.ArmSize);
            else body.Limb(clock, knee && stairs, seen.KneeLift);
            if (!Session.Runner.Riding && !stairs) body.Foot(dt, Pose.CadenceStage, Pose.StepsPerMinute);
        }
        // On foot on a stair chunk, or within 3 m of one (people start lifting their knees a little early).
        // The step signal by the camera window (exhibition 2026-12-03): what counts a step right now, and whether the run uses
        // steps at all (camera styles, the keyboard's F and J; never on the cart).
        private readonly StepFeedback stepSignal = new StepFeedback();
        private bool stepSignalOn;
        private void TickStepSignal()
        {
            var runner = Session.Runner;
            bool stairs = RouteSurface.IsStair(RouteSurface.TypeAt(RouteSurface.SequenceAt(runner.Z)));
            bool upper = player.Style == PlayStyle.UpperBody;
            stepSignalOn = cadenceRun && !runner.Riding && (keyRun || Pose.UsesCamera);
            double now = Time.realtimeSinceStartupAsDouble; stepSignal.Tuning = Settings != null ? Settings.Motion : null;
            if (stairs) stepSignal.Observe(now, keyRun ? StepIcon.StairKey : upper ? StepIcon.Arm : StepIcon.Knee, runner.KneeSteps);
            else if (keyRun) stepSignal.Observe(now, StepIcon.Keys, keySteps.Count, keySteps.LastKey);
            else stepSignal.Observe(now, upper ? StepIcon.Arm : StepIcon.Foot, Pose.StepCount);
        }
        private bool OnOrBeforeStairs()
        {
            var runner = Session.Runner; if (runner.Riding) return false;
            return RouteSurface.IsStair(RouteSurface.TypeAt(RouteSurface.SequenceAt(runner.Z)))
                || RouteSurface.IsStair(RouteSurface.TypeAt(RouteSurface.SequenceAt(runner.Z + 3f)));
        }
        private static string DataRoot()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = System.Environment.GetCommandLineArgs(); int at = System.Array.IndexOf(args, "--mongscape-data");
            if (at >= 0 && at + 1 < args.Length) return args[at + 1];
#endif
            return null;
        }
        public void TickInput()
        {
            keyboard.Poll();
            if(hud.Loading||hud.Revealing||(settingsWindow!=null&&settingsWindow.IsOpen)){keyboard.Clear();poseInput.Clear();return;}
            router.Tick();
            if (Session.Flow.State == GameFlowState.TitleIdle && !hud.BlocksStart && KeyboardGameInput.StartPressed) OpenLogin();
        }
        private void LateUpdate()
        {
            if (Session != null && (Session.Flow.State == GameFlowState.Running || Session.Flow.State == GameFlowState.Caught))
            {
                if(Session.Flow.State==GameFlowState.Caught&&Session.Reason!=CaptureReason.BrokenRail)Capture.ApplyCamera(CameraRig);
                else if(Session.Runner.Riding)CameraRig.FollowCart(Hero.Head,Time.deltaTime,-Session.Runner.CartLean*12);
                else
                {
                    stairFx.Tick(Time.deltaTime,StairCameraFx.OnStairChunk(Session.Runner),Session.Runner.KneeSteps);
                    if(stairFx.Stepped&&audioPlayer!=null)audioPlayer.Footstep();
                    CameraRig.Follow(Hero.Head,Session.Runner.Crouching,Time.deltaTime,Session.Runner.Slowing?Mathf.Sin(Time.time*12)*2:0,stairFx.Pitch,stairFx.Bob);
                }
            }
        }
        private void StateChanged(GameFlowState state)
        {
            if (state == GameFlowState.Running) { runFade = 0; poseInput.Clear(); Pose.ResetCommands(); runStartedAt = Time.realtimeSinceStartup; bannerSounded = goSounded = false; bannerNumber = 0; }
            if (state == GameFlowState.Caught)
            {
                caughtTime = 0; Hero.Play("AN_Monkey_Caught");
                // One capture for every chaser (owner 2026-11-30): look back, the chaser leaps, the view falls (ChaserCaptureSequence).
                if(Session.Reason!=CaptureReason.BrokenRail)
                {
                    Capture.Begin(Session.CaughtBy, CameraRig.OutputPose(), zoo);
                }
                if (dust != null) dust.Stop();
                caughtAt = Time.realtimeSinceStartup;
            }
            if (state == GameFlowState.Result)
            {
                Time.timeScale = 1;
                var args=System.Environment.GetCommandLineArgs();
                bool tooling=System.Array.IndexOf(args,"--mongscape-capture")>=0||System.Array.IndexOf(args,"--mongscape-smoke")>=0
                    ||System.Array.IndexOf(args,"--mongscape-review")>=0||System.Array.IndexOf(args,"--mongscape-tests")>=0
                    ||System.Array.IndexOf(args,"--mongscape-uicapture")>=0;
                Results.Clear();
                if(!tooling&&playerRun) RecordFinishedRun();
            }
        }
        // The run that just ended: see RunResults.
        public void RecordFinishedRun() => Results.Record(Session, player.Style, kindSeconds);
        private string ExerciseOwner => Account.IsMember ? Account.Id : "";
        private void ResetBigMoves()
        {
            seenBigJumps = Pose.BigJumps; seenBigKnees = Pose.BigKnees; seenBigLanes = Pose.BigLanes;
            wasDeep = false; bigUntil = -10; deepSince = -10;
        }
        // Each new big movement gets its in-game effect once (a coin when the matching hazard is close) and counts +1 MET for a
        // second. Keyboard play never has big movements.
        private void TickBigMoves()
        {
            double clock = Time.realtimeSinceStartupAsDouble;
            bool camera = Pose.UsesCamera && Pose.Tracking;
            var reading = Pose.Reading;
            bool bigJump = Pose.BigJumps > seenBigJumps, bigKnee = Pose.BigKnees > seenBigKnees, bigLane = Pose.BigLanes > seenBigLanes;
            seenBigJumps = Pose.BigJumps; seenBigKnees = Pose.BigKnees; seenBigLanes = Pose.BigLanes;
            bool deep = camera && reading.CrouchDeep, deepStart = deep && !wasDeep;
            wasDeep = deep;
            if (!camera) return;
            if (bigJump && Session.Big(RunSession.BigMove.Jump)) bigUntil = clock + 1;
            // Held deep is resting after a moment: no longer sliding on, no +1 MET (QA 2026-11-25).
            if (deepStart) deepSince = clock;
            if (deep && MoveTally.Fresh(deepSince, clock)) { Session.Runner.DeepSlide(); bigUntil = System.Math.Max(bigUntil, clock + .3); }
            if (deepStart && Session.Big(RunSession.BigMove.Crouch)) bigUntil = clock + 1;
            if (bigKnee && Session.Big(RunSession.BigMove.Knee)) bigUntil = clock + 1;
            if (bigLane && Session.Big(RunSession.BigMove.Lane)) bigUntil = clock + 1;
        }
        public void Retry()
        {
            if (!Session.Flow.Transition(GameFlowState.Retry)) return;
            Capture.ResetSequence();
            guardDistance=15; Session.IsTutorial=false; Tutorial.End();
            Session.Reset(); keyboard.Clear(); poseInput.Clear(); Map.Reset(); Intro.ResetSequence();
            Time.timeScale=1; hud.CloseSetup();
            if (dust != null) dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (hit != null) hit.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            previousStumble = false; runFade = caughtTime = 0; hud.Fade = 1;
            Session.Flow.Transition(GameFlowState.TitleIdle);
        }
        // "다시 하기": the same player runs again with the same settings.
        public void RetrySamePlayer()
        {
            bool again = playerRun; var profile = player;
            Retry();
            // An expired member goes to the login gate (next frame) instead of another run.
            if (again && !Accounts.ExpiryPending) StartPlayerRun(profile);
        }
        // "메인으로" from the result or pause screen; a paused run ends without a record.
        public void ExitToMenu()
        {
            if (Session.Paused) { Session.Paused = false; Time.timeScale = 1; }
            PauseControl.Clear();
            playerRun = false;
            Retry();
            Results = new RunResults(Accounts, () => Store);
            player = Account.Profile.Clone();
            OpenMainMenu();
        }
        private void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            UnityEngine.Application.Quit();
#endif
        }
        // Members are signed out when the game closes; the request is not awaited.
        private void OnApplicationQuit() => Accounts?.LogoutOnQuit();
        private void OnDestroy() { GesturePointer.Reset(); Time.timeScale=1; graphics?.Dispose(); Pose?.Dispose(); RouteSurface.UsePlan(null); KeyboardGameInput.SetTextInput(false); Accounts?.ClearPortrait(); }

        // Tests and tools: another account server (or a fake), another PC store and a face capture without a webcam. Call on the title screen.
        public void UseAccountServices(IAccountGateway accountGateway, PlayerProgressStore store = null, System.Action<System.Action<string[]>> faces = null)
        {
            Accounts.UseServices(accountGateway, faces);
            if (store != null) Store = store;
        }
        // Items placed on the map: what the run's traits unlock (none for guests and in the tutorial).
        public System.Collections.Generic.List<ItemKind> RunItems() => Session != null && Session.IsTutorial ? new System.Collections.Generic.List<ItemKind>() : Account.RunItems();
    }
}

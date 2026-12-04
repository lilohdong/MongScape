using System;
using System.Collections;
using System.IO;
using Mongscape.Application;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Infrastructure;
using Mongscape.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Mongscape.Tests
{
    // Buttons the hand cursor must press (owner 2026-12-04: the tutorial's end screen took no hand clicks; IMGUI passes do not
    // run in batch-mode tests, so these screens hold their buttons through GesturePointer.Dwell from Update): a fake webcam
    // gives an upper body with one hand raised; the hand is steered until the real cursor (GesturePointer, fed by the
    // bootstrap from the pose input) rests on the button, then held there for the 1.2 s dwell.
    public sealed class HandPointerPlayModeTests
    {
        private string root;
        private GameBootstrap game;
        private HUDPresenter hud;
        private Func<PoseCameraOptions, IPoseEstimator> realFactory;
        private static HandCamera camera;

        [SetUp]
        public void Setup()
        {
            root = Path.Combine(Path.GetTempPath(), "mongscape-hand-" + Guid.NewGuid().ToString("N"));
            realFactory = PoseEstimatorRegistry.Factory;
            camera = new HandCamera();
            PoseEstimatorRegistry.Factory = _ => camera;
        }
        [TearDown]
        public void Teardown()
        {
            PoseEstimatorRegistry.Factory = realFactory; Time.timeScale = 1;
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [UnityTest]
        public IEnumerator TheTutorialEndScreensTakeTheHandCursor()
        {
            yield return SceneManager.LoadSceneAsync("GameScene"); yield return null;
            game = Object.FindFirstObjectByType<GameBootstrap>(); hud = game.GetComponent<HUDPresenter>();
            var fake = new FakeAccountGateway();
            game.UseAccountServices(fake, new PlayerProgressStore(root));
            game.Account.SignInMember(fake.Profile, "fake-token");
            ((IHudData)game).PreviewStyle(PlayStyle.UpperBody);
            game.OpenMainMenu(); hud.SelectMenu(MenuAction.Tutorial);
            hud.ChooseTutorial(TutorialChoice.Start, PlayStyle.UpperBody, TutorialChapter.Basics);
            // Chapters 1 and 2 go on with 다음 장; chapter 3's end screen has only 메뉴.
            foreach (var chapter in new[] { TutorialChapter.Basics, TutorialChapter.Zoo, TutorialChapter.Prison })
            {
                yield return EndScreen(chapter);
                bool last = chapter == TutorialChapter.Prison;
                Assert.AreEqual(last ? (TutorialChapter?)null : chapter + 1, game.Tutorial.NextChapter);
                yield return Point(last ? TutorialDirector.EndOnlyMenuRect : TutorialDirector.EndNextRect, () => !game.Tutorial.EndOpen);
                Assert.IsFalse(game.Tutorial.EndOpen, chapter + ": the button took the hand and the end screen closed");
            }
            float deadline = Time.realtimeSinceStartup + 10;
            while ((game.IsLoading || game.Session.Flow.State != GameFlowState.TitleIdle) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreEqual(GameFlowState.TitleIdle, game.Session.Flow.State, "메뉴 went back to the menu");
        }

        [UnityTest]
        public IEnumerator TheNewMenuAndResultButtonsTakeTheHandCursor()
        {
            yield return SceneManager.LoadSceneAsync("GameScene"); yield return null;
            game = Object.FindFirstObjectByType<GameBootstrap>(); hud = game.GetComponent<HUDPresenter>();
            var fake = new FakeAccountGateway();
            game.UseAccountServices(fake, new PlayerProgressStore(root));
            game.Account.SignInMember(fake.Profile, "fake-token");
            ((IHudData)game).PreviewStyle(PlayStyle.UpperBody);
            // The menus run the camera only while one is plugged in (the bootstrap's device scan): this one is.
            var detected = typeof(GameBootstrap).GetField("cameraDetected", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Action plugged = () => detected.SetValue(game, true);
            plugged();

            // The play mode screen's 쉬움 (easy judging, PR #74).
            game.OpenMainMenu(); hud.ShowPage(MenuPage.Setup);
            for (int i = 0; i < 5; i++) { plugged(); yield return null; }
            var data = (IHudData)game; data.Judging = Judging.Normal;
            var play = hud.PlayView.Gestures;
            yield return Point(() => play.GuiRect(hud.PlayView.JudgingButton(Judging.Easy)), () => data.Judging == Judging.Easy, () => { plugged(); play.Hold(); });
            Assert.AreEqual(Judging.Easy, data.Judging, "쉬움 took the hand");
            data.Judging = Judging.Normal;

            // The result screen (camera style): the calorie cell, 더보기 and its 지표 설명 (PR #75).
            game.StartIntro(); for (int i = 0; i < 82; i++) game.Intro.Tick(.1f);
            game.Session.Flow.Transition(GameFlowState.Caught); game.Session.Flow.Transition(GameFlowState.Result);
            game.RecordFinishedRun(); hud.OpenResult();
            for (int i = 0; i < 5; i++) { plugged(); yield return null; }
            var result = hud.Result; var buttons = result.Gestures; var frame = result.Root.Frame;
            Action hold = () => { plugged(); buttons.Hold(); };
            yield return Point(() => buttons.GuiRect(frame.Q<VisualElement>("button-kcal")), () => result.InfoOpen, hold);
            Assert.IsTrue(result.InfoOpen, "the calorie cell took the hand");
            result.CloseWindow();
            yield return Point(() => buttons.GuiRect(frame.Q<VisualElement>("button-더보기")), () => result.MoreOpen, hold);
            Assert.IsTrue(result.MoreOpen, "더보기 took the hand");
            yield return Point(() => buttons.GuiRect(frame.Q<VisualElement>("button-explain")), () => result.ExplainOpen, hold);
            Assert.IsTrue(result.ExplainOpen, "지표 설명 inside the open window took the hand");
            result.CloseWindow();
        }

        // Owner 2026-12-04: the X pause works in every tutorial step (it worked only in the pause lesson), and the tutorial's
        // pause screen ends the tutorial by hand. The full body first, then the upper body: a middle step (the rescue), the
        // fake arms crossed for a second, the pause, then the hand held on 튜토리얼 그만하기 goes to the menu unsaved.
        [UnityTest] public IEnumerator TheFullBodyTutorialPausesOnTheXAndQuitsByHand() => XPauseAndQuit(PlayStyle.FullBody);
        [UnityTest] public IEnumerator TheUpperBodyTutorialPausesOnTheXAndQuitsByHand() => XPauseAndQuit(PlayStyle.UpperBody);
        private IEnumerator XPauseAndQuit(PlayStyle style)
        {
            // The full body stands back: head to feet in the picture.
            if (style == PlayStyle.FullBody) camera.Frame(.5f, .2f);
            yield return SceneManager.LoadSceneAsync("GameScene"); yield return null;
            game = Object.FindFirstObjectByType<GameBootstrap>(); hud = game.GetComponent<HUDPresenter>();
            var fake = new FakeAccountGateway(); var store = new PlayerProgressStore(root);
            game.UseAccountServices(fake, store);
            game.Account.SignInMember(fake.Profile, "fake-token");
            ((IHudData)game).PreviewStyle(style);
            game.OpenMainMenu(); hud.SelectMenu(MenuAction.Tutorial);
            hud.ChooseTutorial(TutorialChoice.Start, style, TutorialChapter.Basics);
            float deadline = Time.realtimeSinceStartup + 40;
            while ((game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || !game.Tutorial.Active || game.Calibration.Active) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(game.Tutorial.Active && !game.Calibration.Active, style + ": the camera tutorial runs after its calibration");
            Assert.AreEqual(style, game.Tutorial.Script.Style);
            game.Tutorial.SkipToForTests(TutorialStep.Rescue);
            // The run's 3, 2, 1 first: no pause under it.
            deadline = Time.realtimeSinceStartup + 10;
            while (!game.Tutorial.PauseGestureOpen && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(game.Tutorial.PauseGestureOpen, style + ": the X pause is open in the rescue step");
            Assert.AreEqual(TutorialStep.Rescue, game.Tutorial.Script.Current);

            // The X held: the ring fills, and after a second the run pauses by the gesture.
            camera.Cross = true;
            float crossedAt = Time.realtimeSinceStartup, ring = 0;
            deadline = crossedAt + 4;
            while (!game.Session.Paused && Time.realtimeSinceStartup < deadline) { ring = Mathf.Max(ring, game.PauseControl.GestureProgress); yield return null; }
            camera.Cross = false;
            Assert.IsTrue(game.Session.Paused, style + ": the X paused the tutorial");
            Assert.AreEqual(PauseReason.Gesture, game.PauseControl.Reason);
            Assert.Greater(ring, .5f, "the progress ring filled while the X was held");
            Assert.GreaterOrEqual(Time.realtimeSinceStartup - crossedAt, (float)PauseFlow.GestureHold - .1f, "after the one-second hold");
            Assert.AreEqual(TutorialStep.Rescue, game.Tutorial.Script.Current, "the step neither passed nor failed");
            yield return null; yield return null;
            var pause = hud.Pause;
            Assert.IsTrue(pause.TutorialButtons, "the tutorial's pause buttons");
            Assert.AreEqual(DisplayStyle.Flex, pause.TutorialQuitButton.resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.None, pause.Root.Frame.Q<VisualElement>("button-메인").resolvedStyle.display, "the run's 메인 is not on the tutorial's pause screen");
            Assert.AreEqual(PauseView.TutorialButtonHeight, pause.TutorialQuitButton.resolvedStyle.height, 1f);
            var frame = pause.Root.Frame;
            Assert.AreEqual(PauseView.TutorialButtonGap, frame.WorldToLocal(pause.TutorialQuitButton.worldBound).xMin - frame.WorldToLocal(pause.TutorialResumeButton.worldBound).xMax, 2f, "72 apart (1080p frame)");

            // The hand held on 튜토리얼 그만하기: back to the menu, the chapter not saved.
            yield return Point(() => pause.Gestures.GuiRect(pause.TutorialQuitButton), () => !game.Session.Paused, () => pause.Gestures.Hold());
            deadline = Time.realtimeSinceStartup + 10;
            while ((game.IsLoading || game.Session.Flow.State != GameFlowState.TitleIdle) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreEqual(GameFlowState.TitleIdle, game.Session.Flow.State, style + ": 튜토리얼 그만하기 went back to the menu");
            Assert.IsFalse(game.Tutorial.Active);
            Assert.AreEqual(0, store.TutorialChapters(game.Account.Id), "a chapter left half way is not saved");
        }

        // Owner 2026-12-04 (pre.4, a real webcam): the calibration screen took no hand, so sitting at a desk (the legs out of
        // the picture: the full body never finishes) only Esc left it. 돌아가기 at its bottom right, the hand held on it 1.5 s:
        // the tutorial goes back to its chapter screen, a run start to the play style screen, the result screen's 보정 to the
        // result screen. The fake body sits (the default frame), so none of these screens can finish by themselves.
        [UnityTest]
        public IEnumerator TheCalibrationScreensLeaveByHand()
        {
            yield return SceneManager.LoadSceneAsync("GameScene"); yield return null;
            game = Object.FindFirstObjectByType<GameBootstrap>(); hud = game.GetComponent<HUDPresenter>();
            var fake = new FakeAccountGateway();
            game.UseAccountServices(fake, new PlayerProgressStore(root));
            game.Account.SignInMember(fake.Profile, "fake-token");
            var data = (IHudData)game;
            data.PreviewStyle(PlayStyle.FullBody);
            var view = hud.Calibration;
            Func<Rect> leave = () => view.Gestures.GuiRect(view.LeaveButton);

            // The tutorial: back to the chapter screen.
            game.OpenMainMenu(); hud.SelectMenu(MenuAction.Tutorial);
            hud.ChooseTutorial(TutorialChoice.Start, PlayStyle.FullBody, TutorialChapter.Basics);
            yield return CalibrationOpen("tutorial");
            Assert.IsTrue(game.Tutorial.Active);
            yield return Point(leave, () => game.Session.Flow.State == GameFlowState.TitleIdle, null, CalibrationGate.LeaveSeconds);
            Assert.AreEqual(MenuPage.TutorialOffer, hud.Page, "the tutorial went back to its chapter screen");
            Assert.IsFalse(game.Tutorial.Active); Assert.IsFalse(game.Calibration.Active);
            Assert.AreEqual(PlayStyle.FullBody, data.Player.Style, "the chosen style stays");

            // A run start: back to the play style screen.
            for (int i = 0; i < 5; i++) yield return null;
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = PlayStyle.FullBody });
            yield return CalibrationOpen("run start");
            Assert.IsFalse(game.Tutorial.Active);
            // Here as if 20 s had gone by: the lit, pulsing 돌아가기 still takes the hand.
            game.Calibration.PreviewSince(Time.realtimeSinceStartupAsDouble - CalibrationGate.StuckSeconds - 1);
            // The distance call holds DistanceHoldSeconds before it shows.
            float wait = Time.realtimeSinceStartup + (float)CalibrationGate.DistanceHoldSeconds + .2f;
            while (Time.realtimeSinceStartup < wait) yield return null;
            Assert.IsTrue(game.Calibration.Stuck(Time.realtimeSinceStartupAsDouble), "stuck: step " + game.Calibration.Step + ", active " + game.Calibration.Active + ", now " + Time.realtimeSinceStartupAsDouble);
            Assert.AreEqual(CalibrationProblem.TooClose, game.Calibration.Problem, "sitting, the feet under the picture: too close");
            yield return Point(leave, () => game.Session.Flow.State == GameFlowState.TitleIdle, null, CalibrationGate.LeaveSeconds);
            Assert.AreEqual(MenuPage.Setup, hud.Page, "the run start went back to the play style screen");
            Assert.IsFalse(game.Calibration.Active);

            // The result screen's 보정: back to the result screen.
            for (int i = 0; i < 5; i++) yield return null;
            data.PreviewStyle(PlayStyle.FullBody);
            game.StartIntro(); for (int i = 0; i < 82; i++) game.Intro.Tick(.1f);
            game.Session.Flow.Transition(GameFlowState.Caught); game.Session.Flow.Transition(GameFlowState.Result);
            game.RecordFinishedRun(); hud.OpenResult();
            for (int i = 0; i < 5; i++) yield return null;
            hud.OpenCalibration();
            Assert.IsTrue(hud.CalibrationOpen, "the result screen's 보정 is open");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsTrue(view.Root.Visible, "the calibration screen shows over the result screen");
            yield return Point(leave, () => !hud.CalibrationOpen, null, CalibrationGate.LeaveSeconds);
            Assert.AreEqual(GameFlowState.Result, game.Session.Flow.State);
            Assert.IsFalse(game.Calibration.Active);
            yield return null; yield return null;
            Assert.IsTrue(hud.Result.Root.Visible, "the result screen is back");
        }

        // The pause gesture leaves it too: the X held a second (not sooner) on the tutorial's calibration screen.
        [UnityTest]
        public IEnumerator TheXHeldASecondLeavesTheCalibrationScreen()
        {
            yield return SceneManager.LoadSceneAsync("GameScene"); yield return null;
            game = Object.FindFirstObjectByType<GameBootstrap>(); hud = game.GetComponent<HUDPresenter>();
            var fake = new FakeAccountGateway();
            game.UseAccountServices(fake, new PlayerProgressStore(root));
            game.Account.SignInMember(fake.Profile, "fake-token");
            ((IHudData)game).PreviewStyle(PlayStyle.FullBody);
            game.OpenMainMenu(); hud.SelectMenu(MenuAction.Tutorial);
            hud.ChooseTutorial(TutorialChoice.Start, PlayStyle.FullBody, TutorialChapter.Basics);
            yield return CalibrationOpen("tutorial");
            camera.Cross = true;
            float crossedAt = Time.realtimeSinceStartup, fill = 0, deadline = crossedAt + 5;
            while (game.Session.Flow.State != GameFlowState.TitleIdle && Time.realtimeSinceStartup < deadline) { fill = Mathf.Max(fill, game.Calibration.CrossProgress); yield return null; }
            float took = Time.realtimeSinceStartup - crossedAt;
            camera.Cross = false;
            Assert.AreEqual(GameFlowState.TitleIdle, game.Session.Flow.State, "the X left the calibration screen");
            Assert.AreEqual(MenuPage.TutorialOffer, hud.Page);
            Assert.GreaterOrEqual(took, (float)CalibrationGate.CrossSeconds - .1f, "after the one-second hold");
            Assert.Greater(fill, .5f, "the X's fill ran along 돌아가기");
        }

        // A camera run or tutorial on its calibration screen, still measuring.
        private IEnumerator CalibrationOpen(string what)
        {
            float deadline = Time.realtimeSinceStartup + 40;
            var data = (IHudData)game;
            while ((game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.Measuring) && Time.realtimeSinceStartup < deadline) yield return null;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(RunCalibrationState.Measuring, data.RunCalibration, what + ": the calibration screen is open");
            Assert.IsTrue(hud.Calibration.Root.Visible, what + ": and shown");
            Assert.AreEqual(DisplayStyle.Flex, hud.Calibration.LeaveButton.resolvedStyle.display, what + ": with 돌아가기");
            Assert.AreEqual(120f, hud.Calibration.LeaveButton.resolvedStyle.height, 1f, what + ": 120 high (1080p frame)");
            Assert.IsFalse(GesturePointer.Visible, what + ": the arms down show no hand cursor");
        }

        // The chapter runs (loading, then the calibration screen measures the still fake body), every step is passed and its
        // end screen opens.
        private IEnumerator EndScreen(TutorialChapter chapter)
        {
            float deadline = Time.realtimeSinceStartup + 40;
            while ((game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || !game.Tutorial.Active || game.Calibration.Active) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(game.Tutorial.Active && !game.Calibration.Active, chapter + ": the camera tutorial runs after its calibration");
            Assert.AreEqual(chapter, game.Tutorial.Script.Chapter); Assert.AreEqual(PlayStyle.UpperBody, game.Tutorial.Script.Style);
            game.Tutorial.PassAllForTests();
            deadline = Time.realtimeSinceStartup + 5;
            while (!game.Tutorial.EndOpen && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(game.Tutorial.EndOpen, chapter + ": the end screen is open");
        }

        // Steers the raised hand until the cursor is inside the target (1280x720 plane) and holds it there until pressed();
        // the press comes after the 1.2 s hold, not before.
        private IEnumerator Point(Rect fixedTarget, Func<bool> pressed, Action each = null) => Point(() => fixedTarget, pressed, each);
        // hold: the button's own dwell (the calibration screen's 돌아가기 holds 1.5 s).
        // The target read every frame (a UI Toolkit button has its rect once its panel is laid out).
        private IEnumerator Point(Func<Rect> where, Func<bool> pressed, Action each = null, double hold = GestureDwell.ClickSeconds)
        {
            var target = where();
            camera.Hand = true;
            float deadline = Time.realtimeSinceStartup + 8, inside = -1; bool seen = false;
            while (Time.realtimeSinceStartup < deadline && !pressed())
            {
                target = where();
                if (GesturePointer.Visible && target.width > 0)
                {
                    seen = true;
                    var error = target.center - GesturePointer.Position;
                    // The first entry: a hold cannot start before it (the dwell then keeps the button through a small edge margin).
                    if (target.Contains(GesturePointer.Position) && inside < 0) inside = Time.realtimeSinceStartup;
                    // Cursor units per image unit (HandMenuPointer: x over 2.8 shoulder spans, y over 2.1 of them).
                    camera.WristX += error.x / 1280f * (2.8f * camera.ShoulderSpanX) * .5f;
                    camera.WristY += error.y / 720f * (2.1f * camera.ShoulderSpanY) * .5f;
                }
                each?.Invoke();
                yield return null;
            }
            camera.Hand = false;
            Assert.IsTrue(seen, "the hand cursor shows");
            Assert.IsTrue(pressed(), "pressed by the hand (target " + target + ", cursor " + GesturePointer.Position + ", inside since " + (inside < 0 ? "never" : (Time.realtimeSinceStartup - inside).ToString("0.0") + " s") + ")");
            Assert.GreaterOrEqual(Time.realtimeSinceStartup - inside, (float)hold - .15f, "after the hold");
        }

        // An upper body facing the camera (sitting at a desk, shoulders in the middle of the picture), one hand raised; or the
        // whole body further back (Frame). Cross: both arms crossed in front of the chest (the X pause).
        private sealed class HandCamera : IPoseEstimator
        {
            public const float Aspect = 16f / 9f, Cx = .5f;
            public float Scale = 1f, Cy = .5f;
            public float ShoulderSpanX => .36f * Scale / Aspect;
            public float ShoulderSpanY => .36f * Scale;
            public bool Hand, Cross;
            public float WristX, WristY;
            public HandCamera() => Frame(1f, .5f);
            public void Frame(float scale, float shouldersY) { Scale = scale; Cy = shouldersY; WristX = Cx + .3f * Scale / Aspect; WristY = Cy - .05f * Scale; }
            private bool running; private double now, last = -1;
            public PoseStatus Status => running ? PoseStatus.Tracking : PoseStatus.Off;
            public string Message => "";
            public Texture CameraTexture => null;
            public string Diagnostics => "hand camera";
            public void Start() => running = true;
            public void Stop() => running = false;
            public void Dispose() => running = false;
            public void Tick(double time) => now = time;
            public bool TryTakeFrame(PoseFrame f)
            {
                if (!running || now - last < 1 / 30.0) return false;
                last = now;
                f.HasPose = true; f.Time = now; f.Aspect = Aspect; f.ObjectScale = .6f;
                // Metres from the shoulder centre (x to the player's right, y down).
                void P(int i, float x, float y) { float X = Cx + x * Scale / Aspect, Y = Cy + y * Scale; f.Points[i] = new PoseLandmark { X = X, Y = Y, Visibility = X >= 0 && X <= 1 && Y >= 0 && Y <= 1 ? .95f : .1f }; }
                P(0, 0, -.22f); P(1, -.02f, -.25f); P(2, -.035f, -.25f); P(3, -.05f, -.25f); P(4, .02f, -.25f); P(5, .035f, -.25f); P(6, .05f, -.25f);
                P(7, -.075f, -.23f); P(8, .075f, -.23f); P(9, -.025f, -.19f); P(10, .025f, -.19f);
                P(11, -.18f, 0); P(12, .18f, 0);
                P(13, -.2f, .28f); P(15, -.21f, .53f); P(17, -.23f, .58f); P(19, -.21f, .59f); P(21, -.19f, .57f);
                P(14, .2f, .28f); P(16, .21f, .53f); P(18, .23f, .58f); P(20, .21f, .59f); P(22, .19f, .57f);
                P(23, -.10f, .52f); P(24, .10f, .52f); P(25, -.10f, .97f); P(26, .10f, .97f); P(27, -.10f, 1.40f); P(28, .10f, 1.40f);
                P(29, -.11f, 1.43f); P(30, .11f, 1.43f); P(31, -.08f, 1.47f); P(32, .08f, 1.47f);
                if (Cross)
                {
                    // The wrists swapped past each other in front of the chest, the elbows out under the shoulders.
                    P(13, -.13f, .2f); P(14, .13f, .2f); P(15, .07f, .17f); P(16, -.07f, .17f);
                    P(17, .09f, .14f); P(19, .08f, .13f); P(21, .07f, .14f); P(18, -.09f, .14f); P(20, -.08f, .13f); P(22, -.07f, .14f);
                }
                if (Hand)
                {
                    // The raised right hand: the wrist where it is steered, the elbow between it and the shoulder.
                    var sh = f.Points[12];
                    f.Points[16] = new PoseLandmark { X = WristX, Y = WristY, Visibility = .95f };
                    f.Points[14] = new PoseLandmark { X = (WristX + sh.X) * .5f, Y = (WristY + sh.Y) * .5f + .08f, Visibility = .95f };
                    for (int i = 18; i <= 22; i += 2) f.Points[i] = new PoseLandmark { X = WristX, Y = WristY - .03f, Visibility = .9f };
                }
                return true;
            }
        }
    }
}

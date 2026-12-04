#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mongscape.Application;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Presentation;
using UnityEngine;

namespace Mongscape.DevTools
{
    // --mongscape-xpause-shots full|upper (with --mongscape-fake-camera, --mongscape-review-output <dir>,
    // --mongscape-audit-size WxH): the X pause in the middle of a tutorial (owner 2026-12-04). The basics chapter on the
    // fake webcam, the crouch lesson: the X held (its ring filling), the tutorial's pause screen, the hand cursor held on
    // 튜토리얼 그만하기 (drawn over the panel), the menu after it; then the pause lesson with its new line.
    // xpause-shots.txt lists each shot with the state.
    public sealed class RuntimeXPauseShots : MonoBehaviour
    {
        private GameBootstrap game; private HUDPresenter hud; private string output; private PlayStyle style; private float began; private bool done;
        private readonly List<string> lines = new List<string>();
        private string failure;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-xpause-shots");
            if (at < 0) return;
            var tool = new GameObject("X pause shots").AddComponent<RuntimeXPauseShots>();
            tool.style = at + 1 < a.Length && a[at + 1] == "upper" ? PlayStyle.UpperBody : PlayStyle.FullBody;
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "XPauseShots");
            Directory.CreateDirectory(output);
            UnityEngine.Application.logMessageReceived += Log;
        }
        private void Log(string message, string stack, LogType type) { if (type == LogType.Exception && failure == null) failure = message; }
        private void OnDestroy() { UnityEngine.Application.logMessageReceived -= Log; }

        private IEnumerator Start()
        {
            yield return null; game = FindFirstObjectByType<GameBootstrap>(); hud = game.GetComponent<HUDPresenter>();
            yield return new WaitUntil(() => game.Session != null && game.Session.Flow.State == GameFlowState.TitleIdle);
            var settings = ((ISettingsHost)game).Settings; settings.Fullscreen = false; settings.PerformanceOverlay = false; settings.AutoPerformance = false;
            settings.MusicVolume = settings.EffectsVolume = 0; game.ApplySettings(false);
            var a = Environment.GetCommandLineArgs(); int sz = Array.IndexOf(a, "--mongscape-audit-size");
            var wh = sz >= 0 && sz + 1 < a.Length ? a[sz + 1].Split('x') : new[] { "1920", "1080" };
            Screen.SetResolution(int.Parse(wh[0]), int.Parse(wh[1]), false);
            yield return new WaitForSecondsRealtime(1.5f);
            Debug.Log("XPAUSE_SHOTS size " + Screen.width + "x" + Screen.height + " style " + style);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            game.Account.SignInMember(new AccountProfile { id = "xpause-review", name = "탈옥왕", weight = 65, style = (int)style, goal = 180, unlocked = new int[0] }, "synthetic-review");
            yield return Run();
            File.WriteAllLines(Path.Combine(output, "xpause-shots.txt"), lines);
            Finish(failure);
        }

        private void Place()
        {
            bool upper = style == PlayStyle.UpperBody;
            RuntimeFakeCamera.Person = true; RuntimeFakeCamera.Running = false; RuntimeFakeCamera.ArmsUp = false; RuntimeFakeCamera.ArmsCrossed = false; RuntimeFakeCamera.PointHand = 0;
            RuntimeFakeCamera.Zoom = upper ? 1.9f : 1f; RuntimeFakeCamera.ShiftX = 0; RuntimeFakeCamera.ShiftY = upper ? .25f : 0f;
        }

        private IEnumerator Run()
        {
            string tag = style == PlayStyle.UpperBody ? "upper" : "full";
            Place();
            game.OpenMainMenu(); hud.SelectMenu(MenuAction.Tutorial); yield return null;
            hud.ChooseTutorial(TutorialChoice.Start, style, TutorialChapter.Basics);
            yield return Until(() => !game.IsLoading && !game.IsRevealing && game.Session.Flow.State == GameFlowState.Running && game.Tutorial.Active && !game.Calibration.Active
                && ((IHudData)game).RunCalibration == RunCalibrationState.None, 60, "the tutorial did not start after its calibration");
            if (failure != null) yield break;
            var t = game.Tutorial;
            t.SkipToForTests(TutorialStep.Crouch);
            yield return Until(() => t.PauseGestureOpen, 10, "the X pause did not open in the crouch lesson");
            if (failure != null) yield break;

            // The X held: the ring half full.
            RuntimeFakeCamera.ArmsCrossed = true;
            yield return Until(() => game.PauseControl.GestureProgress >= .55f || game.Session.Paused, 5, "the X ring did not fill");
            yield return Shot("01_" + tag + "_x_ring_mid_tutorial");
            yield return Until(() => game.Session.Paused, 3, "the X did not pause the tutorial");
            RuntimeFakeCamera.ArmsCrossed = false;
            if (failure != null) yield break;
            if (game.PauseControl.Reason != PauseReason.Gesture) failure ??= "paused by " + game.PauseControl.Reason;
            yield return new WaitForSecondsRealtime(.6f);
            yield return Shot("02_" + tag + "_tutorial_pause_screen");

            // The hand steered onto 튜토리얼 그만하기 and held there.
            var pause = hud.Pause; var quit = pause.TutorialQuitButton;
            RuntimeFakeCamera.PointHand = 16; RuntimeFakeCamera.HandX = RuntimeFakeCamera.HandY = 0;
            float held = -1, until = Time.realtimeSinceStartup + 10; bool shot = false;
            while (game.Session.Paused && Time.realtimeSinceStartup < until)
            {
                var target = pause.Gestures.GuiRect(quit);
                if (GesturePointer.Visible && target.width > 0)
                {
                    var error = target.center - GesturePointer.Position;
                    if (target.Contains(GesturePointer.Position)) { if (held < 0) held = Time.realtimeSinceStartup; }
                    else { RuntimeFakeCamera.HandX += error.x / 1280f * .1f; RuntimeFakeCamera.HandY += error.y / 720f * .1f; }
                    if (!shot && held > 0 && Time.realtimeSinceStartup - held > .6f)
                    {
                        shot = true; yield return Shot("03_" + tag + "_hand_on_quit");
                        // The shot took a few frames: the hold goes on from Update in the HUD's IMGUI pass.
                    }
                }
                yield return null;
            }
            RuntimeFakeCamera.PointHand = 0;
            if (!shot) failure ??= "the hand never reached 튜토리얼 그만하기 (cursor " + GesturePointer.Position + ")";
            yield return Until(() => !game.IsLoading && game.Session.Flow.State == GameFlowState.TitleIdle, 10, "튜토리얼 그만하기 did not go back to the menu");
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("04_" + tag + "_menu_after_quit");
            if (failure != null) yield break;

            // The pause lesson's lines, with the new one.
            Place();
            hud.SelectMenu(MenuAction.Tutorial); yield return null;
            hud.ChooseTutorial(TutorialChoice.Start, style, TutorialChapter.Basics);
            yield return Until(() => !game.IsLoading && !game.IsRevealing && game.Session.Flow.State == GameFlowState.Running && game.Tutorial.Active && !game.Calibration.Active
                && ((IHudData)game).RunCalibration == RunCalibrationState.None, 60, "the tutorial did not start again");
            if (failure != null) yield break;
            t.SkipToForTests(TutorialStep.PauseX);
            yield return Until(() => t.Waiting && t.Message != null, 30, "the pause lesson did not wait");
            yield return new WaitForSecondsRealtime(7f);
            yield return Shot("05_" + tag + "_pause_lesson_line");
        }

        private IEnumerator Until(Func<bool> condition, float seconds, string error)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!condition()) { if (Time.realtimeSinceStartup > until) { failure ??= error; yield break; } yield return null; }
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            var t = game.Tutorial;
            var line = name + "\t" + Screen.width + "x" + Screen.height + "\tstep " + (t.Active ? t.Script.Current.ToString() : "-") + "\tpaused " + game.Session.Paused
                + "\treason " + game.PauseControl.Reason + "\tring " + game.PauseControl.GestureProgress.ToString("0.00") + "\tcursor " + (GesturePointer.Visible ? GesturePointer.Position.ToString() : "-")
                + "\tstate " + game.Session.Flow.State;
            lines.Add(line); Debug.Log("XPAUSE_SHOTS shot " + line);
            yield return null; yield return null;
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 240) Finish("timeout"); }
        private void Finish(string error)
        {
            if (done) return; done = true;
            if (error == null) Debug.Log("XPAUSE_SHOTS_PASS " + output); else Debug.LogError("XPAUSE_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

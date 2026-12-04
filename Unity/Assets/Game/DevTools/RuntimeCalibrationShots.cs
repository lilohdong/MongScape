#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Presentation;
using UnityEngine;

namespace Mongscape.DevTools
{
    // --mongscape-calibration-shots full|upper (with --mongscape-fake-camera, --mongscape-review-output <dir>,
    // --mongscape-audit-size WxH): the calibration screen before a camera run (owner 2026-12-01), step by step with the
    // fake webcam person moved around: the frame alone (nobody), part of the body in, too close, the ring filling,
    // "OK!" with the camera flying to its corner, and the 3, 2, 1. calibration-shots.txt lists each shot with the gate state.
    // --mongscape-calibration-leave-shots full|upper: leaving it without the keyboard (owner 2026-12-04): 돌아가기 at the
    // bottom right, the line after 20 s that does not finish, the hand held on 돌아가기 (back to the play style screen), and
    // the X's fill along the button.
    public sealed class RuntimeCalibrationShots : MonoBehaviour
    {
        private GameBootstrap game; private string output; private PlayStyle style; private float began; private bool done;
        private readonly List<string> lines = new List<string>();
        private string failure;
        private bool leave;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-calibration-shots");
            int leaveAt = Array.IndexOf(a, "--mongscape-calibration-leave-shots");
            if (at < 0) at = leaveAt;
            if (at < 0) return;
            var tool = new GameObject("Calibration shots").AddComponent<RuntimeCalibrationShots>();
            tool.leave = leaveAt >= 0;
            tool.style = at + 1 < a.Length && a[at + 1] == "upper" ? PlayStyle.UpperBody : PlayStyle.FullBody;
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "CalibrationShots");
            Directory.CreateDirectory(output);
            UnityEngine.Application.logMessageReceived += Log;
        }
        private void Log(string message, string stack, LogType type) { if (type == LogType.Exception && failure == null) failure = message; }
        private void OnDestroy() { UnityEngine.Application.logMessageReceived -= Log; }

        private IEnumerator Start()
        {
            yield return null; game = FindFirstObjectByType<GameBootstrap>();
            yield return new WaitUntil(() => game.Session != null && game.Session.Flow.State == GameFlowState.TitleIdle);
            var settings = ((ISettingsHost)game).Settings; settings.Fullscreen = false; settings.PerformanceOverlay = false; settings.AutoPerformance = false;
            settings.MusicVolume = settings.EffectsVolume = 0; game.ApplySettings(false);
            var a = Environment.GetCommandLineArgs(); int sz = Array.IndexOf(a, "--mongscape-audit-size");
            var wh = sz >= 0 && sz + 1 < a.Length ? a[sz + 1].Split('x') : new[] { "1920", "1080" };
            Screen.SetResolution(int.Parse(wh[0]), int.Parse(wh[1]), false);
            yield return new WaitForSecondsRealtime(1.5f);
            Debug.Log("CALIBRATION_SHOTS size " + Screen.width + "x" + Screen.height + " style " + style);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            yield return leave ? Leave() : Run();
            File.WriteAllLines(Path.Combine(output, "calibration-shots.txt"), lines);
            Finish(failure);
        }

        // The person's standing place: the whole body in the middle (upper body: waist up, large).
        private void Place(float shift = 0, float zoomBy = 1, float lift = 0)
        {
            bool upper = style == PlayStyle.UpperBody;
            RuntimeFakeCamera.Zoom = (upper ? 1.9f : 1f) * zoomBy; RuntimeFakeCamera.ShiftX = shift; RuntimeFakeCamera.ShiftY = (upper ? .25f : 0f) + lift;
        }

        private IEnumerator Run()
        {
            string tag = style == PlayStyle.UpperBody ? "upper" : "full";
            RuntimeFakeCamera.Running = false; RuntimeFakeCamera.Person = false; Place();
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = style });
            var data = (IHudData)game; var gate = data.Calibration;
            yield return Until(() => !game.IsLoading && !game.IsRevealing && data.RunCalibration == RunCalibrationState.Measuring, 60, "the calibration screen did not open");
            if (failure != null) yield break;
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("01_" + tag + "_frame_only", gate);

            // Part of the body on its spots: standing in the frame with both hands up (the hand spots stay empty);
            // upper body: leaning to one side.
            RuntimeFakeCamera.Person = true;
            if (style == PlayStyle.UpperBody) Place(shift: -.1f); else { Place(); RuntimeFakeCamera.ArmsUp = true; }
            yield return new WaitForSecondsRealtime(1f);
            if (gate.LitCount == 0 || gate.AllIn) failure ??= "partial: " + gate.LitCount + " parts lit";
            yield return Shot("02_" + tag + "_partly_in", gate);

            RuntimeFakeCamera.ArmsUp = false;
            if (style == PlayStyle.UpperBody) Place(zoomBy: 2.6f / 1.9f, lift: .05f); else Place(zoomBy: 1.5f);
            yield return Until(() => gate.Distance == DistanceState.TooClose, 5, "too close did not show");
            yield return new WaitForSecondsRealtime(.4f);
            yield return Shot("03_" + tag + "_too_close", gate);

            Place();
            yield return Until(() => gate.Step == CalibrationStep.Filling && gate.Gauge >= .45f, 10, "the ring did not fill");
            yield return Shot("04_" + tag + "_ring_filling", gate);

            yield return Until(() => gate.Step == CalibrationStep.Ok && gate.Fly(Time.realtimeSinceStartupAsDouble) >= .4f, 10, "no OK");
            yield return Shot("05_" + tag + "_ok_flying", gate);

            yield return Until(() => data.RunCalibration == RunCalibrationState.None && data.StartBanner > 0 && data.StartBanner < StartCount.Seconds - .3f, 10, "no countdown");
            yield return Shot("06_" + tag + "_countdown", gate);
            if (game.Session.Paused) failure ??= "the run paused during the start";
        }

        // Stuck on the frame: the full body too close (the feet under the picture, as sitting at a desk), the upper body off
        // to one side. Then the hand on 돌아가기, and a second run left by the X.
        private IEnumerator Leave()
        {
            string tag = style == PlayStyle.UpperBody ? "upper" : "full";
            var hud = game.Hud; var view = hud.Calibration;
            RuntimeFakeCamera.Running = false; RuntimeFakeCamera.Person = true; RuntimeFakeCamera.PointHand = 0; RuntimeFakeCamera.ArmsCrossed = false;
            if (style == PlayStyle.UpperBody) Place(shift: -.3f); else Place(zoomBy: 1.5f);
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = style });
            var data = (IHudData)game; var gate = data.Calibration;
            yield return Until(() => !game.IsLoading && !game.IsRevealing && data.RunCalibration == RunCalibrationState.Measuring, 60, "the calibration screen did not open");
            if (failure != null) yield break;
            yield return new WaitForSecondsRealtime(2f);
            yield return Shot("11_" + tag + "_leave_button", gate);
            yield return Until(() => gate.Stuck(Time.realtimeSinceStartupAsDouble), 25, "never stuck");
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("12_" + tag + "_stuck_20s", gate);
            lines.Add("problem " + gate.Problem + "	" + CalibrationView.ProblemLine(gate.Problem));

            // The hand raised and steered onto 돌아가기, held there.
            RuntimeFakeCamera.PointHand = 16; RuntimeFakeCamera.HandX = RuntimeFakeCamera.HandY = 0;
            float held = -1, until = Time.realtimeSinceStartup + 15; bool shot = false;
            while (game.Session.Flow.State == GameFlowState.Running && Time.realtimeSinceStartup < until)
            {
                var target = view.Gestures.GuiRect(view.LeaveButton);
                if (GesturePointer.Visible && target.width > 0)
                {
                    var error = target.center - GesturePointer.Position;
                    if (target.Contains(GesturePointer.Position)) { if (held < 0) held = Time.realtimeSinceStartup; }
                    else { RuntimeFakeCamera.HandX += error.x / 1280f * .1f; RuntimeFakeCamera.HandY += error.y / 720f * .1f; }
                    if (!shot && held > 0 && Time.realtimeSinceStartup - held > .8f) { shot = true; yield return Shot("13_" + tag + "_hand_on_leave", gate); }
                }
                yield return null;
            }
            RuntimeFakeCamera.PointHand = 0;
            if (!shot) failure ??= "the hand never reached 돌아가기 (cursor " + GesturePointer.Position + ")";
            yield return Until(() => !game.IsLoading && game.Session.Flow.State == GameFlowState.TitleIdle && hud.Page == MenuPage.Setup, 10, "돌아가기 did not go back to the play style screen");
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("14_" + tag + "_back_to_play_mode", gate);
            if (failure != null) yield break;

            // The X held: its fill along 돌아가기, then back again.
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = style });
            yield return Until(() => !game.IsLoading && !game.IsRevealing && data.RunCalibration == RunCalibrationState.Measuring, 60, "the calibration screen did not open again");
            yield return new WaitForSecondsRealtime(1f);
            RuntimeFakeCamera.ArmsCrossed = true;
            yield return Until(() => gate.CrossProgress >= .55f, 5, "the X did not fill");
            yield return Shot("15_" + tag + "_x_filling", gate);
            yield return Until(() => game.Session.Flow.State == GameFlowState.TitleIdle, 5, "the X did not leave");
            RuntimeFakeCamera.ArmsCrossed = false;
        }

        private IEnumerator Until(Func<bool> condition, float seconds, string error)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!condition()) { if (Time.realtimeSinceStartup > until) { failure ??= error; yield break; } yield return null; }
        }

        private IEnumerator Shot(string name, CalibrationGate gate)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            var line = name + "\t" + Screen.width + "x" + Screen.height + "\tstep " + gate.Step + "\tlit " + gate.LitCount + "/" + CalibrationGate.PartsFor(style).Length
                + "\tring " + gate.Gauge.ToString("0.00") + "\tdistance " + gate.Distance + "\tpaused " + game.Session.Paused;
            lines.Add(line); Debug.Log("CALIBRATION_SHOTS shot " + line);
            yield return null; yield return null;
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 180) Finish("timeout"); }
        private void Finish(string error)
        {
            if (done) return; done = true;
            if (error == null) Debug.Log("CALIBRATION_SHOTS_PASS " + output); else Debug.LogError("CALIBRATION_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Presentation;
using UnityEngine;

namespace Mongscape.DevTools
{
    // --mongscape-calibration-paths full|upper (with --mongscape-fake-camera, --mongscape-review-output <dir>): every way a
    // calibration starts (owner 2026-12-04, "시작 전 보정과 결과 화면 보정이 차이가 크다"), one after the other with the fake
    // webcam person: the run start, the settings window's 자세 다시 맞추기 (and R) during play, the pause screen's 보정 다시,
    // a return after more than 2.5 s out of view, the result screen's 보정 (captured step by step, then the result screen
    // again), and 다시 하기 after the player left the camera on the result screen and came back beside the frame.
    // For each: whether the calibration screen showed, quick or not, how long until the standing pose was measured, where
    // the person stood while it was measured, and the measured baseline. calibration-paths.txt has the table,
    // calibration-paths-log.txt every change of state.
    public sealed class RuntimeCalibrationPaths : MonoBehaviour
    {
        private GameBootstrap game; private HUDPresenter hud; private IHudData data;
        private string output; private PlayStyle style; private float began; private bool done; private string failure;
        private readonly List<string> table = new List<string>(), log = new List<string>();
        // The scenario now and what it saw.
        private string scenario = "-", posture = "frame";
        private bool sawGate, sawQuick, sawRing, sawPause, measured; private double since, measuredAt, gateAt;
        private string measuredPosture = "-";
        private string lastState = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-calibration-paths");
            if (at < 0) return;
            var tool = new GameObject("Calibration paths").AddComponent<RuntimeCalibrationPaths>();
            tool.style = at + 1 < a.Length && a[at + 1] == "upper" ? PlayStyle.UpperBody : PlayStyle.FullBody;
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "CalibrationPaths");
            Directory.CreateDirectory(output);
            UnityEngine.Application.logMessageReceived += Log;
        }
        private void Log(string message, string stack, LogType type) { if (type == LogType.Exception && failure == null) failure = message; }
        private void OnDestroy() { UnityEngine.Application.logMessageReceived -= Log; }

        private IEnumerator Start()
        {
            yield return null; game = FindFirstObjectByType<GameBootstrap>(); hud = FindFirstObjectByType<HUDPresenter>(); data = game;
            yield return new WaitUntil(() => game.Session != null && game.Session.Flow.State == GameFlowState.TitleIdle);
            var settings = ((ISettingsHost)game).Settings; settings.Fullscreen = false; settings.PerformanceOverlay = false; settings.AutoPerformance = false;
            settings.MusicVolume = settings.EffectsVolume = 0; game.ApplySettings(false);
            Screen.SetResolution(1920, 1080, false);
            yield return new WaitForSecondsRealtime(1.5f);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            table.Add("path\tscreen\tquick\tring\tpaused\tmeasured_after_s\tmeasured_where\tshoulder_y\thip_y\tscale\tnote");
            yield return Run();
            File.WriteAllLines(Path.Combine(output, "calibration-paths.txt"), table);
            File.WriteAllLines(Path.Combine(output, "calibration-paths-log.txt"), log);
            Finish(failure);
        }

        // In the frame (the calibration screen's dashed person) or beside it, nearer the camera: where someone stands at the
        // mouse or the keyboard next to the screen.
        private void Stand(bool inFrame)
        {
            bool upper = style == PlayStyle.UpperBody;
            posture = inFrame ? "frame" : "beside";
            RuntimeFakeCamera.Zoom = (upper ? 1.9f : 1f) * (inFrame ? 1 : 1.15f);
            RuntimeFakeCamera.ShiftX = inFrame ? 0 : .24f; RuntimeFakeCamera.ShiftY = upper ? .25f : 0f;
            RuntimeFakeCamera.ArmsUp = false; RuntimeFakeCamera.Squat = inFrame ? 0 : .25f;
        }

        private void Begin(string name)
        {
            scenario = name; sawGate = sawQuick = sawRing = sawPause = measured = false; since = Now; measuredAt = gateAt = -1; measuredPosture = "-";
            Note("begin " + name);
        }
        private void End(string note = "")
        {
            var b = game.Pose.Baseline;
            string F(float v) => float.IsNaN(v) ? "-" : v.ToString("0.000", CultureInfo.InvariantCulture);
            table.Add(scenario + "\t" + (sawGate ? "yes" : "no") + "\t" + (sawGate ? sawQuick ? "yes" : "no" : "-") + "\t" + (sawRing ? "yes" : "no") + "\t" + (sawPause ? "yes" : "no")
                + "\t" + (measured ? (measuredAt - since).ToString("0.00", CultureInfo.InvariantCulture) : "kept") + "\t" + measuredPosture
                + "\t" + F(b.ShoulderY) + "\t" + F(b.HipY) + "\t" + F(b.Scale) + "\t" + note);
            Note("end " + scenario + " " + table[table.Count - 1]);
            scenario = "-";
        }
        private static double Now => Time.realtimeSinceStartupAsDouble;
        private void Note(string text) { string line = (Now - began).ToString("0.00", CultureInfo.InvariantCulture) + "\t" + text; log.Add(line); Debug.Log("CALIBRATION_PATHS " + line); }

        // Every frame: what the gate, the classifier and the pause flow do now.
        private bool wasCalibrated = true;
        private void LateUpdate()
        {
            if (game == null || game.Pose == null || scenario == "-") return;
            var gate = game.Calibration;
            if (gate.Active) { if (!sawGate) gateAt = Now; sawGate = true; sawQuick |= gate.Quick; }
            if (gate.Step == CalibrationStep.Filling) sawRing = true;
            if (game.Session.Paused) sawPause = true;
            bool calibrated = game.Pose.Status == PoseStatus.Tracking || game.Pose.CalibrationProgress >= 1;
            if (calibrated && !wasCalibrated) { measured = true; measuredAt = Now; measuredPosture = posture; Note("measured (" + posture + ")"); }
            wasCalibrated = calibrated;
            string state = "flow " + game.Session.Flow.State + " paused " + game.Session.Paused + " reason " + game.PauseControl.Reason + " gate " + gate.Step + (gate.Quick ? " quick" : "")
                + " pose " + game.Pose.Status + " progress " + game.Pose.CalibrationProgress.ToString("0.00", CultureInfo.InvariantCulture) + " stand " + posture;
            if (state != lastState) { lastState = state; Note(state); }
        }

        private IEnumerator Run()
        {
            string tag = style == PlayStyle.UpperBody ? "upper" : "full";
            RuntimeFakeCamera.Running = false; RuntimeFakeCamera.Person = true; Stand(true);
            var profile = new PlayerProfile { Name = "", Weight = "65", Style = style };

            // 1. The run start, from the menu.
            Begin("run start (menu)");
            game.StartPlayerRun(profile);
            yield return Until(() => !game.IsLoading && !game.IsRevealing && game.Session.Flow.State == GameFlowState.Running && data.RunCalibration == RunCalibrationState.None, 30, "the run did not start");
            End();
            yield return new WaitForSecondsRealtime(2f);

            // 2. The settings window's 자세 다시 맞추기 (the same call as R) during play, standing beside the frame.
            Begin("settings button / R in play");
            Stand(false);
            yield return new WaitForSecondsRealtime(.5f);
            wasCalibrated = true; data.Recalibrate();
            yield return new WaitForSecondsRealtime(2.5f);
            if (game.Calibration.Active) { yield return new WaitForSecondsRealtime(1f); Stand(true); }
            yield return Until(() => game.Session.Flow.State == GameFlowState.Running && !game.Session.Paused && data.RunCalibration == RunCalibrationState.None && game.Pose.Tracking, 20, "settings: play did not go on");
            End("the run " + (sawGate ? "held on the calibration screen" : "went on while measuring"));
            Stand(true);
            yield return new WaitForSecondsRealtime(2f);

            // 3. The pause screen's 보정 다시.
            Begin("pause 보정 다시");
            game.PauseControl.Pause(game.Session, PauseReason.Key);
            yield return new WaitForSecondsRealtime(.6f);
            game.RecalibrateAndResume();
            yield return Until(() => game.Session.Flow.State == GameFlowState.Running && !game.Session.Paused && data.RunCalibration == RunCalibrationState.None && game.Pose.Tracking, 20, "pause: play did not go on");
            End();
            yield return new WaitForSecondsRealtime(2f);

            // 4. Out of view for 3 s (the classifier drops its baseline after 2.5 s), back beside the frame, then in it.
            Begin("back after 3 s out of view");
            RuntimeFakeCamera.Person = false;
            yield return new WaitForSecondsRealtime(3f);
            Stand(false); RuntimeFakeCamera.Person = true;
            yield return new WaitForSecondsRealtime(3f);
            Stand(true);
            yield return Until(() => game.Session.Flow.State == GameFlowState.Running && !game.Session.Paused && data.RunCalibration == RunCalibrationState.None && game.Pose.Tracking, 20, "lost: play did not go on");
            End();
            yield return new WaitForSecondsRealtime(1.5f);

            // 5. The result screen's 보정, captured.
            game.Session.ForceCatch();
            yield return Until(() => game.Session.Flow.State == GameFlowState.Result, 20, "no result screen");
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("01_" + tag + "_result_before");
            Begin("result screen 보정");
            hud.OpenCalibration();
            yield return new WaitForSecondsRealtime(.8f);
            yield return Shot("02_" + tag + "_result_calibration_screen");
            yield return Until(() => game.Calibration.Step == CalibrationStep.Filling && game.Calibration.Gauge >= .4f, 10, "result: the ring did not fill");
            yield return Shot("03_" + tag + "_result_calibration_ring");
            yield return Until(() => game.Calibration.Step == CalibrationStep.Ok && game.Calibration.Fly(Now) >= .4f, 10, "result: no OK");
            yield return Shot("04_" + tag + "_result_calibration_ok");
            yield return Until(() => !hud.CalibrationOpen, 10, "result: the calibration screen did not close");
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("05_" + tag + "_result_back");
            End();

            // 6. 다시 하기 right after it (the same person, nobody left): the short ring.
            Begin("다시 하기 after result 보정");
            game.RetrySamePlayer();
            yield return Until(() => !game.IsLoading && !game.IsRevealing && game.Session.Flow.State == GameFlowState.Running && data.RunCalibration == RunCalibrationState.None, 30, "retry: the run did not start");
            End();
            yield return new WaitForSecondsRealtime(1.5f);

            // 7. On the result screen the player walks to the PC (out of view 3 s), comes back beside the frame, stays there
            // 3 s, then 다시 하기 and into the frame.
            game.Session.ForceCatch();
            yield return Until(() => game.Session.Flow.State == GameFlowState.Result, 20, "no second result screen");
            yield return new WaitForSecondsRealtime(1.5f);
            Begin("다시 하기 after leaving on the result screen");
            RuntimeFakeCamera.Person = false;
            yield return new WaitForSecondsRealtime(3f);
            Stand(false); RuntimeFakeCamera.Person = true;
            yield return new WaitForSecondsRealtime(3f);
            game.RetrySamePlayer();
            yield return Until(() => !game.IsLoading && !game.IsRevealing && game.Session.Flow.State == GameFlowState.Running, 30, "retry 2: no run");
            yield return new WaitForSecondsRealtime(1.5f);
            Stand(true);
            yield return Until(() => data.RunCalibration == RunCalibrationState.None && game.Pose.Tracking, 20, "retry 2: the run did not start");
            End();
        }

        private IEnumerator Until(Func<bool> condition, float seconds, string error)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!condition()) { if (Time.realtimeSinceStartup > until) { failure ??= scenario + ": " + error; Note("FAIL " + error); yield break; } yield return null; }
        }
        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            Note("shot " + name + " " + Screen.width + "x" + Screen.height + " gate " + game.Calibration.Step + " ring " + game.Calibration.Gauge.ToString("0.00", CultureInfo.InvariantCulture) + " result open " + !hud.CalibrationOpen);
            yield return null; yield return null;
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 300) Finish("timeout"); }
        private void Finish(string error)
        {
            if (done) return; done = true;
            if (error != null) { table.Add("FAIL\t" + error); File.WriteAllLines(Path.Combine(output, "calibration-paths.txt"), table); File.WriteAllLines(Path.Combine(output, "calibration-paths-log.txt"), log); }
            if (error == null) Debug.Log("CALIBRATION_PATHS_PASS " + output); else Debug.LogError("CALIBRATION_PATHS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

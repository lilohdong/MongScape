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
    // --mongscape-calibration-timing full|upper (with --mongscape-fake-camera, --mongscape-review-output <dir>): how long the
    // calibration screen takes (owner 2026-12-04, "결과 화면 보정은 오래 걸리고 시작 전 보정은 빨리 끝난다"), with the fake
    // webcam person standing still and then wobbling a little (RuntimeFakeCamera.Wobble). Each round: a full run start (the
    // menu asked for a new calibration), the result screen's 보정 (full), and 다시 하기 (the short ring). The wobble is the
    // same share of the body in both styles: .03 image units is .11 of the full body's torso; the upper body's picture is
    // 1.9 times larger with a shoulder width of about .25, so it wobbles .48 times as much before the zoom. Times run from the
    // screen opening to the run's 3, 2, 1 (or back on the result screen); restarts count the ring going back to empty.
    // calibration-timing.txt has one line per trial and the averages; the measured baselines show how much they spread.
    public sealed class RuntimeCalibrationTiming : MonoBehaviour
    {
        const int Rounds = 4;
        static readonly float[] Wobbles = { 0f, .03f };
        private GameBootstrap game; private HUDPresenter hud; private IHudData data;
        private string output; private PlayStyle style; private float began; private bool done; private string failure;
        private readonly List<string> lines = new List<string>();
        private readonly Dictionary<string, List<double>> times = new Dictionary<string, List<double>>();
        private readonly Dictionary<string, List<float[]>> baselines = new Dictionary<string, List<float[]>>();
        // The trial in progress.
        private bool timing; private double openedAt, stepAt; private int restarts; private CalibrationStep lastStep; private float lastGauge;
        private readonly Dictionary<CalibrationStep, double> stepTime = new Dictionary<CalibrationStep, double>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-calibration-timing");
            if (at < 0) return;
            var tool = new GameObject("Calibration timing").AddComponent<RuntimeCalibrationTiming>();
            tool.style = at + 1 < a.Length && a[at + 1] == "upper" ? PlayStyle.UpperBody : PlayStyle.FullBody;
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "CalibrationTiming");
            Directory.CreateDirectory(output);
            UnityEngine.Application.logMessageReceived += Log;
        }
        private void Log(string message, string stack, LogType type) { if (type == LogType.Exception && failure == null) failure = message; }
        private void OnDestroy() { UnityEngine.Application.logMessageReceived -= Log; }
        private static double Now => Time.realtimeSinceStartupAsDouble;
        private static string F(double v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);

        private IEnumerator Start()
        {
            yield return null; game = FindFirstObjectByType<GameBootstrap>(); hud = FindFirstObjectByType<HUDPresenter>(); data = game;
            yield return new WaitUntil(() => game.Session != null && game.Session.Flow.State == GameFlowState.TitleIdle);
            var settings = ((ISettingsHost)game).Settings; settings.Fullscreen = false; settings.PerformanceOverlay = false; settings.AutoPerformance = false;
            settings.MusicVolume = settings.EffectsVolume = 0; game.ApplySettings(false);
            Screen.SetResolution(1920, 1080, false);
            yield return new WaitForSecondsRealtime(1.5f);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            lines.Add("style " + style + "  hold " + CalibrationGate.HoldSeconds + " s  ok " + CalibrationGate.OkSeconds + " s  fly " + CalibrationGate.FlySeconds + " s  quick " + CalibrationGate.QuickFillSeconds + " s  still share " + CalibrationGate.StillShare);
            lines.Add("path\twobble\tround\tseconds\tto_ring\tring\tok_fly\trestarts\tshoulder_y\thip_y\tcentre_x\tscale");
            yield return Run();
            Summary();
            File.WriteAllLines(Path.Combine(output, "calibration-timing.txt"), lines);
            Finish(failure);
        }

        private void Stand()
        {
            bool upper = style == PlayStyle.UpperBody;
            RuntimeFakeCamera.Person = true; RuntimeFakeCamera.Running = false; RuntimeFakeCamera.ArmsUp = false; RuntimeFakeCamera.Squat = 0;
            RuntimeFakeCamera.Zoom = upper ? 1.9f : 1f; RuntimeFakeCamera.ShiftX = 0; RuntimeFakeCamera.ShiftY = upper ? .25f : 0f;
        }

        private IEnumerator Run()
        {
            Stand();
            var profile = new PlayerProfile { Name = "", Weight = "65", Style = style };
            foreach (float wobble in Wobbles)
            {
                for (int round = 1; round <= Rounds && failure == null; round++)
                {
                    RuntimeFakeCamera.Wobble = 0;
                    if (game.Session.Flow.State != GameFlowState.TitleIdle) { game.ExitToMenu(); yield return new WaitForSecondsRealtime(1f); }
                    // On the menu, R asks for a full calibration at the next run start.
                    data.Recalibrate();
                    game.StartPlayerRun(profile);
                    yield return Until(() => !game.IsLoading && !game.IsRevealing && game.Session.Flow.State == GameFlowState.Running && game.Calibration.Active, 30, "no calibration screen at the run start");
                    RuntimeFakeCamera.Wobble = Body(wobble);
                    yield return Trial("run start (full)", wobble, round, () => data.RunCalibration == RunCalibrationState.None);
                    RuntimeFakeCamera.Wobble = 0;
                    yield return new WaitForSecondsRealtime(1f);
                    game.Session.ForceCatch();
                    yield return Until(() => game.Session.Flow.State == GameFlowState.Result, 20, "no result screen");
                    yield return new WaitForSecondsRealtime(2f);
                    RuntimeFakeCamera.Wobble = Body(wobble);
                    hud.OpenCalibration();
                    yield return Trial("result 보정 (full)", wobble, round, () => !hud.CalibrationOpen);
                    yield return new WaitForSecondsRealtime(.5f);
                    game.RetrySamePlayer();
                    yield return Until(() => !game.IsLoading && !game.IsRevealing && game.Session.Flow.State == GameFlowState.Running && game.Calibration.Active, 30, "no calibration screen at 다시 하기");
                    yield return Trial("다시 하기 (quick)", wobble, round, () => data.RunCalibration == RunCalibrationState.None);
                    RuntimeFakeCamera.Wobble = 0;
                    yield return new WaitForSecondsRealtime(.5f);
                }
            }
            RuntimeFakeCamera.Wobble = 0;
        }

        private float Body(float wobble) => style == PlayStyle.UpperBody ? wobble * .48f : wobble;
        private IEnumerator Trial(string path, float wobble, int round, Func<bool> over)
        {
            timing = true; openedAt = stepAt = Now; restarts = 0; lastStep = game.Calibration.Step; lastGauge = 0; stepTime.Clear();
            bool quick = game.Calibration.Quick;
            yield return Until(over, 40, path + ": did not finish");
            timing = false;
            double total = Now - openedAt;
            double toRing = stepTime.TryGetValue(CalibrationStep.Filling, out var f) ? f - openedAt : -1;
            double toOk = stepTime.TryGetValue(CalibrationStep.Ok, out var o) ? o : -1;
            var b = game.Pose.Baseline;
            string key = path + " w" + F(wobble);
            if (!times.ContainsKey(key)) { times[key] = new List<double>(); baselines[key] = new List<float[]>(); }
            times[key].Add(total);
            if (!quick) baselines[key].Add(new[] { b.ShoulderY, b.HipY, b.CentreX, b.Scale });
            lines.Add(path + "\t" + F(wobble) + "\t" + round + "\t" + F(total) + "\t" + F(toRing) + "\t" + (toOk > 0 && toRing >= 0 ? F(toOk - stepTime[CalibrationStep.Filling]) : "-")
                + "\t" + (toOk > 0 ? F(Now - toOk) : "-") + "\t" + restarts + "\t" + F(b.ShoulderY, "0.0000") + "\t" + F(b.HipY, "0.0000") + "\t" + F(b.CentreX, "0.0000") + "\t" + F(b.Scale, "0.0000"));
            Debug.Log("CALIBRATION_TIMING " + lines[lines.Count - 1]);
        }

        // The last time each step began (Filling is the last ring start), and every ring that went back to empty.
        private void LateUpdate()
        {
            if (!timing || game == null) return;
            var gate = game.Calibration;
            if (gate.Step != lastStep)
            {
                if (lastStep == CalibrationStep.Filling && gate.Step != CalibrationStep.Ok) restarts++;
                stepTime[gate.Step] = Now; lastStep = gate.Step;
            }
            else if (gate.Step == CalibrationStep.Filling && gate.Gauge + .2f < lastGauge) restarts++;
            lastGauge = gate.Gauge;
        }

        private void Summary()
        {
            lines.Add("");
            lines.Add("path\tmean_s\tmin_s\tmax_s\tbaseline spread (max - min of shoulder_y, hip_y, centre_x, scale)");
            foreach (var pair in times)
            {
                double sum = 0, min = double.MaxValue, max = 0; foreach (var t in pair.Value) { sum += t; min = Math.Min(min, t); max = Math.Max(max, t); }
                string spread = "-";
                var bs = baselines[pair.Key];
                if (bs.Count > 1)
                {
                    var parts = new List<string>();
                    for (int k = 0; k < 4; k++) { float lo = float.MaxValue, hi = float.MinValue; foreach (var v in bs) { lo = Math.Min(lo, v[k]); hi = Math.Max(hi, v[k]); } parts.Add(F(hi - lo, "0.0000")); }
                    spread = string.Join(" ", parts);
                }
                lines.Add(pair.Key + "\t" + F(sum / pair.Value.Count) + "\t" + F(min) + "\t" + F(max) + "\t" + spread);
            }
        }

        private IEnumerator Until(Func<bool> condition, float seconds, string error)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!condition()) { if (Time.realtimeSinceStartup > until) { failure ??= error; yield break; } yield return null; }
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 600) Finish("timeout"); }
        private void Finish(string error)
        {
            if (done) return; done = true;
            if (error != null) { lines.Add("FAIL\t" + error); File.WriteAllLines(Path.Combine(output, "calibration-timing.txt"), lines); }
            if (error == null) Debug.Log("CALIBRATION_TIMING_PASS " + output); else Debug.LogError("CALIBRATION_TIMING_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

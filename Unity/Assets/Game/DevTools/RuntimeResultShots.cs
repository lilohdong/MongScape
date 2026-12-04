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
    // --mongscape-result-shots (with --mongscape-fake-camera, --mongscape-data <dir>, --mongscape-review-output <dir>,
    // optional --mongscape-audit-size WxH): the result screen of plan B (owner 2026-12-04) after real runs.
    //   guest full body run (34 s): the guest's name row in the ranking column, then the screen once it is skipped;
    //   member full body run: the three columns, 더보기 and its 지표 설명 page, the calorie (i);
    //   member short run (12 s): the empty hexagon; member keyboard run (wide ranking). "upper": a member upper body run.
    // The fake webcam runs in place the whole run and squats now and then, so 지구력, 유연성 and 집중력 come from the run
    // itself. It cannot jump, pull its arms or step aside on cue: axes still without samples get a few written-in samples
    // (listed in result-shots.txt). Each shot checks the webcam corner and the columns (ResultLayoutCheck).
    public sealed class RuntimeResultShots : MonoBehaviour
    {
        private GameBootstrap game; private string output, mode = "all"; private bool done; private string failure;
        private readonly List<string> lines = new List<string>();
        private int problems;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-result-shots");
            if (at < 0) return;
            // "upper": only the upper body run, in its own process (the fake webcam calibrates one style per start).
            new GameObject("Result shots").AddComponent<RuntimeResultShots>().mode = at + 1 < a.Length && a[at + 1] == "upper" ? "upper" : "all";
        }
        private void Awake()
        {
            UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "ResultShots");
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
            string size = Screen.width + "x" + Screen.height;
            lines.Add("size " + size);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            Seed();
            var hud = game.Hud;
            if (mode == "upper")
            {
                game.Account.SignInMember(new AccountProfile { id = "result-review", name = "탈옥왕", weight = 65, style = (int)PlayStyle.UpperBody, goal = 150, coins = 0, unlocked = new int[0] }, "synthetic-result-review");
                yield return CameraRun(PlayStyle.UpperBody, 34f, "member upper body");
                if (failure == null)
                {
                    yield return Shot("r08_upper_" + size, false);
                    hud.Result.ShowMore(true); hud.Result.ShowExplain(true); yield return Shot("r09_upper_explain_" + size, false); hud.Result.ShowMore(false);
                }
                File.WriteAllLines(Path.Combine(output, "result-shots-upper-" + size + ".txt"), lines);
                if (problems > 0) failure ??= problems + " layout problems";
                Finish(failure); yield break;
            }

            // A guest's camera run: the name row, then skipped.
            yield return CameraRun(PlayStyle.FullBody, 34f, "guest full body");
            if (failure != null) { Finish(failure); yield break; }
            yield return Shot("r01_guest_name_" + size, true);
            hud.SaveGuestName("동굴탐험가");
            yield return new WaitForSecondsRealtime(.5f);
            yield return Shot("r02_guest_named_" + size, false);
            game.ExitToMenu(); yield return new WaitForSecondsRealtime(1f);

            game.Account.SignInMember(new AccountProfile { id = "result-review", name = "탈옥왕", weight = 65, style = (int)PlayStyle.FullBody, goal = 150, coins = 0, unlocked = new int[0] }, "synthetic-result-review");
            yield return CameraRun(PlayStyle.FullBody, 34f, "member full body");
            yield return Shot("r03_camera_" + size, false);
            hud.Result.ShowMore(true); yield return Shot("r04_more_" + size, false);
            hud.Result.ShowExplain(true); yield return Shot("r05_more_explain_" + size, false);
            hud.Result.ShowMore(false);
            hud.Result.ShowInfo(true); yield return Shot("r06_kcal_info_" + size, false); hud.Result.ShowInfo(false);
            game.ExitToMenu(); yield return new WaitForSecondsRealtime(1f);

            yield return CameraRun(PlayStyle.FullBody, 12f, "member short run");
            yield return Shot("r07_short_run_" + size, false);
            game.ExitToMenu(); yield return new WaitForSecondsRealtime(1f);

            yield return KeyboardRun();
            yield return Shot("r10_keyboard_" + size, false);
            hud.Result.ShowMore(true); yield return Shot("r11_keyboard_more_" + size, false); hud.Result.ShowMore(false);
            game.ExitToMenu(); yield return new WaitForSecondsRealtime(1f);

            File.WriteAllLines(Path.Combine(output, "result-shots-" + size + ".txt"), lines);
            if (problems > 0) failure ??= problems + " layout problems (see result-shots-" + size + ".txt)";
            Finish(failure);
        }

        // Today's other runs on this PC, in every play style, one with a long name.
        private void Seed()
        {
            var names = new[] { "줄타기", "꼬리털", "아주아주긴닉네임열두글자", "수레꾼", "원숭이7" };
            var scores = new[] { 1650, 1020, 840, 610, 40 };
            var now = DateTime.Now;
            foreach (PlayStyle style in Enum.GetValues(typeof(PlayStyle)))
                for (int i = 0; i < names.Length; i++)
                    game.Store.Record(new RankingEntry { Name = names[i], Score = scores[i], Distance = scores[i] * .7f, ScoreVersion = RunScore.Version, Mode = (int)style, Style = PlayStyleInfo.Label(style), Ticks = now.AddMinutes(-10 - i).Ticks }, 5);
        }

        private IEnumerator CameraRun(PlayStyle style, float seconds, string what)
        {
            var data = (IHudData)game;
            data.PreviewStyle(style); data.Player.Style = style;
            RuntimeFakeCamera.Running = false; RuntimeFakeCamera.Squat = 0;
            // The upper body is seen from the waist up, large (as RuntimeCalibrationShots places it).
            bool upper = style == PlayStyle.UpperBody;
            RuntimeFakeCamera.Zoom = upper ? 1.9f : 1f; RuntimeFakeCamera.ShiftX = 0; RuntimeFakeCamera.ShiftY = upper ? .25f : 0f;
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = style });
            float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 90) { failure ??= what + ": the camera run did not start"; yield break; } yield return null; }
            var run = game.Session; run.Invincible = true;
            RuntimeFakeCamera.Running = true;
            // Squat for 1.2 s every 6 s (the crouch obstacles' depth), running in place the rest.
            while (run.Elapsed < seconds && run.Flow.State == GameFlowState.Running)
            {
                float t = run.Elapsed % 6f;
                RuntimeFakeCamera.Squat = t > 3f && t < 4.2f ? (t < 3.6f ? .55f : .8f) : 0f;
                yield return null;
            }
            RuntimeFakeCamera.Running = false; RuntimeFakeCamera.Squat = 0;
            var log = run.Body;
            string measured = "jumps " + log.JumpReactions.Count + ", side " + log.SideMargins.Count + ", crouches " + log.CrouchDepths.Count + ", lifts " + log.LimbSizes.Count
                + ", obstacles " + log.ObstaclesAvoided + "/" + log.ObstaclesMet + ", on foot " + log.FootSeconds.ToString("0.0") + " s (running " + log.RunningSeconds.ToString("0.0") + " s)";
            // What the fake webcam cannot do: written in, and said so.
            var filled = new List<string>();
            if (seconds >= BodyScore.MinRunSeconds)
            {
                if (log.JumpReactions.Count < BodyScore.MinSamples) { log.Jump(.48f); log.Jump(.62f); log.Jump(.55f); filled.Add("jumps .48 .62 .55 s"); }
                if (log.SideMargins.Count < BodyScore.MinSamples) { log.SideMargin(1.4f); log.SideMargin(1f); log.SideMargin(1.5f); filled.Add("side margins 1.4 1.0 1.5 s"); }
                if (log.LimbSizes.Count < BodyScore.MinSamples)
                {
                    if (style == PlayStyle.UpperBody) { log.LimbSizes.Add(.7f); log.LimbSizes.Add(.85f); filled.Add("arm sizes .70 .85"); }
                    else { log.LimbSizes.Add(.5f); log.LimbSizes.Add(.55f); filled.Add("knee lifts .50 .55"); }
                }
                if (log.CrouchDepths.Count < BodyScore.MinSamples) { log.CrouchDepths.Add(.62f); log.CrouchDepths.Add(.7f); filled.Add("crouches .62 .70"); }
                // Most of a 34 s run is the cart ride: the pace on foot is short of the 10 s 지구력 needs.
                if (log.FootSeconds < BodyScore.MinFootSeconds) { double need = BodyScore.MinFootSeconds - log.FootSeconds; for (int i = 0; i < 40; i++) log.Foot(need / 40, i % 5 == 0 ? CadenceStage.Walk : CadenceStage.Run, i % 5 == 0 ? 120 : 150); filled.Add("on foot " + need.ToString("0.0") + " s at 120 to 150 steps"); }
                if (log.ObstaclesMet < BodyScore.MinSamples) { log.Obstacle(true); log.Obstacle(true); log.Obstacle(false); filled.Add("obstacles 2/3"); }
            }
            run.Invincible = false; run.ForceCatch();
            while (run.Flow.State != GameFlowState.Result) yield return null;
            yield return new WaitForSecondsRealtime(3.5f);
            var radar = game.Hud.Result.Radar; var shown = new List<string>();
            for (int i = 0; i < 6; i++) shown.Add(radar.NameText((BodyAxis)i) + " " + radar.ValueText((BodyAxis)i));
            lines.Add(what + " (" + run.Elapsed.ToString("0.0") + " s): measured " + measured + (filled.Count > 0 ? "; written in " + string.Join(", ", filled) : "") + "; shown " + string.Join(", ", shown) + (radar.NoteShown ? " (short run note)" : ""));
        }

        private IEnumerator KeyboardRun()
        {
            var data = (IHudData)game;
            data.PreviewStyle(PlayStyle.Keyboard); data.Player.Style = PlayStyle.Keyboard;
            game.KeyStepsOverride = 130f;
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = PlayStyle.Keyboard });
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running) yield return null;
            var run = game.Session; run.Invincible = true;
            yield return new WaitForSecondsRealtime(8f);
            run.Invincible = false; run.ForceCatch(); game.KeyStepsOverride = null;
            while (run.Flow.State != GameFlowState.Result) yield return null;
            yield return new WaitForSecondsRealtime(3.5f);
            lines.Add("member keyboard (" + run.Elapsed.ToString("0.0") + " s)");
        }

        private IEnumerator Shot(string name, bool guestRow)
        {
            yield return new WaitForSecondsRealtime(.9f);
            UiLayoutProbe.Clear(); UiLayoutProbe.Recording = true;
            yield return null; yield return new WaitForEndOfFrame();
            UiLayoutProbe.Recording = false;
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return new WaitForSecondsRealtime(.4f);
            var boxes = new List<CameraLayoutCheck.Box>(CameraLayoutCheck.RecordedBoxes());
            boxes.AddRange(CameraLayoutCheck.ToolkitBoxes());
            var hits = CameraLayoutCheck.Overlaps(boxes, new Vector2Int(Screen.width, Screen.height));
            var result = game.Hud.Result;
            var columns = result.MoreOpen || result.InfoOpen ? new List<string>() : ResultLayoutCheck.Problems(result, guestRow && game.Hud.AsksGuestName);
            if (guestRow && !game.Hud.AsksGuestName) columns.Add("the guest's name row is not open");
            problems += hits.Count + columns.Count;
            string line = name + ": " + boxes.Count + " boxes, " + hits.Count + " under the webcam corner" + (hits.Count > 0 ? " (" + string.Join("; ", hits) + ")" : "")
                + ", columns " + (columns.Count == 0 ? "clean" : string.Join("; ", columns));
            lines.Add(line); Debug.Log("RESULT_SHOTS " + line);
        }
        private void Finish(string error)
        {
            if (done) return; done = true; Time.timeScale = 1f;
            if (error == null) Debug.Log("RESULT_SHOTS_PASS " + output); else Debug.LogError("RESULT_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

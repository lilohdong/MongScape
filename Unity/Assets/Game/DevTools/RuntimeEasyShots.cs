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
    // --mongscape-easy-shots (with --mongscape-fake-camera, --mongscape-review-output <dir>, --mongscape-audit-size WxH):
    // easy judging (owner 2026-12-04). The play style screen with 판정: 보통 | 쉬움, the ranking with its 보통 | 쉬움 tabs, a
    // full-body run with 쉬움 in the score box and its result with 쉬움 by the mode icon. easy-shots.txt lists, per shot, what
    // sits under the webcam corner (CameraLayoutCheck). The saved judging is put back afterwards.
    public sealed class RuntimeEasyShots : MonoBehaviour
    {
        private GameBootstrap game; private string output; private float began; private bool done;
        private readonly List<string> lines = new List<string>();
        private string failure;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--mongscape-easy-shots") >= 0) new GameObject("Easy shots").AddComponent<RuntimeEasyShots>();
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "EasyShots");
            Directory.CreateDirectory(output);
            UnityEngine.Application.logMessageReceived += Log;
        }
        private void Log(string message, string stack, LogType type) { if (type == LogType.Exception && failure == null) failure = message; }
        private void OnDestroy() { UnityEngine.Application.logMessageReceived -= Log; }

        private IEnumerator Start()
        {
            yield return null; game = FindFirstObjectByType<GameBootstrap>();
            yield return new WaitUntil(() => game.Session != null && game.Session.Flow.State == GameFlowState.TitleIdle);
            AudioListener.volume = 0f;
            var settings = ((ISettingsHost)game).Settings; settings.Fullscreen = false; settings.PerformanceOverlay = false; settings.AutoPerformance = false;
            settings.MusicVolume = settings.EffectsVolume = 0; game.ApplySettings(false);
            var a = Environment.GetCommandLineArgs(); int sz = Array.IndexOf(a, "--mongscape-audit-size");
            var wh = sz >= 0 && sz + 1 < a.Length ? a[sz + 1].Split('x') : new[] { "1920", "1080" };
            Screen.SetResolution(int.Parse(wh[0]), int.Parse(wh[1]), false);
            yield return new WaitForSecondsRealtime(1.5f);
            Debug.Log("EASY_SHOTS size " + Screen.width + "x" + Screen.height);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            var data = (IHudData)game; var saved = data.Judging;
            data.SaveProfile(new PlayerProfile { Name = "탈옥왕", Weight = "65", Style = PlayStyle.FullBody });
            game.Account.SignInMember(new AccountProfile { id = "easy-review", name = "탈옥왕", weight = 65, style = (int)PlayStyle.FullBody, goal = 180, unlocked = new int[0] }, "");
            data.PreviewStyle(PlayStyle.FullBody);
            var hud = game.Hud;
            data.Judging = Judging.Normal; hud.ShowPage(MenuPage.Setup); yield return Shot("01_playmode_normal");
            data.Judging = Judging.Easy; yield return Shot("02_playmode_easy");
            hud.ShowPage(MenuPage.Ranking); yield return Shot("03_ranking_easy");
            hud.Ranking.Select(hud.Ranking.MemberTab, hud.Ranking.Mode, hud.Ranking.TodayOnly, Judging.Normal); yield return Shot("04_ranking_normal");
            yield return Run();
            data.Judging = saved;
            File.WriteAllLines(Path.Combine(output, "easy-shots.txt"), lines);
            Finish(failure);
        }

        private IEnumerator Run()
        {
            RuntimeFakeCamera.Running = false;
            game.StartPlayerRun(new PlayerProfile { Name = "탈옥왕", Weight = "65", Style = PlayStyle.FullBody });
            var data = (IHudData)game; float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 60) { failure ??= "the camera run did not start"; yield break; } yield return null; }
            RuntimeFakeCamera.Running = true;
            var run = game.Session; run.Invincible = true;
            if (!run.Easy) failure ??= "the run is not easy";
            yield return new WaitForSecondsRealtime(4f);
            yield return Shot("05_run_easy", false);
            run.ForceCatch();
            float t0 = Time.realtimeSinceStartup;
            while (run.Flow.State != GameFlowState.Result) { if (Time.realtimeSinceStartup - t0 > 20) { failure ??= "no result"; yield break; } yield return null; }
            yield return new WaitForSecondsRealtime(4f);
            yield return Shot("06_result_easy");
        }

        private IEnumerator Shot(string name, bool settle = true)
        {
            if (settle) yield return new WaitForSecondsRealtime(.9f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null;
            var boxes = new List<CameraLayoutCheck.Box>(CameraLayoutCheck.ToolkitBoxes());
            var size = new Vector2Int(Screen.width, Screen.height);
            var hits = game.Hud.Hidden ? new List<string>() : CameraLayoutCheck.Overlaps(boxes, size);
            lines.Add(name + "\t" + Screen.width + "x" + Screen.height + "\tjudging " + ((IHudData)game).Judging + "\tunder the webcam corner " + hits.Count + (hits.Count > 0 ? ": " + string.Join(", ", hits) : ""));
            Debug.Log("EASY_SHOTS shot " + name);
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 300) Finish("timeout"); }
        private void Finish(string error)
        {
            if (done) return; done = true; Time.timeScale = 1f;
            if (error == null) Debug.Log("EASY_SHOTS_PASS " + output); else Debug.LogError("EASY_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

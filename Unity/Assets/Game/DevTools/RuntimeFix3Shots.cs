#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Presentation;
using Mongscape.Presentation.Map;
using UnityEngine;

namespace Mongscape.DevTools
{
    // --mongscape-fix3-shots menus|run (with --mongscape-fake-camera, --mongscape-data <dir>, --mongscape-review-output <dir>,
    // optional --mongscape-audit-size WxH): screenshots for the 2026-11-30 fixes.
    //   menus: the webcam corner with its skeleton (and nobody in view) on the menu screens, and the reading screens
    //          (help, the result's calorie and more panels) with the small corner out of the text.
    //   run:   a keyboard run (demo invincibility) with two wall monkeys placed ahead: the HELP!! bubble from 20 m, the heart
    //          of a rescue, the passed one gone; then the late distance curve into the prison and its first stairs.
    // Accounts are the in-memory review gateway, so no server is written to.
    public sealed class RuntimeFix3Shots : MonoBehaviour
    {
        private GameBootstrap game; private string output, mode; private float began; private bool done, shooting;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-fix3-shots");
            if (at < 0) return;
            new GameObject("Fix3 shots").AddComponent<RuntimeFix3Shots>().mode = at + 1 < a.Length ? a[at + 1] : "menus";
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "Fix3Shots");
            Directory.CreateDirectory(output);
            UnityEngine.Application.logMessageReceived += Log;
        }
        private string failure;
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
            Debug.Log("FIX3_SHOTS size " + Screen.width + "x" + Screen.height + " mode " + mode);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            if (mode == "run") yield return Run(); else yield return Menus();
            Finish(failure);
        }

        private IEnumerator Menus()
        {
            var hud = game.Hud;
            game.OpenMainMenu(); yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("a01_main_person");
            RuntimeFakeCamera.Person = false; yield return Shot("a02_main_nobody"); RuntimeFakeCamera.Person = true;
            hud.ShowPage(MenuPage.Setup); yield return Shot("a03_playmode");
            hud.ShowPage(MenuPage.Ranking); yield return Shot("a04_ranking");
            hud.ShowPage(MenuPage.Help); yield return Shot("a05_help");
            game.OpenMainMenu(); hud.SelectMenu(MenuAction.Credits); yield return Shot("a06_credits"); hud.CloseCredits();
            var window = FindFirstObjectByType<SettingsWindow>();
            game.OpenSettings(); window.ShowPage("body"); yield return Shot("a07_settings_body"); window.Close(false);
            game.OpenMainMenu(); yield return new WaitForSecondsRealtime(.5f);
            // A short keyboard run to reach the result and its reading panels.
            game.KeyStepsOverride = 120f; game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = PlayStyle.Keyboard });
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running) yield return null;
            game.Session.Invincible = true; yield return new WaitForSecondsRealtime(4f);
            game.Session.Invincible = false; game.Session.ForceCatch();
            while (game.Session.Flow.State != GameFlowState.Result) yield return null;
            yield return new WaitForSecondsRealtime(3.5f); yield return Shot("a08_result");
            hud.Result.ShowInfo(true); yield return Shot("a09_result_kcal_info"); hud.Result.ShowInfo(false);
            hud.Result.ShowMore(true); yield return Shot("a10_result_more"); hud.Result.ShowMore(false);
            game.ExitToMenu(); yield return new WaitForSecondsRealtime(1f);
        }

        private IEnumerator Run()
        {
            game.KeyStepsOverride = 130f; game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = PlayStyle.Keyboard });
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running) yield return null;
            var run = game.Session; run.Invincible = true;
            // Two wall monkeys ahead: the left one is rescued, the right one passed.
            StuckMonkeyView left = null, right = null;
            for (int tries = 0; tries < 200 && (left == null || right == null); tries++)
            {
                int here = RouteSurface.SequenceAt(run.Runner.Z);
                foreach (var a in game.Map.Active)
                {
                    if (a.Chunk == null) continue;
                    int seq = Mathf.RoundToInt(a.Chunk.Entry.position.z / RouteSurface.Length);
                    if (left == null && seq == here + 2) { game.Content.PlaceTutorialMonkey(a.Chunk, seq, -1); left = Find(seq); }
                    else if (right == null && left != null && seq == here + 3) { game.Content.PlaceTutorialMonkey(a.Chunk, seq, 1); right = Find(seq); }
                }
                yield return null;
            }
            if (left == null || right == null) { failure = "could not place the wall monkeys"; yield break; }
            bool shot20 = false, shot12 = false, rescued = false, heart = false, passed = false;
            while (!done && Time.realtimeSinceStartup - began < 240)
            {
                float z = run.Runner.Z;
                int want = right.transform.position.z - z < 40f && left.Popped ? 1 : -1;
                if (run.Runner.Lane != want && !(RouteSurface.ActivePlan?.ForkWindow(z) ?? false)) run.Runner.Command(want < 0 ? MotionCommand.Left : MotionCommand.Right);
                var b = left.Bubble;
                if (!shot20 && b.Current == MonkeyBubble.State.Help) { yield return new WaitForSeconds(.35f); yield return Capture("b01_help_appears_" + Mathf.RoundToInt(b.DistanceAhead) + "m"); shot20 = true; }
                if (shot20 && !shot12 && b.DistanceAhead < 12f) { yield return Capture("b02_help_" + Mathf.RoundToInt(b.DistanceAhead) + "m"); shot12 = true; }
                if (shot12 && !rescued && b.DistanceAhead < 7f) { left.Rescue(); rescued = true; yield return new WaitForSeconds(.3f); yield return Capture("b03_heart"); heart = true; }
                var rb = right.Bubble;
                if (heart && !passed && rb.Current == MonkeyBubble.State.Help && rb.DistanceAhead < 8f) { yield return Capture("b04_help_other_side_" + Mathf.RoundToInt(rb.DistanceAhead) + "m"); passed = true; }
                if (passed && rb.Current == MonkeyBubble.State.Done) { yield return Capture("b05_passed_gone"); break; }
                yield return null;
            }
            Debug.Log("FIX3_SHOTS monkeys " + shot20 + shot12 + heart + passed);
            // A long run's late curve before the fork; the fork takes the prison.
            run.Score.Advance(100000f);
            bool forked = false; float stairTime = 0f, stairTop = 0f, entrySpeed = 0f; bool stairShot = false;
            while (!done && Time.realtimeSinceStartup - began < 300)
            {
                var plan = RouteSurface.ActivePlan; float z = run.Runner.Z;
                if (plan != null && plan.ForkWindow(z))
                {
                    int sequence = RouteSurface.SequenceAt(z), lane = 0;
                    for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(sequence, l)) == SectionKind.Prison) lane = l;
                    if (run.Runner.Lane != lane) run.Runner.Command(lane < 0 ? MotionCommand.Left : lane > 0 ? MotionCommand.Right : MotionCommand.Center);
                    forked = true;
                }
                if (StairJudge.StepDue(run.Runner)) run.Runner.Command(MotionCommand.KneeStep);
                if (forked && run.Section.Kind != SectionKind.Prison) entrySpeed = Mathf.Max(entrySpeed, run.CurrentSpeed);
                if (run.Section.Kind == SectionKind.Prison && run.Prison.Set == 0 && run.Prison.Phase == PrisonPhase.Stairs && run.InStair)
                {
                    stairTime += Time.deltaTime; stairTop = Mathf.Max(stairTop, run.CurrentSpeed);
                    if (!stairShot && run.StairProgress > .15f) { yield return Capture("b06_prison_first_stairs"); stairShot = true; }
                }
                if (run.Section.Kind == SectionKind.Prison && run.Prison.Phase != PrisonPhase.Stairs && stairTime > 0) break;
                yield return null;
            }
            Debug.Log("FIX3_STAIRS came in at " + entrySpeed.ToString("0.0") + " m/s; first stairs " + stairTime.ToString("0.0") + " s, top " + stairTop.ToString("0.00") + " m/s (stair speed " + PrisonCourse.StairSpeed + ")");
            if (stairTime <= 0) failure ??= "never reached the prison stairs";
        }
        private StuckMonkeyView Find(int sequence)
        {
            foreach (var m in game.Content.StuckMonkeys) if (m != null && m.Sequence == sequence) return m;
            return null;
        }
        private IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(.9f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return new WaitForSecondsRealtime(.4f);
            Debug.Log("FIX3_SHOTS shot " + name);
        }
        // Frozen for the frame (the demo invincibility note is left out of the picture).
        private IEnumerator Capture(string name)
        {
            while (shooting) yield return null;
            shooting = true;
            var run = game.Session; bool was = run.Invincible; float scale = Time.timeScale;
            Time.timeScale = 0f; run.Invincible = false;
            yield return null; yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null; yield return null;
            run.Invincible = was; Time.timeScale = scale; shooting = false;
            Debug.Log("FIX3_SHOTS shot " + name + " at " + Mathf.RoundToInt(run.Runner.Z) + "m");
        }
        private void Update()
        {
            if (!done && Time.realtimeSinceStartup - began > 360) Finish("timeout");
        }
        private void Finish(string error)
        {
            if (done) return; done = true; Time.timeScale = 1f;
            if (error == null) Debug.Log("FIX3_SHOTS_PASS " + output); else Debug.LogError("FIX3_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

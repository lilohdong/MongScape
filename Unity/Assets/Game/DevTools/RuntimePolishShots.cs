#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mongscape.Application;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Presentation;
using Mongscape.Presentation.Map;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.DevTools
{
    // --mongscape-polish-shots (with --mongscape-fake-camera, --mongscape-review-output <dir>): the polish pass of 2026-12-01
    // in one camera run at 1920x1080. Menus first (settings dropdown, the profile week card and both delete questions,
    // credits), then a full-body run: a wall monkey in the mine at 14 m and 7 m, an obstacle hit in the mine, then the zoo:
    // a missed fence, the lion's pounce, and the result screen of the camera run. No real camera, server or saved profile.
    public sealed class RuntimePolishShots : MonoBehaviour
    {
        private GameBootstrap game; private string output; private float began; private bool done;
        private string failure;
        private readonly List<string> notes = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--mongscape-polish-shots") >= 0) new GameObject("Polish shots").AddComponent<RuntimePolishShots>();
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "PolishShots");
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
            Screen.SetResolution(1920, 1080, false);
            yield return new WaitForSecondsRealtime(2f);
            Debug.Log("POLISH_SHOTS size " + Screen.width + "x" + Screen.height);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--mongscape-polish-run-only") < 0) yield return Menus();
            yield return RunShots();
            File.WriteAllLines(Path.Combine(output, "polish-notes.txt"), notes);
            Finish(failure);
        }

        private IEnumerator Menus()
        {
            var hud = game.Hud; var data = (IHudData)game;
            data.SaveProfile(new PlayerProfile { Name = "탈옥왕", Weight = "65", Style = PlayStyle.FullBody });
            game.Account.SignInMember(new AccountProfile { id = "ui-review", name = "탈옥왕", weight = 65, style = (int)PlayStyle.FullBody, goal = 180, coins = 18, unlocked = new int[0] }, "synthetic-ui-review");
            game.OpenMainMenu(); yield return Shot("0_main_menu");
            // Settings: the graphics page with its dropdowns, then one opened.
            var window = FindFirstObjectByType<SettingsWindow>();
            game.OpenSettings(); window.ShowPage("graphics"); yield return Shot("4a_settings_dropdowns");
            var field = window.GetComponent<UIDocument>()?.rootVisualElement.Q<DropdownField>("quality-preset");
            if (field != null)
            {
                using (var e = NavigationSubmitEvent.GetPooled()) { e.target = field; field.SendEvent(e); }
                yield return Shot("4a_settings_dropdown_open");
                // The open list lives on the panel root; take it away before the window closes.
                field.panel?.visualTree.Q(className: "unity-base-dropdown")?.RemoveFromHierarchy();
            }
            window.Close(false); yield return new WaitForSecondsRealtime(.3f);
            // 내 정보: the week card, then the two delete questions (cancelled; nothing is sent).
            hud.ShowPage(MenuPage.Profile); yield return Shot("4b_profile_week_card");
            hud.DeleteAccount(); yield return Shot("4c_delete_ask");
            hud.DeleteAccount(); yield return Shot("4d_delete_confirm");
            hud.Profile.CancelDelete();
            game.OpenMainMenu(); hud.SelectMenu(MenuAction.Credits); yield return Shot("3c_credits"); hud.CloseCredits();
            game.FaceLogout(false);
            game.OpenMainMenu(); yield return new WaitForSecondsRealtime(.5f);
        }

        private IEnumerator RunShots()
        {
            RuntimeFakeCamera.Running = false;
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = PlayStyle.FullBody });
            var data = (IHudData)game; float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 60) { failure ??= "the camera run did not start"; yield break; } yield return null; }
            RuntimeFakeCamera.Running = true;
            var run = game.Session; run.Invincible = true;

            // 1. A wall monkey on the left wall a few chunks ahead; the runner stays in the middle lane, then steps left.
            Branch(run, SectionKind.Mine);
            StuckMonkeyView monkey = null; float placing = Time.realtimeSinceStartup;
            while (monkey == null && Time.realtimeSinceStartup - placing < 60)
            {
                int here = RouteSurface.SequenceAt(run.Runner.Z);
                foreach (var a in game.Map.Active)
                {
                    if (a.Chunk == null || monkey != null) continue;
                    int seq = Mathf.RoundToInt(a.Chunk.Entry.position.z / RouteSurface.Length);
                    if (seq >= here + 2 && MineRescuePlan.OnFootAt(seq))
                    {
                        game.Content.PlaceTutorialMonkey(a.Chunk, seq, -1);
                        foreach (var m in game.Content.StuckMonkeys) if (m != null && m.Sequence == seq) monkey = m;
                    }
                }
                yield return null;
            }
            if (monkey == null) { failure ??= "could not place a wall monkey"; yield break; }
            bool far = false;
            while (!monkey.Popped && Time.realtimeSinceStartup - began < 300)
            {
                float ahead = monkey.transform.position.z - run.Runner.Z;
                if (run.Runner.Lane != 0 && ahead > 16f) run.Runner.Command(run.Runner.Lane < 0 ? MotionCommand.Right : MotionCommand.Left);
                if (!far && ahead < 14f) { yield return Shot("1a_wall_monkey_14m", false); far = true; run.Runner.Command(MotionCommand.Left); }
                if (far && ahead < 7f) { yield return Shot("1b_wall_monkey_7m", false); break; }
                yield return null;
            }
            yield return new WaitForSeconds(1.5f);

            // 5. A mine obstacle hit for comparison: the runner keeps its lane with the shield off until it staggers.
            yield return HitShots(run, "5m_mine_hit");
            run.Invincible = true;

            // 5 and 2. The zoo: missed fences and bars (the fake runner never jumps), the lion close, then its pounce.
            var zoo = game.GetComponent<Presentation.Map.ZooMapView>();
            Branch(run, SectionKind.Zoo);
            float t0 = Time.realtimeSinceStartup;
            while (!(zoo.Chase.Active && zoo.Chase.Judging && !zoo.Chase.InGrace)) { if (Time.realtimeSinceStartup - t0 > 60) { failure ??= "zoo did not start"; yield break; } yield return null; }
            yield return HitShots(run, "5z_zoo_hit");
            yield return HitShots(run, "5z_zoo_hit2");
            run.Invincible = true;
            yield return new WaitForSeconds(1f);
            run.ForceCatch();
            var capture = game.Capture;
            foreach (float at in new[] { .25f, .55f, .8f, 1.05f, 1.5f })
            {
                while (capture.Active && capture.Age < at) yield return null;
                yield return Shot("2_pounce_" + at.ToString("0.00") + "s", false);
            }

            // 3. The result of the camera run, after the score count.
            t0 = Time.realtimeSinceStartup;
            while (run.Flow.State != GameFlowState.Result) { if (Time.realtimeSinceStartup - t0 > 20) { failure ??= "no result"; yield break; } yield return null; }
            yield return new WaitForSecondsRealtime(2.6f);
            yield return Shot("3a_result_camera");
            notes.Add("result shown, calibrate button: " + game.Hud.CalibrationAvailable);
        }

        // Straight onto the branch of this map past the cart fork (the zoo shots' route trick).
        private void Branch(RunSession run, SectionKind kind)
        {
            var plan = new RoutePlan(run.Config, 723); Presentation.Map.ZooMapView.Register(plan);
            int lane = 0; for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(CartFork.FirstChunk, l)) == kind) lane = l;
            plan.UpdateChoice(CartFork.Decision + 1, lane);
            RouteSurface.UsePlan(plan); run.Reset(); run.Invincible = true;
            float start = CartFork.DestinationChunk * RouteSurface.Length - 3f;
            run.Runner.SetStartZ(start); game.Map.Reset(); game.Map.Tick(start);
        }

        // The shield off until the runner staggers, then two shots of the hit (0.1 s and 0.35 s after it).
        private IEnumerator HitShots(RunSession run, string name)
        {
            run.Invincible = false; int before = run.Staggers; float t0 = Time.realtimeSinceStartup;
            while (run.Staggers == before && run.Flow.State == GameFlowState.Running) { if (Time.realtimeSinceStartup - t0 > 60) { notes.Add(name + ": no hit in 60 s"); run.Invincible = true; yield break; } yield return null; }
            run.Invincible = true;
            float hitAt = Time.unscaledTime;
            while (Time.unscaledTime - hitAt < .1f) yield return null;
            yield return Shot(name + "_0.10s", false);
            while (Time.unscaledTime - hitAt < .35f) yield return null;
            yield return Shot(name + "_0.35s", false);
            notes.Add(name + " section " + run.Section.Kind + " at " + Mathf.RoundToInt(run.Runner.Z) + " m, gap " + run.ChaseGap.ToString("0.0"));
            yield return new WaitForSeconds(1.2f);
        }

        private IEnumerator Shot(string name, bool settle = true)
        {
            if (settle) yield return new WaitForSecondsRealtime(.9f);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(output, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return null;
            Debug.Log("POLISH_SHOTS shot " + name);
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 420) Finish("timeout"); }
        private void Finish(string error)
        {
            if (done) return; done = true; Time.timeScale = 1f;
            if (error == null) Debug.Log("POLISH_SHOTS_PASS " + output); else Debug.LogError("POLISH_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

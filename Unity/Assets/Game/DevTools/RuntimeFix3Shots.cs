#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using Mongscape.Application;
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
    //   monkeys: the real route: the cart ride (no monkey, no bubble), the mine fork, then a planned wall monkey on the
    //          walking part, its HELP!! bubble and the rescue.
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
            if (mode == "run") yield return Run(); else if (mode == "monkeys") yield return RouteMonkeys(); else yield return Menus();
            Finish(failure);
        }

        // Every screen with the webcam corner, as for a camera player (full body), then a camera run to its result. Each shot
        // also checks what sits under the corner at this window size (CameraLayoutCheck) and writes camera-layout.txt.
        private IEnumerator Menus()
        {
            var hud = game.Hud; var data = (IHudData)game;
            data.PreviewStyle(PlayStyle.FullBody); data.Player.Style = PlayStyle.FullBody;
            hud.ShowPage(MenuPage.None); yield return Shot("a00_title");
            game.OpenLogin(); yield return Shot("a00b_login");
            hud.ShowPage(MenuPage.SignUp); yield return Shot("a00c_signup");
            game.OpenMainMenu(); yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("a01_main_person");
            RuntimeFakeCamera.Person = false; yield return Shot("a02_main_nobody"); RuntimeFakeCamera.Person = true;
            hud.ShowPage(MenuPage.Setup); yield return Shot("a03_playmode");
            hud.ShowPage(MenuPage.Ranking); yield return Shot("a04_ranking");
            hud.ShowPage(MenuPage.Help); yield return Shot("a05_help");
            game.OpenMainMenu(); hud.SelectMenu(MenuAction.Credits); yield return Shot("a06_credits"); hud.CloseCredits();
            hud.ShowTutorialChoice(); yield return Shot("a06b_tutorial_chapters");
            game.Account.SignInMember(new AccountProfile { id = "ui-review", name = "탈옥왕", weight = 65, style = (int)PlayStyle.FullBody, goal = 180, coins = 18, unlocked = new[] { 11, 12, 21, 41, 71 } }, "synthetic-ui-review");
            data.Player.Style = PlayStyle.FullBody;
            hud.ShowPage(MenuPage.Profile); yield return Shot("a06c_profile");
            hud.ShowPage(MenuPage.Week); hud.WeekCard.Show(81, new double[] { 12, 0, 25, 18, 26, 0, 0 }, new double[] { 34, 21, 26 }, 4, false); yield return Shot("a06d_week");
            game.OpenMainMenu(); yield return Shot("a06e_main_member");
            game.OpenTraits(); yield return Shot("a06f_traits"); game.CloseTraits();
            var window = FindFirstObjectByType<SettingsWindow>();
            game.OpenSettings(); window.ShowPage("body"); yield return Shot("a07_settings_body"); window.Close(false);
            game.OpenMainMenu(); yield return new WaitForSecondsRealtime(.5f);
            // A camera run (the fake webcam stands still for the calibration), then its result.
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = PlayStyle.FullBody });
            float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 60) { failure ??= "the camera run did not start"; yield break; } yield return null; }
            game.Session.Invincible = true; yield return new WaitForSecondsRealtime(4f);
            game.TogglePause(); yield return Shot("a07b_pause"); game.TogglePause();
            yield return new WaitForSecondsRealtime(4f);
            game.Session.Invincible = false; game.Session.ForceCatch();
            while (game.Session.Flow.State != GameFlowState.Result) yield return null;
            yield return new WaitForSecondsRealtime(3.5f); yield return Shot("a08_result");
            hud.Result.ShowInfo(true); yield return Shot("a09_result_kcal_info"); hud.Result.ShowInfo(false);
            hud.Result.ShowMore(true); yield return Shot("a10_result_more"); hud.Result.ShowMore(false);
            File.WriteAllLines(Path.Combine(output, "camera-layout.txt"), layout);
            if (layoutHits > 0) failure ??= layoutHits + " elements under the webcam corner";
            game.ExitToMenu(); yield return new WaitForSecondsRealtime(1f);
        }
        private readonly System.Collections.Generic.List<string> layout = new System.Collections.Generic.List<string>();
        private int layoutHits;
        // What sits under the webcam corner on the shown screen at this window size (nothing is drawn there when hidden).
        private IEnumerator CheckLayout(string name)
        {
            UiLayoutProbe.Clear(); UiLayoutProbe.Recording = true;
            yield return null; yield return new WaitForEndOfFrame();
            UiLayoutProbe.Recording = false;
            var boxes = new System.Collections.Generic.List<CameraLayoutCheck.Box>(CameraLayoutCheck.RecordedBoxes());
            boxes.AddRange(CameraLayoutCheck.ToolkitBoxes());
            var slot = game.Hud.Hidden ? Rect.zero : game.Hud.CameraSlot(game.Session.Flow.State);
            var hits = slot.width > 0 ? CameraLayoutCheck.Overlaps(boxes, new Vector2Int(Screen.width, Screen.height)) : new System.Collections.Generic.List<string>();
            layoutHits += hits.Count;
            string corner = slot.width <= 0 ? "no corner" : slot == HUDPresenter.CameraCorner ? "corner" : "OTHER corner " + slot;
            if (slot.width > 0 && slot != HUDPresenter.CameraCorner) layoutHits++;
            string line = name + "	" + Screen.width + "x" + Screen.height + "	" + corner + "	" + boxes.Count + " boxes	" + hits.Count + " under the corner" + (hits.Count > 0 ? ": " + string.Join("; ", hits) : "");
            layout.Add(line); Debug.Log("CAMLAYOUT " + line);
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
                    if (left == null && seq >= here + 2 && MineRescuePlan.OnFootAt(seq)) { game.Content.PlaceTutorialMonkey(a.Chunk, seq, -1); left = Find(seq); }
                    else if (right == null && left != null && seq > left.Sequence && MineRescuePlan.OnFootAt(seq)) { game.Content.PlaceTutorialMonkey(a.Chunk, seq, 1); right = Find(seq); }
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
        private IEnumerator RouteMonkeys()
        {
            game.KeyStepsOverride = 130f; game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = PlayStyle.Keyboard });
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running) yield return null;
            var run = game.Session; run.Invincible = true;
            int rideShots = 0, onCart = 0; float dismountZ = -1f; bool wasRiding = false;
            StuckMonkeyView target = null; bool help = false, close = false, heart = false;
            while (!done && Time.realtimeSinceStartup - began < 240 && !heart)
            {
                var plan = RouteSurface.ActivePlan; float z = run.Runner.Z;
                bool riding = run.Runner.Riding;
                if (wasRiding && !riding) { dismountZ = z; Debug.Log("FIX3_MONKEYS stepped off the cart at " + Mathf.RoundToInt(z) + "m"); }
                wasRiding = riding;
                // While riding: no wall monkey on or next to the cart, and no bubble up.
                if (riding)
                    foreach (var m in game.Content.StuckMonkeys)
                        if (m != null && m.isActiveAndEnabled && (m.Bubble.Current == MonkeyBubble.State.Help || !MineRescuePlan.OnFootAt(m.Sequence))) onCart++;
                if (riding && rideShots < 2 && RouteSurface.CartProgress(z) > .3f + rideShots * .4f) { yield return Capture("c0" + (++rideShots) + "_cart_ride_no_monkey"); }
                if (plan != null && plan.ForkWindow(z))
                {
                    int sequence = RouteSurface.SequenceAt(z), lane = 0;
                    for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(sequence, l)) == SectionKind.Mine) lane = l;
                    if (run.Runner.Lane != lane) run.Runner.Command(lane < 0 ? MotionCommand.Left : lane > 0 ? MotionCommand.Right : MotionCommand.Center);
                }
                else if (!riding)
                {
                    if (target == null)
                        foreach (var m in game.Content.StuckMonkeys)
                            if (m != null && m.isActiveAndEnabled && !m.Popped && m.transform.position.z > z + 5f && m.Sequence > RouteSurface.SequenceAt(z) - 1) { target = m; break; }
                    if (target != null)
                    {
                        float ahead = target.transform.position.z - z;
                        if (ahead < 40f && run.Runner.Lane != target.Side) run.Runner.Command(target.Side < 0 ? MotionCommand.Left : MotionCommand.Right);
                        if (!help && target.Bubble.Current == MonkeyBubble.State.Help) { yield return new WaitForSeconds(.35f); yield return Capture("c03_walk_help_" + Mathf.RoundToInt(target.Bubble.DistanceAhead) + "m"); help = true; }
                        if (help && !close && ahead < 11f) { yield return Capture("c04_walk_help_close"); close = true; }
                        if (close && ahead < run.CurrentSpeed * .8f) run.Command(target.Side < 0 ? MotionCommand.ReachLeft : MotionCommand.ReachRight);
                        if (target.Popped) { yield return new WaitForSeconds(.3f); yield return Capture("c05_rescued_heart"); heart = true; }
                    }
                }
                yield return null;
            }
            Debug.Log("FIX3_MONKEYS cart frames with a monkey or bubble: " + onCart + "; monkey chunk " + (target != null ? target.Sequence : -1)
                + " at " + (target != null ? Mathf.RoundToInt(MineRescuePlan.RouteZ(target.Sequence)) : -1) + "m, " + (target != null && dismountZ >= 0 ? Mathf.RoundToInt(MineRescuePlan.RouteZ(target.Sequence) - dismountZ) : -1)
                + "m after the cart; rescued " + run.MineRescue.Rescued);
            if (onCart > 0) failure ??= "a monkey or its bubble showed on the cart";
            if (!heart || run.MineRescue.Rescued < 1) failure ??= "no planned monkey was rescued on foot";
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
            yield return CheckLayout(name);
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

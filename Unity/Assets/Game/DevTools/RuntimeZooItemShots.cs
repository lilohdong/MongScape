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

namespace Mongscape.DevTools
{
    // --mongscape-zoo-item-shots (with --mongscape-fake-camera, --mongscape-review-output <dir>, --mongscape-audit-size WxH):
    // the zoo keeps no items (owner 2026-12-02). A member with both item traits runs the camera style to the first fork, takes the
    // zoo and is shot in the middle of the zoo and on the return chunk back to three lanes. zoo-item-shots.txt lists the items of
    // every active chunk at each shot; any item in a zoo chunk fails the run.
    public sealed class RuntimeZooItemShots : MonoBehaviour
    {
        private GameBootstrap game; private string output; private float began; private bool done;
        private readonly List<string> lines = new List<string>();
        private string failure;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--mongscape-zoo-item-shots") >= 0) new GameObject("Zoo item shots").AddComponent<RuntimeZooItemShots>();
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "ZooItemShots");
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
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            // Both item traits (Shield Lv1 = 11, Call Lv1 = 41): items would appear on every walking chunk the odds pick.
            game.Account.SignInMember(new AccountProfile { id = "zoo-items", name = "아이템", unlocked = new[] { 11, 41 } }, "");
            Debug.Log("ZOO_ITEM_SHOTS size " + Screen.width + "x" + Screen.height + " items " + game.RunItems().Count);
            if (game.RunItems().Count < 2) failure ??= "the member has no items";
            yield return Run();
            File.WriteAllLines(Path.Combine(output, "zoo-item-shots.txt"), lines);
            Finish(failure);
        }

        private IEnumerator Run()
        {
            RuntimeFakeCamera.Running = false;
            game.StartPlayerRun(new PlayerProfile { Name = "아이템", Weight = "65", Style = PlayStyle.FullBody });
            var data = (IHudData)game;
            float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 60) { failure ??= "the camera run did not start"; yield break; } yield return null; }
            RuntimeFakeCamera.Running = true;
            var run = game.Session; run.Invincible = true;
            var zoo = game.GetComponent<ZooMapView>(); var cues = game.Hud.Cues;
            int stage = 0;
            while (!done && Time.realtimeSinceStartup - began < 600)
            {
                var runner = run.Runner; var plan = RouteSurface.ActivePlan;
                if (plan != null && plan.ForkWindow(runner.Z)) Pick(run, plan);
                else if (runner.Riding && runner.Lane != 0) runner.Command(MotionCommand.Center);
                if (cues.Track.Phase == CuePhase.Showing)
                {
                    var action = cues.Track.Action;
                    if (action == CueAction.Jump) runner.Command(MotionCommand.Jump);
                    else if (action == CueAction.ArmsUp) runner.Command(MotionCommand.ArmsUp);
                    else if (action == CueAction.Crouch) runner.Command(MotionCommand.Crouch);
                    else if (action == CueAction.ReachLeft) run.Command(MotionCommand.ReachLeft);
                    else if (action == CueAction.ReachRight) run.Command(MotionCommand.ReachRight);
                    else if (action == CueAction.Knees && StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
                }
                if (run.InStair && StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
                int sequence = RouteSurface.SequenceAt(runner.Z);
                switch (stage)
                {
                    case 0:
                        if (zoo != null && zoo.Chase.Active && zoo.Chase.Phase == ZooPhase.Song && zoo.Chase.Distance >= zoo.Chase.Length * .5f)
                        { yield return Capture("01_zoo_middle"); stage = 1; }
                        break;
                    case 1:
                        // The return chunk: the zoo stay's last chunk, where the lane lock lifts.
                        if (plan != null && SectionSpan.ItemFree(plan, sequence) && plan.TypeAt(sequence) == 3 && runner.Z - sequence * RouteSurface.Length >= 4f)
                        { yield return Capture("02_zoo_return_three_lanes"); stage = 2; done = true; }
                        break;
                }
                yield return null;
            }
            if (stage < 2) failure ??= "stopped at stage " + stage;
        }
        private void Pick(RunSession run, RoutePlan plan)
        {
            int sequence = RouteSurface.SequenceAt(run.Runner.Z), lane = run.Runner.Lane;
            for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(sequence, l)) == SectionKind.Zoo) lane = l;
            if (run.Runner.Lane != lane) run.Runner.Command(lane < 0 ? MotionCommand.Left : lane > 0 ? MotionCommand.Right : MotionCommand.Center);
        }
        private IEnumerator Capture(string name)
        {
            var run = game.Session; float scale = Time.timeScale;
            Time.timeScale = 0f;
            yield return null; yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null; yield return null;
            var plan = RouteSurface.ActivePlan;
            lines.Add(name + "\t" + Screen.width + "x" + Screen.height + "\trunner z " + run.Runner.Z.ToString("0.0") + " chunk " + RouteSurface.SequenceAt(run.Runner.Z)
                + " oneLane " + run.Runner.OneLane + " run items " + game.RunItems().Count);
            foreach (var active in game.Map.Active)
            {
                var chunk = active.Chunk; int items = 0, floor = 0;
                foreach (var pickup in chunk.Pickups) if (pickup != null && pickup.gameObject.activeInHierarchy) items++;
                foreach (var peel in chunk.DynamicFloorItems) if (peel != null && peel.gameObject.activeInHierarchy) floor++;
                if (chunk.FloorItems != null) foreach (var peel in chunk.FloorItems) if (peel != null && peel.gameObject.activeInHierarchy) floor++;
                bool zooStay = SectionSpan.ItemFree(plan, chunk.Sequence);
                lines.Add("  chunk " + chunk.Sequence + " type " + active.Type + (zooStay ? " zoo" : "") + " items " + items + " floor " + floor);
                if (zooStay && items + floor > 0) failure ??= name + ": chunk " + chunk.Sequence + " has " + items + " items and " + floor + " floor items";
            }
            Debug.Log("ZOO_ITEM_SHOTS shot " + string.Join(" | ", lines.GetRange(lines.Count - 1 - game.Map.Active.Count, game.Map.Active.Count + 1)));
            Time.timeScale = scale;
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 660) Finish("timeout"); }
        private void Finish(string error)
        {
            done = true; Time.timeScale = 1f;
            if (error == null) Debug.Log("ZOO_ITEM_SHOTS_PASS " + output); else Debug.LogError("ZOO_ITEM_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

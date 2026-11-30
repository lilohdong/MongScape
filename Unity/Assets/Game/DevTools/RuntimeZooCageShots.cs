#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Presentation;
using Mongscape.Presentation.Map;
using UnityEngine;

namespace Mongscape.DevTools
{
    // --mongscape-zoo-cage-shots full|upper (with --mongscape-fake-camera, --mongscape-review-output <dir>,
    // --mongscape-audit-size WxH): the zoo monkey cages in a real camera run. A bot takes the first fork to the zoo, answers the
    // fence and bar cues, and shoots the first cage as it comes into view, with the reach cue just before the reach, and the
    // heart after the reach; the second cage is left shut and shot as it is missed. cage-shots.txt lists the shots.
    public sealed class RuntimeZooCageShots : MonoBehaviour
    {
        private GameBootstrap game; private string output; private PlayStyle style; private float began; private bool done;
        private readonly List<string> lines = new List<string>();
        private string failure;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-zoo-cage-shots");
            if (at < 0) return;
            var tool = new GameObject("Zoo cage shots").AddComponent<RuntimeZooCageShots>();
            tool.style = at + 1 < a.Length && a[at + 1] == "upper" ? PlayStyle.UpperBody : PlayStyle.FullBody;
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "ZooCageShots");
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
            Debug.Log("ZOO_CAGE_SHOTS size " + Screen.width + "x" + Screen.height + " style " + style);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            yield return Run();
            File.WriteAllLines(Path.Combine(output, "cage-shots.txt"), lines);
            Finish(failure);
        }

        private IEnumerator Run()
        {
            RuntimeFakeCamera.Running = false;
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = style });
            var data = (IHudData)game;
            float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 60) { failure ??= "the camera run did not start"; yield break; } yield return null; }
            RuntimeFakeCamera.Running = true;
            var run = game.Session; run.Invincible = true;
            var zoo = game.GetComponent<ZooMapView>(); var cues = game.Hud.Cues;
            int stage = 0; int startMonkeys = 0;
            while (!done && Time.realtimeSinceStartup - began < 600)
            {
                var runner = run.Runner; var plan = RouteSurface.ActivePlan;
                if (plan != null && plan.ForkWindow(runner.Z)) Pick(run, plan);
                else if (runner.Riding && runner.Lane != 0) runner.Command(MotionCommand.Center);
                // Fences and bars: answer their cues (the cage cues are handled below).
                if (cues.Track.Phase == CuePhase.Showing)
                {
                    var action = cues.Track.Action;
                    if (action == CueAction.Jump) runner.Command(MotionCommand.Jump);
                    else if (action == CueAction.ArmsUp) runner.Command(MotionCommand.ArmsUp);
                    else if (action == CueAction.Crouch) runner.Command(MotionCommand.Crouch);
                    else if (action == CueAction.Knees && StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
                }
                if (run.InStair && StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
                if (zoo != null && zoo.Chase.Active && zoo.Cages.Count >= 2)
                {
                    var first = zoo.Cages[0]; var second = zoo.Cages[1]; var rescue = zoo.Chase.Rescue;
                    bool reachCue = cues.Track.Phase == CuePhase.Showing && (cues.Track.Action == CueAction.ReachLeft || cues.Track.Action == CueAction.ReachRight);
                    switch (stage)
                    {
                        case 0:
                            if (first.Bubble.Current == MonkeyBubble.State.Help && first.Bubble.DistanceAhead <= MonkeyBubble.ShowDistance - 2f)
                            { startMonkeys = run.Troop.Rescued; yield return Capture("01_cage_in_view", rescue, zoo, 0); stage = 1; }
                            break;
                        case 1:
                            if (reachCue && cues.Track.Age(Time.unscaledTime) >= .15f) { yield return Capture("02_cage_reach_cue", rescue, zoo, 0); stage = 2; }
                            break;
                        case 2:
                            run.Command(first.Side < 0 ? MotionCommand.ReachLeft : MotionCommand.ReachRight);
                            if (first.Opened)
                            {
                                float until = Time.realtimeSinceStartup + .45f;
                                while (Time.realtimeSinceStartup < until) yield return null;
                                yield return Capture("03_cage_rescued_heart", rescue, zoo, 0);
                                if (run.Troop.Rescued <= startMonkeys) failure ??= "the cage rescue did not add a monkey";
                                stage = 3;
                            }
                            else if (rescue.IsJudged(0)) { failure ??= "the first cage was missed while reaching"; stage = 3; }
                            break;
                        case 3:
                            // The second cage: no reach. Shot as it passes shut, the cue fading.
                            if (!rescue.IsJudged(1) && rescue.Cages[1].Distance - zoo.Chase.Distance <= 4f) { yield return Capture("04_cage_passing_shut", rescue, zoo, 1); stage = 4; }
                            break;
                        case 4:
                            if (rescue.IsJudged(1))
                            {
                                yield return Capture("05_cage_missed", rescue, zoo, 1);
                                if (rescue.WasRescued(1)) failure ??= "the second cage opened without a reach";
                                stage = 5; done = true;
                            }
                            break;
                    }
                }
                yield return null;
            }
            if (stage < 5) failure ??= "stopped at stage " + stage;
        }
        private void Pick(RunSession run, RoutePlan plan)
        {
            int sequence = RouteSurface.SequenceAt(run.Runner.Z), lane = run.Runner.Lane;
            for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(sequence, l)) == SectionKind.Zoo) lane = l;
            if (run.Runner.Lane != lane) run.Runner.Command(lane < 0 ? MotionCommand.Left : lane > 0 ? MotionCommand.Right : MotionCommand.Center);
        }
        private IEnumerator Capture(string name, ZooRescueJudge rescue, ZooMapView zoo, int cage)
        {
            var run = game.Session; float scale = Time.timeScale;
            Time.timeScale = 0f;
            yield return null; yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null; yield return null;
            var cues = game.Hud.Cues;
            string line = name + "\t" + Screen.width + "x" + Screen.height + "\t" + style + "\tcage " + cage + " side " + rescue.Cages[cage].Side
                + " ahead " + (rescue.Cages[cage].Distance - zoo.Chase.Distance).ToString("0.0") + "m\tcue " + (cues.Visible ? ActionCueText.Line(cues.Action, style) + " " + cues.Phase : "none")
                + "\tbubble " + zoo.Cages[cage].Bubble.Current + "\topened " + zoo.Cages[cage].Opened + "\tmonkeys " + run.Troop.Rescued + "\tgap " + run.ChaseGap.ToString("0.0");
            lines.Add(line); Debug.Log("ZOO_CAGE_SHOTS shot " + line);
            Time.timeScale = scale;
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 660) Finish("timeout"); }
        private void Finish(string error)
        {
            done = true; Time.timeScale = 1f;
            if (error == null) Debug.Log("ZOO_CAGE_SHOTS_PASS " + output); else Debug.LogError("ZOO_CAGE_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

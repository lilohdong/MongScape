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
using UnityEngine.UIElements;

namespace Mongscape.DevTools
{
    // --mongscape-cue-shots full|upper (with --mongscape-fake-camera, --mongscape-review-output <dir>, --mongscape-audit-size WxH):
    // the bottom action cues (owner 2026-12-01) in a real camera run. A bot runs three laps (mine, zoo, prison), photographs
    // each cue the first time it shows in each section, then does the move (one jump is also shot green). cue-layout.txt lists
    // each shot with the cue box and what it overlaps (the webcam corner, the pose window, the rest of the run HUD).
    public sealed class RuntimeCueShots : MonoBehaviour
    {
        private GameBootstrap game; private string output; private PlayStyle style; private float began; private bool done, shooting;
        private readonly HashSet<string> shot = new HashSet<string>();
        private readonly List<string> lines = new List<string>();
        private string failure; private int overlaps, forks;
        // --mongscape-cue-only Side,Knees: shoot only these cues (once each, any section) and stop when they are all in.
        private HashSet<CueAction> only;
        private static readonly SectionKind[] Destinations = { SectionKind.Mine, SectionKind.Zoo, SectionKind.Prison };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-cue-shots");
            if (at < 0) return;
            var tool = new GameObject("Cue shots").AddComponent<RuntimeCueShots>();
            tool.style = at + 1 < a.Length && a[at + 1] == "upper" ? PlayStyle.UpperBody : PlayStyle.FullBody;
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "CueShots");
            Directory.CreateDirectory(output);
            int o = Array.IndexOf(args, "--mongscape-cue-only");
            if (o >= 0 && o + 1 < args.Length)
            {
                only = new HashSet<CueAction>();
                foreach (var name in args[o + 1].Split(',')) if (Enum.TryParse(name, out CueAction a)) only.Add(a);
            }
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
            Debug.Log("CUE_SHOTS size " + Screen.width + "x" + Screen.height + " style " + style);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            yield return Run();
            File.WriteAllLines(Path.Combine(output, "cue-layout.txt"), lines);
            if (overlaps > 0) failure ??= overlaps + " cue overlaps";
            Finish(failure);
        }

        private IEnumerator Run()
        {
            // The fake webcam stands still for the calibration, then runs in place for the pace.
            RuntimeFakeCamera.Running = false;
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = style });
            var data = (IHudData)game;
            float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 60) { failure ??= "the camera run did not start"; yield break; } yield return null; }
            RuntimeFakeCamera.Running = true;
            var run = game.Session; run.Invincible = true;
            var cues = game.Hud.Cues;
            forks = 0; bool inFork = false, greenShot = false;
            while (!done && Time.realtimeSinceStartup - began < 600)
            {
                var runner = run.Runner; var plan = RouteSurface.ActivePlan; float z = runner.Z;
                bool fork = plan != null && plan.ForkWindow(z);
                if (fork && !inFork) forks++;
                inFork = fork;
                if (forks > Destinations.Length) break;
                var section = run.Section.Kind;
                var track = cues.Track;
                if (track.Phase == CuePhase.Showing)
                {
                    var action = track.Action; string id = only != null ? action.ToString() : section + "_" + action;
                    bool wanted = only == null || only.Contains(action);
                    if (wanted && !shot.Contains(id) && track.Age(Time.unscaledTime) >= .2f)
                    {
                        shot.Add(id);
                        yield return Capture((shot.Count).ToString("00") + "_" + section.ToString().ToLowerInvariant() + "_" + action.ToString().ToLowerInvariant());
                    }
                    else if (shot.Contains(id) || !wanted) Act(run, action, fork, plan);
                    if (only != null && shot.Count >= only.Count) break;
                    if (only == null && !greenShot && action == CueAction.Jump && shot.Contains(id))
                    {
                        // One cue answered: the green moment.
                        float until = Time.realtimeSinceStartup + 1f;
                        while (cues.Track.Phase == CuePhase.Showing && Time.realtimeSinceStartup < until) { Act(run, action, fork, plan); yield return null; }
                        if (cues.Track.Phase == CuePhase.Done) { yield return Capture(section.ToString().ToLowerInvariant() + "_jump_done_green"); greenShot = true; }
                    }
                }
                else
                {
                    if (fork) Pick(run, plan, forks);
                    else if (runner.Riding && runner.Lane != 0) runner.Command(MotionCommand.Center);
                    else if (!runner.Riding) Steer(run);
                }
                // On the stairs (after their cue), keep the knees going.
                if (run.InStair && StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
                yield return null;
            }
            Debug.Log("CUE_SHOTS seen " + string.Join(", ", shot));
        }
        private void Act(RunSession run, CueAction action, bool fork, RoutePlan plan)
        {
            var runner = run.Runner;
            switch (action)
            {
                case CueAction.Jump: runner.Command(MotionCommand.Jump); break;
                case CueAction.Crouch: case CueAction.Hide: runner.Command(MotionCommand.Crouch); break;
                case CueAction.Side: runner.Command(runner.Lane <= 0 ? MotionCommand.Right : MotionCommand.Left); break;
                case CueAction.LeanLeft: runner.Command(MotionCommand.Left); break;
                case CueAction.LeanRight: runner.Command(MotionCommand.Right); break;
                case CueAction.ReachLeft: run.Command(MotionCommand.ReachLeft); break;
                case CueAction.ReachRight: run.Command(MotionCommand.ReachRight); break;
                case CueAction.Knees: if (StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep); break;
                case CueAction.ArmsUp: runner.Command(MotionCommand.ArmsUp); break;
                case CueAction.Fork: if (fork) Pick(run, plan, forks); break;
            }
        }
        // Lap by lap: the mine, the zoo, the prison.
        private void Pick(RunSession run, RoutePlan plan, int forks)
        {
            var want = Destinations[Mathf.Clamp(forks - 1, 0, Destinations.Length - 1)];
            int sequence = RouteSurface.SequenceAt(run.Runner.Z), lane = run.Runner.Lane;
            for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(sequence, l)) == want) lane = l;
            if (run.Runner.Lane != lane) run.Runner.Command(lane < 0 ? MotionCommand.Left : lane > 0 ? MotionCommand.Right : MotionCommand.Center);
        }
        // On foot: into the lane of a wall monkey coming up (so its reach cue shows).
        private void Steer(RunSession run)
        {
            float z = run.Runner.Z;
            foreach (var m in game.Content.StuckMonkeys)
            {
                if (m == null || !m.isActiveAndEnabled || m.Popped) continue;
                float ahead = m.transform.position.z - z;
                if (ahead < 3f || ahead > 40f) continue;
                if (run.Runner.Lane != m.Side) run.Runner.Command(m.Side < 0 ? MotionCommand.Left : MotionCommand.Right);
                return;
            }
        }

        // Frozen for the frame; the cue box is checked against the corner and the run HUD.
        private IEnumerator Capture(string name)
        {
            while (shooting) yield return null;
            shooting = true;
            var run = game.Session; bool was = run.Invincible; float scale = Time.timeScale;
            Time.timeScale = 0f; run.Invincible = false;
            yield return null; yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null; yield return null;
            var view = game.Hud.RunView;
            var cue = view.Root.Frame.WorldToLocal(view.Cue.Box.worldBound);
            var hits = new List<string>();
            foreach (var other in ActionCueView.Neighbours) if (cue.Overlaps(other.Rect)) hits.Add(other.What);
            hits.AddRange(CameraLayoutCheck.Overlaps(new[] { new CameraLayoutCheck.Box { Rect = cue, What = "action cue" } }, new Vector2Int(Screen.width, Screen.height)));
            overlaps += hits.Count;
            var line = name + "\t" + Screen.width + "x" + Screen.height + "\t" + ActionCueText.Line(game.Hud.Cues.Action, style) + "\tbox " + cue.x.ToString("0") + "," + cue.y.ToString("0") + " " + cue.width.ToString("0") + "x" + cue.height.ToString("0")
                + "\t" + (hits.Count == 0 ? "clear" : "OVERLAPS " + string.Join("; ", hits)) + "\tat " + Mathf.RoundToInt(run.Runner.Z) + "m";
            lines.Add(line); Debug.Log("CUE_SHOTS shot " + line);
            run.Invincible = was; Time.timeScale = scale; shooting = false;
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 660) Finish("timeout"); }
        private void Finish(string error)
        {
            if (done) return; done = true; Time.timeScale = 1f;
            if (error == null) Debug.Log("CUE_SHOTS_PASS " + output); else Debug.LogError("CUE_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

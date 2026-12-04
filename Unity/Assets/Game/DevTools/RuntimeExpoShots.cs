#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Presentation;
using UnityEngine;

namespace Mongscape.DevTools
{
    // --mongscape-expo-shots <fullbody|upper> (with --mongscape-fake-camera, --mongscape-review-output <dir>,
    // --mongscape-audit-size WxH): the exhibition fixes of 2026-12-03 on the camera style.
    //   01, 02  the main menu's camera corner with the right, then the left hand pointing (its arm lit in the cursor colour);
    //   10, 11  the step signal lit by a step, then dimmed after the steps stop;
    //   20, 21  the fork right after a held lean locked the rail, then the cart rushing to the split (fork/ holds a 30 fps
    //           frame sequence from the window to the walk, for the video);
    //   30      the step signal on the stairs (a knee, or an arm for the upper body).
    // expo-shots.txt lists each shot with the run state; a missed stage fails the run.
    public sealed class RuntimeExpoShots : MonoBehaviour
    {
        private const string Flag = "--mongscape-expo-shots";
        private GameBootstrap game; private string output, frames, still; private float began; private bool done, recording; private int frame;
        private PlayStyle style;
        private readonly List<string> lines = new List<string>();
        private string failure;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), Flag) >= 0) new GameObject("Expo shots").AddComponent<RuntimeExpoShots>();
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "ExpoShots");
            int s = Array.IndexOf(args, Flag);
            style = s + 1 < args.Length && args[s + 1] == "upper" ? PlayStyle.UpperBody : PlayStyle.FullBody;
            frames = Path.Combine(output, "fork");
            Directory.CreateDirectory(output); Directory.CreateDirectory(frames);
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
            StartCoroutine(Grabber());
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Menu();
            if (failure == null) yield return Run();
            File.WriteAllLines(Path.Combine(output, "expo-shots.txt"), lines);
            Finish(failure);
        }

        private IEnumerator Menu()
        {
            game.OpenMainMenu(); yield return new WaitForSecondsRealtime(1.5f);
            foreach (int hand in new[] { 16, 15 })
            {
                RuntimeFakeCamera.PointHand = hand;
                float until = Time.realtimeSinceStartup + 6;
                while (GesturePointer.Hand != hand && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSecondsRealtime(.8f);
                if (GesturePointer.Hand != hand) { failure ??= "the pointer did not take hand " + hand + " (" + GesturePointer.Hand + ")"; yield break; }
                yield return Still(hand == 16 ? "01_menu_hand_right" : "02_menu_hand_left", "pointer hand " + GesturePointer.Hand);
            }
            RuntimeFakeCamera.PointHand = 0; yield return new WaitForSecondsRealtime(.5f);
        }

        private IEnumerator Run()
        {
            RuntimeFakeCamera.Running = false; RuntimeFakeCamera.ArmSwing = false;
            // The upper body is framed from the waist up, close to the camera (as RuntimeCalibrationShots places it).
            if (style == PlayStyle.UpperBody) { RuntimeFakeCamera.Zoom = 1.9f; RuntimeFakeCamera.ShiftY = .25f; }
            game.StartPlayerRun(new PlayerProfile { Name = "전시", Weight = "65", Style = style });
            var data = (IHudData)game;
            float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 60) { failure ??= "the camera run did not start: " + game.Session.Flow.State + " calibration " + data.RunCalibration + " " + data.Calibration.Step + " pose " + data.PoseStatus; yield break; } yield return null; }
            Stepping(true);
            var run = game.Session; run.Invincible = true;
            var cues = game.Hud.Cues;
            int stage = 0; float stoppedAt = 0, lockedAt = -1; bool upper = style == PlayStyle.UpperBody;
            while (!done && stage < 6 && Time.realtimeSinceStartup - began < 600)
            {
                var runner = run.Runner; var plan = RouteSurface.ActivePlan; var steps = data.Steps;
                double now = Time.realtimeSinceStartupAsDouble;
                if (cues.Track.Phase == CuePhase.Showing)
                {
                    var action = cues.Track.Action;
                    if (action == CueAction.Jump) runner.Command(MotionCommand.Jump);
                    else if (action == CueAction.ArmsUp) runner.Command(MotionCommand.ArmsUp);
                    else if (action == CueAction.Crouch) runner.Command(MotionCommand.Crouch);
                    else if (action == CueAction.ReachLeft) run.Command(MotionCommand.ReachLeft);
                    else if (action == CueAction.ReachRight) run.Command(MotionCommand.ReachRight);
                }
                if (run.InStair && StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
                float lap = plan != null ? plan.LapDistance(runner.Z) : 0;
                bool banner = game.StartBanner > 0;
                switch (stage)
                {
                    case 0: // the fork: lean toward an open side rail a little into the window, record from there
                        if (plan != null && plan.ChoiceOpen(runner.Z) && lap >= CartFork.Start + 2f)
                        {
                            int seq = RouteSurface.SequenceAt(runner.Z), lane = plan.IsBlocked(seq, 1) ? -1 : 1;
                            if (!recording) { recording = true; Time.captureFramerate = 30; }
                            if (lap >= CartFork.Start + 4f && runner.Lane != lane) runner.Command(lane < 0 ? MotionCommand.Left : MotionCommand.Right);
                        }
                        if (plan != null && plan.ForkLocked(runner.Z) && lap >= CartFork.Start && lap < CartFork.End)
                        {
                            if (!plan.LockedEarly(RouteSurface.SequenceAt(runner.Z))) { failure ??= "the fork locked at Decision, not on the lean"; stage = 9; break; }
                            lockedAt = lap; stage = 1;
                        }
                        break;
                    case 1: // the sign pops right after the lock
                        if (lap >= lockedAt + 1.4f) { yield return Still("20_fork_locked", "locked at " + lockedAt.ToString("0.0") + " m, lap " + lap.ToString("0.0") + " m, rush " + run.ForkRush.ToString("0.00") + ", speed " + run.CurrentSpeed.ToString("0.0")); stage = 2; }
                        break;
                    case 2: // rushing
                        if (lap >= (lockedAt + CartFork.SplitEnd) * .5f) { yield return Still("21_fork_rush", "lap " + lap.ToString("0.0") + " m, rush " + run.ForkRush.ToString("0.00") + ", speed " + run.CurrentSpeed.ToString("0.0")); stage = 3; }
                        break;
                    case 3: // walking after the split: a step just lit its icon
                        if (recording && lap >= CartFork.End + 8f) { recording = false; Time.captureFramerate = 0; lines.Add("fork video: " + frame + " frames at 30 fps"); }
                        if (!recording && !runner.Riding && !run.InStair && steps != null && steps.Steps >= 6 && steps.Pop(now) > .6f && !steps.Stale(now) && steps.Bars(now) >= 2)
                        { yield return Still("10_steps_on", Describe(steps)); Stepping(false); stoppedAt = Time.realtimeSinceStartup; stage = 4; }
                        break;
                    case 4: // the steps stopped: dimmed
                        if (Time.realtimeSinceStartup - stoppedAt > StepFeedback.StaleSeconds + .5f && steps != null && steps.Stale(now))
                        { yield return Still("11_steps_dim", Describe(steps)); Stepping(true); stage = 5; }
                        break;
                    case 5: // the stairs
                        if (run.InStair && steps != null && (steps.Icon == StepIcon.Knee || steps.Icon == StepIcon.Arm) && steps.Pop(now) > .6f && run.StairProgress > .2f)
                        { yield return Still(upper ? "30_stairs_arm" : "30_stairs_knee", Describe(steps)); stage = 6; }
                        break;
                }
                yield return null;
            }
            recording = false; Time.captureFramerate = 0; Stepping(false);
            if (stage < 6) failure ??= "stopped at stage " + stage;
        }
        private void Stepping(bool on) { RuntimeFakeCamera.Running = on && style == PlayStyle.FullBody; RuntimeFakeCamera.ArmSwing = on && style == PlayStyle.UpperBody; }
        private string Describe(StepFeedback steps) => "icon " + steps.Icon + " side " + steps.Side + " steps " + steps.Steps + " bars " + steps.Bars(Time.realtimeSinceStartupAsDouble)
            + " spm " + Mathf.RoundToInt(steps.StepsPerMinute(Time.realtimeSinceStartupAsDouble)) + " stale " + steps.Stale(Time.realtimeSinceStartupAsDouble);

        private IEnumerator Grabber()
        {
            var end = new WaitForEndOfFrame();
            while (!done)
            {
                yield return end;
                if (!recording && still == null) continue;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (recording) File.WriteAllBytes(Path.Combine(frames, "f" + (frame++).ToString("0000") + ".jpg"), shot.EncodeToJPG(90));
                if (still != null) { File.WriteAllBytes(Path.Combine(output, still + ".png"), shot.EncodeToPNG()); Debug.Log("EXPO_SHOTS shot " + still + " " + shot.width + "x" + shot.height); still = null; }
                Destroy(shot);
            }
        }
        private IEnumerator Still(string name, string note)
        {
            lines.Add(name + "\t" + Screen.width + "x" + Screen.height + "\t" + note);
            still = name; while (still != null && !done) yield return null;
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 660) Finish("timeout"); }
        private void Finish(string error)
        {
            if (done) return; done = true; Time.timeScale = 1f; Time.captureFramerate = 0;
            RuntimeFakeCamera.Running = RuntimeFakeCamera.ArmSwing = false; RuntimeFakeCamera.PointHand = 0;
            if (error == null) Debug.Log("EXPO_SHOTS_PASS " + output); else Debug.LogError("EXPO_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

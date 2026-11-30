#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using Mongscape.Application;
using Mongscape.Bootstrap;
using Mongscape.Core;
using Mongscape.Domain;
using Mongscape.Presentation;
using UnityEngine;

namespace Mongscape.DevTools
{
    // --mongscape-prison-mock (with --mongscape-fake-camera, --mongscape-data <dir>, --mongscape-review-output <dir>): the six
    // scenes of the prison remake mock (plan mongscape-prison-remake), from a real camera run (the fake webcam, the real
    // webcam corner) steered into the prison, 1920x1080:
    //   s1 blackout and the flashlights coming   s2 hidden, crouched, the light over the head, the lock gauge
    //   s3 seen: red light, alarm                s4 the laser corridor entrance (ankle and chest beams)
    //   s5 a beam's blink warning                s6 the moment a beam is touched
    // The squat is the fake webcam squatting (the pose path crouches the runner and hides it). Scenes 1 to 3 are also
    // written as 30 fps frames (frames/) for a short video. No sound.
    public sealed class RuntimePrisonMockShots : MonoBehaviour
    {
        private GameBootstrap game; private string output, frames; private float began;
        private bool done, recording; private string still, failure; private int frame;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--mongscape-prison-mock") >= 0) new GameObject("Prison mock shots").AddComponent<RuntimePrisonMockShots>();
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true; AudioListener.volume = 0f;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "PrisonMock");
            frames = Path.Combine(output, "frames"); Directory.CreateDirectory(frames);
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
            Screen.SetResolution(1920, 1080, false);
            yield return new WaitForSecondsRealtime(1.5f);
            game.UseAccountServices(new RuntimeUiReview.ReviewAccountGateway());
            if (!RuntimeFakeCamera.Active) { Finish("run with --mongscape-fake-camera"); yield break; }
            RuntimeFakeCamera.Running = true; RuntimeFakeCamera.Squat = 0f;
            game.StartPlayerRun(new PlayerProfile { Name = "", Weight = "65", Style = PlayStyle.FullBody });
            var data = (IHudData)game;
            yield return Until(() => !game.IsLoading && !game.IsRevealing && game.Session.Flow.State == GameFlowState.Running && data.RunCalibration == RunCalibrationState.None, 90f);
            StartCoroutine(Grabber());
            var run = game.Session; run.Invincible = true; Time.timeScale = 1.5f;
            Debug.Log("PRISON_MOCK size " + Screen.width + "x" + Screen.height + " lanes " + (LaneRules.Right - LaneRules.Left + 1));
            // Into the prison: the driver steers the forks and steps the stairs (Update).
            yield return Until(() => run.Section.Kind == SectionKind.Prison && run.Prison.Set == 0, 600f);
            if (done) yield break;
            Debug.Log("PRISON_MOCK in the prison at " + Mathf.RoundToInt(run.Runner.Z) + "m");
            yield return Until(() => run.Prison.Phase == PrisonPhase.Approach, 120f);
            // From here on: real rules (no invincibility), the warden kept far enough to see every scene, 30 fps game time.
            Time.timeScale = 1f; Time.captureFramerate = 30; run.Invincible = false; run.Pursuit.Move(30f);
            recording = true;

            // 1. Blackout, then the flashlights' floor spots come up toward the door.
            yield return Until(() => run.Prison.Holding && run.Prison.HoldClock >= 1.15f, 20f);
            yield return Still("s1_blackout_light_coming");
            var search = FindFirstObjectByType<Mongscape.Presentation.Map.PrisonSearchView>();
            if (search != null) Debug.Log("PRISON_MOCK light " + search.Describe());
            // The player squats before the light arrives (hiding early is free).
            RuntimeFakeCamera.Running = false; RuntimeFakeCamera.Squat = 1f;
            // 2. Hidden under the sweep, the gauge filling.
            yield return Until(() => run.Prison.LightProgress >= .42f, 20f);
            Debug.Log("PRISON_MOCK s2 hidden " + run.Prison.Hidden + " crouching " + run.Runner.Crouching + " gauge " + run.Prison.LockGauge.ToString("0.00"));
            if (!run.Prison.Hidden) failure ??= "the squat did not hide the runner";
            yield return Still("s2_hidden_light_over");
            // 3. Up too soon: seen.
            yield return Until(() => run.Prison.LightProgress >= .6f, 20f);
            RuntimeFakeCamera.Squat = 0f; RuntimeFakeCamera.Running = true;
            yield return Until(() => run.Prison.Alarms > 0, 10f);
            // The beams' red phase and the HUD's red edge flash (it runs on real time: 0.12 s on, 0.12 s off, three times).
            float seenAt = Time.time, seenReal = Time.unscaledTime;
            yield return Until(() =>
            {
                float real = Time.unscaledTime - seenReal;
                return Time.time - seenAt > .1f && Mathf.Repeat(Time.time * 5f, 1f) < .5f && (real > .6f || Mathf.Repeat(real, .24f) < .09f);
            }, 5f);
            yield return Still("s3_seen_alarm");
            float stopAt = Time.time + 1.2f;
            yield return Until(() => Time.time >= stopAt, 5f);
            recording = false;
            Debug.Log("PRISON_MOCK video frames " + frame);

            // 4. The laser corridor seen from the end of the cell chunk.
            int cell = RouteSurface.SequenceAt(run.Runner.Z);
            float flat = (cell + 1) * RouteSurface.Length;
            yield return Until(() => run.Runner.Z >= flat - 6f, 20f);
            yield return Still("s4_laser_corridor");
            var beams = PrisonLasers.Layout(run.Prison.Visit);
            // 5. The first beam (ankle) blinks bright just before the runner; then a jump clears it.
            yield return Until(() => (flat + beams[0].Z - run.Runner.Z) / Mathf.Max(1f, run.CurrentSpeed) <= .5f, 20f);
            yield return Still("s5_laser_blink_warning");
            yield return Until(() => (flat + beams[0].Z - run.Runner.Z) / Mathf.Max(1f, run.CurrentSpeed) <= .2f, 5f);
            run.Runner.Command(MotionCommand.Jump);
            // 6. The chest beam is not ducked: touched.
            int touches = run.LaserTouches;
            yield return Until(() => run.LaserTouches > touches || run.Runner.Z > flat + beams[1].Z + 2f, 20f);
            Debug.Log("PRISON_MOCK touches " + run.LaserTouches + " staggering " + run.Runner.Stumbling + " gap " + run.ChaseGap.ToString("0.0"));
            if (run.LaserTouches <= touches) failure ??= "the chest beam was not touched";
            for (int i = 0; i < 3; i++) yield return null;
            yield return Still("s6_laser_touched");
            Finish(failure);
        }

        private void Update()
        {
            if (done) return;
            if (Time.realtimeSinceStartup - began > 900f) { Finish("timeout"); return; }
            if (game == null || game.Session == null || game.Session.Flow.State != GameFlowState.Running || game.Session.Paused) return;
            var run = game.Session; var runner = run.Runner; var plan = RouteSurface.ActivePlan; float z = runner.Z;
            if (plan != null && plan.ForkWindow(z))
            {
                int sequence = RouteSurface.SequenceAt(z), lane = 0, prison = 9;
                for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(sequence, l)) == SectionKind.Prison) prison = l;
                if (prison != 9) lane = prison;
                if (runner.Lane != lane) runner.Command(lane < 0 ? MotionCommand.Left : lane > 0 ? MotionCommand.Right : MotionCommand.Center);
                return;
            }
            if (StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
            // Off the prison, keep the run safe and short: jump or duck whatever is ahead (invincible anyway).
            if (runner.Riding)
                foreach (var chunk in game.Map.Active) foreach (var gap in chunk.Chunk.RailGaps)
                    if (gap.gameObject.activeInHierarchy && !gap.Passed && gap.transform.position.z >= z && gap.transform.position.z - z < Mathf.Max(1, run.CurrentSpeed) * .8f)
                        runner.Command(gap.RequiredLean < 0 ? MotionCommand.Left : MotionCommand.Right);
        }

        // Every frame at its end: a video frame while recording, and the asked still.
        private IEnumerator Grabber()
        {
            var end = new WaitForEndOfFrame();
            while (!done)
            {
                yield return end;
                if (!recording && still == null) continue;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (recording) File.WriteAllBytes(Path.Combine(frames, "f" + (frame++).ToString("0000") + ".jpg"), shot.EncodeToJPG(90));
                if (still != null)
                {
                    File.WriteAllBytes(Path.Combine(output, still + ".png"), shot.EncodeToPNG());
                    Debug.Log("PRISON_MOCK shot " + still + " " + shot.width + "x" + shot.height + " at " + Mathf.RoundToInt(game.Session.Runner.Z) + "m");
                    still = null;
                }
                Destroy(shot);
            }
        }
        private IEnumerator Still(string name) { still = name; while (still != null && !done) yield return null; }
        private IEnumerator Until(Func<bool> condition, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds * 4f;
            while (!done && !condition())
            {
                if (Time.realtimeSinceStartup > until) { Finish("waited too long (" + seconds + " s)"); yield break; }
                yield return null;
            }
        }
        private void Finish(string error)
        {
            if (done) return; done = true; Time.timeScale = 1f; Time.captureFramerate = 0;
            if (error == null) Debug.Log("PRISON_MOCK_PASS " + output); else Debug.LogError("PRISON_MOCK_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

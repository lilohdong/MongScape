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
    // --mongscape-zoo-jump-shots (with --mongscape-fake-camera, --mongscape-review-output <dir>, --mongscape-audit-size WxH):
    // the zoo jumps are a falling tree, an elephant's trunk and a giraffe's neck (owner 2026-12-04). A camera-style run takes the
    // zoo; for each look it shoots one moving in the distance, one settled under the "점프!" call, and one tripped on (the runner
    // does not jump that one). Then it records three jumps in a row passed, as frames in video\ (30 fps game time).
    // zoo-jump-shots.txt lists each shot's distance ahead, the fall progress and the cue.
    public sealed class RuntimeZooJumpShots : MonoBehaviour
    {
        private GameBootstrap game; private string output; private float began; private bool done;
        private readonly List<string> lines = new List<string>();
        private string failure;
        private readonly HashSet<string> taken = new HashSet<string>();
        private int missedIndex = -1; private float missedAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--mongscape-zoo-jump-shots") >= 0) new GameObject("Zoo jump shots").AddComponent<RuntimeZooJumpShots>();
        }
        private void Awake()
        {
            began = Time.realtimeSinceStartup; UnityEngine.Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "--mongscape-review-output");
            output = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Path.Combine(UnityEngine.Application.persistentDataPath, "ZooJumpShots");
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
            yield return Run();
            File.WriteAllLines(Path.Combine(output, "zoo-jump-shots.txt"), lines);
            Finish(failure);
        }

        private static readonly ZooJumpLook[] Looks = { ZooJumpLook.Tree, ZooJumpLook.Trunk, ZooJumpLook.Neck };
        private static string Name(ZooJumpLook look) => look == ZooJumpLook.Tree ? "tree" : look == ZooJumpLook.Trunk ? "trunk" : "neck";
        private bool AllShots { get { foreach (var l in Looks) foreach (var s in new[] { "1_moving", "2_cue", "3_hit" }) if (!taken.Contains(Name(l) + s)) return false; return true; } }

        private IEnumerator Run()
        {
            RuntimeFakeCamera.Running = false;
            game.StartPlayerRun(new PlayerProfile { Name = "점프", Weight = "65", Style = PlayStyle.FullBody });
            var data = (IHudData)game;
            float wait = Time.realtimeSinceStartup;
            while (game.IsLoading || game.IsRevealing || game.Session.Flow.State != GameFlowState.Running || data.RunCalibration != RunCalibrationState.None)
            { if (Time.realtimeSinceStartup - wait > 60) { failure ??= "the camera run did not start"; yield break; } yield return null; }
            RuntimeFakeCamera.Running = true;
            var run = game.Session; run.Invincible = true;
            var zoo = game.GetComponent<ZooMapView>(); var cues = game.Hud.Cues;
            int frame = 0; bool recording = false, recorded = false; List<int> record = null;
            while (!done && Time.realtimeSinceStartup - began < 720)
            {
                var runner = run.Runner; var plan = RouteSurface.ActivePlan; var chase = zoo.Chase;
                if (plan != null && plan.ForkWindow(runner.Z)) Pick(run, plan);
                else if (runner.Riding && runner.Lane != 0) runner.Command(MotionCommand.Center);
                bool inZoo = chase.Active && chase.Phase == ZooPhase.Song;
                int nearest = -1;
                if (inZoo) for (int i = 0; i < chase.Obstacles.Count; i++) if (!chase.IsJudged(i) && chase.Obstacles[i].Kind == ZooNoteKind.Jump) { nearest = i; break; }
                // The video's three jumps, picked as the song starts: three jumps in a row close together (not across the gate
                // stretch), all three looks when the course has such a stretch. The shots keep off them.
                if (inZoo && record == null)
                {
                    var jumps = new List<int>();
                    for (int i = 0; i < chase.Obstacles.Count; i++) if (chase.Obstacles[i].Kind == ZooNoteKind.Jump && chase.Obstacles[i].Distance - chase.Distance >= 48f) jumps.Add(i);
                    for (int pass = 0; pass < 2 && record == null; pass++)
                        for (int k = 0; k + 2 < jumps.Count && record == null; k++)
                        {
                            var a = chase.Obstacles[jumps[k]]; var b = chase.Obstacles[jumps[k + 1]]; var c = chase.Obstacles[jumps[k + 2]];
                            bool distinct = a.Look != b.Look && b.Look != c.Look && a.Look != c.Look;
                            if (c.Distance - a.Distance < 75f && (distinct || pass == 1)) record = jumps.GetRange(k, 3);
                        }
                    if (record == null) record = jumps.GetRange(0, Math.Min(3, jumps.Count));
                }
                bool forVideo = record != null && nearest >= 0 && record.Contains(nearest);
                if (cues.Track.Phase == CuePhase.Showing)
                {
                    var action = cues.Track.Action;
                    // The first of each look is tripped on (no jump) for its hit shot, once its cue shot is in.
                    bool trip = inZoo && nearest >= 0 && !forVideo && !recording && !taken.Contains(Name(chase.Obstacles[nearest].Look) + "3_hit") && taken.Contains(Name(chase.Obstacles[nearest].Look) + "2_cue");
                    if (action == CueAction.Jump && !trip && !(inZoo && nearest >= 0 && !forVideo && !taken.Contains(Name(chase.Obstacles[nearest].Look) + "2_cue"))) runner.Command(MotionCommand.Jump);
                    else if (action == CueAction.ArmsUp) runner.Command(MotionCommand.ArmsUp);
                    else if (action == CueAction.Crouch) runner.Command(MotionCommand.Crouch);
                    else if (action == CueAction.ReachLeft) run.Command(MotionCommand.ReachLeft);
                    else if (action == CueAction.ReachRight) run.Command(MotionCommand.ReachRight);
                    else if (action == CueAction.Knees && StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
                    if (action == CueAction.Jump && trip) missedIndex = nearest;
                }
                if (run.InStair && StairJudge.StepDue(runner)) runner.Command(MotionCommand.KneeStep);
                if (inZoo && !recording)
                {
                    // Moving: the next obstacle on the course, the one before it already behind the runner, while it is still coming down.
                    for (int i = 0; i < chase.Obstacles.Count && i < zoo.Jumps.Count; i++)
                    {
                        if (chase.IsJudged(i)) continue;
                        var view = zoo.Jumps[i]; if (view == null || record.Contains(i)) break;
                        string key = Name(view.Look) + "1_moving";
                        bool clear = i == 0 || chase.Obstacles[i - 1].Distance < chase.Distance - .5f;
                        if (!taken.Contains(key) && clear && view.Progress > .25f && view.Progress < .95f) yield return Capture(key, chase, i);
                        break;
                    }
                    // Settled, under the "점프!" call.
                    if (nearest >= 0 && !forVideo && cues.Track.Phase == CuePhase.Showing && cues.Track.Action == CueAction.Jump)
                    {
                        string key = Name(chase.Obstacles[nearest].Look) + "2_cue";
                        float ahead = chase.Obstacles[nearest].Distance - chase.Distance;
                        if (!taken.Contains(key) && ahead < 10f) yield return Capture(key, chase, nearest);
                    }
                    // Tripped on: the knock starts at the contact (ZooJumpView.Bump); shot a moment into it.
                    if (missedIndex >= 0 && missedIndex < zoo.Jumps.Count && zoo.Jumps[missedIndex] != null && zoo.Jumps[missedIndex].Bumped)
                    {
                        if (missedAt < 0f) missedAt = Time.time;
                        if (Time.time - missedAt >= .1f)
                        {
                            string key = Name(chase.Obstacles[missedIndex].Look) + "3_hit";
                            if (!taken.Contains(key)) { yield return Capture(key, chase, missedIndex); yield return Review(key + "_review_angle", run, chase, missedIndex); }
                            missedAt = -1f; missedIndex = -1;
                        }
                    }
                    // The video: from the first of its jumps coming out of the fog until just past the third, all passed.
                    if (!recorded && record != null && record.Count == 3 && chase.Obstacles[record[0]].Distance - chase.Distance < 46f)
                    {
                        recording = true; Time.captureFramerate = 30; Directory.CreateDirectory(Path.Combine(output, "video"));
                        lines.Add("video: obstacles " + string.Join(", ", record.ConvertAll(i => i + " " + Name(chase.Obstacles[i].Look))));
                    }
                }
                if (recording)
                {
                    if (cues.Track.Phase == CuePhase.Showing && cues.Track.Action == CueAction.Jump) runner.Command(MotionCommand.Jump);
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(Path.Combine(output, "video", "f_" + (frame++).ToString("0000") + ".png"));
                    if (cues.Track.Phase == CuePhase.Showing && cues.Track.Action == CueAction.ArmsUp) runner.Command(MotionCommand.ArmsUp);
                    var chase2 = zoo.Chase;
                    bool over = !chase2.Active || chase2.Distance > chase2.Obstacles[record[2]].Distance + 6f;
                    if (over || frame > 1200)
                    {
                        foreach (int i in record) lines.Add("  obstacle " + i + " " + chase2.Obstacles[i].Look + " passed " + chase2.WasHit(i));
                        foreach (int i in record) if (!chase2.WasHit(i)) failure ??= "video jump " + i + " was not passed";
                        lines.Add("video frames " + frame); Time.captureFramerate = 0; recording = false; recorded = true;
                    }
                    continue;
                }
                if (recorded && AllShots) { done = true; break; }
                if (zoo.Chase.Phase == ZooPhase.Done && !recording && taken.Count > 0) { failure ??= "the zoo ended before every shot: " + string.Join(",", taken); break; }
                yield return null;
            }
            if (!done) failure ??= "not finished (video " + recorded + "): " + string.Join(",", taken);
        }
        private void Pick(RunSession run, RoutePlan plan)
        {
            int sequence = RouteSurface.SequenceAt(run.Runner.Z), lane = run.Runner.Lane;
            for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(sequence, l)) == SectionKind.Zoo) lane = l;
            if (run.Runner.Lane != lane) run.Runner.Command(lane < 0 ? MotionCommand.Left : lane > 0 ? MotionCommand.Right : MotionCommand.Center);
        }
        private IEnumerator Capture(string name, ZooChase chase, int index)
        {
            taken.Add(name);
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            yield return null; yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null; yield return null;
            var view = index < game.GetComponent<ZooMapView>().Jumps.Count ? game.GetComponent<ZooMapView>().Jumps[index] : null;
            var cues = game.Hud.Cues;
            string line = name + "\t" + Screen.width + "x" + Screen.height + "\tobstacle " + index + " " + chase.Obstacles[index].Look + " " + chase.Obstacles[index].Kind
                + " ahead " + (chase.Obstacles[index].Distance - chase.Distance).ToString("0.0") + " m, progress " + (view != null ? view.Progress.ToString("0.00") : "-")
                + ", cue " + (cues.Track.Phase == CuePhase.Showing ? cues.Track.Action.ToString() : "none") + ", hits " + chase.Hits + " misses " + chase.Misses;
            lines.Add(line); Debug.Log("ZOO_JUMP_SHOTS " + line);
            Time.timeScale = scale;
        }
        // The same moment from behind and above the runner (a review angle the game never shows): the first-person view has the
        // obstacle under the camera at the contact.
        private IEnumerator Review(string name, RunSession run, ZooChase chase, int index)
        {
            float scale = Time.timeScale; Time.timeScale = 0f;
            yield return new WaitForEndOfFrame();
            var main = Camera.main;
            RouteSurface.Sample(run.Runner.Z, out float x, out float y);
            var go = new GameObject("ZooJumpReviewCamera"); var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main); cam.enabled = false; cam.fieldOfView = 55f; cam.nearClipPlane = .1f;
            cam.cullingMask = main.cullingMask | (1 << ZooMapView.LionLayer);
            go.transform.position = new Vector3(x - 2.2f, y + 2.8f, run.Runner.Z - 4.5f);
            go.transform.LookAt(new Vector3(x, y + .3f, chase.EntryZ + chase.Obstacles[index].Distance + 1f));
            var rt = new RenderTexture(Screen.width, Screen.height, 24); cam.targetTexture = rt; cam.Render();
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(output, name + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null; Destroy(go); Destroy(tex); rt.Release(); Destroy(rt);
            lines.Add(name + "\treview camera behind and above the runner, obstacle " + index + " ahead " + (chase.Obstacles[index].Distance - chase.Distance).ToString("0.0") + " m");
            Time.timeScale = scale;
        }
        private void Update() { if (!done && Time.realtimeSinceStartup - began > 760) Finish("timeout"); }
        private void Finish(string error)
        {
            done = true; Time.timeScale = 1f; Time.captureFramerate = 0;
            if (error == null) Debug.Log("ZOO_JUMP_SHOTS_PASS " + output); else Debug.LogError("ZOO_JUMP_SHOTS_FAIL " + error);
            UnityEngine.Application.Quit(error == null ? 0 : 1);
        }
    }
}
#endif

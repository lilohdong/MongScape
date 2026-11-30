using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Mongscape.Domain;
using Mongscape.Tests;

static class HarnessMain
{
    // POSE_SET: train (default), val or both. The validation set is scored only at the end of a tuning round.
    static List<SyntheticPoseMatrix.Case> SetCases()
    {
        string set = Environment.GetEnvironmentVariable("POSE_SET") ?? "train";
        var list = new List<SyntheticPoseMatrix.Case>();
        if (set != "val") list.AddRange(SyntheticPoseMatrix.Cases());
        if (set != "train") list.AddRange(SyntheticPoseMatrix.ValidationCases());
        return list;
    }
    // POSE_TUNE="Field=value;Field=value": tuning values to try (sweeps), on top of MotionTuning's defaults.
    internal static MotionTuning Tuning()
    {
        var t = new MotionTuning();
        foreach (var part in (Environment.GetEnvironmentVariable("POSE_TUNE") ?? "").Split(';'))
        {
            if (!part.Contains("=")) continue;
            var kv = part.Split('='); var f = typeof(MotionTuning).GetField(kv[0].Trim());
            if (f == null) { Console.Error.WriteLine("no tuning field " + kv[0]); continue; }
            if (f.FieldType == typeof(int)) f.SetValue(t, int.Parse(kv[1], CultureInfo.InvariantCulture)); else f.SetValue(t, float.Parse(kv[1], CultureInfo.InvariantCulture));
        }
        return t;
    }

    static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "matrix";
        if (mode == "tests") return RunTests(args.Skip(1).ToArray());
#if AFTER
        if (mode == "dbg") { DebugRun.CartLean(); return 0; }
        if (mode == "list") { foreach (var c in SetCases()) if (c.Name.Contains(args[1])) Console.WriteLine(c.Name); return 0; }
        if (mode == "trace") { TraceRun.Run(args[1], double.Parse(args[2], CultureInfo.InvariantCulture), double.Parse(args[3], CultureInfo.InvariantCulture)); return 0; }
#endif
        // segments <recording(.gz)> <segments.csv: name,start,end> <out.csv> : what the classifier read in each part of a clip.
        if (mode == "segments") { Segments(args[1], args[2], args[3]); return 0; }
        if (mode == "seedlabels")
        {
            foreach (var name in SyntheticPoseRecordings.Names)
            {
                SyntheticPoseRecordings.Build(name, out var rec, out var labels);
                using (var w = new StreamWriter(Path.Combine(args[1], name + ".labels.csv"), false, new UTF8Encoding(false)) { NewLine = "\n" }) PoseLabels.Write(w, labels);
                // Same writer as PoseRecordingFiles.Write (gzip, UTF-8, \n).
                using (var file = File.Create(Path.Combine(args[1], name + ".pose.csv.gz")))
                using (var w = new StreamWriter(new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionLevel.Optimal), new UTF8Encoding(false)) { NewLine = "\n" }) rec.Write(w);
            }
            return 0;
        }
        if (mode == "dump")
        {
            Directory.CreateDirectory(args[1]);
            var all = SetCases();
            var meta = new StringBuilder("name,script,gait,height,distance,motion,camera,placement,tempo,readable" + Environment.NewLine);
            foreach (var c in all)
            {
                bool want = args.Skip(2).Any(a => c.Name == a);
                if (args.Length > 2 && args[2] == "meta") want = false;
                SyntheticPoseMatrix.Build(c, out var rec, out var labels);
                meta.AppendLine(string.Join(",", c.Name, c.Script, c.Script == SyntheticPoseMatrix.Script.Pace ? c.Gait.ToString() : "", c.Height.ToString(CultureInfo.InvariantCulture), c.Distance.ToString(CultureInfo.InvariantCulture), c.Motion, c.Camera, c.Placement, c.Axis("tempo"), c.Readable ? 1 : 0));
                if (!want) continue;
                using (var w = new StreamWriter(Path.Combine(args[1], c.Name + ".pose.csv"))) rec.Write(w);
                using (var w = new StreamWriter(Path.Combine(args[1], c.Name + ".labels.csv"))) PoseLabels.Write(w, labels);
            }
            File.WriteAllText(Path.Combine(args[1], "cases.csv"), meta.ToString());
            return 0;
        }
        string outPath = args.Length > 1 ? args[1] : "report.md";
        string filter = args.Length > 2 ? args[2] : null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var seeds = new List<PoseScorecard.Result>();
        foreach (var name in SyntheticPoseRecordings.Names)
        {
            SyntheticPoseRecordings.Build(name, out var rec, out var labels);
            seeds.Add(PoseScorecard.Score(name, rec, labels, Tuning()));
        }
        var cases = SetCases();
        if (filter != null) cases = cases.Where(c => c.Name.Contains(filter)).ToList();
        var results = new List<(SyntheticPoseMatrix.Case c, PoseScorecard.Result r)>();
        foreach (var c in cases)
        {
            SyntheticPoseMatrix.Build(c, out var rec, out var labels);
            results.Add((c, PoseScorecard.Score(c.Name, rec, labels, Tuning())));
        }
        var text = new StringBuilder();
        text.AppendLine("# harness " + DateTime.Now.ToString("s")).AppendLine();
        text.AppendLine("## seeds (8)").AppendLine();
        PoseScorecard.TotalTable(text, seeds);
        int fj = seeds.Sum(r => r.JumpsWhileRunning); text.AppendLine().AppendLine("seed jumps while running: " + fj).AppendLine();
        foreach (var r in seeds) text.AppendLine("- " + r.Name + ": " + string.Join(", ", r.Lines.Values.Select(l => PoseScorecard.Korean(l.Action) + " " + Pct(l.Accuracy) + (l.False > 0 ? " F" + l.False : ""))));
        text.AppendLine().AppendLine("## matrix all (" + results.Count + ")").AppendLine();
        PoseScorecard.TotalTable(text, results.Select(x => x.r));
        text.AppendLine().AppendLine("jumps while running: " + results.Sum(x => x.r.JumpsWhileRunning));
        var inRange = results.Where(x => x.c.Readable).ToList();
        text.AppendLine().AppendLine("## matrix in range (" + inRange.Count + ")").AppendLine();
        PoseScorecard.TotalTable(text, inRange.Select(x => x.r));
        int Icon(PoseScorecard.Result r, PoseAction a) => r.Lines.TryGetValue(a, out var l) ? l.Correct + l.FalseFrames : 0;
        text.AppendLine().AppendLine("icon frames in readable: " + inRange.Sum(x => Icon(x.r, PoseAction.TooClose) + Icon(x.r, PoseAction.TooFar)));
        int falseAll = inRange.Sum(x => PoseScorecard.EventActions.Sum(a => x.r.Lines.TryGetValue(a, out var l) ? l.False : 0));
        text.AppendLine("false events in readable: " + falseAll).AppendLine();
        text.AppendLine("| gait | n | stage | err | mean spm |").AppendLine("| --- | --- | --- | --- | --- |");
        foreach (var g in inRange.Where(x => x.c.Script == SyntheticPoseMatrix.Script.Pace).GroupBy(x => x.c.Gait))
        {
            int f = 0, c = 0, ef = 0; double e = 0, cs = 0, mf = 0;
            foreach (var x in g) foreach (var l in x.r.Lines.Values) if (l.IsPace) { f += l.Frames; c += l.Correct; e += l.CadenceErrorSum; ef += l.CadenceErrorFrames; if (l.Action != PoseAction.Stand) { cs += l.CadenceSum; mf += l.Frames; } }
            text.AppendLine("| " + g.Key + " | " + g.Count() + " | " + Pct(c / (double)Math.Max(1, f)) + " | " + (e / Math.Max(1, ef)).ToString("0.0") + " | " + (mf > 0 ? (cs / mf).ToString("0") : "-") + " |");
        }
        foreach (var axis in new[] { "script", "gait", "height", "distance", "motion", "camera", "placement", "tempo" })
        {
            text.AppendLine().AppendLine("### by " + axis).AppendLine();
            text.AppendLine("| " + axis + " | n | jump | crouch | side | arms up | cross | false (jump/crouch/side/up/cross) | close | far | pace stage | pace err |");
            text.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (var g in results.GroupBy(x => x.c.Axis(axis)).OrderBy(g => g.Key))
            {
                var t = PoseScorecard.Total(g.Select(x => x.r));
                string A(PoseAction a) => t.TryGetValue(a, out var l) ? Pct(l.Accuracy) : "-";
                int F(PoseAction a) => t.TryGetValue(a, out var l) ? l.False : 0;
                int side = F(PoseAction.SideLeft) + F(PoseAction.SideRight);
                int sh = (t.TryGetValue(PoseAction.SideLeft, out var sl) ? sl.Hits : 0) + (t.TryGetValue(PoseAction.SideRight, out var sr) ? sr.Hits : 0);
                int se = (sl?.Expected ?? 0) + (sr?.Expected ?? 0);
                string sideAcc = se > 0 ? Pct(sh / (double)se) : "-";
                text.AppendLine("| " + g.Key + " | " + g.Count() + " | " + A(PoseAction.Jump) + " | " + A(PoseAction.Crouch) + " | " + sideAcc + " | " + A(PoseAction.ArmsUp) + " | " + A(PoseAction.Cross) + " | "
                    + F(PoseAction.Jump) + "/" + F(PoseAction.Crouch) + "/" + side + "/" + F(PoseAction.ArmsUp) + "/" + F(PoseAction.Cross) + " | " + A(PoseAction.TooClose) + " | " + A(PoseAction.TooFar) + " | " + PaceStage(t) + " | " + PaceErr(t) + " |");
            }
        }
        // Worst cases for a look.
        text.AppendLine().AppendLine("### worst in range").AppendLine();
        foreach (var x in inRange.OrderByDescending(x => Bad(x.r)).Take(25))
            text.AppendLine("- " + x.c.Name + " bad=" + Bad(x.r) + ": " + string.Join(", ", x.r.Lines.Values.Where(l => !PoseScorecard.IsDistance(l.Action)).Select(l => PoseScorecard.Korean(l.Action) + " " + Pct(l.Accuracy) + (l.False > 0 ? " F" + l.False : ""))));
        text.AppendLine().AppendLine("elapsed " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
        File.WriteAllText(outPath, text.ToString());
        var csv = new StringBuilder("name,inrange,action,expected,hits,false,frames,correct,cadsum,errsum,errframes,delaysum" + Environment.NewLine);
        foreach (var x in results) foreach (var l in x.r.Lines.Values) csv.AppendLine(x.c.Name + "," + (x.c.Readable ? 1 : 0) + "," + l.Action + "," + l.Expected + "," + l.Hits + "," + (PoseScorecard.IsDistance(l.Action) ? l.FalseFrames : l.False) + "," + l.Frames + "," + l.Correct + "," + l.CadenceSum.ToString(CultureInfo.InvariantCulture) + "," + l.CadenceErrorSum.ToString(CultureInfo.InvariantCulture) + "," + l.CadenceErrorFrames + "," + l.DelaySum.ToString(CultureInfo.InvariantCulture));
        foreach (var r in seeds) foreach (var l in r.Lines.Values) csv.AppendLine(r.Name + ",s," + l.Action + "," + l.Expected + "," + l.Hits + "," + (PoseScorecard.IsDistance(l.Action) ? l.FalseFrames : l.False) + "," + l.Frames + "," + l.Correct + "," + l.CadenceSum.ToString(CultureInfo.InvariantCulture) + "," + l.CadenceErrorSum.ToString(CultureInfo.InvariantCulture) + "," + l.CadenceErrorFrames + "," + l.DelaySum.ToString(CultureInfo.InvariantCulture));
        File.WriteAllText(outPath + ".csv", csv.ToString());
        Console.WriteLine(text.ToString());
        return 0;
    }

    static void Segments(string path, string segPath, string outPath)
    {
        PoseRecording rec;
        using (var file = File.OpenRead(path))
        using (Stream s = path.EndsWith(".gz") ? new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress) : (Stream)file)
        using (var reader = new StreamReader(s)) rec = PoseRecording.Read(reader);
        var segs = File.ReadAllLines(segPath).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(',')).Select(c => (name: c[0], a: double.Parse(c[1], CultureInfo.InvariantCulture), b: double.Parse(c[2], CultureInfo.InvariantCulture))).ToList();
        var tuning = Tuning();
        var cl = new MotionClassifier(tuning); cl.SetStyle(PlayStyle.FullBody);
        var sm = new LandmarkSmoother(); var f = new PoseFrame();
        var acc = segs.Select(_ => new Dictionary<string, double>()).ToList();
        int lane = 0; bool crouch = false, crossed = false, up = false; double firstCal = -1;
        foreach (var src in rec.Frames)
        {
            f.CopyFrom(src); if (f.HasPose) sm.Apply(f, tuning);
            var r = cl.Update(f);
            if (cl.Calibrated && firstCal < 0) firstCal = f.Time;
            for (int i = 0; i < segs.Count; i++)
            {
                if (f.Time < segs[i].a || f.Time > segs[i].b) continue;
                var d = acc[i];
                void Add(string k, double v = 1) { d[k] = (d.TryGetValue(k, out var o) ? o : 0) + v; }
                Add("frames");
                if (!cl.Calibrated) Add("uncalibrated");
                if (r.JumpEdge) Add("jump");
                if (r.Crouch && !crouch) Add("crouch");
                if (r.Crouch) Add("crouchFrames");
                if (r.Lane != lane && r.Lane != 0) Add(r.Lane < 0 ? "left" : "right");
                if (r.ArmsUpEdge) Add("armsUp");
                if (r.ArmsCrossed && !crossed) Add("cross");
                Add("spm", cl.StepsPerMinute); Add("stage" + cl.CadenceStage);
            }
            lane = r.Lane; crouch = r.Crouch; crossed = r.ArmsCrossed;
        }
        var sb = new StringBuilder("segment,start,end,jumps,crouches,crouch_share,left,right,arms_up,x,mean_spm,standing,walk,run,sprint,uncalibrated" + Environment.NewLine);
        for (int i = 0; i < segs.Count; i++)
        {
            var d = acc[i]; double n = Math.Max(1, d.TryGetValue("frames", out var fr) ? fr : 0);
            double G(string k) => d.TryGetValue(k, out var v) ? v : 0;
            sb.AppendLine(string.Join(",", segs[i].name, segs[i].a.ToString(CultureInfo.InvariantCulture), segs[i].b.ToString(CultureInfo.InvariantCulture), G("jump"), G("crouch"), (G("crouchFrames") / n).ToString("0.00", CultureInfo.InvariantCulture),
                G("left"), G("right"), G("armsUp"), G("cross"), (G("spm") / n).ToString("0", CultureInfo.InvariantCulture), (G("stageStanding") / n).ToString("0.00", CultureInfo.InvariantCulture),
                (G("stageWalk") / n).ToString("0.00", CultureInfo.InvariantCulture), (G("stageRun") / n).ToString("0.00", CultureInfo.InvariantCulture), (G("stageSprint") / n).ToString("0.00", CultureInfo.InvariantCulture), (G("uncalibrated") / n).ToString("0.00", CultureInfo.InvariantCulture)));
        }
        File.WriteAllText(outPath, sb.ToString());
        Console.WriteLine(sb.ToString());
    }

    static string PaceStage(SortedDictionary<PoseAction, PoseScorecard.Line> t)
    {
        int f = 0, c = 0; foreach (var l in t.Values) if (l.IsPace) { f += l.Frames; c += l.Correct; }
        return f == 0 ? "-" : Pct(c / (double)f);
    }
    static string PaceErr(SortedDictionary<PoseAction, PoseScorecard.Line> t)
    {
        double e = 0; int n = 0; foreach (var l in t.Values) if (l.IsPace) { e += l.CadenceErrorSum; n += l.CadenceErrorFrames; }
        return n == 0 ? "-" : (e / n).ToString("0.0");
    }
    static int Bad(PoseScorecard.Result r) => r.Lines.Values.Where(l => !l.IsFrameScored).Sum(l => l.False + (l.Expected - l.Hits)) + r.JumpsWhileRunning;
    static string Pct(double v) => double.IsNaN(v) ? "-" : (v * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    static int RunTests(string[] names)
    {
        int passed = 0, failed = 0;
        var assembly = typeof(HarnessMain).Assembly;
        foreach (var type in assembly.GetTypes().Where(t => t.Namespace == "Mongscape.Tests" && t.GetMethods().Any(m => m.GetCustomAttributes().Any(a => a.GetType().Name.StartsWith("Test")))))
        {
            if (names.Length > 0 && !names.Contains(type.Name)) continue;
            object instance = Activator.CreateInstance(type);
            foreach (var method in type.GetMethods())
            {
                var cases = method.GetCustomAttributes().Where(a => a.GetType().Name == "TestCaseAttribute").ToArray();
                bool isTest = method.GetCustomAttributes().Any(a => a.GetType().Name == "TestAttribute");
                if (cases.Length == 0 && !isTest) continue;
                var inputs = cases.Length > 0 ? cases.Select(c => (object[])c.GetType().GetProperty("Arguments").GetValue(c)) : new[] { new object[0] };
                foreach (var input in inputs)
                {
                    try { method.Invoke(instance, input); passed++; }
                    catch (Exception e) { failed++; var inner = e.InnerException ?? e; Console.WriteLine("FAIL " + type.Name + "." + method.Name + "(" + string.Join(",", input) + "): " + inner.Message.Split('\n')[0] + " " + inner.Message.Split('\n').Skip(1).FirstOrDefault()); }
                }
            }
        }
#if AFTER
        if (names.Length == 0 || names.Contains("SeedScorecard"))
        {
            var seeds = new List<PoseScorecard.Result>();
            foreach (var name in SyntheticPoseRecordings.Names) { SyntheticPoseRecordings.Build(name, out var rec, out var labels); seeds.Add(PoseScorecard.Score(name, rec, labels)); }
            var misses = Mongscape.Tests.PoseScorecardTests.SeedShortfalls(seeds);
            if (misses.Count == 0) passed++; else { failed++; Console.WriteLine("FAIL PoseScorecardTests.ScorecardOverTheRecordingFolder: " + string.Join(" | ", misses)); }
        }
        if (names.Length == 0 || names.Contains("ExtremeSetScorecard"))
        {
            var misses = Mongscape.Tests.SyntheticPoseMatrixTests.ExtremeShortfalls(Mongscape.Tests.SyntheticPoseMatrixTests.ScoreAll());
            if (misses.Count == 0) passed++; else { failed++; Console.WriteLine("FAIL SyntheticPoseMatrixTests.ExtremeSetScorecard: " + string.Join(" | ", misses)); }
        }
#endif
        Console.WriteLine("TESTS: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}

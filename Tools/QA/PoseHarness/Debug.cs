using System.Linq;
using System;
using Mongscape.Domain;
static class DebugRun
{
    public static void CartLean()
    {
        var c = new MotionClassifier(new MotionTuning()); c.SetStyle(PlayStyle.FullBody);
        Func<float, float, float, PoseFrame> F = (lean, dy, t) => {
            var f = new PoseFrame { HasPose = true, Time = t, Aspect = 4f/3f };
            void Set(int i, float x, float y, float v = .95f) => f.Points[i] = new PoseLandmark { X = x, Y = y, Visibility = v };
            for (int i = 0; i < 33; i++) Set(i, .5f, .5f, .2f);
            float sy=.35f+dy, hy=.62f+dy;
            Set(0,.5f+lean,.25f+dy); Set(11,.44f+lean,sy); Set(12,.56f+lean,sy); Set(23,.46f,hy); Set(24,.54f,hy);
            Set(25,.46f,.78f+dy); Set(26,.54f,.78f+dy); Set(27,.46f,.93f+dy); Set(28,.54f,.93f+dy); Set(15,.41f+lean,.6f+dy); Set(16,.59f+lean,.6f+dy);
            return f; };
        for (int i = 0; i < 30; i++) c.Update(F(0,0,i/30f));
        for (double t = 0; t < 3.0; t += 1/30.0) { var r = c.Update(F(0, t >= .2 ? -.06f : 0, (float)(1+t)));
          Console.WriteLine($"{t:0.00} J={r.JumpEdge} rise={c.Debug.HipRise:0.00} tos={c.Debug.TakeOffSpeed:0.0} dS={c.Debug.SizeChange:0.00} line={c.Debug.JumpLine:0.00} follow={c.Debug.Following}"); }
    }
}
static class TraceRun
{
    public static void Run(string name, double from, double to)
    {
        PoseRecording rec; System.Collections.Generic.List<PoseLabel> labels;
        if (name.StartsWith("synthetic-")) Mongscape.Tests.SyntheticPoseRecordings.Build(name, out rec, out labels);
        else if (name.EndsWith(".pose.csv.gz") || name.EndsWith(".pose.csv"))
        {
            // A recording file (a real clip): labels from the .labels.csv next to it when there is one.
            using (var file = System.IO.File.OpenRead(name))
            using (System.IO.Stream s = name.EndsWith(".gz") ? new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress) : (System.IO.Stream)file)
            using (var reader = new System.IO.StreamReader(s)) rec = PoseRecording.Read(reader);
            string lp = name.Substring(0, name.IndexOf(".pose.csv")) + ".labels.csv";
            labels = new System.Collections.Generic.List<PoseLabel>();
            if (System.IO.File.Exists(lp)) using (var reader = new System.IO.StreamReader(lp)) labels = PoseLabels.Read(reader);
        }
        else {
        var c = Mongscape.Tests.SyntheticPoseMatrix.Cases().Concat(Mongscape.Tests.SyntheticPoseMatrix.ValidationCases()).FirstOrDefault(x => x.Name == name);
        if (c == null) { System.Console.WriteLine("no case"); return; }
        Mongscape.Tests.SyntheticPoseMatrix.Build(c, out rec, out labels); }
        foreach (var l in labels) if (l.End >= from && l.Start <= to) System.Console.WriteLine($"LABEL {l.Action} {l.Start:0.00}-{l.End:0.00}");
        var tuning = HarnessMain.Tuning();
        var cl = new MotionClassifier(tuning); cl.SetStyle(rec.Style);
        var sm = new LandmarkSmoother(); var f = new PoseFrame();
        foreach (var src in rec.Frames)
        {
            f.CopyFrom(src); float rawHip = (src.Points[23].Y + src.Points[24].Y) * .5f, rawSh = (src.Points[11].Y + src.Points[12].Y) * .5f, rawKl = src.Points[25].Y, rawKr = src.Points[26].Y; if (f.HasPose) sm.Apply(f, tuning);
            var r = cl.Update(f);
            if (f.Time < from || f.Time > to) continue;
            var d = cl.Debug;
            System.Console.WriteLine($"{f.Time:0.00} hip={rawHip:0.0000} sh={rawSh:0.0000} kl={rawKl:0.000} kr={rawKr:0.000} al={src.Points[27].Y:0.000} ar={src.Points[28].Y:0.000} av={src.Points[27].Visibility:0.0}/{src.Points[28].Visibility:0.0} w={(src.Points[12].X-src.Points[11].X)*src.Aspect:0.0000} tv={rawHip-rawSh:0.0000} st={cl.Status} k={d.Size:0.000} knee={d.KneeAngle:0} drop={d.Drop:0.00} rise={d.HipRise:0.00} line={d.JumpLine:0.00} spd={d.RiseSpeed:0.0} dS={d.SizeChange:0.00} hz={d.Horizon:0.00} tos={d.TakeOffSpeed:0.0} kd={d.KneeDiff:0.00} bob={d.Bob:0.000} fol={(d.Following?1:0)} reb={(d.Rebasing?1:0)} spm={cl.StepsPerMinute:0} n={cl.StepCount} hk={(cl.HighKneeRunning?1:0)} | lane={r.Lane} J={(r.JumpEdge?1:0)} C={(r.Crouch?1:0)} up={(r.ArmsUp?1:0)} x={(r.ArmsCrossed?1:0)}");
        }
    }
}

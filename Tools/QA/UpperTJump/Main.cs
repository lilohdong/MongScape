using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Mongscape.Domain;
using Mongscape.Tests;

// Upper-body move overlap check (2026-12-02): runs the synthetic upper-body set (SyntheticPoseMatrixUpper, laptop and
// normal distance) through the classifier and writes, per move, how often it was read right and what else it was read as.
// Build it against any Domain folder (build.py --domain) to compare the rules before and after a change.
static class UpperTMain
{
    // CalibrationGate.CloseShoulderShare (kept here so the tool also builds against an older Domain).
    const float CloseShare = .38f;
    static readonly string[] Shown = { "T", "ReachL", "ReachR", "ArmsUp", "PullDown", "PullDownNoStairs", "Swing", "Cross", "LeanL", "LeanR", "Duck", "Stretch", "HeadHands", "Still", "ArmFold", "Scratch", "W", "gap" };
    static readonly Dictionary<string, string> Korean = new Dictionary<string, string>
    {
        ["T"] = "T자", ["ReachL"] = "한 팔 뻗기 왼", ["ReachR"] = "한 팔 뻗기 오", ["ArmsUp"] = "만세", ["PullDown"] = "계단 당겨 내리기(계단)",
        ["PullDownNoStairs"] = "같은 동작, 계단 밖", ["Swing"] = "팔 흔들기", ["Cross"] = "X 일시정지", ["LeanL"] = "기울이기 왼", ["LeanR"] = "기울이기 오",
        ["Duck"] = "숙이기", ["Stretch"] = "기지개", ["HeadHands"] = "머리 뒤 깍지", ["Still"] = "가만히", ["ArmFold"] = "팔짱", ["Scratch"] = "얼굴 긁기",
        ["W"] = "W(게임 동작 아님)", ["gap"] = "쉬는 틈",
    };

    static int Main(string[] args)
    {
        string label = args.Length > 0 ? args[0] : "current";
        string outDir = args.Length > 1 ? args[1] : ".";
        var md = new StringBuilder();
        var csv = new StringBuilder("label,set,case,share,kind,trials,correct,jump,reach,armsup,cross,lane,crouch,steps\n");
        var groups = new List<(string name, Dictionary<string, SyntheticPoseMatrix.UpperCount> total, int cases, int uncal)>();
        foreach (bool laptop in new[] { true, false })
        {
            var all = new Dictionary<string, SyntheticPoseMatrix.UpperCount>();
            var fit = new Dictionary<string, SyntheticPoseMatrix.UpperCount>();
            int n = 0, nFit = 0, uncal = 0, uncalFit = 0;
            foreach (var c in SyntheticPoseMatrix.UpperCases(laptop))
            {
                var frames = SyntheticPoseMatrix.BuildUpper(c, out var trials);
                float share = SyntheticPoseMatrix.UpperShoulderShare(frames);
                bool fits = share <= CloseShare;
                var per = SyntheticPoseMatrix.ScoreUpper(frames, trials, out bool cal);
                n++; if (fits) nFit++;
                if (!cal) { uncal++; if (fits) uncalFit++; continue; }
                foreach (var kv in per)
                {
                    Merge(all, kv.Key, kv.Value); if (fits) Merge(fit, kv.Key, kv.Value);
                    var x = kv.Value;
                    csv.Append(string.Join(",", label, laptop ? "laptop" : "normal", c.Name, share.ToString("0.000", CultureInfo.InvariantCulture), kv.Key, x.Trials, x.Correct, x.Jump, x.Reach, x.ArmsUp, x.Cross, x.Lane, x.Crouch, x.Steps)).Append('\n');
                }
            }
            if (laptop)
            {
                groups.Add(("노트북 전체(45~75 cm)", all, n, uncal));
                groups.Add(($"노트북, 어깨가 화면 너비의 {CloseShare * 100:0}% 이하", fit, nFit, uncalFit));
            }
            else groups.Add(("일반 거리(1.0~1.6 m)", all, n, uncal));
        }
        foreach (var g in groups)
        {
            md.Append("### ").Append(label).Append(": ").Append(g.name).Append($" ({g.cases}케이스, 보정 실패 {g.uncal})\n\n");
            md.Append("| 동작 | 시행 | 정답 | 점프(T) | 한 팔 뻗기 | 만세 | X | 레인 | 숙이기 | 걸음/시행 |\n|---|---|---|---|---|---|---|---|---|---|\n");
            foreach (var k in Shown)
            {
                if (!g.total.TryGetValue(k, out var t) || t.Trials == 0) continue;
                string P(int v) => (100.0 * v / t.Trials).ToString("0", CultureInfo.InvariantCulture) + "%";
                string correct = SyntheticPoseMatrix.UpperHasTarget(k) ? P(t.Correct) : "-";
                md.Append($"| {Korean[k]} | {t.Trials} | {correct} | {P(t.Jump)} | {P(t.Reach)} | {P(t.ArmsUp)} | {P(t.Cross)} | {P(t.Lane)} | {P(t.Crouch)} | {(double)t.Steps / t.Trials:0.0} |\n");
            }
            md.Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "upper_" + label + ".md"), md.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "upper_" + label + ".csv"), csv.ToString(), new UTF8Encoding(false));
        Console.WriteLine("ok " + label);
        return 0;
    }

    static void Merge(Dictionary<string, SyntheticPoseMatrix.UpperCount> d, string k, SyntheticPoseMatrix.UpperCount v)
    {
        if (!d.TryGetValue(k, out var t)) d[k] = t = new SyntheticPoseMatrix.UpperCount();
        t.Add(v);
    }
}

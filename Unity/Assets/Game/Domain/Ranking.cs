using System;
using System.Collections.Generic;

namespace Mongscape.Domain
{
    public enum PlayStyle { FullBody, UpperBody, Keyboard }
    // How loosely the body is read (owner 2026-12-04): easy only lowers the motion lines (MotionTuning.Easy) and widens the
    // obstacle windows; the run's rules stay. Easy runs rank only against easy runs. The keyboard is always normal.
    public enum Judging { Normal, Easy }
    public static class JudgingInfo
    {
        public const string EasyLabel = "쉬움", NormalLabel = "보통";
        public static string Label(Judging judging) => judging == Judging.Easy ? EasyLabel : NormalLabel;
        // The judging a run of this style plays with: the keyboard has no easy judging.
        public static Judging For(PlayStyle style, Judging chosen) => PlayStyleInfo.UsesCamera(style) ? chosen : Judging.Normal;
        // Saved and sent as a number: 0 normal, 1 easy; anything else reads as normal.
        public static Judging From(int value) => value == (int)Judging.Easy ? Judging.Easy : Judging.Normal;
    }

    // The player on this PC.
    [Serializable]
    public sealed class PlayerProfile
    {
        public string Name = "";
        public string Weight = "";
        public double CalorieGoal = 50;
        public PlayStyle Style = PlayStyle.FullBody;
        public bool HasName => !string.IsNullOrWhiteSpace(Name);
        public string DisplayName => HasName ? Name.Trim() : "플레이어";
        public PlayerProfile Clone() => (PlayerProfile)MemberwiseClone();
    }

    public static class PlayStyleInfo
    {
        public static string Label(PlayStyle style) => style == PlayStyle.FullBody ? "전신" : style == PlayStyle.UpperBody ? "상체" : "키보드";
        // 2024 Adult Compendium: 22240 total-body active game 4 MET; upper-body active game about 2.5 MET; seated play 1.3 MET.
        public static double Met(PlayStyle style) => style == PlayStyle.FullBody ? 4 : style == PlayStyle.UpperBody ? 2.5 : 1.3;
        public static bool UsesCamera(PlayStyle style) => style != PlayStyle.Keyboard;
        // Without a connected camera only the keyboard can be played.
        public static bool Allowed(PlayStyle style, bool cameraConnected) => cameraConnected || !UsesCamera(style);
        public static PlayStyle Playable(PlayStyle style, bool cameraConnected) => Allowed(style, cameraConnected) ? style : PlayStyle.Keyboard;
    }

    [Serializable]
    public sealed class RankingEntry
    {
        public string Name; public int Score; public float Distance; public int Coins; public string Style; public long Ticks;
        // Member id on the account server; empty for guest runs.
        public string AccountId = "";
        // RunScore.Version of Score. Records saved before the field existed load as 0 and become 1.
        public int ScoreVersion;
        // PlayStyle value; records saved without it take it from the Style label, or stay -1 (left out of the mode tabs).
        public int Mode = -1;
        // Calories of the run (0 for keyboard play).
        public double Kcal;
        // Judging value (0 normal, 1 easy); records saved before it existed are normal. Easy runs rank apart.
        public int Difficulty;
        public Judging Judging => JudgingInfo.From(Difficulty);
        // Read only from older saves: runs of the removed daily challenge are dropped on load.
        public string Challenge = "";
        public bool Ranked => ScoreVersion == RunScore.Version;
        public bool Member => !string.IsNullOrEmpty(AccountId);
        public string Day => Leaderboard.DayKey(new DateTime(Ticks));
    }

    // Score ranking of the runs on this PC, one board per play style; "today" is the same list filtered by day.
    // Older-formula records stay saved but are not ranked, since their scores are not comparable.
    public sealed class Leaderboard
    {
        // Cap per play style and judging.
        public const int MaxEntries = 500;
        private readonly List<RankingEntry> entries = new List<RankingEntry>();
        public IReadOnlyList<RankingEntry> All => entries;
        public static string DayKey(DateTime time) => time.ToString("yyyyMMdd");
        public List<RankingEntry> Day(string day) => entries.FindAll(e => e.Day == day);
        // Ranked runs of one play style, best first.
        public List<RankingEntry> View(bool todayOnly, DateTime now, PlayStyle mode, Judging judging = Judging.Normal)
        {
            string day = DayKey(now);
            return entries.FindAll(e => e.Ranked && e.Mode == (int)mode && e.Judging == judging && (!todayOnly || e.Day == day));
        }
        // Adds a run and returns its 1-based rank among the ranked runs of its play style.
        public int Add(RankingEntry entry)
        {
            Normalize(entry); entries.Add(entry); Sort(); Trim();
            return entry.Mode < 0 ? 0 : RankOf(entry, false, (PlayStyle)entry.Mode);
        }
        // 1-based rank within one play style, overall or within the entry's own day; 0 when it is not ranked there.
        public int RankOf(RankingEntry entry, bool sameDay, PlayStyle mode)
        {
            if (entry == null || !entry.Ranked || entry.Mode != (int)mode || !entries.Contains(entry)) return 0;
            var list = View(sameDay, new DateTime(entry.Ticks), mode, entry.Judging);
            return list.IndexOf(entry) + 1;
        }
        public bool Contains(RankingEntry entry) => entry != null && entries.Contains(entry);
        public void Load(IEnumerable<RankingEntry> saved)
        {
            entries.Clear();
            if(saved!=null)foreach(var entry in saved)if(entry!=null&&string.IsNullOrEmpty(entry.Challenge)){Normalize(entry);entries.Add(entry);}
            Sort(); Trim();
        }
        // Best ranked score for one play style (and one name when given); 0 when there is none.
        public int BestScore(string style, string name = null, Judging judging = Judging.Normal)
        {
            int best = 0;
            foreach (var e in entries) if (e.Ranked && e.Style == style && e.Judging == judging && (name == null || e.Name == name)) best = Math.Max(best, e.Score);
            return best;
        }
        // Best score of the previous ranking season (RunScore.PreviousVersion) for one play style: the member's own runs
        // (by account id) or, without one, the runs under that name. 0 when there is none.
        public int PreviousSeasonBest(PlayStyle mode, string accountId, string name)
        {
            int best = 0;
            foreach (var e in entries)
                if (e.ScoreVersion == RunScore.PreviousVersion && e.Mode == (int)mode
                    && (!string.IsNullOrEmpty(accountId) ? e.AccountId == accountId : e.Name == name)) best = Math.Max(best, e.Score);
            return best;
        }
        // This play style has records from an older score formula on this PC (they stay saved, but no longer rank).
        public bool HasOlderSeason(PlayStyle mode) => entries.Exists(e => !e.Ranked && e.Mode == (int)mode);
        // A deleted member's runs leave this PC's board too.
        public void RemoveAccount(string id) { if (!string.IsNullOrEmpty(id)) entries.RemoveAll(e => e.AccountId == id); }
        // Older records: version 1 without a version; a mode outside the play styles is -1 (left out of the mode tabs).
        // The mode of records saved before the field existed is read from their label when the file loads (PlayerProgressStore).
        private static void Normalize(RankingEntry entry)
        {
            if (entry.ScoreVersion <= 0) entry.ScoreVersion = 1;
            if (entry.Mode < 0 || entry.Mode > 2) entry.Mode = -1;
            if (entry.AccountId == null) entry.AccountId = "";
            entry.Difficulty = (int)entry.Judging;
        }
        // Ranked runs first by score, then unranked older records in their old distance order; ties go to the earlier run.
        private void Sort() => entries.Sort((a, b) => a.Ranked != b.Ranked ? (a.Ranked ? -1 : 1)
            : a.Ranked && b.Score != a.Score ? b.Score.CompareTo(a.Score)
            : !a.Ranked && b.Distance != a.Distance ? b.Distance.CompareTo(a.Distance) : a.Ticks.CompareTo(b.Ticks));
        // The cap applies to the ranked runs of each play style (sorted best first); older and unclassified records are kept.
        private void Trim()
        {
            var kept = new int[6];
            entries.RemoveAll(e => e.Ranked && e.Mode >= 0 && e.Mode <= 2 && ++kept[e.Mode * 2 + e.Difficulty] > MaxEntries);
        }
    }

    // Lifetime totals of this PC (kept in records.json, not shown).
    [Serializable]
    public sealed class PlayerStats
    {
        public int Runs;
        public float BestDistance, TotalDistance;
        public double TotalKcal;
        public void Add(float distance, double kcal)
        {
            Runs++; TotalDistance += Math.Max(0f, distance); TotalKcal += Math.Max(0, kcal);
            BestDistance = Math.Max(BestDistance, distance);
        }
    }
}

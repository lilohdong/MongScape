using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Mongscape.Domain;

namespace Mongscape.Application
{
    // Account server calls (identity server /name-check ... /delete). Each call answers once through its callback;
    // a failed or unreachable server answers with ok=false. Field names follow the server JSON.
    public interface IAccountGateway
    {
        // GET /health: ok when the server and its database answer.
        void Health(Action<AccountResult> done);
        void NameCheck(string name, Action<AccountReply> done);
        void Enroll(AccountEnrollment enrollment, Action<AccountReply> done);
        void Login(string[] images, Action<AccountReply> done);
        void FetchProfile(string token, Action<AccountReply> done);
        void UpdateProfile(string token, AccountProfileUpdate update, Action<AccountReply> done);
        void SaveRun(string token, AccountRun run, Action<AccountReply> done);
        // POST /traits: the trait price list (the one source of prices). Gateways without it answer not ok, and the
        // game keeps the offline copy of TraitCatalog.
        void Traits(Action<TraitsReply> done) => done?.Invoke(new TraitsReply());
        // POST /traits/unlock: buys the next level of a trait with rescued monkeys; the reply carries the profile.
        void UnlockTrait(string token, TraitId trait, int level, Action<AccountReply> done);
        void Leaderboard(string token, PlayStyle mode, bool today, Action<LeaderboardReply> done);
        // This week's board (from Monday 00:00 KST) for the running ranking strip; gateways without it give the all-time board.
        void WeekLeaderboard(string token, PlayStyle mode, Action<LeaderboardReply> done) => Leaderboard(token, mode, false, done);
        // The same boards for one judging (owner 2026-12-04: easy runs rank apart). Gateways without the field answer the
        // normal board for Normal and an empty board for Easy.
        void Leaderboard(string token, PlayStyle mode, bool today, Judging judging, Action<LeaderboardReply> done)
        { if (judging == Judging.Normal) Leaderboard(token, mode, today, done); else done?.Invoke(new LeaderboardReply { ok = true }); }
        void WeekLeaderboard(string token, PlayStyle mode, Judging judging, Action<LeaderboardReply> done)
        { if (judging == Judging.Normal) WeekLeaderboard(token, mode, done); else done?.Invoke(new LeaderboardReply { ok = true }); }
        void Stats(string token, Action<StatsReply> done);
        void Logout(string token, Action<AccountReply> done);
        void Delete(string token, Action<AccountReply> done);
    }

    // Passes every call through; a 401 answer to a call made with a member token (expired or revoked on the server)
    // reports that token through Expired before the caller's callback runs.
    public sealed class ExpiryWatchingGateway : IAccountGateway
    {
        private readonly IAccountGateway inner;
        private readonly Action<string> expired;
        public ExpiryWatchingGateway(IAccountGateway gateway, Action<string> onExpired) { inner = gateway; expired = onExpired; }
        private Action<T> Watch<T>(string token, Action<T> done) where T : AccountResult => reply =>
        {
            if (reply != null && !reply.ok && reply.status == 401 && !string.IsNullOrEmpty(token)) expired?.Invoke(token);
            done?.Invoke(reply);
        };
        public void Health(Action<AccountResult> done) => inner.Health(done);
        public void NameCheck(string name, Action<AccountReply> done) => inner.NameCheck(name, done);
        public void Enroll(AccountEnrollment enrollment, Action<AccountReply> done) => inner.Enroll(enrollment, done);
        public void Login(string[] images, Action<AccountReply> done) => inner.Login(images, done);
        public void FetchProfile(string token, Action<AccountReply> done) => inner.FetchProfile(token, Watch(token, done));
        public void UpdateProfile(string token, AccountProfileUpdate update, Action<AccountReply> done) => inner.UpdateProfile(token, update, Watch(token, done));
        public void SaveRun(string token, AccountRun run, Action<AccountReply> done) => inner.SaveRun(token, run, Watch(token, done));
        public void Traits(Action<TraitsReply> done) => inner.Traits(done);
        public void UnlockTrait(string token, TraitId trait, int level, Action<AccountReply> done) => inner.UnlockTrait(token, trait, level, Watch(token, done));
        public void Leaderboard(string token, PlayStyle mode, bool today, Action<LeaderboardReply> done) => inner.Leaderboard(token, mode, today, Watch(token, done));
        public void WeekLeaderboard(string token, PlayStyle mode, Action<LeaderboardReply> done) => inner.WeekLeaderboard(token, mode, Watch(token, done));
        public void Leaderboard(string token, PlayStyle mode, bool today, Judging judging, Action<LeaderboardReply> done) => inner.Leaderboard(token, mode, today, judging, Watch(token, done));
        public void WeekLeaderboard(string token, PlayStyle mode, Judging judging, Action<LeaderboardReply> done) => inner.WeekLeaderboard(token, mode, judging, Watch(token, done));
        public void Stats(string token, Action<StatsReply> done) => inner.Stats(token, Watch(token, done));
        // Signing out needs no notice.
        public void Logout(string token, Action<AccountReply> done) => inner.Logout(token, done);
        public void Delete(string token, Action<AccountReply> done) => inner.Delete(token, Watch(token, done));
    }

    [Serializable]
    public class AccountResult
    {
        public bool ok; public string message = "";
        // HTTP status; 0 when the server could not be reached.
        [NonSerialized] public long status;
    }

    // The server profile object. coins holds the rescued monkeys (the column kept its name); unlocked holds the trait
    // levels as id*10+level (TraitLevels).
    [Serializable]
    public sealed class AccountProfile
    {
        public string id = "", name = "";
        public double weight = AccountSettings.DefaultWeight; public int style; public double goal = AccountSettings.DefaultGoal;
        public int coins; public int[] unlocked = new int[0]; public bool tutorial_done;
        // Tutorial chapters done (0~3); chapter 1 done is the same as tutorial_done.
        public int tutorial_chapter;
    }

    [Serializable] public sealed class TraitRow { public int id; public string key = ""; public int[] costs = new int[0]; }
    [Serializable]
    public sealed class TraitsReply : AccountResult
    {
        public TraitRow[] traits = new TraitRow[0];
        // Copies the server prices into TraitCatalog; false when the reply has none.
        public bool ApplyCosts()
        {
            if (!ok || traits == null || traits.Length == 0) return false;
            foreach (var row in traits) if (row != null) TraitCatalog.ApplyServerCosts(row.id, row.costs);
            return true;
        }
    }

    // /enroll, /login, /profile, /profile/update, /traits/unlock, /name-check, /runs, /logout and /delete.
    [Serializable]
    public sealed class AccountReply : AccountResult
    {
        public string token = "", avatar = "", id = "", name = "";
        public AccountProfile profile;
        public bool available;
        public int coins;
        public bool HasProfile => ok && profile != null && !string.IsNullOrEmpty(profile.id);
    }

    [Serializable] public sealed class LeaderboardRow { public int rank; public string name = ""; public int score; public double distance; public long created_at; }
    [Serializable] public sealed class LeaderboardMe { public int rank; public int score; public double distance; }
    [Serializable]
    public sealed class LeaderboardReply : AccountResult
    {
        public LeaderboardRow[] entries = new LeaderboardRow[0];
        // Rank 0 when the player has no record on this board.
        public LeaderboardMe me;
    }
    [Serializable]
    public sealed class StatsReply : AccountResult
    {
        public double today_kcal, total_kcal;
        // Best score per play style: full body, upper body, keyboard (normal judging), and the same for easy judging.
        public int[] best_score = new int[3];
        public int[] easy_best = new int[3];
        public int Best(int mode, Judging judging)
        {
            var list = judging == Judging.Easy ? easy_best : best_score;
            return list != null && mode >= 0 && mode < list.Length ? list[mode] : -1;
        }
        // Best per play style under the previous score formula (RunScore.PreviousVersion): the profile's previous-season record.
        public int[] previous_best = new int[3];
        // This week (from Monday 00:00 KST) and last week: calories and play seconds, for the result report.
        public double week_kcal, week_seconds, last_week_kcal, last_week_seconds;
        // This week's and last week's seconds at moderate intensity (5 MET or more), from every PC of the member: the weekly goal.
        // -1 when the server predates the field (the PC's own log is used then).
        public double week_moderate_seconds = -1, last_week_moderate_seconds = -1;
        public int PreviousBest(int mode) => previous_best != null && mode >= 0 && mode < previous_best.Length ? previous_best[mode] : 0;
    }

    // Weight is never 0: 65 stands for "not entered".
    [Serializable]
    public sealed class AccountEnrollment
    {
        public string name = ""; public bool consent = true; public string[] images;
        public double weight = AccountSettings.DefaultWeight; public int style; public double goal = AccountSettings.DefaultGoal;
    }

    // /runs body. The id makes a resend after a lost reply count once on the server.
    [Serializable]
    public sealed class AccountRun
    {
        // The server accepts 0..5000 monkeys per run (the coins field).
        public const int MaxCoins = 5000;
        public string id = ""; public float distance; public int score; public double kcal, goal = AccountSettings.DefaultGoal;
        public double[] activities = new double[5];
        public int mode, coins; public double play_seconds; public int score_version = 1;
        // Judging (0 normal, 1 easy): the server ranks easy runs apart. Servers before the field store it as normal.
        public int difficulty;
        // Seconds at moderate intensity or more (the weekly goal of 150 minutes); the server sums them per week.
        public double moderate_seconds;

        // Score uses the current formula (RunScore.Version); play seconds are the run clock without pauses.
        // Runs with and without "달리기 속도 조절" share one ranking, so the option is not sent.
        // monkeys: the run's rescued monkeys and trait bonus (RunSession.MonkeysEarned), sent as coins.
        public static AccountRun Create(RunSession run, PlayStyle mode, int monkeys)
        {
            double playSeconds = run.Elapsed, moderate = run.Workout.GoalSeconds;
            var record = new AccountRun
            {
                id = Guid.NewGuid().ToString(), distance = Math.Max(0f, run.Score.Distance), score = Math.Max(0, run.Score.Score),
                kcal = Math.Max(0, run.Workout.EstimatedKcal), goal = run.Workout.GoalKcal, mode = (int)mode,
                coins = Math.Max(0, Math.Min(MaxCoins, monkeys)), score_version = RunScore.Version,
                play_seconds = Seconds(playSeconds), moderate_seconds = Seconds(moderate), difficulty = (int)run.Judging,
            };
            for (int i = 0; i < 5; i++) record.activities[i] = Math.Max(0, run.Workout.KcalFor(i));
            return record;
        }
        // The server accepts 0 to 86400 seconds.
        static double Seconds(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Max(0, Math.Min(86400, value));
    }

    // /profile/update sends only the fields that are set.
    public sealed class AccountProfileUpdate
    {
        public string Name; public double? Weight; public PlayStyle? Style; public double? Goal; public bool? TutorialDone; public int? TutorialChapter;
        public static AccountProfileUpdate From(AccountSettings settings) =>
            new AccountProfileUpdate { Weight = settings.Weight, Style = settings.Style, Goal = settings.Goal };
        public string ToJson()
        {
            var parts = new List<string>();
            if (Name != null) parts.Add("\"name\":" + Quote(Name));
            if (Weight.HasValue) parts.Add("\"weight\":" + Weight.Value.ToString("R", CultureInfo.InvariantCulture));
            if (Style.HasValue) parts.Add("\"style\":" + (int)Style.Value);
            if (Goal.HasValue) parts.Add("\"goal\":" + Goal.Value.ToString("R", CultureInfo.InvariantCulture));
            if (TutorialDone.HasValue) parts.Add("\"tutorial_done\":" + (TutorialDone.Value ? "true" : "false"));
            if (TutorialChapter.HasValue) parts.Add("\"tutorial_chapter\":" + TutorialChapter.Value);
            return "{" + string.Join(",", parts) + "}";
        }
        private static string Quote(string value)
        {
            var text = new StringBuilder("\"");
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') text.Append('\\').Append(c);
                else if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4"));
                else text.Append(c);
            }
            return text.Append('"').ToString();
        }
    }
}

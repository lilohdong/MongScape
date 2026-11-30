using System;
using System.Globalization;
using Mongscape.Application;
using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation
{
    public enum ProfileDeleteStep { None, Ask, Confirm }

    // 내 정보 without drawing: nickname and settings saved on the account server, server totals, and a two-step deletion.
    public sealed class ProfileForm
    {
        static readonly CultureInfo Num = CultureInfo.InvariantCulture;
        public string Nickname = "", Weight = "", Goal = "";
        public PlayStyle Style = PlayStyle.FullBody;
        public string Message { get; private set; } = "";
        public bool Failed { get; private set; }
        public bool Busy { get; private set; }
        // Null until /stats answered (or when it failed).
        public StatsReply Stats { get; private set; }
        public string StatsNote { get; private set; } = "";
        public ProfileDeleteStep Deleting { get; private set; }
        // This week's moderate minutes (goal 150) and the daily streak, read when the page opens (this PC for now).
        public double WeekMinutes { get; private set; }
        public int Streak { get; private set; }
        private IIdentityData identity;
        private int opened;

        public void Open(IHudData data, IIdentityData account)
        {
            identity = account; int mine = ++opened;
            Busy = Failed = false; Message = ""; Deleting = ProfileDeleteStep.None; Stats = null;
            WeekMinutes = data?.WeekMinutes ?? 0; Streak = data?.Streak ?? 0;
            var profile = data?.SavedProfile ?? new PlayerProfile();
            Nickname = profile.Name; Weight = profile.Weight; Style = profile.Style; Goal = profile.CalorieGoal.ToString("0.##", Num);
            StatsNote = "기록을 불러오는 중…";
            if (identity == null) { StatsNote = ""; return; }
            // Replies for an earlier opening are ignored.
            identity.MemberStats(reply => { if (mine != opened) return; Stats = reply != null && reply.ok ? reply : null; StatsNote = Stats != null ? "" : "기록을 불러오지 못했습니다."; });
        }
        public void Save()
        {
            if (Busy || identity == null) return;
            string problem = AccountSession.NicknameProblem(Nickname);
            if (problem != null) { Fail(problem); return; }
            var probe = new WorkoutEstimate();
            if (!probe.SetWeight(Weight?.Trim())) { Fail("몸무게는 10~350kg 숫자로 입력해 주세요."); return; }
            // The calorie goal is no longer shown or asked (owner 2026-11-27); the saved value is kept as it is.
            probe.SetGoal(Goal?.Trim());
            var settings = new AccountSettings { Weight = probe.WeightKg, Style = Style, Goal = probe.GoalKcal };
            int mine = opened; Busy = true; Failed = false; Message = "저장 중…"; Deleting = ProfileDeleteStep.None;
            identity.SaveMemberProfile(Nickname.Trim(), settings, (ok, reason) =>
            {
                if (mine != opened) return;
                Busy = false; Failed = !ok; Message = ok ? "저장했습니다." : string.IsNullOrEmpty(reason) ? "저장하지 못했습니다." : reason;
                if (ok) Nickname = Nickname.Trim();
            });
        }
        // 탈퇴 asks twice; the press after the second question deletes. deleted runs once the server removed the account.
        public void RequestDelete(Action deleted)
        {
            if (Busy || identity == null) return;
            if (Deleting != ProfileDeleteStep.Confirm) { Deleting = Deleting == ProfileDeleteStep.None ? ProfileDeleteStep.Ask : ProfileDeleteStep.Confirm; Message = ""; Failed = false; return; }
            int mine = opened; Busy = true; Failed = false; Message = "탈퇴 처리 중…";
            identity.DeleteAccount((ok, reason) =>
            {
                if (mine != opened) return;
                Busy = false; Deleting = ProfileDeleteStep.None;
                if (ok) { Message = ""; deleted?.Invoke(); } else { Failed = true; Message = string.IsNullOrEmpty(reason) ? "탈퇴하지 못했습니다." : reason; }
            });
        }
        public void CancelDelete() { if (!Busy) Deleting = ProfileDeleteStep.None; }
        private void Fail(string reason) { Failed = true; Message = reason; }
        public const string PreviousSeasonLabel = "이전 시즌 기록 ";
        // "이전 시즌 기록 3,210점", or "" when the member has none for that play style.
        public static string Previous(StatsReply stats, int mode) { int best = stats?.PreviousBest(mode) ?? 0; return best > 0 ? PreviousSeasonLabel + best.ToString("N0", Num) + "점" : ""; }
    }

    // 내 정보 (members only): nickname, weight, default style and calorie goal, server totals, logout and account deletion.
    internal sealed class ProfileScreen
    {
        static readonly CultureInfo Num = CultureInfo.InvariantCulture;
        readonly OverlaySkin skin;
        bool focusName;
        GUIStyle wrap;

        public ProfileScreen(OverlaySkin overlaySkin) { skin = overlaySkin; }
        public void Open() { focusName = true; }

        // The bottom row: five buttons from x 236 to 1236, clear of the webcam corner.
        const float BottomW = 180f, BottomGap = 25f;
        static float BottomX(int i) => 236f + i * (BottomW + BottomGap);
        // back: main menu without saving; logout: sign out to the login gate; delete: the next deletion step.
        public void Draw(ProfileForm form, Action back, Action logout, Action delete, Action week = null)
        {
            var oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            skin.Fill(new Rect(0, 0, Screen.width, Screen.height), Palette.A(Palette.Ground, 0.9f));
            GUI.matrix = oldMatrix;

            // Enter saves, Escape cancels a deletion question or goes back; read before the text fields take the keys.
            var e = Event.current; bool enter = false, escape = false;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { enter = true; e.Use(); }
            else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { escape = true; e.Use(); }

            float x = 230, w = 820;
            bool asking = form.Deleting != ProfileDeleteStep.None;
            skin.Text(new Rect(x, 36, 600, 48), "내 정보", 44, Palette.Cream, TextAnchor.MiddleLeft);
            skin.Text(new Rect(x, 86, w, 34), "닉네임과 설정은 계정에 저장돼요.", 22, Palette.Sand, TextAnchor.MiddleLeft, false, true);

            bool wasEnabled = GUI.enabled; GUI.enabled = wasEnabled && !form.Busy && !asking;
            skin.Text(new Rect(x, 126, 300, 34), "닉네임 (1~10자)", 24, Palette.Sand, TextAnchor.MiddleLeft, false, true);
            GUI.SetNextControlName("MongscapeProfileName");
            form.Nickname = skin.Input(new Rect(x, 162, 400, 52), form.Nickname, AccountSession.MaxNicknameInput);
            if (focusName && e.type == EventType.Repaint) { GUI.FocusControl("MongscapeProfileName"); focusName = false; }
            skin.Text(new Rect(x, 228, 200, 34), "몸무게", 24, Palette.Sand, TextAnchor.MiddleLeft, false, true);
            GUI.SetNextControlName("MongscapeProfileWeight");
            form.Weight = skin.Input(new Rect(x, 264, 150, 52), form.Weight, 6);
            skin.Text(new Rect(x + 158, 264, 60, 52), "kg", 26, Palette.Sand, TextAnchor.MiddleLeft);
            skin.Text(new Rect(x, 330, 300, 34), "기본 플레이 방식", 24, Palette.Sand, TextAnchor.MiddleLeft, false, true);
            for (int i = 0; i < 3; i++)
            {
                var option = (PlayStyle)i;
                var r = new Rect(x + i * 136, 366, 128, 60);
                bool on = option == form.Style;
                if (skin.Button(r, PlayStyleInfo.Label(option), on ? Palette.Gold : Palette.A(Palette.Ground, 0.9f), on ? Color.clear : Palette.Wood, on ? Palette.Outline : Palette.Cream, 24))
                    form.Style = option;
            }
            GUI.enabled = wasEnabled;
            // While a deletion is asked the message shows inside the question box, which covers this line.
            if (!asking) skin.Text(new Rect(x, 432, 420, 30), form.Message, 22, form.Failed ? Palette.Error : Palette.Sand, TextAnchor.MiddleLeft, false, true);

            // Reading type (owner rule: body 30 to 34 and titles 44 at 1080p, buttons 120 high; here 20 to 22, 29 and 80 in
            // this 1280x720 frame). The two cards start at x + 420, clear of the 400 wide fields on the left.
            DrawStats(form, new Rect(x + 420, 130, w - 420, 276));
            if (asking) DrawDeleteQuestion(form, new Rect(x, 432, w, 174), delete, escape);
            else DrawWeek(form, new Rect(x + 420, 418, w - 420, 146));

            // 120px high buttons, right of the webcam corner (bottom left, owner 2026-11-30). Delete sits in the far corner from Back, so a hand drifting to Back cannot hit it; it still asks twice.
            var plain = Palette.A(Palette.Ground, 0.9f);
            GUI.enabled = wasEnabled && !form.Busy && !asking;
            if (skin.Button(new Rect(BottomX(0), 620, BottomW, 80), "회원 탈퇴", plain, new Color(.75f, .25f, .18f), new Color(1, .7f, .6f), 26)) delete?.Invoke();
            if (skin.Button(new Rect(BottomX(1), 620, BottomW, 80), "저장", Palette.Gold, Color.clear, Palette.Outline, 28) || enter && GUI.enabled) form.Save();
            if (skin.Button(new Rect(BottomX(2), 620, BottomW, 80), "로그아웃", plain, Palette.Wood, Palette.Cream, 26)) logout?.Invoke();
            GUI.enabled = wasEnabled && !form.Busy;
            if (week != null && skin.Button(new Rect(BottomX(3), 620, BottomW, 80), "이번 주 운동", plain, Palette.Wood, Palette.Cream, 24)) week();
            if (skin.Button(new Rect(BottomX(4), 620, BottomW, 80), "뒤로", plain, Palette.Wood, Palette.Cream, 28) || escape && !asking && GUI.enabled) back?.Invoke();
            GUI.enabled = wasEnabled;
        }

        // Two questions before the account is deleted; each has its own button so one long hand point cannot pass both.
        void DrawDeleteQuestion(ProfileForm form, Rect r, Action delete, bool escape)
        {
            bool last = form.Deleting == ProfileDeleteStep.Confirm;
            skin.BorderBox(r, Palette.A(new Color(.3f, .07f, .05f), 0.96f), new Color(.85f, .3f, .2f), 2);
            skin.Text(new Rect(r.x + 24, r.y + 12, r.width - 200, 34), last ? "정말 탈퇴할까요? 되돌릴 수 없습니다." : "탈퇴하면 계정의 모든 정보가 지워져요.", 22, Palette.Cream, TextAnchor.MiddleLeft, false, true);
            skin.Text(new Rect(r.xMax - 176, r.y + 12, 152, 34), last ? "확인 2/2" : "확인 1/2", 20, Palette.Sand, TextAnchor.MiddleRight, false, true);
            string detail = !string.IsNullOrEmpty(form.Message) ? form.Message : last ? "누르면 바로 지워집니다." : "얼굴 특징값, 닉네임, 설정, 코인과 아이템, 플레이 기록";
            skin.Text(new Rect(r.x + 24, r.y + 46, r.width - 48, 30), detail, 20, form.Failed ? Palette.Error : Palette.Sand, TextAnchor.MiddleLeft, false, true);
            bool wasEnabled = GUI.enabled; GUI.enabled = wasEnabled && !form.Busy;
            // 80 high (120 at 1080p), like the other buttons of the screen.
            var go = last ? new Rect(r.x + 24, r.y + 84, 260, 80) : new Rect(r.xMax - 284, r.y + 84, 260, 80);
            if (skin.Button(go, last ? "탈퇴하기" : "계속", new Color(.7f, .2f, .14f), Color.clear, Palette.Cream, 26)) delete?.Invoke();
            var cancel = last ? new Rect(r.xMax - 284, r.y + 84, 260, 80) : new Rect(r.x + 24, r.y + 84, 260, 80);
            if (skin.Button(cancel, "취소", Palette.A(Palette.Ground, 0.9f), Palette.Wood, Palette.Cream, 26) || escape && GUI.enabled) form.CancelDelete();
            GUI.enabled = wasEnabled;
        }

        // "이번 주 중강도 운동" bar toward the WHO 150 minutes (5 MET or more) with what counts, and the streak (QA 2026-11-25 L2).
        void DrawWeek(ProfileForm form, Rect r)
        {
            skin.BorderBox(r, Palette.A(Palette.Panel, 0.95f), Palette.Wood, 2);
            skin.Text(new Rect(r.x + 24, r.y + 12, r.width - 48, 30), WorkoutReport.WeekGoalTitle, 20, Palette.Gold, TextAnchor.MiddleLeft, false, true);
            skin.Text(new Rect(r.x + 24, r.y + 12, r.width - 48, 30), WorkoutReport.WeekGoalValue(form.WeekMinutes), 20, Palette.Cream, TextAnchor.MiddleRight, false, true);
            wrap ??= new GUIStyle(skin.Style(20, false, TextAnchor.UpperLeft, true)) { wordWrap = true, clipping = TextClipping.Clip };
            var old = GUI.color; GUI.color = Palette.Sand;
            GUI.Label(new Rect(r.x + 24, r.y + 102, r.width - 48, 34), WorkoutReport.WeekGoalNote, wrap);
            GUI.color = old;
            var track = new Rect(r.x + 24, r.y + 50, r.width - 48, 12);
            skin.Box(track, Palette.A(Palette.Ground, .9f));
            float share = Mathf.Clamp01((float)(form.WeekMinutes / ExerciseLog.WeeklyGoalMinutes));
            if (share > 0) skin.Box(new Rect(track.x, track.y, Mathf.Max(4, track.width * share), track.height), share >= 1 ? new Color(.4f, 1, .6f) : Palette.Gold);
            string streak = form.Streak > 0 ? "연속 " + form.Streak.ToString(Num) + "일째 운동 중이에요" : "하루 10분 운동하면 연속 기록이 시작돼요";
            skin.Text(new Rect(r.x + 24, r.y + 68, r.width - 48, 30), streak, 20, Palette.Sand, TextAnchor.MiddleLeft, false, true);
        }
        void DrawStats(ProfileForm form, Rect r)
        {
            skin.BorderBox(r, Palette.A(Palette.Panel, 0.95f), Palette.Wood, 2);
            skin.Text(new Rect(r.x + 24, r.y + 16, r.width - 48, 34), "내 기록", 24, Palette.Gold, TextAnchor.MiddleLeft);
            var stats = form.Stats;
            if (stats == null) { skin.Text(new Rect(r.x + 24, r.y + 70, r.width - 48, 40), form.StatsNote, 22, Palette.Sand, TextAnchor.MiddleLeft, false, true); return; }
            string[] labels = { "오늘 소모 칼로리", "누적 소모 칼로리", "전신 최고 점수", "상체 최고 점수", "키보드 최고 점수" };
            string[] values = { stats.today_kcal.ToString("N0", Num) + "kcal", stats.total_kcal.ToString("N0", Num) + "kcal", Best(stats, 0), Best(stats, 1), Best(stats, 2) };
            for (int i = 0; i < labels.Length; i++)
            {
                float y = r.y + 62 + i * 42;
                // Best scores keep the previous season's record (the score formula changed and the ranking started anew) under the label.
                string previous = i >= 2 ? ProfileForm.Previous(stats, i - 2) : "";
                skin.Text(new Rect(r.x + 24, previous.Length > 0 ? y - 4 : y, 200, previous.Length > 0 ? 28 : 40), labels[i], 22, Palette.Sand, TextAnchor.MiddleLeft, false, true);
                if (previous.Length > 0) skin.Text(new Rect(r.x + 24, y + 22, 220, 20), previous, 13, Palette.Sand, TextAnchor.MiddleLeft, false, true);
                skin.Text(new Rect(r.xMax - 184, y, 160, 40), values[i], 22, Palette.Cream, TextAnchor.MiddleRight);
            }
        }
        static string Best(StatsReply stats, int mode) => stats.best_score != null && mode < stats.best_score.Length && stats.best_score[mode] > 0 ? stats.best_score[mode].ToString("N0", Num) + "점" : "-";
    }
}

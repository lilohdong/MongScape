using Mongscape.Application;
using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation
{
    // The visible calibration before a camera run starts its countdown (and before the tutorial's first lesson).
    public enum RunCalibrationState { None, Measuring, Done }

    // The run's start count (owner 2026-12-01): 3, 2, 1, each StepSeconds, a beep on each number and the go sound when
    // it reaches 0. IHudData.StartBanner counts down from Seconds.
    public static class StartCount
    {
        public const int Numbers = 3;
        public const float StepSeconds = .8f, Seconds = Numbers * StepSeconds;
        // The number on screen for the time left (0 when done).
        public static int Number(float left) => left <= 0 ? 0 : System.Math.Min(Numbers, (int)System.Math.Ceiling(left / StepSeconds - 1e-4f));
    }

    // What the screens need from the running game; implemented by the bootstrap.
    public interface IHudData
    {
        // Who plays the current or next run: the saved profile.
        PlayerProfile Player { get; }
        // The run's pause state: count-in number, silhouette, X gesture progress (plan 6-7a).
        PauseFlow Pause { get; }
        PlayerProfile SavedProfile { get; }
        // The judging chosen on the play style screen (remembered on this PC); the run's own judging is RunSession.Judging.
        Judging Judging { get; set; }
        Texture CameraTexture { get; }
        // A webcam is plugged in. Without one no screen shows a camera view.
        bool CameraDetected { get; }
        // Full-body and upper-body play can be chosen: a camera is connected (or an automated test/tool run).
        bool BodyStylesAllowed { get; }
        PoseFrame PoseFrame { get; }
        PoseStatus PoseStatus { get; }
        string PoseMessage { get; }
        string PoseDiagnostics { get; }
        // What the classifier sees right now, so players can check recognition before and during a run.
        MotionReading Motion { get; }
        float SecondsSinceJump { get; }
        float SecondsSinceKneeStep { get; }
        float CalibrationProgress { get; }
        // Full body calibration waits for both knees to be in view.
        bool PoseKneesMissing { get; }
        // Calibration restarted just now because the player moved ("움직이지 마세요").
        bool PoseCalibrationMoving { get; }
        // How the player stands in the camera picture; Ok when everything from the head to the ankles shows.
        FramingIssue PoseFraming { get; }
        // In play: the player stands too close (cut off) or too far (small) for the camera; the run HUD shows an icon.
        DistanceState PoseDistance { get; }
        float StepsPerMinute { get; }
        CadenceStage Cadence { get; }
        // The run is held on the calibration screen (Measuring), or shows "OK!" and the camera flying to its corner (Done).
        RunCalibrationState RunCalibration { get; }
        // The calibration screen's steps (run start, tutorial, the result screen's 보정); BeginCalibration opens it from scratch.
        CalibrationGate Calibration { get; }
        void BeginCalibration();
        // A tutorial run: the calibration screen explains itself once.
        bool TutorialRun { get; }
        // Joint recording (F6, Editor and development builds) is on.
        bool PoseRecording { get; }
        bool BodyActive { get; }
        // Rescued monkeys the member holds (0 for a guest) and the trait levels owned; TraitsForSale is false for a guest,
        // who sees the price list but cannot unlock.
        int Monkeys { get; }
        TraitLevels Traits { get; }
        bool TraitsForSale { get; }
        Leaderboard Board { get; }
        PlayerStats Stats { get; }
        // The run that just finished: its entry, rank among all runs and today, whether it beat the best score for its play style, and that best.
        RankingEntry LastEntry { get; }
        // A guest's last run can still be renamed from "게스트" on this PC's ranking.
        bool CanNameLastRun { get; }
        bool NameLastRun(string name);
        int LastRank { get; }
        int LastTodayRank { get; }
        // A member's run is compared with the member's best for its play style from /stats, taken before this run was saved;
        // LastBestScore is that earlier best, -1 when there is none to show (guests, or the server did not answer).
        bool LastNewBest { get; }
        int LastBestScore { get; }
        // The member's totals from /stats after this run was saved: null while waiting (or for a guest); LastStatsFailed when it could not be read.
        StatsReply LastStats { get; }
        bool LastStatsFailed { get; }
        // The member's best score for the current play style, shown on the HUD and pause screen; -1 for a guest.
        int BestScore { get; }
        // The member's last run could not be saved on the account server (kept in memory and retried with the next run).
        bool RunSaveFailed { get; }
        float StartBanner { get; }
        float CaughtFlash { get; }
        void PreviewStyle(PlayStyle style);
        // done(ok, reason): members unlock the next level on the account server; guests cannot.
        void UnlockTrait(TraitId trait, System.Action<bool, string> done);
        // Reads the server's trait prices (the trait screen calls it when it opens).
        void LoadTraitPrices();
        void SaveProfile(PlayerProfile profile);
        void Recalibrate();
        // The running ranking strip (loaded at the start of a run; not in the tutorial), whether a hazard is close
        // (the strip stays small and holds its overtake effect).
        RankRace Race { get; }
        bool HazardNear { get; }
        // The course done least this week, marked "추천" on the fork preview.
        ExerciseKind Recommended { get; }
        // The step signal of the run (left and right step icons, the speed bars); null when the run counts no steps (the cart,
        // a style without steps).
        StepFeedback Steps => null;
        // Weekly goal (moderate minutes, of 150) and the daily streak of the current player.
        double WeekMinutes { get; }
        int Streak { get; }
        // Monkeys the last run brought home (0 for a guest or none).
        int LastMonkeys { get; }
        // The tutorial's joint comparison panel is open (bottom middle); the HUD notice moves aside then (QA 2026-11-25 M7).
        bool JointCompareOpen => false;
        // The profile's week card (members): goal minutes per day from Monday, and active minutes per map (zoo, prison, mine).
        double[] WeekDays => null;
        double[] WeekMaps => null;
    }

    // Draws the mirrored webcam image with the detected skeleton; returns the video rect for overlays.
    internal static class PosePreview
    {
        private static readonly Color Bone = new Color(.3f, 1f, .55f), Joint = new Color(1f, .85f, .2f);
        public const string KneesHint = "무릎까지 보이게 뒤로 물러나 주세요";
        // A webcam is plugged in and already delivering frames.
        public static bool Live(IHudData data)
        {
            var texture = data?.CameraTexture;
            return data != null && data.CameraDetected && texture != null && texture.width > 16 && data.PoseStatus != PoseStatus.NoCamera;
        }
        // The small mirrored webcam corner of the menu screens: only while a camera is live, nothing otherwise.
        public static void DrawCorner(HudSkin skin, Rect area, IHudData data)
        {
            if (!Live(data) || Event.current.type != EventType.Repaint) return;
            UiLayoutProbe.Paused = true; skin.Panel(area, .95f); UiLayoutProbe.Paused = false;
            var inner = new Rect(area.x + 4, area.y + 4, area.width - 8, area.height - 8);
            // Fill the frame: crop the video's centre to the frame's shape instead of leaving side bars; mirrored like a mirror.
            var texture = data.CameraTexture;
            float video = texture.width / (float)texture.height, frame = inner.width / inner.height;
            var uv = video > frame ? new Rect(.5f + frame / video * .5f, 0, -frame / video, 1) : new Rect(1, .5f - video / frame * .5f, -1, video / frame);
            GUI.color = Color.white; GUI.DrawTextureWithTexCoords(inner, texture, uv);
            // The followed person's skeleton over the video, the run HUD's green bones in the same mirror view; nobody found:
            // only a grey person in the middle (no words, the corner is too small to read them).
            var pose = data.PoseFrame;
            bool body = pose != null && pose.HasPose && data.PoseStatus >= PoseStatus.Searching;
            if (body) CornerSkeleton(inner, pose, video, GesturePointer.Hand);
            else
            {
                GUI.color = new Color(0, 0, 0, .35f); GUI.DrawTexture(inner, Texture2D.whiteTexture);
                float h = inner.height * .8f;
                GUI.color = new Color(.62f, .62f, .64f, .9f);
                GUI.DrawTexture(new Rect(inner.center.x - h * .25f, inner.center.y - h * .5f, h * .5f, h), PersonIcon, ScaleMode.ScaleToFit);
            }
            GUI.color = Color.white;
        }
        // Landmarks are mirror-view (X = 1 - u, like the mirrored picture), so they map straight onto the cropped corner.
        public static Vector2 CornerPoint(Rect view, float videoAspect, float x, float y)
        {
            float frame = view.width / view.height;
            return videoAspect > frame
                ? new Vector2(view.center.x + (x - .5f) * view.width * videoAspect / frame, view.y + y * view.height)
                : new Vector2(view.x + x * view.width, view.center.y + (y - .5f) * view.height * frame / videoAspect);
        }
        // The pointing hand (wrist 15 or 16; -1 none) lights its forearm, wrist and elbow in the cursor's colour, thicker and with
        // a soft glow, so the player sees which hand moves the cursor (owner 2026-12-03); it follows the hand at once.
        public const float HandWidth = 2.2f, HandGlow = 2.2f;
        public static bool PointingBone(int a, int b, int hand) => hand == 15 && (a == 13 && b == 15 || a == 15 && b == 13) || hand == 16 && (a == 14 && b == 16 || a == 16 && b == 14);
        public static int ElbowOf(int hand) => hand == 15 ? 13 : hand == 16 ? 14 : -1;
        private static void CornerSkeleton(Rect view, PoseFrame pose, float videoAspect, int hand)
        {
            float width = Mathf.Max(2.5f, view.height / 36f);
            for (int b = 0; b < PoseJoint.Bones.GetLength(0); b++)
            {
                int i = PoseJoint.Bones[b, 0], j = PoseJoint.Bones[b, 1];
                if (PointingBone(i, j, hand)) continue;
                var p = pose.Points[i]; var q = pose.Points[j];
                if (p.Visibility < .5f || q.Visibility < .5f) continue;
                var a = CornerPoint(view, videoAspect, p.X, p.Y); var c = CornerPoint(view, videoAspect, q.X, q.Y);
                // Cropped off the corner's sides: only the part inside the picture.
                // While a hand points, the other bones step back a little so the lit arm reads at a glance.
                if (Clip(view, ref a, ref c)) Line(a, c, width, hand >= 0 ? new Color(Bone.r, Bone.g, Bone.b, .6f) : Bone);
            }
            int elbow = ElbowOf(hand);
            if (elbow < 0) return;
            // Drawn last, over the other bones. The pointer already trusts this hand, so a weaker elbow still shows.
            var w = pose.Points[hand]; var e = pose.Points[elbow];
            if (w.Visibility < .3f || e.Visibility < .3f) return;
            var from = CornerPoint(view, videoAspect, e.X, e.Y); var to = CornerPoint(view, videoAspect, w.X, w.Y);
            var lit = GesturePointer.CursorColor; lit.a = 1;
            float thick = width * HandWidth;
            if (!Clip(view, ref from, ref to)) return;
            Line(from, to, thick * HandGlow, new Color(lit.r, lit.g, lit.b, .22f));
            Line(from, to, thick * 1.5f, new Color(lit.r, lit.g, lit.b, .35f));
            Line(from, to, thick, lit);
            // Wrist and elbow: a glow dot under a bright one (the wrist larger: it is the hand that points).
            Disc(to, thick * 1.6f, new Color(lit.r, lit.g, lit.b, .3f)); Disc(to, thick * .95f, lit); Disc(to, thick * .45f, Color.white);
            Disc(from, thick * 1.1f, new Color(lit.r, lit.g, lit.b, .3f)); Disc(from, thick * .7f, lit);
        }
        private static Texture2D disc;
        // A round dot of radius r at c in GUI space.
        private static void Disc(Vector2 c, float r, Color color)
        {
            if (disc == null)
            {
                const int n = 32; disc = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "CornerDot", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float d = new Vector2(x + .5f - n * .5f, y + .5f - n * .5f).magnitude; disc.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(n * .5f - d))); }
                disc.Apply(false, true);
            }
            GUI.color = color; GUI.DrawTexture(new Rect(c.x - r, c.y - r, r * 2, r * 2), disc);
        }
        // Liang-Barsky: trims the segment to the rect; false when none of it is inside.
        public static bool Clip(Rect r, ref Vector2 a, ref Vector2 b)
        {
            float t0 = 0, t1 = 1; var d = b - a;
            float[] p = { -d.x, d.x, -d.y, d.y }, q = { a.x - r.xMin, r.xMax - a.x, a.y - r.yMin, r.yMax - a.y };
            for (int i = 0; i < 4; i++)
            {
                if (Mathf.Approximately(p[i], 0)) { if (q[i] < 0) return false; continue; }
                float t = q[i] / p[i];
                if (p[i] < 0) { if (t > t1) return false; if (t > t0) t0 = t; }
                else { if (t < t0) return false; if (t < t1) t1 = t; }
            }
            var start = a; a = start + d * t0; b = start + d * t1;
            return true;
        }
        // A straight bar from a to b in GUI space, rotated about a under the current GUI matrix.
        private static void Line(Vector2 a, Vector2 b, float width, Color color)
        {
            var d = b - a; float length = d.magnitude; if (length < .5f) return;
            var old = GUI.matrix;
            GUI.matrix = old * Matrix4x4.TRS(a, Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg), Vector3.one) * Matrix4x4.Translate(-a);
            GUI.color = color; GUI.DrawTexture(new Rect(a.x, a.y - width * .5f, length, width), Texture2D.whiteTexture);
            GUI.matrix = old;
        }
        private static Texture2D personIcon;
        // The standing person of the tracking-lost screen (UiIcons.Person), drawn once into a white mask to tint.
        public static Texture2D PersonIcon => personIcon != null ? personIcon : personIcon = BuildPersonIcon(64, 128);
        private static Texture2D BuildPersonIcon(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "CornerPerson", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[w * h];
            float H = h, cx = w * .5f, limb = H * .075f * .5f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // Texture rows go bottom-up; the shape is laid out top-down like the UI Toolkit icon.
                var p = new Vector2(x + .5f, h - y - .5f);
                float d = (p - new Vector2(cx, H * .085f)).magnitude - H * .075f;
                d = Mathf.Min(d, Box(p, new Rect(cx - H * .1f, H * .18f, H * .2f, H * .36f), H * .05f));
                d = Mathf.Min(d, Capsule(p, new Vector2(cx - H * .12f, H * .22f), new Vector2(cx - H * .19f, H * .5f)) - limb);
                d = Mathf.Min(d, Capsule(p, new Vector2(cx + H * .12f, H * .22f), new Vector2(cx + H * .19f, H * .5f)) - limb);
                d = Mathf.Min(d, Capsule(p, new Vector2(cx - H * .06f, H * .52f), new Vector2(cx - H * .09f, H * .96f)) - limb * 1.1f);
                d = Mathf.Min(d, Capsule(p, new Vector2(cx + H * .06f, H * .52f), new Vector2(cx + H * .09f, H * .96f)) - limb * 1.1f);
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(.5f - d) * 255));
            }
            t.SetPixels32(pixels); t.Apply(false, true);
            return t;
        }
        private static float Capsule(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }
        private static float Box(Vector2 p, Rect r, float radius)
        {
            var q = new Vector2(Mathf.Abs(p.x - r.center.x) - (r.width * .5f - radius), Mathf.Abs(p.y - r.center.y) - (r.height * .5f - radius));
            return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - radius;
        }
        // Without a webcam the video area becomes a short notice instead of an empty frame; returns Rect.zero then.
        public static Rect Draw(HudSkin skin, Rect area, IHudData data, bool showStatus, bool drawSkeleton = true)
        {
            if (!data.CameraDetected) { NoCamera(skin, area); return Rect.zero; }
            skin.Panel(area, .9f);
            var inner = new Rect(area.x + 6, area.y + 6, area.width - 12, area.height - 12);
            var texture = data.CameraTexture;
            var frame = data.PoseFrame;
            Rect view = inner;
            if (texture != null && texture.width > 16)
            {
                float aspect = texture.width / (float)texture.height;
                view = inner.width / inner.height > aspect ? new Rect(inner.center.x - inner.height * aspect * .5f, inner.y, inner.height * aspect, inner.height)
                    : new Rect(inner.x, inner.center.y - inner.width / aspect * .5f, inner.width, inner.width / aspect);
                GUI.color = Color.white;
                // Mirror horizontally so the player sees themselves like a mirror.
                GUI.DrawTextureWithTexCoords(view, texture, new Rect(1, 0, -1, 1));
            }
            if (drawSkeleton && frame != null && frame.HasPose)
            {
                for (int b = 0; b < PoseJoint.Bones.GetLength(0); b++)
                {
                    var p = frame.Points[PoseJoint.Bones[b, 0]]; var q = frame.Points[PoseJoint.Bones[b, 1]];
                    if (p.Visibility < .5f || q.Visibility < .5f) continue;
                    GUI.color = Bone;
                    for (int s = 0; s <= 10; s++)
                    {
                        float t = s / 10f;
                        Dot(view, Mathf.Lerp(p.X, q.X, t), Mathf.Lerp(p.Y, q.Y, t), 4);
                    }
                }
                GUI.color = Joint;
                for (int i = 11; i < 29; i++) if (frame.Points[i].Visibility >= .5f) Dot(view, frame.Points[i].X, frame.Points[i].Y, 8);
                if (frame.Points[0].Visibility >= .5f) Dot(view, frame.Points[0].X, frame.Points[0].Y, 10);
            }
            GUI.color = Color.white;
            if (!showStatus) return view;
            var status = data.PoseStatus;
            if ((status == PoseStatus.NoCamera || status == PoseStatus.NoModel) && !string.IsNullOrEmpty(data.PoseMessage))
                GUI.Label(new Rect(area.x + 16, area.y + 16, area.width - 32, area.height - 70), data.PoseMessage, skin.Style(16, FontStyle.Normal));
            string text = status == PoseStatus.Calibrating && data.PoseKneesMissing ? KneesHint : PoseStatusText.Korean(status);
            if (status == PoseStatus.Tracking && data.StepsPerMinute > 0) text += " (분당 " + Mathf.RoundToInt(data.StepsPerMinute) + "걸음, " + Domain.Cadence.Korean(data.Cadence) + ")";
            // Camera setup: a body cut off at the picture's edge (or standing too far or to one side) gets a hint instead.
            string hint = FramingHint(data, status);
            if (hint != null) text = hint;
            var label = new Rect(area.x, area.yMax - 34, area.width, 30);
            skin.Card(label, new Color(0, 0, 0, .6f));
            if (hint != null) GUI.color = Palette.Warn;
            GUI.Label(label, text, skin.Centered(18, FontStyle.Bold));
            GUI.color = Color.white;
            if (status == PoseStatus.Tracking && data.Motion != null) DrawMotion(skin, area, data);
            // Diagnostics for tuning: tracking mode, shoulder confidence, detector score, inference rate.
            if (!string.IsNullOrEmpty(data.PoseDiagnostics) && area.width > 300)
            {
                GUI.color = new Color(1, 1, 1, .8f); GUI.Label(new Rect(area.x + 10, area.yMax - 64, area.width - 20, 22), data.PoseDiagnostics, skin.Style(13, FontStyle.Normal)); GUI.color = Color.white;
            }
            if (status == PoseStatus.Calibrating)
            {
                GUI.color = new Color(1, 1, 1, .25f); GUI.DrawTexture(new Rect(area.x + 20, area.yMax - 44, area.width - 40, 6), Texture2D.whiteTexture);
                GUI.color = new Color(.3f, 1f, .55f); GUI.DrawTexture(new Rect(area.x + 20, area.yMax - 44, (area.width - 40) * data.CalibrationProgress, 6), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            return view;
        }
        // The camera setup hint for this frame, or null (also null without a body style, a camera or a model).
        public static string FramingHint(IHudData data, PoseStatus status)
        {
            if (data?.Player == null || (status != PoseStatus.Tracking && status != PoseStatus.Calibrating && status != PoseStatus.Searching)) return null;
            var issue = data.PoseFraming;
            if (status == PoseStatus.Calibrating && data.PoseKneesMissing) return KneesHint;
            return issue == FramingIssue.Ok ? null : CameraFraming.Hint(issue, data.Player.Style);
        }
        private static void NoCamera(HudSkin skin, Rect area)
        {
            skin.Panel(area, .9f);
            GUI.color = Palette.Cream; GUI.Label(new Rect(area.x, area.center.y - 34, area.width, 36), "카메라가 감지되지 않았어요", skin.Centered(24, FontStyle.Bold));
            GUI.color = Palette.Sand; GUI.Label(new Rect(area.x + 16, area.center.y + 6, area.width - 32, 28), "웹캠을 연결하면 자동으로 켜집니다", skin.Centered(17, FontStyle.Normal));
            GUI.color = Color.white;
        }
        // Live feedback: which lane zone the body is in and which action is being recognised.
        private static void DrawMotion(HudSkin skin, Rect area, IHudData data)
        {
            var motion = data.Motion;
            var lane = new Rect(area.x + 8, area.y + 8, 120, 34);
            skin.Card(lane, new Color(0, 0, 0, .6f));
            GUI.Label(lane, motion.Lane < 0 ? "◀ 왼쪽" : motion.Lane > 0 ? "오른쪽 ▶" : "가운데", skin.Centered(18, FontStyle.Bold));
            string action = data.SecondsSinceJump < .6f ? "점프!" : motion.Crouch ? "숙이기" : data.SecondsSinceKneeStep < .7f ? "무릎이나 팔 당기기" : null;
            if (action == null) return;
            var badge = new Rect(area.xMax - 158, area.y + 8, 150, 34);
            skin.Card(badge, Palette.A(Palette.Gold, .9f));
            GUI.color = Palette.Outline; GUI.Label(badge, action, skin.Centered(19, FontStyle.Bold)); GUI.color = Color.white;
        }
        private static void Dot(Rect view, float x, float y, float size)
        {
            if (x < 0 || x > 1 || y < 0 || y > 1) return;
            GUI.DrawTexture(new Rect(view.x + x * view.width - size * .5f, view.y + y * view.height - size * .5f, size, size), Texture2D.whiteTexture);
        }
    }
}

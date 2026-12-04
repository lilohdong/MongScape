using Mongscape.Domain;
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // The calibration screen (CalibrationGate; owner 2026-12-01). One picture for the run start, the tutorial and the
    // result screen's 보정:
    //   top: one big line ("틀 안에 서 주세요", "가만히 있어 주세요"), nothing at the bottom
    //   middle: the camera, large and mirrored, with the skeleton and a dashed person frame; the frame's head, hands and
    //   feet (upper body: head and shoulders) turn green as they come inside
    //   left: the too close / too far icon (the run HUD's), right: the ring that fills while the pose is measured
    //   then "OK!" over the camera, and the camera window shrinks and flies to where play shows it (Target).
    //   bottom right: 돌아가기 (owner 2026-12-04), pressed by the hand resting on it LeaveSeconds, the mouse, or the X held a
    //   second (its fill runs along the button). The hand cursor takes no hand hanging down (HandMenuPointer: the wrist
    //   within 0.9 shoulder widths under the shoulders), so standing in the frame with the arms down never reaches it; the
    //   hand out to the side at chest height does, also too close to the camera (a top corner then needs the hand over
    //   the top of the picture). After StuckSeconds the line says what is wrong and the button lights up.
    public sealed class CalibrationView
    {
        public readonly UiRoot Root;
        // The big camera window and, by default, the run HUD's pose window (bottom right) it flies to.
        public static readonly Rect Big = new Rect(440, 170, 1040, 780);
        public static readonly Rect PlaySlot = new Rect(1920 - 36 - 294, 1080 - 36 - 218, 294, 218);
        public Rect Target = PlaySlot;
        public const string CallFrame = "틀 안에 서 주세요", CallStill = "가만히 있어 주세요", CallBack = "한 걸음 뒤로 가 주세요",
            CallCloser = "한 걸음 앞으로 와 주세요", CallCamera = "카메라 준비 중";
        // 돌아가기 (1920x1080 frame): lower right, under the ring, clear of the camera window. Its middle is the wrist about
        // 0.4 shoulder widths under the shoulders, half a width above where the cursor lets go of a lowered hand (the very
        // bottom corner left only a quarter, about 9 cm: a hand a little too low lost the cursor).
        public static readonly Rect LeaveRect = new Rect(1920 - 48 - 380, 780, 380, 120);
        public const string LeaveLabel = "돌아가기";
        public Action Leave;
        public readonly GestureButtons Gestures;
        public readonly UiButton LeaveButton;
        readonly VisualElement crossFill;
        bool stuckShown;

        readonly VisualElement frame, dim, window;
        readonly Image image;
        readonly ShapeElement skeleton, outline, ring, distance;
        readonly Label call, ok;
        IHudData data;
        CalibrationGate gate;
        float now;
        DistanceState distanceShown;

        static readonly Color Green = new Color(.3f, 1f, .55f), Dash = new Color(1, 1, 1, .85f), Off = new Color(1, 1, 1, .22f);

        public CalibrationView(GameObject host)
        {
            Root = new UiRoot(host, "Calibration", 9);
            frame = Root.Frame;
            dim = new VisualElement { pickingMode = PickingMode.Ignore }; UiTokens.Fill(dim); dim.style.backgroundColor = UiTokens.Dim(UiTokens.Deep, .86f);
            frame.Add(dim);
            call = UiTokens.Label("", 64, UiTokens.Text, TextAnchor.MiddleCenter); UiTokens.Absolute(call, 0, 46, 1920, 100);
            frame.Add(call);
            distance = UiIcons.Make(110, 470, 220, UiIcons.Distance(() => distanceShown == DistanceState.TooClose, UiTokens.Warn, UiTokens.Deep, UiTokens.Danger));
            frame.Add(distance);
            ring = UiIcons.Make(1540, 440, 280, DrawRing);
            frame.Add(ring);

            window = new VisualElement { pickingMode = PickingMode.Ignore }; window.style.position = Position.Absolute; window.style.overflow = Overflow.Hidden;
            window.style.backgroundColor = UiTokens.Deep;
            image = new Image { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleAndCrop }; UiTokens.Fill(image);
            // Mirrored like a mirror (landmarks are already mirror view).
            image.style.scale = new Scale(new Vector3(-1, 1, 1));
            skeleton = new ShapeElement(DrawSkeleton); UiTokens.Fill(skeleton);
            outline = new ShapeElement(DrawOutline); UiTokens.Fill(outline);
            // Solid gold with a thick dark outline, so it reads over the person and the skeleton.
            ok = UiTokens.Label("OK!", 240, UiTokens.Accent, TextAnchor.MiddleCenter); UiTokens.Fill(ok);
            ok.style.unityTextOutlineWidth = 7; ok.style.unityTextOutlineColor = UiTokens.Deep;
            ok.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
            window.Add(image); window.Add(outline); window.Add(skeleton); window.Add(ok);
            frame.Add(window);
            Place(Big);
            Gestures = new GestureButtons(frame) { Seconds = CalibrationGate.LeaveSeconds };
            LeaveButton = Gestures.Add(new UiButton(LeaveLabel, false, () => Leave?.Invoke(), 56, MenuIcons.Back(UiTokens.Text)));
            UiTokens.Absolute(LeaveButton, LeaveRect.x, LeaveRect.y, LeaveRect.width, LeaveRect.height);
            LeaveButton.style.overflow = Overflow.Hidden;
            // The X's fill: a bar along the bottom of the button.
            crossFill = new VisualElement { pickingMode = PickingMode.Ignore };
            crossFill.style.position = Position.Absolute; crossFill.style.left = 0; crossFill.style.bottom = 0; crossFill.style.height = 12;
            crossFill.style.backgroundColor = Green;
            LeaveButton.Add(crossFill);
            frame.Add(LeaveButton);
            Root.Visible = false;
        }
        // Lights 돌아가기 after StuckSeconds (gold like the one primary button, its border pulsing) or puts it back. The
        // pulse is colour only: a size change moves the button's rect, and the hand's hold starts over on a moved target.
        float glow;
        void LightLeave(bool on, float time)
        {
            bool changed = on != stuckShown;
            if (changed)
            {
                stuckShown = on;
                LeaveButton.Look = on ? (Action<bool>)(_ =>
                {
                    LeaveButton.style.backgroundColor = UiTokens.Accent;
                    UiTokens.Border(LeaveButton, 5, Color.Lerp(UiTokens.WarnHi, Color.white, glow));
                    LeaveButton.Text.style.color = UiTokens.Panel;
                }) : null;
            }
            glow = on ? .5f + .5f * Mathf.Sin(time * 5f) : 0;
            if (on || changed) LeaveButton.Paint();
        }
        // The line after StuckSeconds: what keeps the frame from finishing, in the words of the distance calls.
        public static string ProblemLine(CalibrationProblem problem)
        {
            switch (problem)
            {
                case CalibrationProblem.NoBody: return "몸이 안 보여요";
                case CalibrationProblem.TooClose: return "너무 가까워요, " + CallBack;
                case CalibrationProblem.TooFar: return "너무 멀어요, " + CallCloser;
                case CalibrationProblem.Head: return "머리가 틀 밖이에요";
                case CalibrationProblem.Feet: return "발이 안 보여요";
                case CalibrationProblem.Hands: return "두 손을 틀에 맞춰 주세요";
                case CalibrationProblem.Shoulders: return "어깨가 틀 밖이에요";
                default: return CallStill;
            }
        }

        public void Hide() => Root.Visible = false;

        public void Render(IHudData hudData, float time)
        {
            data = hudData; gate = data?.Calibration; now = time;
            if (gate == null || gate.Step == CalibrationStep.Off || gate.Step == CalibrationStep.Done) { Hide(); return; }
            Root.Visible = true; Root.Layout();
            double clock = Time.realtimeSinceStartupAsDouble;
            float fly = UiTokens.Ease(gate.Fly(clock));
            bool okStep = gate.Step == CalibrationStep.Ok;
            Place(Lerp(Big, Target, fly));
            UiTokens.Border(window, Mathf.Lerp(8, 4, fly), okStep ? UiTokens.Accent : gate.AllIn ? Green : UiTokens.PanelEdge);
            float fade = 1 - fly;
            dim.style.opacity = fade; call.style.opacity = fade; ring.style.opacity = fade;
            image.image = data.CameraTexture;
            // The call: one line only.
            var status = data.PoseStatus;
            string line = okStep ? "" : status == PoseStatus.NoCamera || status == PoseStatus.NoModel ? PoseStatusText.Korean(status)
                : status == PoseStatus.Starting || data.CameraTexture == null ? CallCamera
                : gate.Distance == DistanceState.TooClose ? CallBack : gate.Distance == DistanceState.TooFar ? CallCloser
                : gate.AllIn ? CallStill : CallFrame;
            bool stuck = !okStep && gate.Stuck(clock) && line != CallCamera && (status == PoseStatus.Tracking || status == PoseStatus.Calibrating || status == PoseStatus.Searching);
            if (stuck) line = ProblemLine(gate.Problem);
            if (call.text != line) call.text = line;
            call.style.color = stuck || gate.Distance != DistanceState.Ok ? UiTokens.Warn : UiTokens.Text;
            // 돌아가기 until "OK!"; the X's fill along it.
            UiTokens.Show(LeaveButton, !okStep);
            LightLeave(!okStep && gate.Stuck(clock), time);
            crossFill.style.width = Length.Percent(100 * Mathf.Clamp01(gate.CrossProgress));
            if (distanceShown != gate.Distance) { distanceShown = gate.Distance; distance.MarkDirtyRepaint(); }
            UiTokens.Show(distance, !okStep && gate.Distance != DistanceState.Ok);
            UiTokens.Show(ring, gate.Step == CalibrationStep.Filling || gate.Step == CalibrationStep.Holding || okStep);
            UiTokens.Show(outline, !okStep);
            // "OK!" pops in, rides the shrinking window and fades on the way.
            UiTokens.Show(ok, okStep);
            if (okStep)
            {
                float since = (float)gate.SinceOk(clock);
                float pop = since < .25f ? UiTokens.Pop(since / .25f, .25f) : 1;
                float s = pop * Mathf.Lerp(1, .3f, fly);
                ok.style.scale = new Scale(new Vector3(s, s, 1)); ok.style.opacity = 1 - Mathf.Clamp01((fly - .6f) / .4f);
            }
            skeleton.MarkDirtyRepaint(); outline.MarkDirtyRepaint(); ring.MarkDirtyRepaint();
        }

        void Place(Rect r) { window.style.left = r.x; window.style.top = r.y; window.style.width = r.width; window.style.height = r.height; }
        static Rect Lerp(Rect a, Rect b, float t) => new Rect(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), Mathf.Lerp(a.width, b.width, t), Mathf.Lerp(a.height, b.height, t));

        // Picture point (mirror view 0..1) to the window, cropped like the image (ScaleAndCrop).
        Vector2 P(Rect r, float x, float y)
        {
            var frameData = data?.PoseFrame;
            float aspect = frameData != null && frameData.Aspect > 0 ? frameData.Aspect : 4f / 3f;
            float w = r.width, h = r.height; float vw = Mathf.Max(w, h * aspect), vh = vw / aspect; if (vh < h) { vh = h; vw = h * aspect; }
            return new Vector2(r.center.x + (x - .5f) * vw, r.center.y + (y - .5f) * vh);
        }

        void DrawSkeleton(Painter2D p, Rect r)
        {
            var f = data?.PoseFrame;
            if (f == null || !f.HasPose || data.PoseStatus < PoseStatus.Searching) return;
            float width = Mathf.Max(2, r.height / 130f);
            for (int b = 0; b < PoseJoint.Bones.GetLength(0); b++)
            {
                var a = f.Points[PoseJoint.Bones[b, 0]]; var c = f.Points[PoseJoint.Bones[b, 1]];
                if (a.Visibility < .5f || c.Visibility < .5f) continue;
                UiIcons.Line(p, P(r, a.X, a.Y), P(r, c.X, c.Y), width, Green);
            }
        }

        // The dashed person to stand in, drawn in picture coordinates (dx in picture heights from the middle, y down), and
        // a marker on each part the gate checks: a dashed circle, green and filled once that part is inside.
        void DrawOutline(Painter2D p, Rect r)
        {
            if (gate == null) return;
            bool upper = gate.Style == PlayStyle.UpperBody;
            var f = data?.PoseFrame;
            float aspect = f != null && f.Aspect > 0 ? f.Aspect : 4f / 3f;
            Vector2 Q(float dx, float y) => P(r, .5f + dx / aspect, y);
            float unit = (P(r, .5f, 1) - P(r, .5f, 0)).y;
            float line = Mathf.Max(2, unit / 160f);
            var contour = upper ? UpperContour : FullContour;
            int n = contour.Length / 2;
            var path = new Vector2[n * 2];
            for (int i = 0; i < n; i++) path[i] = Q(contour[i * 2], contour[i * 2 + 1]);
            for (int i = 0; i < n; i++) path[n + i] = Q(-contour[(n - 1 - i) * 2], contour[(n - 1 - i) * 2 + 1]);
            DashedPath(p, path, line, Dash, unit * .028f, unit * .018f);
            var head = upper ? new Vector2(0, .24f) : new Vector2(0, .165f);
            float headR = upper ? .11f : .062f;
            DashedCircle(p, Q(head.x, head.y), headR * unit, line, Dash);
            foreach (var part in CalibrationGate.PartsFor(gate.Style))
            {
                CalibrationGate.Spot(part, gate.Style, out float sx, out float sy);
                var c = Q(sx, sy);
                float rad = unit * (upper ? .045f : .032f);
                if (gate.IsLit(part))
                {
                    UiIcons.Circle(p, c, rad, Green);
                    float k = rad * .5f;
                    p.strokeColor = UiTokens.Deep; p.lineWidth = Mathf.Max(2, rad * .22f); p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                    p.BeginPath(); p.MoveTo(c + new Vector2(-k, 0)); p.LineTo(c + new Vector2(-k * .25f, k * .7f)); p.LineTo(c + new Vector2(k, -k * .6f)); p.Stroke();
                }
                else { UiIcons.Circle(p, c, rad, new Color(0, 0, 0, .35f)); DashedCircle(p, c, rad, line, Off, 10); }
            }
        }

        // Half outlines (the right side; the left mirrors it), dx and y pairs.
        static readonly float[] FullContour =
        {
            0, .232f, .03f, .235f, .045f, .26f, .1f, .275f, .125f, .3f, .14f, .44f, .155f, .57f, .15f, .62f, .125f, .625f, .118f, .58f,
            .105f, .45f, .095f, .38f, .09f, .58f, .085f, .75f, .08f, .91f, .095f, .955f, .025f, .955f, .02f, .75f, .01f, .64f, 0, .64f,
        };
        static readonly float[] UpperContour =
        {
            0, .35f, .05f, .36f, .06f, .4f, .2f, .45f, .27f, .5f, .3f, .62f, .31f, .99f, 0, .99f,
        };
        static void DashedPath(Painter2D p, Vector2[] pts, float width, Color color, float dash, float gap)
        {
            p.strokeColor = color; p.lineWidth = width; p.lineCap = LineCap.Round;
            float carry = 0; bool on = true;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % pts.Length];
                float len = Vector2.Distance(a, b), at = 0;
                if (len < .01f) continue;
                Vector2 dir = (b - a) / len;
                while (at < len)
                {
                    float step = Mathf.Min((on ? dash : gap) - carry, len - at);
                    if (on) { p.BeginPath(); p.MoveTo(a + dir * at); p.LineTo(a + dir * (at + step)); p.Stroke(); }
                    at += step; carry += step;
                    if (carry >= (on ? dash : gap) - .001f) { carry = 0; on = !on; }
                }
            }
        }
        static void DashedCircle(Painter2D p, Vector2 c, float r, float width, Color color, int dashes = 22)
            => UiIcons.DashedEllipse(p, c, r, r, width, color, dashes);

        // The ring fills clockwise from the top; while holding still it waits empty, then fills (green), gold at OK.
        void DrawRing(Painter2D p, Rect r)
        {
            if (gate == null) return;
            var c = r.center; float rad = r.width * .4f, w = r.width * .1f;
            UiIcons.Circle(p, c, rad + w * .8f, UiTokens.A(UiTokens.Panel, .92f));
            UiIcons.Ring(p, c, rad, w, new Color(1, 1, 1, .16f));
            float g = Mathf.Clamp01(gate.Gauge);
            bool okStep = gate.Step == CalibrationStep.Ok;
            if (g > .001f) UiIcons.Ring(p, c, rad, w, okStep ? UiTokens.Accent : Green, -90, -90 + 360 * g);
            // A standing person in the middle: the pose being measured.
            float h = rad * 1.15f;
            UiIcons.Person(() => okStep ? UiTokens.Accent : g > 0 ? Green : UiTokens.Text)(p, new Rect(c.x - h * .3f, c.y - h * .5f, h * .6f, h));
        }
    }
}

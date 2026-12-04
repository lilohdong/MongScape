using Mongscape.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // The step signal (exhibition 2026-12-03): players running in place could not tell whether their steps counted. Left of
    // the camera window, small and without text: a left and a right icon light in turn as each step counts (a foot, a knee on
    // the stairs, an arm for the upper body, the F and J keys or W on the stairs for the keyboard), three bars show the speed
    // stage (walk, run, sprint), and with no step for StepFeedback.StaleSeconds everything dims. Clear of the action cue, the
    // pose window, the distance badge and the webcam corner (CameraLayoutTests).
    public sealed class StepSignalView
    {
        // In the 1920x1080 layout: bottom aligned with the pose window (36 px above the edge), 14 px left of it.
        public const float Width = 176f, Height = 84f, Bottom = 36f, GapToPose = 14f;
        public static Rect Area => new Rect(1920 - 36 - 294 - GapToPose - Width, 1080 - Bottom - Height, Width, Height);
        public const float DimOpacity = .3f, PopScale = .22f;
        public static readonly Color Idle = UiTokens.A(UiTokens.Text, .5f), Lit = UiTokens.Accent;

        public readonly VisualElement Box;
        readonly ShapeElement[] cells = new ShapeElement[2];
        readonly Label[] keys = new Label[2];
        readonly ShapeElement bars;
        StepFeedback feed; double now; int lit; StepIcon icon;
        readonly Color[] tint = { Idle, Idle };

        public StepSignalView(VisualElement frame)
        {
            var area = Area;
            Box = UiTokens.Box(area.x, area.y, area.width, area.height); Box.name = "step-signal";
            Box.style.backgroundColor = UiTokens.A(UiTokens.Panel, .82f); UiTokens.Radius(Box, 22);
            UiTokens.Border(Box, 3, UiTokens.A(UiTokens.PanelEdge, .9f));
            for (int side = 0; side < 2; side++)
            {
                int s = side;
                var cell = new ShapeElement((p, r) => DrawCell(p, r, s));
                UiTokens.Absolute(cell, 8 + side * 58, 14, 56, 56);
                cell.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
                var key = UiTokens.Label(side == 0 ? "F" : "J", 26, UiTokens.Deep, TextAnchor.MiddleCenter, false);
                UiTokens.Absolute(key, 0, 2, 56, 44); key.style.display = DisplayStyle.None;
                cell.Add(key); keys[side] = key; cells[side] = cell; Box.Add(cell);
            }
            bars = new ShapeElement(DrawBars); UiTokens.Absolute(bars, 128, 12, 42, 60); Box.Add(bars);
            Box.style.display = DisplayStyle.None;
            frame.Add(Box);
        }

        public void Render(bool show, StepFeedback steps, double time)
        {
            UiTokens.Show(Box, show && steps != null);
            if (!show || steps == null) return;
            feed = steps; now = time;
            Box.style.opacity = steps.Stale(time) ? DimOpacity : 1f;
            if (steps.Icon != icon)
            {
                icon = steps.Icon; bool key = icon == StepIcon.Keys || icon == StepIcon.StairKey;
                for (int i = 0; i < 2; i++) { UiTokens.Show(keys[i], key); keys[i].text = icon == StepIcon.StairKey ? "W" : i == 0 ? "F" : "J"; }
            }
            lit = steps.Side;
            float pop = steps.Pop(time);
            for (int side = 0; side < 2; side++)
            {
                float on = side == lit ? Mathf.Clamp01(pop * 2f) : 0f;
                tint[side] = Color.Lerp(Idle, Lit, on);
                float sc = 1f + PopScale * (side == lit ? UiTokens.EaseOut(pop) : 0f);
                cells[side].style.scale = new Scale(new Vector3(sc, sc, 1));
                cells[side].MarkDirtyRepaint();
            }
            bars.MarkDirtyRepaint();
        }

        void DrawCell(Painter2D p, Rect r, int side)
        {
            var col = tint[side];
            float dir = side == 0 ? -1 : 1, s = Mathf.Min(r.width, r.height); var c = r.center;
            switch (icon)
            {
                case StepIcon.Foot:
                {
                    // A footprint: the sole (wide at the ball, narrow at the heel), then five toes in an arc above it, the big
                    // toe highest and on the inner side.
                    float inner = -dir;
                    UiIcons.Ellipse(p, c + new Vector2(inner * s * .03f, s * .02f), s * .15f, s * .17f, col);
                    UiIcons.Ellipse(p, c + new Vector2(-inner * s * .01f, s * .24f), s * .11f, s * .13f, col);
                    UiIcons.Line(p, c + new Vector2(inner * s * .02f, s * .06f), c + new Vector2(-inner * s * .01f, s * .22f), s * .2f, col);
                    for (int t = 0; t < 5; t++)
                        UiIcons.Circle(p, c + new Vector2(inner * s * (.12f - .065f * t), -s * (.30f - .035f * t)), s * (.075f - .011f * t), col);
                    break;
                }
                case StepIcon.Knee:
                {
                    // One knee raised (the stair gauge's leg): the standing leg straight down, the other thigh forward, the
                    // shin down from the knee, a foot.
                    var hip = c + new Vector2(-dir * s * .12f, -s * .32f);
                    UiIcons.Line(p, hip, hip + new Vector2(-dir * s * .02f, s * .64f), s * .12f, new Color(col.r, col.g, col.b, col.a * .45f));
                    var knee = hip + new Vector2(dir * s * .3f, s * .06f);
                    var ankle = knee + new Vector2(dir * s * .02f, s * .32f);
                    UiIcons.Line(p, hip, knee, s * .16f, col); UiIcons.Line(p, knee, ankle, s * .14f, col);
                    UiIcons.Line(p, ankle, ankle + new Vector2(dir * s * .14f, 0), s * .12f, col);
                    UiIcons.Circle(p, knee, s * .1f, col);
                    break;
                }
                case StepIcon.Arm:
                {
                    // A running arm: a small figure (head and body, faint) with one arm bent, the elbow back and the fist forward.
                    var faint = new Color(col.r, col.g, col.b, col.a * .45f);
                    var head = c + new Vector2(-dir * s * .08f, -s * .32f);
                    UiIcons.Circle(p, head, s * .1f, faint);
                    var shoulder = head + new Vector2(0, s * .18f);
                    UiIcons.Line(p, shoulder, shoulder + new Vector2(0, s * .5f), s * .14f, faint);
                    var elbow = shoulder + new Vector2(-dir * s * .14f, s * .26f);
                    var hand = elbow + new Vector2(dir * s * .36f, -s * .1f);
                    UiIcons.Line(p, shoulder, elbow, s * .14f, col); UiIcons.Line(p, elbow, hand, s * .13f, col);
                    UiIcons.Circle(p, hand, s * .1f, col);
                    break;
                }
                default:
                {
                    // A key cap (its letter is the label on top).
                    var cap = new Rect(r.x + s * .06f, r.y + s * .04f, s * .88f, s * .86f);
                    UiIcons.RoundRect(p, cap, s * .16f, new Color(col.r * .62f, col.g * .62f, col.b * .62f, col.a));
                    UiIcons.RoundRect(p, new Rect(cap.x, cap.y, cap.width, cap.height - s * .1f), s * .16f, col);
                    break;
                }
            }
        }

        void DrawBars(Painter2D p, Rect r)
        {
            int on = feed != null ? feed.Bars(now) : 0;
            for (int i = 0; i < 3; i++)
            {
                float h = r.height * (.38f + .31f * i), w = 10f;
                var bar = new Rect(r.x + i * (w + 6f), r.yMax - h, w, h);
                UiIcons.RoundRect(p, bar, 4, i < on ? Lit : UiTokens.A(UiTokens.Deep, .85f));
            }
        }
    }
}

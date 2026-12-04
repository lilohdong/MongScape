using System.Collections.Generic;
using Mongscape.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // The result's "내 몸 지표" (owner 2026-12-04, graphics review plan B): a hexagon with three grid steps, the run's six axes
    // clockwise from the top, each axis name (32) over its score (38, accent). Filled in accent at 35 % with a 5 px accent
    // line. It unfolds once from the centre when it appears and then stays still. A run under 30 s shows the empty frame,
    // the names, "-" and "30초 넘게 달리면 보여요" in the middle; an axis with too few samples shows "-".
    public sealed class BodyRadarView : VisualElement
    {
        public const int NameSize = 32, ValueSize = 38;
        public const float Radius = 148, LabelW = 150, NameH = 44, ValueH = 50;
        // Labels beside the hexagon: the side pairs this far from the centre, the top and bottom pairs this far off their corner.
        public const float SideLabelX = 187, EndLabelGap = 10;
        public static readonly int Axes = 6;
        readonly ShapeElement shape;
        readonly Label[] names = new Label[6], values = new Label[6];
        readonly VisualElement note; readonly Label noteText;
        readonly float[] shown = new float[6];
        readonly bool[] has = new bool[6];
        Vector2 centre;
        float unfold = 1f;
        bool empty;

        public BodyRadarView(float width, float height)
        {
            pickingMode = PickingMode.Ignore;
            UiTokens.Absolute(this, 0, 0, width, height);
            centre = new Vector2(width / 2f, height / 2f - 3f);
            shape = new ShapeElement(Draw); UiTokens.Absolute(shape, 0, 0, width, height); Add(shape);
            for (int i = 0; i < Axes; i++)
            {
                var at = LabelCentre(i);
                names[i] = UiTokens.Label("", NameSize, UiTokens.TextDim, TextAnchor.MiddleCenter);
                UiTokens.Absolute(names[i], at.x - LabelW / 2, at.y - NameH, LabelW, NameH);
                values[i] = UiTokens.Label("", ValueSize, UiTokens.Accent, TextAnchor.MiddleCenter);
                UiTokens.Absolute(values[i], at.x - LabelW / 2, at.y, LabelW, ValueH);
                Add(names[i]); Add(values[i]);
            }
            // The short run's note: a dark box over the middle of the empty hexagon.
            // 220 wide: clear of the side names and dashes (their boxes end 112 from the centre).
            note = UiTokens.Box(centre.x - 110, centre.y - 62, 220, 124); note.style.backgroundColor = UiTokens.A(UiTokens.Deep, .92f); UiTokens.Radius(note, 18);
            noteText = UiTokens.Label(BodyAxisText.ShortRun, 34, UiTokens.Text, TextAnchor.MiddleCenter); UiTokens.Absolute(noteText, 0, 0, 220, 124);
            note.Add(noteText); Add(note);
        }

        // For tests and captures.
        public string NameText(BodyAxis axis) => names[(int)axis].text;
        public string ValueText(BodyAxis axis) => values[(int)axis].text;
        public bool NoteShown => note.style.display != DisplayStyle.None;
        public IEnumerable<Label> Labels { get { foreach (var l in names) yield return l; foreach (var l in values) yield return l; if (NoteShown) yield return noteText; } }
        // The corner of an axis at full value, relative to this element.
        public Vector2 Corner(int axis, float share = 1f)
        {
            float a = (-90f + 60f * axis) * Mathf.Deg2Rad;
            return centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Radius * share;
        }
        // Where an axis's name and score meet (the name above, the score below).
        public Vector2 LabelCentre(int axis)
        {
            var c = Corner(axis);
            if (axis == 0) return c + new Vector2(0, -EndLabelGap - ValueH);
            if (axis == 3) return c + new Vector2(0, EndLabelGap + NameH);
            return new Vector2(centre.x + (axis < 3 ? SideLabelX : -SideLabelX), c.y);
        }

        public void Set(BodyStats stats, PlayStyle style)
        {
            empty = stats == null || stats.TooShort;
            for (int i = 0; i < Axes; i++)
            {
                var axis = (BodyAxis)i;
                names[i].text = BodyAxisText.Name(axis, style);
                int? v = empty ? null : stats[axis];
                has[i] = v.HasValue; shown[i] = v.HasValue ? Mathf.Clamp01(v.Value / 100f) : 0f;
                values[i].text = v.HasValue ? v.Value.ToString() : BodyAxisText.Empty;
            }
            UiTokens.Show(note, empty);
            unfold = 0f; shape.MarkDirtyRepaint();
        }
        // 0 to 1: the shape grows from the centre once as the screen appears (eased by the caller), then holds.
        public void Unfold(float k)
        {
            k = Mathf.Clamp01(k);
            if (Mathf.Approximately(k, unfold)) return;
            unfold = k; shape.MarkDirtyRepaint();
        }

        void Draw(Painter2D p, Rect r)
        {
            var grid = UiTokens.A(UiTokens.PanelEdge, .75f);
            // Three grid steps and the spokes.
            p.lineJoin = LineJoin.Round; p.lineWidth = 2f; p.strokeColor = grid;
            for (int step = 1; step <= 3; step++) Hexagon(p, step / 3f, false);
            for (int i = 0; i < Axes; i++) { p.BeginPath(); p.MoveTo(centre); p.LineTo(Corner(i)); p.Stroke(); }
            if (empty) return;
            bool any = false; for (int i = 0; i < Axes; i++) any |= has[i];
            if (!any) return;
            // The run's shape: accent fill at 35 %, a 5 px accent line, a dot on each measured corner.
            p.BeginPath();
            for (int i = 0; i < Axes; i++) { var pt = Corner(i, shown[i] * unfold); if (i == 0) p.MoveTo(pt); else p.LineTo(pt); }
            p.ClosePath();
            p.fillColor = UiTokens.A(UiTokens.Accent, .35f); p.Fill();
            p.strokeColor = UiTokens.Accent; p.lineWidth = 5f; p.Stroke();
            p.fillColor = UiTokens.Accent;
            for (int i = 0; i < Axes; i++)
            {
                if (!has[i]) continue;
                p.BeginPath(); p.Arc(Corner(i, shown[i] * unfold), 8f, Angle.Degrees(0), Angle.Degrees(360)); p.Fill();
            }
        }
        void Hexagon(Painter2D p, float share, bool fill)
        {
            p.BeginPath();
            for (int i = 0; i < Axes; i++) { var pt = Corner(i, share); if (i == 0) p.MoveTo(pt); else p.LineTo(pt); }
            p.ClosePath();
            if (fill) p.Fill(); else p.Stroke();
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // The result screen's columns (plan B, owner 2026-12-04), for the layout test and the review captures: the panels apart
    // by their gap, every shown text and button inside its own panel, the hexagon's names and scores clear of each other
    // and wide enough for their text, and the guest's name row inside the ranking column. Rectangles are in the 1920x1080
    // layout. An empty list is a clean screen.
    public static class ResultLayoutCheck
    {
        public static List<string> Problems(ResultView view, bool guestRow)
        {
            var problems = new List<string>();
            var frame = view.Root.Frame;
            Rect Local(VisualElement e) => frame.WorldToLocal(e.worldBound);
            bool Shown(VisualElement e)
            {
                for (var v = e; v != null && v != frame.parent; v = v.parent)
                    if (v.resolvedStyle.display == DisplayStyle.None || v.resolvedStyle.visibility == Visibility.Hidden) return false;
                return true;
            }
            var panels = new List<KeyValuePair<string, VisualElement>> { new KeyValuePair<string, VisualElement>("ranking", view.LeftPanel), new KeyValuePair<string, VisualElement>("right", view.RightPanel) };
            if (!view.Wide) panels.Insert(1, new KeyValuePair<string, VisualElement>("body axes", view.CenterPanel));
            else if (Shown(view.CenterPanel)) problems.Add("the body axes show on a keyboard run");
            for (int i = 0; i < panels.Count; i++)
            {
                var a = Local(panels[i].Value);
                if (a.xMin < 0 || a.xMax > 1920 || a.yMin < 0 || a.yMax > 1080) problems.Add(panels[i].Key + " panel off the screen " + a);
                for (int j = i + 1; j < panels.Count; j++)
                {
                    var b = Local(panels[j].Value);
                    float gap = b.xMin - a.xMax;
                    if (gap < ResultView.ColumnGap - .5f) problems.Add(panels[i].Key + " and " + panels[j].Key + " only " + gap + " apart");
                }
                // Everything shown inside the panel stays inside it.
                foreach (var e in panels[i].Value.Query<VisualElement>().ToList())
                {
                    bool item = e is UiButton || e is Label l && !string.IsNullOrWhiteSpace(l.text) && !(e.parent is UiButton);
                    if (!item || !Shown(e)) continue;
                    var r = Local(e);
                    // Ranking rows scrolled out of the viewport are hidden; partly clipped ones count as inside.
                    if (r.width < 1) continue;
                    if (r.xMin < a.xMin - .5f || r.xMax > a.xMax + .5f) problems.Add(panels[i].Key + ": '" + Text(e) + "' past the panel's side " + r);
                }
            }
            if (!view.Wide)
            {
                var labels = new List<Label>(view.Radar.Labels);
                for (int i = 0; i < labels.Count; i++)
                {
                    var a = Local(labels[i]);
                    if (!Local(view.CenterPanel).Contains(a.min) || !Local(view.CenterPanel).Contains(a.max)) problems.Add("body axes: '" + labels[i].text + "' outside its panel " + a);
                    float need = 0; foreach (var line in labels[i].text.Split('\n')) need = Mathf.Max(need, TextFit.Width(line, Mathf.RoundToInt(labels[i].resolvedStyle.fontSize)));
                    if (need > a.width + .5f) problems.Add("body axes: '" + labels[i].text + "' needs " + need + " of " + a.width);
                    for (int j = i + 1; j < labels.Count; j++)
                    {
                        // Each name ends where its score begins: edges that touch (within a pixel of scaling) are not an overlap.
                        var b = Local(labels[j]); b = Rect.MinMaxRect(b.xMin + 1, b.yMin + 1, b.xMax - 1, b.yMax - 1);
                        // The short run's note box sits over the hexagon only, never over a name or score.
                        if (a.Overlaps(b)) problems.Add("body axes: '" + labels[i].text + "' overlaps '" + labels[j].text + "'");
                    }
                }
            }
            if (guestRow)
            {
                var g = CameraLayoutCheck.Scale(view.GuestNameRect, 1.5f); var left = Local(view.LeftPanel);
                if (g.xMin < left.xMin || g.xMax > left.xMax || g.yMin < left.yMin || g.yMax > left.yMax) problems.Add("the guest's name row " + g + " is not inside the ranking " + left);
            }
            return problems;
        }
        private static string Text(VisualElement e) => e is UiButton b ? b.Text.text : e is Label l ? l.text : e.name;
    }
}

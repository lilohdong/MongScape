using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Mongscape.Presentation
{
    // Whether anything on the shown screen sits under the webcam corner (HUDPresenter.CameraKeepOut), for the layout test
    // and the review captures: every visible UI Toolkit button and text, and the IMGUI elements UiLayoutProbe recorded, in
    // screen pixels for a window size (both UI systems follow the same letterboxed 16:9 view).
    public static class CameraLayoutCheck
    {
        public static readonly Vector2Int[] Sizes =
        {
            new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(2560, 1440),
            new Vector2Int(1920, 1200), new Vector2Int(1366, 768), new Vector2Int(2560, 1080),
        };
        // A rectangle in the 1920x1080 layout and what it is.
        public struct Box { public Rect Rect; public string What; }

        public static IEnumerable<Box> ToolkitBoxes()
        {
            foreach (var doc in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                var top = doc.rootVisualElement;
                if (top == null || top.resolvedStyle.display == DisplayStyle.None || top.childCount == 0) continue;
                var frame = top[0];
                foreach (var e in frame.Query<VisualElement>().ToList())
                {
                    bool button = e is UiButton || e is IconButton, text = e is Label l && !string.IsNullOrWhiteSpace(l.text) && !(e.parent is UiButton);
                    if (!button && !text || !Shown(e, frame)) continue;
                    // Only the visible part: clipped by every ancestor that hides its overflow (scrolled table rows).
                    var world = e.worldBound;
                    for (var v = e.parent; v != null; v = v.parent)
                        if (v.style.overflow.value == Overflow.Hidden) world = Rect.MinMaxRect(Mathf.Max(world.xMin, v.worldBound.xMin), Mathf.Max(world.yMin, v.worldBound.yMin), Mathf.Min(world.xMax, v.worldBound.xMax), Mathf.Min(world.yMax, v.worldBound.yMax));
                    if (world.width < 1 || world.height < 1 || float.IsNaN(world.x)) continue;
                    var r = frame.WorldToLocal(world);
                    yield return new Box { Rect = r, What = (button ? "button " : "text ") + Describe(e) + " (" + doc.gameObject.name + ")" };
                }
            }
        }
        private static bool Shown(VisualElement e, VisualElement frame)
        {
            for (var v = e; v != null && v != frame.parent; v = v.parent)
                if (v.resolvedStyle.display == DisplayStyle.None || v.resolvedStyle.visibility == Visibility.Hidden || v.resolvedStyle.opacity < .05f) return false;
            return true;
        }
        private static string Describe(VisualElement e) => e is UiButton b ? b.Text.text : e is Label l ? l.text : e.name;
        public static Rect Scale(Rect r, float s) => new Rect(r.x * s, r.y * s, r.width * s, r.height * s);
        // The keep-out around the corner in the 1920x1080 layout.
        public static Rect KeepOut => Scale(HUDPresenter.CameraKeepOut, 1.5f);
        // Layout rect to screen pixels in a window of this size (the letterboxed 16:9 view both UI systems follow).
        public static Rect OnScreen(Rect layout, Vector2Int size)
        {
            var view = ViewportLayout.Fit(size.x, size.y, new Rect(0, 0, size.x, size.y));
            float s = view.width / 1920f;
            return new Rect(view.x + layout.x * s, view.y + layout.y * s, layout.width * s, layout.height * s);
        }
        // Names of the boxes under the corner at this size (whole-screen backgrounds are not content).
        public static List<string> Overlaps(IEnumerable<Box> boxes, Vector2Int size)
        {
            var hits = new List<string>(); var cam = OnScreen(KeepOut, size);
            foreach (var b in boxes)
            {
                if (b.Rect.width * b.Rect.height >= .8f * 1920 * 1080) continue;
                var r = OnScreen(b.Rect, size);
                if (r.Overlaps(cam)) hits.Add(b.What + " " + b.Rect);
            }
            return hits;
        }

        // The IMGUI elements recorded by UiLayoutProbe, in the 1920x1080 layout.
        public static IEnumerable<Box> RecordedBoxes()
        {
            foreach (var item in UiLayoutProbe.Items) yield return new Box { Rect = Scale(item.Rect, 1.5f), What = "IMGUI " + item.What };
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Mongscape.Presentation
{
    // Records what the IMGUI screens draw (buttons, text, panels, input boxes) while Recording is on, in the 1280x720 menu
    // layout, so a test or a review tool can check that nothing sits under the webcam corner (HUDPresenter.CameraKeepOut).
    // Only the Repaint pass records. Off in normal play: one bool check per drawn element.
    public static class UiLayoutProbe
    {
        public struct Item { public Rect Rect; public string What; }
        public static bool Recording;
        // Set while the webcam corner itself draws (it is the thing being checked against).
        public static bool Paused;
        public static readonly List<Item> Items = new List<Item>();
        public static void Clear() => Items.Clear();
        public static void Add(Rect r, string what)
        {
            if (!Recording || Paused || Event.current == null || Event.current.type != EventType.Repaint || r.width <= 0 || r.height <= 0) return;
            // Through the current GUI matrix to the screen, then back into the 1280x720 layout.
            var toLayout = ViewportLayout.GuiMatrix.inverse * GUI.matrix;
            Vector3 a = toLayout.MultiplyPoint3x4(new Vector3(r.xMin, r.yMin)), b = toLayout.MultiplyPoint3x4(new Vector3(r.xMax, r.yMax));
            Items.Add(new Item { Rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)), What = what });
        }
    }
}

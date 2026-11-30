using System;
using UnityEngine;

namespace Mongscape.Presentation
{
    // F8 in development builds: a small box with the pose judgement values (knee angle, body size against the baseline,
    // rise speed, crouch and jump lines, whether the baseline is following, distance state), for trying the camera rules
    // in front of a real webcam. The bootstrap adds it only to Editor and development builds, so release builds never show it.
    public sealed class PoseDebugOverlay : MonoBehaviour
    {
        public bool Visible;
        public Func<string> Text;
        private GUIStyle style;
        private Texture2D background;
        private readonly GUIContent content = new GUIContent();
        private float refreshAt;

        private void OnGUI()
        {
            if (!Visible || Text == null || Event.current.type != EventType.Repaint) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = false, normal = { textColor = new Color(.6f, .95f, 1f) } };
                style.font = UiFont.Main;
                background = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave }; background.SetPixel(0, 0, new Color(0, 0, 0, .7f)); background.Apply();
            }
            // Ten refreshes a second keep the numbers readable.
            if (Time.unscaledTime >= refreshAt) { content.text = Text() ?? ""; refreshAt = Time.unscaledTime + .1f; }
            if (string.IsNullOrEmpty(content.text)) return;
            var size = style.CalcSize(content); size.y = style.CalcHeight(content, Mathf.Max(size.x, 10));
            var rect = new Rect(12, Screen.height * .3f, size.x + 14, size.y + 10);
            GUI.depth = -100;
            GUI.DrawTexture(rect, background);
            GUI.Label(new Rect(rect.x + 7, rect.y + 5, size.x, size.y), content, style);
        }
        private void OnDestroy() { if (background != null) Destroy(background); }
    }
}

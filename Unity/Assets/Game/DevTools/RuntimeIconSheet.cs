#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using Mongscape.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.DevTools
{
    // --mongscape-icon-sheet <png>: the three chase bar chasers (police, warden, lion) at their bar size (80 px, on a copy
    // of the chase bar) and at 64 and 32 px, over a dark game-like backdrop, captured at 1920x1080. Checks that each face
    // reads at small sizes (owner 2026-12-01).
    public sealed class RuntimeIconSheet : MonoBehaviour
    {
        private string output;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var a = Environment.GetCommandLineArgs(); int at = Array.IndexOf(a, "--mongscape-icon-sheet");
            if (at < 0) return;
            var sheet = new GameObject("Icon sheet").AddComponent<RuntimeIconSheet>();
            sheet.output = Path.GetFullPath(at + 1 < a.Length ? a[at + 1] : "icon-sheet.png");
        }
        private IEnumerator Start()
        {
            AudioListener.volume = 0f;
            Screen.SetResolution(1920, 1080, false);
            yield return new WaitForSecondsRealtime(2.5f);
            // The title screen is drawn over UI Toolkit (IMGUI): switch it off for the sheet.
            var hud = FindFirstObjectByType<HUDPresenter>(); if (hud != null) hud.enabled = false;
            var ui = new UiRoot(gameObject, "IconSheet", 30000);
            var back = new VisualElement(); UiTokens.Fill(back); back.style.backgroundColor = UiTokens.Hex(0x101A26); ui.Frame.Add(back);
            var rows = new (string name, Action<Painter2D, Rect> icon)[] { ("경찰", UiIcons.PoliceFace), ("간수", UiIcons.WardenFace), ("사자", MapIcons.Lion) };
            for (int i = 0; i < rows.Length; i++)
            {
                float y = 140 + i * 280;
                var label = UiTokens.Label(rows[i].name, 52, UiTokens.Text); UiTokens.Absolute(label, 80, y + 10, 200, 80); back.Add(label);
                // The chase bar as in the run HUD: dark track, cool fill, the chaser at 80 px on its left end.
                var track = UiTokens.Box(320, y + 22, 640, 36); track.style.backgroundColor = UiTokens.A(UiTokens.Deep, .85f); UiTokens.Radius(track, 18);
                var fill = UiTokens.Box(60, 3, 560, 30); fill.style.backgroundColor = UiTokens.Cool; UiTokens.Radius(fill, 15); track.Add(fill);
                back.Add(track);
                back.Add(UiIcons.Make(300, y, 80, rows[i].icon));
                back.Add(UiIcons.Make(1100, y + 8, 64, rows[i].icon));
                back.Add(UiIcons.Make(1300, y + 24, 32, rows[i].icon));
            }
            foreach (var (text, x) in new[] { ("추격 바 80 px", 300f), ("64 px", 1080f), ("32 px", 1260f) })
            { var head = UiTokens.Label(text, 36, UiTokens.TextDim); UiTokens.Absolute(head, x, 50, 400, 60); back.Add(head); }
            yield return new WaitForSecondsRealtime(1f);
            yield return new WaitForEndOfFrame();
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            ScreenCapture.CaptureScreenshot(output);
            yield return new WaitForSecondsRealtime(1f);
            Debug.Log("ICON_SHEET_PASS " + output);
            UnityEngine.Application.Quit(0);
        }
    }
}
#endif

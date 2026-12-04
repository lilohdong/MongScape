using System;
using Mongscape.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // The pause screen in UI Toolkit (plan 6-7a, style guide mockup 06): a pause sign, three big buttons
    // (계속 primary, 보정 다시, 메인) and a band that is not a button: X arms or Esc = pause, drawn as shapes.
    // In the tutorial the same screen has two buttons (owner 2026-12-04): 이어 하기 and 튜토리얼 그만하기 (to the menu).
    // The hand cursor is drawn by the HUD's IMGUI pass, over this panel.
    public sealed class PauseView
    {
        public readonly UiRoot Root;
        public readonly GestureButtons Gestures;
        public Action Resume, Recalibrate, Main, QuitTutorial;
        UiButton resume, again, main, tutorialResume, tutorialQuit;
        readonly VisualElement menu, count, lost;
        readonly Label countNumber;
        int shownCount = -1; float countAt;
        public bool ShowsButtons => menu.style.display != DisplayStyle.None;
        public PauseView(GameObject host)
        {
            Root = new UiRoot(host, "Pause", 7);
            VisualElement frame = Root.Frame;
            Gestures = new GestureButtons(frame);
            var dim = new VisualElement { pickingMode = PickingMode.Ignore }; UiTokens.Fill(dim); dim.style.backgroundColor = UiTokens.Dim(UiTokens.Deep, .7f);
            menu = new VisualElement(); UiTokens.Fill(menu); menu.Add(dim); frame.Add(menu);
            frame = menu;
            frame.Add(UiIcons.Make(960 - 70, 140, 140, UiIcons.PauseBars(UiTokens.Accent)));
            resume = Gestures.Add(new UiButton("계속", true, () => Resume?.Invoke(), 64, Play_Icon));
            again = Gestures.Add(new UiButton("보정 다시", false, () => Recalibrate?.Invoke(), 64, Camera_Icon));
            main = Gestures.Add(new UiButton("메인", false, () => Main?.Invoke(), 64, Home_Icon));
            tutorialResume = Gestures.Add(new UiButton("이어 하기", true, () => Resume?.Invoke(), 56, Play_Icon));
            tutorialQuit = Gestures.Add(new UiButton("튜토리얼 그만하기", false, () => QuitTutorial?.Invoke(), 56, Home_Icon));
            Place(true);
            frame.Add(resume); frame.Add(again); frame.Add(main); frame.Add(tutorialResume); frame.Add(tutorialQuit);
            // Not a button: no border, deep 50%.
            var band = UiTokens.Box(600, 790, 720, 180); band.style.backgroundColor = UiTokens.Dim(UiTokens.Deep, .7f); UiTokens.Radius(band, 36);
            band.Add(UiIcons.Make(50, 10, 160, (p, r) =>
            {
                UiIcons.Person(() => UiTokens.TextDim)(p, r);
                UiIcons.Line(p, new Vector2(r.x + r.width * .12f, r.y + r.height * .2f), new Vector2(r.xMax - r.width * .12f, r.y + r.height * .55f), r.width * .07f, UiTokens.Accent);
                UiIcons.Line(p, new Vector2(r.xMax - r.width * .12f, r.y + r.height * .2f), new Vector2(r.x + r.width * .12f, r.y + r.height * .55f), r.width * .07f, UiTokens.Accent);
            }));
            var esc = UiTokens.Label("Esc", 64, UiTokens.TextDim, TextAnchor.MiddleCenter); UiTokens.Absolute(esc, 250, 45, 140, 90);
            UiTokens.Border(esc, 4, UiTokens.TextDim); UiTokens.Radius(esc, 12); band.Add(esc);
            band.Add(UiIcons.Make(430, 50, 80, (p, r) =>
            {
                UiIcons.RoundRect(p, new Rect(r.x, r.y + r.height * .22f, r.width, r.height * .18f), r.height * .09f, UiTokens.TextDim);
                UiIcons.RoundRect(p, new Rect(r.x, r.y + r.height * .6f, r.width, r.height * .18f), r.height * .09f, UiTokens.TextDim);
            }));
            band.Add(UiIcons.Make(560, 40, 100, UiIcons.PauseBars(UiTokens.Accent)));
            frame.Add(band);
            // Count-in after resuming (3, 2, 1 or the zoo's beats): the number only, over a light cover.
            count = new VisualElement(); UiTokens.Fill(count); count.style.backgroundColor = UiTokens.Dim(UiTokens.Deep, .35f);
            countNumber = UiTokens.Label("", 260, UiTokens.Accent, TextAnchor.MiddleCenter); UiTokens.Absolute(countNumber, 660, 340, 600, 320);
            countNumber.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
            count.Add(countNumber); Root.Frame.Add(count);
            // Out of view: the person to stand like, in the dashed place, no text (style guide 6-4).
            lost = new VisualElement(); UiTokens.Fill(lost); lost.style.backgroundColor = UiTokens.Dim(UiTokens.Deep, .62f);
            var place = new ShapeElement((p, r) => UiIcons.DashedEllipse(p, new Vector2(960, 560), 250, 330, 10, UiTokens.Accent)); UiTokens.Fill(place); lost.Add(place);
            var person = new ShapeElement((p, r) => UiIcons.Person(() => UiTokens.Text)(p, new Rect(960 - 200, 560 - 280, 400, 560))); UiTokens.Fill(person); person.style.opacity = .92f; lost.Add(person);
            Root.Frame.Add(lost);
            Root.Visible = false;
        }
        // Which of the three pause faces shows: the count-in, the silhouette, or the buttons.
        public void SetFlow(PauseFlow flow, float now)
        {
            bool counting = flow != null && flow.Counting, silhouette = !counting && flow != null && flow.ShowSilhouette;
            UiTokens.Show(count, counting); UiTokens.Show(lost, silhouette); UiTokens.Show(menu, !counting && !silhouette);
            if (!counting) { shownCount = -1; return; }
            if (flow.CountdownNumber != shownCount) { shownCount = flow.CountdownNumber; countAt = now; countNumber.text = shownCount.ToString(); }
            float pop = UiTokens.Pop((now - countAt) / .2f, .1f);
            countNumber.style.scale = new Scale(new Vector3(pop, pop, 1));
        }
        bool withCalibrate, tutorial, placed;
        // The tutorial's two buttons (1920x1080): 120 high, 72 apart, side by side in the middle.
        public const float TutorialButtonHeight = 120, TutorialButtonGap = 72, TutorialResumeWidth = 440, TutorialQuitWidth = 660, TutorialButtonY = 510;
        public UiButton TutorialResumeButton => tutorialResume;
        public UiButton TutorialQuitButton => tutorialQuit;
        public bool TutorialButtons => tutorial;
        // 보정 다시 only for camera runs; a keyboard run gets two buttons; the tutorial gets its own two.
        public void Place(bool calibrate, bool inTutorial = false)
        {
            if (placed && calibrate == withCalibrate && inTutorial == tutorial) return;
            placed = true; withCalibrate = calibrate; tutorial = inTutorial;
            UiTokens.Show(resume, !inTutorial); UiTokens.Show(main, !inTutorial);
            UiTokens.Show(tutorialResume, inTutorial); UiTokens.Show(tutorialQuit, inTutorial);
            float left = 960 - (TutorialResumeWidth + TutorialButtonGap + TutorialQuitWidth) * .5f;
            UiTokens.Absolute(tutorialResume, left, TutorialButtonY, TutorialResumeWidth, TutorialButtonHeight);
            UiTokens.Absolute(tutorialQuit, left + TutorialResumeWidth + TutorialButtonGap, TutorialButtonY, TutorialQuitWidth, TutorialButtonHeight);
            UiTokens.Show(again, calibrate && !inTutorial);
            if (calibrate) { UiTokens.Absolute(resume, 150, 470, 480, 200); UiTokens.Absolute(again, 720, 470, 480, 200); UiTokens.Absolute(main, 1290, 470, 480, 200); }
            else { UiTokens.Absolute(resume, 960 - 45 - 520, 470, 520, 200); UiTokens.Absolute(main, 960 + 45, 470, 520, 200); }
        }
        public static void Play_Icon(Painter2D p, Rect r) => UiIcons.Polygon(p, UiTokens.Panel, new Vector2(r.x + r.width * .25f, r.y + r.height * .18f), new Vector2(r.xMax - r.width * .15f, r.center.y), new Vector2(r.x + r.width * .25f, r.yMax - r.height * .18f));
        public static void Camera_Icon(Painter2D p, Rect r)
        {
            UiIcons.RoundRect(p, new Rect(r.x + r.width * .06f, r.y + r.height * .28f, r.width * .6f, r.height * .44f), r.width * .06f, UiTokens.Text);
            UiIcons.Polygon(p, UiTokens.Text, new Vector2(r.x + r.width * .68f, r.center.y), new Vector2(r.xMax - r.width * .04f, r.y + r.height * .28f), new Vector2(r.xMax - r.width * .04f, r.y + r.height * .72f));
        }
        public static void Home_Icon(Painter2D p, Rect r)
        {
            UiIcons.Polygon(p, UiTokens.Text, new Vector2(r.center.x, r.y + r.height * .1f), new Vector2(r.xMax - r.width * .06f, r.y + r.height * .5f), new Vector2(r.x + r.width * .06f, r.y + r.height * .5f));
            UiIcons.RoundRect(p, new Rect(r.x + r.width * .66f, r.y + r.height * .14f, r.width * .1f, r.height * .22f), 0, UiTokens.Text);
            UiIcons.RoundRect(p, new Rect(r.x + r.width * .18f, r.y + r.height * .48f, r.width * .64f, r.height * .42f), 0, UiTokens.Text);
            UiIcons.RoundRect(p, new Rect(r.x + r.width * .42f, r.y + r.height * .62f, r.width * .16f, r.height * .28f), 0, UiTokens.Panel);
        }
    }
}

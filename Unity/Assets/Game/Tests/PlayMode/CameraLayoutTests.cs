using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Infrastructure;
using Mongscape.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Mongscape.Tests
{
    // The webcam corner (owner 2026-11-30): one place and size on every screen that shows it, and no button, text or panel
    // under it. Each screen is opened as after a camera run; every visible UI Toolkit button and label and every IMGUI
    // element (UiLayoutProbe) is checked against HUDPresenter.CameraKeepOut, in screen pixels at each window size.
    public sealed class CameraLayoutTests
    {
        public static Vector2Int[] Sizes => CameraLayoutCheck.Sizes;
        private GameBootstrap game;
        private HUDPresenter hud;
        private FakeAccountGateway fake;
        private string root;
        private readonly List<string> report = new List<string>();
        // The judging choice (보통 | 쉬움) is a saved setting: the test puts the saved settings back afterwards.
        private const string SettingsKey = "Muhanok.UserSettings";
        private string savedSettings;
        [SetUp] public void TempFolder() { root = Path.Combine(Path.GetTempPath(), "mongscape-camlayout-" + Guid.NewGuid().ToString("N")); savedSettings = PlayerPrefs.GetString(SettingsKey, null); }
        [TearDown] public void RemoveFolder()
        {
            UiLayoutProbe.Recording = false; if (Directory.Exists(root)) Directory.Delete(root, true);
            if (savedSettings == null) PlayerPrefs.DeleteKey(SettingsKey); else PlayerPrefs.SetString(SettingsKey, savedSettings);
            PlayerPrefs.Save();
        }

        private IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync("GameScene"); yield return null;
            game = Object.FindFirstObjectByType<GameBootstrap>(); hud = game.GetComponent<HUDPresenter>(); fake = new FakeAccountGateway();
            game.UseAccountServices(fake, new PlayerProgressStore(root), done => done(new[] { "face-1", "face-2", "face-3" }));
            // As after a camera run: the full body style.
            ((IHudData)game).PreviewStyle(PlayStyle.FullBody); ((IHudData)game).Player.Style = PlayStyle.FullBody;
        }

        // Every visible button and text of the shown UI Toolkit screens, and what IMGUI drew, in the 1920x1080 layout.
        private IEnumerator Collect(List<CameraLayoutCheck.Box> boxes, bool imgui)
        {
            yield return null;
            UiLayoutProbe.Clear(); UiLayoutProbe.Recording = true;
            yield return null; yield return null; yield return null;
            UiLayoutProbe.Recording = false;
            boxes.Clear();
            foreach (var item in UiLayoutProbe.Items) boxes.Add(new CameraLayoutCheck.Box { Rect = CameraLayoutCheck.Scale(item.Rect, 1.5f), What = "IMGUI " + item.What });
            // Batch test runs send no OnGUI events, so the IMGUI screens are only drawn (and checked) in the editor; the
            // development build's review (--mongscape-fix3-shots menus) checks them at every window size either way.
            if (imgui && !UnityEngine.Application.isBatchMode) Assert.IsNotEmpty(UiLayoutProbe.Items, "the IMGUI screen was drawn");
            boxes.AddRange(CameraLayoutCheck.ToolkitBoxes());
        }
        private IEnumerator Check(string screen, bool imgui = false)
        {
            var boxes = new List<CameraLayoutCheck.Box>();
            yield return Collect(boxes, imgui);
            shown = boxes;
            var state = game.Session.Flow.State;
            if (screen.StartsWith("result")) Assert.IsTrue(boxes.Exists(b => b.What.StartsWith("button 다시 하기")), screen + ": 다시 하기 is on screen and checked");
            Assert.AreEqual(HUDPresenter.CameraCorner, hud.CameraSlot(state), screen + ": the one webcam corner");
            var line = new StringBuilder(screen + ": " + boxes.Count + " boxes" + (imgui && UiLayoutProbe.Items.Count == 0 ? " (IMGUI not drawn in batch)" : ""));
            foreach (var size in Sizes)
            {
                var hits = CameraLayoutCheck.Overlaps(boxes, size);
                line.Append(", " + size.x + "x" + size.y + " " + hits.Count);
                Assert.IsEmpty(hits, screen + " at " + size.x + "x" + size.y + " has these under the webcam corner");
            }
            report.Add(line.ToString());
        }

        private List<CameraLayoutCheck.Box> shown = new List<CameraLayoutCheck.Box>();
        // The judging buttons and marks (보통 | 쉬움, owner 2026-12-04): on the screen and over no other button or text.
        private void Apart(string screen, params string[] names)
        {
            foreach (var name in names)
            {
                var mine = shown.FindAll(b => b.What.StartsWith(name + " ("));
                Assert.IsNotEmpty(mine, screen + ": " + name + " is shown; shown: " + string.Join(" | ", shown.ConvertAll(x => x.What)));
                foreach (var box in mine)
                    foreach (var other in shown)
                    {
                        if (other.What == box.What && other.Rect == box.Rect || other.Rect.width * other.Rect.height >= .8f * 1920 * 1080) continue;
                        // A text inside the box (the button's own words) is part of it.
                        if (box.Rect.Contains(other.Rect.min) && box.Rect.Contains(other.Rect.max)) continue;
                        Assert.IsFalse(box.Rect.Overlaps(other.Rect), screen + ": " + box.What + " " + box.Rect + " overlaps " + other.What + " " + other.Rect);
                    }
            }
        }

        [UnityTest] public IEnumerator NothingSitsUnderTheWebcamCornerOnAnyScreen()
        {
            yield return Open();
            hud.ShowPage(MenuPage.None); yield return Check("title", true);
            game.OpenLogin(); yield return Check("login", true);
            hud.ShowPage(MenuPage.SignUp); yield return Check("sign-up", true);
            game.OpenMainMenu(); yield return Check("main");
            hud.ShowPage(MenuPage.Setup); yield return Check("play mode");
            Apart("play mode", "button 보통", "button 쉬움");
            ((IHudData)game).Judging = Judging.Easy; yield return Check("play mode (easy)");
            Apart("play mode (easy)", "button 보통", "button 쉬움");
            hud.ShowPage(MenuPage.Ranking); yield return Check("ranking");
            Apart("ranking", "button 보통", "button 쉬움");
            hud.ShowPage(MenuPage.Help); yield return Check("help");
            hud.ShowPage(MenuPage.Credits); yield return Check("credits", true);
            hud.ShowTutorialChoice(); yield return Check("tutorial chapters", true);
            game.Account.SignInMember(fake.Profile, "fake-token");
            ((IHudData)game).Player.Style = PlayStyle.FullBody;
            hud.ShowPage(MenuPage.Profile); yield return Check("profile", true);
            hud.ShowPage(MenuPage.Week); yield return Check("week");
            game.OpenMainMenu(); yield return Check("main (member)");
            // Traits and settings hide the menu (and its webcam corner) while they are open.
            game.OpenTraits(); yield return null; Assert.IsTrue(hud.Hidden, "traits cover the menu"); game.CloseTraits(); yield return null;
            game.OpenSettings(); yield return null; Assert.IsTrue(hud.Hidden, "settings cover the menu");
            Object.FindFirstObjectByType<SettingsWindow>().Close(false); yield return null;

            // A camera run that ends: pause, then the result with 보정, its calorie panel and 더보기.
            game.StartIntro(); for (int i = 0; i < 82; i++) game.Intro.Tick(.1f);
            Assert.AreEqual(GameFlowState.Running, game.Session.Flow.State);
            game.TogglePause(); yield return null; Assert.IsTrue(game.Session.Paused); yield return Check("pause");
            game.TogglePause(); yield return null;
            // StartIntro skips the start paths (StartPlayerRun and BeginRun take the chosen judging): set it on the run here.
            game.Session.Judging = Judging.Easy;
            ((IHudData)game).Player.Style = PlayStyle.FullBody;
            game.Session.Flow.Transition(GameFlowState.Caught); game.Session.Flow.Transition(GameFlowState.Result);
            yield return null; hud.OpenResult(); yield return null;
            Assert.IsTrue(hud.CalibrationAvailable, "a camera run's result has 보정");
            // The result comes in with an animation: wait until its buttons are there.
            yield return new WaitForSecondsRealtime(4f);
            yield return Check("result (camera run)");
            Apart("result (camera run)", "text 쉬움");
            hud.Result.ShowInfo(true); yield return Check("result calorie panel"); hud.Result.ShowInfo(false);
            Assert.IsEmpty(ResultLayoutCheck.Problems(hud.Result, false), "result (camera run): the three columns");
            hud.Result.ShowMore(true); yield return Check("result more");
            hud.Result.ShowExplain(true); Assert.IsTrue(hud.Result.ExplainOpen); yield return Check("result more: body axes explained"); hud.Result.ShowMore(false);
            Debug.Log("CAMERA_LAYOUT\n" + string.Join("\n", report));
        }

        // The result's columns (plan B, owner 2026-12-04) after a run in each play style: the ranking, the body axes and this
        // run apart by their gap with nothing past a panel's side, the hexagon's labels clear of each other, the keyboard's
        // wide ranking without the axes, and a guest's name row inside the ranking column.
        [UnityTest] public IEnumerator TheResultColumnsStayApartInEveryPlayStyle()
        {
            yield return Open();
            game.Store.Record(new RankingEntry { Name = "아주아주긴닉네임열두글자", Score = 12345, Distance = 900, ScoreVersion = RunScore.Version, Mode = 0, Style = "전신", Ticks = DateTime.Now.Ticks }, 5);
            foreach (var style in new[] { PlayStyle.FullBody, PlayStyle.UpperBody, PlayStyle.Keyboard })
            {
                ((IHudData)game).PreviewStyle(style); ((IHudData)game).Player.Style = style;
                game.StartIntro(); for (int i = 0; i < 82; i++) game.Intro.Tick(.1f);
                Assert.AreEqual(GameFlowState.Running, game.Session.Flow.State);
                ((IHudData)game).Player.Style = style;
                game.Session.Flow.Transition(GameFlowState.Caught); game.Session.Flow.Transition(GameFlowState.Result);
                yield return null; hud.OpenResult(); yield return null;
                // Batch runs send no OnGUI events, so the HUD's "opened once" flag never clears between runs: show it again.
                hud.Result.Show(game, hud.Ranking, game.Session, hud.CalibrationAvailable, Time.unscaledTime);
                yield return new WaitForSecondsRealtime(3f);
                var result = hud.Result;
                Assert.AreEqual(style == PlayStyle.Keyboard, result.Wide, style + ": the keyboard's ranking is wide");
                if (style != PlayStyle.Keyboard)
                {
                    // A run this short shows the empty hexagon with its names and dashes.
                    Assert.IsTrue(result.Radar.NoteShown, style + ": the short run's note");
                    Assert.AreEqual(BodyAxisText.Empty, result.Radar.ValueText(BodyAxis.Quickness));
                    // The style the result used (a guest without a webcam may be held to another camera style).
                    var shown = ((IHudData)game).Player.Style;
                    Assert.AreEqual(shown == PlayStyle.UpperBody ? BodyAxisText.Arms : BodyAxisText.Legs, result.Radar.NameText(BodyAxis.Strength));
                }
                bool guest = hud.AsksGuestName;
                var problems = ResultLayoutCheck.Problems(result, guest);
                Assert.IsEmpty(problems, style + ": " + string.Join("; ", problems));
                yield return Check("result (" + style + ")");
                if (guest) hud.SaveGuestName("검사");
                game.ExitToMenu(); yield return null; yield return null;
            }
            Debug.Log("RESULT_COLUMNS\n" + string.Join("\n", report));
        }

        // The action cue at the bottom of the run (owner 2026-12-01), in each play style with its widest words: on screen, never
        // under the webcam corner, and clear of the pose window, the zoo mirror and the rest of the run HUD at every size.
        [UnityTest] public IEnumerator TheActionCueKeepsClearOfTheWebcamCornerAndTheRunHud()
        {
            yield return Open();
            // A keyboard run (no webcam in the tests); the cue shows each style's words through PreviewStyle.
            ((IHudData)game).PreviewStyle(PlayStyle.Keyboard); ((IHudData)game).Player.Style = PlayStyle.Keyboard;
            game.StartIntro(); for (int i = 0; i < 82; i++) game.Intro.Tick(.1f);
            Assert.AreEqual(GameFlowState.Running, game.Session.Flow.State);
            // After the 3, 2, 1 (the cue never covers the countdown).
            yield return new WaitForSecondsRealtime(2.6f);
            Assert.IsFalse(game.Session.Paused, "the keyboard run goes on");
            // 쉬움 in the score box (owner 2026-12-04): set on the run, as StartIntro skips the start paths.
            game.Session.Judging = Judging.Easy;
            {
                var boxes = new List<CameraLayoutCheck.Box>();
                yield return Collect(boxes, false); shown = boxes;
                Apart("run (easy)", "text 쉬움");
                foreach (var size in Sizes) Assert.IsEmpty(CameraLayoutCheck.Overlaps(shown.FindAll(x => x.What.StartsWith("text 쉬움 (")), size), "run (easy) at " + size);
                game.Session.Judging = Judging.Normal;
            }
            try
            {
                foreach (var style in new[] { PlayStyle.FullBody, PlayStyle.UpperBody, PlayStyle.Keyboard })
                    foreach (var action in new[] { CueAction.LeanRight, CueAction.Side, CueAction.Jump })
                    {
                        ActionCueDirector.PreviewStyle = style; ActionCueDirector.Preview = action;
                        var boxes = new List<CameraLayoutCheck.Box>();
                        yield return Collect(boxes, false);
                        string word = ActionCueText.Word(action, style), name = style + " " + word;
                        Assert.IsTrue(boxes.Exists(b => b.What.StartsWith("text " + word)), name + " is on screen (run HUD " + hud.RunView.Root.Visible + ", cue " + hud.RunView.Cue.Row.resolvedStyle.display + " " + hud.RunView.Cue.Row.resolvedStyle.opacity + ", state " + game.Session.Flow.State + ", paused " + game.Session.Paused + ", hidden " + hud.Hidden + ", calibration " + ((IHudData)game).RunCalibration + "; " + string.Join(" | ", boxes.ConvertAll(b => b.What)) + ")");
                        var cue = hud.RunView.Root.Frame.WorldToLocal(hud.RunView.Cue.Box.worldBound);
                        var area = ActionCueView.Area;
                        Assert.IsTrue(cue.xMin >= area.xMin - 1 && cue.xMax <= area.xMax + 1 && cue.yMin >= area.yMin - 1 && cue.yMax <= area.yMax + 1, name + " stays in its area: " + cue);
                        foreach (var other in ActionCueView.Neighbours) Assert.IsFalse(cue.Overlaps(other.Rect), name + " clears the " + other.What);
                        foreach (var size in Sizes) Assert.IsEmpty(CameraLayoutCheck.Overlaps(new[] { new CameraLayoutCheck.Box { Rect = cue, What = "action cue" } }, size), name + " at " + size);
                        report.Add(name + ": " + cue);
                    }
            }
            finally { ActionCueDirector.Preview = null; ActionCueDirector.PreviewStyle = null; }
            Debug.Log("ACTION_CUE_LAYOUT\n" + string.Join("\n", report));
        }

        // The step signal left of the pose window (exhibition 2026-12-03), in a run with steps: on screen where it belongs, never
        // under the webcam corner, and clear of the pose window, the distance badge, the action cue and the rest of the run HUD.
        [UnityTest] public IEnumerator TheStepSignalKeepsClearOfTheWebcamCornerAndTheRunHud()
        {
            yield return Open();
            ((IHudData)game).PreviewStyle(PlayStyle.Keyboard); ((IHudData)game).Player.Style = PlayStyle.Keyboard;
            game.StartIntro(); for (int i = 0; i < 82; i++) game.Intro.Tick(.1f);
            Assert.AreEqual(GameFlowState.Running, game.Session.Flow.State);
            yield return new WaitForSecondsRealtime(2.6f);
            var steps = new StepFeedback(); double now = Time.realtimeSinceStartupAsDouble;
            steps.Observe(now - .5, StepIcon.Keys, 0); steps.Observe(now - .3, StepIcon.Keys, 1, 0); steps.Observe(now, StepIcon.Keys, 2, 1);
            RunHudView.PreviewSteps = steps;
            try
            {
                // On foot (the run starts on chunk 0, before the cart).
                game.Session.Runner.SetStartZ(4f);
                var boxes = new List<CameraLayoutCheck.Box>();
                yield return Collect(boxes, false);
                var box = hud.RunView.Steps.Box;
                Assert.AreEqual(DisplayStyle.Flex, box.resolvedStyle.display, "the step signal shows in a running keyboard run");
                var rect = hud.RunView.Root.Frame.WorldToLocal(box.worldBound);
                var area = StepSignalView.Area;
                Assert.AreEqual(area.x, rect.x, 1.5f); Assert.AreEqual(area.y, rect.y, 1.5f); Assert.AreEqual(area.width, rect.width, 1.5f); Assert.AreEqual(area.height, rect.height, 1.5f);
                foreach (var other in ActionCueView.Neighbours)
                    if (other.What != "step signal") Assert.IsFalse(rect.Overlaps(other.Rect), "the step signal clears the " + other.What);
                Assert.IsFalse(rect.Overlaps(ActionCueView.Area), "the step signal clears the action cue");
                foreach (var size in Sizes) Assert.IsEmpty(CameraLayoutCheck.Overlaps(new[] { new CameraLayoutCheck.Box { Rect = rect, What = "step signal" } }, size), "step signal at " + size);
                Debug.Log("STEP_SIGNAL_LAYOUT " + rect);
            }
            finally { RunHudView.PreviewSteps = null; }
        }

        [Test] public void TheCornerFitsTheViewAtEverySize()
        {
            foreach (var size in Sizes)
            {
                var view = ViewportLayout.Fit(size.x, size.y, new Rect(0, 0, size.x, size.y));
                var cam = CameraLayoutCheck.OnScreen(CameraLayoutCheck.Scale(HUDPresenter.CameraCorner, 1.5f), size);
                Assert.IsTrue(view.Contains(cam.min) && view.Contains(cam.max), size + " keeps the corner inside the picture");
                Assert.AreEqual(view.width / 1920f * 288f, cam.width, .01f, "the same share of the picture at " + size);
            }
        }
    }
}

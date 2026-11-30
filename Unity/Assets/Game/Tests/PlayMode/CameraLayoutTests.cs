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
        [SetUp] public void TempFolder() { root = Path.Combine(Path.GetTempPath(), "mongscape-camlayout-" + Guid.NewGuid().ToString("N")); }
        [TearDown] public void RemoveFolder() { UiLayoutProbe.Recording = false; if (Directory.Exists(root)) Directory.Delete(root, true); }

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

        [UnityTest] public IEnumerator NothingSitsUnderTheWebcamCornerOnAnyScreen()
        {
            yield return Open();
            hud.ShowPage(MenuPage.None); yield return Check("title", true);
            game.OpenLogin(); yield return Check("login", true);
            hud.ShowPage(MenuPage.SignUp); yield return Check("sign-up", true);
            game.OpenMainMenu(); yield return Check("main");
            hud.ShowPage(MenuPage.Setup); yield return Check("play mode");
            hud.ShowPage(MenuPage.Ranking); yield return Check("ranking");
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
            ((IHudData)game).Player.Style = PlayStyle.FullBody;
            game.Session.Flow.Transition(GameFlowState.Caught); game.Session.Flow.Transition(GameFlowState.Result);
            yield return null; hud.OpenResult(); yield return null;
            Assert.IsTrue(hud.CalibrationAvailable, "a camera run's result has 보정");
            // The result comes in with an animation: wait until its buttons are there.
            yield return new WaitForSecondsRealtime(4f);
            yield return Check("result (camera run)");
            hud.Result.ShowInfo(true); yield return Check("result calorie panel"); hud.Result.ShowInfo(false);
            hud.Result.ShowMore(true); yield return Check("result more"); hud.Result.ShowMore(false);
            Debug.Log("CAMERA_LAYOUT\n" + string.Join("\n", report));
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

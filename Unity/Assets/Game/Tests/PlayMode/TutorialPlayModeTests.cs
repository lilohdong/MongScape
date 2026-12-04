using System;
using System.Collections;
using System.IO;
using Mongscape.Application;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Infrastructure;
using Mongscape.Presentation;
using Mongscape.Presentation.Map;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace Mongscape.Tests
{
    // The tutorial runs in GameScene on its fixed course; a member with unlocked items plays it against a fake account server.
    public sealed class TutorialPlayModeTests
    {
        private string root;
        private GameBootstrap game;
        private HUDPresenter hud;
        private FakeAccountGateway fake;
        [SetUp] public void TempFolder() { root=Path.Combine(Path.GetTempPath(),"mongscape-tutorial-"+Guid.NewGuid().ToString("N")); }
        [TearDown] public void RemoveFolder() { Time.timeScale=1; if(Directory.Exists(root))Directory.Delete(root,true); }

        private IEnumerator OpenAsMember()
        {
            yield return SceneManager.LoadSceneAsync("GameScene");yield return null;
            game=Object.FindFirstObjectByType<GameBootstrap>();hud=game.GetComponent<HUDPresenter>();fake=new FakeAccountGateway();
            game.UseAccountServices(fake,new PlayerProgressStore(root));
            fake.Profile.coins=40;fake.Profile.unlocked=new[]{11,41};
            game.Account.SignInMember(fake.Profile,"fake-token");Assert.IsTrue(game.SignedIn);Assert.IsFalse(game.Account.TutorialDone);
            ((IHudData)game).PreviewStyle(PlayStyle.Keyboard);
        }
        private IEnumerator WaitRunning()
        {
            float deadline=Time.realtimeSinceStartup+10;
            while((game.IsLoading||game.IsRevealing||game.Session.Flow.State!=GameFlowState.Running)&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreEqual(GameFlowState.Running,game.Session.Flow.State);Assert.IsTrue(game.Session.IsTutorial);Assert.IsTrue(game.Tutorial.Active);
        }

        [UnityTest]
        public IEnumerator TutorialMistakeRetriesAndLeavesRankingMonkeysAndItemsAlone()
        {
            yield return OpenAsMember();
            game.OpenMainMenu();hud.SelectMenu(MenuAction.Tutorial);
            Assert.AreEqual(MenuPage.TutorialOffer,hud.Page,"The menu's 튜토리얼 asks for the play style first");
            hud.ChooseTutorial(TutorialChoice.Start,PlayStyle.Keyboard,TutorialChapter.Basics);
            yield return WaitRunning();
            Assert.AreEqual(PlayStyle.Keyboard,game.Tutorial.Script.Style);
            CollectionAssert.IsEmpty(game.RunItems(),"No item spawns in the tutorial");
            yield return new WaitForSecondsRealtime(.5f);
            Assert.AreEqual(0,Object.FindObjectsByType<ItemPickup>(FindObjectsSortMode.None).Length);
            // The keys run with F and J first (review 1-3).
            Assert.AreEqual(TutorialStep.Cadence,game.Tutorial.Script.Current);Assert.AreEqual("F와 J 번갈아 누르기",game.Tutorial.Message??TutorialScript.Instruction(TutorialStep.Cadence,PlayStyle.Keyboard));
            game.KeyStepsOverride=160f;Time.timeScale=3;
            float paced=Time.realtimeSinceStartup+30;
            while(game.Tutorial.Script.Current==TutorialStep.Cadence&&Time.realtimeSinceStartup<paced)yield return null;
            Assert.AreEqual(TutorialStep.Lane,game.Tutorial.Script.Current);
            // Past the pace chunk (a slip there still counts as the passed lesson's) and the 3, 2, 1 (nothing counts under it), with the lane lesson in view.
            while((!game.Tutorial.Waiting||game.StartBanner>0)&&Time.realtimeSinceStartup<paced)yield return null;
            Time.timeScale=1;
            Assert.IsTrue(game.Tutorial.Waiting);
            Assert.IsTrue(game.Session.Hit(true));
            Assert.AreEqual(GameFlowState.Running,game.Session.Flow.State,"A tutorial mistake is never a capture");
            yield return null;yield return null;
            Assert.IsTrue(game.Tutorial.Retrying,"z "+game.Session.Runner.Z+" banner "+game.StartBanner+" misses "+game.Session.TutorialMisses+" step "+game.Tutorial.Script.Current+" retries "+game.Tutorial.Script.TotalRetries+" speed "+game.Session.SpeedScale+" waiting "+game.Tutorial.Waiting);Assert.AreEqual("다시 하기",game.Tutorial.Message);
            float deadline=Time.realtimeSinceStartup+5;
            while(game.Tutorial.Retrying&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsFalse(game.Tutorial.Retrying);Assert.AreEqual(1,game.Tutorial.Script.TotalRetries);Assert.AreEqual(TutorialStep.Lane,game.Tutorial.Script.Current);
            Assert.Less(game.Session.Runner.Z,TutorialCourse.LaneChunk*RouteSurface.Length+TutorialCourse.LaneBlockZ,"Restarted in front of the step");
            game.TogglePause();game.ExitToMenu();
            Assert.AreEqual(GameFlowState.TitleIdle,game.Session.Flow.State);Assert.IsFalse(game.Session.IsTutorial);Assert.AreEqual(MenuPage.Main,hud.Page);
            Assert.AreEqual(0,game.Store.Board.All.Count,"Nothing goes to this PC's ranking");
            Assert.AreEqual(0,fake.SavedRuns.Count,"Nothing goes to the account server");
            Assert.AreEqual(40,game.Account.Monkeys);Assert.IsFalse(game.Account.TutorialDone);CollectionAssert.DoesNotContain(fake.Calls,"profile/update");
            Assert.IsNotEmpty(game.RunItems(),"Ordinary runs keep the unlocked items");
            game.KeyStepsOverride=null;game.FaceLogout(false);
        }

        // The prison chapter starts with its stair lesson, in front of the stair chunk.
        private IEnumerator DriveToStairs()
        {
            yield return OpenAsMember();
            hud.OpenMainMenu();hud.SelectMenu(MenuAction.Tutorial);hud.ChooseTutorial(TutorialChoice.Start,PlayStyle.Keyboard,TutorialChapter.Prison);
            yield return WaitRunning();
            Assert.AreEqual(TutorialStep.Stair,game.Tutorial.Script.Current,"The prison chapter begins with the stair");
            Assert.AreEqual(7,RouteSurface.TypeAt(TutorialCourse.PrisonStairChunk));
            Assert.Less(game.Session.Runner.Z,TutorialCourse.PrisonStairChunk*RouteSurface.Length,"It starts on the flat in front of the stairs");
            Assert.GreaterOrEqual(game.Session.Runner.Z,TutorialCourse.StartZ(TutorialChapter.Prison)-.5f,"a short run-up, not the whole flat");
            Assert.IsFalse(RouteSurface.IsStair(RouteSurface.TypeAt(RouteSurface.SequenceAt(game.Session.Runner.Z))));
            Time.timeScale=3;
            float deadline=Time.realtimeSinceStartup+40;
            while(game.Tutorial.LessonDistance>TutorialDirector.ShowDistance&&Time.realtimeSinceStartup<deadline)yield return null;
        }

        [UnityTest]
        public IEnumerator MenuTutorialPicksABodyStyleThatCalibratesFirstAndBackReturnsToTheMenu()
        {
            yield return OpenAsMember();
            game.OpenMainMenu();hud.SelectMenu(MenuAction.Tutorial);
            hud.ChooseTutorial(TutorialChoice.Skip);Assert.AreEqual(MenuPage.Main,hud.Page,"돌아가기 from the menu's tutorial choice");
            game.OpenMainMenu();hud.SelectMenu(MenuAction.Tutorial);hud.ChooseTutorial(TutorialChoice.Start,PlayStyle.UpperBody,TutorialChapter.Basics);
            float deadline=Time.realtimeSinceStartup+10;
            while((game.IsLoading||game.Session.Flow.State!=GameFlowState.Running)&&Time.realtimeSinceStartup<deadline)yield return null;
            // Without a webcam the keyboard is chosen instead, unless the run allows body styles anyway (automated runs such as
            // --mongscape-tests do): the same rule the game applies (IHudData.BodyStylesAllowed).
            var style=((IHudData)game).BodyStylesAllowed?PlayStyle.UpperBody:PlayStyle.Keyboard;
            Assert.AreEqual(style,game.Tutorial.Script.Style);
            CollectionAssert.AreEqual(new TutorialScript(TutorialChapter.Basics,style).Steps,game.Tutorial.Script.Steps);
            // The calibration screen before the run measured the body: the chapter starts with running (review 2-1).
            Assert.AreEqual(TutorialStep.Cadence,game.Tutorial.Script.Steps[0]);CollectionAssert.DoesNotContain(game.Tutorial.Script.Steps,TutorialStep.Camera);
            game.ExitToMenu();game.FaceLogout(false);
        }

        // QA 2026-12-04 (upper body, easy): the jump and crouch lessons passed with no jump or crouch at all. Under easy judging a
        // missed crate or pipe waits for a late move before it counts, and the lesson read that wait as cleared. Doing nothing at
        // each lesson is a retry on the same lesson; the move itself then passes it.
        [UnityTest]
        public IEnumerator EasyJudgingJumpAndCrouchLessonsNeedTheMove()
        {
            yield return OpenAsMember();
            hud.OpenMainMenu();hud.SelectMenu(MenuAction.Play);hud.ChooseTutorial(TutorialChoice.Start);
            yield return WaitRunning();
            game.Session.Judging=Judging.Easy;
            var run=game.Session.Runner;Time.timeScale=2;game.KeyStepsOverride=160f;
            float deadline=Time.realtimeSinceStartup+120;
            bool missedJump=false,missedCrouch=false;
            while(game.Tutorial.Active&&game.Tutorial.Script.Current<=TutorialStep.Crouch&&Time.realtimeSinceStartup<deadline)
            {
                var t=game.Tutorial;var step=t.Script.Current;
                if(step>TutorialStep.Jump)Assert.IsTrue(missedJump,"The jump lesson passed with no jump");
                if(t.Retrying)
                {
                    if(step==TutorialStep.Jump)missedJump=true;
                    else if(step==TutorialStep.Crouch)missedCrouch=true;
                    else Assert.Fail("Retry on "+step);
                }
                else if(step==TutorialStep.Lane&&t.Waiting&&run.Lane==0)run.Command(MotionCommand.Right);
                else if(step==TutorialStep.Jump&&missedJump&&t.Cue==ActionCuePresenter.JumpCue&&run.Y<=.001f)run.Command(MotionCommand.Jump);
                else if(step==TutorialStep.Crouch&&missedCrouch&&t.Cue==ActionCuePresenter.CrouchCue)run.Command(MotionCommand.Crouch);
                yield return null;
            }
            Assert.AreEqual(Judging.Easy,game.Session.Judging);
            Assert.IsTrue(missedJump,"Doing nothing at the jump lesson is a retry");Assert.IsTrue(missedCrouch,"Doing nothing at the crouch lesson is a retry");
            Assert.Greater(game.Tutorial.Script.Current,TutorialStep.Crouch,"The jump and the crouch then pass the lessons");
            Assert.AreEqual(2,game.Tutorial.Script.TotalRetries);
            Time.timeScale=1;game.KeyStepsOverride=null;game.ExitToMenu();game.FaceLogout(false);
        }

        [UnityTest]
        public IEnumerator LessonsRunAtFullSpeedAndAnEarlyJumpPassesAtOnce()
        {
            yield return OpenAsMember();
            hud.OpenMainMenu();hud.SelectMenu(MenuAction.Play);hud.ChooseTutorial(TutorialChoice.Start);
            yield return WaitRunning();
            var run=game.Session.Runner;Time.timeScale=2;game.KeyStepsOverride=160f;
            float deadline=Time.realtimeSinceStartup+60;
            bool earlyJumped=false;
            while(game.Tutorial.Active&&game.Tutorial.Script.Current!=TutorialStep.Crouch&&Time.realtimeSinceStartup<deadline)
            {
                var t=game.Tutorial;
                // The running lesson holds the runner at its spot until it passes.
                if(!t.Retrying&&t.Script.Current!=TutorialStep.Cadence)
                {
                    Assert.AreEqual(1f,game.Session.SpeedScale,"No slow motion in front of a lesson");
                    if(t.Script.Current==TutorialStep.Lane&&t.Waiting&&run.Lane==0)run.Command(MotionCommand.Right);
                    else if(t.Script.Current==TutorialStep.Jump&&t.Waiting&&!earlyJumped)
                    {
                        Assert.IsNull(t.Cue,"The jump call waits for its timing");
                        Assert.AreEqual(TutorialScript.Prepare(TutorialStep.Jump,t.Script.Style),t.Message,"The coming move by name (review 3-9)");
                        StringAssert.StartsWith("곧 ",t.Message);
                        // Far too early for the crate: the lesson still completes on the jump itself.
                        run.Command(MotionCommand.Jump);earlyJumped=true;
                    }
                }
                yield return null;
            }
            Assert.IsTrue(earlyJumped);Assert.AreEqual(TutorialStep.Crouch,game.Tutorial.Script.Current,"The jump completed the lesson");
            // Landing in front of the crate is forgiven: running past it does not restart the jump lesson.
            float end=(TutorialCourse.JumpChunk+1)*RouteSurface.Length;
            while(run.Z<end&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsFalse(game.Tutorial.Retrying);Assert.AreEqual(0,game.Tutorial.Script.TotalRetries);
            Time.timeScale=1;game.KeyStepsOverride=null;game.ExitToMenu();game.FaceLogout(false);
        }

        [UnityTest]
        public IEnumerator StairLessonWithoutStepsIsAMissAndRestarts()
        {
            yield return DriveToStairs();
            Time.timeScale=3;
            float deadline=Time.realtimeSinceStartup+40;
            while(!game.Tutorial.Retrying&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsTrue(game.Tutorial.Retrying,"Standing still on the steps is a counted miss");
            Assert.AreEqual(TutorialStep.Stair,game.Tutorial.Script.Current);Assert.AreEqual(1,game.Tutorial.Script.Retries);
            Assert.AreEqual(GameFlowState.Running,game.Session.Flow.State,"No capture in the tutorial");
            Time.timeScale=1;game.ExitToMenu();game.FaceLogout(false);
        }

        [UnityTest]
        public IEnumerator StairChunkExposesCueGaugeAndCameraPitchThenReturnsToNormal()
        {
            yield return DriveToStairs();
            var run=game.Session.Runner;var model=hud.RunModel;var fx=game.StairFx;
            bool cue=false,gauge=false;float pitch=0,bob=0;
            float deadline=Time.realtimeSinceStartup+60,stairEnd=(TutorialCourse.PrisonStairChunk+1)*RouteSurface.Length;
            // The lesson lasts the whole stair chunk (review 2-3): it passes at the top, not on the first knee step.
            while(game.Tutorial.Active&&run.Z<stairEnd&&Time.realtimeSinceStartup<deadline)
            {
                bool atFoot=game.Tutorial.Script.Current==TutorialStep.Stair&&game.Tutorial.LessonDistance<=3.6f;
                if(!game.Tutorial.Retrying&&(atFoot||StairJudge.StepDue(run))&&run.SinceKneeStep>=.4f)run.Command(MotionCommand.KneeStep);
                cue|=ActionCuePresenter.Find(game.Session,game.Map,PlayStyle.Keyboard)=="W 연타!";
                gauge|=model.ShowStair&&model.KneeGauge>0f&&model.StairProgress>0f;
                pitch=Mathf.Max(pitch,fx.Pitch);bob=Mathf.Max(bob,fx.Bob);
                yield return null;
            }
            Assert.IsTrue(cue,"Keyboard play is told W 연타 before the stairs");
            yield return null;yield return null;
            Assert.AreNotEqual(TutorialStep.Stair,game.Tutorial.Script.Current,"The stair lesson passed at the top");
            Assert.IsTrue(gauge,"The knee gauge and progress are exposed while climbing");
            Assert.Greater(pitch,1f,"The camera tilts up on the stairs");Assert.Greater(bob,.0f,"A step bobs the camera");
            Time.timeScale=1;game.ExitToMenu();game.FaceLogout(false);
        }

        [UnityTest]
        public IEnumerator PrisonChapterOpensTheRealCellAndClearsTheThreeLasers()
        {
            yield return DriveToStairs();
            var run=game.Session.Runner;Time.timeScale=3;
            float deadline=Time.realtimeSinceStartup+90;
            bool sawGauge=false;
            bool lasers=false;
            while(game.Tutorial.Active&&game.Tutorial.Script.Current!=TutorialStep.Done&&Time.realtimeSinceStartup<deadline)
            {
                var step=game.Tutorial.Script.Current;
                if(!game.Tutorial.Retrying)
                {
                    if(step==TutorialStep.Stair&&run.SinceKneeStep>=.4f)run.Command(MotionCommand.KneeStep);
                    else if(step==TutorialStep.Hide&&game.Session.Prison.Holding){run.Command(MotionCommand.Crouch);sawGauge|=game.Session.Prison.LockGauge>0f;}
                    // The beams: Space when the jump is called, S when the duck is called, and out of the sweep's way to the far
                    // side from where it will cross (the bottom cue asks for the side step).
                    else if(step==TutorialStep.Laser)
                    {
                        lasers=true;
                        if(game.Tutorial.Cue==ActionCuePresenter.JumpCue&&run.Y<=.001f)run.Command(MotionCommand.Jump);
                        else if(game.Tutorial.Cue==ActionCuePresenter.CrouchCue)run.Command(MotionCommand.Crouch);
                        else if(game.Tutorial.LessonDistance<12f&&game.Tutorial.Message==TutorialScript.LaserInstruction(LaserKind.Sweep,PlayStyle.Keyboard))
                        {
                            float at=game.Session.Elapsed+game.Tutorial.LessonDistance/Mathf.Max(1f,game.Session.CurrentSpeed);
                            int lane=PrisonLasers.SweepX(at)>0?-1:1;
                            if(run.Lane<lane)run.Command(MotionCommand.Right);else if(run.Lane>lane)run.Command(MotionCommand.Left);
                        }
                    }
                }
                yield return null;
            }
            Assert.IsTrue(lasers,"The laser lesson follows the search");
            Assert.AreEqual(TutorialStep.Done,game.Tutorial.Script.Current,"Hiding through the flashlights and clearing the beams finish the chapter");
            yield return null;
            Assert.IsTrue(game.Tutorial.EndOpen,"The end screen waits for a choice");Assert.IsNull(game.Tutorial.NextChapter,"The last chapter offers the menu only");
            Assert.AreEqual(0,game.Session.Lunges,"No warden in the tutorial");
            Assert.IsTrue(sawGauge,"The real lock gauge filled");Assert.IsTrue(game.Session.Prison.Opened[0]);
            Time.timeScale=1;game.ExitToMenu();game.FaceLogout(false);
        }

        [UnityTest]
        public IEnumerator ZooChapterWaitsAtItsBeatStationOnTheZooMap()
        {
            yield return OpenAsMember();
            hud.OpenMainMenu();hud.SelectMenu(MenuAction.Tutorial);hud.ChooseTutorial(TutorialChoice.Start,PlayStyle.Keyboard,TutorialChapter.Zoo);
            yield return WaitRunning();
            Assert.IsTrue(RouteSurface.IsZoo(RouteSurface.TypeAt(0)),"The zoo chapter runs on the zoo map");
            Assert.AreEqual(TutorialStep.ZooRun,game.Tutorial.Script.Current,"The zoo chapter starts with running");
            Time.timeScale=3;
            float deadline=Time.realtimeSinceStartup+30;
            while(!game.Tutorial.Waiting&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsTrue(game.Tutorial.Waiting);Assert.AreEqual("F와 J 번갈아 누르기",game.Tutorial.Message);
            // F and J in turn at a running pace pass the running lesson.
            game.KeyStepsOverride=160f;
            // The verse is the real zoo: the song on the easy chart. Hitting its notes leads to the lion in the mirror.
            var zoo=game.GetComponent<Mongscape.Presentation.Map.ZooMapView>();
            deadline=Time.realtimeSinceStartup+40;
            while(!zoo.Chase.Active&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsTrue(zoo.Chase.Active&&zoo.Chase.Practice,"The zoo song plays");Assert.Greater(zoo.Chase.Obstacles.Count,3);
            while(game.Tutorial.Active&&game.Tutorial.Script.Current!=TutorialStep.Rearview&&Time.realtimeSinceStartup<deadline)
            {
                var obstacles=zoo.Chase.Obstacles;
                for(int i=0;i<obstacles.Count;i++)if(!zoo.Chase.IsJudged(i)&&Mathf.Abs(obstacles[i].Distance-zoo.Chase.Distance)<2f)zoo.Chase.Input(obstacles[i].Kind);
                // E toward the monkey cage by the right fence as it comes by.
                var cages=zoo.Chase.Rescue.Cages;
                if(game.Tutorial.Script.Current==TutorialStep.Cage&&cages.Count>0&&cages[0].Distance-zoo.Chase.Distance<5f)game.Session.Command(MotionCommand.ReachRight);
                yield return null;
            }
            game.KeyStepsOverride=null;
            Assert.AreEqual(TutorialStep.Rearview,game.Tutorial.Script.Current,"Running, the fence, the bars and the cage pass");
            Assert.IsTrue(zoo.Chase.Rescue.WasRescued(0)&&zoo.Cages.Count==1&&zoo.Cages[0].Opened,"The cage door opened");
            yield return null;yield return null;
            Assert.IsTrue(zoo.Chase.MirrorVisible,"The lion shows in the mirror");
            deadline=Time.realtimeSinceStartup+30;
            while(!game.Tutorial.EndOpen&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsTrue(game.Tutorial.EndOpen,"The chapter's end screen (review 2-11)");Assert.AreEqual(TutorialChapter.Prison,game.Tutorial.NextChapter,"It opens chapter 3");
            Assert.AreEqual(GameFlowState.Running,game.Session.Flow.State,"It waits for a choice");
            game.Tutorial.Choose(false);
            while(game.Session.Flow.State==GameFlowState.Running&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreNotEqual(GameFlowState.Running,game.Session.Flow.State,"메뉴 ends the chapter in the menu");Assert.IsFalse(zoo.Chase.Active);
            Time.timeScale=1;game.ExitToMenu();game.FaceLogout(false);
        }

        [UnityTest]
        public IEnumerator KeyboardTutorialCompletesAndMarksTheMember()
        {
            yield return OpenAsMember();
            hud.OpenMainMenu();hud.SelectMenu(MenuAction.Play);
            Assert.AreEqual(MenuPage.TutorialOffer,hud.Page,"An unfinished member is offered the tutorial on 게임 시작");
            hud.ChooseTutorial(TutorialChoice.Start);
            yield return WaitRunning();
            CollectionAssert.AreEqual(new TutorialScript(TutorialChapter.Basics,PlayStyle.Keyboard).Steps,game.Tutorial.Script.Steps);
            var run=game.Session.Runner;game.KeyStepsOverride=160f;bool sawEnd=false;
            float deadline=Time.realtimeSinceStartup+240;
            while(game.Tutorial.Active&&Time.realtimeSinceStartup<deadline)
            {
                var t=game.Tutorial;var step=t.Script.Current;
                if(!game.Session.Paused)Time.timeScale=3;
                // The rescue: E at the stop, then on the run in the right lane by the wall monkey (review 1-5).
                if(step==TutorialStep.Rescue&&t.Waiting){if(run.Lane<TutorialCourse.RescueRunSide&&run.Z>TutorialCourse.HoldZ(TutorialChapter.Basics,step)+1f)run.Command(MotionCommand.Right);game.Session.Command(MotionCommand.ReachRight);}
                // The end screen: back to the menu.
                if(t.EndOpen){sawEnd=true;Assert.AreEqual(TutorialChapter.Zoo,t.NextChapter,"The basics open chapter 2");t.Choose(false);yield return null;continue;}
                // Esc pauses (the pause step) and the pause screen's resume counts back in.
                if(game.Session.Paused&&!game.PauseControl.Counting){game.TogglePause();yield return null;continue;}
                if(!t.Retrying&&!t.Script.Finished&&game.Session.Flow.State==GameFlowState.Running)
                {
                    bool near=t.LessonDistance<=TutorialDirector.ShowDistance;
                    if(step==TutorialStep.Lane&&near&&run.Lane==0)run.Command(MotionCommand.Left);
                    else if(step==TutorialStep.Jump&&t.Cue==ActionCuePresenter.JumpCue&&run.Y<=.001f)run.Command(MotionCommand.Jump);
                    else if(step==TutorialStep.Crouch&&t.Cue==ActionCuePresenter.CrouchCue)run.Command(MotionCommand.Crouch);
                    else if(step==TutorialStep.WarnRule&&near&&run.Lane!=TutorialCourse.BlockedLane)run.Command(run.Lane<0?MotionCommand.Right:MotionCommand.Left);
                    else if(step==TutorialStep.Banana&&near&&run.Lane==TutorialCourse.BlockedLane)run.Command(MotionCommand.Left);
                    // The broken rail (left rail missing): lean right on the cart.
                    else if(step==TutorialStep.Rail&&near&&run.Lane<1)run.Command(MotionCommand.Right);
                    else if(step==TutorialStep.PauseX&&t.Waiting&&!game.Session.Paused&&run.Z>=TutorialCourse.HoldZ(TutorialChapter.Basics,step)-.5f)game.TogglePause();
                    else if(step==TutorialStep.Fork&&(RouteSurface.ActivePlan?.ForkWindow(run.Z)??false)&&run.Lane==0)run.Command(MotionCommand.Left);
                }
                yield return null;
            }
            Time.timeScale=1;game.KeyStepsOverride=null;
            Assert.IsFalse(game.Tutorial.Active,"The keyboard tutorial reaches the end");Assert.IsTrue(sawEnd,"through its end screen");
            Assert.AreEqual(GameFlowState.TitleIdle,game.Session.Flow.State);Assert.AreEqual(MenuPage.Main,hud.Page);
            // The frame that finished the tutorial stops there: no running dust or run fade over the menu.
            var dust=game.Hero.transform.Find("VFX_Dust_Run")?.GetComponentInChildren<ParticleSystem>();
            if(dust!=null)Assert.IsFalse(dust.isPlaying,"Running dust stays stopped on the menu");
            Assert.AreEqual(1f,hud.Fade);
            Assert.IsTrue(game.Account.TutorialDone);CollectionAssert.Contains(fake.Calls,"profile/update");
            Assert.IsTrue(fake.Updates[fake.Updates.Count-1].TutorialDone==true);
            Assert.AreEqual(0,game.Store.Board.All.Count);Assert.AreEqual(0,fake.SavedRuns.Count);Assert.AreEqual(40,game.Account.Monkeys);
            hud.SelectMenu(MenuAction.Play);Assert.AreEqual(MenuPage.Setup,hud.Page,"A finished member goes straight to the setup");
            game.FaceLogout(false);
        }
    }
}

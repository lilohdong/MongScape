using System.Collections;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Presentation.Map;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
namespace Mongscape.Tests
{
    public sealed class ZooEncounterTests
    {
        private static IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("GameScene");yield return null;
            var game=Object.FindFirstObjectByType<GameBootstrap>();game.Pose.SetStyle(PlayStyle.Keyboard);game.BeginRun("70");
            yield return new WaitUntil(()=>!game.IsLoading&&!game.IsRevealing);game.enabled=false;
            // The zoo on every lap: the scans below cross several 18-chunk laps.
            RouteSurface.UsePlan(ExpansionPlayModeTests.ZooEveryLap(game.Session.Config,4));game.Map.Reset(723);
        }
        [UnityTest] public IEnumerator NeckAndTrunkStayConnectedToTheAnimalThroughTheWholeMotion()
        {
            yield return Load();var game=Object.FindFirstObjectByType<GameBootstrap>();
            var animals=game.GetComponentsInChildren<ZooHazard>(true);Assert.AreEqual(8,animals.Length);
            foreach(var animal in animals)
            {
                foreach(float distance in new[]{40f,30f,23f,18f,14f,0f})
                {
                    animal.Preview(animal.transform.position.z-distance);
                    Assert.Less(Vector3.Distance(animal.Reach.Base,animal.Attachment.position),.001f);
                    Assert.Less(Vector3.Distance(animal.Reach.Point(.499f),animal.Reach.Point(.501f)),.12f,"No gap between curve sections");
                    if(animal.Giraffe)Assert.Less(Vector3.Distance(animal.Head.position,animal.Reach.Tip),.001f);
                    else Assert.Less(Vector3.Distance(animal.Moving.position,animal.Reach.Tip),.001f);
                }
                Assert.AreEqual(1,animal.Progress);float x=animal.Reach.Point(.5f).x;
                Assert.That(x,Is.InRange(2.5f,2.8f));Assert.Less(animal.Reach.Point(.75f).y,.8f);
                int poses=animal.Reach.PoseUpdates;for(int i=0;i<100;i++)animal.Preview(animal.transform.position.z);
                Assert.AreEqual(poses,animal.Reach.PoseUpdates,"An unchanged pose must reuse its existing mesh buffers");
            }
        }
        // Owner 2026-12-04: the zoo's jumps are the tree, the trunk and the neck that ZooMapView places from the course
        // (ZooJumpView), so the zoo chunks no longer place their own animals or trees (they overlapped the jumps, unjudged).
        [UnityTest] public IEnumerator ZooChunksPlaceNoAnimalsOrTreesOfTheirOwn()
        {
            yield return Load();var game=Object.FindFirstObjectByType<GameBootstrap>();int zooChunks=0;
            for(float z=180;z<1050;z+=48)
            {
                game.Session.Runner.SetStartZ(z);game.Map.Tick(z);
                foreach(var item in game.Map.Active)
                {
                    if(!SectionSpan.ItemFree(RouteSurface.ActivePlan,item.Chunk.Sequence))continue;
                    zooChunks++;
                    foreach(var animated in item.Chunk.Animated)Assert.IsFalse(animated is ZooHazard||animated is FallenTreeHazard,"chunk "+item.Chunk.Sequence);
                    Assert.AreEqual(0,item.Chunk.GetComponentsInChildren<ZooHazard>(false).Length);
                    Assert.AreEqual(0,item.Chunk.GetComponentsInChildren<FallenTreeHazard>(false).Length);
                }
            }
            Assert.Greater(zooChunks,0,"The scan crossed zoo chunks");
        }
        [UnityTest][Ignore("v2 zoo (plan 1-2b): the zoo branch lays only its song notes, no random fallen trees; see ZooPlayModeTests")] public IEnumerator FallenTreeGivesWarningThenLiesLowAndCanBeJumped()
        {
            yield return Load();var game=Object.FindFirstObjectByType<GameBootstrap>();FallenTreeHazard tree=null;
            for(float z=180;z<700&&tree==null;z+=24)
            {
                game.Session.Runner.SetStartZ(z);game.Map.Tick(z);
                foreach(var item in game.Map.Active)foreach(var animated in item.Chunk.Animated)if(animated is FallenTreeHazard found){tree=found;break;}
            }
            Assert.IsNotNull(tree);float at=tree.transform.position.z;
            tree.Preview(at-40);Assert.AreEqual(0,tree.Progress);
            tree.Preview(at-23);Assert.That(tree.Progress,Is.InRange(.4f,.6f));
            tree.Preview(at-14);Assert.AreEqual(1,tree.Progress);Assert.Less(Mathf.Abs(tree.Pivot.up.y),.001f);
            game.Session.Reset();game.Session.Runner.SetStartZ(at);game.Session.Runner.Command(MotionCommand.Jump);game.Session.Runner.Tick(.2f,0);
            foreach(var h in tree.Hazards){h.ResetPass();h.Evaluate(game.Session,at-1);}Assert.AreEqual(GameFlowState.Running,game.Session.Flow.State);
            game.Session.Reset();game.Session.Runner.SetStartZ(at);game.Session.Sections.Update(RouteSurface.ActivePlan,at);
            foreach(var h in tree.Hazards){h.ResetPass();h.Evaluate(game.Session,at-1);}
            // Distance chase, zoo: a hit staggers the runner (the lion comes by what it costs), no capture by itself.
            Assert.AreEqual(GameFlowState.Running,game.Session.Flow.State,"Standing hits the tree");
            Assert.GreaterOrEqual(game.Session.Staggers,1);Assert.IsTrue(game.Session.Runner.Stumbling);
            game.Map.Reset();foreach(var pooled in game.GetComponentsInChildren<FallenTreeHazard>(true))Assert.AreEqual(0,pooled.Progress);
        }
    }
}

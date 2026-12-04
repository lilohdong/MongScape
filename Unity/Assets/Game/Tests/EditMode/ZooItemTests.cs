using System.Collections.Generic;
using Mongscape.Domain;
using Mongscape.Presentation.Map;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Mongscape.Tests
{
    // Owner 2026-12-02: the zoo has one lane, so it gets no items and no floor items at all, from the entry through the
    // chunk that returns to three lanes. Built from the real chunk prefabs, spawner and decorator, every item always on.
    public sealed class ZooItemTests
    {
        private static readonly string[] ChunkIds =
        {
            "CH_Mine_Start","CH_Mine_Straight_A","CH_Mine_Straight_B","CH_Transition_MineToPrison","CH_Prison_Corridor_A","CH_Prison_Corridor_B",
            "CH_Checkpoint","CH_Stair","CH_Laundry","CH_Kitchen","CH_Maintenance","CH_Yard","CH_OuterWall","CH_Mine_Stair","CH_Zoo_Stair","CH_Prison_Exit"
        };

        [Test] public void ZooStayChunksGetNoItemsFloorItemsOrAnimals()
        {
            var prefabs = new MongscapeMapChunk[ChunkIds.Length];
            for (int i = 0; i < ChunkIds.Length; i++)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Content/Prefabs/" + ChunkIds[i] + ".prefab");
                Assert.IsNotNull(asset, ChunkIds[i]);
                prefabs[i] = asset.GetComponent<MongscapeMapChunk>();
            }
            var root = new GameObject("ZooItemTest"); int itemsOutside = 0;
            // The pools destroy their template objects with Destroy, which edit mode logs as an error; only the items matter here.
            LogAssert.ignoreFailingMessages = true;
            try
            {
                for (int seed = 1; seed <= 4; seed++)
                {
                    var session = new RunSession(new RunConfig());
                    var plan = new RoutePlan(session.Config, seed);
                    plan.SetBranchLayout(SectionKind.Zoo, lap => ZooChase.Branch());
                    int zooLane = 0; for (int l = -1; l <= 1; l++) if (SectionDef.KindOfDestination(plan.DestinationFor(CartFork.FirstChunk, l)) == SectionKind.Zoo) zooLane = l;
                    plan.UpdateChoice(CartFork.Decision + 1, zooLane);
                    RouteSurface.UsePlan(plan);
                    var pool = new GameObject("Pool" + seed); pool.transform.SetParent(root.transform, false);
                    var map = new ChunkSpawner(prefabs, pool.transform, session);
                    var content = new RuntimeContent(pool.transform, () => new List<ItemKind> { ItemKind.Call, ItemKind.Shield }, 1f);
                    map.Decorator = content;
                    map.Reset(seed * 31);
                    int lapEnd = plan.LapChunks(0), zooChunks = 0;
                    var seen = new HashSet<int>();
                    for (float z = 2f; z < (lapEnd + 1) * RouteSurface.Length; z += 6f)
                    {
                        map.Tick(z);
                        foreach (var active in map.Active)
                        {
                            var chunk = active.Chunk; int sequence = chunk.Sequence;
                            if (sequence > lapEnd || !seen.Add(sequence)) continue;
                            bool zoo = SectionSpan.ItemFree(plan, sequence);
                            int items = 0;
                            foreach (var pickup in chunk.Pickups) if (pickup != null && pickup.gameObject.activeInHierarchy) items++;
                            foreach (var peel in chunk.DynamicFloorItems) if (peel != null && peel.gameObject.activeInHierarchy) items++;
                            if (chunk.FloorItems != null) foreach (var peel in chunk.FloorItems) if (peel != null && peel.gameObject.activeInHierarchy) items++;
                            foreach (var pickup in chunk.GetComponentsInChildren<ItemPickup>(false)) items++;
                            // Owner 2026-12-04: the first-visit animals and trees are not placed in the zoo stay either: the
                            // course's own jumps (ZooJumpView) are the tree, the trunk and the neck, and they must not overlap.
                            if (zoo)
                            {
                                Assert.AreEqual(0, chunk.GetComponentsInChildren<ZooHazard>(false).Length, "No animal, seed " + seed + " chunk " + sequence);
                                Assert.AreEqual(0, chunk.GetComponentsInChildren<FallenTreeHazard>(false).Length, "No tree, seed " + seed + " chunk " + sequence);
                                Assert.AreEqual(0, chunk.Animated.Count, "Nothing animated, seed " + seed + " chunk " + sequence);
                            }
                            if (zoo) { zooChunks++; Assert.AreEqual(0, items, "seed " + seed + " chunk " + sequence + " type " + plan.TypeAt(sequence)); }
                            else itemsOutside += chunk.Pickups.Count;
                        }
                    }
                    // The whole zoo stay was checked: every lane-locked zoo chunk plus the three-lane return chunk.
                    int expected = 0; for (int s = CartFork.DestinationChunk; s < lapEnd; s++) if (SectionSpan.ItemFree(plan, s)) expected++;
                    Assert.AreEqual(lapEnd - CartFork.DestinationChunk, expected, "Entry through return chunk are item free");
                    Assert.AreEqual(expected, zooChunks, "seed " + seed + ": every zoo chunk spawned and checked");
                    Assert.IsTrue(RouteSurface.IsZoo(plan.TypeAt(CartFork.DestinationChunk)) && plan.TypeAt(lapEnd - 1) == 3, "Zoo chunks, then the return chunk");
                    Assert.IsFalse(SectionSpan.ItemFree(plan, lapEnd), "The next lap's mine start has items again");
                }
                // The fork lap's mine start is carts and transitions; the next lap's first walk has items again.
                Assert.Greater(itemsOutside, 0, "Items still appear outside the zoo");
            }
            finally
            {
                RouteSurface.UsePlan(null);
                Object.DestroyImmediate(root);
                LogAssert.ignoreFailingMessages = false;
            }
        }
    }
}

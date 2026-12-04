using System;
using System.Collections.Generic;
using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    public interface IRunnerAnimated { void Preview(float runnerZ); }

    public sealed class ItemPickup : MonoBehaviour
    {
        public ItemKind Kind;
        public bool Taken { get; private set; }
        public void ResetPickup() { Taken = false; }
        public void Evaluate(RunSession run, float previousZ)
        {
            if (Taken || !gameObject.activeSelf || run.Flow.State != GameFlowState.Running || run.Paused) return;
            float z = transform.position.z;
            if (previousZ > z || run.Runner.Z < z) return;
            RouteSurface.Sample(run.Runner.Z, out float x, out _);
            if (Mathf.Abs(run.Runner.WorldLaneOffset + x - transform.position.x) > 1f) return;
            Taken = true; run.Items.Activate(Kind); gameObject.SetActive(false);
        }
        private void Update() { transform.Rotate(0, Time.deltaTime * 120, 0, Space.Self); }
    }

    // The neck/trunk is one continuous mesh from the visible animal to the road.
    public sealed class ZooHazard : MonoBehaviour, IRunnerAnimated
    {
        public bool Giraffe;
        public Transform Moving,Attachment,Head;
        public AnimalReachMesh Reach;
        public ObstacleController[] Hazards;
        // Where the reach starts and finishes moving (metres ahead of the runner), and the height it comes down to (unset: the
        // three-lane pose). The zoo's jumps set these (ZooJumpView).
        public float From=32,To=14,Floor;
        // The elephant stands this far along the path (local z) from where its trunk crosses: the zoo sets it so the head
        // stands between two fence lanterns (ZooJumpView). The trunk bends from the head down to the crossing.
        public float HeadShift {get;private set;}
        private float bodyZ=float.NaN;
        public void ShiftHead(float dz)
        {
            if(Giraffe||Head==null)return;
            var body=Head.parent;if(float.IsNaN(bodyZ))bodyZ=body.localPosition.z;
            var p=body.localPosition;p.z=bodyZ+dz;body.localPosition=p;HeadShift=dz;previous=-1;
        }
        public float Progress {get;private set;}
        private float previous=-1;
        public void Preview(float runnerZ)
        {
            if(Reach==null)return;
            Progress=Mathf.SmoothStep(0,1,Mathf.InverseLerp(From,To,transform.position.z-runnerZ));
            if(Mathf.Abs(Progress-previous)<.00001f)return;previous=Progress;
            var start=transform.InverseTransformPoint(Attachment.position);
            if(Giraffe)
            {
                float g=Floor>0?Floor:.72f;
                var mid=Vector3.Lerp(new Vector3(5.1f,5.1f,0),new Vector3(2.7f,g,0),Progress);
                var tip=Vector3.Lerp(new Vector3(4.7f,7.25f,0),new Vector3(-3.45f,g,0),Progress);
                Reach.Pose(start,Vector3.Lerp(new Vector3(5.4f,3.7f,0),new Vector3(4.7f,5.2f,0),Progress),Vector3.Lerp(new Vector3(5.2f,4.4f,0),new Vector3(3.4f,g,0),Progress),mid,
                    Vector3.Lerp(new Vector3(5.0f,5.8f,0),new Vector3(2,g,0),Progress),Vector3.Lerp(new Vector3(4.9f,6.6f,0),new Vector3(-2.5f,g,0),Progress),tip);
                Head.localPosition=tip;Head.localRotation=Quaternion.Euler(0,-100,Mathf.Lerp(0,8,Progress));
            }
            else
            {
                float g=Floor>0?Floor:.64f;
                var mid=Vector3.Lerp(new Vector3(4.3f,1.8f,0),new Vector3(2.6f,g,0),Progress);
                var tip=Vector3.Lerp(new Vector3(4.7f,1.3f,-.4f),new Vector3(-3.35f,g,0),Progress);
                // Near the head the trunk follows the head's shift; the part on the path lies at the crossing.
                var head=new Vector3(0,0,HeadShift);var loose=head*(1-Progress);mid+=loose;tip+=loose;
                Reach.Pose(start,Vector3.Lerp(new Vector3(4.25f,2.8f,0),new Vector3(4,3.9f,0),Progress)+head,Vector3.Lerp(new Vector3(4.1f,2.2f,0),new Vector3(3.3f,g,0),Progress)+head*(1-Progress*.6f),mid,
                    Vector3.Lerp(new Vector3(4.5f,1.4f,0),new Vector3(1.9f,g,0),Progress)+loose,Vector3.Lerp(new Vector3(4.6f,1.0f,-.3f),new Vector3(-2.9f,g,0),Progress)+loose,tip);
                Moving.localPosition=tip;Moving.localRotation=Quaternion.Euler(0,0,Mathf.Lerp(-30,90,Progress));
            }
        }
    }
    public sealed class ThemedLaneBlock : MonoBehaviour
    {
        public int Theme;
        public ObstacleController Hazard;
    }

    // Places items and zoo animals into walking chunks at runtime, from pools, without touching the authored prefabs.
    public sealed partial class RuntimeContent : ChunkSpawner.IChunkDecorator
    {
        private readonly Transform root;
        private readonly Func<List<ItemKind>> availableItems;
        private readonly float itemChance;
        private readonly Dictionary<ItemKind, Stack<ItemPickup>> itemPool = new Dictionary<ItemKind, Stack<ItemPickup>>();
        private readonly Stack<ZooHazard> giraffes = new Stack<ZooHazard>(), elephants = new Stack<ZooHazard>();
        private readonly Stack<FallenTreeHazard> trees=new Stack<FallenTreeHazard>();
        private readonly Stack<FloorItemController> bananas = new Stack<FloorItemController>();
        private readonly Stack<ThemedLaneBlock>[] blockers = { new Stack<ThemedLaneBlock>(), new Stack<ThemedLaneBlock>(), new Stack<ThemedLaneBlock>() };
        private readonly Dictionary<MongscapeMapChunk, List<Component>> placed = new Dictionary<MongscapeMapChunk, List<Component>>();
        private readonly Stack<List<Component>> placementLists = new Stack<List<Component>>();
        private static readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        public RuntimeContent(Transform parent, Func<List<ItemKind>> items, float chance)
        {
            root = new GameObject("RuntimeContent").transform; root.SetParent(parent, false);
            availableItems = items; itemChance = chance;
            RailForkView.PrewarmMeshes();
            foreach(var chunk in parent.GetComponentsInChildren<MongscapeMapChunk>(true))if(chunk.RouteType==1||chunk.RouteType==2)RailForkView.PrewarmInstance(chunk);
            for (int i = 0; i < 4; i++) { var g = BuildGiraffe(root); g.gameObject.SetActive(false); giraffes.Push(g); var e = BuildElephant(root); e.gameObject.SetActive(false); elephants.Push(e); }
            for(int i=0;i<4;i++){var tree=BuildTree(root);tree.gameObject.SetActive(false);trees.Push(tree);}
            for(int i=0;i<28;i++){var peel=BuildBanana();peel.gameObject.SetActive(false);bananas.Push(peel);}
            for(int theme=0;theme<3;theme++)for(int i=0;i<10;i++){var block=BuildBlock(theme);block.gameObject.SetActive(false);blockers[theme].Push(block);}
        }

        public void Decorate(MongscapeMapChunk chunk, int sequence, int type, System.Random random)
        {
            bool cart = type == 1 || type == 2;
            var list = placementLists.Count > 0 ? placementLists.Pop() : new List<Component>(3); placed[chunk] = list;
            bool expanded=RouteSurface.ActivePlan!=null&&RouteSurface.ActivePlan.Extended;
            bool fork=expanded&&RouteSurface.ActivePlan.IsForkTrackChunk(sequence);
            if(expanded)GroundSurfaceOwner.Prepare(chunk,fork||type==3);
            if(expanded&&!fork)
            {
                if(type==3){list.Add(RouteTransitionView.Attach(chunk));return;}
                list.Add(RouteEnvelopeView.Attach(chunk));
            }
            if(sequence==0)return;
            if(chunk.Layout.Stair)return;
            if (cart)
            {
                if (RouteSurface.ActivePlan != null && RouteSurface.ActivePlan.IsForkTrackChunk(sequence))
                { var junction = RailForkView.Attach(chunk, sequence); list.Add(junction); }
                return;
            }
            // The chunk's seeded layout already switched the authored rows; add its blockers, animal and banana rows.
            float start = chunk.Entry.position.z;
            var layout=chunk.Layout;
            if(layout.Blocked)
            {
                int theme=type==12?2:type==0?0:1;
                foreach(var placement in layout.Blockers)
                {
                    var block=blockers[theme].Count>0?blockers[theme].Pop():BuildBlock(theme);
                    block.transform.position=LanePoint(placement.Lane,start+placement.Z,0);block.transform.SetParent(chunk.transform,true);
                    block.Hazard.ResetPass();block.gameObject.SetActive(true);
                    chunk.DynamicObstacles.Add(block.Hazard);list.Add(block);
                }
            }
            // The zoo keeps no floor items or items (SectionSpan.ItemFree). The skipped ones still take their random draws, so
            // the layouts after the zoo stay the same for a seed.
            bool itemFree=SectionSpan.ItemFree(RouteSurface.ActivePlan,sequence);
            // Zoo animals: one per zoo chunk, across the middle of an otherwise empty chunk. Not in the zoo stay (owner
            // 2026-12-04): there the course's own jumps are the tree, the trunk and the neck (ZooJumpView), judged by ZooChase.
            if (layout.Animal && !itemFree)
            {
                foreach (var h in chunk.Obstacles) h.gameObject.SetActive(false);
                foreach (var h in chunk.ExerciseObstacles) h.gameObject.SetActive(false);
                if (chunk.FloorItems != null) foreach (var h in chunk.FloorItems) h.gameObject.SetActive(false);
                float z = start + ObstacleLayout.CentreZ;
                if (!float.IsNaN(z))
                {
                    if(sequence%3==2)
                    {
                        var tree=trees.Count>0?trees.Pop():BuildTree(root);
                        PlaceEncounter(tree.transform,tree.Hazards,z);tree.Preview(z-40);tree.gameObject.SetActive(true);
                        tree.transform.SetParent(chunk.transform,true);
                        chunk.DynamicObstacles.AddRange(tree.Hazards);chunk.Animated.Add(tree);list.Add(tree);
                    }
                    else
                    {
                        var animal = sequence%3==0 ? Giraffe(z) : Elephant(z);
                        animal.transform.SetParent(chunk.transform, true);
                        chunk.DynamicObstacles.AddRange(animal.Hazards); chunk.Animated.Add(animal); list.Add(animal);
                    }
                }
            }
            // Banana rows at the seam clearance; each spares the chunk's safe lane.
            foreach(var placement in layout.Bananas)
            {
                if(itemFree){random.Next(360);continue;}
                var peel=bananas.Count>0?bananas.Pop():BuildBanana();
                peel.transform.position=LanePoint(placement.Lane,start+placement.Z,.045f);peel.transform.rotation=Quaternion.Euler(0,random.Next(360),0);
                peel.transform.SetParent(chunk.transform,true);peel.ResetItem();peel.gameObject.SetActive(true);
                chunk.DynamicFloorItems.Add(peel);list.Add(peel);
            }
            PlaceStuckMonkey(chunk, sequence, list);
            var kinds = availableItems();
            // A doubled entry (Shield Lv2) also doubles the chance when it is the only item.
            int distinct = 0; for (int i = 0; i < kinds.Count; i++) if (kinds.IndexOf(kinds[i]) == i) distinct++;
            if (kinds.Count > 0 && random.NextDouble() < itemChance * Math.Min(2f, kinds.Count / (float)distinct))
            {
                float z = FreeZ(chunk, start, random, 3f);
                if (!float.IsNaN(z))
                {
                    var kind = kinds[random.Next(kinds.Count)]; int lane = ItemLane(chunk, random.Next(3) - 1);
                    if (itemFree) return;
                    var pickup = Item(kind, z, lane);
                    pickup.transform.SetParent(chunk.transform, true);
                    chunk.Pickups.Add(pickup); list.Add(pickup);
                }
            }
        }

        // Tutorial: one pooled lane block at a fixed spot of a chunk that was already decorated.
        // A pooled banana peel at route z in a lane (the tutorial's banana lesson).
        public FloorItemController PlaceBanana(MongscapeMapChunk chunk, int lane, float z)
        {
            if (!placed.TryGetValue(chunk, out var list)) return null;
            var peel = bananas.Count > 0 ? bananas.Pop() : BuildBanana();
            peel.transform.position = LanePoint(lane, z, .045f); peel.transform.rotation = Quaternion.identity;
            peel.transform.SetParent(chunk.transform, true); peel.ResetItem(); peel.gameObject.SetActive(true);
            chunk.DynamicFloorItems.Add(peel); list.Add(peel);
            return peel;
        }
        public ObstacleController PlaceLaneBlock(MongscapeMapChunk chunk, int lane, float z)
        {
            if (!placed.TryGetValue(chunk, out var list)) return null;
            int theme = chunk.RouteType == 12 ? 2 : RouteSurface.IsMine(chunk.RouteType) ? 0 : 1;
            var block = blockers[theme].Count > 0 ? blockers[theme].Pop() : BuildBlock(theme);
            block.transform.position = LanePoint(lane, z, 0); block.transform.SetParent(chunk.transform, true);
            block.Hazard.ResetPass(); block.gameObject.SetActive(true);
            chunk.DynamicObstacles.Add(block.Hazard); list.Add(block);
            return block.Hazard;
        }

        public void Release(MongscapeMapChunk chunk)
        {
            chunk.GetComponent<GroundSurfaceOwner>()?.Restore();
            chunk.DynamicObstacles.Clear(); chunk.DynamicFloorItems.Clear(); chunk.Pickups.Clear(); chunk.Animated.Clear();
            if (!placed.TryGetValue(chunk, out var list)) return;
            foreach (var item in list)
            {
                if (ReleaseStuckMonkey(item)) continue;
                if (item is RailForkView fork) { fork.Release(); continue; }
                if(item is RouteEnvelopeView envelope){envelope.Release();continue;}
                if(item is RouteTransitionView connection){connection.Release();continue;}
                item.gameObject.SetActive(false); item.transform.SetParent(root, true);
                if (item is ItemPickup pickup) Pool(pickup.Kind).Push(pickup);
                else if (item is ZooHazard animal) {animal.Preview(animal.transform.position.z-40);(animal.Giraffe ? giraffes : elephants).Push(animal);}
                else if(item is FallenTreeHazard tree){tree.Preview(tree.transform.position.z-40);trees.Push(tree);}
                else if(item is FloorItemController peel)bananas.Push(peel);
                else if(item is ThemedLaneBlock block)blockers[block.Theme].Push(block);
            }
            list.Clear(); placementLists.Push(list); placed.Remove(chunk);
        }

        // A z inside the chunk at least `clearance` metres from every active authored hazard.
        private static float FreeZ(MongscapeMapChunk chunk, float start, System.Random random, float clearance)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float z = start + 4f + (float)random.NextDouble() * 16f;
                if (Clear(chunk.Obstacles, z, clearance) && Clear(chunk.ExerciseObstacles, z, clearance) && Clear(chunk.DynamicObstacles, z, clearance)
                    && ClearItems(chunk.FloorItems, z, clearance) && ClearItems(chunk.DynamicFloorItems, z, clearance) && ClearGates(chunk, z, clearance)) return z;
            }
            return float.NaN;
        }
        // Starting from the random lane, the first lane with no single-lane hazard anywhere in the chunk.
        private static int ItemLane(MongscapeMapChunk chunk, int preferred)
        {
            for (int step = 0; step < 3; step++)
            {
                int lane = (preferred + 1 + step) % 3 - 1;
                if (LaneClear(chunk.Obstacles, lane) && LaneClear(chunk.DynamicObstacles, lane)) return lane;
            }
            return preferred;
        }
        private static bool LaneClear(IEnumerable<ObstacleController> hazards, int lane)
        {
            if (hazards == null) return true;
            foreach (var hazard in hazards)
            {
                if (hazard == null || !hazard.gameObject.activeSelf || hazard.FullExerciseRow) continue;
                var p = hazard.transform.position; RouteSurface.Sample(p.z, out float x, out _);
                if (Mathf.RoundToInt((p.x - x) / 2.2f) == lane) return false;
            }
            return true;
        }
        private static bool Clear(IEnumerable<ObstacleController> hazards, float z, float clearance)
        {
            if (hazards == null) return true;
            foreach (var hazard in hazards) if (hazard != null && hazard.gameObject.activeSelf && Mathf.Abs(hazard.transform.position.z - z) < clearance) return false;
            return true;
        }
        private static bool ClearItems(IEnumerable<FloorItemController> items, float z, float clearance)
        {
            if (items == null) return true;
            foreach (var item in items) if (item != null && item.gameObject.activeSelf && Mathf.Abs(item.transform.position.z - z) < clearance) return false;
            return true;
        }
        private static bool ClearGates(MongscapeMapChunk chunk, float z, float clearance)
        {
            if (chunk.Gates != null) foreach (var gate in chunk.Gates) if (gate != null && Mathf.Abs(gate.transform.position.z - z) < clearance + 2f) return false;
            if (chunk.SlideGates != null) foreach (var gate in chunk.SlideGates) if (gate != null && Mathf.Abs(gate.transform.position.z - z) < clearance + 2f) return false;
            return true;
        }

        private static Vector3 LanePoint(int lane, float z, float height)
        {
            RouteSurface.Sample(z, out float x, out float y);
            return new Vector3(lane * 2.2f + x, y + height, z);
        }

        private Stack<ItemPickup> Pool(ItemKind kind) { if (!itemPool.TryGetValue(kind, out var stack)) itemPool[kind] = stack = new Stack<ItemPickup>(); return stack; }
        private ItemPickup Item(ItemKind kind, float z, int lane)
        {
            var stack = Pool(kind);
            var pickup = stack.Count > 0 ? stack.Pop() : BuildItem(kind);
            pickup.transform.position = LanePoint(lane, z, 1.1f); pickup.ResetPickup(); pickup.gameObject.SetActive(true);
            return pickup;
        }
        private ItemPickup BuildItem(ItemKind kind)
        {
            var node = new GameObject("Item_" + kind); node.transform.SetParent(root, false);
            var pickup = node.AddComponent<ItemPickup>(); pickup.Kind = kind;
            Color color = kind == ItemKind.Call ? new Color(1f, .62f, .15f) : new Color(.2f, .6f, 1f);
            Part(PrimitiveType.Sphere, node.transform, Vector3.zero, Vector3.one * .75f, new Color(color.r, color.g, color.b) * .55f + Color.white * .3f);
            if (kind == ItemKind.Call)
            {
                // A small horn: the cone of a loudspeaker and its mouth.
                Part(PrimitiveType.Cylinder, node.transform, new Vector3(-.08f, 0, 0), new Vector3(.18f, .16f, .18f), color, Quaternion.Euler(0, 0, 90));
                Part(PrimitiveType.Cylinder, node.transform, new Vector3(.16f, 0, 0), new Vector3(.42f, .05f, .42f), color, Quaternion.Euler(0, 0, 90));
            }
            else Part(PrimitiveType.Cube, node.transform, Vector3.zero, new Vector3(.42f, .52f, .12f), color);
            return pickup;
        }
        private FloorItemController BuildBanana()
        {
            var node=new GameObject("RandomBananaPeel");node.transform.SetParent(root,false);
            var item=node.AddComponent<FloorItemController>();item.Kind=FloorItemKind.BananaPeel;
            var yellow=new Color(1,.79f,.08f);
            for(int i=0;i<3;i++)
            {
                var arm=new GameObject("Peel").transform;arm.SetParent(node.transform,false);arm.localRotation=Quaternion.Euler(0,i*120,0);
                Part(PrimitiveType.Capsule,arm,new Vector3(0,.08f,.24f),new Vector3(.17f,.27f,.1f),yellow,Quaternion.Euler(65,0,0));
                Part(PrimitiveType.Capsule,arm,new Vector3(0,.07f,.48f),new Vector3(.13f,.19f,.08f),yellow,Quaternion.Euler(105,0,0));
            }
            Part(PrimitiveType.Cylinder,node.transform,new Vector3(0,.18f,0),new Vector3(.09f,.16f,.09f),new Color(.37f,.21f,.055f),Quaternion.Euler(0,0,12));
            CombineParts(node);return item;
        }
        private ThemedLaneBlock BuildBlock(int theme)
        {
            var node=new GameObject(theme==0?"Mine_RockCart_Block":theme==1?"Prison_LockedGate_Block":"Zoo_FeedCage_Block");node.transform.SetParent(root,false);
            var block=node.AddComponent<ThemedLaneBlock>();block.Theme=theme;
            block.Hazard=node.AddComponent<ObstacleController>();block.Hazard.Kind=ObstacleKind.Barrier;block.Hazard.CollisionHalfWidth=1.101f;
            Color metal=new Color(.21f,.25f,.27f),wood=new Color(.37f,.22f,.11f),yellow=new Color(.87f,.62f,.1f);
            var closure=Part(PrimitiveType.Cube,node.transform,new Vector3(0,1.7f,.38f),new Vector3(2.18f,3.4f,.35f),theme==0?wood:theme==1?metal:new Color(.18f,.32f,.17f));
            closure.name="SolidLaneClosure";
            for(int diagonal=-1;diagonal<=1;diagonal+=2)
                Part(PrimitiveType.Cube,node.transform,new Vector3(0,1.7f,-.3f),new Vector3(.18f,2.8f,.12f),yellow,Quaternion.Euler(0,0,diagonal*39));
            if(theme==0)
            {
                Part(PrimitiveType.Cube,node.transform,new Vector3(0,.85f,0),new Vector3(2,1.1f,1.65f),wood);
                for(int i=0;i<6;i++)Part(PrimitiveType.Sphere,node.transform,new Vector3((i%2-.5f)*.9f,1.6f+i/2*.43f,(i%3-1)*.4f),new Vector3(1.15f,1.15f,1.05f),new Color(.27f,.26f,.23f));
                for(int i=-1;i<=1;i+=2)Part(PrimitiveType.Cylinder,node.transform,new Vector3(i*.8f,.35f,0),new Vector3(.6f,.88f,.6f),metal,Quaternion.Euler(0,0,90));
            }
            else
            {
                Color frame=theme==1?metal:new Color(.19f,.38f,.18f);
                for(int side=-1;side<=1;side+=2)Part(PrimitiveType.Cube,node.transform,new Vector3(side*.98f,1.65f,0),new Vector3(.15f,3.3f,.3f),frame);
                for(int i=0;i<7;i++)Part(PrimitiveType.Cylinder,node.transform,new Vector3(-.84f+i*.28f,1.65f,0),new Vector3(.075f,1.6f,.075f),metal);
                Part(PrimitiveType.Cube,node.transform,new Vector3(0,3.2f,0),new Vector3(2.1f,.2f,.4f),frame);
                Part(PrimitiveType.Cube,node.transform,new Vector3(0,1.7f,-.12f),new Vector3(1.9f,.32f,.12f),yellow);
                if(theme==1)Part(PrimitiveType.Cube,node.transform,new Vector3(0,1.5f,-.25f),new Vector3(.3f,.45f,.22f),wood);
                else
                {
                    Part(PrimitiveType.Cube,node.transform,new Vector3(0,.22f,0),new Vector3(2.1f,.3f,1.6f),frame);
                    for(int i=0;i<3;i++)Part(PrimitiveType.Capsule,node.transform,new Vector3((i-1)*.55f,.85f,.35f),new Vector3(.65f,.65f,.7f),new Color(.67f,.61f,.26f));
                }
            }
            CombineParts(node);return block;
        }
        // Merge same-material primitives once when a pooled object is created, rather than drawing each piece.
        private static void CombineParts(GameObject node)
        {
            var groups=new Dictionary<Material,List<CombineInstance>>();
            foreach(var filter in node.GetComponentsInChildren<MeshFilter>())
            {
                var renderer=filter.GetComponent<MeshRenderer>();if(renderer==null)continue;
                var material=renderer.sharedMaterial;if(!groups.TryGetValue(material,out var list))groups[material]=list=new List<CombineInstance>();
                list.Add(new CombineInstance{mesh=filter.sharedMesh,transform=node.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix});
                renderer.enabled=false;
            }
            foreach(var pair in groups)
            {
                var part=new GameObject("BatchedVisual");part.transform.SetParent(node.transform,false);
                var mesh=new Mesh{name=node.name+"_batched"};mesh.CombineMeshes(pair.Value.ToArray(),true,true);
                part.AddComponent<MeshFilter>().sharedMesh=mesh;part.AddComponent<MeshRenderer>().sharedMaterial=pair.Key;
            }
        }

        private ZooHazard Giraffe(float z)
        {
            var animal=giraffes.Count>0?giraffes.Pop():BuildGiraffe(root);PlaceEncounter(animal.transform,animal.Hazards,z);
            animal.Preview(z-40);animal.gameObject.SetActive(true);return animal;
        }
        private ZooHazard Elephant(float z)
        {
            var animal=elephants.Count>0?elephants.Pop():BuildElephant(root);PlaceEncounter(animal.transform,animal.Hazards,z);
            animal.Preview(z-40);animal.gameObject.SetActive(true);return animal;
        }
        private static void PlaceEncounter(Transform encounter,ObstacleController[] hazards,float z)
        {
            RouteSurface.Sample(z,out float x,out float y);encounter.SetPositionAndRotation(new Vector3(x,y,z),Quaternion.identity);
            for(int i=0;i<hazards.Length;i++)
            {
                hazards[i].transform.position=new Vector3((i-1)*2.2f+x,y,z);
                hazards[i].FullExerciseRow=true;hazards[i].ResetPass();hazards[i].gameObject.SetActive(true);
            }
        }
        private static ObstacleController[] Hazards(Transform parent, ObstacleKind kind, int count)
        {
            var result = new ObstacleController[count];
            for (int i = 0; i < count; i++)
            {
                var hazard = new GameObject("Hazard_" + kind + "_" + i).AddComponent<ObstacleController>();
                hazard.transform.SetParent(parent, false); hazard.Kind = kind; result[i] = hazard;
            }
            return result;
        }
        private static Transform Part(PrimitiveType shape, Transform parent, Vector3 position, Vector3 scale, Color color, Quaternion? rotation = null)
        {
            var part = GameObject.CreatePrimitive(shape);
            var collider = part.GetComponent<Collider>(); if (collider != null) UnityEngine.Object.Destroy(collider);
            part.transform.SetParent(parent, false); part.transform.localPosition = position; part.transform.localScale = scale;
            part.transform.localRotation = rotation ?? Quaternion.identity;
            part.GetComponent<Renderer>().sharedMaterial = Material(color);
            return part.transform;
        }
        private static Material Material(Color color)
        {
            if (materials.TryGetValue(color, out var material) && material != null) return material;
            var shader = RuntimeShader.Find(RuntimeShader.Lit, "Standard");
            material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .25f);
            materials[color] = material; return material;
        }
    }
}

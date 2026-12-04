using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    public sealed class MongscapeMapChunk : MonoBehaviour
    {
        public RailForkView ForkView {get;set;}
        public const float Length = 24f;
        public string AssetId;
        public int RouteType;
        public Transform Entry, Exit;
        public ObstacleController[] Obstacles;
        public ObstacleController[] ExerciseObstacles = new ObstacleController[0];
        public DescendingGate[] Gates;
        public FloorItemController[] FloorItems;
        public CartRailGap[] RailGaps;
        public ClosingSlideGate[] SlideGates;
        public int Sequence { get; private set; }
        public void PlaceOnRoute(int sequence)
        {
            Sequence = sequence;
            var plan = RouteSurface.ActivePlan;
            var entry = Entry.localPosition; var exit = Exit.localPosition;
            entry.x = exit.x = 0;
            if (plan != null && plan.IsForkTrackChunk(sequence))
            {
                float origin = plan.CycleOffset(sequence);
                entry.x = plan.SelectedForkOffset(sequence * Length) - origin;
                exit.x = plan.SelectedForkOffset((sequence + 1) * Length - .001f) - origin;
            }
            Entry.localPosition = entry; Exit.localPosition = exit;
            RouteSurface.Sample(sequence * Length, out float x, out _);
            transform.position += new Vector3(x, RouteSurface.BaseHeight(sequence), sequence * Length) - Entry.position;
        }
        // Runtime additions placed by the decorator; not part of the authored prefab.
        public readonly System.Collections.Generic.List<ObstacleController> DynamicObstacles = new System.Collections.Generic.List<ObstacleController>();
        public readonly System.Collections.Generic.List<FloorItemController> DynamicFloorItems = new System.Collections.Generic.List<FloorItemController>();
        public readonly System.Collections.Generic.List<ItemPickup> Pickups = new System.Collections.Generic.List<ItemPickup>();
        public readonly System.Collections.Generic.List<IRunnerAnimated> Animated = new System.Collections.Generic.List<IRunnerAnimated>();
        // This run's hazard plan for the chunk; kept with the pooled chunk so the decorator reads the same result.
        public readonly ObstacleLayout Layout = new ObstacleLayout();
        private System.Collections.Generic.List<ObstacleSlot> slots;
        private System.Collections.Generic.List<LanePlacement> floorSlots;
        // Authored hazards as Domain slots: lane obstacles, then the full exercise rows. Measured once per pooled chunk.
        private void DescribeSlots()
        {
            if(slots!=null)return;
            slots=new System.Collections.Generic.List<ObstacleSlot>(12);floorSlots=new System.Collections.Generic.List<LanePlacement>(2);
            for(int i=0;i<Obstacles.Length;i++)
                slots.Add(new ObstacleSlot(Obstacles[i].Kind,i%3-1,LocalZ(Obstacles[i].transform),false));
            exerciseHome=new Vector3[ExerciseObstacles!=null?ExerciseObstacles.Length:0];
            if(ExerciseObstacles!=null)for(int i=0;i<ExerciseObstacles.Length;i++)
            {
                slots.Add(new ObstacleSlot(ExerciseObstacles[i].Kind,i%3-1,LocalZ(ExerciseObstacles[i].transform),true));
                var socket=ExerciseObstacles[i].transform.parent;if(socket!=null)exerciseHome[i]=socket.localPosition;
            }
            if(FloorItems!=null)foreach(var item in FloorItems)
            {
                var p=transform.InverseTransformPoint(item.transform.position);
                floorSlots.Add(new LanePlacement(Mathf.Clamp(Mathf.RoundToInt((p.x-RouteSurface.LocalX(RouteType,p.z))/2.2f),-1,1),p.z));
            }
        }
        private float LocalZ(Transform item)=>transform.InverseTransformPoint(item.position).z;
        // Authored socket positions of the exercise rows; a pooled chunk returns to them unless the layout moves the row.
        private Vector3[] exerciseHome;
        private void PlaceExercise(int i)
        {
            var socket=ExerciseObstacles[i].transform.parent;if(socket==null||socket==transform)return;
            int slot=Obstacles.Length+i;float from=slots[slot].Z,to=Layout.ZOf(slot);
            var p=exerciseHome[i];
            // Follow the route's curve and height at the new spot.
            if(Mathf.Abs(to-from)>.001f)p+=new Vector3(RouteSurface.LocalX(RouteType,to)-RouteSurface.LocalX(RouteType,from),RouteSurface.LocalHeight(RouteType,to)-RouteSurface.LocalHeight(RouteType,from),to-from);
            socket.localPosition=p;
        }
        public void Prepare(int sequence, HazardOdds odds, System.Random random, HazardPacer pacer = null, float speed = 0)
        {
            DescribeSlots();
            var plan=RouteSurface.ActivePlan;
            bool fork=plan!=null&&(plan.IsForkChunk(sequence)||plan.IsForkTrackChunk(sequence));
            // The first cart chunk after walking is where the cart is boarded.
            bool boarding=sequence<=0||plan!=null&&!ObstacleLayout.IsCart(plan.TypeAt(sequence-1));
            // A calm opening cart is planned like a fork chunk: both rails stay whole.
            bool calm=plan!=null&&plan.CalmCart(sequence);
            MineRescuePlan.At(plan,sequence,out int rescueSide);
            Layout.Plan(random,RouteType,sequence,slots,floorSlots,odds,plan!=null&&plan.Extended,fork||calm,boarding,pacer,speed,MapCourse.Mix(MapCourse.KindAt(plan,sequence)),rescueSide);
            // The prison branch has no hazards: its stairs, cell doors and searchlight are the exercise.
            if(PrisonCourse.BranchIndex(plan,sequence)>=0)Layout.ClearHazards();
            if(Gates!=null) foreach(var gate in Gates) gate.ResetGate();
            if(SlideGates!=null)foreach(var gate in SlideGates)gate.ResetGate();
            if(FloorItems!=null)for(int i=0;i<FloorItems.Length;i++){FloorItems[i].ResetItem();FloorItems[i].gameObject.SetActive(Layout.FloorItems[i]);}
            // Fork tracks hide the bridge for the three-way junction; their rail pieces go with it.
            bool junction=plan!=null&&plan.IsForkTrackChunk(sequence);
            if(RailGaps!=null)for(int i=0;i<RailGaps.Length;i++)
            {
                RailGaps[i].Configure(i<Layout.RailGaps.Length?Layout.RailGaps[i]:0);
                if(RailGaps[i].Pieces!=null)RailGaps[i].Pieces.gameObject.SetActive(!junction);
            }
            for (int i = 0; i < Obstacles.Length; i++)
            {
                Obstacles[i].ResetPass();Obstacles[i].FullExerciseRow=slots[i].FullRow;Obstacles[i].gameObject.SetActive(Layout.Slots[i]);
            }
            if(ExerciseObstacles!=null)for(int i=0;i<ExerciseObstacles.Length;i++)
            {
                var obstacle=ExerciseObstacles[i];
                PlaceExercise(i);
                obstacle.ResetPass();obstacle.FullExerciseRow=true;obstacle.gameObject.SetActive(Layout.Slots[Obstacles.Length+i]);
            }
        }
        // Zoo branch (plan 1-2b): the song lays the notes, so the chunk keeps only its scenery: no hazards, floor items or items.
        public void ClearForZoo()
        {
            foreach (var o in Obstacles) if (o != null) o.gameObject.SetActive(false);
            if (ExerciseObstacles != null) foreach (var o in ExerciseObstacles) if (o != null) o.gameObject.SetActive(false);
            if (FloorItems != null) foreach (var f in FloorItems) if (f != null) f.gameObject.SetActive(false);
            foreach (var o in DynamicObstacles) if (o != null) o.gameObject.SetActive(false);
            foreach (var f in DynamicFloorItems) if (f != null) f.gameObject.SetActive(false);
            foreach (var h in GetComponentsInChildren<ZooHazard>(true)) h.gameObject.SetActive(false);
            foreach (var t in GetComponentsInChildren<FallenTreeHazard>(true)) t.gameObject.SetActive(false);
            // Items too (the decorator already skips them here; this keeps any that were placed out of sight and unpickable).
            foreach (var p in Pickups) if (p != null) p.gameObject.SetActive(false);
        }
        public void AnimateGates(float runnerZ)
        {
            if(Gates!=null) foreach(var gate in Gates) if(gate.gameObject.activeInHierarchy) gate.Preview(runnerZ);
            if(SlideGates!=null)foreach(var gate in SlideGates)if(gate.gameObject.activeInHierarchy)gate.Preview(runnerZ);
            foreach(var item in Animated)item.Preview(runnerZ);
        }
    }
}

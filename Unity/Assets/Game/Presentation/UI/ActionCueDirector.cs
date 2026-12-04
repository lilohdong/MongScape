using System.Collections.Generic;
using Mongscape.Domain;
using Mongscape.Presentation.Map;
using UnityEngine;

namespace Mongscape.Presentation
{
    // The short action cue at the bottom of the run screen (owner 2026-12-01): it shows only when an action is needed, about
    // a second before, then turns green and goes as soon as the action is done, or goes 0.3 s after it is missed. One at a
    // time, the nearest. It finds what is coming on the course and how each one ends; ActionCueTrack decides what shows and
    // RunHudView draws it.
    //
    // Other maps use it by adding a source to Find (what is due, with a CueKey and a CueAction) and the same key to Status
    // (done, missed or still waiting). See docs/ACTION_CUES.md.
    public sealed class ActionCueDirector
    {
        public readonly ActionCueTrack Track = new ActionCueTrack();
        // The zoo song (set by the bootstrap); null outside a game.
        public ZooChase Zoo;
        // Review captures only (DevTools): show this cue regardless of the course.
        public static CueAction? Preview; public static PlayStyle? PreviewStyle; public static CuePhase PreviewPhase = CuePhase.Showing;
        public PlayStyle Style { get; private set; }
        private int lane, kneeSteps;
        private bool airAtShow;
        private float shownAt;
        // A cue still waiting after this long goes as missed (a target the finder lost track of).
        public const float MaxSeconds = 8f;

        // The tutorial uses this same cue (tutorial fix 2, review 1-4), set each frame by the bootstrap from TutorialDirector:
        //   TutorialPicture: a move its demo monkey has no clip for (TutorialScript.Picture), shown large (review 1-6, 1-7);
        //   TutorialCue: a lesson the course finder cannot see (the zoo practice, the rescue stop, the keys after three misses);
        //   TutorialLarge: the keys after three misses show their key cap large (review 3-8);
        //   TutorialQuiet: nothing while "다시!", the warning picture or the chapter's end screen is up.
        public CueAction? TutorialPicture, TutorialCue;
        public bool TutorialLarge, TutorialQuiet;
        private CueAction? Override => TutorialPicture ?? TutorialCue;
        public bool Large => !Preview.HasValue && (TutorialPicture.HasValue || TutorialLarge);
        public bool Visible => Preview.HasValue || !TutorialQuiet && (Override.HasValue || Track.Visible);
        public CueAction Action => Preview ?? Override ?? Track.Action;
        public CuePhase Phase => Preview.HasValue ? PreviewPhase : Override.HasValue ? CuePhase.Showing : Track.Phase;
        public float Alpha(float now) => Preview.HasValue || Override.HasValue ? 1f : Track.Alpha(now);

        public void Reset() { Track.Clear(); }

        public void Tick(RunSession session, ChunkSpawner map, PlayStyle style, bool blocked, float now)
        {
            Style = PreviewStyle ?? style;
            // Nothing while paused, while the tutorial keeps the screen quiet, without the run or while the tracking-lost screen
            // asks the player to come back into view.
            if (blocked || session == null || session.Paused || session.IsTutorial && TutorialQuiet || session.Flow.State != GameFlowState.Running) { Track.Clear(); return; }
            var current = Track.Phase == CuePhase.Showing ? Status(session, Track.Key, Track.Action) : CueStatus.Pending;
            if (Track.Phase == CuePhase.Showing && current == CueStatus.Pending && now - shownAt > MaxSeconds) current = CueStatus.Missed;
            bool has = Find(session, map, style, out var key, out var action);
            var before = Track.Key; var phase = Track.Phase;
            Track.Tick(now, current, has, key, action);
            // The result's 순발력: seconds from '점프!' to the jump, for obstacles and ankle beams (done the moment the runner leaves
            // the ground; a zoo fence is done only when judged). A jump already in the air when the cue came is no sample.
            if (phase == CuePhase.Showing && Track.Phase == CuePhase.Done && Track.Action == CueAction.Jump && !airAtShow && !session.IsTutorial
                && (Track.Key.Source is ObstacleController || Track.Key.Source is LaserBeam[]))
                session.Body.Jump(now - shownAt);
            if (Track.Phase == CuePhase.Showing && (phase != CuePhase.Showing || !before.Equals(Track.Key)))
            {
                // What the player was doing when the cue came: a lane change or a new knee step after it is the answer.
                shownAt = now; lane = session.Runner.Lane; kneeSteps = session.Runner.KneeSteps; airAtShow = session.Runner.Y > .01f;
            }
        }

        // The nearest target due now.
        public bool Find(RunSession session, ChunkSpawner map, PlayStyle style, out CueKey key, out CueAction action)
        {
            key = default; action = default;
            float nearest = float.MaxValue;
            var runner = session.Runner;
            float speed = Mathf.Max(1f, session.CurrentSpeed > 0 ? session.CurrentSpeed : session.TargetSpeed);
            float lead = ActionCueTrack.LeadSeconds + ActionTiming.Lead(style);
            var plan = RouteSurface.ActivePlan;

            // Prison: hide at the cell door before the searchlight comes round.
            var prison = session.Prison;
            if (prison.Phase == PrisonPhase.Hold && prison.HoldClock >= prison.Lead - ActionCueTrack.LeadSeconds && !prison.Hidden && prison.Set >= 0)
                Take(new CueKey(prison, prison.Visit * 10 + prison.Set), CueAction.Hide, 0f, ref nearest, ref key, ref action);
            // Prison laser corridor: the next beam ahead (jump the ankle beam, duck the chest pair, step out of the sweep's
            // way when it would touch), with the obstacles' timing.
            Lasers(session, style, speed, lead, ref nearest, ref key, ref action);

            // Zoo: fences (jump) and bars (arms up), from where acting on the cue still counts.
            if (Zoo != null && Zoo.Judging && !Zoo.Practice)
            {
                for (int i = 0; i < Zoo.Obstacles.Count; i++)
                {
                    if (Zoo.IsJudged(i)) continue;
                    var o = Zoo.Obstacles[i];
                    float ahead = o.Distance - Zoo.Distance;
                    if (ahead < -ZooChase.Behind) continue;
                    float window = (o.Kind == ZooNoteKind.ArmsUp ? ZooChase.ArmsUpAhead : ZooChase.Ahead) + speed * ActionTiming.Lead(style);
                    if (ahead > window) break;
                    Take(new CueKey(Zoo, i), o.Kind == ZooNoteKind.ArmsUp ? CueAction.ArmsUp : CueAction.Jump, Mathf.Max(0, ahead), ref nearest, ref key, ref action);
                    break;
                }
                // A monkey cage by the fence: reach toward its side from a little before the reach starts to count.
                var rescue = Zoo.Rescue;
                for (int i = 0; i < rescue.Cages.Count; i++)
                {
                    if (rescue.IsJudged(i)) continue;
                    float ahead = rescue.Cages[i].Distance - Zoo.Distance;
                    if (ahead < 0) continue;
                    if (ahead > speed * (ZooRescueJudge.WindowSeconds + .3f)) break;
                    Take(new CueKey(Zoo, CageKey + i), rescue.Cages[i].Side < 0 ? CueAction.ReachLeft : CueAction.ReachRight, ahead, ref nearest, ref key, ref action);
                    break;
                }
            }

            if (runner.Riding)
            {
                // The cart fork: lean to pick a rail while its window is open.
                if (plan != null && plan.Extended && !plan.ForkLocked(runner.Z) && (plan.ForkWindow(runner.Z) || plan.ForkWindow(runner.Z + speed * lead)))
                    Take(new CueKey(plan, plan.CycleAt(RouteSurface.SequenceAt(runner.Z))), CueAction.Fork, plan.ForkWindow(runner.Z) ? 0f : speed * lead, ref nearest, ref key, ref action);
                // Broken rails: lean away from the missing side.
                if (map != null)
                    foreach (var active in map.Active)
                        foreach (var gap in active.Chunk.RailGaps ?? NoGaps)
                        {
                            if (gap == null || !gap.gameObject.activeInHierarchy || gap.Passed) continue;
                            float d = gap.transform.position.z - runner.Z;
                            if (d < 0 || d > speed * lead) continue;
                            Take(new CueKey(gap, Place(gap.transform.position.z)), gap.RequiredLean < 0 ? CueAction.LeanLeft : CueAction.LeanRight, d, ref nearest, ref key, ref action);
                        }
                return !key.IsEmpty;
            }

            // A wall monkey in the runner's lane: reach toward its wall.
            if (plan != null)
            {
                int here = RouteSurface.SequenceAt(runner.Z);
                for (int s = here; s <= here + 1; s++)
                {
                    if (!MineRescuePlan.At(plan, s, out int side) || runner.Lane != side) continue;
                    float d = MineRescuePlan.RouteZ(s) - runner.Z;
                    if (d < 0 || d > speed * (MineRescueJudge.WindowSeconds + .3f)) continue;
                    Take(new CueKey(plan, -1 - s), side < 0 ? CueAction.ReachLeft : CueAction.ReachRight, d, ref nearest, ref key, ref action);
                }
            }
            if (map == null) return !key.IsEmpty;
            foreach (var active in map.Active)
            {
                var chunk = active.Chunk;
                if (chunk == null || !chunk.gameObject.activeSelf) continue;
                // Stairs: knees (or elbows, or W) from the foot of the flight.
                if (RouteSurface.IsStair(RouteSurface.TypeAt(chunk.Sequence)))
                {
                    float start = chunk.Sequence * RouteSurface.Length;
                    if (runner.Z < start + StairJudge.From + 1f)
                    {
                        float d = Mathf.Max(0f, start - runner.Z);
                        if (d <= speed * ActionCueTrack.LeadSeconds) Take(new CueKey(chunk, chunk.Sequence), CueAction.Knees, d, ref nearest, ref key, ref action);
                    }
                }
                Obstacles(session, chunk.Obstacles, style, speed, lead, ref nearest, ref key, ref action);
                Obstacles(session, chunk.ExerciseObstacles, style, speed, lead, ref nearest, ref key, ref action);
                Obstacles(session, chunk.DynamicObstacles, style, speed, lead, ref nearest, ref key, ref action);
            }
            return !key.IsEmpty;
        }

        // Zoo cue keys at and past this index are the cages (CageKey + cage index), below it the fences and bars.
        private const int CageKey = 10000;
        private static readonly CartRailGap[] NoGaps = new CartRailGap[0];
        // Pooled pieces come back further along the course: their place (in decimetres) keeps each visit its own key.
        internal static int Place(float z) => Mathf.RoundToInt(z * 10f);
        private static void Take(CueKey k, CueAction a, float d, ref float nearest, ref CueKey key, ref CueAction action)
        {
            if (d >= nearest) return;
            nearest = d; key = k; action = a;
        }

        // Obstacles in the runner's way: jumps and crouches when their timing is due (ActionTiming), a side step from about
        // a second ahead. A jump or crouch not yet due hides farther cues behind it (the nearest decides).
        private static void Obstacles(RunSession session, IList<ObstacleController> hazards, PlayStyle style, float speed, float lead, ref float nearest, ref CueKey key, ref CueAction action)
        {
            if (hazards == null) return;
            for (int i = 0; i < hazards.Count; i++)
            {
                var hazard = hazards[i];
                if (hazard == null || !hazard.gameObject.activeSelf || hazard.Passed) continue;
                float d = hazard.transform.position.z - session.Runner.Z;
                if (d < 0 || d > speed * lead || d >= nearest) continue;
                if (!InPath(session, hazard)) continue;
                var kind = ActionCuePresenter.ActionOf(hazard);
                var cue = kind == ActionCuePresenter.CueAction.Jump ? CueAction.Jump : kind == ActionCuePresenter.CueAction.Crouch ? CueAction.Crouch : CueAction.Side;
                if (cue == CueAction.Side && session.Runner.OneLane) continue;
                bool due = cue == CueAction.Side || ActionCuePresenter.CueDue(session, style, kind, d);
                if (!due) { nearest = d; key = default; continue; }
                Take(new CueKey(hazard, Place(hazard.transform.position.z)), cue, d, ref nearest, ref key, ref action);
            }
        }
        // Where the runner is in a laser corridor (metres, -1 outside one) and that corridor's set.
        private static float CorridorZ(RunSession session, out int set)
        {
            int sequence = RouteSurface.SequenceAt(session.Runner.Z);
            return PrisonCourse.CorridorZ(PrisonCourse.BranchIndex(RouteSurface.ActivePlan, sequence), session.Runner.Z - sequence * RouteSurface.Length, out set);
        }
        // The key of a beam: the visit's beam list (a fixed array) and set * 10 + beam.
        private static void Lasers(RunSession session, PlayStyle style, float speed, float lead, ref float nearest, ref CueKey key, ref CueAction action)
        {
            var runner = session.Runner;
            float z = CorridorZ(session, out int set);
            if (z < 0f || runner.Stumbling) return;
            var beams = session.Prison.Lasers;
            for (int i = 0; i < beams.Length; i++)
            {
                float d = beams[i].Z - z;
                if (d < 0f) continue;
                if (d > speed * lead || d >= nearest) return;
                var beam = beams[i];
                CueAction cue; ActionCuePresenter.CueAction kind;
                if (beam.Kind == LaserKind.Ankle) { cue = CueAction.Jump; kind = ActionCuePresenter.CueAction.Jump; }
                else if (beam.Kind == LaserKind.Chest) { cue = CueAction.Crouch; kind = ActionCuePresenter.CueAction.Crouch; }
                else
                {
                    // The sweep only asks for a step when it would be where the runner is at the crossing.
                    if (!PrisonLasers.Touches(beam, false, false, runner.X, session.Elapsed + d / speed)) return;
                    cue = CueAction.Side; kind = ActionCuePresenter.CueAction.Lane;
                }
                if (cue != CueAction.Side && !ActionCuePresenter.CueDue(session, style, kind, d)) { nearest = d; key = default; return; }
                Take(new CueKey(beams, set * 10 + i), cue, d, ref nearest, ref key, ref action);
                return;
            }
        }
        internal static bool InPath(RunSession session, ObstacleController hazard)
        {
            if (hazard.FullExerciseRow) return true;
            RouteSurface.Sample(hazard.transform.position.z, out float offset, out _);
            return Mathf.Abs(session.Runner.Lane * session.Config.LaneSpacing + offset - hazard.transform.position.x) <= .95f;
        }

        // How the shown cue's target is doing: done the moment the action is seen, missed once the target is behind or gone.
        public CueStatus Status(RunSession session, CueKey key, CueAction action)
        {
            var runner = session.Runner;
            switch (key.Source)
            {
                case ObstacleController hazard:
                    if (action == CueAction.Jump && runner.Y > .01f || action == CueAction.Crouch && runner.Crouching || action == CueAction.Side && !InPath(session, hazard)) return CueStatus.Done;
                    return hazard == null || !hazard.gameObject.activeSelf || hazard.Passed ? CueStatus.Missed : CueStatus.Pending;
                case CartRailGap gap:
                    if (runner.CartLean * gap.RequiredLean >= .55f) return CueStatus.Done;
                    return gap == null || !gap.gameObject.activeInHierarchy || gap.Passed || !runner.Riding ? CueStatus.Missed : CueStatus.Pending;
                case MongscapeMapChunk chunk:
                {
                    if (runner.KneeSteps > kneeSteps) return CueStatus.Done;
                    float start = key.Index * RouteSurface.Length;
                    return chunk == null || chunk.Sequence != key.Index || !chunk.gameObject.activeSelf || runner.Z >= start + StairJudge.From + 1f ? CueStatus.Missed : CueStatus.Pending;
                }
                case ZooChase zoo:
                    if (key.Index >= CageKey)
                    {
                        int cage = key.Index - CageKey;
                        return zoo.Rescue.WasRescued(cage) ? CueStatus.Done : zoo.Rescue.IsJudged(cage) || !zoo.Judging ? CueStatus.Missed : CueStatus.Pending;
                    }
                    return zoo.WasHit(key.Index) ? CueStatus.Done : zoo.IsJudged(key.Index) || !zoo.Judging ? CueStatus.Missed : CueStatus.Pending;
                case PrisonCourse prison:
                    if (prison.Hidden) return CueStatus.Done;
                    int set = key.Index % 10;
                    return prison.Phase != PrisonPhase.Hold || prison.Set != set || prison.Spotted[set] ? CueStatus.Missed : CueStatus.Pending;
                case LaserBeam[] beams:
                {
                    // Done on the move (a jump, a duck, a lane change); missed once the beam is behind or the runner staggered.
                    if (action == CueAction.Jump && runner.Y > .01f || action == CueAction.Crouch && runner.Crouching || action == CueAction.Side && runner.Lane != lane) return CueStatus.Done;
                    int beam = key.Index % 10;
                    float z = CorridorZ(session, out int corridorSet);
                    return z < 0f || corridorSet != key.Index / 10 || beam >= beams.Length || z > beams[beam].Z || runner.Stumbling ? CueStatus.Missed : CueStatus.Pending;
                }
                case RoutePlan plan:
                    if (action == CueAction.Fork)
                    {
                        // Done the moment the lean locks a rail (it goes at once, exhibition 2026-12-03); the default rail at
                        // Decision (nobody leaned) is a miss.
                        if (plan.ForkLocked(runner.Z)) return plan.LockedEarly(RouteSurface.SequenceAt(runner.Z)) ? CueStatus.Done : CueStatus.Missed;
                        return !runner.Riding ? CueStatus.Missed : CueStatus.Pending;
                    }
                    else
                    {
                        // A wall monkey (Index -1 - sequence).
                        int sequence = -1 - key.Index; int side = action == CueAction.ReachLeft ? -1 : 1;
                        if (runner.Lane == side && session.MineRescue.Reaching(side)) return CueStatus.Done;
                        return runner.Z >= MineRescuePlan.RouteZ(sequence) || runner.Lane != side ? CueStatus.Missed : CueStatus.Pending;
                    }
                default: return CueStatus.Missed;
            }
        }
    }
}

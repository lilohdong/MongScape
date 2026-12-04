using System.Collections.Generic;
using Mongscape.Domain;
using Mongscape.Presentation.Map;
using UnityEngine;

namespace Mongscape.Presentation
{
    // Watches the course for the result's body axes (owner 2026-12-04) and writes them into the run's BodyLog:
    //   민첩성: a side obstacle (one to step around) whose lane the runner stood in when it came into sight. The seconds still
    //     left before it when the runner got out of its way are the sample (a hit is 0). Obstacles the runner never had to
    //     move for are not samples, and moving early, before the cue, scores well.
    //   집중력: every obstacle the runner met (in the runner's way at some point once in sight, or run into) and whether it
    //     was avoided; the zoo's fences and bars too.
    public sealed class BodyStatsObserver
    {
        // Where an obstacle is taken to come into sight (metres ahead).
        public const float SightMetres = 30f;
        private sealed class Watch { public ObstacleController Hazard; public bool Met, Counted, Side, SideDone; }
        private readonly Dictionary<CueKey, Watch> watched = new Dictionary<CueKey, Watch>();
        private readonly List<CueKey> gone = new List<CueKey>();
        private readonly HashSet<int> zooCounted = new HashSet<int>();

        public void Reset() { watched.Clear(); zooCounted.Clear(); }

        public void Tick(RunSession session, ChunkSpawner map, ZooChase zoo)
        {
            if (session == null || session.IsTutorial || session.Paused || session.Flow.State != GameFlowState.Running) return;
            var log = session.Body;
            float speed = Mathf.Max(1f, session.CurrentSpeed > 0 ? session.CurrentSpeed : session.TargetSpeed);
            if (map != null)
                foreach (var active in map.Active)
                {
                    var chunk = active.Chunk;
                    if (chunk == null || !chunk.gameObject.activeSelf) continue;
                    See(session, log, chunk.Obstacles, speed);
                    See(session, log, chunk.ExerciseObstacles, speed);
                    See(session, log, chunk.DynamicObstacles, speed);
                }
            gone.Clear();
            foreach (var pair in watched)
            {
                var w = pair.Value; var hazard = w.Hazard;
                bool alive = hazard != null && hazard.gameObject.activeSelf && ActionCueDirector.Place(hazard.transform.position.z) == pair.Key.Index;
                if (alive && !hazard.Passed) continue;
                bool hit = alive && hazard.Hit;
                if (w.Side && !w.SideDone) log.SideMargin(0f);
                if (!w.Counted && (w.Met || hit) && alive) log.Obstacle(!hit);
                gone.Add(pair.Key);
            }
            foreach (var key in gone) watched.Remove(key);
            Zoo(log, zoo);
        }

        private void See(RunSession session, BodyLog log, IList<ObstacleController> hazards, float speed)
        {
            if (hazards == null) return;
            var runner = session.Runner;
            for (int i = 0; i < hazards.Count; i++)
            {
                var hazard = hazards[i];
                if (hazard == null || !hazard.gameObject.activeSelf || hazard.Passed) continue;
                float d = hazard.transform.position.z - runner.Z;
                if (d < 0 || d > SightMetres) continue;
                var key = new CueKey(hazard, ActionCueDirector.Place(hazard.transform.position.z));
                bool inPath = ActionCueDirector.InPath(session, hazard);
                if (!watched.TryGetValue(key, out var w))
                {
                    w = new Watch { Hazard = hazard };
                    // A side obstacle in the runner's lane when it came into sight asks for a move (on foot, with lanes).
                    w.Side = inPath && !runner.Riding && !runner.OneLane && ActionCuePresenter.ActionOf(hazard) == ActionCuePresenter.CueAction.Lane;
                    watched.Add(key, w);
                }
                if (inPath) w.Met = true;
                if (w.Side && !w.SideDone && !inPath) { w.SideDone = true; log.SideMargin(d / speed); }
            }
        }

        // The zoo song's fences and bars: each judged note is met once, avoided when it was hit on the beat.
        private void Zoo(BodyLog log, ZooChase zoo)
        {
            if (zoo == null || !zoo.Judging || zoo.Practice) { zooCounted.Clear(); return; }
            for (int i = 0; i < zoo.Obstacles.Count; i++)
                if (zoo.IsJudged(i) && zooCounted.Add(i)) log.Obstacle(zoo.WasHit(i));
        }
    }
}

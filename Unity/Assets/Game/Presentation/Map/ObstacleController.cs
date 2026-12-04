using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    public sealed class ObstacleController : MonoBehaviour
    {
        public ObstacleKind Kind;
        public float CollisionHalfWidth = .95f;
        public bool FullExerciseRow {get;set;}
        public bool Passed { get; private set; }
        // The runner ran into it when passing (the result's 집중력 reads it).
        public bool Hit { get; private set; }
        // Passed and decided (an easy run's late window has closed).
        // Easy judging (EasyWindow): a miss waits up to EasyWindow.Late for a late jump or crouch before it counts.
        private bool pending; private float passedAt;
        public bool Judged => Passed && !pending;
        public void ResetPass() { Passed = false; pending = false; Hit = false; }
        public void Evaluate(RunSession session, float previousZ)
        {
            if (!gameObject.activeSelf || session.Flow.State!=GameFlowState.Running || session.Paused) return;
            if (pending)
            {
                if (session.Runner.EasyClears(Kind, passedAt)) { pending = false; session.Score.CleanPass(); }
                else if (session.Runner.Clock - passedAt >= EasyWindow.Late(Kind, session.Config)) { pending = false; Hit = true; session.Hit(Kind == ObstacleKind.Cart); }
                return;
            }
            if (Passed) return;
            var runner = session.Runner; float z = transform.position.z;
            if (previousZ > z || runner.Z < z) return;
            Passed = true;
            RouteSurface.Sample(runner.Z,out float offsetX,out _);
            bool sameLane = Mathf.Abs(runner.X+offsetX-transform.position.x) < (FullExerciseRow?1.101f:CollisionHalfWidth);
            bool clean = !sameLane || SafePatternValidator.Avoided(Kind, runner.Y, runner.Crouching);
            if (!clean && session.Easy && EasyWindow.Applies(Kind))
            {
                passedAt = runner.Clock;
                if (runner.EasyClears(Kind, passedAt)) clean = true;
                else if (EasyWindow.Late(Kind, session.Config) > 0f) { pending = true; return; }
            }
            Hit = !clean;
            if (clean) { session.Score.CleanPass(); }
            else session.Hit(Kind == ObstacleKind.Barrier || Kind == ObstacleKind.Laser || Kind == ObstacleKind.Cart);
        }
    }
}

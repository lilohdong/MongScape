using Mongscape.Domain;
using Mongscape.Presentation.Map;
using UnityEngine;

namespace Mongscape.Presentation
{
    // One capture for every chaser (owner 2026-11-30, distance chase): about 1.3 s, cartoon, nothing hurts.
    //   0.0-0.3 the chaser's sound; in the zoo the rear-view mirror grows until the roaring lion's face fills it
    //   0.3-0.8 the view turns round to look back while the chaser leaps at it
    //   0.8-1.3 the chaser lands on the view, the view falls over onto the floor, the troop runs off to the sides
    //   1.3-2.0 a short still, then the result
    // Seen through the runner's own eyes (the body is hidden). The police officer model plays the mine police and the prison
    // warden; the zoo's lion model (ZooMapView) plays the lion. Uses real time.
    public sealed class ChaserCaptureSequence : MonoBehaviour
    {
        public const float RoarEnd = .3f, LeapEnd = .8f, FallEnd = 1.3f, Duration = 2f;
        // Where the chaser starts its leap and where it lands, in metres behind the eye; the leap's height.
        public const float LeapFrom = 5f, LeapTo = .9f, LeapHeight = 1.1f;
        private RunSession run;
        private RunnerView hero, guard;
        private ZooMapView zoo;
        private Vector3 eye, from, to, forward;
        private float age, floor;
        private bool active;
        public ChaserKind Chaser { get; private set; }
        public bool Active => active;
        public bool Complete => active && age >= Duration;
        public float Age => age;
        // 0 the sound (and the mirror), 1 the look back and the leap, 2 the fall, 3 the still.
        public int Beat => age < RoarEnd ? 0 : age < LeapEnd ? 1 : age < FallEnd ? 2 : 3;
        // The troop runs off from here on (MonkeyTroopView).
        public float ScatterSeconds => active ? Mathf.Max(0f, age - LeapEnd) : 0f;
        private bool Lion => Chaser == ChaserKind.Lion && zoo != null && zoo.HasLion;

        public void Configure(RunSession session, RunnerView player, RunnerView police) { run = session; hero = player; guard = police; ResetSequence(); }

        // output: where the view is when the capture starts (the first-person eye).
        public void Begin(ChaserKind kind, Pose output, ZooMapView zooView)
        {
            active = true; age = 0f; Chaser = kind; zoo = zooView;
            // The runner's own eyes, looking along the route (not the cart's third-person camera).
            eye = hero != null ? hero.Head : output.position;
            RouteSurface.Sample(eye.z, out float x0, out float y0); RouteSurface.Sample(eye.z + 1f, out float x1, out float y1);
            forward = new Vector3(x1 - x0, 0f, 1f).normalized;
            from = Ground(eye - forward * LeapFrom); to = Ground(eye - forward * LeapTo);
            RouteSurface.Sample(eye.z, out _, out floor);
            if (hero != null) hero.SetVisible(false);
            if (Lion) { zoo.Captured = true; zoo.ShowLionToMain(); if (guard != null) guard.SetVisible(false); }
            else if (guard != null) { guard.PoseWorld(from, true); guard.Play("AN_Guard_ChaseRun"); }
            GetComponent<GameAudio>()?.ChaserCue(ChaserDef.Of(kind).Sound);
            Tick(0f);
        }
        private static Vector3 Ground(Vector3 p) { RouteSurface.Sample(p.z, out _, out float y); p.y = y; return p; }

        public void Tick(float dt)
        {
            if (!active) return;
            age += Mathf.Max(0f, dt);
            float leap = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RoarEnd, FallEnd - .15f, age));
            var position = Vector3.Lerp(from, to, leap) + Vector3.up * Mathf.Sin(leap * Mathf.PI) * LeapHeight;
            var look = eye - position; look.y = 0f;
            var facing = look.sqrMagnitude > .001f ? Quaternion.LookRotation(look, Vector3.up) : Quaternion.LookRotation(forward, Vector3.up);
            if (Lion)
            {
                var lion = zoo.Lion; lion.SetPositionAndRotation(position, facing);
                zoo.PlayLion(age < RoarEnd ? LionAction.Roar : LionAction.Pounce, age < RoarEnd ? age + .4f : (age - RoarEnd) * 1.2f);
                // The mirror fills with the roaring face, then gives way to the look back.
                zoo.MirrorBoost = age < RoarEnd ? Mathf.SmoothStep(0f, 1f, age / RoarEnd) : Mathf.Clamp01(1f - (age - RoarEnd) / .12f);
            }
            else if (guard != null)
            {
                guard.PoseWorld(position, true); guard.transform.rotation = facing;
                guard.Play(age < RoarEnd ? "AN_Guard_ChaseRun" : "AN_Guard_Catch");
            }
        }

        // The view: the first-person eye turning round, then falling onto its side.
        public void ApplyCamera(FirstPersonCameraRig rig)
        {
            if (!active || rig == null) return;
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RoarEnd, LeapEnd, age));
            float fall = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LeapEnd, FallEnd, age));
            float shake = age < RoarEnd ? Mathf.Sin(age * 80f) * .8f : age < FallEnd && age > LeapEnd ? Mathf.Sin(age * 60f) * 2f * (1f - fall) : 0f;
            var yaw = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(0f, 180f * turn, 0f);
            // Looking a little up at the leaping chaser, then lying on the floor looking up at it.
            var rotation = yaw * Quaternion.Euler(-6f * turn - 24f * fall + shake, 0f, 72f * fall);
            var position = eye + forward * (.6f * fall);
            position.y = Mathf.Lerp(eye.y, floor + .3f, fall);
            rig.CaptureView(position, rotation, 80f);
        }

        public void ResetSequence()
        {
            active = false; age = 0f;
            if (zoo != null) { zoo.Captured = false; zoo.MirrorBoost = 0f; }
        }
    }
}

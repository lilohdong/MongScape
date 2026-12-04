using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // One zoo jump on screen (owner 2026-12-04): a tree falling across the path, an elephant by the fence laying its trunk
    // across it, or a giraffe bringing its neck down to it. Built from the first-visit zoo animals (RuntimeContent), but low:
    // each lies at knee height or under, so it reads as something to jump over, never to duck under. It starts moving as it
    // comes out of the fog (MoveFrom) and has settled by SettledAt, before the "점프!" call (12 m). ZooChase judges it like any
    // jump; this only draws it, and shakes it a little when the runner runs into it (Bump: once, at the contact, so the knock
    // and the stumble come together).
    public sealed class ZooJumpView : MonoBehaviour
    {
        public const float MoveFrom = 46f, SettledAt = 17f;
        // The height each one comes down to (its middle line, metres above the path): the tree trunk lies on the ground, the
        // neck and the trunk a little above it.
        public const float TreeScale = .85f, NeckFloor = .34f, TrunkFloor = .3f;
        public const float BumpSeconds = .6f;
        // Route z (mod 4 m) halfway between two zoo fence lanterns (MongscapeArtUpgrade.Zoo: a lantern every 4 m at 1.5).
        public const float LanternGap = 3.5f;
        public ZooJumpLook Look { get; private set; }
        private IRunnerAnimated animated;
        private Quaternion facing = Quaternion.identity;
        private float bumpAt = -1f;

        public static ZooJumpView Build(ZooJumpLook look)
        {
            Component built;
            ObstacleController[] hazards;
            if (look == ZooJumpLook.Tree)
            {
                var tree = RuntimeContent.BuildTree(null, true);
                tree.From = MoveFrom; tree.To = SettledAt;
                // Thinner, and the hinge lowered so the trunk lies on the path instead of a little above it.
                tree.Pivot.localScale = Vector3.one * TreeScale;
                tree.Pivot.localPosition = new Vector3(tree.Rest.x, .31f * TreeScale, tree.Rest.z);
                built = tree; hazards = tree.Hazards;
            }
            else
            {
                var animal = look == ZooJumpLook.Neck ? RuntimeContent.BuildGiraffe(null) : RuntimeContent.BuildElephant(null);
                animal.From = MoveFrom; animal.To = SettledAt; animal.Floor = look == ZooJumpLook.Neck ? NeckFloor : TrunkFloor;
                built = animal; hazards = animal.Hazards;
            }
            // ZooChase judges the jump: no collision hazards.
            if (hazards != null) foreach (var hazard in hazards) if (hazard != null) Destroy(hazard.gameObject);
            var view = built.gameObject.AddComponent<ZooJumpView>();
            view.Look = look; view.animated = (IRunnerAnimated)built;
            built.gameObject.name = "ZooJump_" + look;
            built.gameObject.SetActive(false);
            return view;
        }

        // On the path at route z; mirrored puts the animal (or the root) on the left side.
        public void Place(float z, bool mirrored)
        {
            RouteSurface.Sample(z, out float x, out float y);
            facing = mirrored ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            transform.SetPositionAndRotation(new Vector3(x, y, z), facing);
            // The elephant's head between two fence lanterns (every 4 m along both fences, at 1.5 m past each 4 m of route),
            // not right behind one (graphics review 2026-12-04).
            if (animated is ZooHazard animal && !animal.Giraffe)
            {
                float dz = Mathf.Repeat(LanternGap - z, 4f); if (dz > 2f) dz -= 4f;
                animal.ShiftHead(mirrored ? -dz : dz);
            }
            bumpAt = -1f; Bumped = false;
            gameObject.SetActive(true);
            // Upright (or held up) until the runner comes near.
            animated.Preview(z - MoveFrom - 10f);
        }

        public void Preview(float runnerZ)
        {
            animated.Preview(runnerZ);
            float t = bumpAt < 0f ? -1f : Time.time - bumpAt;
            if (t < 0f || t > BumpSeconds) { transform.rotation = facing; if (t > BumpSeconds) bumpAt = -1f; return; }
            // A short knock that dies away.
            float w = Mathf.Sin(t * 38f) * Mathf.Exp(-t * 6f);
            transform.rotation = facing * Quaternion.Euler(0f, w * 2.5f, w * 1.5f);
        }

        // The runner's feet reach it this far ahead of its line (the obstacle is a hand thick, the stride carries the feet ahead).
        public const float ContactAhead = .5f;
        public bool Bumped { get; private set; }
        public float BumpedAt => bumpAt;
        public void Bump() { if (Bumped) return; Bumped = true; bumpAt = Time.time; }
        public float Progress => animated is FallenTreeHazard tree ? tree.Progress : animated is ZooHazard animal ? animal.Progress : 0f;
    }
}

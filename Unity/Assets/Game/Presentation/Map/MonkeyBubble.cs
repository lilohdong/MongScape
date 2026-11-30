using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // The cartoon speech bubble over a stuck mine monkey (owner 2026-11-30): "HELP!!" pops up with a bounce about 20 m before
    // the runner reaches it and keeps hopping over the monkey; a rescue turns it into a heart that fades, a miss just hides it.
    // A world-space billboard drawn over the scene (Muhanok/SpeechBubble: no depth test), so the tunnel walls never cover it.
    public sealed class MonkeyBubble : MonoBehaviour
    {
        // Done: shown and gone (rescued or passed); stays hidden until the wall is placed again.
        public enum State { Hidden, Help, Heart, Done }
        // How far ahead (along the route) the bubble appears, and how close the runner gets before a missed one goes away.
        public const float ShowDistance = 20f, PassDistance = 1.5f;
        // Width in metres up close; further away it grows so it never reads smaller than at FullSizeDistance.
        public const float Width = 1.8f, FullSizeDistance = 10f;
        public const float Aspect = 384f / 512f;
        // Seconds of the heart before it is gone (the last FadeSeconds fade out).
        public const float HeartSeconds = 1.3f, FadeSeconds = .35f;
        // The tail tip sits this far under the bubble centre, as a share of its height (the art: tip at 352 of 384, centre 152).
        private const float TailBelow = .52f;
        private static Material helpMaterial, heartMaterial;
        // The camera the bubbles face and measure from; unset: Camera.main (the run's first-person camera).
        public static Camera Viewer;
        private Renderer quad;
        private MaterialPropertyBlock block;
        private Transform target;
        private Vector3 towardTrack;
        private float shownAt, heartAt;
        public State Current { get; private set; }
        public float DistanceAhead { get; private set; }

        public static MonkeyBubble Build(Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = "HelpBubble";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var bubble = go.AddComponent<MonkeyBubble>();
            bubble.quad = go.GetComponent<Renderer>();
            bubble.quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; bubble.quad.receiveShadows = false;
            bubble.quad.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; bubble.quad.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            bubble.quad.sharedMaterial = HelpMaterial;
            bubble.block = new MaterialPropertyBlock();
            bubble.Hide();
            return bubble;
        }
        public static Material HelpMaterial => helpMaterial != null ? helpMaterial : helpMaterial = Make("MuhanokUI/Bubbles/Help");
        public static Material HeartMaterial => heartMaterial != null ? heartMaterial : heartMaterial = Make("MuhanokUI/Bubbles/Heart");
        private static Material Make(string texture)
        {
            var shader = Resources.Load<Shader>("MuhanokUI/SpeechBubble");
            var material = new Material(shader != null ? shader : Shader.Find("Sprites/Default")) { name = texture, mainTexture = Resources.Load<Texture2D>(texture) };
            // Over everything else in the scene, including the transparent glass and dust.
            material.renderQueue = 4000;
            return material;
        }

        // A fresh monkey to watch (pooled walls are placed again): hidden until the runner is ShowDistance away.
        public void Watch(Transform monkey, Vector3 trackDirection)
        {
            target = monkey; towardTrack = trackDirection; Hide();
        }
        public void Rescued()
        {
            if (Current == State.Heart) return;
            Current = State.Heart; heartAt = Time.time;
            quad.sharedMaterial = HeartMaterial; quad.enabled = true;
        }
        public void Hide() { Current = State.Hidden; if (quad != null) quad.enabled = false; }
        private void Finish() { Current = State.Done; quad.enabled = false; }

        private void LateUpdate()
        {
            var cam = Viewer != null ? Viewer : Camera.main;
            if (Current == State.Done) return;
            if (cam == null || target == null) { quad.enabled = false; return; }
            DistanceAhead = target.position.z - cam.transform.position.z;
            float now = Time.time;
            if (Current == State.Hidden)
            {
                if (!MayShow(cam.transform.position.z, DistanceAhead)) return;
                Current = State.Help; shownAt = now; quad.sharedMaterial = HelpMaterial; quad.enabled = true;
            }
            else if (Current == State.Help && (DistanceAhead < PassDistance || !target.gameObject.activeInHierarchy)) { Finish(); return; }
            float alpha = 1f, pop;
            if (Current == State.Heart)
            {
                float t = now - heartAt;
                if (t >= HeartSeconds) { Finish(); return; }
                pop = Pop(t);
                alpha = Mathf.Clamp01((HeartSeconds - t) / FadeSeconds);
            }
            else pop = Pop(now - shownAt);
            Place(cam, now, pop, alpha);
        }
        // Comes up inside ShowDistance, never while the runner (the camera) is on the cart.
        public static bool MayShow(float viewerZ, float distanceAhead)
            => distanceAhead <= ShowDistance && distanceAhead >= PassDistance && !RouteSurface.IsCart(viewerZ);
        // Scale over the first moments: up from nothing with an overshoot (a cartoon pop).
        public static float Pop(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= .45f) return 1f;
            float x = t / .45f, c = 2.2f;
            return 1f + (c + 1f) * Mathf.Pow(x - 1f, 3) + c * Mathf.Pow(x - 1f, 2);
        }
        // Hops while it waits: a quick bounce every HopSeconds, bigger in the first second.
        public static float Hop(float t)
        {
            const float HopSeconds = .7f;
            float phase = Mathf.Repeat(t, HopSeconds) / HopSeconds;
            float height = t < 1f ? .3f : .12f;
            return height * Mathf.Sin(phase * Mathf.PI);
        }
        private void Place(Camera cam, float now, float pop, float alpha)
        {
            float distance = Mathf.Max(0f, (target.position - cam.transform.position).magnitude);
            float width = Width * Mathf.Max(1f, distance / FullSizeDistance) * pop, height = width * Aspect;
            // Over the monkey's head, a little toward the track so the wall never cuts it; the tail points down at the monkey.
            var head = target.position + Vector3.up * .75f + towardTrack * .45f;
            float hop = Current == State.Help ? Hop(now - shownAt) * Mathf.Max(1f, distance / FullSizeDistance) : 0f;
            transform.position = head + Vector3.up * (height * TailBelow + .05f + hop);
            // Facing the screen like a sticker (no tilt toward the side wall).
            transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            var parent = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(Mathf.Max(.001f, width) / Mathf.Max(1e-4f, Mathf.Abs(parent.x)), Mathf.Max(.001f, height) / Mathf.Max(1e-4f, Mathf.Abs(parent.y)), 1f);
            quad.GetPropertyBlock(block); block.SetColor("_BaseColor", new Color(1, 1, 1, alpha)); quad.SetPropertyBlock(block);
        }
    }
}

using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // A monkey stuck in a broken mine wall (plan 3-0): it waves from the hole until the runner reaches for it, then pops out
    // toward the track and runs off to join the troop. A missed monkey keeps waving as the runner passes (no penalty).
    // A HELP!! bubble over it (MonkeyBubble) shows from about 20 m and becomes a heart on the rescue.
    public sealed class StuckMonkeyView : MonoBehaviour
    {
        // The broken wall stands this far from the route centre, just past the outer lane.
        public const float WallX = 4.1f;
        public const float PopSeconds = 1.4f;
        // The monkey is a little one (the troop runs at about half a runner): the stone hides its legs and the head,
        // shoulders and the waving arm fill the opening (hole centre 1.45 m up). It leans out of the hole toward the track
        // (owner 2026-12-01: deeper in, only the HELP!! bubble read; the body was lost in the dark hole by the timber post).
        public const float MonkeyScale = .58f;
        public static readonly Vector3 MonkeyInHole = new Vector3(0f, .72f, .5f);
        // A small warm lamp just in front of the monkey's face (from the monkey's feet), so a first-time player sees a monkey
        // and not a shadow.
        public static readonly Vector3 HoleLight = new Vector3(0f, .6f, .8f);
        public const float HoleLightRange = 2.6f, HoleLightIntensity = 2.4f;
        // Turned a little toward the runner coming down the track, so the face and the wave read from the approach.
        public const float TurnToRunner = 35f;
        private GameObject wallLeft, wallRight, monkey;
        private Light lamp;
        private Transform anchorLeft, anchorRight;
        private Animator animator;
        private AudioSource voice;
        private MonkeyBubble bubble;
        public MonkeyBubble Bubble => bubble;
        private MineArt art;
        private float poppedAt = -1f;
        private Vector3 monkeyHome;
        public int Sequence { get; private set; }
        public int Side { get; private set; }
        public bool Popped => poppedAt >= 0f;

        public static StuckMonkeyView Build(MineArt art)
        {
            var root = new GameObject("StuckMonkey");
            var view = root.AddComponent<StuckMonkeyView>(); view.art = art;
            view.wallLeft = Wall(art != null ? art.WallLeft : null, root.transform, "BrokenWall_L", out view.anchorLeft);
            view.wallRight = Wall(art != null ? art.WallRight : null, root.transform, "BrokenWall_R", out view.anchorRight);
            if (art != null && art.Monkey != null)
            {
                view.monkey = Instantiate(art.Monkey, root.transform); view.monkey.name = "WallMonkey";
                foreach (var c in view.monkey.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var b in view.monkey.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
                view.animator = view.monkey.GetComponentInChildren<Animator>(true);
                if (view.animator != null) { view.animator.enabled = true; view.animator.applyRootMotion = false; view.animator.cullingMode = AnimatorCullingMode.CullCompletely; }
            }
            else
            {
                view.monkey = GameObject.CreatePrimitive(PrimitiveType.Capsule); view.monkey.name = "WallMonkey";
                Destroy(view.monkey.GetComponent<Collider>()); view.monkey.transform.SetParent(root.transform, false);
                view.monkey.transform.localScale = new Vector3(.5f, .6f, .5f);
                view.monkey.GetComponent<Renderer>().sharedMaterial = new Material(RuntimeShader.Find(RuntimeShader.Lit)) { color = new Color(.55f, .36f, .2f) };
            }
            if (art != null && art.Rescue != null)
            {
                view.voice = root.AddComponent<AudioSource>(); view.voice.playOnAwake = false; view.voice.spatialBlend = 0; view.voice.clip = art.Rescue;
            }
            view.lamp = new GameObject("HoleLight").AddComponent<Light>(); view.lamp.transform.SetParent(root.transform, false);
            view.lamp.type = LightType.Point; view.lamp.color = new Color(1f, .8f, .55f); view.lamp.range = HoleLightRange; view.lamp.intensity = HoleLightIntensity;
            view.lamp.shadows = LightShadows.None;
            view.bubble = MonkeyBubble.Build(root.transform);
            root.SetActive(false);
            return view;
        }
        private static GameObject Wall(GameObject model, Transform parent, string name, out Transform anchor)
        {
            GameObject wall;
            if (model != null)
            {
                wall = Instantiate(model, parent); wall.name = name;
                foreach (var c in wall.GetComponentsInChildren<Collider>(true)) Destroy(c);
            }
            else
            {
                wall = new GameObject(name); wall.transform.SetParent(parent, false);
                var slab = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(slab.GetComponent<Collider>());
                slab.transform.SetParent(wall.transform, false); slab.transform.localPosition = new Vector3(0, 1.6f, .35f); slab.transform.localScale = new Vector3(3f, 3.2f, .5f);
                slab.GetComponent<Renderer>().sharedMaterial = new Material(RuntimeShader.Find(RuntimeShader.Lit)) { color = new Color(.72f, .67f, .6f) };
            }
            anchor = FindDeep(wall.transform, "MonkeyAnchor");
            if (anchor == null) { anchor = new GameObject("MonkeyAnchor").transform; anchor.SetParent(wall.transform, false); }
            wall.SetActive(false);
            return wall;
        }
        private static Transform FindDeep(Transform node, string name)
        {
            if (node.name == name) return node;
            for (int i = 0; i < node.childCount; i++) { var hit = FindDeep(node.GetChild(i), name); if (hit != null) return hit; }
            return null;
        }

        // Stands the wall on the side of the route at this point, its front (the hole) toward the track.
        public void Place(Vector3 routePoint, int side, int sequence)
        {
            Sequence = sequence; Side = side; poppedAt = -1f;
            transform.SetPositionAndRotation(routePoint + Vector3.right * side * WallX, Quaternion.Euler(0, side < 0 ? 90 : -90, 0));
            wallLeft.SetActive(side < 0); wallRight.SetActive(side > 0);
            var anchor = side < 0 ? anchorLeft : anchorRight;
            // The wall model is imported at 100x (centimetre FBX), so the monkey hangs off this unscaled root at the anchor's
            // spot instead of under the anchor: under it, the monkey came out a hundred times too big and filled the tunnel.
            monkey.transform.SetParent(transform, false);
            monkey.transform.localPosition = transform.InverseTransformPoint(anchor.position) + MonkeyInHole; monkey.transform.localRotation = Quaternion.Euler(0, -side * TurnToRunner, 0);
            monkey.transform.localScale = Vector3.one * MonkeyScale;
            monkeyHome = monkey.transform.localPosition;
            lamp.transform.localPosition = monkeyHome + HoleLight; lamp.enabled = true;
            monkey.SetActive(true); gameObject.SetActive(true);
            // Toward the track: the root's forward (the hole faces the track).
            bubble.Watch(monkey.transform, transform.forward);
            Play(side < 0 ? art?.WaveRight : art?.WaveLeft);
        }
        public void Rescue()
        {
            if (Popped) return;
            poppedAt = Time.time;
            bubble.Rescued();
            Play(art?.RescuePop);
            if (voice != null) voice.Play();
        }
        private void Play(RuntimeAnimatorController controller)
        {
            if (animator == null || controller == null) return;
            animator.runtimeAnimatorController = controller;
            animator.Rebind(); animator.Update(0f);
        }
        private void Update()
        {
            if (!Popped || monkey == null) return;
            float t = (Time.time - poppedAt) / PopSeconds;
            // Out of the hole toward the track (the anchor faces it), then gone to the troop behind the runner.
            monkey.transform.localPosition = monkeyHome + Vector3.forward * Mathf.SmoothStep(0, 1.6f, Mathf.Clamp01(t * 1.6f));
            if (t >= 1f) { monkey.SetActive(false); lamp.enabled = false; }
        }
    }
}

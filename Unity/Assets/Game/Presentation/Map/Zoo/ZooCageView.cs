using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // A small cage by the zoo fence with a monkey in it (ZooRescuePlan). The monkey waves through the bars with the mine's HELP!!
    // bubble (MonkeyBubble) until the runner reaches toward it; then the door swings open toward the path, the bubble turns
    // into a heart and the monkey hops out to join the troop. A missed cage stays shut (no penalty).
    public sealed class ZooCageView : MonoBehaviour
    {
        // The cage stands this far from the path centre: on the paving's edge, in front of the fence (3.65 m).
        public const float CageX = 2.95f;
        public const float Width = 1.15f, Depth = 1.05f, Height = 1.45f, DoorOpenDegrees = 105f, OpenSeconds = .35f, PopSeconds = 1.4f;
        private const float Bar = .045f, Base = .14f;
        private static Material iron, straw, roof;
        private Transform door, monkey;
        private Animator animator;
        private AudioSource voice;
        private MonkeyBubble bubble;
        private MineArt art;
        private float openedAt = -1f, doorSign = 1f;
        private Vector3 monkeyHome;
        public MonkeyBubble Bubble => bubble;
        public int Index { get; private set; }
        public int Side { get; private set; }
        public bool Opened => openedAt >= 0f;
        public float DoorAngle => door != null ? Mathf.Abs(Mathf.DeltaAngle(0f, door.localEulerAngles.y)) : 0f;
        public Transform Monkey => monkey;

        // Stands the cage at a route point on one side (-1 left, 1 right), its door toward the path.
        public static ZooCageView Build(MineArt art, Vector3 routePoint, int side, int index)
        {
            var root = new GameObject("Zoo_MonkeyCage_" + index);
            var view = root.AddComponent<ZooCageView>(); view.art = art; view.Index = index; view.Side = side < 0 ? -1 : 1;
            // The root's forward faces the path (like the mine wall), so the door is on local +z.
            root.transform.SetPositionAndRotation(routePoint + Vector3.right * view.Side * CageX, Quaternion.Euler(0, view.Side < 0 ? 90 : -90, 0));
            view.BuildCage();
            view.BuildMonkey();
            if (art != null && art.Rescue != null)
            {
                view.voice = root.AddComponent<AudioSource>(); view.voice.playOnAwake = false; view.voice.spatialBlend = 0; view.voice.clip = art.Rescue;
            }
            view.bubble = MonkeyBubble.Build(root.transform);
            view.bubble.Watch(view.monkey, root.transform.forward);
            view.Play(view.Side < 0 ? art?.WaveRight : art?.WaveLeft);
            return view;
        }

        private void BuildCage()
        {
            iron ??= Lit("ZooCageIron", new Color(.24f, .27f, .3f), .7f, .45f);
            straw ??= Lit("ZooCageStraw", new Color(.78f, .62f, .3f), 0f, .15f);
            roof ??= Lit("ZooCageRoof", new Color(.72f, .26f, .18f), 0f, .3f);
            float hw = Width * .5f, hd = Depth * .5f;
            Box("Floor", transform, new Vector3(0, Base * .5f, 0), new Vector3(Width + .1f, Base, Depth + .1f), straw);
            Box("Roof", transform, new Vector3(0, Height + .06f, 0), new Vector3(Width + .24f, .12f, Depth + .24f), roof);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Box("Post", transform, new Vector3(x * hw, Height * .5f, z * hd), new Vector3(.08f, Height, .08f), iron);
            // Bars on the back and both ends; the front is the door.
            for (int i = 1; i < 6; i++)
            {
                float x = -hw + Width * i / 6f;
                Box("BackBar", transform, new Vector3(x, Height * .5f, -hd), new Vector3(Bar, Height, Bar), iron);
            }
            for (int s = -1; s <= 1; s += 2)
                for (int i = 1; i < 5; i++)
                    Box("EndBar", transform, new Vector3(s * hw, Height * .5f, -hd + Depth * i / 5f), new Vector3(Bar, Height, Bar), iron);
            Box("TopRail", transform, new Vector3(0, Height - .04f, hd), new Vector3(Width, .07f, .07f), iron);
            Box("BottomRail", transform, new Vector3(0, Base + .04f, hd), new Vector3(Width, .07f, .07f), iron);
            // The door hinges on the edge nearer the runner coming down the path (world -z) and swings out toward the path.
            Vector3 back = transform.InverseTransformDirection(Vector3.back);
            float hinge = Mathf.Sign(back.x) * hw; doorSign = Mathf.Sign(hinge);
            door = new GameObject("Door").transform; door.SetParent(transform, false); door.localPosition = new Vector3(hinge, 0, hd + .03f);
            float doorWidth = Width - .06f, doorHeight = Height - Base - .1f;
            for (int i = 1; i < 5; i++)
                Box("DoorBar", door, new Vector3(-doorSign * doorWidth * i / 5f, Base + .05f + doorHeight * .5f, 0), new Vector3(Bar, doorHeight, Bar), iron);
            Box("DoorTop", door, new Vector3(-doorSign * doorWidth * .5f, Base + .05f + doorHeight, 0), new Vector3(doorWidth, .06f, .06f), iron);
            Box("DoorBottom", door, new Vector3(-doorSign * doorWidth * .5f, Base + .1f, 0), new Vector3(doorWidth, .06f, .06f), iron);
            Box("DoorLatch", door, new Vector3(-doorSign * (doorWidth - .05f), Base + doorHeight * .55f, .05f), new Vector3(.08f, .16f, .06f), roof);
            // A warm light inside so the monkey reads at night.
            var glow = new GameObject("CageLight").AddComponent<Light>();
            glow.transform.SetParent(transform, false); glow.transform.localPosition = new Vector3(0, Height - .15f, .9f);
            glow.type = LightType.Point; glow.color = new Color(1f, .85f, .6f); glow.range = 3.2f; glow.intensity = 2.2f; glow.shadows = LightShadows.None;
        }
        private void BuildMonkey()
        {
            GameObject model;
            if (art != null && art.Monkey != null)
            {
                model = Instantiate(art.Monkey, transform); model.name = "CageMonkey";
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var b in model.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
                animator = model.GetComponentInChildren<Animator>(true);
                if (animator != null) { animator.enabled = true; animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.CullCompletely; }
            }
            else
            {
                model = GameObject.CreatePrimitive(PrimitiveType.Capsule); model.name = "CageMonkey";
                Destroy(model.GetComponent<Collider>()); model.transform.SetParent(transform, false);
                model.transform.localScale = new Vector3(.5f, .6f, .5f);
                model.GetComponent<Renderer>().sharedMaterial = Lit("ZooCageMonkey", new Color(.55f, .36f, .2f), 0f, .2f);
            }
            monkey = model.transform;
            monkey.localPosition = monkeyHome = new Vector3(0, Base, .05f);
            // Turned a little toward the runner coming down the path, like the wall monkeys.
            monkey.localRotation = Quaternion.Euler(0, -Side * StuckMonkeyView.TurnToRunner, 0);
            monkey.localScale = Vector3.one * StuckMonkeyView.MonkeyScale;
        }

        public void Open()
        {
            if (Opened) return;
            openedAt = Time.time;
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
            if (!Opened) return;
            float t = Time.time - openedAt;
            door.localRotation = Quaternion.Euler(0, doorSign * DoorOpenDegrees * Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / OpenSeconds)), 0);
            if (monkey == null || !monkey.gameObject.activeSelf) return;
            // Out through the door toward the path, then gone to the troop behind the runner.
            float k = Mathf.Clamp01((t - OpenSeconds * .5f) / PopSeconds);
            monkey.localPosition = monkeyHome + Vector3.forward * Mathf.SmoothStep(0, 1.9f, Mathf.Clamp01(k * 1.6f)) + Vector3.up * Mathf.Sin(Mathf.Clamp01(k * 1.6f) * Mathf.PI) * .35f;
            if (k >= 1f) monkey.gameObject.SetActive(false);
        }

        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = size;
            var r = go.GetComponent<Renderer>(); r.sharedMaterial = material; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
        private static Material Lit(string name, Color color, float metallic, float smoothness)
        {
            var m = new Material(RuntimeShader.Find(RuntimeShader.Lit)) { name = name, color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }
    }
}

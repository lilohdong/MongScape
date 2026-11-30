using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // The prison's cell door scene (plan 2-3a), one reusable set placed at the next cell of the prison branch: the cell door
    // on the right wall and the lock gauge over it (in the world, no screen text). The light that searches the runner is the
    // guards' flashlights in the blackout (PrisonSearchView, prison remake); the old wall searchlight is gone.
    public sealed class PrisonStage : MonoBehaviour
    {
        public const float WallX = 3.3f;
        // The door stands this far ahead of where the runner stops, so the door and its gauge are in view (prison remake:
        // the old door right beside the runner was off screen).
        public const float DoorAhead = 5f;
        private const float GaugeWidth = 1.3f, GaugeY = 2.55f, GaugeOut = .45f;
        private static readonly Color Alarm = new Color(1f, .22f, .16f);
        private static readonly Color GaugeFill = new Color(.95f, .72f, .25f), GaugeOpen = new Color(.45f, .9f, .45f), GaugeBack = new Color(.08f, .08f, .1f);
        private RunSession session;
        private GameAudio sounds;
        private PrisonArt art;
        private Transform root, door, gauge, fill;
        private Animator doorMotion;
        private Material fillMaterial;
        private int cellSequence = -1, lastSet = -1;
        private float open, clickAt;
        private bool wasOpen;

        public bool Visible => root != null && root.gameObject.activeSelf;
        public int CellSequence => cellSequence;
        public float GaugeShown => fill != null ? fill.localScale.x / GaugeWidth : 0f;
        // Where the runner stops at this door (valid while Visible).
        public Vector3 StopPoint { get; private set; }

        public void Configure(RunSession run, GameAudio audio)
        {
            session = run; sounds = audio; art = PrisonArt.Load();
            root = new GameObject("PrisonStage").transform; root.SetParent(transform, false);
            door = Place(art != null ? art.CellDoor : null, "CellDoor", root, new Vector3(WallX, 0, 0), Quaternion.Euler(0, -90, 0));
            if (door != null && art != null && art.CellDoorMotion != null)
            {
                doorMotion = door.GetComponentInChildren<Animator>();
                if (doorMotion == null) doorMotion = door.gameObject.AddComponent<Animator>();
                doorMotion.runtimeAnimatorController = art.CellDoorMotion; doorMotion.speed = 0f;
            }
            gauge = Bar("LockGauge", root, new Vector3(WallX - .15f - GaugeOut, GaugeY, 0), GaugeBack, out _);
            gauge.localScale = new Vector3(.06f, .28f, GaugeWidth + .08f);
            fill = Bar("LockFill", root, new Vector3(WallX - .2f - GaugeOut, GaugeY, 0), GaugeFill, out fillMaterial);
            root.gameObject.SetActive(false);
        }

        private static Transform Place(GameObject prefab, string name, Transform parent, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) return null;
            var item = Instantiate(prefab, parent).transform; item.name = name;
            item.localPosition = position; item.localRotation = rotation;
            return item;
        }
        private static Transform Bar(string name, Transform parent, Vector3 position, Color color, out Material material)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube); bar.name = name;
            Destroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(parent, false); bar.transform.localPosition = position;
            // The fork deck's flat unlit colour keeps the gauge looking the same under the corridor lights.
            var shader = RuntimeShader.Find(Resources.Load<Shader>("MuhanokUI/ForkSurface"), RuntimeShader.Lit);
            material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            var renderer = bar.GetComponent<Renderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return bar.transform;
        }

        private void LateUpdate()
        {
            if (session == null || root == null) return;
            var plan = RouteSurface.ActivePlan;
            int runner = RouteSurface.SequenceAt(session.Runner.Z);
            int start = PrisonCourse.BranchStart(plan, runner);
            var course = session.Prison;
            // The next door still ahead (or the one the runner holds at); none after the third set.
            int set = -1;
            if (start >= 0)
                for (int s = 0; s < (TutorialCourse.PrisonChapter ? 1 : PrisonCourse.Sets) && set < 0; s++)
                {
                    int cell = start + PrisonCourse.CellIndex(s);
                    if (runner < cell || runner == cell && (course.Holding || session.Runner.Z - cell * RouteSurface.Length < PrisonCourse.DoorZ + 4f)) set = s;
                }
            bool show = set >= 0 && session.Flow.State != GameFlowState.Result;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) { cellSequence = -1; return; }
            int sequence = start + PrisonCourse.CellIndex(set);
            if (sequence != cellSequence || set != lastSet) { cellSequence = sequence; lastSet = set; open = 0f; wasOpen = false; }
            float stop = sequence * RouteSurface.Length + PrisonCourse.DoorZ, z = stop + DoorAhead;
            RouteSurface.Sample(stop, out float sx, out float sy); StopPoint = new Vector3(sx, sy, stop);
            RouteSurface.Sample(z, out float x, out float y);
            root.position = new Vector3(x, y, z);

            // Lock gauge and door: only this visit's state counts, and only once the runner is in the branch.
            bool current = PrisonCourse.BranchIndex(plan, runner) >= 0 && course.Set == set;
            bool opened = current && course.Opened[set], spotted = current && course.Spotted[set];
            // Seen: the whole bar turns red (the cell stays shut).
            float shown = opened || spotted ? 1f : current && course.Holding ? course.LockGauge : 0f;
            fill.localScale = new Vector3(.08f, .2f, Mathf.Max(.001f, GaugeWidth * shown));
            fill.localPosition = new Vector3(WallX - .2f - GaugeOut, GaugeY, -GaugeWidth * .5f + GaugeWidth * shown * .5f);
            var color = spotted ? Alarm : opened ? GaugeOpen : GaugeFill;
            fillMaterial.color = color; if (fillMaterial.HasProperty("_BaseColor")) fillMaterial.SetColor("_BaseColor", color);
            if (opened && !wasOpen) { sounds?.PlayEffect(art != null ? art.LockOpen : null, .9f); sounds?.PlayEffect(art != null ? art.MonkeyRescue : null, .8f); }
            wasOpen = opened;
            // Picking clicks while the gauge fills.
            if (current && course.Holding && course.Hidden && !opened && !spotted && Time.time >= clickAt) { clickAt = Time.time + .45f; sounds?.PlayEffect(art != null ? art.LockClick : null, .7f); }
            open = Mathf.MoveTowards(open, opened ? 1f : 0f, Time.deltaTime / .6f);
            if (doorMotion != null && doorMotion.isActiveAndEnabled) doorMotion.Play("AN_Prison_CellDoor", 0, open);
        }
    }
}

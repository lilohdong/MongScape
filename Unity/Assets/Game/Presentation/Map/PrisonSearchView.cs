using System.Collections.Generic;
using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // The blackout search of the prison remake (plan mongscape-prison-remake 1), drawn over PrisonCourse's hold at a cell door:
    //   0 .. 0.5 s   the lights go out (a short flicker). Black: only the cell door, the floor edges and the beams are seen.
    //   0.5 .. lead  the search squad at the far end of the corridor (dark silhouettes, backlit, not the warden who chases
    //                from behind) turns its flashlights on; the floor spots come up toward the door (the warning).
    //   sweep        the beams pass wall to wall over the crouched head: aimed above and behind the runner, so the shaft
    //                runs overhead (stopping short of the eye, never washing the screen white) and, swung wide, lands on
    //                the walls and the cell door ahead. Where a beam lands a pool of light shows on the wall, door or floor.
    //   seen         the beams turn alarm red and drop onto the floor at the runner's feet, flashing (never into the eye).
    // After the hold the lights come back dim; the laser corridor stays half dark. WorldAtmosphere.Dim dims the ambient, the
    // fill light and the fog; the corridor's own lamps and glowing materials near the runner are dimmed here.
    public sealed class PrisonSearchView : MonoBehaviour
    {
        public const float BlackoutSeconds = .5f;
        private static readonly Color Warm = new Color(1f, .906f, .64f), AlarmRed = new Color(1f, .07f, .03f), Cold = new Color(.44f, .72f, .94f);
        // The squad's uniform: near black with a cold tint, so it reads as a shape against its backlight, not as the warden.
        private static readonly Color Uniform = new Color(.05f, .06f, .08f);
        private const float CorridorDark = .62f, Walk = .55f;
        // The squad: how far ahead of the door stop the first guard starts, the spacing, and its size (larger than life so
        // the silhouettes read from the stop; 1 = the guard model's size).
        private const float SquadAhead = 10f, SquadSpacing = 1.6f, SquadScale = 1.2f;
        // The flashlight beam: half width per metre, how far before the eye it stops, and the pool where it lands.
        private const float ConeSpread = .075f, EyeMargin = 1.2f, PoolSize = 1.7f;
        private RunSession session;
        private PrisonStage stage;
        private Transform root;
        private readonly Beam[] beams = new Beam[3];
        private Light doorGlow, alarmGlow;
        private readonly Light[] edgeGlow = new Light[2];
        private readonly Dictionary<Light, float> dimmed = new Dictionary<Light, float>();
        // Glowing materials near the runner (the corridor's lamp strips, lanterns): dimmed with the lights. Shared materials,
        // so every copy of the lamp dims together, which is what lights out means anyway.
        private readonly Dictionary<Material, Color> glowing = new Dictionary<Material, Color>();
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private float dark;
        public float Darkness => dark;
        // The search squad is on screen (the laser corridor stays off meanwhile).
        public bool Searching { get; private set; }

        private sealed class Beam
        {
            public Transform Source, Cone, Dot, Guard, Hand, Pool; public Light Spot, Rim, Top; public Material ConeMaterial, DotMaterial, PoolMaterial; public Animator Motion;
        }

        public void Configure(RunSession run, PrisonStage door, GameObject guardPrefab)
        {
            session = run; stage = door;
            root = new GameObject("PrisonSearch").transform; root.SetParent(transform, false);
            var cone = LightBeams.Cone(.05f, 1f);
            var shader = RuntimeShader.Find(RuntimeShader.Lit);
            var uniform = new Material(shader) { name = "SearchSquadUniform", color = Uniform };
            if (uniform.HasProperty("_BaseColor")) uniform.SetColor("_BaseColor", Uniform);
            if (uniform.HasProperty("_Smoothness")) uniform.SetFloat("_Smoothness", .1f);
            for (int i = 0; i < beams.Length; i++)
            {
                var b = new Beam();
                if (guardPrefab != null)
                {
                    b.Guard = Instantiate(guardPrefab, root).transform; b.Guard.name = "SearchGuard" + i;
                    foreach (var r in b.Guard.GetComponentsInChildren<Renderer>())
                    {
                        var mats = new Material[r.sharedMaterials.Length];
                        for (int m = 0; m < mats.Length; m++) mats[m] = uniform;
                        r.sharedMaterials = mats; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    b.Motion = b.Guard.GetComponentInChildren<Animator>();
                    if (b.Motion != null && b.Motion.isHuman) b.Hand = b.Motion.GetBoneTransform(HumanBodyBones.RightHand);
                    foreach (var f in b.Guard.GetComponentsInChildren<FootGrounding>()) f.enabled = false;
                    // A cold light behind each guard: the outline against the dark.
                    b.Rim = new GameObject("Backlight").AddComponent<Light>(); b.Rim.transform.SetParent(b.Guard, false);
                    b.Rim.transform.localPosition = new Vector3(0f, 1.7f, -1.4f);
                    b.Rim.type = LightType.Point; b.Rim.color = Cold; b.Rim.range = 4.5f; b.Rim.intensity = 0f; b.Rim.shadows = LightShadows.None;
                    LightBeams.Own.Add(b.Rim);
                    // And a faint one above and in front: the cap and shoulders catch it, so the shape reads as a person.
                    b.Top = new GameObject("Toplight").AddComponent<Light>(); b.Top.transform.SetParent(b.Guard, false);
                    b.Top.transform.localPosition = new Vector3(0f, 2.6f, .9f);
                    b.Top.type = LightType.Point; b.Top.color = Cold; b.Top.range = 3f; b.Top.intensity = 0f; b.Top.shadows = LightShadows.None;
                    LightBeams.Own.Add(b.Top);
                }
                b.Source = new GameObject("Flashlight" + i).transform; b.Source.SetParent(root, false);
                b.ConeMaterial = LightBeams.Material(Warm * .5f, 1.6f, .1f, nearFade: 2.5f, softFade: .9f);
                b.Cone = LightBeams.Part("Cone", b.Source, cone, b.ConeMaterial);
                b.DotMaterial = LightBeams.Material(Warm * 3f, radial: true);
                b.Dot = LightBeams.Glow("Lens", b.Source, b.DotMaterial, .45f);
                b.Spot = b.Source.gameObject.AddComponent<Light>();
                b.Spot.type = LightType.Spot; b.Spot.spotAngle = 26f; b.Spot.innerSpotAngle = 14f; b.Spot.color = Warm; b.Spot.shadows = LightShadows.None;
                LightBeams.Own.Add(b.Spot);
                // The pool of light where the beam lands (wall, door or floor), lying on that surface.
                b.PoolMaterial = LightBeams.Material(Warm, radial: true);
                b.Pool = LightBeams.Glow("Pool" + i, root, b.PoolMaterial, PoolSize, faceCamera: false);
                beams[i] = b;
            }
            doorGlow = Glow("DoorGlow", 6f);
            alarmGlow = Glow("AlarmGlow", 9f); alarmGlow.color = AlarmRed;
            for (int e = 0; e < 2; e++) edgeGlow[e] = Glow("FloorEdge" + e, 5f);
            root.gameObject.SetActive(false);
        }
        private Light Glow(string name, float range)
        {
            var l = new GameObject(name).AddComponent<Light>(); l.transform.SetParent(root, false);
            l.type = LightType.Point; l.color = Cold; l.range = range; l.intensity = 0f; l.shadows = LightShadows.None;
            LightBeams.Own.Add(l); return l;
        }

        private void LateUpdate()
        {
            if (session == null || root == null) return;
            var course = session.Prison;
            bool running = session.Flow.State == GameFlowState.Running || session.Flow.State == GameFlowState.Caught;
            bool holding = running && course.Holding && stage != null && stage.Visible;
            bool spotted = running && course.Set >= 0 && course.Spotted[course.Set] && course.Phase != PrisonPhase.Stairs;
            int sequence = RouteSurface.SequenceAt(session.Runner.Z);
            int branch = PrisonCourse.BranchIndex(RouteSurface.ActivePlan, sequence);
            bool inSets = running && branch >= 0 && branch < PrisonCourse.Sets * PrisonCourse.SetLength;
            bool corridor = inSets && branch % PrisonCourse.SetLength >= 2;
            bool afterCell = inSets && branch % PrisonCourse.SetLength == 1 && !holding;

            bool alarm = spotted && (holding || afterCell) && SinceSpotted() < 1.6f;
            // Darkness: out within the first half second of the hold (with a flicker), half dark in the laser corridor; the
            // alarm keeps it dark so the red light reads.
            float want = holding || alarm ? 1f : corridor || afterCell ? CorridorDark : 0f;
            if (holding && course.HoldClock < BlackoutSeconds)
            {
                float u = course.HoldClock / BlackoutSeconds;
                want = u < .3f ? .3f : u < .45f ? .05f : u < .7f ? .75f : 1f;
                dark = want;
            }
            else dark = Mathf.MoveTowards(dark, want, Time.deltaTime / (want > dark ? .5f : 1.2f));
            WorldAtmosphere.Dim = dark;
            DimCorridorLights(dark);

            bool show = holding || alarm;
            Searching = show;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;
            root.position = stage.StopPoint; root.rotation = Quaternion.identity;

            // A faint cold glow on the cell door ahead and along the floor edges: the only things left to see in the dark.
            doorGlow.transform.localPosition = new Vector3(PrisonStage.WallX - 1.2f, 2.0f, PrisonStage.DoorAhead - .5f);
            doorGlow.intensity = 2.4f * dark;
            // Seen: a red wash over the runner's spot, flashing with the beams.
            bool redPhase = Mathf.Repeat((Time.time - spottedAt) * 5f, 1f) < .55f;
            alarmGlow.transform.localPosition = new Vector3(0f, 2.4f, 1.5f);
            alarmGlow.intensity = alarm ? (redPhase ? 10f : 4f) : 0f;
            for (int e = 0; e < 2; e++)
            {
                edgeGlow[e].transform.localPosition = new Vector3((e == 0 ? -1f : 1f) * (PrisonStage.WallX - .5f), .25f, 3.5f);
                edgeGlow[e].intensity = 1.1f * dark;
            }

            int count = course.Visit <= 1 ? 2 : 3;
            float clock = course.HoldClock, lead = course.Lead;
            float warn = Mathf.Clamp01((clock - BlackoutSeconds) / Mathf.Max(.1f, lead - BlackoutSeconds));
            var eye = Camera.main != null ? Camera.main.transform.position : root.position + Vector3.up * 1.6f;
            for (int i = 0; i < beams.Length; i++)
            {
                var b = beams[i];
                bool on = i < count;
                if (b.Guard != null) b.Guard.gameObject.SetActive(on);
                bool lit = on && (alarm || clock >= BlackoutSeconds);
                b.Source.gameObject.SetActive(lit);
                if (!on) continue;
                // The squad at the far end of the corridor, walking slowly toward the door while it searches.
                float side = count == 2 ? (i == 0 ? -1f : 1f) : i - 1f;
                float z = SquadAhead + SquadSpacing * i - Walk * Mathf.Max(0f, clock - BlackoutSeconds);
                var feet = new Vector3(side * 1.4f, 0f, Mathf.Max(PrisonStage.DoorAhead + 1.5f, z));
                if (b.Guard != null)
                {
                    b.Guard.localPosition = feet; b.Guard.localRotation = Quaternion.Euler(0f, 180f, 0f); b.Guard.localScale = Vector3.one * SquadScale;
                    if (b.Motion != null) { b.Motion.Play("AN_Guard_ChaseRun", 0, Mathf.Repeat(Time.time * .45f + i * .37f, 1f)); b.Motion.speed = 0f; }
                    b.Rim.intensity = 9f * dark; b.Top.intensity = 2.2f * dark;
                }
                b.Pool.gameObject.SetActive(false);
                if (!lit) continue;
                Vector3 target;
                if (alarm) target = new Vector3((i - (count - 1) * .5f) * .9f, .05f, 2.2f);
                else if (!course.LightOn)
                {
                    // The warning: the floor spots come up the corridor toward the door, swaying a little.
                    float wz = Mathf.Lerp(11f, 2f, Mathf.SmoothStep(0f, 1f, warn));
                    target = new Vector3(side * 1.2f + .5f * Mathf.Sin(Time.time * 2.1f + i * 1.7f), 0f, wz);
                }
                else
                {
                    // The sweep: aimed above and behind the runner, swinging wider than the corridor, the beams out of phase.
                    // Through the middle the shaft runs over the crouched head; swung wide it lands on the walls and the
                    // door ahead.
                    float p = course.LightProgress;
                    float x = Mathf.Sin((p * 2.2f + i * .5f) * Mathf.PI) * 6.5f;
                    target = new Vector3(x, 2.7f, -5f);
                }
                // The flashlight is in the guard's right hand (a little in front of it), else at hand height.
                b.Source.position = b.Hand != null ? b.Hand.position + Vector3.back * .15f : root.TransformPoint(feet + new Vector3(.3f, 1.2f, -.3f));
                var world = root.TransformPoint(target);
                var dir = (world - b.Source.position).normalized;
                // Where the beam lands: the first wall or the floor along it (the corridor is a box around the stop).
                var from = root.InverseTransformPoint(b.Source.position);
                var landing = Land(from, root.InverseTransformDirection(dir), out var normal, out float length);
                // The cone stops short of the eye: from inside a cone the whole screen would wash over.
                float toEye = Vector3.Dot(eye - b.Source.position, dir);
                float cone = Mathf.Max(1f, Mathf.Min(length, toEye - EyeMargin));
                b.Source.rotation = Quaternion.LookRotation(dir);
                b.Cone.localScale = new Vector3(ConeSpread * cone, ConeSpread * cone, cone);
                LightBeams.Axis(b.ConeMaterial, dir);
                // The pool shows where the beam lands in front of the eye.
                bool pool = length < 40f && landing.z > .8f;
                b.Pool.gameObject.SetActive(pool);
                if (pool)
                {
                    b.Pool.localPosition = landing + normal * .03f; b.Pool.localRotation = Quaternion.LookRotation(-normal);
                    b.Pool.localScale = Vector3.one * PoolSize * Mathf.Lerp(.8f, 1.3f, Mathf.InverseLerp(4f, 16f, length));
                }
                var color = alarm ? (redPhase ? AlarmRed : AlarmRed * .5f) : Warm;
                float fade = alarm ? 1f : Mathf.Clamp01((clock - BlackoutSeconds) / .25f);
                LightBeams.Tint(b.ConeMaterial, color * (alarm ? 2.4f : .9f) * fade);
                LightBeams.Tint(b.DotMaterial, color * 3.2f * fade);
                LightBeams.Tint(b.PoolMaterial, color * (alarm ? 1.6f : .85f) * fade);
                b.Spot.color = alarm ? AlarmRed : Warm; b.Spot.range = Mathf.Min(length, 30f) + 6f; b.Spot.intensity = (alarm ? 45f : 34f) * fade;
            }
        }

        // The first wall (x = +-WallX) or the floor a ray from `from` along `dir` meets, in the stop's frame; 60 m if none.
        private static Vector3 Land(Vector3 from, Vector3 dir, out Vector3 normal, out float distance)
        {
            distance = 60f; normal = Vector3.back;
            float wall = PrisonStage.WallX - .05f;
            if (dir.x > 1e-3f) Nearer((wall - from.x) / dir.x, Vector3.left, ref distance, ref normal);
            if (dir.x < -1e-3f) Nearer((-wall - from.x) / dir.x, Vector3.right, ref distance, ref normal);
            if (dir.y < -1e-3f) Nearer((.02f - from.y) / dir.y, Vector3.up, ref distance, ref normal);
            return from + dir * distance;
        }
        private static void Nearer(float t, Vector3 n, ref float distance, ref Vector3 normal) { if (t > 0f && t < distance) { distance = t; normal = n; } }

        private float spottedAt = -10f; private int lastAlarms;
        private float SinceSpotted()
        {
            if (session.Prison.Alarms != lastAlarms) { lastAlarms = session.Prison.Alarms; if (lastAlarms > 0) spottedAt = Time.time; }
            return Time.time - spottedAt;
        }

        // The corridor's own lamps near the runner go out with the blackout and come back after.
        private void DimCorridorLights(float amount)
        {
            if (amount <= .001f)
            {
                if (dimmed.Count == 0 && glowing.Count == 0) return;
                foreach (var pair in dimmed) if (pair.Key != null) pair.Key.intensity = pair.Value;
                foreach (var pair in glowing) if (pair.Key != null) pair.Key.SetColor(Emission, pair.Value);
                dimmed.Clear(); glowing.Clear(); return;
            }
            if (dimmed.Count == 0 || Time.frameCount % 30 == 0)
                foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (dimmed.ContainsKey(light) || LightBeams.Own.Contains(light) || light == WorldAtmosphere.ManagedFill) continue;
                    float dz = light.transform.position.z - session.Runner.Z;
                    if (light.type != LightType.Directional && (dz > 90f || dz < -30f)) continue;
                    dimmed[light] = light.intensity;
                }
            if (glowing.Count == 0 || Time.frameCount % 30 == 0)
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    float dz = r.bounds.center.z - session.Runner.Z;
                    if (dz > 90f || dz < -30f) continue;
                    foreach (var m in r.sharedMaterials)
                        if (m != null && !glowing.ContainsKey(m) && m.HasProperty(Emission) && m.IsKeywordEnabled("_EMISSION") && m.GetColor(Emission).maxColorComponent > .01f)
                            glowing[m] = m.GetColor(Emission);
                }
            float lit = 1f - amount * .99f;
            foreach (var pair in dimmed) if (pair.Key != null) pair.Key.intensity = pair.Value * lit;
            foreach (var pair in glowing) if (pair.Key != null) pair.Key.SetColor(Emission, pair.Value * (1f - amount * .985f));
        }

        // For capture logs: what still lights the scene.
        public string Describe()
        {
            var text = new System.Text.StringBuilder();
            text.Append("dark ").Append(dark.ToString("0.00")).Append(" ambient ").Append(RenderSettings.ambientLight).Append(" fog ").Append(RenderSettings.fogColor)
                .Append(" dimmed lights ").Append(dimmed.Count).Append(" glowing mats ").Append(glowing.Count);
            foreach (var m in glowing.Keys) if (m != null) text.Append(' ').Append(m.name);
            return text.ToString();
        }

        private void OnDisable() { WorldAtmosphere.Dim = 0f; DimCorridorLights(0f); }
    }
}

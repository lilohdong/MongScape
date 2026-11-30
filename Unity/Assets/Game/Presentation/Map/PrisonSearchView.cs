using System.Collections.Generic;
using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // The blackout search of the prison remake (plan mongscape-prison-remake 1), drawn over PrisonCourse's hold at a cell door:
    //   0 .. 0.5 s   the lights go out (a short flicker). Almost black: only the cell door and the floor faintly, a cold glow.
    //   0.5 .. lead  the guards' flashlights at the far end of the corridor; their spots on the floor come up toward the door
    //                (the warning, no text).
    //   sweep        the beams pass over the door at standing height, left and right: crouched, they go over the runner.
    //   seen         the beams turn alarm red and hold on the runner, flashing.
    // After the hold the lights come back dim. The laser corridor (the flat chunk after the cell) stays half dark.
    // WorldAtmosphere.Dim dims the ambient and fill light; the corridor's own lights near the runner are dimmed here.
    public sealed class PrisonSearchView : MonoBehaviour
    {
        public const float BlackoutSeconds = .5f;
        private static readonly Color Warm = new Color(1f, .906f, .64f), AlarmRed = new Color(.8f, .086f, .043f), Cold = new Color(.44f, .72f, .94f);
        private const float CorridorDark = .62f;
        private RunSession session;
        private PrisonStage stage;
        private Transform root;
        private readonly Beam[] beams = new Beam[3];
        private Light doorGlow;
        private readonly Dictionary<Light, float> dimmed = new Dictionary<Light, float>();
        // Glowing materials near the runner (the corridor's lamp strips): dimmed with the lights. Shared materials, so every
        // copy of the lamp dims together, which is what lights out means anyway.
        private readonly Dictionary<Material, Color> glowing = new Dictionary<Material, Color>();
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private float dark;
        public float Darkness => dark;

        private sealed class Beam
        {
            public Transform Source, Cone, Dot; public Light Spot; public Material ConeMaterial, DotMaterial;
        }

        public void Configure(RunSession run, PrisonStage door)
        {
            session = run; stage = door;
            root = new GameObject("PrisonSearch").transform; root.SetParent(transform, false);
            var cone = LightBeams.Cone(.05f, 1f);
            for (int i = 0; i < beams.Length; i++)
            {
                var b = new Beam();
                b.Source = new GameObject("Flashlight" + i).transform; b.Source.SetParent(root, false);
                b.ConeMaterial = LightBeams.Material(Warm * .5f, 1.6f, .1f, nearFade: 2.5f, softFade: .9f);
                b.Cone = LightBeams.Part("Cone", b.Source, cone, b.ConeMaterial);
                b.DotMaterial = LightBeams.Material(Warm * 3f, radial: true);
                b.Dot = LightBeams.Glow("Lens", b.Source, b.DotMaterial, .55f);
                b.Spot = b.Source.gameObject.AddComponent<Light>();
                b.Spot.type = LightType.Spot; b.Spot.spotAngle = 22f; b.Spot.innerSpotAngle = 16f; b.Spot.color = Warm; b.Spot.shadows = LightShadows.None;
                LightBeams.Own.Add(b.Spot);
                beams[i] = b;
            }
            var glow = new GameObject("DoorGlow"); glow.transform.SetParent(root, false);
            doorGlow = glow.AddComponent<Light>(); doorGlow.type = LightType.Point; doorGlow.color = Cold; doorGlow.range = 6f; doorGlow.intensity = 0f; doorGlow.shadows = LightShadows.None; LightBeams.Own.Add(doorGlow);
            root.gameObject.SetActive(false);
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
            bool corridor = running && branch >= 0 && branch < PrisonCourse.Sets * 3 && branch % 3 == 2;
            bool afterCell = running && branch >= 0 && branch < PrisonCourse.Sets * 3 && branch % 3 == 1 && !holding;

            // Darkness: out within the first half second of the hold (with a flicker), half dark in the laser corridor.
            float want = holding ? 1f : corridor || afterCell ? CorridorDark : 0f;
            if (holding && course.HoldClock < BlackoutSeconds)
            {
                float u = course.HoldClock / BlackoutSeconds;
                want = u < .3f ? .3f : u < .45f ? .05f : u < .7f ? .75f : 1f;
                dark = want;
            }
            else dark = Mathf.MoveTowards(dark, want, Time.deltaTime / (want > dark ? .5f : 1.2f));
            WorldAtmosphere.Dim = dark;
            DimCorridorLights(dark);

            bool alarm = spotted && (holding || afterCell) && SinceSpotted() < 1.6f;
            bool show = holding || alarm;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;
            root.position = stage.StopPoint; root.rotation = Quaternion.identity;

            // A faint cold glow on the cell door ahead and the floor before it: the only thing left to see in the dark.
            doorGlow.transform.localPosition = new Vector3(PrisonStage.WallX - 1.2f, 2.0f, PrisonStage.DoorAhead - .5f);
            doorGlow.intensity = 2.2f * dark;

            int count = course.Visit <= 1 ? 2 : 3;
            float clock = course.HoldClock, lead = course.Lead;
            float warn = Mathf.Clamp01((clock - BlackoutSeconds) / Mathf.Max(.1f, lead - BlackoutSeconds));
            var eye = Camera.main != null ? Camera.main.transform.position : root.position + Vector3.up * 1.6f;
            for (int i = 0; i < beams.Length; i++)
            {
                var b = beams[i];
                bool on = i < count && (alarm || clock >= BlackoutSeconds);
                b.Source.gameObject.SetActive(on);
                if (!on) continue;
                // The guards stand at the far end of the corridor, flashlights at hand height.
                float side = count == 2 ? (i == 0 ? -1f : 1f) : i - 1f;
                var source = new Vector3(side * 1.5f, 1.45f + .1f * i, 15f + 2.5f * i);
                Vector3 target;
                // Seen: every beam drops onto the runner's feet, red.
                if (alarm) target = new Vector3((i - (count - 1) * .5f) * .8f, .1f, 2f);
                else if (!course.LightOn)
                {
                    // The warning: the floor spots come up the corridor toward the door, swaying a little.
                    float z = Mathf.Lerp(11f, 2f, Mathf.SmoothStep(0f, 1f, warn));
                    target = new Vector3(side * 1.2f + .5f * Mathf.Sin(Time.time * 2.1f + i * 1.7f), 0f, z);
                }
                else
                {
                    // The sweep: wall to wall at standing height just ahead, over a crouched head, the beams out of phase.
                    float p = course.LightProgress;
                    float x = Mathf.Sin((p * 2.2f + i * .5f) * Mathf.PI) * 3.0f;
                    target = new Vector3(x, 1.5f, Mathf.Lerp(4f, 1f, p));
                }
                b.Source.localPosition = source;
                var world = root.TransformPoint(target);
                var dir = world - b.Source.position; float length = dir.magnitude;
                // The cone stops short of the eye: from inside a cone the whole screen would wash over.
                float toEye = Vector3.Dot(eye - b.Source.position, dir.normalized);
                float cone = Mathf.Max(1f, Mathf.Min(length, toEye - 3.5f));
                b.Source.rotation = Quaternion.LookRotation(dir.normalized);
                // Cone half angle about 6 degrees: 0.1 m radius per metre.
                b.Cone.localScale = new Vector3(.1f * cone, .1f * cone, cone);
                var color = alarm ? (Mathf.Repeat(Time.time * 5f, 1f) < .55f ? AlarmRed : AlarmRed * .45f) : Warm;
                float fade = alarm ? 1f : Mathf.Clamp01((clock - BlackoutSeconds) / .25f);
                LightBeams.Tint(b.ConeMaterial, color * (alarm ? 1.2f : .9f) * fade);
                LightBeams.Tint(b.DotMaterial, color * 3.2f * fade);
                b.Spot.color = alarm ? AlarmRed : Warm; b.Spot.range = length + 6f; b.Spot.intensity = (alarm ? 26f : 16f) * fade;
            }
        }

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
                    if (light.type != LightType.Directional && (dz > 60f || dz < -30f)) continue;
                    dimmed[light] = light.intensity;
                }
            if (glowing.Count == 0 || Time.frameCount % 30 == 0)
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    float dz = r.bounds.center.z - session.Runner.Z;
                    if (dz > 60f || dz < -30f) continue;
                    foreach (var m in r.sharedMaterials)
                        if (m != null && !glowing.ContainsKey(m) && m.HasProperty(Emission) && m.IsKeywordEnabled("_EMISSION") && m.GetColor(Emission).maxColorComponent > .01f)
                            glowing[m] = m.GetColor(Emission);
                }
            float lit = 1f - amount * .95f;
            foreach (var pair in dimmed) if (pair.Key != null) pair.Key.intensity = pair.Value * lit;
            foreach (var pair in glowing) if (pair.Key != null) pair.Key.SetColor(Emission, pair.Value * (1f - amount * .9f));
        }

        // For capture logs: what still lights the scene.
        public string Describe()
        {
            var text = new System.Text.StringBuilder();
            text.Append("dark ").Append(dark.ToString("0.00")).Append(" ambient ").Append(RenderSettings.ambientLight).Append(" mode ").Append(RenderSettings.ambientMode)
                .Append(" dimmed lights ").Append(dimmed.Count).Append(" glowing mats ").Append(glowing.Count).Append(" |");
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                float dz = light.transform.position.z - session.Runner.Z;
                if (!light.isActiveAndEnabled || light.intensity <= .01f || light.type != LightType.Directional && (dz > 40f || dz < -15f)) continue;
                text.Append(' ').Append(light.name).Append('/').Append(light.type).Append('/').Append(light.intensity.ToString("0.00")).Append('/').Append(light.bakingOutput.isBaked ? "baked" : "rt")
                    .Append(LightBeams.Own.Contains(light) ? "/own" : "").Append(';');
            }
            return text.ToString();
        }

        private void OnDisable() { WorldAtmosphere.Dim = 0f; DimCorridorLights(0f); }
    }
}

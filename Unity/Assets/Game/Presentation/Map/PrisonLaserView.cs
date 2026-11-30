using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // The laser corridor of the prison remake (PrisonLasers): red beams wall to wall over the flat chunk after each cell.
    // Each beam: a hot thin core (blooms), a wide soft glow (the beam seen in the haze), an emitter box on each wall with a
    // glow dot and a small red light at its end. A low haze drifts in the corridor. The warning is the beam itself: two
    // blinks and brighter just before it (PrisonLasers.Brightness). A touched beam flashes white-hot and pulses for a moment.
    public sealed class PrisonLaserView : MonoBehaviour
    {
        private const int Max = 5;
        private static readonly Color Red = new Color(1f, .07f, .04f), Hot = new Color(1f, .55f, .45f);
        private RunSession session;
        private Transform root;
        private readonly Laser[] lasers = new Laser[Max];
        private ParticleSystem haze;
        private Light alarmLight;
        private int shownSequence = -1, touchedSet = -1, touchedBeam = -1;
        private float touchedAt = -10f;

        private sealed class Laser
        {
            public Transform Root, Core, Glow; public Material CoreMaterial, GlowMaterial, DotMaterial; public Light[] Ends = new Light[2];
        }

        public void Configure(RunSession run)
        {
            session = run;
            session.LaserTouched += (set, beam) => { touchedSet = set; touchedBeam = beam; touchedAt = Time.time; };
            root = new GameObject("PrisonLasers").transform; root.SetParent(transform, false);
            var tube = LightBeams.Cone(1f, 1f, 12);
            var shader = RuntimeShader.Find(RuntimeShader.Lit);
            var metal = new Material(shader) { color = new Color(.2f, .24f, .27f) };
            if (metal.HasProperty("_BaseColor")) metal.SetColor("_BaseColor", new Color(.2f, .24f, .27f));
            for (int i = 0; i < Max; i++)
            {
                var l = new Laser { Root = new GameObject("Laser" + i).transform };
                l.Root.SetParent(root, false);
                l.CoreMaterial = LightBeams.Material(Red * 4f, .3f, 1f);
                l.GlowMaterial = LightBeams.Material(Red * .5f, 2.2f, 1f);
                l.DotMaterial = LightBeams.Material(Red * 3f, radial: true);
                l.Core = LightBeams.Part("Core", l.Root, tube, l.CoreMaterial);
                l.Glow = LightBeams.Part("Glow", l.Root, tube, l.GlowMaterial);
                for (int e = 0; e < 2; e++)
                {
                    float x = e == 0 ? -PrisonStage.WallX : PrisonStage.WallX;
                    var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = "Emitter" + e;
                    Destroy(box.GetComponent<Collider>());
                    box.transform.SetParent(l.Root, false); box.transform.localPosition = new Vector3(x - Mathf.Sign(x) * .06f, 0f, 0f);
                    box.transform.localScale = new Vector3(.12f, .16f, .2f);
                    box.GetComponent<Renderer>().sharedMaterial = metal;
                    LightBeams.Glow("Dot" + e, l.Root, l.DotMaterial, .45f).localPosition = new Vector3(x - Mathf.Sign(x) * .14f, 0f, 0f);
                    var end = new GameObject("EndLight" + e).AddComponent<Light>();
                    end.transform.SetParent(l.Root, false); end.transform.localPosition = new Vector3(x - Mathf.Sign(x) * .3f, 0f, 0f);
                    end.type = LightType.Point; end.color = Red; end.range = 1.6f; end.intensity = 2f; end.shadows = LightShadows.None;
                    l.Ends[e] = end; LightBeams.Own.Add(end);
                }
                lasers[i] = l;
            }
            haze = MakeHaze(root);
            // The alarm on a touch: a red wash over the runner for a moment.
            alarmLight = new GameObject("LaserAlarm").AddComponent<Light>(); alarmLight.transform.SetParent(root, false);
            alarmLight.type = LightType.Point; alarmLight.color = Red; alarmLight.range = 14f; alarmLight.intensity = 0f; alarmLight.shadows = LightShadows.None; LightBeams.Own.Add(alarmLight);
            root.gameObject.SetActive(false);
        }

        // Slow soft puffs low in the corridor, faintly lit: what makes the beams read as light in smoke.
        private static ParticleSystem MakeHaze(Transform parent)
        {
            var go = new GameObject("Haze"); go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.playOnAwake = false; main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 12f); main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .2f);
            main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 3.8f); main.maxParticles = 90; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = new Color(.55f, .6f, .68f, .07f); main.prewarm = true;
            var emission = ps.emission; emission.rateOverTime = 8f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(6.2f, 1.2f, RouteSurface.Length);
            shape.position = new Vector3(0f, .9f, RouteSurface.Length * .5f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = LightBeams.Material(Color.white, radial: true, vertexColor: true);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        private void LateUpdate()
        {
            if (session == null || root == null) return;
            var plan = RouteSurface.ActivePlan;
            int runner = RouteSurface.SequenceAt(session.Runner.Z);
            int start = PrisonCourse.BranchStart(plan, runner);
            bool running = session.Flow.State == GameFlowState.Running || session.Flow.State == GameFlowState.Caught;
            // The corridor shown: the flat chunk of the set the runner is in (seen from its cell on).
            int sequence = -1, set = -1;
            if (running && start >= 0 && !TutorialCourse.PrisonChapter)
                for (int s = 0; s < PrisonCourse.Sets && sequence < 0; s++)
                {
                    int flat = start + s * 3 + 2;
                    if (runner >= flat - 1 && runner <= flat) { sequence = flat; set = s; }
                }
            bool show = sequence >= 0;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) { shownSequence = -1; return; }
            if (sequence != shownSequence) { shownSequence = sequence; haze.Clear(); haze.Play(); }
            float z0 = sequence * RouteSurface.Length;
            RouteSurface.Sample(z0, out float x0, out float y0);
            root.position = new Vector3(x0, y0, z0);
            var beams = PrisonLasers.Layout(session.Prison.Visit);
            float speed = Mathf.Max(1f, session.CurrentSpeed);
            // The alarm after a touch: every beam pulses, the corridor washes red (1.2 s).
            float alarm = set == touchedSet ? Mathf.Clamp01(1f - (Time.time - touchedAt) / 1.2f) : 0f;
            float pulse = alarm > 0f ? (Mathf.Repeat(Time.time * 6f, 1f) < .5f ? 1f : .35f) * alarm : 0f;
            alarmLight.transform.position = new Vector3(session.Runner.X + x0, y0 + 2.6f, session.Runner.Z + 1.5f);
            alarmLight.intensity = 9f * pulse;
            for (int i = 0; i < Max; i++)
            {
                var l = lasers[i];
                // A beam past the end of this chunk has no corridor to stand in yet (the corridor is one flat chunk today).
                bool on = i < beams.Length && beams[i].Z < RouteSurface.Length;
                l.Root.gameObject.SetActive(on);
                if (!on) continue;
                var beam = beams[i];
                float z = z0 + beam.Z;
                RouteSurface.Sample(z, out float x, out float y);
                l.Root.position = new Vector3(x, y + PrisonLasers.Height(beam, Time.time), z);
                float ahead = (z - session.Runner.Z) / speed;
                float bright = PrisonLasers.Brightness(ahead);
                float hit = set == touchedSet && i == touchedBeam ? Mathf.Clamp01(1f - (Time.time - touchedAt) / 1.2f) : 0f;
                if (hit > 0f) bright = Mathf.Lerp(bright, Mathf.Repeat(Time.time * 8f, 1f) < .5f ? 3.4f : 1.6f, hit);
                else bright *= 1f + .8f * pulse;
                var color = Color.Lerp(Red, Hot, hit * .8f);
                // Along x: the tube runs +Z, turned to cross the corridor wall to wall.
                float width = PrisonStage.WallX * 2f;
                l.Core.localPosition = l.Glow.localPosition = new Vector3(-PrisonStage.WallX, 0f, 0f);
                l.Core.localRotation = l.Glow.localRotation = Quaternion.Euler(0f, 90f, 0f);
                l.Core.localScale = new Vector3(.011f, .011f, width);
                l.Glow.localScale = new Vector3(.075f + .04f * hit, .075f + .04f * hit, width);
                LightBeams.Tint(l.CoreMaterial, color * 4f * bright);
                LightBeams.Tint(l.GlowMaterial, color * .55f * bright);
                LightBeams.Tint(l.DotMaterial, color * 2.6f * bright);
                foreach (var end in l.Ends) end.intensity = 2.2f * bright;
            }
        }
    }
}

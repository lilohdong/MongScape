using Mongscape.Domain;
using UnityEngine;

namespace Mongscape.Presentation.Map
{
    // The laser corridor of the prison remake (PrisonLasers): red beams over the corridor chunks after each cell.
    //   Ankle: one thin beam wall to wall low over the floor.
    //   Chest: two thick beams one over the other, so it reads apart from the ankle beam from far away.
    //   Sweep: one beam floor to ceiling sliding wall to wall, its emitters riding rails on the floor and the ceiling.
    // Each beam: a hot core (blooms), a soft glow (the beam seen in the haze), emitter boxes with a glow dot and a small red
    // light at the ends. A low haze drifts in the corridor. The warning is the beam itself: two blinks and brighter just
    // before it (PrisonLasers.Brightness). A touched beam flashes white-hot, every beam pulses and the corridor washes red.
    // The corridor is armed after the search: while the blackout search runs (PrisonSearchView.Searching) it stays off.
    public sealed class PrisonLaserView : MonoBehaviour
    {
        private const int Max = 5, Tubes = 2;
        private static readonly Color Red = new Color(1f, .07f, .04f), Hot = new Color(1f, .55f, .45f);
        private RunSession session;
        private PrisonSearchView search;
        private Transform root;
        private readonly Laser[] lasers = new Laser[Max];
        private ParticleSystem haze;
        private Light alarmLight;
        private int shownSet = -1, touchedSet = -1, touchedBeam = -1;
        private float touchedAt = -10f;
        // Whether the corridor is drawn now (for captures).
        public bool Shown => root != null && root.gameObject.activeSelf;

        private sealed class Laser
        {
            public Transform Root; public Transform[] Core = new Transform[Tubes], Glow = new Transform[Tubes];
            public Transform[] Emitters = new Transform[2 * Tubes]; public Transform[] Dots = new Transform[2 * Tubes];
            public Material CoreMaterial, GlowMaterial, DotMaterial, StripMaterial; public Light[] Ends = new Light[2];
            // A post on each wall from the floor up to the beam, with a glowing strip up its face: the beam's height reads
            // from far away (a knee-high stub for the ankle beam, a chest-high pillar for the chest pair).
            public Transform[] Posts = new Transform[2], Strips = new Transform[2];
        }
        // Post size: width, how far it stands out of the wall, and how far it reaches over the beam.
        private const float PostWidth = .18f, PostOver = .14f;

        public void Configure(RunSession run, PrisonSearchView searchView)
        {
            session = run; search = searchView;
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
                for (int t = 0; t < Tubes; t++)
                {
                    l.Core[t] = LightBeams.Part("Core" + t, l.Root, tube, l.CoreMaterial);
                    l.Glow[t] = LightBeams.Part("Glow" + t, l.Root, tube, l.GlowMaterial);
                }
                for (int e = 0; e < 2 * Tubes; e++)
                {
                    var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = "Emitter" + e;
                    Destroy(box.GetComponent<Collider>());
                    box.transform.SetParent(l.Root, false); box.GetComponent<Renderer>().sharedMaterial = metal;
                    l.Emitters[e] = box.transform;
                    l.Dots[e] = LightBeams.Glow("Dot" + e, l.Root, l.DotMaterial, .45f);
                }
                l.StripMaterial = LightBeams.Material(Red * 1.5f, .6f, 1f);
                for (int e = 0; e < 2; e++)
                {
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cube); post.name = "Post" + e;
                    Destroy(post.GetComponent<Collider>());
                    post.transform.SetParent(l.Root, false); post.GetComponent<Renderer>().sharedMaterial = metal;
                    l.Posts[e] = post.transform;
                    l.Strips[e] = LightBeams.Part("Strip" + e, l.Root, tube, l.StripMaterial);
                }
                for (int e = 0; e < 2; e++)
                {
                    var end = new GameObject("EndLight" + e).AddComponent<Light>(); end.transform.SetParent(l.Root, false);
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
            main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 3.8f); main.maxParticles = 160; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = new Color(.55f, .6f, .68f, .07f); main.prewarm = true;
            var emission = ps.emission; emission.rateOverTime = 14f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(6.2f, 1.2f, PrisonLasers.Length);
            shape.position = new Vector3(0f, .9f, PrisonLasers.Length * .5f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = LightBeams.Material(Color.white, radial: true, vertexColor: true);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        // A tube from a to b (local to the laser) with its core and glow radii.
        private static void Tube(Transform core, Transform glow, Vector3 a, Vector3 b, float coreRadius, float glowRadius)
        {
            var d = b - a; float len = d.magnitude; var rot = Quaternion.LookRotation(d / len, Mathf.Abs(d.y) > .9f * len ? Vector3.forward : Vector3.up);
            core.localPosition = glow.localPosition = a; core.localRotation = glow.localRotation = rot;
            core.localScale = new Vector3(coreRadius, coreRadius, len); glow.localScale = new Vector3(glowRadius, glowRadius, len);
        }

        private void LateUpdate()
        {
            if (session == null || root == null) return;
            var plan = RouteSurface.ActivePlan;
            int runner = RouteSurface.SequenceAt(session.Runner.Z);
            int start = PrisonCourse.BranchStart(plan, runner);
            bool running = session.Flow.State == GameFlowState.Running || session.Flow.State == GameFlowState.Caught;
            // The corridor shown: the one of the set the runner is in, from its cell on, once the search is over.
            int set = -1;
            if (running && start >= 0 && !(search != null && search.Searching))
                for (int s = 0; s < (TutorialCourse.PrisonChapter ? 1 : PrisonCourse.Sets) && set < 0; s++)
                {
                    int first = start + PrisonCourse.CorridorIndex(s);
                    if (runner >= first - 1 && runner < first + PrisonCourse.CorridorChunks) set = s;
                }
            bool show = set >= 0;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) { shownSet = -1; return; }
            if (set != shownSet) { shownSet = set; haze.Clear(); haze.Play(); }
            float z0 = (start + PrisonCourse.CorridorIndex(set)) * RouteSurface.Length;
            RouteSurface.Sample(z0, out float x0, out float y0);
            root.position = new Vector3(x0, y0, z0);
            var beams = session.Prison.Lasers;
            float speed = Mathf.Max(1f, session.CurrentSpeed), clock = session.Elapsed;
            // The alarm after a touch: every beam pulses, the corridor washes red (1.2 s).
            float alarm = set == touchedSet ? Mathf.Clamp01(1f - (Time.time - touchedAt) / 1.2f) : 0f;
            float pulse = alarm > 0f ? (Mathf.Repeat(Time.time * 6f, 1f) < .5f ? 1f : .35f) * alarm : 0f;
            alarmLight.transform.position = new Vector3(session.Runner.X + x0, y0 + 2.6f, session.Runner.Z + 1.5f);
            alarmLight.intensity = 9f * pulse;
            float wall = PrisonStage.WallX;
            for (int i = 0; i < Max; i++)
            {
                var l = lasers[i];
                bool on = i < beams.Length;
                l.Root.gameObject.SetActive(on);
                if (!on) continue;
                var beam = beams[i];
                float z = z0 + beam.Z;
                RouteSurface.Sample(z, out float x, out float y);
                l.Root.position = new Vector3(x, y, z);
                float ahead = (z - session.Runner.Z) / speed;
                float bright = PrisonLasers.Brightness(ahead);
                float hit = set == touchedSet && i == touchedBeam ? Mathf.Clamp01(1f - (Time.time - touchedAt) / 1.2f) : 0f;
                if (hit > 0f) bright = Mathf.Lerp(bright, Mathf.Repeat(Time.time * 8f, 1f) < .5f ? 3.4f : 1.6f, hit);
                else bright *= 1f + .8f * pulse;
                var color = Color.Lerp(Red, Hot, hit * .8f);
                // Shape by kind: (a, b) end points of each tube, how many tubes, their radii.
                int tubes = beam.Kind == LaserKind.Chest ? 2 : 1;
                float h = PrisonLasers.Height(beam, clock);
                float core = beam.Kind == LaserKind.Chest ? .02f : .011f, glow = (beam.Kind == LaserKind.Chest ? .12f : .075f) + .04f * hit;
                for (int t = 0; t < Tubes; t++)
                {
                    bool tubeOn = t < tubes;
                    l.Core[t].gameObject.SetActive(tubeOn); l.Glow[t].gameObject.SetActive(tubeOn);
                    l.Emitters[2 * t].gameObject.SetActive(tubeOn); l.Emitters[2 * t + 1].gameObject.SetActive(tubeOn);
                    l.Dots[2 * t].gameObject.SetActive(tubeOn); l.Dots[2 * t + 1].gameObject.SetActive(tubeOn);
                    if (!tubeOn) continue;
                    Vector3 a, b;
                    if (beam.Kind == LaserKind.Sweep)
                    {
                        float sx = PrisonLasers.SweepX(clock);
                        a = new Vector3(sx, .05f, 0f); b = new Vector3(sx, PrisonLasers.SweepHeight, 0f);
                    }
                    else
                    {
                        float ty = beam.Kind == LaserKind.Chest ? h + (t == 0 ? -1f : 1f) * PrisonLasers.ChestSpread : h;
                        a = new Vector3(-wall, ty, 0f); b = new Vector3(wall, ty, 0f);
                    }
                    Tube(l.Core[t], l.Glow[t], a, b, core, glow);
                    bool vertical = beam.Kind == LaserKind.Sweep;
                    var inward = vertical ? Vector3.up : Vector3.right;
                    l.Emitters[2 * t].localPosition = a - inward * .06f; l.Emitters[2 * t + 1].localPosition = b + inward * .06f;
                    l.Emitters[2 * t].localScale = l.Emitters[2 * t + 1].localScale = vertical ? new Vector3(.2f, .12f, .2f) : new Vector3(.12f, .14f, .2f);
                    l.Dots[2 * t].localPosition = a + inward * .1f; l.Dots[2 * t + 1].localPosition = b - inward * .1f;
                    if (t == 0) { l.Ends[0].transform.localPosition = a + inward * .3f; l.Ends[1].transform.localPosition = b - inward * .3f; }
                }
                // The posts: the beam's height as a pillar on each wall (the sweep has its own rails instead).
                bool posts = beam.Kind != LaserKind.Sweep;
                float top = (beam.Kind == LaserKind.Chest ? h + PrisonLasers.ChestSpread : h) + PostOver;
                for (int e = 0; e < 2; e++)
                {
                    l.Posts[e].gameObject.SetActive(posts); l.Strips[e].gameObject.SetActive(posts);
                    if (!posts) continue;
                    float side = e == 0 ? -1f : 1f;
                    l.Posts[e].localPosition = new Vector3(side * (wall - PostWidth * .5f), top * .5f, 0f);
                    l.Posts[e].localScale = new Vector3(PostWidth, top, PostWidth);
                    var strip = new Vector3(side * (wall - PostWidth - .02f), .04f, 0f);
                    l.Strips[e].localPosition = strip; l.Strips[e].localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
                    l.Strips[e].localScale = new Vector3(.025f, .025f, top - .08f);
                }
                LightBeams.Tint(l.StripMaterial, color * 1.6f * bright);
                LightBeams.Tint(l.CoreMaterial, color * 4f * bright);
                LightBeams.Tint(l.GlowMaterial, color * .55f * bright);
                LightBeams.Tint(l.DotMaterial, color * 2.6f * bright);
                foreach (var end in l.Ends) end.intensity = 2.2f * bright;
            }
        }
    }
}

using UnityEngine;
using UnityEngine.Rendering;

namespace Mongscape.Presentation.Map
{
    // Light seen in the air for the prison remake (Mongscape/LightBeam): flashlight cones, laser glow, glow dots and haze.
    // Beam meshes run along +Z over one metre (scale z = length); uv.y goes 0 at the source to 1 at the far end.
    public static class LightBeams
    {
        public const string ShaderPath = "MongscapePrison/LightBeam";
        private static Shader shader;
        private static Mesh quad;

        public static Material Material(Color color, float edge = 1.5f, float endFade = .15f, bool radial = false, bool vertexColor = false, float nearFade = 0f, float softFade = 0f)
        {
            if (shader == null) shader = RuntimeShader.Find(Resources.Load<Shader>(ShaderPath), "Mongscape/LightBeam");
            var m = new Material(shader) { name = radial ? "LightGlow" : "LightBeam" };
            m.SetColor("_BaseColor", color); m.SetFloat("_EdgePower", edge); m.SetFloat("_EndFade", endFade);
            m.SetFloat("_Radial", radial ? 1f : 0f); m.SetFloat("_VertexColor", vertexColor ? 1f : 0f); m.SetFloat("_NearFade", nearFade); m.SetFloat("_SoftFade", softFade);
            return m;
        }

        // An open cone (or a tube when r0 == r1) from z 0 (radius r0) to z 1 (radius r1).
        public static Mesh Cone(float r0, float r1, int segments = 24)
        {
            var mesh = new Mesh { name = "LightBeamCone" };
            var v = new Vector3[(segments + 1) * 2]; var n = new Vector3[v.Length]; var uv = new Vector2[v.Length];
            var tri = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f; float c = Mathf.Cos(a), s = Mathf.Sin(a);
                v[i * 2] = new Vector3(c * r0, s * r0, 0f); v[i * 2 + 1] = new Vector3(c * r1, s * r1, 1f);
                var normal = new Vector3(c, s, -(r1 - r0)).normalized;
                n[i * 2] = n[i * 2 + 1] = normal;
                uv[i * 2] = new Vector2(i / (float)segments, 0f); uv[i * 2 + 1] = new Vector2(i / (float)segments, 1f);
                if (i == segments) continue;
                int t = i * 6, b = i * 2;
                tri[t] = b; tri[t + 1] = b + 1; tri[t + 2] = b + 2; tri[t + 3] = b + 2; tri[t + 4] = b + 1; tri[t + 5] = b + 3;
            }
            mesh.vertices = v; mesh.normals = n; mesh.uv = uv; mesh.triangles = tri;
            mesh.bounds = new Bounds(new Vector3(0, 0, .5f), new Vector3(Mathf.Max(r0, r1) * 2f, Mathf.Max(r0, r1) * 2f, 1f));
            return mesh;
        }

        public static Transform Part(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off;
            return go.transform;
        }

        // A round glow that always faces the camera (or, faceCamera false, lies as placed: a pool of light on a surface, its
        // lit side toward local -z).
        public static Transform Glow(string name, Transform parent, Material material, float size, bool faceCamera = true)
        {
            if (quad == null)
            {
                quad = new Mesh { name = "LightGlowQuad" };
                quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f) };
                quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            }
            var t = Part(name, parent, quad, material);
            t.localScale = Vector3.one * size;
            if (faceCamera) t.gameObject.AddComponent<FaceCamera>();
            return t;
        }

        // Lights of the prison remake itself (flashlights, laser ends): the blackout leaves these alone.
        public static readonly System.Collections.Generic.HashSet<Light> Own = new System.Collections.Generic.HashSet<Light>();

        public static void Axis(Material material, Vector3 axis) => material.SetVector("_Axis", axis);

        public static void Tint(Material material, Color color) => material.SetColor("_BaseColor", color);

        private sealed class FaceCamera : MonoBehaviour
        {
            private void LateUpdate()
            {
                var cam = Camera.main;
                if (cam != null) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, cam.transform.up);
            }
        }
    }
}

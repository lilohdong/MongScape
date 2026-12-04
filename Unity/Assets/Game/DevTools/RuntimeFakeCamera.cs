#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Reflection;
using Mongscape.Bootstrap;
using Mongscape.Domain;
using Mongscape.Infrastructure;
using UnityEngine;

namespace Mongscape.DevTools
{
    // --mongscape-fake-camera (development builds): a stand-in webcam for screenshots on a PC without one. It paints a
    // simple room with a standing person and hands the real tracker matching pose frames (BlazePose's mirror view), so the
    // menu corner, its skeleton and the hand pointer run the normal path. Person = false: the empty room, no pose.
    public static class RuntimeFakeCamera
    {
        public const string Flag = "--mongscape-fake-camera";
        public static bool Active { get; private set; }
        public static bool Person = true;
        // Running in place: the knees come up in turn (about 140 steps a minute), so the cadence and the pace are real.
        public static bool Running;
        // A held squat (0 standing, 1 a deep half squat): the head, shoulders and hips come down, the knees bend out.
        public static float Squat;
        // The whole body stepped sideways in the picture (landmark X units, + to the player's right): a side step.
        public static float Shift;
        // Where the person stands in the picture (review captures of the calibration screen): grown from the middle by Zoom
        // (1.5: too close, head and feet cut), moved by ShiftX/ShiftY. A joint off the picture gets a low visibility.
        public static float Zoom = 1, ShiftX, ShiftY;
        // A person who cannot stand quite still (calibration timing): the body drifts side to side and bobs by this much
        // (picture heights; .03 is about a tenth of a torso), slowly, with a little jitter on top.
        public static float Wobble;
        // Both hands up over the head (a cheer): the calibration frame's hand spots stay empty.
        public static bool ArmsUp;
        // One hand raised to point at the menu (the wrist landmark: 15 left, 16 right; 0 none): the hand pointer takes it.
        public static int PointHand;
        // Where the pointing wrist is moved from its place (picture units), to steer the hand cursor onto a button.
        public static float HandX, HandY;
        // Both arms crossed in front of the chest (the X pause).
        public static bool ArmsCrossed;
        // Running arms (the upper body's steps): the arms swing in turn with the run, about 140 swings a minute.
        public static bool ArmSwing;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), Flag) < 0) return;
            Active = true;
            // After BlazePoseEstimator's own registration (SubsystemRegistration).
            PoseEstimatorRegistry.Factory = _ => new FakePoseEstimator();
            new GameObject("Fake camera").AddComponent<Keeper>();
        }
        // The bootstrap rescans the device list now and then (none here): keep it believing a camera is plugged in.
        private sealed class Keeper : MonoBehaviour
        {
            private static readonly FieldInfo Detected = typeof(GameBootstrap).GetField("cameraDetected", BindingFlags.Instance | BindingFlags.NonPublic);
            private GameBootstrap game;
            private void Awake() => DontDestroyOnLoad(gameObject);
            private void Update()
            {
                if (game == null) game = FindFirstObjectByType<GameBootstrap>();
                if (game != null) Detected?.SetValue(game, true);
            }
        }

        // A relaxed standing pose facing the camera, feet in the picture (X to the player's right, Y down).
        public static void Standing(PoseFrame f, double time) => Body(f, time, Squat);
        private static void Body(PoseFrame f, double time, float squat)
        {
            float sway = .006f * Mathf.Sin((float)time * 1.3f), bob = 0;
            if (Wobble > 0)
            {
                float t = (float)time;
                sway += Wobble * (Mathf.Sin(t * 2 * Mathf.PI * .6f) + .3f * Mathf.Sin(t * 2 * Mathf.PI * 1.7f + 1)) + Wobble * .15f * (Mathf.PerlinNoise(t * 6, .3f) - .5f);
                bob = Wobble * .5f * Mathf.Sin(t * 2 * Mathf.PI * .45f + 2);
            }
            float drop = .17f * Mathf.Clamp01(squat);
            // Upper body (0..22) down by the whole drop, hips a little less, knees out to the sides; the feet stay.
            void P(int i, float x, float y)
            {
                if (i <= 22) y += drop; else if (i <= 24) y += drop * .85f;
                else if (i <= 26) { y += drop * .15f; x += (i == 25 ? -.27f : .27f) * drop; }
                float X = .5f + (x + sway + Shift - .5f) * Zoom + ShiftX, Y = .55f + (y + bob - .55f) * Zoom + ShiftY;
                bool inside = X >= 0 && X <= 1 && Y >= 0 && Y <= 1;
                f.Points[i] = new PoseLandmark { X = X, Y = Y, Z = 0, Visibility = inside ? .95f : .1f };
            }
            P(0, .50f, .20f);
            P(1, .487f, .185f); P(2, .48f, .185f); P(3, .473f, .186f); P(4, .513f, .185f); P(5, .52f, .185f); P(6, .527f, .186f);
            P(7, .46f, .195f); P(8, .54f, .195f); P(9, .49f, .225f); P(10, .51f, .225f);
            P(11, .435f, .31f); P(12, .565f, .31f);
            if (ArmsUp)
            {
                P(13, .38f, .22f); P(14, .62f, .22f); P(15, .37f, .1f); P(16, .63f, .1f);
                P(17, .365f, .075f); P(18, .635f, .075f); P(19, .37f, .07f); P(20, .63f, .07f); P(21, .375f, .08f); P(22, .625f, .08f);
            }
            else
            {
                float a = 0f;
                if (ArmSwing) a = .07f * Mathf.Sin((float)time * Mathf.PI * 2f * 1.17f);
                P(13, .41f, .45f - a * .4f); P(14, .59f, .45f + a * .4f); P(15, .40f, .58f - a); P(16, .60f, .58f + a);
                P(17, .395f, .605f - a); P(18, .605f, .605f + a); P(19, .40f, .61f - a); P(20, .60f, .61f + a); P(21, .405f, .60f - a); P(22, .595f, .60f + a);
                // A pointing hand: the forearm up and forward, the wrist at chest height in front of its shoulder.
                if (ArmsCrossed)
                {
                    // The wrists swapped past each other in front of the chest, the elbows out under the shoulders.
                    P(13, .43f, .44f); P(14, .57f, .44f); P(15, .535f, .40f); P(16, .465f, .40f);
                    P(17, .545f, .385f); P(19, .54f, .38f); P(21, .53f, .385f); P(18, .455f, .385f); P(20, .46f, .38f); P(22, .47f, .385f);
                }
                float hx = HandX, hy = HandY;
                if (PointHand == 15) { P(13, .40f + hx * .5f, .43f + hy * .5f); P(15, .43f + hx, .27f + hy); P(17, .435f + hx, .245f + hy); P(19, .44f + hx, .24f + hy); P(21, .43f + hx, .25f + hy); }
                if (PointHand == 16) { P(14, .60f + hx * .5f, .43f + hy * .5f); P(16, .57f + hx, .27f + hy); P(18, .565f + hx, .245f + hy); P(20, .56f + hx, .24f + hy); P(22, .57f + hx, .25f + hy); }
            }
            float l = 0f, r = 0f;
            if (Running) { float s = Mathf.Sin((float)time * Mathf.PI * 2f * 1.17f); l = Mathf.Max(0f, s) * .14f; r = Mathf.Max(0f, -s) * .14f; }
            P(23, .46f, .58f); P(24, .54f, .58f); P(25, .455f, .75f - l); P(26, .545f, .75f - r); P(27, .45f, .91f - l * 1.2f); P(28, .55f, .91f - r * 1.2f);
            P(29, .445f, .93f - l * 1.2f); P(30, .555f, .93f - r * 1.2f); P(31, .46f, .95f - l * 1.2f); P(32, .54f, .95f - r * 1.2f);
        }

        private sealed class FakePoseEstimator : IPoseEstimator
        {
            private const int W = 640, H = 480;
            private Texture2D room, withPerson, squatting;
            private bool running;
            private Vector4 painted = new Vector4(1, 0, 0, 0);
            private double now, last = -1;
            public PoseStatus Status => !running ? PoseStatus.Off : Person ? PoseStatus.Tracking : PoseStatus.Searching;
            public string Message => "";
            public string Diagnostics => "fake camera";
            public Texture CameraTexture => !running ? null : !Person ? room : Squat > .5f ? squatting : withPerson;
            public void Start()
            {
                running = true;
                if (room == null) { room = Paint(false, 0f); withPerson = Paint(true, 0f); squatting = Paint(true, 1f); }
            }
            public void Stop() => running = false;
            public void Tick(double time)
            {
                now = time;
                // A new place for the person: paint the pictures again to match the joints.
                var place = new Vector4(Zoom, ShiftX, ShiftY, (ArmsUp ? 1 : 0) + PointHand * 10 + (ArmsCrossed ? 1000 : 0));
                if (running && room != null && place != painted)
                {
                    painted = place; UnityEngine.Object.Destroy(withPerson); UnityEngine.Object.Destroy(squatting);
                    withPerson = Paint(true, 0f); squatting = Paint(true, 1f);
                }
            }
            public bool TryTakeFrame(PoseFrame target)
            {
                if (!running || now - last < 1 / 30.0) return false;
                last = now;
                target.HasPose = Person; target.Time = now; target.Aspect = W / (float)H; target.ObjectScale = .6f;
                if (Person) Standing(target, now);
                return true;
            }
            public void Dispose()
            {
                running = false;
                if (room != null) UnityEngine.Object.Destroy(room);
                if (withPerson != null) UnityEngine.Object.Destroy(withPerson);
                if (squatting != null) UnityEngine.Object.Destroy(squatting);
            }
            // The picture as the webcam delivers it (not mirrored): the screen mirrors it, so landmark X maps to u = 1 - X.
            private static Texture2D Paint(bool person, float squat)
            {
                var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = person ? "FakeCamPerson" : "FakeCamRoom" };
                var px = new Color32[W * H];
                var pose = new PoseFrame(); Body(pose, 0, squat);
                Vector2 At(int i) => new Vector2((1f - pose.Points[i].X) * W, (1f - pose.Points[i].Y) * H);
                Color shirt = new Color(.2f, .42f, .72f), pants = new Color(.18f, .18f, .22f), skin = new Color(.93f, .76f, .62f), hair = new Color(.15f, .1f, .08f);
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    float v = y / (float)H;
                    Color c = v < .16f ? Color.Lerp(new Color(.42f, .36f, .3f), new Color(.5f, .44f, .37f), v / .16f) : Color.Lerp(new Color(.66f, .63f, .58f), new Color(.78f, .75f, .7f), (v - .16f) / .84f);
                    if (x > 70 && x < 190 && y > 76 && y < 400) c = Color.Lerp(c, new Color(.55f, .4f, .28f), .8f);
                    if (person)
                    {
                        float d;
                        float k = Zoom;
                        d = Seg(p, At(23), At(25)) - 17 * k; d = Mathf.Min(d, Seg(p, At(25), At(27)) - 15 * k); d = Mathf.Min(d, Seg(p, At(24), At(26)) - 17 * k); d = Mathf.Min(d, Seg(p, At(26), At(28)) - 15 * k);
                        if (d < 0) c = pants;
                        d = Seg(p, (At(11) + At(12)) * .5f, (At(23) + At(24)) * .5f) - 44 * k;
                        d = Mathf.Min(d, Seg(p, At(11), At(13)) - 14 * k); d = Mathf.Min(d, Seg(p, At(12), At(14)) - 14 * k);
                        if (d < 0) c = shirt;
                        d = Mathf.Min(Seg(p, At(13), At(15)) - 11 * k, Seg(p, At(14), At(16)) - 11 * k);
                        if (d < 0) c = skin;
                        if ((p - At(0)).magnitude < 34 * k) c = skin;
                        if ((p - (At(0) + new Vector2(0, 16 * k))).magnitude < 34 * k && p.y > At(0).y + 8 * k) c = hair;
                    }
                    px[y * W + x] = c;
                }
                t.SetPixels32(px); t.Apply(false);
                return t;
            }
            private static float Seg(Vector2 p, Vector2 a, Vector2 b)
            {
                var ab = b - a; float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                return (p - (a + ab * k)).magnitude;
            }
        }
    }
}
#endif

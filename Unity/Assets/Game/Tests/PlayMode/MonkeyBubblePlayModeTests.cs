using System.Collections;
using Mongscape.Domain;
using Mongscape.Presentation.Map;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Mongscape.Tests
{
    // The HELP!! bubble over a stuck mine monkey (owner 2026-11-30): shows from about 20 m, a heart on the rescue, gone once
    // passed, and drawn over the walls (no depth test, overlay queue).
    public sealed class MonkeyBubblePlayModeTests
    {
        private GameObject eye;
        private StuckMonkeyView view;
        private IEnumerator Setup(float monkeyZ)
        {
            // An all-walking route (the bubble never shows over the cart).
            RouteSurface.UsePlan(TutorialCourse.Plan(new RunConfig()));
            eye = new GameObject("Eye"); MonkeyBubble.Viewer = eye.AddComponent<Camera>();
            view = StuckMonkeyView.Build(null);
            view.Place(new Vector3(0, 0, monkeyZ), -1, 3);
            yield return null;
        }
        private IEnumerator At(float z) { eye.transform.position = new Vector3(0, 1.6f, z); yield return null; yield return null; }
        [TearDown] public void Clean() { RouteSurface.UsePlan(null); MonkeyBubble.Viewer = null; if (eye != null) Object.Destroy(eye); if (view != null) Object.Destroy(view.gameObject); }

        [UnityTest] public IEnumerator HelpShowsFromTwentyMetresAndTurnsIntoAHeart()
        {
            yield return Setup(100f);
            var bubble = view.Bubble; var quad = bubble.GetComponent<Renderer>();
            yield return At(100f - MonkeyBubble.ShowDistance - 3f);
            Assert.AreEqual(MonkeyBubble.State.Hidden, bubble.Current); Assert.IsFalse(quad.enabled);
            yield return At(100f - MonkeyBubble.ShowDistance + 1f);
            Assert.AreEqual(MonkeyBubble.State.Help, bubble.Current); Assert.IsTrue(quad.enabled);
            Assert.AreEqual("Muhanok/SpeechBubble", quad.sharedMaterial.shader.name, "drawn over the walls");
            Assert.GreaterOrEqual(quad.sharedMaterial.renderQueue, 4000);
            Assert.IsNotNull(quad.sharedMaterial.mainTexture);
            // Over the monkey and toward the track (the left wall's monkey: +x), facing the camera.
            yield return new WaitForSeconds(.6f);
            Assert.Greater(bubble.transform.position.y, view.transform.position.y + 1f);
            Assert.Greater(bubble.transform.position.x, view.transform.position.x + .2f);
            Assert.Greater(Vector3.Dot(bubble.transform.forward, eye.transform.forward), .99f);
            view.Rescue(); yield return null; yield return null;
            Assert.AreEqual(MonkeyBubble.State.Heart, bubble.Current);
            Assert.AreSame(MonkeyBubble.HeartMaterial, quad.sharedMaterial);
            yield return new WaitForSeconds(MonkeyBubble.HeartSeconds + .2f);
            Assert.AreEqual(MonkeyBubble.State.Done, bubble.Current); Assert.IsFalse(quad.enabled);
        }

        [UnityTest] public IEnumerator AMissedMonkeysBubbleJustGoesAndThePooledWallStartsOver()
        {
            yield return Setup(60f);
            var bubble = view.Bubble;
            yield return At(50f);
            Assert.AreEqual(MonkeyBubble.State.Help, bubble.Current);
            yield return At(59.5f);
            Assert.AreEqual(MonkeyBubble.State.Done, bubble.Current, "passed: hidden, no heart");
            yield return At(65f);
            Assert.AreEqual(MonkeyBubble.State.Done, bubble.Current, "does not come back behind the runner");
            view.Place(new Vector3(0, 0, 120f), 1, 5); yield return null;
            Assert.AreEqual(MonkeyBubble.State.Hidden, bubble.Current);
            yield return At(105f);
            Assert.AreEqual(MonkeyBubble.State.Help, bubble.Current);
        }

        [Test] public void PopOvershootsThenSettles()
        {
            Assert.AreEqual(0f, MonkeyBubble.Pop(0f));
            float peak = 0f; for (float t = 0; t < .45f; t += .01f) peak = Mathf.Max(peak, MonkeyBubble.Pop(t));
            Assert.Greater(peak, 1.05f, "a cartoon pop overshoots");
            Assert.AreEqual(1f, MonkeyBubble.Pop(.5f));
            Assert.GreaterOrEqual(MonkeyBubble.Hop(.35f), .1f); Assert.AreEqual(0f, MonkeyBubble.Hop(0f), 1e-4f);
        }
    }
}

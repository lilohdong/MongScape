using Mongscape.Domain;
using Mongscape.Presentation;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // The step signal (exhibition 2026-12-03): each counted step lights the left or the right icon in turn, the bars follow the
    // speed stage, no step for StaleSeconds dims it, and a change of what counts steps is no step.
    public sealed class StepFeedbackTests
    {
        [Test] public void EachStepLightsTheOtherSideAndPops()
        {
            var f = new StepFeedback();
            f.Observe(0, StepIcon.Foot, 10);
            Assert.AreEqual(0, f.Steps, "the first reading only sets the count");
            Assert.IsTrue(f.Stale(0), "nothing counted yet: dim");
            f.Observe(.4, StepIcon.Foot, 11); Assert.AreEqual(0, f.Side); Assert.AreEqual(1f, f.Pop(.4), 1e-4f); Assert.IsFalse(f.Stale(.4));
            f.Observe(.8, StepIcon.Foot, 12); Assert.AreEqual(1, f.Side);
            f.Observe(1.2, StepIcon.Foot, 13); Assert.AreEqual(0, f.Side);
            Assert.AreEqual(0f, f.Pop(1.2 + StepFeedback.PopSeconds), 1e-4f);
            f.Observe(1.3, StepIcon.Foot, 13); Assert.AreEqual(3, f.Steps, "no change, no step");
        }
        [Test] public void NoStepForStaleSecondsDims()
        {
            var f = new StepFeedback();
            f.Observe(0, StepIcon.Foot, 0); f.Observe(1, StepIcon.Foot, 1);
            Assert.IsFalse(f.Stale(1 + StepFeedback.StaleSeconds - .01));
            Assert.IsTrue(f.Stale(1 + StepFeedback.StaleSeconds + .01));
            Assert.AreEqual(0, f.Bars(1 + StepFeedback.StaleSeconds + .01), "stale: no bars");
        }
        [Test] public void TheKeysLightTheirOwnSide()
        {
            var f = new StepFeedback();
            f.Observe(0, StepIcon.Keys, 0);
            f.Observe(.3, StepIcon.Keys, 1, 1); Assert.AreEqual(1, f.Side, "J");
            f.Observe(.6, StepIcon.Keys, 2, 0); Assert.AreEqual(0, f.Side, "F");
        }
        [Test] public void ANewSourceIsNotAStep()
        {
            var f = new StepFeedback();
            f.Observe(0, StepIcon.Foot, 40); f.Observe(.4, StepIcon.Foot, 41);
            f.Observe(.5, StepIcon.Knee, 3);
            Assert.AreEqual(StepIcon.Knee, f.Icon); Assert.AreEqual(1, f.Steps, "onto the stairs: the knee count is new, not 38 steps");
            f.Observe(.9, StepIcon.Knee, 4); Assert.AreEqual(2, f.Steps); Assert.AreEqual(StepIcon.Knee, f.Icon);
        }
        [TestCase(.9, 1)] [TestCase(.5, 2)] [TestCase(.35, 3)]
        public void TheBarsFollowTheSpeedStage(double gap, int bars)
        {
            // 0.9 s a step: 67 a minute (walk); 0.5 s: 120 (run); 0.35 s: 171 (sprint) with the default tuning (100, 150).
            var f = new StepFeedback(); double t = 0;
            f.Observe(t, StepIcon.Foot, 0);
            for (int i = 1; i <= 8; i++) { t += gap; f.Observe(t, StepIcon.Foot, i); }
            Assert.AreEqual(bars, f.Bars(t), "steps a minute " + f.StepsPerMinute(t));
        }
        [Test] public void TheSignalSitsLeftOfThePoseWindowClearOfTheCueAndTheCorner()
        {
            var area = StepSignalView.Area;
            Assert.IsTrue(area.xMin >= 0 && area.xMax <= 1920 && area.yMin >= 0 && area.yMax <= 1080);
            Assert.IsFalse(area.Overlaps(ActionCueView.Area), "the action cue");
            Assert.IsFalse(area.Overlaps(CameraLayoutCheck.KeepOut), "the webcam corner");
            foreach (var other in ActionCueView.Neighbours) if (other.What != "step signal") Assert.IsFalse(area.Overlaps(other.Rect), other.What);
            var pose = ActionCueView.Neighbours[1].Rect;
            Assert.AreEqual(pose.yMax, area.yMax, .01f, "bottom aligned with the pose window");
            Assert.Less(pose.xMin - area.xMax, 30f, "right next to the pose window");
        }
    }
}

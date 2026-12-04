using Mongscape.Domain;
using Mongscape.Presentation;
using NUnit.Framework;

namespace Mongscape.Tests
{
    // The result's "내 몸 지표" (owner 2026-12-04): what a run records and how it becomes 0 to 100 per axis.
    public sealed class BodyStatsTests
    {
        static BodyStats Score(BodyLog log, PlayStyle style = PlayStyle.FullBody, float seconds = 120) => BodyScore.Compute(log, style, seconds);

        [Test] public void AShortRunShowsNoNumbers()
        {
            var log = new BodyLog(); log.Jump(.3f); log.Jump(.3f);
            var s = Score(log, PlayStyle.FullBody, 29.9f);
            Assert.IsTrue(s.TooShort);
            foreach (var v in s.Values) Assert.IsNull(v);
            Assert.IsFalse(Score(log, PlayStyle.FullBody, 30f).TooShort, "30 s is enough");
        }

        [Test] public void AnAxisWithFewerThanTwoSamplesIsADashNotZero()
        {
            var log = new BodyLog(); log.Jump(.3f); log.SideMargin(2f); log.Obstacle(true);
            var s = Score(log);
            Assert.IsFalse(s.TooShort);
            Assert.IsNull(s[BodyAxis.Quickness]); Assert.IsNull(s[BodyAxis.Agility]); Assert.IsNull(s[BodyAxis.Focus]);
            Assert.IsNull(s[BodyAxis.Flexibility]); Assert.IsNull(s[BodyAxis.Strength]); Assert.IsNull(s[BodyAxis.Endurance]);
            log.Jump(.3f);
            Assert.AreEqual(100, Score(log)[BodyAxis.Quickness]);
        }

        [Test] public void QuicknessIsTheJumpReactionTime()
        {
            var log = new BodyLog(); log.Jump(.3f); log.Jump(1.2f);
            Assert.AreEqual(50, Score(log)[BodyAxis.Quickness], "100 and 0 average to 50");
            log = new BodyLog(); log.Jump(.75f); log.Jump(.75f);
            Assert.AreEqual(50, Score(log)[BodyAxis.Quickness]);
            log = new BodyLog(); log.Jump(0f); log.Jump(3f);
            Assert.AreEqual(50, Score(log)[BodyAxis.Quickness], "clamped at both ends");
            log = new BodyLog(); log.Jump(float.NaN); log.Jump(.3f);
            Assert.AreEqual(1, log.JumpReactions.Count, "a broken time is no sample");
        }

        [Test] public void AgilityIsHowEarlyTheRunnerGotOutOfTheWay()
        {
            var log = new BodyLog(); log.SideMargin(2f); log.SideMargin(3f);
            Assert.AreEqual(100, Score(log)[BodyAxis.Agility], "out of the way 2 s or more ahead");
            log = new BodyLog(); log.SideMargin(1f); log.SideMargin(0f);
            Assert.AreEqual(25, Score(log)[BodyAxis.Agility], "a hit is 0");
        }

        [Test] public void FlexibilityTakesEachCrouchAtItsDeepest()
        {
            var log = new BodyLog();
            // One crouch going down to 0.65 then back up, a second one to 1.0.
            log.Crouch(true, .4f); log.Crouch(true, .65f); log.Crouch(true, .5f); log.Crouch(false, 0f);
            log.Crouch(false, 0f);
            log.Crouch(true, .8f); log.Crouch(true, 1f); log.Crouch(false, .1f);
            CollectionAssert.AreEqual(new[] { .65f, 1f }, log.CrouchDepths);
            // (0.65 - 0.3) / 0.7 = 50, 100.
            Assert.AreEqual(75, Score(log)[BodyAxis.Flexibility]);
            // The upper body bends forward less: its own range (0.25 to 0.9).
            Assert.AreEqual(Round((BodyScore.Scale(.65, .25, .9) + 100) / 2), Score(log, PlayStyle.UpperBody)[BodyAxis.Flexibility]);
        }

        [Test] public void FinishClosesACrouchStillHeld()
        {
            var log = new BodyLog(); log.Crouch(true, .9f); log.Limb(100, true, .7f); log.Finish();
            Assert.AreEqual(1, log.CrouchDepths.Count); Assert.AreEqual(1, log.LimbSizes.Count, "the open lift window too"); log.Finish();
            Assert.AreEqual(1, log.CrouchDepths.Count, "finishing twice adds nothing"); Assert.AreEqual(1, log.LimbSizes.Count);
        }

        [Test] public void StrengthTakesTheHighestLiftAfterEachStep()
        {
            var log = new BodyLog();
            log.Limb(0, true, .3f); log.Limb(.2, false, .9f); log.Limb(.4, false, .5f);
            // The window (0.5 s) closed: the next step is another sample.
            log.Limb(.7, true, .2f); log.Limb(.8, false, .55f);
            log.Limb(2, false, 0f);
            CollectionAssert.AreEqual(new[] { .9f, .55f }, log.LimbSizes);
            // Knee over thigh 0.2 to 0.9: 100 and 50.
            Assert.AreEqual(75, Score(log)[BodyAxis.Strength]);
            // The upper body's arms: 0.3 to 1.2 of the torso.
            Assert.AreEqual(Round((BodyScore.Scale(.9, .3, 1.2) + BodyScore.Scale(.55, .3, 1.2)) / 2), Score(log, PlayStyle.UpperBody)[BodyAxis.Strength]);
            Assert.AreEqual(BodyAxisText.Arms, BodyAxisText.Name(BodyAxis.Strength, PlayStyle.UpperBody));
            Assert.AreEqual(BodyAxisText.Legs, BodyAxisText.Name(BodyAxis.Strength, PlayStyle.FullBody));
        }

        [Test] public void EnduranceIsTimeAtRunningPaceAndAnEvenPace()
        {
            var log = new BodyLog();
            for (int i = 0; i < 100; i++) log.Foot(.1, CadenceStage.Run, 160);
            Assert.AreEqual(0, log.PaceVariation, 1e-9);
            Assert.AreEqual(100, Score(log)[BodyAxis.Endurance], "all of it running, perfectly even");
            log = new BodyLog();
            for (int i = 0; i < 100; i++) log.Foot(.1, i % 2 == 0 ? CadenceStage.Walk : CadenceStage.Run, i % 2 == 0 ? 100 : 160);
            // Half the time running; pace 130 +- 30 (variation 0.23): 70 * 0.5 + 30 * (1 - 0.23 / 0.35).
            double variation = 30.0 / 130;
            Assert.AreEqual(variation, log.PaceVariation, 1e-6);
            Assert.AreEqual(Round(70 * .5 + 30 * (1 - variation / .35)), Score(log)[BodyAxis.Endurance]);
            log = new BodyLog();
            for (int i = 0; i < 99; i++) log.Foot(.1, CadenceStage.Run, 160);
            Assert.IsNull(Score(log)[BodyAxis.Endurance], "under 10 s on foot");
            log = new BodyLog();
            for (int i = 0; i < 200; i++) log.Foot(.1, CadenceStage.Standing, 0);
            Assert.AreEqual(0, Score(log)[BodyAxis.Endurance], "standing the whole way");
        }

        [Test] public void FocusIsTheShareOfObstaclesAvoided()
        {
            var log = new BodyLog(); log.Obstacle(true); log.Obstacle(true); log.Obstacle(true); log.Obstacle(false);
            Assert.AreEqual(75, Score(log)[BodyAxis.Focus]);
        }

        [Test] public void TheAxesGoClockwiseFromTheTopAndHaveOneName()
        {
            Assert.AreEqual(new[] { "순발력", "유연성", "지구력", "민첩성", "하체 힘", "집중력" },
                System.Array.ConvertAll(new[] { BodyAxis.Quickness, BodyAxis.Flexibility, BodyAxis.Endurance, BodyAxis.Agility, BodyAxis.Strength, BodyAxis.Focus }, a => BodyAxisText.Name(a, PlayStyle.FullBody)));
            Assert.AreEqual(BodyAxisText.Focus, BodyAxisText.Name(BodyAxis.Focus, PlayStyle.UpperBody));
            Assert.AreEqual(BodyAxisText.Focus, BodyAxisText.Name(BodyAxis.Focus, PlayStyle.FullBody));
        }

        [Test] public void EveryLabelFitsItsBox()
        {
            foreach (var style in new[] { PlayStyle.FullBody, PlayStyle.UpperBody })
                for (int i = 0; i < 6; i++)
                {
                    var axis = (BodyAxis)i;
                    Assert.LessOrEqual(TextFit.Width(BodyAxisText.Name(axis, style), BodyRadarView.NameSize), BodyRadarView.LabelW, axis + " name");
                    // 더보기: each line at 30 px or more in its column.
                    Assert.GreaterOrEqual(TextFit.Size(BodyAxisText.Explain(axis, style), ResultView.ExplainTextSize, 1280 - 200, 1), 30, axis + " " + style);
                }
            Assert.LessOrEqual(TextFit.Width("100", BodyRadarView.ValueSize), BodyRadarView.LabelW);
            Assert.LessOrEqual(TextFit.Width(UiTokens.Points(9999), 48), ResultView.NarrowScoreW, "a four-digit score at full size in the narrow ranking");
        }

        static int Round(double v) => (int)System.Math.Round(v, System.MidpointRounding.AwayFromZero);
    }
}

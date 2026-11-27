using Mongscape.Presentation;
using NUnit.Framework;

namespace Mongscape.Tests
{
    public sealed class TextFitTests
    {
        [Test] public void WidthUsesTheFontAdvances()
        {
            // Digits 0.600, comma 0.270, space 0.300, k 0.672, c 0.551, a 0.680, l 0.371 em.
            Assert.AreEqual(5.244f, TextFit.Em("1,000 kcal"), 1e-4f);
            Assert.AreEqual(3 * TextFit.HangulEm, TextFit.Em("더보기"), 1e-4f);
            Assert.AreEqual(0, TextFit.Em(""));
            Assert.AreEqual(0, TextFit.Em(null));
            Assert.AreEqual(2 * 40 * TextFit.HangulEm, TextFit.Width("거리", 40), 1e-3f);
        }

        [Test] public void SizeShrinksToFitAndStopsAtTheMinimum()
        {
            Assert.AreEqual(56, TextFit.Size("1,000 kcal", 56, 322, 40), "fits at full size");
            Assert.AreEqual(55, TextFit.Size("10,000 kcal", 56, 322, 40), "one step smaller");
            Assert.AreEqual(30, TextFit.Size("콜라 250ml 10.0캔만큼 콜라 250ml 10.0캔만큼", 40, 454, 30), "never below the minimum");
            Assert.AreEqual(40, TextFit.Size("", 40, 454, 30));
            Assert.AreEqual(40, TextFit.Size("abc", 40, 0, 30), "no box width: unchanged");
        }

        // The result screen's right panel: the longest strings fit their boxes at the chosen sizes (ResultView).
        [TestCase("방울토마토 10.0개만큼", 40, 454)]
        [TestCase("콜라 250ml 10.0캔만큼", 40, 454)]
        [TestCase("우유 200ml 10.0잔만큼", 40, 454)]
        [TestCase("9,999 kcal", 56, 322)]
        [TestCase("999,999 m", 56, 384)]
        [TestCase("키보드 판은 운동 기록이 없어요", 36, 548)]
        [TestCase("+150분", 36, 130)]
        [TestCase("지난주 기록 없음, 이번 주가 시작이에요", 36, 600)]
        public void ResultPanelLongestLinesFit(string text, int size, float width) => Assert.LessOrEqual(TextFit.Width(text, size), width);
    }
}

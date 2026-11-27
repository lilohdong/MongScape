using System;

namespace Mongscape.Presentation
{
    // One line's width in Black Han Sans (UiFont.Main) without a layout pass, so a label in a fixed box can pick a font
    // size that fits (labels never wrap: UiTokens.Label). ASCII advances are the font's own (hmtx, 1/1000 em); a Hangul
    // syllable counts 0.87 em (the font's are 0.80-0.90, a handful wider); anything else 1 em. Errs on the wide side.
    public static class TextFit
    {
        // Advances of ' ' (32) to '~' (126); 0 where the font has no glyph.
        static readonly short[] Ascii =
        {
            300, 308, 370, 754, 551, 862, 795, 260, 423, 423, 518, 480, 270, 480, 267, 508,
            600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 307, 310, 444, 480, 444, 421,
            816, 731, 710, 600, 774, 636, 564, 720, 780, 360, 439, 712, 546, 973, 786, 756,
            708, 756, 738, 692, 600, 728, 722, 985, 710, 672, 707, 429, 508, 429, 493, 480,
            0, 680, 714, 551, 714, 678, 430, 643, 714, 360, 360, 672, 371, 1025, 714, 708,
            714, 714, 450, 631, 437, 708, 624, 960, 648, 624, 636, 455, 388, 455, 600,
        };
        public const float HangulEm = .87f, OtherEm = 1f;

        // Width in em (multiply by the font size for pixels).
        public static float Em(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            float em = 0;
            foreach (char c in text)
            {
                if (c >= 32 && c <= 126 && Ascii[c - 32] > 0) em += Ascii[c - 32] / 1000f;
                else if (c >= '가' && c <= '힣') em += HangulEm;
                else em += OtherEm;
            }
            return em;
        }
        public static float Width(string text, float size) => Em(text) * size;

        // The largest whole size from max down to min at which the text fits the width (min when even that is too wide;
        // the label then ends with an ellipsis).
        public static int Size(string text, int max, float width, int min)
        {
            float em = Em(text);
            if (em <= 0 || width <= 0) return max;
            return Math.Max(min, Math.Min(max, (int)Math.Floor(width / em)));
        }
    }
}

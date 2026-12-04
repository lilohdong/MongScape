using System;

namespace Mongscape.Domain
{
    // Two-chunk junction: choose while the tracks open, then turn directly into the destination entrance.
    public static class CartFork
    {
        public const int FirstChunk = 4, LastChunk = 5, ConnectorChunk = 6, DestinationChunk = 7;
        public const float Start = 96, ChoiceOpen = 120, Decision = 120, SplitEnd = 144, End = 144, Spacing = 6.6f;
        // Zero velocity and acceleration at each join prevent a lateral jerk as the choice commits.
        private static float Smooth(float t){t=Math.Max(0,Math.Min(1,t));return t*t*t*(t*(t*6-15)+10);}
        public static float Offset(float lapDistance, int branch)
        {
            if (lapDistance <= Start) return 0;
            if (lapDistance >= SplitEnd) return Math.Max(-1,Math.Min(1,branch))*Spacing;
            float spread=lapDistance<ChoiceOpen?2.2f*Smooth((lapDistance-Start)/(ChoiceOpen-Start))
                :2.2f+(Spacing-2.2f)*Smooth((lapDistance-Decision)/(SplitEnd-Decision));
            return Math.Max(-1, Math.Min(1, branch)) * spread;
        }
        // Chosen then gone (exhibition 2026-12-03): a lean held this long inside the window [Start, Decision) locks that rail at
        // once instead of waiting for Decision. Standing upright still takes the default rail at Decision.
        public const float HoldSeconds = .3f;
        // From an early lock the cart rushes to the split: RushPeak times its speed, reached over RushRise metres after the lock
        // and eased back to 1 over the last RushBrake metres before SplitEnd (the cart ends there; the walk starts at its pace).
        public const float RushPeak = 2.3f, RushRise = 8f, RushBrake = 9f;
        public static float Rush(float lapDistance, float lockedAt)
        {
            if (lockedAt < Start || lapDistance < lockedAt || lapDistance >= SplitEnd) return 1f;
            float up = Smooth((lapDistance - lockedAt) / RushRise), down = Smooth((SplitEnd - lapDistance) / RushBrake);
            return 1f + (RushPeak - 1f) * up * down;
        }
    }
}

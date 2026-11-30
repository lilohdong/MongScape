using System;
using System.Collections.Generic;

namespace Mongscape.Domain
{
    // A small cage by the zoo fence with a monkey in it (team 2026-12-01): the zoo is one lane, so the monkey waits in a cage
    // beside the path and the runner reaches toward its side, like the mine wall monkeys (MineRescueJudge).
    public readonly struct ZooCage
    {
        public readonly float Distance;
        // -1 left fence, 1 right fence.
        public readonly int Side;
        public ZooCage(float distance, int side) { Distance = distance; Side = side < 0 ? -1 : 1; }
    }

    // Where the cages stand on a zoo course: two or three a visit, never in the entry, the iron gate stretch (with its 8 m
    // margins, like the fences) or the exit, at least ObstacleClear metres from any fence or set of bars (the fence layout
    // skips those spots: ZooChase.Layout with the cages) and MinSpacing apart.
    public static class ZooRescuePlan
    {
        public const int MinCages = 2, MaxCages = 3;
        public const float ObstacleClear = 8f, GateClear = 8f, MinSpacing = 60f;
        // After the entry cut and the shout, with the HELP bubble's 20 m ahead of it in plain view.
        public const float EntryClear = ZooChase.StartClear + 16f;
        private const float Step = 2f;

        public static bool Open(float distance, float length, bool gate)
        {
            if (distance < EntryClear || distance > length - ZooChase.EndClear) return false;
            if (gate && distance >= ZooChase.GateStartOf(length) - GateClear && distance <= ZooChase.GateEndOf(length) + GateClear) return false;
            return true;
        }
        // Whether a fence or bars at this distance keeps ObstacleClear from every cage.
        public static bool ClearOf(float distance, IList<ZooCage> cages)
        {
            if (cages == null) return true;
            foreach (var cage in cages) if (Math.Abs(cage.Distance - distance) < ObstacleClear) return false;
            return true;
        }

        public static List<ZooCage> Layout(float length, Random random, bool gate = true)
        {
            random ??= new Random();
            var candidates = new List<float>();
            for (float d = EntryClear; d <= length - ZooChase.EndClear; d += Step) if (Open(d, length, gate)) candidates.Add(d);
            for (int i = candidates.Count - 1; i > 0; i--) { int j = random.Next(i + 1); float swap = candidates[i]; candidates[i] = candidates[j]; candidates[j] = swap; }
            int want = MinCages + random.Next(MaxCages - MinCages + 1);
            var cages = new List<ZooCage>(want);
            foreach (float d in candidates)
            {
                if (cages.Count >= want) break;
                bool apart = true; foreach (var other in cages) apart &= Math.Abs(other.Distance - d) >= MinSpacing;
                if (apart) cages.Add(new ZooCage(d, random.Next(2) == 0 ? -1 : 1));
            }
            cages.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            return cages;
        }
    }

    // Judges the reach toward a cage on a zoo course: an arm out toward the cage's side (the run's reach, pose or Q and E:
    // MineRescueJudge.Reaching) within the last WindowSeconds before passing it opens the door. While the call item lasts the
    // cage opens without reaching (the zoo is one lane). A missed cage has no penalty. Speed is not touched: a reach does not
    // slow the runner, but feet that slow down while the arm is out let the lion come (the run's distance chase).
    public sealed class ZooRescueJudge
    {
        public const float WindowSeconds = MineRescueJudge.WindowSeconds;
        public readonly List<ZooCage> Cages = new List<ZooCage>();
        private readonly List<int> state = new List<int>(); // 0 waiting, 1 rescued, 2 missed
        public int Rescued { get; private set; }
        public int Missed { get; private set; }
        // Index into Cages; true rescued, false missed. Raised once per cage.
        public event Action<int, bool> Judged;
        public Func<int, bool> Reaching { get; set; }
        public Func<bool> CallActive { get; set; }

        public static float WindowAhead(float speed) => WindowSeconds * Math.Max(1f, speed);
        public void Start(IList<ZooCage> cages)
        {
            Cages.Clear(); state.Clear(); Rescued = Missed = 0;
            if (cages == null) return;
            Cages.AddRange(cages); Cages.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            for (int i = 0; i < Cages.Count; i++) state.Add(0);
        }
        public void Clear() => Start(null);
        public bool IsJudged(int index) => index >= 0 && index < state.Count && state[index] != 0;
        public bool WasRescued(int index) => index >= 0 && index < state.Count && state[index] == 1;

        // distance: metres since the zoo entry; speed: the runner's speed now (m/s).
        public void Tick(float distance, float speed)
        {
            for (int i = 0; i < Cages.Count; i++)
            {
                if (state[i] != 0) continue;
                var cage = Cages[i];
                float ahead = cage.Distance - distance;
                if (ahead < 0f) { Judge(i, false); continue; }
                if (ahead > WindowAhead(speed)) break;
                bool call = CallActive != null && CallActive();
                if (call || Reaching != null && Reaching(cage.Side)) Judge(i, true);
            }
        }
        private void Judge(int index, bool rescued)
        {
            state[index] = rescued ? 1 : 2;
            if (rescued) Rescued++; else Missed++;
            Judged?.Invoke(index, rescued);
        }
    }
}

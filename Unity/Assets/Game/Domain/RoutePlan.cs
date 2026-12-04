using System;
using System.Collections.Generic;

namespace Mongscape.Domain
{
    // Chunk order for one run: the extended route (with forks), or the authored lap repeated.
    // Height rules: 0-3 ground, 7 climbs, 4/5/6 stay up, 11 descends, 12 ground, 15 (prison exit) stays up.
    public sealed class RoutePlan
    {
        public static readonly int[] AuthoredLap = { 0, 1, 2, 3, 7, 4, 5, 6, 11, 12 };
        private readonly List<int> types = new List<int>(64);
        private readonly List<int> cycles = new List<int>(64);
        // bases[i] = summed rise of chunks 0..i-1 (entry height of chunk i); always one longer than types.
        private readonly List<float> bases = new List<float>(65) { 0f };
        private readonly RunConfig config;
        private readonly int seed;
        private int cycle;
        // Leading laps without a cart fork (the tutorial's warm-up lap).
        private readonly int plainLaps;
        private bool ForkCycle(int c) => c >= plainLaps;
        private readonly List<int> starts = new List<int>();
        private readonly Dictionary<int, int> choices = new Dictionary<int, int>();
        private readonly List<int[]> destinations = new List<int[]>();
        public bool Extended => config != null && config.ExtendedRoutes;
        // Seeds the per-lap placements that are not part of the chunk order (the mine monkeys).
        public int Seed => seed;
        // One lap: the 7-chunk mine start and cart fork, then 11 chunks of the chosen destination.
        public const int ExtendedLapChunks = 18;
        public int LocalSequence(int sequence) { Ensure(sequence); return sequence - starts[cycles[sequence]]; }
        public bool IsForkTrackChunk(int sequence) => Extended && LocalSequence(sequence) >= CartFork.FirstChunk && LocalSequence(sequence) <= CartFork.LastChunk && ForkCycle(cycles[sequence]);
        // Locked from the moment of the choice (an early lean locks inside the window) up to the end of the fork.
        public bool RailChoiceLocked(float z)=>Extended&&ForkLocked(z)&&LapDistance(z)>=CartFork.Start&&LapDistance(z)<CartFork.End;
        // The window is open for a lean: inside it and not locked yet.
        public bool ChoiceOpen(float z)=>ForkWindow(z)&&!ForkLocked(z);
        public float LapDistance(float z){int s=RouteSurface.SequenceAt(z);Ensure(s);return z-starts[cycles[s]]*RouteSurface.Length;}
        public float PrefetchLimit(float z) => !Extended||ForkLocked(z)||!ForkCycle(CycleAt(RouteSurface.SequenceAt(z)))?float.MaxValue:z-LapDistance(z)+CartFork.End;
        public float ChoiceLaneOffset(float z,float laneX)
        {
            // Once locked the route itself follows the chosen rail (SelectedForkOffset), so the lane adds nothing.
            if(!ChoiceOpen(z))return 0;
            return laneX*Math.Max(.16f/2.2f,CartFork.Offset(LapDistance(z),1)/2.2f);
        }
        public float CartLaneOffset(float z,float laneX,float balance)
        {
            if(ChoiceOpen(z))return ChoiceLaneOffset(z,laneX);
            if(Extended&&ForkLocked(z))
            {
                float t=Math.Max(0,Math.Min(1,(LapDistance(z)-CartFork.Decision)/12));
                return balance*t*t*(3-2*t);
            }
            return balance;
        }
        public float CycleOffset(int sequence)
        {
            int c = CycleAt(sequence); float offset = 0;
            for (int i = 0; i < c; i++) if (choices.TryGetValue(i, out int direction)) offset += direction * CartFork.Spacing;
            return offset;
        }
        public float SelectedForkOffset(float z)
        {
            if (!Extended) return 0;
            int s = Math.Max(0, (int)(z / RouteSurface.Length)); Ensure(s);
            return CycleOffset(s) + (ForkLocked(z)?CartFork.Offset(z - starts[cycles[s]] * RouteSurface.Length, ChoiceAt(s)):0);
        }
        public int ChoiceAt(int sequence) { int c = CycleAt(sequence); return choices.TryGetValue(c, out int lane) ? lane : 0; }
        public bool ForkWindow(float z)
        {
            if (!Extended) return false;
            int s = Math.Max(0, (int)(z / RouteSurface.Length)); Ensure(s);
            if (!ForkCycle(cycles[s])) return false;
            float local = z - starts[cycles[s]] * RouteSurface.Length;
            return local >= CartFork.Start && local < CartFork.Decision;
        }
        public bool ForkLocked(float z)
        {
            if (!Extended) return false;
            int s = Math.Max(0, (int)(z / RouteSurface.Length)); Ensure(s);
            return choices.ContainsKey(cycles[s]);
        }
        // Cart chunks that keep both rails: the fork track and the one in front of its window (a broken rail there
        // would ask for a lean right before the branch choice). The earlier cart chunks keep their broken rails.
        public bool IsForkChunk(int sequence)
        {
            if (!Extended) return false; Ensure(sequence);
            if (!ForkCycle(cycles[sequence])) return false;
            int local = sequence - starts[cycles[sequence]];
            return local >= CartFork.FirstChunk - 1 && local <= CartFork.LastChunk;
        }
        // The first cart ride of a run keeps both rails in every window: first-time players were falling at the very first
        // broken rail before they understood the cart. Later laps break rails as usual (the tutorial places its own lesson rail).
        public bool CalmCart(int sequence) => Extended && CycleAt(sequence) == plainLaps;
        // Lap distance where each lap's fork was locked by a held lean before Decision (ChooseEarly); the cart rushes from there.
        private readonly Dictionary<int, float> earlyLocks = new Dictionary<int, float>();
        // A lean held into a side rail inside the window locks it now (exhibition 2026-12-03): the closed rail and the upright
        // middle wait for Decision as before. True when it locked.
        public bool ChooseEarly(float z, int lane)
        {
            if (!Extended || lane == 0) return false;
            int s = Math.Max(0, (int)(z / RouteSurface.Length)); Ensure(s);
            int c = cycles[s]; float local = z - starts[c] * RouteSurface.Length;
            if (local < CartFork.Start || local >= CartFork.Decision || choices.ContainsKey(c) || !ForkCycle(c)) return false;
            lane = Math.Max(-1, Math.Min(1, lane));
            if (IsBlocked(s, lane)) return false;
            Commit(s, lane); earlyLocks[c] = local;
            return true;
        }
        // The cart's speed factor at z: CartFork.Rush after an early lock, 1 otherwise (and for the default choice at Decision).
        public float ForkRush(float z)
        {
            if (!Extended) return 1f;
            int s = Math.Max(0, (int)(z / RouteSurface.Length)); Ensure(s);
            return earlyLocks.TryGetValue(cycles[s], out float at) ? CartFork.Rush(z - starts[cycles[s]] * RouteSurface.Length, at) : 1f;
        }
        public bool LockedEarly(int sequence) => earlyLocks.ContainsKey(CycleAt(sequence));
        public void UpdateChoice(float z, int lane)
        {
            if (!Extended) return;
            int s = Math.Max(0, (int)(z / RouteSurface.Length)); Ensure(s);
            int c = cycles[s];
            float local = z - starts[c] * RouteSurface.Length;
            if (local < CartFork.Decision || choices.ContainsKey(c) || !ForkCycle(c)) return;
            Commit(s, lane);
        }
        private void Commit(int s, int lane)
        {
            int c = cycles[s], start = starts[c];
            lane = Math.Max(-1, Math.Min(1, lane));
            // The previous lap's map is closed (plan 3-2): standing in front of its rail picks one of the two open ones at random.
            int blocked = BlockedLane(s);
            if (lane == blocked)
            {
                int pick = new Random(unchecked(seed * 7349 + c * 1543 + 29)).Next(2), seen = 0;
                for (int open = -1; open <= 1; open++) if (open != blocked && seen++ == pick) lane = open;
            }
            choices[c] = lane;
            int destination = destinations[c][lane + 1];
            int[] lap = CustomLap(destination, c) ?? ExtendedLap(destination);
            if (!branchLayouts.ContainsKey(destination)) PlaceStairs(c, start, lap, destination);
            // A custom branch can be longer or shorter than the placeholder: splice it in and move the later laps.
            int from = start + CartFork.ConnectorChunk, end = c + 1 < starts.Count ? starts[c + 1] : types.Count;
            types.RemoveRange(from, end - from); cycles.RemoveRange(from, end - from);
            for (int i = CartFork.ConnectorChunk; i < lap.Length; i++) { types.Insert(start + i, lap[i]); cycles.Insert(start + i, c); }
            int shift = (start + lap.Length) - end;
            for (int k = c + 1; k < starts.Count; k++) starts[k] += shift;
            RebuildBases(from);
        }
        // Branch hook (v2 maps): a map that lays out its own branch registers the chunk types from CartFork.DestinationChunk
        // to the end of the lap (its return chunk included) for a lap index. The lap may be any length; laps after it move.
        // A registered branch gets no random stairs. Without one the branch keeps the default 18-chunk layout.
        private readonly Dictionary<int, Func<int, int[]>> branchLayouts = new Dictionary<int, Func<int, int[]>>();
        public void SetBranchLayout(int destination, Func<int, int[]> chunksForLap)
        {
            if (chunksForLap == null) branchLayouts.Remove(destination); else branchLayouts[destination] = chunksForLap;
        }
        public void SetBranchLayout(SectionKind kind, Func<int, int[]> chunksForLap) => SetBranchLayout(SectionDef.DestinationOf(kind), chunksForLap);
        private int[] CustomLap(int destination, int lapIndex)
        {
            if (!branchLayouts.TryGetValue(destination, out var layout)) return null;
            int[] branch = layout(lapIndex);
            if (branch == null || branch.Length == 0) return null;
            var lap = new List<int>(ExtendedLap(destination));
            lap.RemoveRange(CartFork.DestinationChunk, lap.Count - CartFork.DestinationChunk);
            lap.AddRange(branch);
            return lap.ToArray();
        }
        // Chunks in a lap (18 unless a branch layout changed it).
        public int LapChunks(int lapIndex) { while (lapIndex + 1 >= starts.Count) AppendLap(); return starts[lapIndex + 1] - starts[lapIndex]; }
        public int LapStart(int lapIndex) { while (lapIndex >= starts.Count) AppendLap(); return starts[lapIndex]; }
        public const int NoBlockedLane = int.MinValue;
        // Development and test scans that need the same map lap after lap (the zoo checks) switch the closed rail off.
        public bool RepeatAllowed { get; set; }
        // Plan 3-2: the map of the previous lap cannot be chosen again at this lap's fork (NoBlockedLane on the first fork).
        public int BlockedLane(int sequence)
        {
            if (!Extended || RepeatAllowed) return NoBlockedLane;
            int c = CycleAt(sequence);
            if (c < 1 || !ForkCycle(c) || !choices.TryGetValue(c - 1, out int previousLane)) return NoBlockedLane;
            int previous = destinations[c - 1][previousLane + 1];
            for (int lane = -1; lane <= 1; lane++) if (destinations[c][lane + 1] == previous) return lane;
            return NoBlockedLane;
        }
        public bool IsBlocked(int sequence, int lane) => lane == BlockedLane(sequence);
        public int DestinationAt(int sequence)
        {
            int c = CycleAt(sequence);
            return choices.TryGetValue(c, out int lane) ? destinations[c][lane + 1] : int.MinValue;
        }
        // Where a branch of the coming fork leads (shown on the signs and the preview before the choice).
        public int DestinationFor(int sequence, int lane) { int c = CycleAt(sequence); return destinations[c][Math.Max(-1, Math.Min(1, lane)) + 1]; }
        public bool HasFork(int sequence) => Extended && ForkCycle(CycleAt(sequence));
        public static string DestinationName(int destination) => destination < 0 ? "동물원" : destination > 0 ? "광산" : "감옥";
        private static int[] ExtendedLap(int lane)
        {
            var lap = new List<int>(ExtendedLapChunks) { 0, 1, 2, 1, 2, 1, 3 };
            if (lane!=0)
            {
                while(lap.Count<ExtendedLapChunks-1)lap.Add(lane<0?12:0);
                lap.Add(lane<0?3:0);return lap.ToArray();
            }
            // Prison branch: entrance stair, corridor up to the checkpoint, then the prison-to-mine exit. No outdoor chunk follows.
            lap.Add(7);
            for (int i = 0; lap.Count < ExtendedLapChunks - 2; i++) lap.Add(4 + i % 2);
            lap.Add(6); lap.Add(RouteSurface.PrisonExit);
            return lap.ToArray();
        }
        // Stair chunks per lap follow the difficulty curve: 1, then 2, then 3. The prison entrance stair counts as one;
        // extra prison stairs reuse the type-7 stair chunk inside the corridor. Three stairs fit the 11-chunk destination
        // with at least two walking chunks between them.
        public const int MinStairSpacing = 3;
        public static int StairsPerLap(float progress) => progress < 1f / 3f ? 1 : progress < 2f / 3f ? 2 : 3;
        private static bool Transition(int type) => type == 3 || type == 6 || type == 7 || type == 11 || type == RouteSurface.PrisonExit;
        // Turns some walking chunks of the chosen branch into the biome's stair (mine 0 -> 13, zoo 12 -> 14, prison corridor 4/5 -> 7).
        // Seeded from (seed, lap), so the same seed and choices always give the same layout; chunks before the destination entrance,
        // the lap's return chunk and neighbours of transition chunks are never used.
        private void PlaceStairs(int lapIndex, int lapStart, int[] lap, int destination)
        {
            if (config == null) return;
            float progress = new DifficultyDirector().Progress(lapStart * RouteSurface.Length, config);
            // The course's knee share: the prison gets one more stair, the zoo one fewer (never none).
            int want = MapCourse.Stairs(StairsPerLap(progress), destination);
            var stairs = new List<int>();
            for (int i = 0; i < lap.Length; i++) if (RouteSurface.IsStair(lap[i])) stairs.Add(i);
            var rng = new Random(unchecked(seed * 486187739 + lapIndex * 1013904223 + 12345));
            var candidates = new List<int>();
            for (int i = CartFork.DestinationChunk + 1; i < lap.Length - 1; i++)
                if ((lap[i] == 0 || lap[i] == 12 || lap[i] == 4 || lap[i] == 5) && !Transition(lap[i - 1]) && !Transition(lap[i + 1])) candidates.Add(i);
            var shuffled = new List<int>(candidates);
            for (int i = shuffled.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); int swap = shuffled[i]; shuffled[i] = shuffled[j]; shuffled[j] = swap; }
            // A random pick can leave no room for the last stair on the short lap; then the stairs go in order from the front.
            var picked = Pick(shuffled, stairs, want);
            if (stairs.Count + picked.Count < want) picked = Pick(candidates, stairs, want);
            foreach (int i in picked) lap[i] = lap[i] == 0 ? RouteSurface.MineStair : lap[i] == 12 ? RouteSurface.ZooStair : 7;
        }
        private static List<int> Pick(List<int> order, List<int> fixedStairs, int want)
        {
            var all = new List<int>(fixedStairs); var picked = new List<int>();
            foreach (int i in order)
            {
                if (all.Count >= want) break;
                bool apart = true;
                foreach (int other in all) apart &= Math.Abs(other - i) >= MinStairSpacing;
                if (!apart) continue;
                all.Add(i); picked.Add(i);
            }
            return picked;
        }
        public RoutePlan(RunConfig tuning, int seed)
        {
            this.seed = seed;
            config = tuning;
            SetBranchLayout(SectionKind.Prison, PrisonCourse.Branch);
            Append(Extended ? ExtendedLap(0) : AuthoredLap);
        }
        private RoutePlan(RunConfig tuning, int seed, int[] warmup)
        {
            this.seed = seed;
            config = tuning; plainLaps = 1;
            SetBranchLayout(SectionKind.Prison, PrisonCourse.Branch);
            Append(warmup);
        }
        // Tutorial: a fixed warm-up lap without a fork, followed by the ordinary laps.
        public static RoutePlan Tutorial(RunConfig tuning, int seed, int[] warmup) => new RoutePlan(tuning, seed, warmup ?? AuthoredLap);
        public static RoutePlan Authored() => new RoutePlan(null, 0);
        public float BaseHeight(int sequence) { Ensure(sequence); return bases[Math.Max(0, sequence)]; }
        private void RebuildBases(int from)
        {
            if (bases.Count > from + 1) bases.RemoveRange(from + 1, bases.Count - from - 1);
            for (int i = from; i < types.Count; i++) bases.Add(bases[i] + RouteSurface.Rise(types[i]));
        }
        public int TypeAt(int sequence) { Ensure(sequence); return types[Math.Max(0, sequence)]; }
        public int CycleAt(int sequence) { Ensure(sequence); return cycles[Math.Max(0, sequence)]; }
        private void Ensure(int sequence) { while (Math.Max(0, sequence) >= types.Count) AppendLap(); }
        private void Append(IEnumerable<int> lap)
        {
            // Fixed directions (plan 3-2): left the zoo, the middle the prison, right the mine; the signs show them.
            destinations.Add(new[] { -1, 0, 1 });
            starts.Add(types.Count); foreach (int type in lap) { types.Add(type); cycles.Add(cycle); } cycle++;
            RebuildBases(bases.Count - 1);
        }
        private void AppendLap()
        {
            if (Extended) { Append(ExtendedLap(0)); return; }
            Append(AuthoredLap);
        }
    }
}

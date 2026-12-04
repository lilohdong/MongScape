using System;

namespace Mongscape.Domain
{
    // Where the runner is in the prison branch: three sets of [stairs, blackout search at a cell door, laser corridor], then
    // the roof. Flat is the walk on from the door and the laser corridor.
    public enum PrisonPhase { None, Stairs, Approach, Hold, Flat, Roof }

    // The prison branch (plan 2, prison remake 2026-12-01). A fixed order, no distance curve:
    //   [stairs ~10 s: knee steps] -> [blackout search at a cell door ~4-5 s] -> [laser corridor ~9 s] x 3 -> roof.
    // The search: the runner stops in front of a cell door and the lights go out (BlackoutSeconds). The guards' flashlights
    // come closer (WarnSeconds, the beam ends creeping toward the door), then sweep over it for HideSeconds (2.5, 3, 3.5 by
    // visit). Crouched (shoulders under the line, or the upper body bent in the upper-body style) = hidden; crouching early
    // counts. The lock gauge over the door fills while hidden, faster the deeper the crouch: a half squat fills it before the
    // light has passed, a shallow duck only hides. A full gauge opens the door and a monkey joins. Standing up while the light
    // is on = alarm bell, the light turns red and the warden lunges 4 m closer (ChaseTuning.AlarmLunge; never a capture by
    // itself unless the gap was already that short), that cell stays shut. The chase distance stands still for the whole
    // search (RunSession.ChaseRunning). Three cells and no alarm: one more monkey on the roof.
    // The laser corridor is PrisonLasers.
    public sealed class PrisonCourse
    {
        // Chunk order of the branch, from the destination chunk on. Each set is [stairs, cell, laser corridor x
        // CorridorChunks] (prison remake 2026-12-01: the corridor grew from one flat chunk to three, about 9 s at the
        // corridor speed), then the roof and the exit: 17 chunks. The corridor alternates the two prison corridor chunk types.
        public const int Sets = 3, CorridorChunks = 3, SetLength = 2 + CorridorChunks;
        public static readonly int[] Chunks = { 7, 4, 5, 4, 5, 7, 5, 4, 5, 4, 7, 4, 5, 4, 5, 6, RouteSurface.PrisonExit };
        // Branch index of the first roof chunk (after the three sets).
        public const int RoofIndex = Sets * SetLength;
        public static int CellIndex(int set) => set * SetLength + 1;
        public static int CorridorIndex(int set) => set * SetLength + 2;
        // Metres into the laser corridor of a branch index (-1 when the index is not a corridor chunk); set is its set.
        public static float CorridorZ(int branchIndex, float localZ, out int set)
        {
            set = -1;
            if (branchIndex < 0 || branchIndex >= RoofIndex || branchIndex % SetLength < 2) return -1f;
            set = branchIndex / SetLength;
            return (branchIndex - CorridorIndex(set)) * RouteSurface.Length + localZ;
        }
        // RoutePlan branch hook: the same fixed sets on every lap (the visit makes them harder, not the layout).
        public static int[] Branch(int lap) => (int[])Chunks.Clone();
        // First route chunk of the prison branch in this chunk's lap, once the fork chose the prison (-1 otherwise).
        public static int BranchStart(RoutePlan plan, int sequence)
        {
            // The tutorial's flat run-up counts as its branch too (the cell door ahead is placed from there).
            if (TutorialCourse.PrisonChapter) return sequence >= 0 && sequence < TutorialCourse.PrisonLap.Length ? TutorialCourse.PrisonLead : -1;
            if (plan == null || !plan.Extended || !plan.HasFork(sequence) || plan.DestinationAt(sequence) != 0) return -1;
            return sequence - plan.LocalSequence(sequence) + CartFork.DestinationChunk;
        }
        // Index of a route chunk inside a chosen prison branch, or -1.
        public static int BranchIndex(RoutePlan plan, int sequence)
        {
            if (TutorialCourse.PrisonChapter) return TutorialCourse.PrisonIndex(sequence);
            if (plan == null || !plan.Extended || !plan.HasFork(sequence) || plan.DestinationAt(sequence) != 0) return -1;
            int index = plan.LocalSequence(sequence) - CartFork.DestinationChunk;
            return index >= 0 && index < Chunks.Length ? index : -1;
        }
        // Where the runner stops in the cell chunk (local metres): the door is drawn beside this point.
        public const float DoorZ = 12f;
        // After the runner stops: the lights go out for BlackoutSeconds, then the flashlights take WarnSeconds to reach the
        // door (the warning). Hiding early is free.
        public const float BlackoutSeconds = .5f, WarnSeconds = 1f, LeadSeconds = BlackoutSeconds + WarnSeconds;
        // Standing must last this long under the light to count (one dropped pose frame is not an alarm).
        public const float SpotGrace = .25f;
        // Speeds by phase (m/s), times the running pace: a stair chunk takes about 10 s, a corridor chunk about 3 s.
        public const float StairSpeed = 2.4f, ApproachSpeed = 6f, FlatSpeed = 8f;
        // Lock gauge fill per second is (DepthBase + DepthGain * depth) / hold time: a deep squat (depth 1) held from the stop
        // fills it at 80% of the hold, depth .67 just in time, a shallow duck (about .3) never. The keyboard fills at the
        // base keyboard rate (no depth).
        public const float DepthBase = .5f, DepthGain = .75f, KeyboardRate = 1.1f;

        public PrisonPhase Phase { get; private set; }
        // 0..2 while in a set (-1 outside the branch).
        public int Set { get; private set; } = -1;
        // 1 for the first prison visit of the run, 2 for the second, ...
        public int Visit { get; private set; } = 1;
        public float HideSeconds => HideSecondsFor(Visit);
        // Seconds the flashlights take to pass over the door, by visit.
        public static float HideSecondsFor(int visit) => visit <= 1 ? 2.5f : visit == 2 ? 3f : 3.5f;
        // Knee beat on the prison stairs: the allowed gap between steps shrinks a little each visit, to .9 at most (owner
        // 2026-12-04: .8 of the 1 s gap was the owner's own slowest knee beat).
        public static float StairGapScale(int visit) => visit <= 1 ? 1f : visit == 2 ? .95f : .9f;
        public float GapScale => StairGapScale(Visit);
        // Seconds since the runner stopped at the door (0 outside the hold).
        public float HoldClock { get; private set; }
        // Sharp ears trait: the searchlight takes this much longer to come round before it sweeps (set from the run's traits).
        public float LeadBonus { get; set; }
        public float Lead => LeadSeconds + LeadBonus;
        public float HoldSeconds => Lead + HideSeconds;
        // 0..1 over the light's sweep (0 before it reaches the door).
        public float LightProgress => Phase == PrisonPhase.Hold ? Clamp01((HoldClock - Lead) / HideSeconds) : 0f;
        public bool LightOn => Phase == PrisonPhase.Hold && HoldClock >= Lead;
        public float LockGauge { get; private set; }
        // Dexterity trait: the lock gauge fills this much faster (.1 = 10%); set from the run's traits.
        public float LockBonus { get; set; }
        public bool Hidden { get; private set; }
        // Per set of this visit: the cell opened, the alarm went off.
        public readonly bool[] Opened = new bool[Sets], Spotted = new bool[Sets];
        public int Alarms { get; private set; }
        // Monkeys freed this visit (cells plus the roof bonus).
        public int Rescued { get; private set; }
        public bool RoofBonus { get; private set; }
        // The stairs after an alarm (-1: none): only the music plays the chase there; the distance rule is the same everywhere.
        public int ChasedSet { get; private set; } = -1;
        public bool WardenChasing => Phase == PrisonPhase.Stairs && Set >= 0 && Set == ChasedSet;
        // The speed the prison wants now (null outside the branch: the base speed applies), and where the runner must stop.
        public float? Speed { get; private set; }
        public bool Holding => Phase == PrisonPhase.Hold;
        // The beams of this visit's laser corridors (the tutorial's two in the prison chapter).
        public LaserBeam[] Lasers => TutorialCourse.PrisonChapter ? PrisonLasers.Tutorial : PrisonLasers.Layout(Visit);

        // The flashlights saw the runner (set index): alarm bell, the warden lunges closer.
        public event Action<int> Alarm;
        // A cell door opened (set index): a monkey joins.
        public event Action<int> CellOpened;
        // Three cells and no alarm: one more monkey on the roof.
        public event Action RoofRescue;
        // The runner stopped at a door (set index): the blackout, then the flashlights come.
        public event Action<int> HoldStarted;

        private float spotted;
        // Per set: the hold at its door is over.
        private readonly bool[] held = new bool[Sets];

        // Role of a branch index (0..10): set and phase by chunk; -1 set for the roof chunks.
        public static PrisonPhase PhaseOf(int branchIndex, float localZ, out int set)
        {
            set = -1;
            if (branchIndex < 0 || branchIndex >= Chunks.Length) return PrisonPhase.None;
            if (branchIndex >= RoofIndex) return PrisonPhase.Roof;
            set = branchIndex / SetLength;
            int role = branchIndex % SetLength;
            // A hair before the door counts: the runner is stopped exactly at it, give or take float rounding.
            return role == 0 ? PrisonPhase.Stairs : role >= 2 ? PrisonPhase.Flat : localZ < DoorZ - .05f ? PrisonPhase.Approach : PrisonPhase.Hold;
        }

        // A new visit to the prison branch (visit = how many prison stays the run has had, this one included).
        public void Begin(int visit)
        {
            Visit = Math.Max(1, visit);
            Array.Clear(Opened, 0, Sets); Array.Clear(Spotted, 0, Sets);
            Alarms = Rescued = 0; RoofBonus = false; ChasedSet = -1; LockGauge = 0f; HoldClock = 0f; Hidden = false; spotted = 0f;
            Array.Clear(held, 0, Sets); Phase = PrisonPhase.None; Set = -1; Speed = null;
        }

        public void Reset() { Begin(1); Visit = 1; }

        // branchIndex: chunk index inside the prison branch (-1 outside); localZ: metres into that chunk.
        // hidden: crouched under the line (pose) or holding S (keyboard); depth: 0..1 crouch depth, negative for the keyboard.
        // Returns the local z the runner may not pass this tick (the door while holding), or float.MaxValue.
        public float Tick(float dt, int branchIndex, float localZ, bool hidden, float depth)
        {
            var phase = PhaseOf(branchIndex, localZ, out int set);
            // After the light has passed (or the alarm), the rest of the cell chunk is walked like the flat.
            if (phase == PrisonPhase.Hold && held[set]) phase = PrisonPhase.Flat;
            if (phase == PrisonPhase.Hold && Phase != PrisonPhase.Hold) StartHold(set);
            Phase = phase; Set = set;
            Hidden = hidden && phase != PrisonPhase.None;
            switch (phase)
            {
                case PrisonPhase.None: Speed = null; return float.MaxValue;
                case PrisonPhase.Stairs: Speed = StairSpeed; return float.MaxValue;
                case PrisonPhase.Approach: Speed = ApproachSpeed; return held[set] ? float.MaxValue : DoorZ;
                case PrisonPhase.Flat: Speed = FlatSpeed; return float.MaxValue;
                case PrisonPhase.Roof:
                    Speed = null;
                    if (!RoofBonus && Rescued >= Sets && Alarms == 0) { RoofBonus = true; Rescued++; RoofRescue?.Invoke(); }
                    return float.MaxValue;
            }
            // Hold.
            Speed = 0f;
            HoldClock += Math.Max(0f, dt);
            if (hidden && !Opened[Set] && !Spotted[Set])
            {
                float rate = (depth < 0f ? KeyboardRate : DepthBase + DepthGain * Clamp01(depth)) * (1f + LockBonus);
                LockGauge = Math.Min(1f, LockGauge + rate * dt / HoldSeconds);
                if (LockGauge >= 1f) { Opened[Set] = true; Rescued++; CellOpened?.Invoke(Set); }
            }
            if (LightOn && !hidden && !Spotted[Set])
            {
                spotted += dt;
                if (spotted >= SpotGrace) { Spot(); return float.MaxValue; }
            }
            else spotted = 0f;
            if (HoldClock >= HoldSeconds) { Release(); return float.MaxValue; }
            return DoorZ;
        }

        private void StartHold(int set)
        {
            HoldClock = 0f; LockGauge = Opened[set] ? 1f : 0f; spotted = 0f;
            HoldStarted?.Invoke(set);
        }
        private void Spot()
        {
            Spotted[Set] = true; Alarms++; LockGauge = 0f;
            if (Set + 1 < Sets) ChasedSet = Set + 1;
            int set = Set;
            Release();
            Alarm?.Invoke(set);
        }
        // The light has passed (or the alarm rang): walk on through the rest of the cell chunk.
        private void Release() { held[Set] = true; Phase = PrisonPhase.Flat; Speed = FlatSpeed; HoldClock = 0f; spotted = 0f; }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}

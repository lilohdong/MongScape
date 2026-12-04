using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Mongscape.Domain
{
    public enum ZooNoteKind { Jump, ArmsUp }
    public enum ZooTier { Easy, Normal, Hard }

    public readonly struct ZooNote
    {
        public readonly int Beat;
        public readonly float Time;
        public readonly ZooNoteKind Kind;
        public ZooNote(int beat, float time, ZooNoteKind kind) { Beat = beat; Time = time; Kind = kind; }
    }

    // One note chart of the zoo song (plan 1-2b, 1-2c): the beatmap JSON from Tools/Music/zoo (bpm, offset_sec, notes).
    public sealed class ZooBeatmap
    {
        public string Chart = "", Difficulty = "";
        public float Bpm = 160f, Offset, Length = 60f;
        public readonly List<ZooNote> Notes = new List<ZooNote>();
        public float BeatSeconds => 60f / Math.Max(1f, Bpm);
        public float BarSeconds => BeatSeconds * 4f;
        public ZooTier Tier => Difficulty == "easy" ? ZooTier.Easy : Difficulty == "hard" ? ZooTier.Hard : ZooTier.Normal;
        // The break (bars 19-22): the iron gate sprint, no notes.
        public float BreakStart => 18 * BarSeconds + Offset;
        public float BreakEnd => 22 * BarSeconds + Offset;

        private static readonly Regex NoteRx = new Regex("\\{[^{}]*?\"beat\"\\s*:\\s*(\\d+)[^{}]*?\"type\"\\s*:\\s*\"(jump|arms_up)\"[^{}]*\\}");
        private static float Number(string json, string key, float fallback)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?[0-9.]+)");
            return m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
        }
        private static string Text(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }
        public static ZooBeatmap Parse(string json)
        {
            var map = new ZooBeatmap();
            if (string.IsNullOrEmpty(json)) return map;
            map.Chart = Text(json, "chart"); map.Difficulty = Text(json, "difficulty");
            map.Bpm = Number(json, "bpm", 160f); map.Offset = Number(json, "offset_sec", 0f); map.Length = Number(json, "length_sec", 60f);
            int notesAt = json.IndexOf("\"notes\"", StringComparison.Ordinal);
            if (notesAt < 0) return map;
            foreach (Match m in NoteRx.Matches(json, notesAt))
            {
                int beat = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                map.Notes.Add(new ZooNote(beat, map.Offset + beat * map.BeatSeconds, m.Groups[2].Value == "jump" ? ZooNoteKind.Jump : ZooNoteKind.ArmsUp));
            }
            map.Notes.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            return map;
        }

        // Plan 3-3: the zoo visit picks the tier (1st easy, 2nd normal, 3rd and later hard), a random chart inside the tier.
        public static ZooTier TierForVisit(int visit) => visit <= 1 ? ZooTier.Easy : visit == 2 ? ZooTier.Normal : ZooTier.Hard;
        public static ZooBeatmap Pick(IList<ZooBeatmap> charts, int visit, Random random)
        {
            if (charts == null || charts.Count == 0) return null;
            var tier = TierForVisit(visit); var same = new List<ZooBeatmap>();
            foreach (var chart in charts) if (chart != null && chart.Tier == tier) same.Add(chart);
            if (same.Count == 0) foreach (var chart in charts) if (chart != null && chart.Tier == ZooTier.Normal) same.Add(chart);
            if (same.Count == 0) same.AddRange(charts);
            return same[(random ?? new Random()).Next(same.Count)];
        }
    }

    public enum ZooPhase { Idle, Cut, Shout, Song, Done }

    // What the lion is doing (the art clips AN_Lion_*): breaking out of the cage in the entry cut, running behind, roaring as
    // the warning before a bite, and pouncing when it bites.
    public enum LionAction { CageBreakout, Run, Roar, Pounce }

    // The zoo tutorial's short practice course: a few fences and bars, five of every eight passed. The lion never gets close
    // enough to roar by itself.
    public static class ZooPractice
    {
        public const string Chart = "zoo_chase_v1.easy_a";
        public const float LionCap = .8f, Length = 200f;
        public static int PassHits(int obstacles) => (obstacles * 5 + 7) / 8;
    }

    // What a jump looks like on screen (owner 2026-12-04): a tree falling across the path, an elephant laying its trunk across
    // it, or a giraffe bringing its neck down to it. Only the picture differs: every one is a Jump to the judge and the results.
    public enum ZooJumpLook { Tree, Trunk, Neck }

    // A low jump obstacle (a tree, a trunk or a neck) or a narrowing set of bars (arms up) at a distance from the zoo entry.
    public readonly struct ZooObstacle
    {
        public readonly float Distance;
        public readonly ZooNoteKind Kind;
        public readonly ZooJumpLook Look;
        public ZooObstacle(float distance, ZooNoteKind kind, ZooJumpLook look = ZooJumpLook.Tree) { Distance = distance; Kind = kind; Look = look; }
    }

    // The zoo map (owner decision 2026-11-27 08:19): run away from the lion. The song only plays in the background.
    // Distance chase (2026-11-30): the lion is the zoo's chaser in the run's one distance (RunSession.Pursuit). This class
    // places and judges the fences and bars (a missed one staggers the runner, ZooMapView) and follows the distance for the
    // lion's place, the mirror and the roar (Lion = closeness, 0 far away, 1 at the heels). Fences and bars stand at distances,
    // not on beats. The iron gate stretch (the sprint) lies between GateStart and GateEnd: the lion sprints too
    // (ChaseTuning.GatePace).
    public sealed class ZooChase
    {
        public const float CutSeconds = 2f, ShoutSeconds = 1f, GraceSeconds = 1f, RoarSeconds = 1.5f;
        // Lion closeness (0 far away, 1 at the heels). The mirror shows from MirrorAt (the chaser's ShowGap); the lion roars
        // as it comes within RoarAt (DangerGap).
        public const float MirrorAt = 1f - ChaseTuning.ShowGap / ChaseTuning.MaxGap, RoarAt = 1f - ChaseTuning.DangerGap / ChaseTuning.MaxGap;
        // How far before (Ahead) and after (Behind) an obstacle a jump or an arms-up still counts, in metres (generous).
        public const float Ahead = 7f, Behind = 1.5f;
        // Bars count from further ahead than fences: the "만세!" cue shows 12 m ahead (TutorialDirector) and the bars start
        // narrowing about 16 m ahead (ZooMapView), so hands raised at the cue already count. A raise held from earlier counts
        // too: the pose input repeats the arms-up while both hands stay up (PoseCommandSource). Bars stand at least 12.75 m
        // apart (SpacingFor x .85), so one arms-up never reaches two sets.
        public const float ArmsUpAhead = 12f;
        // The tutorial's practice course calls "점프!" this far ahead (TutorialDirector.ZooCueDistance) and counts a jump
        // from there (review 2-5: a quick jump at the call came before the 7 m window and failed with no reason given).
        public const float PracticeJumpAhead = 12f;
        // The zoo course length in metres, and the metres kept clear for the entry cut and the shout, and before the exit.
        public const float CourseLength = 540f, StartClear = 34f, EndClear = 30f;
        public static float GateStartOf(float length) => length * .55f;
        public static float GateEndOf(float length) => length * .7f;
        // Gap between obstacles by visit (metres): wider on the first visit.
        public static float SpacingFor(int visit) => visit <= 1 ? 24f : visit == 2 ? 19f : 15f;

        // Places jumps and bars over a course: jumps twice as often as bars, none in the entry, the gate stretch or the exit,
        // and none within ZooRescuePlan.ObstacleClear of a monkey cage. The jumps take the three looks evenly (JumpLooks).
        public static List<ZooObstacle> Layout(float length, int visit, Random random, bool gate = true, IList<ZooCage> cages = null)
        {
            random ??= new Random(); var list = new List<ZooObstacle>();
            float spacing = SpacingFor(visit), d = StartClear;
            float gateStart = GateStartOf(length), gateEnd = GateEndOf(length);
            var looks = new JumpLooks(random);
            while (d < length - EndClear)
            {
                if ((!gate || d < gateStart - 8f || d > gateEnd + 8f) && ZooRescuePlan.ClearOf(d, cages))
                {
                    var kind = random.Next(3) == 2 ? ZooNoteKind.ArmsUp : ZooNoteKind.Jump;
                    list.Add(new ZooObstacle(d, kind, kind == ZooNoteKind.Jump ? looks.Next() : ZooJumpLook.Tree));
                }
                d += spacing * (.85f + .3f * (float)random.NextDouble());
            }
            return list;
        }
        // The jump looks in shuffled rounds of three: every three jumps in a row show all three, and a round never starts with
        // the look that ended the one before, so the same look never comes twice in a row.
        public sealed class JumpLooks
        {
            private readonly Random random;
            private readonly ZooJumpLook[] round = { ZooJumpLook.Tree, ZooJumpLook.Trunk, ZooJumpLook.Neck };
            private int next = 3;
            public JumpLooks(Random random) { this.random = random ?? new Random(); }
            public ZooJumpLook Next()
            {
                if (next >= 3)
                {
                    var last = round[2];
                    for (int i = 2; i > 0; i--) { int j = random.Next(i + 1); var t = round[i]; round[i] = round[j]; round[j] = t; }
                    if (round[0] == last) { int j = 1 + random.Next(2); round[0] = round[j]; round[j] = last; }
                    next = 0;
                }
                return round[next++];
            }
        }

        // Zoo base speed (m/s).
        public float BaseSpeed = 9f;
        public float Length { get; private set; } = CourseLength;
        public bool HasGate { get; private set; } = true;
        public float GateStart => GateStartOf(Length);
        public float GateEnd => GateEndOf(Length);
        // The roar before a bite (RoarLeadFor).
        public float RoarLead = RoarSeconds;
        public static float RoarLeadFor(float warningCueSeconds) => RoarSeconds + Math.Max(0f, warningCueSeconds);
        public bool Practice;
        // Easy judging (EasyWindow.Zoo): every distance a jump or an arms-up counts from is WindowScale times as long.
        public bool Easy;
        private float BehindNow => EasyWindow.Zoo(Behind, Easy);
        public LionAction ActionAt(float pounceSeconds) => Phase == ZooPhase.Cut ? LionAction.CageBreakout
            : Roaring ? LionAction.Roar : LionAction.Run;
        // The tutorial's look in the mirror holds the lion close for a moment.
        public void ShowLion() { if (Practice && Active) { Lion = ZooPractice.LionCap; peekUntil = Clock + RoarSeconds; } }
        private float peekUntil = -1f;
        private float Capped(float lion) => Practice ? Math.Min(lion, ZooPractice.LionCap) : lion;

        public readonly List<ZooObstacle> Obstacles = new List<ZooObstacle>();
        // The monkey cages by the fence (ZooRescuePlan), judged while the song runs.
        public readonly ZooRescueJudge Rescue = new ZooRescueJudge();
        public float CageZ(int index) => EntryZ + Rescue.Cages[index].Distance;
        public ZooPhase Phase { get; private set; } = ZooPhase.Idle;
        // Seconds since the zoo started (the cut and the shout, the roar).
        public float Clock { get; private set; }
        // Metres run since the entry.
        public float Distance { get; private set; }
        public float EntryZ { get; private set; }
        public float Lion { get; private set; }
        public float RoarLeft { get; private set; }
        public bool Roaring => RoarLeft > 0f;
        public int Hits { get; private set; }
        public int Misses { get; private set; }
        public bool MirrorVisible => Phase == ZooPhase.Song && (Lion >= MirrorAt || Roaring);
        public bool Judging => Phase == ZooPhase.Song;
        public bool InGrace => Phase == ZooPhase.Song && Clock < CutSeconds + ShoutSeconds + GraceSeconds;
        public bool InGate => HasGate && Distance >= GateStart && Distance < GateEnd;
        public bool Active => Phase != ZooPhase.Idle && Phase != ZooPhase.Done;

        // Judged obstacles (index into Obstacles): true passed, false missed.
        public event Action<int, bool> Judged;
        public event Action RoarStarted, Started, Finished;

        private readonly List<int> state = new List<int>(); // 0 open, 1 passed, 2 missed
        private int nextOpen;

        public void Start(IList<ZooObstacle> obstacles, float entryZ, float length = CourseLength, bool gate = true, IList<ZooCage> cages = null)
        {
            Obstacles.Clear(); if (obstacles != null) Obstacles.AddRange(obstacles); Rescue.Start(cages);
            EntryZ = entryZ; Length = length; HasGate = gate;
            Clock = 0f; Distance = 0f; Lion = 0f; RoarLeft = 0f; Hits = Misses = 0; nextOpen = 0; nearBefore = false; peekUntil = -1f;
            state.Clear(); for (int i = 0; i < Obstacles.Count; i++) state.Add(0);
            Phase = ZooPhase.Cut; Started?.Invoke();
        }
        public void Stop() { if (Active) { Phase = ZooPhase.Done; Finished?.Invoke(); } RoarLeft = 0f; }
        public void Reset() { Phase = ZooPhase.Idle; Obstacles.Clear(); Rescue.Clear(); Clock = 0f; Distance = 0f; Lion = 0f; RoarLeft = 0f; state.Clear(); nextOpen = 0; }

        public float ObstacleZ(int index) => EntryZ + Obstacles[index].Distance;
        public bool IsJudged(int index) => index >= 0 && index < state.Count && state[index] != 0;
        public bool WasHit(int index) => index >= 0 && index < state.Count && state[index] == 1;
        // The zoo branch for RoutePlan.SetBranchLayout: zoo chunks (12) for the course and a little room, then the return
        // chunk (3). One lane, no stairs.
        public static int[] Branch()
        {
            int zoo = (int)Math.Ceiling((CourseLength + 20f) / RouteSurface.Length);
            var chunks = new int[zoo + 1];
            for (int i = 0; i < zoo; i++) chunks[i] = 12;
            chunks[zoo] = 3;
            return chunks;
        }

        // distance: metres the runner has covered since the entry. closeness: the lion's closeness from the run's distance
        // chase (RunSession.Pursuit.Closeness). speed: the runner's speed now (the cage reach window); unset, the base speed.
        public void Tick(float dt, float distance, float closeness, float speed = -1f)
        {
            if (!Active || dt <= 0f) return;
            Clock += dt; Distance = Math.Max(Distance, distance);
            if (Phase == ZooPhase.Cut && Clock >= CutSeconds) Phase = ZooPhase.Shout;
            if (Phase == ZooPhase.Shout && Clock >= CutSeconds + ShoutSeconds) Phase = ZooPhase.Song;
            if (Phase != ZooPhase.Song) return;
            while (nextOpen < state.Count && Obstacles[nextOpen].Distance + BehindNow < Distance)
            {
                if (state[nextOpen] == 0) Judge(nextOpen, false);
                nextOpen++;
            }
            Rescue.Tick(Distance, speed > 0f ? speed : BaseSpeed);
            Lion = Capped(Clamp(Clock < peekUntil ? Math.Max(closeness, ZooPractice.LionCap) : closeness));
            UpdateRoar(dt);
            if (Distance >= Length) Stop();
        }
        // The roar: once each time the lion comes within RoarAt (the close cue, longer with the sharp ears trait).
        private bool nearBefore;
        private void UpdateRoar(float dt)
        {
            bool near = Lion >= RoarAt;
            if (near && !nearBefore) { RoarLeft = Math.Max(RoarSeconds, RoarLead); RoarStarted?.Invoke(); }
            else if (Roaring) RoarLeft = Math.Max(0f, RoarLeft - dt);
            nearBefore = near;
        }
        // A jump or an arms-up at the current distance. Returns the obstacle it passed, or -1.
        public int Input(ZooNoteKind kind)
        {
            if (Phase != ZooPhase.Song) return -1;
            float window = EasyWindow.Zoo(kind == ZooNoteKind.ArmsUp ? ArmsUpAhead : Practice ? PracticeJumpAhead : Ahead, Easy);
            for (int i = nextOpen; i < state.Count; i++)
            {
                float ahead = Obstacles[i].Distance - Distance;
                if (ahead > window) break;
                if (state[i] != 0 || Obstacles[i].Kind != kind || ahead < -BehindNow) continue;
                Judge(i, true); return i;
            }
            return -1;
        }
        private void Judge(int index, bool hit)
        {
            state[index] = hit ? 1 : 2;
            if (hit) Hits++; else Misses++;
            Judged?.Invoke(index, hit);
        }
        private static float Clamp(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }

    // Keyboard running (owner 2026-11-27 08:25): F and J pressed in turn count one step each, the same steps a minute as running
    // in place (the same key twice in a row counts nothing). Counts over the last Window seconds, like the camera.
    public sealed class KeyStepCadence
    {
        public const float Window = 3f;
        private readonly Queue<double> steps = new Queue<double>();
        private int last = -1;
        // key: 0 for F, 1 for J. Returns true when it counted a step.
        public bool Press(int key, double now)
        {
            if (key == last) return false;
            last = key; steps.Enqueue(now); Count++; return true;
        }
        // Steps counted since the reset, and the key of the latest one (0 F, 1 J; -1 none): the step signal and the tutorial's
        // running lesson (which counts the change) read them.
        public int Count { get; private set; }
        public int LastKey => last;
        public float StepsPerMinute(double now)
        {
            while (steps.Count > 0 && now - steps.Peek() > Window) steps.Dequeue();
            return steps.Count * 60f / Window;
        }
        public void Reset() { steps.Clear(); last = -1; Count = 0; }
    }
}

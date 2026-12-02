using System;

namespace Mongscape.Domain
{
    // The action a short cue at the bottom of the screen asks for (owner 2026-12-01: only at the moment an action is needed,
    // never a standing line of guidance).
    // Swing: running (the upper body swings its arms in turn); only the tutorial shows it, in place of a demo clip.
    public enum CueAction { Jump, Crouch, Side, Fork, LeanLeft, LeanRight, ReachLeft, ReachRight, Knees, ArmsUp, Hide, Swing }
    // How the shown cue ends: still waiting, done (turns green and goes), missed (goes after a moment).
    public enum CueStatus { Pending, Done, Missed }
    public enum CuePhase { None, Showing, Done, Missed }

    // One thing on the course a cue is about: an obstacle, a rail gap, a wall monkey, a fork, a stair, a zoo note, a cell door.
    // Source is the object that owns it (an obstacle, the zoo chase, the prison course) and Index tells its parts apart.
    public readonly struct CueKey : IEquatable<CueKey>
    {
        public readonly object Source;
        public readonly int Index;
        public CueKey(object source, int index) { Source = source; Index = index; }
        public bool IsEmpty => Source == null;
        public bool Equals(CueKey other) => ReferenceEquals(Source, other.Source) && Index == other.Index;
        public override bool Equals(object obj) => obj is CueKey k && Equals(k);
        public override int GetHashCode() => (Source == null ? 0 : Source.GetHashCode()) * 397 ^ Index;
    }

    // What each cue says for each play style: a short word and, for the keyboard, the key to press (shown as a key cap).
    public static class ActionCueText
    {
        public static string Word(CueAction action, PlayStyle style)
        {
            bool keys = style == PlayStyle.Keyboard, upper = style == PlayStyle.UpperBody;
            switch (action)
            {
                // The upper body jumps with arms out in a T.
                case CueAction.Jump: return upper ? "팔 벌려!" : "점프!";
                case CueAction.Crouch: case CueAction.Hide: return "숙여!";
                // The upper body moves lanes by tilting the shoulders.
                case CueAction.Side: return upper ? "기울여!" : "옆으로!";
                case CueAction.Fork: return "길 골라!";
                case CueAction.LeanLeft: return keys ? "왼쪽!" : "왼쪽 기울여!";
                case CueAction.LeanRight: return keys ? "오른쪽!" : "오른쪽 기울여!";
                case CueAction.ReachLeft: case CueAction.ReachRight: return "손 뻗어!";
                // Stairs: high knees, the upper body pulls the elbows down in turn, the keys tap W.
                case CueAction.Knees: return keys ? "연타!" : upper ? "팔 당겨!" : "무릎 높이!";
                case CueAction.ArmsUp: return "만세!";
                case CueAction.Swing: return upper ? "팔 흔들어!" : "달려!";
                default: return "";
            }
        }
        // The key cap for keyboard play (null for the camera styles).
        public static string Key(CueAction action, PlayStyle style)
        {
            if (style != PlayStyle.Keyboard) return null;
            switch (action)
            {
                case CueAction.Jump: return "Space";
                case CueAction.Crouch: case CueAction.Hide: return "S";
                case CueAction.Side: case CueAction.Fork: return "A  D";
                case CueAction.LeanLeft: return "A";
                case CueAction.LeanRight: return "D";
                case CueAction.ReachLeft: return "Q";
                case CueAction.ReachRight: return "E";
                case CueAction.Knees: case CueAction.ArmsUp: return "W";
                case CueAction.Swing: return "F  J";
                default: return null;
            }
        }
        // The one-line form (logs, tests, docs): the key and the word.
        public static string Line(CueAction action, PlayStyle style) { var key = Key(action, style); return key == null ? Word(action, style) : key + " " + Word(action, style); }
    }

    // The one cue on screen. Each frame the caller passes the status of the shown cue's target and the nearest target now
    // due (if any). A cue shows until its target is done (green, then gone at once) or missed (gone 0.3 s later); a target
    // that was already answered never shows again, and only one cue shows at a time.
    public sealed class ActionCueTrack
    {
        // Cues come about a second before the action is needed (jumps and crouches follow ActionTiming).
        public const float LeadSeconds = 1f;
        public const float FadeInSeconds = .12f, DoneSeconds = .35f, MissSeconds = .3f;
        public CuePhase Phase { get; private set; }
        public CueKey Key { get; private set; }
        public CueAction Action { get; private set; }
        private float since;
        // The last answered targets (a done jump's obstacle is still the nearest one for a moment).
        private readonly CueKey[] answered = new CueKey[8];
        private int next;

        public bool Visible => Phase != CuePhase.None;
        public float Age(float now) => now - since;
        public void Clear() { Phase = CuePhase.None; Key = default; for (int i = 0; i < answered.Length; i++) answered[i] = default; }

        public void Tick(float now, CueStatus current, bool hasNearest, CueKey nearest, CueAction nearestAction)
        {
            if (Phase == CuePhase.Showing)
            {
                if (current == CueStatus.Done) { Resolve(CuePhase.Done, now); return; }
                if (current == CueStatus.Missed) { Resolve(CuePhase.Missed, now); return; }
                // A nearer target took over (the shown one is still pending but no longer the closest).
                if (hasNearest && !nearest.Equals(Key) && !Answered(nearest)) Show(nearest, nearestAction, now);
                return;
            }
            if (Phase == CuePhase.Done && now - since >= DoneSeconds || Phase == CuePhase.Missed && now - since >= MissSeconds) Phase = CuePhase.None;
            if (Phase == CuePhase.None && hasNearest && !Answered(nearest)) Show(nearest, nearestAction, now);
        }
        private void Show(CueKey key, CueAction action, float now) { Key = key; Action = action; Phase = CuePhase.Showing; since = now; }
        private void Resolve(CuePhase phase, float now) { Phase = phase; since = now; answered[next] = Key; next = (next + 1) % answered.Length; }
        private bool Answered(CueKey key) { foreach (var k in answered) if (!k.IsEmpty && k.Equals(key)) return true; return false; }

        // Opacity: a quick fade in; a done cue fades out over its green moment; a missed one stays dim until it goes.
        public float Alpha(float now)
        {
            float t = now - since;
            switch (Phase)
            {
                case CuePhase.Showing: return Clamp01(t / FadeInSeconds);
                case CuePhase.Done: return 1f - Clamp01((t - DoneSeconds * .5f) / (DoneSeconds * .5f));
                case CuePhase.Missed: return .6f;
                default: return 0f;
            }
        }
        private static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }
}

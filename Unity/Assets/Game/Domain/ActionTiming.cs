using System;

namespace Mongscape.Domain
{
    // When to call "점프!" and "숙이기!" so that acting on the call clears the obstacle.
    // An obstacle is judged at the instant the runner reaches it: a jump must still be above the clearance height then,
    // and a crouch must still be held. The call therefore comes at "action time before the obstacle" plus the time the player
    // needs to react (and, with a camera, for the pose to register). Calling it earlier makes an obedient jump land short.
    public static class ActionTiming
    {
        // Seconds from the call to the game receiving the action: reading and reacting, plus pose detection for camera play.
        public const float KeyboardLead = .3f, CameraLead = .45f;
        // A jump clears a jump obstacle above this height (SafePatternValidator: crates and carts).
        public const float JumpClearance = .9f;
        public static float Lead(PlayStyle style) => style == PlayStyle.Keyboard ? KeyboardLead : CameraLead;

        // Seconds after take-off during which the runner is above the clearance height.
        public static void JumpClearWindow(RunConfig config, out float enter, out float exit)
        {
            float g = Math.Max(.01f, config.Gravity), v = (float)Math.Sqrt(2f * g * config.JumpHeight);
            float disc = v * v - 2f * g * JumpClearance;
            if (disc <= 0) { enter = exit = v / g; return; }
            float root = (float)Math.Sqrt(disc);
            enter = (v - root) / g; exit = (v + root) / g;
        }
        // Take-off this long before the obstacle sits in the middle of the clear window.
        public static float JumpTakeoff(RunConfig config) { JumpClearWindow(config, out float enter, out float exit); return (enter + exit) * .5f; }
        // A single crouch lasts CrouchSeconds; starting it halfway through that before the obstacle leaves margin both ways.
        public static float CrouchStart(RunConfig config) => Math.Max(.1f, config.CrouchSeconds) * .5f;

        public static float JumpCueSeconds(RunConfig config, PlayStyle style) => JumpTakeoff(config) + Lead(style);
        public static float CrouchCueSeconds(RunConfig config, PlayStyle style) => CrouchStart(config) + Lead(style);
        // The call is due once the runner is within that many seconds of the obstacle at its current speed.
        public static bool Due(float distance, float speed, float cueSeconds) => distance >= 0 && distance <= Math.Max(1f, speed) * cueSeconds;
    }

    // Easy judging (owner 2026-12-04): the time around an obstacle in which a jump or a crouch clears it is WindowScale times
    // as long, widened by the same share before and after. The cues keep their normal timing (ActionTiming).
    public static class EasyWindow
    {
        public const float WindowScale = 1.5f;
        // Added on each side of a window this long.
        public static float Extra(float width) => Math.Max(0f, width) * (WindowScale - 1f) * .5f;
        // sinceTakeOff: seconds from the take-off to reaching the obstacle (negative: the jump came after it).
        public static bool JumpClears(RunConfig config, float sinceTakeOff)
        {
            ActionTiming.JumpClearWindow(config, out float enter, out float exit);
            float extra = Extra(exit - enter);
            return sinceTakeOff >= enter - extra && sinceTakeOff <= exit + extra;
        }
        // How long after reaching an obstacle a late jump or crouch may still clear it (the judging waits this long).
        public static float Late(ObstacleKind kind, RunConfig config)
        {
            if (kind == ObstacleKind.Pipe) return Extra(config.CrouchSeconds);
            if (kind != ObstacleKind.Crate && kind != ObstacleKind.Cart) return 0f;
            ActionTiming.JumpClearWindow(config, out float enter, out float exit);
            return Math.Max(0f, Extra(exit - enter) - enter);
        }
        // Obstacles cleared by a jump or a crouch (not by changing lanes).
        public static bool Applies(ObstacleKind kind) => kind == ObstacleKind.Crate || kind == ObstacleKind.Cart || kind == ObstacleKind.Pipe;
        // The zoo's distances (ZooChase.Ahead, Behind, ArmsUpAhead, PracticeJumpAhead) under easy judging.
        public static float Zoo(float metres, bool easy) => easy ? metres * WindowScale : metres;
    }
}

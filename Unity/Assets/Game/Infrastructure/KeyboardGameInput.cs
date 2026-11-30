using System.Collections.Generic;
using Mongscape.Application;
using Mongscape.Domain;
using UnityEngine.InputSystem;

namespace Mongscape.Infrastructure
{
    public sealed class KeyboardGameInput : IGameInput
    {
        private readonly Queue<MotionCommand> buffer = new Queue<MotionCommand>(6);
        public static bool StartPressed => (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame
            || Mouse.current.rightButton.wasPressedThisFrame || Mouse.current.middleButton.wasPressedThisFrame))
            || (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame);
        // R recalibrates the camera pose.
        public static bool RecalibratePressed => Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        // Esc pauses and resumes a run (plan 6-7a).
        public static bool PausePressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        // Tutorial verse: W held is the hands-up note (keyboard play has no arms to read).
        // Keyboard running (owner 2026-11-27): F and J pressed in turn are steps (KeyStepCadence).
        public static bool StepLeftPressed => Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
        public static bool StepRightPressed => Keyboard.current != null && Keyboard.current.jKey.wasPressedThisFrame;
        public static bool HandsHeld => Keyboard.current != null && Keyboard.current.wKey.isPressed;
        public static bool SettingsPressed => Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame;
        public static bool OverlayPressed => Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame;
        // F9 toggles demo invincibility, F7 ends the run at once (even while invincible) and F6 records joints; only development builds read them.
        public static bool ForceCatchPressed => Keyboard.current != null && Keyboard.current.f7Key.wasPressedThisFrame;
        public static bool PoseRecordPressed => Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame;
        public static bool InvinciblePressed =>Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame;
        // F8 (development builds): the small pose judgement display (knee angle, body size, rise speed, baseline, distance).
        public static bool PoseDebugPressed => Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame;
        // Korean names need the IME while the text fields are open.
        public static void SetTextInput(bool on) { if (Keyboard.current != null) Keyboard.current.SetIMEEnabled(on); }
        public void Poll()
        {
            Keyboard k = Keyboard.current;
            if (k == null) return;
            if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) buffer.Enqueue(MotionCommand.Left);
            if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) buffer.Enqueue(MotionCommand.Right);
            if (k.cKey.wasPressedThisFrame) buffer.Enqueue(MotionCommand.Center);
            if (k.spaceKey.wasPressedThisFrame) buffer.Enqueue(MotionCommand.Jump);
            if (k.sKey.isPressed || k.downArrowKey.isPressed) buffer.Enqueue(MotionCommand.Crouch);
            if (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) { buffer.Enqueue(MotionCommand.KneeStep); buffer.Enqueue(MotionCommand.ArmsUp); }
            // Mine rescue (plan 5-3): Q reaches to the left wall, E to the right; held keys keep reaching.
            if (k.qKey.isPressed) buffer.Enqueue(MotionCommand.ReachLeft);
            if (k.eKey.isPressed) buffer.Enqueue(MotionCommand.ReachRight);
        }
        public bool TryRead(out MotionCommand command) { command = MotionCommand.Center; if (buffer.Count == 0) return false; command = buffer.Dequeue(); return true; }
        public void Clear() { buffer.Clear(); }
    }
}

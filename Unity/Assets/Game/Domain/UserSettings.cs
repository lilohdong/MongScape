using System;

namespace Mongscape.Domain
{
    public enum QualityPreset { High, Balanced, Low, Custom }
    public enum ShadowSetting { Off, Low, High }

    // The game outputs Full HD. Fullscreen uses 1920x1080 (a smaller display keeps its own size); a window is 1920x1080
    // at most and leaves room for the taskbar and title bar on a display that is not larger than that.
    public static class OutputResolution
    {
        public const int Width = 1920, Height = 1080;
        public const float WindowMargin = .9f;
        public static void Choose(bool fullscreen, int displayWidth, int displayHeight, out int width, out int height)
        {
            width = Width; height = Height;
            if (displayWidth <= 0 || displayHeight <= 0) return;
            if (fullscreen)
            {
                if (displayWidth < Width || displayHeight < Height) { width = displayWidth; height = displayHeight; }
                return;
            }
            double scale = Math.Min(1, Math.Min(WindowMargin * displayWidth / Width, WindowMargin * displayHeight / Height));
            width = (int)Math.Round(Width * scale); height = (int)Math.Round(Height * scale);
        }
    }

    [Serializable]
    public sealed class TutorialMark { public string Owner = ""; public int Chapters; }

    // Player/operator options from the settings window. Saved on this PC; applied by the presentation layer.
    [Serializable]
    public sealed class UserSettings
    {
        public QualityPreset Preset = QualityPreset.High;
        public float RenderScale = 1f;
        public int FrameCap = 60;          // 0 = unlimited
        public bool VSync = false;
        public bool AutoPerformance = true;
        public bool HandMenus = true;
        public ShadowSetting Shadows = ShadowSetting.High;
        public bool AmbientOcclusion = true;
        // GPU Resident Drawer: draws the many repeated chunk meshes in instanced batches.
        public bool GpuResidentDrawer = true;
        // Scales how far small props and point lights stay active (1 = full distance).
        public float DetailDistance = 1f;
        public bool Fullscreen = true;
        public float MusicVolume = .35f, EffectsVolume = .7f;
        public string CameraDevice = "";
        public bool LiteLandmarkModel = false;
        public float LaneSensitivity = 1f; // >1 needs less body movement
        public bool PerformanceOverlay = false;
        // Pose diagnostics under the webcam preview (Editor and development builds only; off until switched on in the settings).
        public bool PoseDiagnostics = false;
        // Webcam preview in the bottom-right corner while playing a camera style.
        public bool InGameCamera = true;
        // Running ranking strip: everyone this week (default) or only this player's own runs on this PC.
        public bool RankStripMine = false;
        // 색약 모드: danger markers (banana rings) are drawn thicker so they do not rely on red alone.
        public bool ColorBlind = false;
        // The judging last chosen on the play style screen (0 보통, 1 쉬움; owner 2026-12-04). The keyboard ignores it.
        public int Judging = 0;
        // Members (account ids) on this PC who were offered the short tutorial of the exercise update (once each).
        public System.Collections.Generic.List<string> UpdatedTutorialSeen = new System.Collections.Generic.List<string>();
        // Beat sync (zoo): how many milliseconds late the player's jump lands after the beat; measured in tutorial chapter 2.
        public int SyncOffsetMs = 0;
        // True once the offset was measured (a measured 0 ms counts); settings saved before the flag count a nonzero value.
        public bool SyncMeasured = false;
        public const float DefaultCameraSync = .12f;
        // The delay the zoo judges notes with: the measured one, else the usual camera delay; the keyboard has none.
        public float ZooSyncSeconds(bool camera) => !camera ? 0f : SyncMeasured || SyncOffsetMs != 0 ? SyncOffsetMs / 1000f : DefaultCameraSync;

        public static readonly int[] FrameCaps = { 30, 60, 0 };

        // Presets only touch graphics; sound, camera and display options keep their values.
        public void ApplyPreset(QualityPreset preset)
        {
            Preset = preset;
            if (preset == QualityPreset.High) { RenderScale = 1f; Shadows = ShadowSetting.High; AmbientOcclusion = true; FrameCap = 60; DetailDistance = 1f; }
            else if (preset == QualityPreset.Balanced) { RenderScale = .85f; Shadows = ShadowSetting.Low; AmbientOcclusion = false; FrameCap = 60; DetailDistance = .8f; }
            else if (preset == QualityPreset.Low) { RenderScale = .7f; Shadows = ShadowSetting.Off; AmbientOcclusion = false; FrameCap = 30; DetailDistance = .6f; }
        }
        public void Clamp()
        {
            RenderScale = Math.Max(.5f, Math.Min(1f, RenderScale));
            if (Judging < 0 || Judging > 1) Judging = 0;
            DetailDistance = Math.Max(.5f, Math.Min(1f, DetailDistance));
            MusicVolume = Math.Max(0, Math.Min(1, MusicVolume)); EffectsVolume = Math.Max(0, Math.Min(1, EffectsVolume));
            LaneSensitivity = Math.Max(.6f, Math.Min(1.4f, LaneSensitivity));
            if (Array.IndexOf(FrameCaps, FrameCap) < 0) FrameCap = 60;
            CameraDevice = CameraDevice ?? "";
            SyncOffsetMs = Math.Max(-400, Math.Min(400, SyncOffsetMs));
        }
        public UserSettings Clone() => (UserSettings)MemberwiseClone();
    }
}

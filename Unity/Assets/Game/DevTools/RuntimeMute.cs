#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;

namespace Mongscape.DevTools
{
    // Automated runs make no sound (owner 2026-11-30: test runs played item and rescue sounds on the PC's speakers):
    // --mongscape-mute, the test flag and every capture or review flag set the listener volume to 0. Gameplay recordings
    // (--mongscape-recording) keep their sound; the release build has none of this.
    public static class RuntimeMute
    {
        public static readonly string[] Flags =
        {
            "--mongscape-mute", "--mongscape-tests", "--mongscape-smoke", "--mongscape-uicapture", "--mongscape-capture",
            "--mongscape-mapcapture", "--mongscape-detailcapture", "--mongscape-review", "--mongscape-exercise-review",
            "--mongscape-tutorial-review", "--mongscape-zoo-review", "--mongscape-zoo-shots", "--mongscape-route-shots",
            "--mongscape-fix3-shots", "--mongscape-cue-shots", "--mongscape-zoo-cage-shots", "--mongscape-polish-shots",
            "--mongscape-calibration-paths", "--mongscape-calibration-timing",
        };
        public static bool Wanted(string[] args)
        {
            foreach (var flag in Flags) if (Array.IndexOf(args, flag) >= 0) return true;
            return false;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply() { if (Wanted(Environment.GetCommandLineArgs())) AudioListener.volume = 0f; }
    }
}
#endif

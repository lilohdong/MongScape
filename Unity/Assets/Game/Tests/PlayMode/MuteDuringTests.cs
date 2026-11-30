using NUnit.Framework;
using UnityEngine;

namespace Mongscape.Tests
{
    // Automated play-mode tests make no sound on the PC they run on (owner 2026-11-30).
    [SetUpFixture]
    public sealed class MuteDuringTests
    {
        private float volume = 1f;
        [OneTimeSetUp] public void Mute() { volume = AudioListener.volume; AudioListener.volume = 0f; }
        [OneTimeTearDown] public void Restore() { AudioListener.volume = volume; }
    }
}

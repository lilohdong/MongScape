using NUnit.Framework;
using UnityEngine;

// Every PlayMode test runs muted (owner 2026-11-30: a batch test run played item and rescue sounds on the PC's speakers),
// however the run was started. No namespace: NUnit applies it to the whole test assembly.
[SetUpFixture]
public sealed class MutedTestRun
{
    private float before = 1f;
    [OneTimeSetUp] public void Mute() { before = AudioListener.volume; AudioListener.volume = 0f; }
    [OneTimeTearDown] public void Restore() { AudioListener.volume = before; }
}

namespace Mongscape.Tests
{
    public sealed class MutedTestRunTests
    {
        [Test] public void TestsRunWithTheListenerMuted() => Assert.AreEqual(0f, AudioListener.volume);
    }
}

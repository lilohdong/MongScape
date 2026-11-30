using Mongscape.Domain;
using Mongscape.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Mongscape.Tests
{
    // The bottom action cue (owner 2026-12-01): only when an action is needed, one at a time, green and gone when done,
    // gone 0.3 s after a miss, never again for a target already answered.
    public sealed class ActionCueTests
    {
        private static readonly object A = new object(), B = new object();

        [Test] public void ACueShowsForTheNearestTargetAndGoesGreenWhenDone()
        {
            var track = new ActionCueTrack();
            track.Tick(0f, CueStatus.Pending, false, default, CueAction.Jump);
            Assert.IsFalse(track.Visible, "nothing due, nothing shown");
            track.Tick(.1f, CueStatus.Pending, true, new CueKey(A, 1), CueAction.Jump);
            Assert.AreEqual(CuePhase.Showing, track.Phase); Assert.AreEqual(CueAction.Jump, track.Action);
            track.Tick(.5f, CueStatus.Done, true, new CueKey(A, 1), CueAction.Jump);
            Assert.AreEqual(CuePhase.Done, track.Phase, "done turns green at once");
            Assert.Greater(track.Alpha(.55f), .9f, "green is seen for a moment");
            track.Tick(.5f + ActionCueTrack.DoneSeconds, CueStatus.Pending, true, new CueKey(A, 1), CueAction.Jump);
            Assert.IsFalse(track.Visible, "the answered obstacle, still ahead, does not show again");
        }

        [Test] public void AMissGoesAfterThreeTenthsAndTheNextOneFollows()
        {
            var track = new ActionCueTrack();
            track.Tick(0f, CueStatus.Pending, true, new CueKey(A, 0), CueAction.Crouch);
            track.Tick(1f, CueStatus.Missed, true, new CueKey(B, 0), CueAction.Side);
            Assert.AreEqual(CuePhase.Missed, track.Phase);
            track.Tick(1.2f, CueStatus.Pending, true, new CueKey(B, 0), CueAction.Side);
            Assert.AreEqual(CuePhase.Missed, track.Phase, "one cue at a time: the miss stays its 0.3 s");
            Assert.AreEqual(CueAction.Crouch, track.Action);
            track.Tick(1.01f + ActionCueTrack.MissSeconds, CueStatus.Pending, true, new CueKey(B, 0), CueAction.Side);
            Assert.AreEqual(CuePhase.Showing, track.Phase); Assert.AreEqual(CueAction.Side, track.Action);
        }

        [Test] public void ANearerTargetTakesOverAPendingCue()
        {
            var track = new ActionCueTrack();
            track.Tick(0f, CueStatus.Pending, true, new CueKey(A, 0), CueAction.Side);
            track.Tick(.2f, CueStatus.Pending, true, new CueKey(B, 0), CueAction.Jump);
            Assert.AreEqual(CueAction.Jump, track.Action);
            track.Clear(); Assert.IsFalse(track.Visible);
        }

        [Test] public void EveryCueHasShortWordsForEveryStyleAndKeysOnTheKeyboard()
        {
            foreach (CueAction action in System.Enum.GetValues(typeof(CueAction)))
                foreach (var style in new[] { PlayStyle.FullBody, PlayStyle.UpperBody, PlayStyle.Keyboard })
                {
                    string word = ActionCueText.Word(action, style);
                    Assert.IsNotEmpty(word, action + " " + style);
                    Assert.LessOrEqual(word.Length, 8, "short: " + word);
                    Assert.IsFalse(word.Contains("·"), "no middle dot");
                    Assert.AreEqual(style == PlayStyle.Keyboard, ActionCueText.Key(action, style) != null, action + " key cap only for the keyboard");
                    // The widest cue still fits its area (icon or key cap, the word, the padding).
                    float width = 24 + ActionCueView.IconWidth(action, style) + 18 + TextFit.Width(word, ActionCueView.WordSize) + 34;
                    Assert.Less(width, ActionCueView.MaxWidth, word + " fits");
                }
            Assert.AreEqual("점프!", ActionCueText.Word(CueAction.Jump, PlayStyle.FullBody));
            Assert.AreEqual("팔 벌려!", ActionCueText.Word(CueAction.Jump, PlayStyle.UpperBody));
            Assert.AreEqual("Space 점프!", ActionCueText.Line(CueAction.Jump, PlayStyle.Keyboard));
            Assert.AreEqual("팔 당겨!", ActionCueText.Word(CueAction.Knees, PlayStyle.UpperBody));
            Assert.AreEqual("무릎 높이!", ActionCueText.Word(CueAction.Knees, PlayStyle.FullBody));
        }

        // The cue sits between the left corner things (webcam corner, zoo mirror) and the pose window, under the chase bar
        // and the stair gauge, at reading size and not as tall as a button row.
        [Test] public void TheCueAreaKeepsClearOfTheOtherRunHudParts()
        {
            var cue = ActionCueView.Area;
            Assert.AreEqual(CameraLayoutCheck.KeepOut, ActionCueView.Neighbours[0].Rect, "the webcam corner is the real keep-out");
            foreach (var other in ActionCueView.Neighbours) Assert.IsFalse(cue.Overlaps(other.Rect), "the cue clears the " + other.What);
            Assert.GreaterOrEqual(ActionCueView.WordSize, 44); Assert.LessOrEqual(ActionCueView.WordSize, 56);
        }
    }
}

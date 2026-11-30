using System;
using Mongscape.Application;
using Mongscape.Domain;
using Mongscape.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Mongscape.Tests
{
    // Exercise follow-up (owner decisions 2026-11-25): weekly minutes on the account server and one ranking; the cadence
    // option itself is gone since 2026-11-30.
    public sealed class ExerciseFollowupTests
    {
        // Owner 2026-11-30: no 달리기 속도 조절 option; stepping always counts and the pace always follows it.
        [Test] public void SteppingAlwaysCountsTheStages()
        {
            var w = new WorkoutEstimate();
            w.TickIntensity(60, true, true, CadenceStage.Run, false, false, 0);
            Assert.AreEqual(60, w.StageSeconds(CadenceStage.Run)); Assert.AreEqual(60, w.ModerateSeconds);
            Assert.IsNull(typeof(WorkoutEstimate).GetProperty("CadenceCounts"));
            Assert.AreEqual(3, WorkoutReport.Intensity(w).Count); Assert.AreEqual("강도별 시간", WorkoutReport.IntensityTitle);
        }

        // A PC whose saved settings still say the option was off loads them and runs by the cadence like everyone else.
        [Test] public void AnOldSavedCadenceOffIsIgnored()
        {
            Assert.IsNull(typeof(UserSettings).GetField("CadenceSpeed"));
            var settings = JsonUtility.FromJson<UserSettings>("{\"CadenceSpeed\":false,\"InGameCamera\":false}");
            Assert.IsNotNull(settings); Assert.IsFalse(settings.InGameCamera, "the other saved values still load");
            Assert.IsNull(typeof(IHudData).GetProperty("CadenceSpeed")); Assert.IsNull(typeof(IHudData).GetMethod("SetCadenceSpeed"));
            var pace = new CadencePace();
            for (int i = 0; i < 100; i++) pace.Tick(.05f, true, 170f, new MotionTuning(), CadencePace.Target(new MotionTuning()));
            Assert.Greater(pace.Scale, CadencePace.Run, "sprinting in place speeds the runner up");
        }

        [Test] public void RunUploadCarriesModerateSecondsAndNoCadenceFlag()
        {
            var session = new RunSession(new RunConfig());
            session.Workout.TickIntensity(120, true, true, CadenceStage.Run, false, false, 0);
            session.Workout.TickIntensity(30, true, true, CadenceStage.Walk, false, false, 0);
            var run = AccountRun.Create(session, PlayStyle.FullBody, 0);
            Assert.AreEqual(150, run.moderate_seconds, 1e-9, "Goal seconds: jogging 4.8 and walking 4.0 are both moderate");
            string json = JsonUtility.ToJson(run);
            StringAssert.Contains("\"moderate_seconds\":150", json);
            StringAssert.DoesNotContain("cadence", json, "Runs with and without the option share one ranking");
        }

        [Test] public void StatsWithoutTheFieldKeepTheLocalWeek()
        {
            var old = JsonUtility.FromJson<StatsReply>("{\"ok\":true,\"week_kcal\":3}");
            Assert.AreEqual(-1, old.week_moderate_seconds, "An older server sends no weekly minutes");
            var current = JsonUtility.FromJson<StatsReply>("{\"ok\":true,\"week_moderate_seconds\":1800}");
            Assert.AreEqual(1800, current.week_moderate_seconds);
        }

        [Test] public void MemberWeekFollowsTheServerAndGuestsStayLocal()
        {
            var log = new ExerciseLog(); var now = new DateTime(2026, 11, 25, 3, 0, 0, DateTimeKind.Utc);
            log.Add("m", now, 900, 600, null); log.Add("", now, 900, 300, null);
            Assert.AreEqual(10, log.WeekModerateMinutes("m", now), 1e-9, "Before /stats answers: this PC's log");
            log.SyncWeek("m", now, -1); Assert.IsFalse(log.HasServerWeek("m", now), "An older server's -1 is ignored");
            log.SyncWeek("m", now, 3600); // 60 minutes over every PC of the member
            Assert.AreEqual(60, log.WeekModerateMinutes("m", now), 1e-9);
            log.Add("m", now, 300, 120, null);
            Assert.AreEqual(62, log.WeekModerateMinutes("m", now), 1e-9, "A run saved since adds to the server figure until the next /stats");
            log.SyncWeek("m", now, 3720); Assert.AreEqual(62, log.WeekModerateMinutes("m", now), 1e-9);
            log.SyncWeek("", now, 99999); Assert.AreEqual(5, log.WeekModerateMinutes("", now), 1e-9, "Guests stay on this PC");
            var nextWeek = now.AddDays(6);
            Assert.IsFalse(log.HasServerWeek("m", nextWeek)); Assert.AreEqual(0, log.WeekModerateMinutes("m", nextWeek), 1e-9, "Last week's server figure is not this week's");
        }

        [Test] public void RankingRowsCarryNoCadenceTag()
        {
            Assert.IsNull(typeof(RankingRow).GetField("CadenceSpeed")); Assert.IsNull(typeof(RankingRow).GetProperty("CadenceTag"));
            Assert.IsNull(typeof(RankingEntry).GetField("CadenceSpeed")); Assert.IsNull(typeof(AccountRun).GetField("cadence_speed"));
        }

        static float Apex(RunSession run, bool big)
        {
            run.Runner.Command(MotionCommand.Jump); run.Tick(.05f);
            if (big) run.Big(RunSession.BigMove.Jump);
            float apex = 0; for (int i = 0; i < 80; i++) { run.Tick(.02f); apex = Math.Max(apex, run.Runner.Y); }
            return apex;
        }
        static RunSession Running()
        {
            var run = new RunSession(new RunConfig()); run.Flow.Transition(GameFlowState.TitleIdle); run.Flow.Transition(GameFlowState.LoadingIntro); run.Flow.Transition(GameFlowState.Running);
            return run;
        }
    }
}

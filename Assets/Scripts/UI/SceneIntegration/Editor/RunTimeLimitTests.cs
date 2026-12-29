using System.Reflection;
using CurtainCall.Campaign;
using CurtainCall.Dev;
using CurtainCall.Settings;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CurtainCall.UI.SceneIntegration.EditorTools.Tests
{
    /// <summary>일정과 독립인 제한시간, 정비 추격과 수면·부활 전환을 검증한다.</summary>
    [Category("BreakFlow")]
    [Category("BreakFollowup")]
    public sealed class RunTimeLimitTests
    {
        [Test, Category("WaitingRoomCommonRecovery")]
        public void NightPreparationExcludesDeadButDawnStillWaitsForEveryConnectedScreen()
        {
            var oldGate = RunState.NightEndGate;
            try
            {
                RunState.NightEndGate = () => true;
                var run = Start(1, RunStartPhase.Night, true);
                var connected = new ulong[] { 1, 2 };
                run.SetReady(1, true);
                Assert.IsTrue(run.RefreshNight(connected, new ulong[] { 1 }));
                Assert.AreEqual(CampaignPhase.Dawn, run.Snapshot.Phase);
                run.SetReady(1, true);
                run.RefreshNight(connected, new ulong[] { 1 });
                Assert.AreEqual(CampaignPhase.Dawn, run.Snapshot.Phase);
                Assert.AreEqual(2, run.Snapshot.RequiredCount);
                run.SetReady(2, true);
                run.RefreshNight(connected, new ulong[] { 1 });
                Assert.AreEqual(CampaignPhase.RestTime, run.Snapshot.Phase);
            }
            finally { RunState.NightEndGate = oldGate; }
        }

        [Test, Category("WaitingRoomCommonRecovery")]
        public void AllDeadNightCompletesButLivingPartyWaitsForRehearsalGate()
        {
            var oldGate = RunState.NightEndGate;
            try
            {
                RunState.NightEndGate = () => false;
                var run = Start(1, RunStartPhase.Night, true);
                run.SetReady(1, true);
                run.RefreshNight(new ulong[] { 1, 2 }, new ulong[] { 1 });
                Assert.AreEqual(CampaignPhase.Night, run.Snapshot.Phase, "생존자가 있으면 리허설 종료를 기다린다.");
                run.RefreshNight(System.Array.Empty<ulong>(), System.Array.Empty<ulong>());
                Assert.AreEqual(CampaignPhase.Night, run.Snapshot.Phase, "빈 세션은 자동 진행하지 않는다.");
                run.RefreshNight(new ulong[] { 1, 2 }, System.Array.Empty<ulong>());
                Assert.AreEqual(CampaignPhase.Dawn, run.Snapshot.Phase, "전원 사망은 기존 시간 만료와 같은 밤 종료");
                Assert.AreEqual(1, run.Snapshot.Generation);
            }
            finally { RunState.NightEndGate = oldGate; }
        }
        BaseGameSettings.RunSettings rules;
        string original;

        [SetUp]
        public void SaveRules()
        {
            rules = GameSettings.Base.Run;
            _ = rules.MorningRest;
            original = JsonUtility.ToJson(rules);
        }

        [TearDown]
        public void RestoreRules() => JsonUtility.FromJsonOverwrite(original, rules);

        static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        static void Configure(BaseGameSettings.RunSettings.RestTimeLimitSettings limit, bool unlimited, float seconds)
        {
            Set(limit, "unlimited", unlimited);
            Set(limit, "seconds", seconds);
        }

        static RunState Start(int day, RunStartPhase phase, bool presentation = false)
        {
            var run = new RunState(false, presentation);
            Assert.IsTrue(run.DebugStartAt(new RunStartPoint(day, phase, phase == RunStartPhase.Between ? 1 : 0, "Tightrope")));
            if (run.IsGuideRestWaiting) { run.SetTutorialDone(0); run.RefreshGuideRest(new ulong[] { 0 }); }
            return run;
        }

        [TestCase(2, 3)]
        [TestCase(3, 4)]
        public void SurvivalQuota_UsesConfiguredCompletedDays(int interval, int checkDay)
        {
            Set(rules, "dayCount", 6);
            Set(rules, "performanceSurvivalIntervalDays", interval);
            var run = Start(1, RunStartPhase.Night);
            run.UpdatePerformanceSurvival(0, 2);
            AdvanceQuotaDay(run, checkDay - 1, 0, 2);
            Assert.AreNotEqual(CampaignPhase.Ending, run.Snapshot.Phase);
            AdvanceQuotaDay(run, checkDay, run.Snapshot.SurvivalGoal - 1, 2);
            Assert.That(run.Snapshot.LastEnd, Is.EqualTo(RunEndReason.PerformanceQuotaMissed));
        }

        [TestCase(2, 90, 130, 32)]
        [TestCase(3, 130, 190, 47)]
        [TestCase(4, 170, 250, 62)]
        public void SurvivalQuota_LocksCurrentRosterAndCapsCarryForOneWindow(int players, long first, long second, long cap)
        {
            Set(rules, "dayCount", 8);
            Set(rules, "performancesPerDay", 2);
            Set(rules, "performanceSurvivalIntervalDays", 2);
            Set(rules, "performanceMinimumAllowance", 10);
            Set(rules, "survivalFirstGoalBonus", 10);
            Set(rules, "survivalIncreasePerMemberPerShow", 5);
            Set(rules, "survivalCarryPercent", 25);
            var run = Start(1, RunStartPhase.Night);
            run.UpdatePerformanceSurvival(0, players);
            Assert.AreEqual(first, run.Snapshot.SurvivalGoal);
            AdvanceQuotaDay(run, 2, first, players == 4 ? 2 : 4);
            Assert.AreEqual(players, run.Snapshot.SurvivalTeamSize);
            Assert.AreEqual(first, run.Snapshot.SurvivalGoal);

            AdvanceQuotaDay(run, 3, 600, players);
            Assert.AreEqual(second, run.Snapshot.SurvivalGoal);
            Assert.AreEqual(600, run.Snapshot.SurvivalPointsAtStart);
            Assert.AreEqual(cap, run.Snapshot.SurvivalCredit);
            AdvanceQuotaDay(run, 5, 600 + second - cap, players);
            Assert.AreNotEqual(CampaignPhase.Ending, run.Snapshot.Phase);
            Assert.Zero(run.Snapshot.SurvivalCredit, "이전 보너스를 초과 점수로 다시 넘기지 않는다.");
            AdvanceQuotaDay(run, 7, run.Snapshot.SurvivalPointsAtStart, players);
            Assert.AreEqual(RunEndReason.PerformanceQuotaMissed, run.Snapshot.LastEnd);
        }

        [Test]
        public void SurvivalQuota_SmallSurplusAndEditedValues()
        {
            Set(rules, "dayCount", 6);
            Set(rules, "performancesPerDay", 2);
            Set(rules, "performanceSurvivalIntervalDays", 2);
            Set(rules, "performanceMinimumAllowance", 10);
            Set(rules, "survivalFirstGoalBonus", 20);
            Set(rules, "survivalIncreasePerMemberPerShow", 10);
            Set(rules, "survivalCarryPercent", 50);
            var run = Start(1, RunStartPhase.Night);
            run.UpdatePerformanceSurvival(0, 2);
            Assert.AreEqual(100, run.Snapshot.SurvivalGoal);
            AdvanceQuotaDay(run, 3, 121, 3);
            Assert.AreEqual(260, run.Snapshot.SurvivalGoal);
            Assert.AreEqual(21, run.Snapshot.SurvivalCredit);
        }

        static void AdvanceQuotaDay(RunState run, int day, long total, int players)
        {
            var state = run.Snapshot;
            state.Day = day;
            state.Phase = CampaignPhase.RestTime;
            state.Rest = RestKind.Morning;
            Set(run, "s", state);
            run.UpdatePerformanceSurvival(total, players);
        }

        [TestCase(2, 90, 130, 170, 210)]
        [TestCase(3, 130, 190, 250, 310)]
        [TestCase(4, 170, 250, 330, 410)]
        public void SurvivalQuota_PassesFourWindowsAtIncreasingTargets(
            int players, long first, long second, long third, long fourth)
        {
            ConfigureQuotaSchedule(8);
            var run = Start(1, RunStartPhase.Night);
            run.UpdatePerformanceSurvival(0, players);
            long total = 0;
            int deadline = 2;
            foreach (long goal in new[] { first, second, third, fourth })
            {
                Assert.AreEqual(deadline, run.Snapshot.SurvivalDeadlineDay);
                Assert.AreEqual(goal, run.Snapshot.SurvivalGoal);
                Assert.Zero(run.Snapshot.SurvivalCredit);
                total += goal;
                AdvanceQuotaDay(run, deadline + 1, total, players);
                Assert.AreNotEqual(CampaignPhase.Ending, run.Snapshot.Phase);
                Assert.AreEqual(total, run.Snapshot.SurvivalPointsAtStart);
                deadline += 2;
            }
            Assert.AreEqual(10, run.Snapshot.SurvivalDeadlineDay);
            Assert.AreEqual(players * 4 * 30 + 10, run.Snapshot.SurvivalGoal);
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void SurvivalQuota_DefaultLengthNeedsTenExtraAndExtendsBeyondConfiguredDayCount(int players)
        {
            ConfigureQuotaSchedule(3);
            long basePay = players * 4 * 10;
            var run = Start(1, RunStartPhase.Night);
            run.UpdatePerformanceSurvival(0, players);
            AdvanceQuotaDay(run, 3, basePay, players);
            Assert.AreEqual(RunEndReason.PerformanceQuotaMissed, run.Snapshot.LastEnd);

            run = Start(1, RunStartPhase.Night);
            run.UpdatePerformanceSurvival(0, players);
            AdvanceQuotaDay(run, 3, basePay + 10, players);
            Assert.AreNotEqual(CampaignPhase.Ending, run.Snapshot.Phase);
            Assert.AreEqual(4, run.Snapshot.SurvivalDeadlineDay);
            Assert.AreEqual(players * 4 * 15 + 10, run.Snapshot.SurvivalGoal);
            Assert.Zero(run.Snapshot.SurvivalCredit);
        }

        void ConfigureQuotaSchedule(int days)
        {
            Set(rules, "dayCount", days);
            Set(rules, "performancesPerDay", 2);
            Set(rules, "performanceSurvivalIntervalDays", 2);
            Set(rules, "performanceMinimumAllowance", 10);
            Set(rules, "survivalFirstGoalBonus", 10);
            Set(rules, "survivalIncreasePerMemberPerShow", 5);
            Set(rules, "survivalCarryPercent", 25);
        }

        [Test]
        public void LegacyDurationsMigrateWithoutLosingTuning()
        {
            var migrated = JsonUtility.FromJson<BaseGameSettings.RunSettings>("{\"restDuration\":123,\"guideRestDuration\":456}");
            Assert.AreEqual(123f, migrated.MorningRest.Seconds);
            Assert.AreEqual(123f, migrated.NoonRest.Seconds);
            Assert.AreEqual(456f, migrated.GuideRest.Seconds);
            Assert.IsFalse(migrated.NightMaintenance.Unlimited);
            Assert.AreEqual(300, migrated.NightMaintenance.Seconds);
            Assert.IsFalse(migrated.MorningRest.Unlimited);
            Assert.AreEqual(123f, migrated.RestDuration);
            Assert.AreEqual(456f, migrated.GuideRestDuration);
            var restored = JsonUtility.FromJson<BaseGameSettings.RunSettings>(JsonUtility.ToJson(migrated));
            Assert.AreEqual(456f, restored.GuideRest.Seconds);
            Assert.IsFalse(restored.NightMaintenance.Unlimited);
        }

        [TestCase(2, RunStartPhase.Morning, RestKind.Morning, 111f)]
        [TestCase(2, RunStartPhase.Between, RestKind.Between, 222f)]
        [TestCase(1, RunStartPhase.Between, RestKind.Guide, 333f)]
        public void EachRestUsesItsOwnLimitOnlyOnEntry(int day, RunStartPhase phase, RestKind kind, float expected)
        {
            Configure(rules.MorningRest, false, 111f);
            Configure(rules.NoonRest, false, 222f);
            Configure(rules.GuideRest, false, 333f);
            var run = Start(day, phase);
            Assert.AreEqual(kind, run.Snapshot.Rest);
            Assert.AreEqual(expected, run.Snapshot.TimeRemaining);
            Assert.AreEqual(RestTimerState.Running, run.Snapshot.Timer);
            Configure(rules.TimeLimit(kind), true, 999f);
            Assert.IsTrue(run.Tick(1f));
            Assert.AreEqual(expected - 1f, run.Snapshot.TimeRemaining);
            Assert.AreEqual(RestTimerState.Running, run.Snapshot.Timer);
        }

        [TestCase(2, RunStartPhase.Morning, RestKind.Morning)]
        [TestCase(2, RunStartPhase.Between, RestKind.Between)]
        [TestCase(1, RunStartPhase.Between, RestKind.Guide)]
        public void UnlimitedRestNeverExpiresOrAlarmsButCanGather(int day, RunStartPhase phase, RestKind kind)
        {
            Configure(rules.TimeLimit(kind), true, 1f);
            var run = Start(day, phase);
            int expired = 0;
            Assert.AreEqual(RestTimerState.Unlimited, run.Snapshot.Timer);
            Assert.IsFalse(run.Tick(float.MaxValue, _ => expired++));
            Assert.AreEqual(0f, run.Snapshot.TimeRemaining);
            Assert.IsFalse(run.Snapshot.AlarmRaised);
            Assert.AreEqual(0, expired);
            Assert.IsTrue(run.NotifyAllAtStageEntrance());
            Assert.AreEqual(CampaignPhase.Performance, run.Snapshot.Phase);
        }

        [Test]
        public void FourthMorningUnlimitedStillAllowsStageGatheringAndEscape()
        {
            Configure(rules.MorningRest, true, 1f);
            var run = Start(rules.DayCount + 1, RunStartPhase.Morning);
            Assert.IsFalse(run.Snapshot.IsFinalMorning);
            Assert.IsFalse(run.Tick(float.MaxValue));
            Assert.IsTrue(run.NotifyAllAtStageEntrance());
            Assert.AreEqual(CampaignPhase.Performance, run.Snapshot.Phase);
            run = Start(rules.DayCount + 1, RunStartPhase.Morning);
            Assert.AreEqual(RestTimerState.Unlimited, run.Snapshot.Timer);
            Assert.IsTrue(run.StartEscape());
        }

        [Test]
        public void FourthMorningSupportsConfiguredSafetyAndContinuesToPerformance()
        {
            Configure(rules.MorningRest, false, 300f);
            var run = Start(rules.DayCount + 1, RunStartPhase.Morning);
            Assert.IsFalse(run.Snapshot.IsFinalMorning);
            int generation = run.Snapshot.Generation;
            run.SetRestTimerPaused(true);
            Assert.AreEqual(RestTimerState.Stopped, run.Snapshot.Timer);
            Assert.IsFalse(run.Tick(301f));
            Assert.IsTrue(run.SetRestTimerPaused(false));
            Assert.IsTrue(run.Tick(301f));
            Assert.AreEqual(CampaignPhase.Performance, run.Snapshot.Phase);
            Assert.AreEqual(generation, run.Snapshot.Generation);
            Assert.AreEqual(RunEndReason.None, run.Snapshot.LastEnd);
        }

        [Test]
        public void FiniteRestStillRaisesAlarmAndExpiresBeforePerformance()
        {
            Configure(rules.GuideRest, false, 100f);
            Set(rules, "recallAlarmLeadTime", 10f);
            var run = Start(1, RunStartPhase.Between);
            Assert.IsFalse(run.Snapshot.AlarmRaised);
            Assert.IsTrue(run.Tick(90f));
            Assert.IsTrue(run.Snapshot.AlarmRaised);
            CampaignSnapshot expired = default;
            Assert.IsTrue(run.Tick(10f, snapshot => expired = snapshot));
            Assert.AreEqual(CampaignPhase.RestTime, expired.Phase);
            Assert.AreEqual(0f, expired.TimeRemaining);
            Assert.AreEqual(CampaignPhase.Performance, run.Snapshot.Phase);
        }

        [Test]
        public void UnlimitedRestCanEscapeAndDebugRequiresFiniteValue()
        {
            Configure(rules.GuideRest, true, 1f);
            var run = Start(1, RunStartPhase.Between);
            Assert.IsFalse(run.DebugSetRemaining(float.PositiveInfinity));
            Assert.IsFalse(run.DebugSetRemaining(float.NaN));
            Assert.AreEqual(RestTimerState.Unlimited, run.Snapshot.Timer);
            Assert.IsTrue(run.StartEscape());
            Assert.AreEqual(RestTimerState.Stopped, run.Snapshot.Timer);
            Assert.IsTrue(run.EndEscape(true));
            Assert.AreEqual(CampaignPhase.Ending, run.Snapshot.Phase);

            run = Start(1, RunStartPhase.Between);
            Assert.IsTrue(run.DebugSetRemaining(10f));
            Assert.AreEqual(RestTimerState.Running, run.Snapshot.Timer);
            Assert.AreEqual(10f, run.Snapshot.TimeRemaining);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NightTimeoutStartsPursuitAndPartialSleepWaitsForEveryone(bool presentation)
        {
            Configure(rules.NightMaintenance, false, 25f);
            var run = new RunState(false, presentation, true);
            run.DebugStartAt(new RunStartPoint(1, RunStartPhase.Night, 0, "Tightrope"));
            Assert.AreEqual(RestTimerState.Running, run.Snapshot.Timer);
            Assert.AreEqual(25f, run.Snapshot.TimeRemaining);
            Assert.IsTrue(run.Snapshot.AlarmRaised, "정비도 1분 이하 유한 타이머에서 경보를 표시한다");
            run.RefreshNight(new ulong[] { 1, 2 });
            run.SetReady(1, true);
            int expired = 0;
            Assert.IsTrue(run.Tick(25f, _ => expired++));
            Assert.AreEqual(1, expired);
            Assert.AreEqual(CampaignPhase.Night, run.Snapshot.Phase);
            Assert.AreEqual(RestTimerState.Pursuit, run.Snapshot.Timer);
            Assert.IsFalse(run.Tick(10, _ => expired++), "Expiry is emitted only once");
            Assert.IsTrue(run.IsReady(1));
            run.RefreshNight(new ulong[] { 1, 2 });
            Assert.AreEqual(CampaignPhase.Night, run.Snapshot.Phase, "Partial sleep only updates the ready count");
            Assert.IsFalse(run.RefreshNight(new ulong[] { 1, 2 }));
            run.SetReady(2, true);
            Assert.IsTrue(run.RefreshNight(new ulong[] { 1, 2 }));
            if (presentation)
            {
                Assert.AreEqual(CampaignPhase.Dawn, run.Snapshot.Phase);
                Assert.AreEqual(RestTimerState.None, run.Snapshot.Timer);
                Assert.AreEqual(0f, run.Snapshot.TimeRemaining);
                Assert.AreEqual(0, run.Snapshot.ReadyCount, "밤 준비를 수면 ACK로 재사용하지 않는다");
                Assert.IsFalse(run.RefreshNight(new ulong[] { 1, 2 }));
                run.SetReady(1, true);
                Assert.IsTrue(run.RefreshNight(new ulong[] { 1, 2 }));
                Assert.AreEqual(CampaignPhase.Dawn, run.Snapshot.Phase);
                run.SetReady(2, true);
                Assert.IsTrue(run.RefreshNight(new ulong[] { 1, 2 }));
            }
            Assert.AreEqual(2, run.Snapshot.Day);
            Assert.AreEqual(RestKind.Morning, run.Snapshot.Rest);
            Assert.AreEqual(CampaignPhase.RestTime, run.Snapshot.Phase);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NightCanFinishEarlyWithOrWithoutLimit(bool unlimited)
        {
            Configure(rules.NightMaintenance, unlimited, 25f);
            var run = Start(1, RunStartPhase.Night, true);
            if (unlimited)
            {
                Assert.AreEqual(RestTimerState.Unlimited, run.Snapshot.Timer);
                Assert.IsFalse(run.Tick(float.MaxValue));
                Assert.IsFalse(run.Snapshot.AlarmRaised);
                Assert.AreEqual(0f, run.Snapshot.TimeRemaining);
            }
            run.SetReady(1, true);
            Assert.IsTrue(run.RefreshNight(new ulong[] { 1 }));
            Assert.AreEqual(CampaignPhase.Dawn, run.Snapshot.Phase);
            Assert.AreEqual(RestTimerState.None, run.Snapshot.Timer);
            Assert.AreEqual(0f, run.Snapshot.TimeRemaining);
        }

        [Test]
        public void UnlimitedWireValueAppendsWithoutChangingSnapshotLayout()
        {
            Assert.AreEqual(0, (byte)RestTimerState.None);
            Assert.AreEqual(1, (byte)RestTimerState.WaitingForExit);
            Assert.AreEqual(2, (byte)RestTimerState.Running);
            Assert.AreEqual(3, (byte)RestTimerState.Stopped);
            Assert.AreEqual(4, (byte)RestTimerState.Unlimited);
            var snapshot = new CampaignSnapshot
            {
                Generation = 7, Day = 2, Phase = CampaignPhase.Night, Timer = RestTimerState.Unlimited,
                TimeRemaining = 0f, ReadyCount = 1, RequiredCount = 2, TrickId = "", Difficulty = 3,
                SurvivalDeadlineDay = 4, SurvivalTeamSize = 3, SurvivalGoal = 190,
                SurvivalPointsAtStart = 600, SurvivalCredit = 47,
            };
            using var writer = new FastBufferWriter(1024, Allocator.Temp);
            typeof(CampaignSnapshot).GetMethod("Write", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(snapshot, new object[] { writer });
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            var restored = (CampaignSnapshot)typeof(CampaignSnapshot).GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { reader });
            Assert.IsTrue(snapshot.SameStep(restored));
            Assert.AreEqual(0f, restored.TimeRemaining);
            Assert.AreEqual(writer.Length, reader.Position, "기존 필드 뒤에 붙인 생존 점검 정보까지 모두 읽는다");
        }

        [Test]
        public void MaintenanceSupportsSafetyPauseEscapeAndNextScheduledPerformance()
        {
            var run = new RunState(false, false, true);
            run.DebugStartAt(new RunStartPoint(1, RunStartPhase.Night, 0, "Tightrope"));
            run.SetSetlist(2, new[] { "Tightrope", "Tightrope" });
            Assert.IsTrue(run.SetRestTimerPaused(true));
            Assert.IsFalse(run.Tick(500));
            Assert.IsTrue(run.SetRestTimerPaused(false));
            run.DebugSetRemaining(.1f); run.Tick(1);
            Assert.AreEqual(RestTimerState.Pursuit, run.Snapshot.Timer);
            Assert.IsFalse(run.SetRestTimerPaused(true), "Safety cannot cancel an active pursuit");
            Assert.IsTrue(run.NotifyAllAtStageEntrance());
            Assert.AreEqual(CampaignPhase.Performance, run.Snapshot.Phase);
            Assert.AreEqual(2, run.Snapshot.Day);
            Assert.AreEqual(0, run.Snapshot.PerformanceIndex);
            run = new RunState(false, false, true);
            run.DebugStartAt(new RunStartPoint(1, RunStartPhase.Night, 0, "Tightrope"));
            Assert.IsTrue(run.StartEscape());
            Assert.AreEqual(CampaignPhase.Escape, run.Snapshot.Phase);
        }

        [Test]
        public void MaintenanceAllCaughtAdvancesAndLivingSleepersCanFinishWithoutDeadPlayers()
        {
            var run = new RunState(false, false, true);
            run.DebugStartAt(new RunStartPoint(1, RunStartPhase.Night, 0, "Tightrope"));
            run.DebugBeginPursuit();
            run.SetReady(1, true);
            run.RefreshNight(new ulong[] { 1, 2 });
            Assert.AreEqual(CampaignPhase.Night, run.Snapshot.Phase);
            Assert.IsTrue(run.RefreshNight(new ulong[] { 1 })); // Dead/disconnected participant removed by CampaignRun.
            Assert.AreEqual(2, run.Snapshot.Day);
            run.DebugStartAt(new RunStartPoint(2, RunStartPhase.Night, 0, "Tightrope"));
            run.DebugBeginPursuit();
            Assert.IsTrue(run.NotifyAllPursuitCaught());
            Assert.AreEqual(3, run.Snapshot.Day);
            Assert.AreEqual(RestKind.Morning, run.Snapshot.Rest);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DebugNightAdvance_UsesRealSurvivalQuotaOnNextMorning(bool passes)
        {
            var run = new RunState(false, true);
            Assert.IsTrue(run.DebugStartAt(new RunStartPoint(2, RunStartPhase.Night, 0, "Tightrope")));
            run.UpdatePerformanceSurvival(0, 1);
            long points = run.Snapshot.SurvivalGoal - (passes ? 0 : 1);
            Assert.IsTrue(run.DebugAdvanceNightToMorning());
            Assert.IsFalse(run.DebugAdvanceNightToMorning());
            Assert.AreEqual(3, run.Snapshot.Day);
            run.UpdatePerformanceSurvival(points, 1);
            Assert.AreEqual(passes ? CampaignPhase.RestTime : CampaignPhase.Ending, run.Snapshot.Phase);
            if (passes) Assert.AreEqual(4, run.Snapshot.SurvivalDeadlineDay);
            else Assert.AreEqual(RunEndReason.PerformanceQuotaMissed, run.Snapshot.LastEnd);
        }

        [Test]
        public void DevScenarioRestAndEscape_AdvanceOnlyFromExpectedPhase()
        {
            var run = new RunState(false, true);
            Assert.IsTrue(run.DebugStartAt(new RunStartPoint(1, RunStartPhase.Performance, 0, "Tightrope")));
            Assert.IsFalse(run.DebugAdvanceRestToPerformance());
            Assert.IsTrue(run.EndPerformance());
            Assert.AreEqual(RestKind.Guide, run.Snapshot.Rest);
            Assert.IsTrue(run.DebugAdvanceRestToPerformance());
            Assert.AreEqual(1, run.Snapshot.PerformanceIndex);
            Assert.IsTrue(run.EndPerformance());
            Assert.IsTrue(run.StartEscape());
            Assert.AreEqual(CampaignPhase.Escape, run.Snapshot.Phase);
            Assert.IsFalse(run.StartEscape());
        }

        [Test]
        public void DevScenarioRejectsImpossibleActionMoment()
        {
            var scenario = ScriptableObject.CreateInstance<DevScenario>();
            try
            {
                Assert.IsTrue(scenario.Validate(out _));
                scenario.steps.Add(new DevScenarioStep { day = 2, moment = DevScenarioMoment.Night,
                    action = DevScenarioAction.SetPerformanceOutcomes });
                Assert.IsFalse(scenario.Validate(out _));
                scenario.steps[0].moment = DevScenarioMoment.SecondPerformance;
                Assert.IsTrue(scenario.Validate(out _));
                Assert.IsTrue(DevScenario.Matches(new CampaignSnapshot
                    { Phase = CampaignPhase.Performance, PerformanceIndex = 1 }, DevScenarioMoment.SecondPerformance));
                Assert.IsFalse(DevScenario.Matches(new CampaignSnapshot
                    { Phase = CampaignPhase.RestTime, Rest = RestKind.Morning }, DevScenarioMoment.Between));
                scenario.startDay = 2;
                scenario.endDay = 2;
                scenario.startMoment = DevScenarioMoment.Night;
                scenario.endMoment = DevScenarioMoment.Morning;
                Assert.IsFalse(scenario.Validate(out _));
            }
            finally { UnityEngine.Object.DestroyImmediate(scenario); }
        }

        [Test]
        public void ExplorationLockCanBeChangedIndependentlyForEachRestKind()
        {
            var s = new CampaignSnapshot { Phase = CampaignPhase.Night };
            Set(rules.NightMaintenance, "explorationLocked", false);
            Set(rules.MorningRest, "explorationLocked", false);
            Set(rules.NoonRest, "explorationLocked", false);
            Assert.IsFalse(rules.IsExplorationLocked(s));
            Set(rules.NightMaintenance, "explorationLocked", true);
            Assert.IsTrue(rules.IsExplorationLocked(s));
            s.Phase = CampaignPhase.RestTime; s.Rest = RestKind.Morning;
            Assert.IsFalse(rules.IsExplorationLocked(s));
            Set(rules.MorningRest, "explorationLocked", true);
            Assert.IsTrue(rules.IsExplorationLocked(s));
            s.Rest = RestKind.Between;
            Assert.IsFalse(rules.IsExplorationLocked(s));
        }

        [TestCase(RunStartPhase.Morning)]
        [TestCase(RunStartPhase.Between)]
        [TestCase(RunStartPhase.Night)]
        public void RuntimeCountdownWaitsForEveryPlayersGuideIncludingNight(RunStartPhase phase)
        {
            var run = new RunState(false, true, true, true);
            run.DebugStartAt(new RunStartPoint(2, phase, phase == RunStartPhase.Between ? 1 : 0, "Tightrope"));
            float seconds = run.Snapshot.TimeRemaining;
            Assert.AreEqual(RestTimerState.WaitingForExit, run.Snapshot.Timer);
            Assert.IsFalse(run.Tick(200));
            Assert.IsTrue(run.SetTutorialDone(1));
            run.RefreshGuideRest(new ulong[] { 1, 2 });
            Assert.AreEqual(RestTimerState.WaitingForExit, run.Snapshot.Timer);
            Assert.AreEqual(seconds, run.Snapshot.TimeRemaining);
            Assert.IsFalse(run.SetRestTimerPaused(false), "Zone updates cannot bypass the guide barrier");
            run.SetTutorialDone(2); run.RefreshGuideRest(new ulong[] { 1, 2 });
            Assert.AreEqual(RestTimerState.Running, run.Snapshot.Timer);
            Assert.IsTrue(run.Tick(1));
            Assert.AreEqual(seconds - 1, run.Snapshot.TimeRemaining);
        }

        [Test]
        public void LeavingPlayerCannotKeepTheGuideBarrierClosed()
        {
            var run = new RunState(false, true, true, true);
            run.DebugStartAt(new RunStartPoint(2, RunStartPhase.Night, 0, "Tightrope"));
            run.SetTutorialDone(1); run.RefreshGuideRest(new ulong[] { 1, 2 });
            Assert.IsTrue(run.RefreshGuideRest(new ulong[] { 1 }));
            Assert.AreEqual(RestTimerState.Running, run.Snapshot.Timer);
        }
    }
}

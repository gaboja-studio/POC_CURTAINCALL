using CurtainCall.Campaign;
using CurtainCall.Settings;
using CurtainCall.SpaceLink;
using NUnit.Framework;

namespace CurtainCall.UI.SceneIntegration.EditorTools.Tests
{
    public sealed class DemoRunEndingTests
    {
        [Test]
        public void ThirdNightReady_ContinuesIntoFourthMorning()
        {
            var run = new RunState(true);
            run.DebugStartAt(new RunStartPoint(3, RunStartPhase.Night, 0, ""));
            int generation = run.Snapshot.Generation;
            run.SetReady(0, true);
            Assert.IsTrue(run.RefreshNight(new ulong[] { 0 }));
            Assert.AreEqual(4, run.Snapshot.Day);
            Assert.AreEqual(CampaignPhase.RestTime, run.Snapshot.Phase);
            Assert.AreEqual(SpaceId.WaitingRoom, SpaceRoute.ForPhase(run.Snapshot.Phase));
            Assert.IsFalse(run.Snapshot.IsFinalMorning);
            Assert.AreEqual(RestTimerState.Running, run.Snapshot.Timer);
            Assert.IsTrue(run.NotifyAllAtStageEntrance());
            Assert.AreEqual(CampaignPhase.Performance, run.Snapshot.Phase);
            Assert.AreEqual(generation, run.Snapshot.Generation);
            Assert.AreEqual(RunEndReason.None, run.Snapshot.LastEnd);
        }

        [Test]
        public void OtherVersion_FourthMorningStillOffersNormalRest()
        {
            var run = new RunState(false);
            run.DebugStartAt(new RunStartPoint(3, RunStartPhase.Night, 0, ""));
            run.SetReady(0, true);
            run.RefreshNight(new ulong[] { 0 });
            Assert.AreEqual(CampaignPhase.RestTime, run.Snapshot.Phase);
            Assert.Greater(run.Snapshot.TimeRemaining, 0);
            Assert.IsFalse(run.SetReady(0, true));
            Assert.IsTrue(run.StartEscape());
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void Dawn_WaitsForEveryCoverBeforeAdvancingDay(int night)
        {
            var run = new RunState(true, true);
            var players = new ulong[] { 0, 1 };
            run.DebugStartAt(new RunStartPoint(night, RunStartPhase.Night, 0, ""));
            run.SetReady(0, true); run.SetReady(1, true); run.RefreshNight(players);
            Assert.AreEqual(CampaignPhase.Dawn, run.Snapshot.Phase);
            Assert.AreEqual(night, run.Snapshot.Day);
            Assert.AreEqual(RestTimerState.None, run.Snapshot.Timer);
            Assert.AreEqual(0, run.Snapshot.ReadyCount);
            run.SetReady(0, true); run.RefreshNight(players);
            Assert.AreEqual(CampaignPhase.Dawn, run.Snapshot.Phase);
            run.SetReady(1, true); run.RefreshNight(players);
            Assert.AreEqual(night + 1, run.Snapshot.Day);
            Assert.AreEqual(CampaignPhase.RestTime, run.Snapshot.Phase);
            if (night != 3) return;
            int generation = run.Snapshot.Generation;
            run.RefreshNight(players);
            Assert.AreEqual(CampaignPhase.RestTime, run.Snapshot.Phase);
            Assert.AreEqual(generation, run.Snapshot.Generation);
        }

        [Test]
        public void FourthMorning_DoesNotRequireEndingAcknowledgement()
        {
            var run = new RunState(true, true);
            Assert.IsTrue(run.DebugStartAt(new RunStartPoint(4, RunStartPhase.Morning, 0, "")));
            Assert.AreEqual(CampaignPhase.RestTime, run.Snapshot.Phase);
            Assert.IsFalse(run.SetReady(0, true));
            Assert.IsTrue(run.StartEscape());
        }

        [Test]
        public void EscapeAllRetired_PreservesRunForFailureResult()
        {
            var run = new RunState();
            run.DebugStartAt(new RunStartPoint(2, RunStartPhase.Morning, 0, "Tightrope"));
            int generation = run.Snapshot.Generation;
            run.StartEscape();
            Assert.IsTrue(run.EndEscape(false));
            Assert.AreEqual(generation, run.Snapshot.Generation);
            Assert.AreEqual(RunEndReason.EscapeAllRetired, run.Snapshot.LastEnd);
            Assert.AreEqual(CampaignPhase.Ending, run.Snapshot.Phase);
            Assert.AreEqual(2, run.Snapshot.Day);
        }

        static void AssertFirstPerformance(RunState run)
        {
            Assert.AreEqual(1, run.Snapshot.Day);
            Assert.AreEqual(0, run.Snapshot.PerformanceIndex);
            Assert.AreEqual(CampaignPhase.Performance, run.Snapshot.Phase);
            Assert.AreEqual(GameSettings.Base.Run.FirstDayTrick(0), run.Snapshot.TrickId);
            Assert.AreEqual(SpaceId.Performance, SpaceRoute.ForPhase(run.Snapshot.Phase));
            Assert.AreEqual(RestTimerState.None, run.Snapshot.Timer);
            Assert.AreEqual(0, run.Snapshot.ReadyCount);
        }
    }
}

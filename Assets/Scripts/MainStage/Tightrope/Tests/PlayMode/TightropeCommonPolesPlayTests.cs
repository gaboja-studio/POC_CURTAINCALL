using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CurtainCall.Tightrope.SystemIntegration.Tests
{
    public sealed partial class TightropeCampaignPlayTests
    {
        [UnityTest, Category("FixedPerformerRegression")]
        public IEnumerator CommonPoles_LowerRiderFollowsSurvivingSupportsAtBarCenter() => CheckSwingRiders(false);

        [UnityTest, Category("FixedPerformerRegression")]
        public IEnumerator CommonPoles_LowerRiderHoldsOneHandFacingPartner() => CheckSwingRiders(true);

        IEnumerator CheckSwingRiders(bool opposed)
        {
            yield return BeginPerformance();
            DisableSwingHazards();
            yield return StandOnRopeForSawTest(1, 8f);
            var system = (Component)Static("CurtainCall.HumanCannon.HumanCannonPoleSystem", "Current");
            var root = new GameObject("Low rope swing test");
            var origin = (Vector3)Call(course, "GetLanePosition", 1, 8f);
            root.transform.SetPositionAndRotation(origin + Vector3.up * 2.1f, course.transform.rotation);
            var pole = root.AddComponent(GameType("CurtainCall.HumanCannon.HumanCannonPole"));
            int index = (int)Call(system, "Register", pole);
            var partner = CreatePracticeBotTestPartner(1, 8.4f, 779UL);
            var view = GameType("CurtainCall.Player.HumanoidPlayerPresentation");
            var state = Call(system, "State", index);
            void Attach(Component member)
            {
                var action = system.GetType().GetNestedType("PoleAction", BindingFlags.NonPublic);
                ulong owner = (ulong)Get(member, "OwnerClientId");
                Call(system, "HandleRequest", owner, Enum.Parse(action, "PlatformGrab"), index,
                    (uint)Get(state, "Revision"), 0, 0u, 0u, 0f, opposed && member == partner ? 1u : 0u, -1d);
                Assert.AreEqual(index, Call(system, "HeldBy", owner));
            }
            var palm = view.GetMethod("Palm", BindingFlags.Static | BindingFlags.NonPublic);
            void AssertCenteredGrip()
            {
                var animator = (Animator)Get(Get(player.GetComponent(view), "Model"), "Animator");
                var left = (Vector3)palm.Invoke(null, new object[] { animator, true });
                var right = (Vector3)palm.Invoke(null, new object[] { animator, false });
                var bar = (Transform)Get(pole, "VisualBar");
                var offset = Vector3.Dot((left + right) * .5f - bar.position, bar.right);
                Assert.Less(Mathf.Abs(offset), .04f, "양손의 중심이 봉 중앙에서 벗어났다.");
            }

            try
            {
                SelectRescuePerformer(player, opposed ? "Seal" : "Penguin");
                SelectRescuePerformer(partner, opposed ? "Monkey" : "Cat");
                Attach(player);
                yield return new WaitForEndOfFrame();
                AssertCenteredGrip();
                Attach(partner);
                for (int stage = 0; stage <= 3; stage++)
                {
                    int lowerStage = opposed ? 3 : stage;
                    if (stage > 0) Call(player, "ServerCut", 1);
                    if (opposed && stage == 0) Call(partner, "ServerCut", 3);
                    if (!opposed && stage > 0) Call(partner, "ServerCut", 1);
                    yield return new WaitForSeconds(.45f);
                    yield return new WaitForEndOfFrame();
                    Assert.AreEqual(2, Get(state, "Count"));
                    var upper = Get(player.GetComponent(view), "Model");
                    var lower = Get(partner.GetComponent(view), "Model");
                    Assert.AreEqual(stage, Get(upper, "Stage"));
                    Assert.AreEqual(lowerStage, Get(lower, "Stage"));
                    var animator = (Animator)Get(lower, "Animator");
                    foreach (bool left in new[] { true, false })
                    {
                        if (left && lowerStage == 3) continue;
                        var site = (Vector3)Call(upper, "PassengerGrip", opposed ? !left : left, lowerStage < 3);
                        var point = (Vector3)palm.Invoke(null, new object[] { animator, left });
                        Assert.Less(Vector3.Distance(site, point), .05f, $"Grip stage {stage}, left {left}");
                    }

                    if (stage < 3) AssertCenteredGrip();
                }
            }
            finally
            {
                Call(system, "Deactivate", index);
                DestroyPracticeBotTestPartner(partner);
                UnityEngine.Object.Destroy(root);
            }
        }

        [UnityTest, Category("CommonInspectorSettings"), NUnit.Framework.Property("PoleCapacity", 4)]
        public IEnumerator CommonPoles_TrapezeAcceptsConfiguredFourRiders()
        {
            var remotes = new Component[3];
            Component common = null;
            int shared = -1;
            try
            {
                EnableTrapezeForEntryTest();
                yield return BeginPerformance(); DisableSwingHazards();
                var trapeze = (Component)Static("CurtainCall.Tightrope.TightropeTrapeze", "Current");
                common = (Component)Static("CurtainCall.HumanCannon.HumanCannonPoleSystem", "Current");
                yield return Until(() => (bool)Get(trapeze, "IsActive"), 2, "공중그네 준비");
                var pilot = player.GetComponent(GameType("CurtainCall.HumanCannon.HumanCannonPilot"));
                // 첫 봉은 바닥 바로 위여서 3~4번째 몸이 바닥 아래에 놓인다. 공간이 있는 틈 위 봉을 사용한다.
                Call(mover, "SetStartPose", (Vector3)Call(trapeze, "PoleFeet", 1, false), course.transform.rotation, true);
                Physics.SyncTransforms();
                Assert.IsTrue((bool)Call(pilot, "TryRequestNearbyPole"));
                Assert.AreEqual(1, Call(trapeze, "HeldPole", player));
                shared = (int)Call(common, "HeldBy", (ulong)Get(player, "OwnerClientId"));
                Assert.AreEqual(4, Get(Call(common, "State", shared), "Capacity"), "씬을 불러오기 전에 정원 적용");
                var pole = (Component)Call(common, "Pole", shared);
                var prefab = (GameObject)Get(Get(network, "NetworkConfig"), "PlayerPrefab");
                for (int seat = 1; seat < 4; seat++)
                {
                    var instance = UnityEngine.Object.Instantiate(prefab);
                    remotes[seat - 1] = instance.GetComponent(GameType("Unity.Netcode.NetworkObject"));
                    ulong actor = (ulong)(776 + seat);
                    Call(remotes[seat - 1], "SpawnWithOwnership", actor, true);
                    var remotePlayer = instance.GetComponent(GameType("CurtainCall.Network.PlayerSync.NetworkPlayer"));
                    var remoteMover = instance.GetComponent(GameType("CurtainCall.Player.PlayerMover"));
                    var position = (Vector3)Call(pole, "HangingPosition", 0f, seat);
                    Call(remoteMover, "SetStartPose", position, course.transform.rotation, true);
                    // Seat reach uses the latest owner sample, before interpolation.
                    var replica = instance.GetComponent(GameType("Unity.Netcode.Components.NetworkTransform"));
                    Call(replica, "SetStateInternal", position, course.transform.rotation, instance.transform.localScale, true);
                    Set(replica, "InboundState", Get(replica, "OutboundState"));
                    Call(replica, "TransformStateUpdate");
                    Physics.SyncTransforms();
                    Assert.IsTrue((bool)Call(trapeze, "CanAttachToPole", 1, remotePlayer), "설정 정원 안의 " + (seat + 1) + "번째 사람도 접근 가능");
                    var kind = common.GetType().GetNestedType("PoleAction", BindingFlags.NonPublic);
                    var state = Call(common, "State", shared);
                    Call(common, "HandleRequest", actor, Enum.Parse(kind, "PlatformGrab"), shared,
                        (uint)Get(state, "Revision"), 0, 0u, 0u, 0f, 0u, -1d);
                    Assert.IsTrue((bool)Call(trapeze, "IsHeld", remotePlayer));
                }
                Assert.AreEqual(4, Call(common, "OccupantCount", shared));
                Assert.IsFalse((bool)Call(common, "HasFreeSeat", shared));
            }
            finally
            {
                if (common != null && shared >= 0) Call(common, "Deactivate", shared);
                foreach (var remote in remotes) if (remote != null) Call(remote, "Despawn", true);
            }
        }

        [UnityTest]
        public IEnumerator CommonPoles_GeneratedTrapezeUsesSharedGrabFlightAndDisableCleanup()
        {
            EnableTrapezeForEntryTest();
            yield return BeginPerformance(); DisableSwingHazards();
            var trapeze = (Component)Static("CurtainCall.Tightrope.TightropeTrapeze", "Current");
            var common = (Component)Static("CurtainCall.HumanCannon.HumanCannonPoleSystem", "Current");
            var flight = (Component)Static("CurtainCall.HumanCannon.HumanCannonSystem", "Current");
            Assert.IsNotNull(common); Assert.IsNotNull(flight);
            Assert.That(UnityEngine.Object.FindObjectsByType(GameType("CurtainCall.HumanCannon.HumanCannonPoleSystem"), FindObjectsSortMode.None).Length, Is.EqualTo(1));
            yield return Until(() => (bool)Get(trapeze, "IsActive"), 2, "공중그네 준비");
            var point = (Vector3)Call(trapeze, "PoleFeet", 0, false);
            Call(mover, "SetStartPose", point, course.transform.rotation, true);
            Physics.SyncTransforms();
            var pilot = player.GetComponent(GameType("CurtainCall.HumanCannon.HumanCannonPilot"));
            Assert.IsNotNull(pilot);
            // 2026-11-26 사용자(Task-204): 높은 첫 봉은 반드시 목마로만 잡는다. 공통 잡기·비행 흐름은 낮은 복귀 봉으로 검사한다.
            Assert.IsFalse((bool)Call(trapeze, "CanGrabPole", 0, player), "높은 첫 봉은 목마 없이 잡히지 않는다.");
            point = (Vector3)Call(trapeze, "PoleFeet", 1, false);
            Call(mover, "SetStartPose", point, course.transform.rotation, true);
            Physics.SyncTransforms();
            Assert.IsTrue((bool)Call(trapeze, "CanGrabPole", 1, player), "낮은 봉은 공통 거리 안이면 목마 없이 잡는다.");
            Assert.IsTrue((bool)Call(pilot, "TryRequestNearbyPole"));
            yield return Until(() => (bool)Call(trapeze, "IsHeld", player), 2, "공통 봉 잡기");
            int shared = (int)Call(common, "HeldBy", (ulong)Get(player, "OwnerClientId"));
            Assert.That((double)Call(common, "HoldUntil", shared) - (double)Get(common, "Clock"), Is.InRange(29d, 30.01d));
            Assert.That(Get(Call(common, "Pole", shared), "RiderCapacity"), Is.EqualTo(2));
            Call(pilot, "ReadInput", CatchFrame(jump: true));
            Assert.IsFalse((bool)Call(trapeze, "IsHeld", player));
            Assert.IsTrue((bool)Call(trapeze, "IsInFlight", player), "별도 외줄 비행이 아닌 공통 비행으로 이어진다.");
            Call(pilot, "ClearMotionForInspection");
            Call(common, "Restart", player);
            Call(mover, "SetStartPose", point, course.transform.rotation, true);
            Assert.IsTrue((bool)Call(pilot, "TryRequestNearbyPole"));
            yield return null;
            ((Behaviour)trapeze).enabled = false;
            yield return null;
            Assert.IsFalse((bool)Get(pilot, "IsHoldingPole"));
            Assert.IsTrue((bool)Get(mover, "Simulated"));
            Assert.IsFalse((bool)Get(Call(common, "Pole", shared), "PresentationVisible"));
        }

        [UnityTest]
        public IEnumerator CommonPoles_RelayUsesSharedSwingAndClosesOnUpperRelease()
        {
            const string shape = "{\"relayGapEnabled\":true,\"relayRequiredHolders\":1,\"trapezeEnabled\":false}";
            JsonUtility.FromJsonOverwrite(shape, legacyCourseSettings);
            JsonUtility.FromJsonOverwrite(shape, Get(course, "Shape"));
            Call(course, "Rebuild");
            yield return BeginPerformance(); DisableSwingHazards();
            var relay = (Component)Static("CurtainCall.Tightrope.TightropeRelayGate", "Current");
            var common = (Component)Static("CurtainCall.HumanCannon.HumanCannonPoleSystem", "Current");
            yield return Until(() => (bool)Get(relay, "IsActive"), 2, "스위치 봉 준비");
            var pole = (Component)Call(relay, "PhysicalPole", 0);
            Call(mover, "SetStartPose", (Vector3)Call(pole, "HangingPosition", 0f), pole.transform.rotation, true);
            Physics.SyncTransforms();
            var pilot = player.GetComponent(GameType("CurtainCall.HumanCannon.HumanCannonPilot"));
            Assert.IsTrue((bool)Call(pilot, "TryRequestNearbyPole"));
            yield return Until(() => (bool)Call(relay, "IsHeld", player), 2, "스위치 봉 잡기");
            Assert.IsTrue((bool)Get(relay, "OutboundOpen"));
            Assert.IsFalse((bool)Call(relay, "IsUnlimitedHold", 0));
            int index = (int)Call(common, "IndexOf", pole);
            for (int frame = 0; frame < 20; frame++) { Call(pilot, "ReadInput", CatchFrame(move: 1)); yield return null; }
            Assert.That(Mathf.Abs((float)Call(common, "AngleAt", index)), Is.GreaterThan(.1f));
            Call(pilot, "ReadInput", CatchFrame(jump: true));
            Assert.IsFalse((bool)Get(relay, "OutboundOpen"), "손을 놓은 같은 프레임에 줄 연결이 꺼진다.");
            Assert.IsTrue((bool)Get(pilot, "IsFlying"));
            Call(pilot, "ClearMotionForInspection");
        }
    }
}

using CurtainCall.Settings;
using NUnit.Framework;
using UnityEngine;

namespace CurtainCall.Tightrope.EditorTests
{
    /// <summary>
    /// 목마 던지기 공통 계산(Task-20261220-244). 힘은 차징 값으로만 정해지고 인원·방향과 무관하다.
    /// 올려 각도는 범위로, 받은 속도 크기는 최소~최대로 자른다. 차징은 최소→최대→최소를 반복한다.
    /// </summary>
    public sealed class PiggybackThrowTests
    {
        static TightropeSettings.PiggybackSettings Rules => GameSettings.Tightrope.Piggyback;

        [Test]
        public void ThrowSpeedDependsOnlyOnCharge()
        {
            foreach (float charge in new[] { 0f, .25f, .5f, 1f })
                foreach (var aim in new[] { Vector3.forward, new Vector3(0, -1, 1), new Vector3(1, 3, 0), Vector3.up, new Vector3(-2, .1f, -5) })
                    Assert.AreEqual(Rules.ThrowSpeedAt(charge), Rules.ThrowVelocity(aim, charge).magnitude, 1e-3f, $"{aim} {charge}");
            Assert.AreEqual(Rules.ThrowMinSpeed, Rules.ThrowSpeedAt(0f), 1e-4f);
            Assert.AreEqual(Rules.ThrowMaxSpeed, Rules.ThrowSpeedAt(1f), 1e-4f);
            Assert.Less(Rules.ThrowSpeedAt(.3f), Rules.ThrowSpeedAt(.7f), "힘이 클수록 빠르다");
        }

        [Test]
        public void HeadLandingUsesClosestPointNearHeadHeightOnDescent()
        {
            var head = new Vector3(0f, 1.5f, 0f);
            const float window = .45f;
            // 빠른 대각 하강: 머리 높이를 지날 때는 0.9m 옆이지만 머리 구간 안에서 더 가까운 지점을 쓴다.
            Assert.IsTrue(PiggybackSystem.TryClosestDescentPoint(new Vector3(-1.4f, 2.6f, 0f), new Vector3(.6f, .6f, 0f), head, window, out var point));
            Assert.LessOrEqual(Mathf.Abs(point.y - head.y), window + 1e-4f);
            Assert.Less(Mathf.Abs(point.x), .2f, "머리와 수평으로 가장 가까운 지점");
            // 올라가는 중, 머리보다 한참 아래, 아직 머리보다 한참 위는 제외한다.
            Assert.IsFalse(PiggybackSystem.TryClosestDescentPoint(new Vector3(0f, .5f, 0f), new Vector3(0f, 1.6f, 0f), head, window, out _));
            Assert.IsFalse(PiggybackSystem.TryClosestDescentPoint(new Vector3(0f, 1f, 0f), new Vector3(0f, .8f, 0f), head, window, out _));
            Assert.IsFalse(PiggybackSystem.TryClosestDescentPoint(new Vector3(0f, 3f, 0f), new Vector3(0f, 2.5f, 0f), head, window, out _));
            // 수평 판정은 기본 몸 두 개(반지름 0.3)에서 1m 이상 보정한다.
            Assert.GreaterOrEqual(.6f * Rules.LandingMountRadius, 1f);
        }

        [Test]
        public void ChargeRisesFromMinimumThenFallsAndRepeats()
        {
            float up = Rules.ThrowChargeSeconds;
            Assert.AreEqual(0f, Rules.ThrowCharge(0f), 1e-4f, "누르자마자는 최소");
            Assert.AreEqual(.5f, Rules.ThrowCharge(up * .5f), 1e-3f);
            Assert.AreEqual(1f, Rules.ThrowCharge(up), 1e-3f, "오르는 시간 뒤 최대");
            Assert.AreEqual(.5f, Rules.ThrowCharge(up * 1.5f), 1e-3f, "최대 뒤에는 다시 내려간다");
            Assert.AreEqual(0f, Rules.ThrowCharge(up * 2f), 1e-3f);
            Assert.AreEqual(Rules.ThrowCharge(up * .3f), Rules.ThrowCharge(up * 2.3f), 1e-3f, "같은 주기로 반복");
            Assert.AreEqual(0f, Rules.ThrowCharge(float.NaN), 1e-4f);
        }

        [Test]
        public void PitchIsClampedButHorizontalDirectionIsKept()
        {
            var down = Rules.ThrowVelocity(new Vector3(0, -5, 1), 1f);
            Assert.AreEqual(Rules.ThrowMinPitch, Mathf.Asin(down.normalized.y) * Mathf.Rad2Deg, .01f, "아래를 봐도 최소 각도로 던진다");
            Assert.Greater(down.z, 0f);
            var up = Rules.ThrowVelocity(new Vector3(1, 50, 0), 1f);
            Assert.AreEqual(Rules.ThrowMaxPitch, Mathf.Asin(up.normalized.y) * Mathf.Rad2Deg, .01f, "위를 봐도 최대 각도까지만");
            Assert.Greater(up.x, 0f);
            Assert.AreEqual(0f, up.z, 1e-4f);
        }

        [Test]
        public void StraightUpAimFallsBackToForward()
        {
            var velocity = Rules.ThrowVelocity(Vector3.up, 0f);
            Assert.Greater(velocity.z, 0f, "수평 방향이 없으면 앞(+Z)으로 던진다");
            Assert.AreEqual(Rules.ThrowMinSpeed, velocity.magnitude, 1e-3f);
        }

        [Test]
        public void HostReclampKeepsValidVelocityAndLimitsSpeed()
        {
            var first = Rules.ThrowVelocity(new Vector3(.3f, .7f, .6f), .4f);
            Assert.That(Vector3.Distance(first, Rules.ClampThrowVelocity(first)), Is.LessThan(1e-3f), "호스트가 다시 잘라도 값이 바뀌지 않는다");
            var fast = new Vector3(0, 1, 1).normalized * (Rules.ThrowMaxSpeed * 3f);
            Assert.AreEqual(Rules.ThrowMaxSpeed, Rules.ClampThrowVelocity(fast).magnitude, 1e-3f, "최대보다 빠르게 보내도 최대까지만");
            var slow = new Vector3(0, 1, 1).normalized * .01f;
            Assert.AreEqual(Rules.ThrowMinSpeed, Rules.ClampThrowVelocity(slow).magnitude, 1e-3f, "최소보다 느리면 최소");
        }

        [Test]
        public void LinksMessageRoundTripsThrowChargesAndPlacementsAfterDroppedAndShocked()
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var hostGo = new GameObject("HostPiggybackTest");
            var clientGo = new GameObject("ClientPiggybackTest");
            try
            {
                var host = hostGo.AddComponent<PiggybackSystem>();
                var client = clientGo.AddComponent<PiggybackSystem>();

                var belowHost = (System.Collections.Generic.Dictionary<ulong, ulong>)typeof(PiggybackSystem).GetField("belowOf", flags).GetValue(host);
                var aboveHost = (System.Collections.Generic.Dictionary<ulong, ulong>)typeof(PiggybackSystem).GetField("aboveOf", flags).GetValue(host);
                var chargesHost = (System.Collections.Generic.Dictionary<ulong, (ulong Rider, uint Attempt, ulong[] Passengers)>)
                    typeof(PiggybackSystem).GetField("throwCharges", flags).GetValue(host);
                var dismountsHost = (System.Collections.Generic.Dictionary<ulong, ulong>)
                    typeof(PiggybackSystem).GetField("reboundDismounts", flags).GetValue(host);
                belowHost[1UL] = 0UL;
                aboveHost[0UL] = 1UL;
                belowHost[2UL] = 1UL;
                aboveHost[1UL] = 2UL;
                chargesHost[0UL] = (1UL, 14U, new[] { 1UL, 2UL });
                dismountsHost[3UL] = 4UL;

                var dropped = new System.Collections.Generic.List<ulong> { 9UL };
                var shocked = new System.Collections.Generic.List<ulong> { 8UL, 7UL };
                var placements = new System.Collections.Generic.Dictionary<ulong, Vector3> { [2UL] = new Vector3(1f, 2f, 3f) };

                var writeMethod = typeof(PiggybackSystem).GetMethod("WriteLinks", flags);
                using var writer = (Unity.Netcode.FastBufferWriter)writeMethod.Invoke(host, new object[] { dropped, shocked, 25f, placements });
                using var reader = new Unity.Netcode.FastBufferReader(writer, Unity.Collections.Allocator.Temp);

                var handleMethod = typeof(PiggybackSystem).GetMethod("HandleLinksMessage", flags);
                handleMethod.Invoke(client, new object[] { Unity.Netcode.NetworkManager.ServerClientId, reader });

                var belowClient = (System.Collections.Generic.Dictionary<ulong, ulong>)typeof(PiggybackSystem).GetField("belowOf", flags).GetValue(client);
                var chargesClient = (System.Collections.Generic.Dictionary<ulong, (ulong Rider, uint Attempt, ulong[] Passengers)>)
                    typeof(PiggybackSystem).GetField("throwCharges", flags).GetValue(client);
                var dismountsClient = (System.Collections.Generic.Dictionary<ulong, ulong>)
                    typeof(PiggybackSystem).GetField("reboundDismounts", flags).GetValue(client);
                var droppedClient = (System.Collections.Generic.HashSet<ulong>)typeof(PiggybackSystem).GetField("lastDropped", flags).GetValue(client);

                Assert.AreEqual(0UL, belowClient[1UL]);
                Assert.AreEqual(1UL, belowClient[2UL]);
                Assert.IsTrue(droppedClient.Contains(9UL), "dropped 목록이 복원돼야 한다");
                Assert.IsTrue(chargesClient.TryGetValue(0UL, out var charge) && charge.Rider == 1UL && charge.Attempt == 14U,
                    "dropped/shocked/placements 뒤의 throwCharges가 클라이언트에서 손실 없이 복원돼야 한다");
                Assert.AreEqual(4UL, dismountsClient[3UL]);
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
                Object.DestroyImmediate(clientGo);
            }
        }

        [Test]
        public void ChargeRejectsChangedUpperLayersEvenWhenDirectRiderRemains()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var go = new GameObject("PiggybackChargeMembershipTest");
            try
            {
                var system = go.AddComponent<PiggybackSystem>();
                var above = (System.Collections.Generic.Dictionary<ulong, ulong>)
                    typeof(PiggybackSystem).GetField("aboveOf", flags).GetValue(system);
                var matches = typeof(PiggybackSystem).GetMethod("MatchesPassengerLinks", flags);
                var expected = new object[] { 0UL, new[] { 1UL, 2UL } };
                above[0UL] = 1UL;
                above[1UL] = 2UL;
                Assert.That(matches.Invoke(system, expected), Is.EqualTo(true));
                above.Remove(1UL);
                Assert.That(matches.Invoke(system, expected), Is.EqualTo(false));
                above[1UL] = 3UL;
                Assert.That(matches.Invoke(system, expected), Is.EqualTo(false));
                above[1UL] = 2UL;
                above[2UL] = 3UL;
                Assert.That(matches.Invoke(system, expected), Is.EqualTo(false));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void StaleReleaseAndCancelLeaveTheNewerChargeUntouched()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var go = new GameObject("PiggybackChargeAttemptTest");
            try
            {
                var system = go.AddComponent<PiggybackSystem>();
                var type = typeof(PiggybackSystem);
                var charges = (System.Collections.Generic.Dictionary<ulong, (ulong Rider, uint Attempt, ulong[] Passengers)>)
                    type.GetField("throwCharges", flags).GetValue(system);
                charges[0UL] = (1UL, 14U, new[] { 1UL, 2UL });
                type.GetMethod("QueueThrow", flags).Invoke(system, new object[] { 0UL, 13U, Vector3.forward });
                type.GetMethod("ServerCancelThrowCharge", flags).Invoke(system, new object[] { 0UL, 13U });
                Assert.That(charges[0UL].Attempt, Is.EqualTo(14U));
                var pending = (System.Collections.ICollection)type.GetField("pendingThrows", flags).GetValue(system);
                Assert.That(pending.Count, Is.Zero);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}

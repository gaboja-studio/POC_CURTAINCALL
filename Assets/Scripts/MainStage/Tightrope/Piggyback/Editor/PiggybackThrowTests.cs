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
    }
}

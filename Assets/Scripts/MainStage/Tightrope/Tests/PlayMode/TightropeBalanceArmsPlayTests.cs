using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CurtainCall.Tightrope.SystemIntegration.Tests
{
    public sealed partial class TightropeCampaignPlayTests
    {
        // Both legs, then one leg with both arms or with either surviving hand.
        static readonly int[] BalanceArmLosses = { 0, 4, 5, 10 };

        [UnityTest, UnloadCrawlCampaign, Category("FixedPerformerRegression")]
        public IEnumerator GroundedRopeArmsStayQuietAndCounterWorldLean(
            [ValueSource(nameof(BalanceArmLosses))] int loss) => ObserveBalanceArms(loss, false);

        [UnityTest, UnloadCrawlCampaign, Category("FixedPerformerRegression")]
        public IEnumerator RemoteRopeArmsCounterWorldLeanAfterTurn() => ObserveBalanceArms(0, true);

        struct WristPose
        {
            public Vector3 fromRoot, fromShoulder;
            public float acrossHips;
            public float length, bend, slotLean;
        }

        IEnumerator ObserveBalanceArms(int loss, bool remote)
        {
            var balanceType = GameType("CurtainCall.Player.PlayerBalance");
            var localBalance = (Behaviour)player.GetComponent(balanceType);
            var control = (Behaviour)player.GetComponent(GameType("CurtainCall.Player.PlayerController"));
            bool balanceEnabled = localBalance.enabled, controlEnabled = control.enabled;
            float previousStep = Time.captureDeltaTime;
            Component peer = null;
            Behaviour input = null;
            RescueMotionProbe probe = null;
            Animator animator = null;
            var culling = AnimatorCullingMode.AlwaysAnimate;
            try
            {
                yield return PrepareHangRescue();
                Component subject = player;
                if (remote)
                {
                    peer = SpawnHandholdHelper(1, 8f);
                    subject = peer.GetComponent(player.GetType());
                    Assert.IsFalse((bool)Get(subject, "IsOwner"));
                }
                var root = subject.transform;
                var subjectMover = subject.GetComponent(mover.GetType());
                var balance = subject.GetComponent(balanceType);
                var modelSlot = subject.GetComponent(GameType("CurtainCall.Player.PlayerModelSlot"));
                var slot = (Transform)Get(modelSlot, "Slot");
                var prefab = SelectRescuePerformer(subject, "Cat");
                yield return Until(() => Get(modelSlot, "CurrentPrefab") as GameObject == prefab, 3f, "Cat mounted");
                foreach (int bit in new[] { 1, 2, 4, 8 })
                    if ((loss & bit) != 0) Call(subject, "ServerCutPart", Enum.ToObject(GameType("CurtainCall.Player.BodyPart"), bit));
                yield return new WaitForSeconds(.75f);
                Assert.AreEqual(loss, Convert.ToInt32(Get(subject, "LostParts")));
                animator = RescueAnimator(subject.GetComponent(GameType("CurtainCall.Player.HumanoidPlayerPresentation")));
                culling = animator.cullingMode;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var rail = ((Vector3)Get(course, "Forward")).normalized;
                var across = Vector3.Cross(Vector3.up, rail).normalized;
                var sides = new[] { 0, 1 }.Where(s => (loss & (1 << s)) == 0).ToArray();
                var samples = new[] { new List<WristPose>(), new List<WristPose>() };
                var upper = new[] { Bone(HumanBodyBones.LeftUpperArm), Bone(HumanBodyBones.RightUpperArm) };
                var elbow = new[] { Bone(HumanBodyBones.LeftLowerArm), Bone(HumanBodyBones.RightLowerArm) };
                var hand = new[] { Bone(HumanBodyBones.LeftHand), Bone(HumanBodyBones.RightHand) };
                var hips = Bone(HumanBodyBones.Hips);
                var foot = Bone((loss & 4) == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                var footTravel = new List<float>();
                Transform Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone);
                probe = subject.gameObject.AddComponent<RescueMotionProbe>();
                probe.Animator = animator;
                void Sample()
                {
                    footTravel.Add(Vector3.Dot(foot.position - root.position, rail));
                    foreach (int s in sides)
                    {
                        var a = elbow[s].position - upper[s].position;
                        var b = hand[s].position - elbow[s].position;
                        samples[s].Add(new WristPose { fromRoot = hand[s].position - root.position,
                            acrossHips = Vector3.Dot(hand[s].position - hips.position, across),
                            fromShoulder = a + b, length = a.magnitude + b.magnitude,
                            bend = Vector3.Angle(a, b), slotLean = Vector3.Dot(slot.up, across) });
                    }
                    probe.Capture = Sample;
                }
                void Lean(float value)
                {
                    if (remote)
                    {
                        // Feed owner fields through NGO's deserialization path; NetworkPlayer.Update displays them.
                        using var active = new FastBufferReader(BitConverter.GetBytes(true), Allocator.Temp);
                        using var gauge = new FastBufferReader(BitConverter.GetBytes(value), Allocator.Temp);
                        ((NetworkVariable<bool>)Get(subject, "balanceActive")).ReadField(active);
                        ((NetworkVariable<float>)Get(subject, "balanceValue")).ReadField(gauge);
                    }
                    else Call(balance, "SetDisplayedState", true, value);
                }
                void Clear() { footTravel.Clear(); foreach (int s in sides) samples[s].Clear(); }
                WristPose Last(int s) => samples[s][samples[s].Count - 1];
                Time.captureFramerate = 30;
                Lean(0f);
                probe.Capture = Sample;
                if (!remote)
                {
                    control.enabled = false;
                    input = (Behaviour)subject.gameObject.AddComponent(GameType("CurtainCall.Tests.HumanoidPresentation.HumanoidMovementTestInput"));
                    Set(input, "Mover", subjectMover);
                    Set(input, "Forward", 1f);
                    yield return new WaitForSeconds(.4f);
                    Clear();
                    var start = root.position;
                    yield return new WaitForSeconds(.8f);
                    Assert.That(Vector3.Dot(root.position - start, rail), Is.GreaterThan(.25f), "actual travel");
                    Assert.That(footTravel.Max() - footTravel.Min(), Is.GreaterThan(.05f), "surviving foot stepped");
                    foreach (int s in sides)
                    {
                        var poses = samples[s];
                        Assert.That(poses.Count, Is.GreaterThanOrEqualTo(20));
                        float l = Last(s).length;
                        string label = $"loss {loss}, hand {s}, neutral stepping";
                        foreach (var axis in new[] { across, rail })
                        {
                            var positions = poses.Select(p => Vector3.Dot(p.fromRoot, axis));
                            Assert.That(positions.Max() - positions.Min(), Is.LessThan(.20f * l), label + " wrist travel " + axis);
                        }
                        var heights = poses.Select(p => p.fromShoulder.y);
                        Assert.That(heights.Max() - heights.Min(), Is.LessThan(.22f * l), label + " arm bob");
                        Assert.That(poses.Min(p => Vector3.Dot(p.fromShoulder, across) * (s == 0 ? -1f : 1f)),
                            Is.GreaterThan(.55f * l), label + " lateral extension");
                        Assert.That(poses.Min(p => p.bend), Is.GreaterThan(10f), label + " elbow flexion");
                        Assert.That(poses.Max(p => p.bend), Is.LessThan(65f), label + " elbow flexion");
                    }
                    Set(input, "Forward", 0f);
                }
                foreach (int facing in new[] { 1, -1 })
                {
                    if (facing < 0)
                    {
                        Call(subjectMover, "ReverseCourseDirection");
                        if (remote)
                        {
                            var replica = subject.GetComponent(GameType("Unity.Netcode.Components.NetworkTransform"));
                            Call(replica, "SetStateInternal", root.position, root.rotation, root.localScale, true);
                            Set(replica, "InboundState", Get(replica, "OutboundState"));
                            Call(replica, "TransformStateUpdate");
                        }
                    }
                    Lean(0f);
                    Clear();
                    yield return new WaitForSeconds(.65f);
                    Assert.That(Vector3.Dot(root.forward, rail) * facing, Is.GreaterThan(.95f), "actual facing");
                    foreach (int s in sides)
                    {
                        var final = Last(s);
                        foreach (var p in samples[s].Skip(samples[s].Count - 4))
                            Assert.That(Vector3.Distance(p.fromRoot, final.fromRoot), Is.LessThan(.06f * final.length),
                                $"loss {loss}, hand {s}, facing {facing}, settled neutral wrist");
                    }
                    float neutral = sides.Average(s => Last(s).acrossHips);
                    float neutralReach = sides.Average(s => Vector3.Dot(Last(s).fromShoulder, across));
                    float length = sides.Average(s => Last(s).length);
                    foreach (int sign in new[] { -1, 1 })
                    {
                        Lean(sign * 80f);
                        Clear();
                        yield return new WaitForSeconds(.65f);
                        string label = $"remote {remote}, loss {loss}, facing {facing}, gauge {sign * 80}";
                        float fall = Last(sides[0]).slotLean;
                        Assert.That(fall * facing * sign, Is.GreaterThan(.15f), label + " observed world roll");
                        float reach = sides.Average(s => Vector3.Dot(Last(s).fromShoulder, across));
                        Assert.That((neutralReach - reach) * Mathf.Sign(fall), Is.GreaterThan(.05f * length),
                            label + " surviving wrists counter the roll relative to their shoulders");
                        // The whole performer rolls about the rope. Compare the hands with the
                        // performer's visible pelvis using a fixed world axis in both facings.
                        foreach (int s in sides)
                        {
                            float side = s == 0 ? -1f : 1f;
                            foreach (var pose in samples[s])
                            {
                                if (Vector3.Dot(pose.fromShoulder, across) * side * facing >= 0f) continue;
                                Assert.That(Vector3.Dot(pose.fromShoulder, rail) * facing,
                                    Is.GreaterThan(.35f * pose.length), label + " inward wrist clears the chest");
                            }
                        }
                        float center = sides.Average(s => Last(s).acrossHips);
                        if (sides.Length == 2)
                            Assert.That((neutral - center) * Mathf.Sign(fall), Is.GreaterThan(.04f * length),
                                label + " world lateral wrist midpoint");
                        else
                            Assert.That(center * Mathf.Sign(fall), Is.LessThan(0f), label + " surviving wrist on counterweight side");
                    }
                }
            }
            finally
            {
                Time.captureDeltaTime = previousStep;
                if (probe) { probe.Capture = null; Object.Destroy(probe); }
                if (input) { input.enabled = false; Object.Destroy(input); }
                if (animator) animator.cullingMode = culling;
                if (control) control.enabled = controlEnabled;
                if (localBalance) localBalance.enabled = balanceEnabled;
                if (peer && (bool)Get(peer, "IsSpawned")) Call(peer, "Despawn", true);
            }
        }
    }
}

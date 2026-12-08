using System;
using System.Collections.Generic;
using CurtainCall.Player;
using UnityEngine;

namespace CurtainCall.CharacterArt
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class PerformerFingerRig : MonoBehaviour
    {
        [Serializable]
        public struct Joint
        {
            public Transform bone;
            public Quaternion open;
            public Vector3 bindPosition;
            public Vector3 axis;
            public float limit;
        }

        public Joint[] joints = Array.Empty<Joint>();
        public Animator animator;

        // Multipliers of the per-digit resting curl. Gather the fingers on push-off
        // and loosen them in flight; LayerPose blends these through the clip transitions.
        static readonly Dictionary<int, float> FreeHandCurl = new()
        {
            [Animator.StringToHash("Idle")] = 1f,
            [Animator.StringToHash("Walk")] = 1.12f,
            [Animator.StringToHash("Run")] = 1.25f,
            [Animator.StringToHash("Crouch")] = 1.05f,
            [Animator.StringToHash("CrouchWalk")] = 1.15f,
            [Animator.StringToHash("JumpStart")] = 1.28f,
            [Animator.StringToHash("JumpLoop")] = .96f,
            [Animator.StringToHash("Fall")] = .9f,
            [Animator.StringToHash("JumpLand")] = 1.06f
        };
        static readonly int Carrying = Animator.StringToHash("Carrying");
        static readonly HashSet<int> Hanging = new HashSet<int> {
            Animator.StringToHash("Hanging"), Animator.StringToHash("RopeHang"),
            Animator.StringToHash("RopeHang_Cut1"), Animator.StringToHash("RopeHang_Cut2"),
            Animator.StringToHash("RopeHang_Cut3")
        };

        public readonly struct HandPose
        {
            internal readonly float grip, relaxed, curl;
            internal HandPose(float grip, float relaxed, float curl)
            {
                this.grip = grip;
                this.relaxed = relaxed;
                this.curl = curl;
            }

            internal static HandPose Blend(HandPose a, HandPose b, float t) =>
                new HandPose(Mathf.Lerp(a.grip, b.grip, t), Mathf.Lerp(a.relaxed, b.relaxed, t),
                             Mathf.Lerp(a.curl, b.curl, t));
        }

        // FixedPerformerBuilder serializes three consecutive hinges for each digit,
        // thumb through little finger, left hand first.
        static readonly float[] RestCurl = { .09f, .26f, .31f, .36f, .41f };
        Hand[] hands;
        RuntimeAnimatorController layerController;
        int carryLayer, itemHandLayer, itemArmLayer;

        public static HandPose GripFor(int state)
        {
            if (FreeHandCurl.TryGetValue(state, out float curl))
                return new HandPose(0, 1, curl);
            return new HandPose(Hanging.Contains(state) ? .7f : state == Carrying ? .4f : 0f, 0, 0);
        }

        HandPose LayerPose(int layer)
        {
            var pose = GripFor(animator.GetCurrentAnimatorStateInfo(layer).shortNameHash);
            if (!animator.IsInTransition(layer)) return pose;
            return HandPose.Blend(pose, GripFor(animator.GetNextAnimatorStateInfo(layer).shortNameHash),
                                  animator.GetAnimatorTransitionInfo(layer).normalizedTime);
        }

        void LateUpdate()
        {
            if (!animator || !animator.isActiveAndEnabled || !animator.isInitialized) return;
            var pose = LayerPose(0);
            float rightItem = 0;
            if (pose.relaxed > 0 && animator.runtimeAnimatorController)
            {
                if (layerController != animator.runtimeAnimatorController)
                {
                    layerController = animator.runtimeAnimatorController;
                    carryLayer = animator.GetLayerIndex("Carry");
                    itemHandLayer = animator.GetLayerIndex("ItemRightHand");
                    itemArmLayer = animator.GetLayerIndex("ItemRightArm");
                }
                if (carryLayer >= 0 && animator.GetLayerWeight(carryLayer) > 0)
                    pose = HandPose.Blend(pose, LayerPose(carryLayer), animator.GetLayerWeight(carryLayer));
                rightItem = Mathf.Max(itemHandLayer < 0 ? 0 : animator.GetLayerWeight(itemHandLayer),
                                      itemArmLayer < 0 ? 0 : animator.GetLayerWeight(itemArmLayer));
            }

            var right = HandPose.Blend(pose, new HandPose(pose.grip, 0, 0), rightItem);
            Apply(pose, right);
        }

        public void ApplySampledPose(int stateHash) => ApplyAnimatedCurl(GripFor(stateHash));

        public void ApplyAnimatedCurl(float grip) => ApplyAnimatedCurl(new HandPose(grip, 0, 0));

        public void ApplyAnimatedCurl(HandPose pose) => Apply(pose, pose);

        void Apply(HandPose pose, HandPose right)
        {
            if (pose.relaxed > 0 && joints.Length == 30)
            {
                if (hands == null) hands = BindHands();
                hands[0]?.Orient(transform, true, pose.relaxed);
                hands[1]?.Orient(transform, false, right.relaxed);
            }

            for (int i = 0; i < joints.Length; ++i)
            {
                var joint = joints[i];
                if (!joint.bone) continue;
                if (joint.bindPosition.sqrMagnitude > 0)
                    joint.bone.localPosition = joint.bindPosition;
                var delta = Quaternion.Inverse(joint.open) * joint.bone.localRotation;
                float twist = Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), joint.axis);
                float angle = Mathf.DeltaAngle(0, 2 * Mathf.Rad2Deg * Mathf.Atan2(twist, delta.w));
                var handPose = i < 15 ? pose : right;
                float rest = joint.limit * RestCurl[i / 3 % 5];
                float min = joint.limit * handPose.grip + rest * handPose.curl;
                float max = joint.limit * (1 - handPose.relaxed) + rest * handPose.curl + 7 * handPose.relaxed;
                joint.bone.localRotation = joint.open * Quaternion.AngleAxis(Mathf.Clamp(angle, min, max), joint.axis);
            }
        }

        Hand[] BindHands()
        {
            var result = new Hand[2];
            if (!TryGetComponent<HumanoidModel>(out var model) || !model.Original) return result;
            var bones = model.Original.bones;
            var bind = model.Original.sharedMesh.bindposes;
            for (int side = 0; side < 2; side++)
            {
                int start = side * 15;
                if (!joints[start].bone) continue;
                var wrist = joints[start].bone.parent;
                var lower = wrist.parent;
                int h = Array.IndexOf(bones, wrist), l = Array.IndexOf(bones, lower);
                int u = Array.IndexOf(bones, lower.parent);
                if (h < 0 || l < 0 || u < 0) continue;
                // Bind poses map mesh to bone, so parent * inverse(child) maps child to parent.
                var wristBind = bind[l] * bind[h].inverse;
                result[side] = new Hand {
                    wrist = wrist, lower = lower, lowerRest = (bind[u] * bind[l].inverse).rotation,
                    wristRest = wristBind.rotation, axis = ((Vector3)wristBind.GetColumn(3)).normalized,
                    radial = (joints[start + 3].bindPosition - joints[start + 12].bindPosition).normalized
                };
            }
            return result;
        }

        sealed class Hand
        {
            public Transform lower, wrist;
            public Quaternion lowerRest, wristRest;
            public Vector3 axis, radial;

            public void Orient(Transform actor, bool left, float weight)
            {
                if (weight <= 0) return;
                // Keep the animated elbow swing. Reconstruct zero roll from the skin bind,
                // even if the last pose is still on the bones after a pause or direct sample.
                var along = lower.localRotation * axis;
                var neutral = Quaternion.FromToRotation(lowerRest * axis, along) * lowerRest;
                var worldAxis = lower.parent.rotation * along;
                var radialAtRest = lower.parent.rotation * neutral * wristRest * radial;
                var inward = left ? actor.right : -actor.right;
                var radialGoal = Vector3.ProjectOnPlane(actor.forward, worldAxis)
                               + (left ? 1 : -1) * Vector3.Cross(worldAxis, inward);
                float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(radialAtRest, worldAxis),
                                                  radialGoal, worldAxis);
                // The forearm and cuff share pronation. A single large twist collapses
                // the linearly blended skin ring between either pair of bones.
                float forearm = Mathf.Clamp(.55f * turn, -55, 55);
                float carpus = Mathf.Clamp(turn - forearm, -45, 45);
                var lowerTarget = neutral * Quaternion.AngleAxis(forearm, axis);
                var wristTarget = Quaternion.AngleAxis(carpus, axis) * wristRest;
                // On the backswing the thumb would follow the forearm behind the body.
                // Flex the wrist a little in the swing plane without adding axial roll.
                float pitch = Mathf.Clamp(-Vector3.Dot(worldAxis, actor.forward) * 32, 0, 20);
                if (pitch > 0)
                {
                    var worldLower = lower.parent.rotation * lowerTarget;
                    var pitchAxis = Quaternion.Inverse(worldLower) * Vector3.Cross(worldAxis, actor.forward);
                    if (pitchAxis.sqrMagnitude > 1e-6f)
                        wristTarget = Quaternion.AngleAxis(pitch, pitchAxis) * wristTarget;
                }
                // Project onto a shrinking angular range during a crossfade. Reapplying
                // to an already constrained sample leaves it inside the same range.
                float freedom = 180 * (1 - weight);
                lower.localRotation = Quaternion.RotateTowards(lowerTarget, lower.localRotation, freedom);
                wrist.localRotation = Quaternion.RotateTowards(wristTarget, wrist.localRotation, freedom);
            }
        }
    }
}

using CurtainCall.CharacterArt;
using UnityEngine;

namespace CurtainCall.Player
{
    // After the Animator and studio sampler, before PerformerFingerRig (200).
    [DefaultExecutionOrder(150), DisallowMultipleComponent]
    public sealed class FixedPerformerArmPosture : MonoBehaviour
    {
        static readonly int Crouch = Animator.StringToHash("Crouch");
        static readonly int CrouchWalk = Animator.StringToHash("CrouchWalk");
        static readonly int JumpStart = Animator.StringToHash("JumpStart");
        static readonly int JumpLoop = Animator.StringToHash("JumpLoop");
        static readonly int JumpLand = Animator.StringToHash("JumpLand");
        static readonly int Idle = Animator.StringToHash("Idle");
        static readonly int Walk = Animator.StringToHash("Walk");
        static readonly int Run = Animator.StringToHash("Run");

        HumanoidModel model;
        PerformerWardrobe wardrobe;
        Animator animator;
        Transform hips, leftUpper, leftElbow, rightUpper, rightElbow;

        internal void Bind(HumanoidModel owner, PerformerWardrobe costume)
        {
            model = owner;
            wardrobe = costume;
            animator = owner.Animator;
            if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.isHuman) return;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftElbow = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightElbow = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        }

        void LateUpdate() => ApplySampledPose();

        // Direct samplers can call this after Animator.Update and before sampling the fingers.
        public void ApplySampledPose()
        {
            if (!hips || !leftUpper || !rightUpper || !leftElbow || !rightElbow ||
                !animator.isActiveAndEnabled || !animator.isInitialized || !model.isActiveAndEnabled ||
                model.LostParts != BodyPart.None || wardrobe.LostParts != BodyPart.None) return;

            var state = animator.GetCurrentAnimatorStateInfo(0);
            var limits = OutwardLimits(state);
            if (animator.IsInTransition(0))
            {
                var next = animator.GetNextAnimatorStateInfo(0);
                var nextLimits = OutwardLimits(next);
                // Release immediately for a grip, item action, fall or injury clip.
                if (nextLimits.x == 90f && next.shortNameHash != Idle &&
                    next.shortNameHash != Walk && next.shortNameHash != Run) return;
                limits = Vector2.Lerp(limits, nextLimits, animator.GetAnimatorTransitionInfo(0).normalizedTime);
            }
            if (limits.x >= 90f) return;
            // Carry and item overlays author the upper body over the same base states.
            for (int layer = 1; layer < animator.layerCount; layer++)
                if (animator.GetLayerWeight(layer) > 0f) return;

            var right = (rightUpper.position - leftUpper.position).normalized;
            var shoulderCenter = (leftUpper.position + rightUpper.position) * .5f;
            var up = Vector3.ProjectOnPlane(shoulderCenter - hips.position, right).normalized;
            var forward = Vector3.Cross(right, up);
            LimitSpread(leftUpper, leftElbow, -right, -up, forward, limits.x);
            LimitSpread(rightUpper, rightElbow, right, -up, forward, limits.y);
        }

        // Maximum lateral elevation in degrees. The sampled arms still lead/trail in
        // depth; crouch-walk grants each elbow more room on its own half-stride.
        static Vector2 OutwardLimits(AnimatorStateInfo state)
        {
            int id = state.shortNameHash;
            float t = state.normalizedTime;
            if (id == CrouchWalk)
            {
                float stride = 5f * Mathf.Sin(Mathf.Repeat(t, 1f) * 2f * Mathf.PI);
                return new Vector2(19f + stride, 19f - stride);
            }
            if (id == Crouch) return Vector2.one * 16f;
            if (id == JumpStart) return Vector2.one * Mathf.SmoothStep(18f, 30f, t);
            if (id == JumpLoop) return Vector2.one * (27f + 3f * Mathf.Cos(Mathf.Repeat(t, 1f) * 2f * Mathf.PI));
            if (id == JumpLand) return Vector2.one * Mathf.SmoothStep(27f, 18f, t);
            return Vector2.one * 90f;
        }

        static void LimitSpread(Transform upper, Transform elbow, Vector3 outward, Vector3 down,
            Vector3 forward, float limit)
        {
            Vector3 arm = (elbow.position - upper.position).normalized;
            float radians = limit * Mathf.Deg2Rad;
            float lateral = Mathf.Sin(radians);
            if (Vector3.Dot(arm, outward) <= lateral + .0001f) return;

            // Keep the clip's fore/aft swing. A nearly horizontal upper arm has little
            // sagittal information, so fold its excess spread down beside the ribs.
            float pitch = Mathf.Atan2(Vector3.Dot(arm, forward), Vector3.Dot(arm, down));
            pitch = Mathf.Clamp(pitch, -45f * Mathf.Deg2Rad, 65f * Mathf.Deg2Rad);
            Vector3 sagittal = down * Mathf.Cos(pitch) + forward * Mathf.Sin(pitch);
            Vector3 target = outward * lateral + sagittal * Mathf.Cos(radians);
            upper.rotation = Quaternion.FromToRotation(arm, target) * upper.rotation;
        }
    }
}

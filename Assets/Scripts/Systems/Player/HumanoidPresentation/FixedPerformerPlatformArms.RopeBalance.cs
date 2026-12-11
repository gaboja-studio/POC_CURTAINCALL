using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidModel
    {
        internal void ApplyBalanceArms(Transform actor, bool onRope, bool freeHands) =>
            platformArms?.BalanceOnRope(actor, LostParts, onRope, freeHands);
    }

    internal sealed partial class FixedPerformerPlatformArms
    {
        float ropeArmWeight, counterLean;
        float leftRestSide, rightRestSide;
        readonly float shoulderHalfWidth;
        int lastArmFrame = -2;
        BodyPart previousLoss;

        public void BalanceOnRope(Transform actor, BodyPart loss, bool onRope, bool freeHands)
        {
            if (!freeHands || (loss & PlayerCondition.Arms) == PlayerCondition.Arms ||
                !animator.isActiveAndEnabled || !animator.isInitialized)
            {
                ropeArmWeight = counterLean = 0f;
                return;
            }
            if (lastArmFrame != Time.frameCount - 1) ropeArmWeight = counterLean = 0f;
            bool entering = ropeArmWeight == 0f;
            ropeArmWeight = Mathf.MoveTowards(ropeArmWeight, onRope ? 1f : 0f, Time.deltaTime * 5f);
            if (ropeArmWeight <= 0f) return;
            lastArmFrame = Time.frameCount;

            // The slot already carries the displayed owner/replica roll (order 500).
            // Use its actual world lean and the actor's current facing, including a turnaround.
            Vector3 rightAxis = Vector3.Cross(Vector3.up, actor.forward).normalized;
            Vector3 forward = Vector3.Cross(rightAxis, Vector3.up);
            float maxRoll = GameSettings.Base.Presentation.MaxTiltAngle * Mathf.Deg2Rad;
            float fall = Vector3.Dot(floor.up, rightAxis) / Mathf.Max(.001f, Mathf.Sin(maxRoll));
            float input = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.06f, 1f, Mathf.Abs(fall))) * Mathf.Sign(fall);
            counterLean = Mathf.Lerp(counterLean, onRope ? input : 0f, 1f - Mathf.Exp(-Time.deltaTime * 9f));
            float mix = Mathf.SmoothStep(0f, 1f, ropeArmWeight);
            float leanWeight = Mathf.SmoothStep(0f, 1f, 3f * Mathf.Abs(counterLean));
            // A single supporting leg displaces the pelvis and torso to that side.
            // Keep that stance's wider, shoulder-based outrigger even at zero gauge.
            float shoulderWeight = (loss & PlayerCondition.Legs) == 0 ? leanWeight : 1f;
            Quaternion unroll = Quaternion.FromToRotation(floor.up, Vector3.up);

            bool useLeft = (loss & BodyPart.LeftArm) == 0 && left.Ready;
            bool useRight = (loss & BodyPart.RightArm) == 0 && right.Ready;
            var l = useLeft ? Plan(left, -1f, BodyPart.LeftArm, ref leftRestSide) : default;
            var r = useRight ? Plan(right, 1f, BodyPart.RightArm, ref rightRestSide) : default;
            previousLoss = loss;
            // If one shoulder is already at full lateral reach, its partner can
            // still move the pair's midpoint against the lean. A lone arm uses its own reach.
            float residual = useLeft && useRight ? l.requested - l.lateral + r.requested - r.lateral : 0f;
            if (useLeft) Place(left, l, residual);
            if (useRight) Place(right, r, residual);

            (float requested, float lateral, float maxReach, float depth, float height) Plan(
                Arm arm, float side, BodyPart part, ref float restSide)
            {
                // Track the upright shoulder width in the actor's current facing.
                var upright = floor.position + unroll * (arm.upper.position - floor.position);
                float shoulderSide = Vector3.Dot(upright - actor.position, rightAxis);
                restSide = entering || (previousLoss & part) != 0 ? shoulderSide
                    : Mathf.Lerp(restSide, shoulderSide, 1f - Mathf.Exp(-Time.deltaTime * 5f));
                float loadedSide = side * counterLean;
                float length = arm.Length;
                // A lone arm on the falling side must sweep in front of the chest:
                // its partner cannot supply the counterweight on the other side.
                float crossBody = useLeft != useRight ? Mathf.Max(0f, loadedSide) : 0f;
                var fromShoulder = actor.position - arm.upper.position;
                // With both feet supporting, neutral stations stay on the rider's centerline frame.
                float neutralStation = side * (shoulderHalfWidth + .70f * length);
                float leanedStation = restSide + length * (side * (.79f - 1.15f * crossBody) - .38f * counterLean);
                float requested = Vector3.Dot(fromShoulder, rightAxis) + Mathf.Lerp(neutralStation, leanedStation, shoulderWeight);
                // Keep the wrist in an actor-relative depth plane as the shoulder strides.
                float depth = Vector3.Dot(fromShoulder, forward) + length * (.13f * shoulderWeight + .48f * crossBody);
                float height = length * (-.50f - .62f * loadedSide);
                float reach = length * (.95f - .024f * loadedSide);
                return (requested, Mathf.Clamp(requested, -reach * .98f, reach * .98f), reach, depth, height);
            }

            void Place(Arm arm, (float requested, float lateral, float maxReach, float depth, float height) plan, float unusedReach)
            {
                var original = arm.Read();
                float upper = Vector3.Distance(arm.upper.position, arm.elbow.position);
                float lower = Vector3.Distance(arm.elbow.position, arm.hand.position);
                if (Mathf.Min(upper, lower) < .0001f) return;
                float x = Mathf.Clamp(plan.lateral + unusedReach, -plan.maxReach * .98f, plan.maxReach * .98f);
                // While level, let the shoulder adduct a little before a long stride
                // forces the wrist up. Restore full lateral priority as the rider leans.
                float length = upper + lower;
                float neutralDrop = .42f * length;
                float neutralWidth = Mathf.Sqrt(Mathf.Max(0f,
                    plan.maxReach * plan.maxReach - plan.depth * plan.depth - neutralDrop * neutralDrop));
                neutralWidth = Mathf.Max(neutralWidth, .65f * length);
                x = Mathf.Lerp(Mathf.Clamp(x, -neutralWidth, neutralWidth), x,
                    leanWeight);
                // Reserve reach in front of the rib cage before the wrist crosses
                // the shoulder. Carry the elbow around the same side of the torso.
                float side = arm.left ? -1f : 1f;
                float inwardReach = useLeft != useRight ? .68f : .60f;
                x = side * Mathf.Max(side * x, -inwardReach * length);
                float wrap = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.70f, .02f, side * x / length));
                float remaining = plan.maxReach * plan.maxReach - x * x;
                float depthLimit = Mathf.Sqrt(Mathf.Max(0f, remaining));
                float depth = Mathf.Lerp(plan.depth, .62f * length, wrap);
                float z = Mathf.Clamp(depth, -depthLimit, depthLimit);
                float heightLimit = Mathf.Sqrt(Mathf.Max(0f, remaining - z * z));
                // Use height and a little elbow flexion to fit the reachable volume.
                // A vertical shoulder bob must not be converted into a forward wrist swing.
                float softReach = .90f * length;
                float minimumDrop = Mathf.Sqrt(Mathf.Max(0f, softReach * softReach - x * x - z * z));
                float drop = Mathf.Max(-plan.height, minimumDrop);
                float lift = Mathf.Max(0f, plan.height);
                float y = Mathf.Clamp(lift - drop, -heightLimit, heightLimit);
                var target = rightAxis * x + Vector3.up * y + forward * z;
                float reach = target.magnitude;
                var aim = target / reach;
                float along = (upper * upper - lower * lower + reach * reach) / (2f * reach);
                var pole = rightAxis * (side * .75f) - forward * .55f - Vector3.up * .55f;
                var bend = Vector3.ProjectOnPlane(pole, aim).normalized;
                var elbow = arm.upper.position + aim * along + bend * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
                arm.Point(arm.upper, arm.elbow, elbow - arm.upper.position);
                arm.Point(arm.elbow, arm.hand, arm.upper.position + aim * reach - arm.elbow.position);
                var forearm = (arm.hand.position - arm.elbow.position).normalized;
                var palmNormal = Quaternion.FromToRotation(rightAxis * side, forearm) * (-Vector3.up - forward * .18f);
                if (fingers && fingers.joints.Length == 30)
                {
                    arm.FaceAnatomicalPalm(fingers, forearm, palmNormal);
                    int first = arm.left ? 0 : 15;
                    for (int i = 0; i < 15; i++)
                    {
                        var joint = fingers.joints[first + i];
                        if (!joint.bone) continue;
                        float flex = joint.limit * (.12f + .045f * (i / 3));
                        joint.bone.localRotation = Quaternion.Slerp(joint.bone.localRotation,
                            joint.open * Quaternion.AngleAxis(flex, joint.axis), mix);
                    }
                }
                if (wardrobe && wardrobe.segments is { Length: >= 4 })
                    arm.AlignSleeve(wardrobe.segments[arm.left ? 2 : 3], root.forward);
                arm.BlendFrom(original, mix);
            }
        }
    }
}

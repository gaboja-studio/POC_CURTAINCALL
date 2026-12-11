using System.Collections.Generic;
using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidModel
    {
        SkinnedMeshRenderer landingSkin;
        readonly List<FixedPerformerSurfacePin.Vertex> landingPads = new();

        // The fixed costumes use a stage-specific body mesh for physical contacts.
        // Bind the remaining sole or seat once. Fingers must not lift the pelvis.
        void BindLandingPads(SkinnedMeshRenderer skin)
        {
            landingSkin = skin;
            landingPads.Clear();
            var mesh = skin.sharedMesh;
            if (!mesh || !mesh.isReadable) return;
            var bones = skin.bones;
            var bind = mesh.bindposes;
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            bool seated = (LostParts & PlayerCondition.Legs) == PlayerCondition.Legs;
            bool left = (LostParts & BodyPart.RightLeg) != 0;
            var ankle = left ? leftLeg.ankle : rightLeg.ankle;
            var toes = Animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            var bearing = System.Array.ConvertAll(bones, bone => seated
                ? bone == hips || bone == leftLeg.thigh || bone == rightLeg.thigh
                : bone == ankle || bone == toes);
            var used = new bool[vertices.Length];
            foreach (int i in mesh.triangles)
            {
                if (used[i]) continue;
                used[i] = true;
                var w = weights[i];
                float support = (bearing[w.boneIndex0] ? w.weight0 : 0f) + (bearing[w.boneIndex1] ? w.weight1 : 0f)
                    + (bearing[w.boneIndex2] ? w.weight2 : 0f) + (bearing[w.boneIndex3] ? w.weight3 : 0f);
                if (support > .5f) landingPads.Add(new FixedPerformerSurfacePin.Vertex(vertices[i], w, bind, bones));
            }
        }

        internal void SettleFlightLanding()
        {
            if (platformArms == null || !hips || Stage < 1 || Stage > 3 || (LostParts & PlayerCondition.Legs) == 0) return;
            var skin = Bodies[Stage - 1];
            if (!skin) return;
            if (landingSkin != skin) BindLandingPads(skin);
            if (landingPads.Count == 0) return;
            float lowest = float.PositiveInfinity;
            foreach (var pad in landingPads) lowest = Mathf.Min(lowest, pad.World().y);
            float weight = Animator.IsInTransition(0)
                ? Mathf.SmoothStep(0f, 1f, Animator.GetAnimatorTransitionInfo(0).normalizedTime) : 1f;
            hips.position += Vector3.up * (weight * Mathf.Clamp(transform.position.y + .002f - lowest, -.09f, .09f));
        }

        float carryStride, carryEffort, jumpTuck;
        int lastCarryFrame = -2;

        internal bool HasTrampolinePose => platformArms != null && hips && spine;

        internal void PrepareTrampolineCarry(Vector3 velocity, bool inAir)
        {
            if (!HasTrampolinePose) return;
            if (lastCarryFrame != Time.frameCount - 1) carryStride = carryEffort = jumpTuck = 0f;
            lastCarryFrame = Time.frameCount;
            float speed = Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude;
            float blend = 1f - Mathf.Exp(-12f * Time.deltaTime);
            carryEffort = Mathf.Lerp(carryEffort, inAir ? 0f : Mathf.Clamp01(speed / 2f), blend);
            float tuck = inAir ? Mathf.Clamp01(1f - Mathf.Abs(velocity.y) / 7f) : 0f;
            jumpTuck = Mathf.Lerp(jumpTuck, tuck, blend);

            bool seated = (LostParts & PlayerCondition.Legs) == PlayerCondition.Legs;
            bool single = (LostParts & PlayerCondition.Arms) != 0;
            float lean = 6f * carryEffort + 8f * jumpTuck;
            if (seated)
            {
                // Both hands are occupied. Pull the trunk toward the fixed grip
                // and settle back with distance travelled, including sideways travel.
                if (!inAir) carryStride = Mathf.Repeat(carryStride + Mathf.Min(speed, 4f) * Time.deltaTime / 2.1f, 1f);
                float cycle = carryStride * (2f * Mathf.PI);
                float pull = .5f * (1f - Mathf.Cos(cycle)) * carryEffort;
                float sway = Mathf.Sin(cycle) * carryEffort;
                hips.position += transform.up * (.055f * pull + .035f * jumpTuck)
                    + transform.forward * (.08f * pull) + transform.right * (.024f * sway);
                lean -= 12f * pull;
                spine.rotation = Quaternion.AngleAxis((single ? 6f : 3f) * sway, transform.forward) * spine.rotation;
            }
            spine.rotation = Quaternion.AngleAxis(lean, transform.right) * spine.rotation;
            platformArms.GripBar(LostParts);
        }

        internal void LowerForCarry(float drop) => BendKnees(Mathf.Min(.30f, drop + .035f * jumpTuck));

        internal void BendKnees(float drop)
        {
            if (platformArms == null || !hips || drop <= 0f || (LostParts & PlayerCondition.Legs) == PlayerCondition.Legs) return;
            var offset = Vector3.down * drop;
            hips.position += offset;
            if ((LostParts & BodyPart.LeftLeg) == 0) Plant(leftLeg, leftShoe);
            if ((LostParts & BodyPart.RightLeg) == 0) Plant(rightLeg, rightShoe);

            void Plant(SupportLeg leg, RopeShoe shoe)
            {
                if (!leg.ankle) return;
                shoe.ankleTarget = leg.ankle.position - offset;
                shoe.rotation = leg.ankle.rotation;
                PlaceRopeShoe(leg, shoe, transform.forward);
            }
        }
    }

    internal sealed partial class FixedPerformerPlatformArms
    {
        public void GripBar(BodyPart lost)
        {
            if (!fingers || fingers.joints.Length != 30) return;
            if ((lost & BodyPart.LeftArm) == 0) Wrap(left, 0);
            if ((lost & BodyPart.RightArm) == 0) Wrap(right, 15);

            void Wrap(Arm arm, int start)
            {
                if (!arm.Ready) return;
                arm.FaceAnatomicalPalm(fingers, (root.forward - root.up * .32f).normalized, -root.up);
                for (int i = start; i < start + 15; i++)
                {
                    var joint = fingers.joints[i];
                    float curl = i < start + 3 ? .35f : .62f;
                    if (joint.bone) joint.bone.localRotation = joint.open * Quaternion.AngleAxis(joint.limit * curl, joint.axis);
                }
            }
        }
    }
}

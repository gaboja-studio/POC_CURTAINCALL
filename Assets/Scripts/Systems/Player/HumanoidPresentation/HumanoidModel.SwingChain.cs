using CurtainCall.HumanCannon;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidPlayerPresentation
    {
        int mountedFrame = -1, mountedPole = -1;
        HumanoidModel linkedUpper;
        Vector3 leftHold, rightHold;

        bool PoseSwingPassenger(Vector3 axis)
        {
            var poles = HumanCannonPoleSystem.Current;
            int seat = poles.State(mountedPole).SeatOf(network.OwnerClientId);
            if (seat <= 0) return false;

            // Animator evaluation order is independent of the replicated seat order.
            // Finish the next higher rider once before sampling the moving costume.
            var above = poles.RiderAt(mountedPole, seat - 1);
            if (!above || !above.TryGetComponent(out HumanoidPlayerPresentation upper) ||
                !upper.isActiveAndEnabled || !upper.IsHanging || !upper.model || !upper.model.CanRideStack ||
                !model.CanRideStack) return false;
            upper.SolveMountedPose();
            if (upper.mountedPole != mountedPole) return false;

            var root = model.transform;
            var before = root.localPosition;
            alignmentRotation = root.localRotation;
            rotationAligned = true;
            float speed = poles.SpeedAt(mountedPole);
            float trail = Mathf.Clamp(speed / GameSettings.Poles.MaxSwingSpeed, -1f, 1f);
            var poleAxis = poles.Pole(mountedPole).Grip.right;
            root.rotation = Quaternion.AngleAxis(trail * 13f, poleAxis) * root.rotation;
            bool same = linkedUpper == upper.model;
            linkedUpper = upper.model;
            bool both = condition.ArmCount == 2;
            bool parallel = Vector3.Dot(axis, upper.transform.right) > 0f;
            Vector3 left = Hold(parallel, ref leftHold);
            Vector3 right = Hold(!parallel, ref rightHold);
            model.HangFromRider(left, right, trail * Vector3.Dot(poleAxis, axis));

            alignedModel = root;
            alignmentOffset = root.localPosition - before;
            haveTwoHandFrame = leftGripVisible = rightGripVisible = false;
            leftAttachment.Release();
            rightAttachment.Release();
            model.RecordHangPose(both);
            return true;

            Vector3 Hold(bool upperLeft, ref Vector3 saved)
            {
                var reference = linkedUpper.Animator.GetBoneTransform(HumanBodyBones.Hips);
                Vector3 point = linkedUpper.PassengerGrip(upperLeft, both);
                var local = reference.InverseTransformPoint(point);
                // Transfer to the other leg or the waistband when a support is lost.
                saved = same ? Vector3.MoveTowards(saved, local, 3.2f * Time.deltaTime) : local;
                return reference.TransformPoint(saved);
            }
        }
    }

    public sealed partial class HumanoidModel
    {
        readonly CalfSurface leftCalf = new(), rightCalf = new();

        sealed class CalfSurface
        {
            Mesh mesh;
            FixedPerformerSurfacePin outside, inside, upperInside;

            public Vector3 Contact(SkinnedMeshRenderer skin, SupportLeg leg, Vector3 outward, bool inner, bool twoHands)
            {
                if (skin && skin.sharedMesh != mesh)
                {
                    mesh = skin.sharedMesh;
                    inside = outside = upperInside = null;
                    if (mesh && mesh.isReadable)
                    {
                        var bones = skin.bones;
                        int ankle = System.Array.IndexOf(bones, leg.ankle);
                        int knee = System.Array.IndexOf(bones, leg.shin);
                        if (ankle >= 0 && knee >= 0)
                        {
                            var bind = mesh.bindposes;
                            var a = bind[ankle].inverse.MultiplyPoint3x4(Vector3.zero);
                            var b = bind[knee].inverse.MultiplyPoint3x4(Vector3.zero);
                            var ray = skin.transform.InverseTransformVector(outward);
                            var binder = new FixedPerformerSurfacePin.Binder(skin);
                            outside = binder.Ray(Vector3.Lerp(a, b, .025f), ray);
                            inside = binder.Ray(Vector3.Lerp(a, b, .025f), -ray);
                            upperInside = binder.Ray(Vector3.Lerp(a, b, .24f), -ray);
                        }
                    }
                }
                var pin = inner ? (twoHands ? upperInside : inside) : outside;
                if (pin != null) return pin.Position();
                return Vector3.Lerp(leg.ankle.position, leg.shin.position, inner && twoHands ? .24f : .025f)
                    + outward * (inner ? -.1f : .1f);
            }
        }

        internal Vector3 PassengerGrip(bool leftSide, bool twoHands)
        {
            var loss = LostParts & PlayerCondition.Legs;
            if (loss == PlayerCondition.Legs) return Waist(leftSide);
            bool left = loss == BodyPart.None ? leftSide : loss == BodyPart.RightLeg;
            bool inner = left != leftSide;
            var skin = poseWardrobe.segments[left ? 0 : 1];
            return left ? leftCalf.Contact(skin, leftLeg, -transform.right, inner, twoHands)
                        : rightCalf.Contact(skin, rightLeg, transform.right, inner, twoHands);
        }

        internal void HangFromRider(Vector3 left, Vector3 right, float trail)
        {
            platformArms.HangFromRider(LostParts, left, right);
            // The feet lag the shoulders as the bar reverses.
            if ((LostParts & BodyPart.LeftLeg) == 0) Trail(leftLeg, 1f);
            if ((LostParts & BodyPart.RightLeg) == 0) Trail(rightLeg, -1f);

            void Trail(SupportLeg leg, float side)
            {
                var axis = transform.right;
                float bend = 15f + Mathf.Abs(trail) * 19f + side * 5f;
                leg.thigh.rotation = Quaternion.AngleAxis(9f * trail - bend * .46f, axis) * leg.thigh.rotation;
                leg.shin.rotation = Quaternion.AngleAxis(bend, axis) * leg.shin.rotation;
            }
        }
    }

    internal sealed partial class FixedPerformerPlatformArms
    {
        internal void HangFromRider(BodyPart loss, Vector3 leftSite, Vector3 rightSite)
        {
            bool useLeft = left.Ready && (loss & BodyPart.LeftArm) == 0;
            bool useRight = right.Ready && (loss & BodyPart.RightArm) == 0;
            if (!useLeft && !useRight) return;
            var middle = useLeft && useRight ? (leftSite + rightSite) * .5f : useLeft ? leftSite : rightSite;
            var shoulders = useLeft && useRight ? (left.upper.position + right.upper.position) * .5f :
                useLeft ? left.upper.position : right.upper.position;
            // Let the shoulders hang behind the boots with a slight bend in the elbows.
            var forward = Vector3.ProjectOnPlane(root.forward, Vector3.up).normalized;
            var lateral = Vector3.Cross(Vector3.up, forward);
            root.position += middle - shoulders - forward * .18f;
            // A single hand wraps around the outside of its support. Keep the
            // shoulder on the torso side, including when the two riders face apart.
            if (useLeft != useRight)
                root.position += lateral * (useLeft ? .16f : -.16f);
            float drop = float.PositiveInfinity;
            if (useLeft) Prepare(left, leftSite);
            if (useRight) Prepare(right, rightSite);
            root.position -= Vector3.up * drop;
            if (useLeft) Hold(left, leftSite, 2);
            if (useRight) Hold(right, rightSite, 3);

            void Prepare(Arm arm, Vector3 target)
            {
                var side = arm.left ? -lateral : lateral;
                var along = (Vector3.up + forward * .25f).normalized;
                if (fingers && fingers.joints.Length == 30)
                {
                    arm.FaceAnatomicalPalm(fingers, along, -side);
                    int start = arm.left ? 0 : 15;
                    for (int i = start; i < start + 15; i++)
                    {
                        var joint = fingers.joints[i];
                        if (joint.bone) joint.bone.localRotation = joint.open *
                            Quaternion.AngleAxis(joint.limit * .42f, joint.axis);
                    }
                }
                else arm.FacePalm(along, -side);
                var wrist = target - (HumanoidPlayerPresentation.Palm(animator, arm.left) - arm.hand.position);
                Vector3 toHand = wrist - arm.upper.position;
                float reach = arm.Length * .982f;
                float vertical = Mathf.Sqrt(Mathf.Max(0f, reach * reach - Vector3.ProjectOnPlane(toHand, Vector3.up).sqrMagnitude));
                drop = Mathf.Min(drop, vertical - toHand.y);
            }

            void Hold(Arm arm, Vector3 target, int segment)
            {
                var pole = (arm.left ? -lateral : lateral) - forward * .65f;
                if (!arm.PlantPalm(wardrobe.segments[segment], target, pole))
                    arm.ReachPalm(target, pole);
            }
        }
    }
}

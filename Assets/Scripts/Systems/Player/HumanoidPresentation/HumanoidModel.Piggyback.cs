using CurtainCall.Tightrope;
using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidPlayerPresentation
    {
        HumanoidPlayerPresentation lastCarrier;
        int supportedFrame = -2;
        float releasedAt = float.NegativeInfinity;

        internal void RestOnCarrier(HumanoidPlayerPresentation carrier, bool loaded, float height)
        {
            if (!CanPoseWith(carrier)) return;
            lastCarrier = carrier;
            releasedAt = float.NegativeInfinity;
            supportedFrame = Time.frameCount;
            model.RideStack(carrier.Model, transform, loaded, carrier.CanSteadyPassenger, height, false);
        }

        // A directional jump removes the link immediately. Finish the push with the
        // previous partner, after their own supports have been solved this frame.
        internal void FinishStackLaunch(PiggybackSystem stack)
        {
            if (!lastCarrier) return;
            if (supportedFrame == Time.frameCount - 1) releasedAt = Time.time;
            if (!CanPoseWith(lastCarrier) || !network || !network.IsAirborne || network.CurrentJump == JumpKind.Fall ||
                !lastCarrier.network || stack.GetAbove(lastCarrier.network))
            {
                lastCarrier = null;
                releasedAt = float.NegativeInfinity;
                return;
            }
            if (Time.time - releasedAt > .5f)
            {
                lastCarrier = null;
                return;
            }
            model.RideStack(lastCarrier.Model, transform, false, lastCarrier.CanSteadyPassenger, 0f, true);
        }

        bool CanPoseWith(HumanoidPlayerPresentation carrier) =>
            isActiveAndEnabled && model && carrier.Model && !IsHanging && carryMotion == null &&
            (itemLayerState == null || condition.LostLegCount != 2) && rescueExit <= 0f &&
            (balance == null || !balance.HasFallen);

        // A crawling carrier already needs its hands against the ground or rope.
        bool CanSteadyPassenger => (condition.LostLegCount < 2 || ridingStack) &&
            !IsHanging && shownItem == null && itemLayerState == null && carryMotion == null &&
            rescueExit <= 0f && catchArmFrame != Time.frameCount;
    }

    public sealed partial class HumanoidModel
    {
        FixedPerformerSurfacePin crown, rearCrown, leftWaist, rightWaist;
        Mesh supportMesh;
        BodyPart boundArms;
        HumanoidModel carrierModel;
        int rideFrame = -2;
        BodyPart rideLoss;
        float landedAt, passengerWeight, takeoffAt, previousHeight;
        bool inStackJump, returning;

        internal bool CanRideStack => platformArms != null && hips && spine && Animator.isActiveAndEnabled &&
            Animator.isInitialized && !PlayerCondition.IsAllLimbsLost(LostParts);

        void BindStackContacts()
        {
            // Losing an arm swaps the shoulder bones in the costume's skin palette.
            var arms = LostParts & PlayerCondition.Arms;
            if (poseWardrobe.torso is not SkinnedMeshRenderer skin ||
                (skin.sharedMesh == supportMesh && boundArms == arms)) return;
            supportMesh = skin.sharedMesh;
            boundArms = arms;
            crown = rearCrown = leftWaist = rightWaist = null;
            if (!supportMesh || !supportMesh.isReadable) return;
            var bones = skin.bones;
            var bind = supportMesh.bindposes;
            var up = skin.transform.InverseTransformVector(transform.up);
            var binder = new FixedPerformerSurfacePin.Binder(skin);
            int index = System.Array.IndexOf(bones, Animator.GetBoneTransform(HumanBodyBones.Head));
            if (index >= 0)
            {
                var origin = bind[index].inverse.MultiplyPoint3x4(Vector3.zero);
                crown = binder.Ray(origin, up);
                rearCrown = binder.Ray(origin, up - skin.transform.InverseTransformVector(transform.forward));
            }
            int pelvis = System.Array.IndexOf(bones, hips);
            if (pelvis >= 0)
            {
                var origin = bind[pelvis].inverse.MultiplyPoint3x4(Vector3.zero);
                var side = skin.transform.InverseTransformVector(transform.right);
                leftWaist = binder.Ray(origin, -side);
                rightWaist = binder.Ray(origin, side);
            }
        }

        Vector3 Crown()
        {
            BindStackContacts();
            var head = Animator.GetBoneTransform(HumanBodyBones.Head);
            if (crown == null) return head.position + transform.up * Vector3.Distance(head.position, spine.position) * .5f;
            var top = crown.Position();
            if (rearCrown == null) return top;
            // As the carrier folds into a crawl, roll the contact onto the back of the head.
            var rear = rearCrown.Position();
            float arc = Vector3.Distance(rear, top);
            return Vector3.Lerp(top, rear, Mathf.InverseLerp(-.20f * arc, .20f * arc, rear.y - top.y));
        }

        internal Vector3 Waist(bool left)
        {
            BindStackContacts();
            var pin = left ? leftWaist : rightWaist;
            if (pin != null) return pin.Position();
            var thigh = left ? leftLeg.thigh : rightLeg.thigh;
            return hips.position + (thigh.position - hips.position) * 1.7f;
        }

        static float Ease(float from, float to, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

        internal void RideStack(HumanoidModel carrier, Transform actor, bool loaded, bool canSteady,
            float height, bool departing)
        {
            if (!CanRideStack || !carrier.CanRideStack) return;
            bool fresh = rideFrame != Time.frameCount - 1 || carrierModel != carrier || rideLoss != LostParts;
            if (fresh)
            {
                landedAt = Time.time;
                passengerWeight = previousHeight = 0f;
                inStackJump = returning = false;
            }
            carrierModel = carrier;
            rideFrame = Time.frameCount;
            rideLoss = LostParts;
            passengerWeight = Mathf.MoveTowards(passengerWeight, loaded ? 1f : 0f, Time.deltaTime * 5f);

            bool jumping = departing || height > 0f;
            if (jumping && !inStackJump)
            {
                // A replica may first be visible after it has already left the carrier.
                takeoffAt = Time.time - (fresh && height > .35f ? .35f : Time.deltaTime);
                returning = false;
            }
            if (inStackJump && !jumping) landedAt = Time.time;
            if (!departing && height < previousHeight) returning = true;
            previousHeight = height;
            inStackJump = jumping;

            // Only the visible pose anticipates the push. The mover and replicated hop
            // height keep their original trajectory, even for a short, obstructed jump.
            float age = Time.time - landedAt;
            float elapsed = Time.time - takeoffAt;
            float launch = jumping ? Ease(.055f, .35f, elapsed) : 0f;
            float dip = jumping ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / .15f)) : 0f;
            float flight = returning ? Ease(.05f, 1.25f, height) : launch;
            float impact = jumping ? 0f : Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / .32f));
            float compression = .045f * passengerWeight + .15f * impact + .14f * dip + .012f * Mathf.Sin(age * 2.8f);
            bool seated = (LostParts & PlayerCondition.Legs) == PlayerCondition.Legs;
            if (jumping || (returning && age < .36f))
            {
                float look = jumping ? Ease(0f, .24f, elapsed) * (returning ? Ease(.1f, 1.45f, height) : 1f) : 0f;
                if (departing) look *= 1f - Ease(.23f, .48f, elapsed);
                carrier.BraceForRider(dip, impact, look);
            }

            var center = carrier.Crown();
            var airborneHips = hips.position;
            var airborneRotation = hips.rotation;
            float travel = height * (returning ? Mathf.Lerp(.58f, 1f, Ease(0f, .7f, height)) : launch);
            var forward = actor.forward;
            var lean = Vector3.ProjectOnPlane(transform.up, Vector3.up);
            bool pair = (LostParts & PlayerCondition.Legs) == 0;
            // The injury idle already leans over the surviving leg. Aim the actual
            // pelvis-to-head line so that left and right corrections are symmetric.
            var head = Animator.GetBoneTransform(HumanBodyBones.Head);
            float tilt = seated ? .68f : .88f;
            var upright = Vector3.up + lean * tilt + forward * (.055f + .48f * compression);
            hips.rotation = Quaternion.FromToRotation(head.position - hips.position, upright) * hips.rotation;
            if (seated)
            {
                hips.position = center + Vector3.up * (LegLength(leftLeg) * (.125f - compression * .09f) + travel);
            }
            else
            {
                StandOnCrown(center + Vector3.up * travel, forward, lean, pair, compression, flight);
            }

            if (departing)
                hips.position = Vector3.Lerp(hips.position, airborneHips, launch);
            hips.rotation = Quaternion.Slerp(hips.rotation, airborneRotation, flight);
            if (!seated || !canSteady) return;
            float grip = returning ? 1f - Ease(.45f, 1.8f, height) :
                jumping ? 1f - Ease(.15f, .49f, elapsed) : Ease(0f, .18f, age);
            if (grip > 0f) carrier.platformArms.SteadyWaist(this, carrier.LostParts, grip);
        }

        void BraceForRider(float dip, float impact, float look)
        {
            var forward = transform.forward;
            var head = Animator.GetBoneTransform(HumanBodyBones.Head);
            var right = Vector3.Cross(Vector3.up, forward);
            head.rotation = Quaternion.AngleAxis(-14f * look, right) * head.rotation;
            float load = .14f * dip + .16f * impact;
            if (load <= 0f) return;
            if ((LostParts & PlayerCondition.Legs) == PlayerCondition.Legs)
            {
                spine.rotation = Quaternion.AngleAxis(36f * load, right) * spine.rotation;
                return;
            }
            // Preserve both solved ankle poses, including a carrier standing on a rope.
            leftShoe.ankleTarget = leftLeg.ankle.position;
            leftShoe.rotation = leftLeg.ankle.rotation;
            rightShoe.ankleTarget = rightLeg.ankle.position;
            rightShoe.rotation = rightLeg.ankle.rotation;
            hips.position -= Vector3.up * (load * LegLength(leftLeg));
            if ((LostParts & BodyPart.LeftLeg) == 0) PlaceRopeShoe(leftLeg, leftShoe, forward);
            if ((LostParts & BodyPart.RightLeg) == 0) PlaceRopeShoe(rightLeg, rightShoe, forward);
        }

        void StandOnCrown(Vector3 center, Vector3 forward, Vector3 lean, bool pair, float compression, float flight)
        {
            bool left = (LostParts & BodyPart.LeftLeg) == 0 && Sole(leftShoe, 0) != null;
            bool right = (LostParts & BodyPart.RightLeg) == 0 && Sole(rightShoe, 1) != null;
            if (!left && !right) return;

            // A single boot takes the center. With both feet, stagger them slightly
            // and compress the knees under load rather than walking in midair.
            var support = left ? leftLeg : rightLeg;
            float length = LegLength(support);
            var lateral = Vector3.Cross(Vector3.up, forward);
            float stance = pair ? .178f : 0f;
            var offset = length * stance * (lateral - .32f * forward);
            var axis = pair ? (leftLeg.thigh.position + rightLeg.thigh.position) * .5f : support.thigh.position;
            var shift = Vector3.ProjectOnPlane(hips.position - axis, Vector3.up);
            hips.position = center + .36f * shift + length * (.51f * lean - .15f * forward);
            float height = float.PositiveInfinity;
            if (left) Prepare(leftLeg, leftShoe, center - offset);
            if (right) Prepare(rightLeg, rightShoe, center + offset);
            hips.position += Vector3.up * height;
            if (left) Plant(leftLeg, leftShoe);
            if (right) Plant(rightLeg, rightShoe);

            void Plant(SupportLeg leg, RopeShoe shoe)
            {
                var thigh = leg.thigh.localRotation;
                var knee = leg.shin.localRotation;
                var ankle = leg.ankle.localRotation;
                PlaceRopeShoe(leg, shoe, forward);
                if (flight <= 0f) return;
                leg.thigh.localRotation = Quaternion.Slerp(leg.thigh.localRotation, thigh, flight);
                leg.shin.localRotation = Quaternion.Slerp(leg.shin.localRotation, knee, flight);
                leg.ankle.localRotation = Quaternion.Slerp(leg.ankle.localRotation, ankle, flight);
            }

            void Prepare(SupportLeg leg, RopeShoe shoe, Vector3 station)
            {
                shoe.rotation = Quaternion.LookRotation(forward, Vector3.up) * leg.neutralRotation;
                leg.ankle.rotation = shoe.rotation;
                // The two soles straddle the curved crown, just below its highest point.
                if (pair) station -= Vector3.up * (.023f * length);
                shoe.ankleTarget = station + leg.ankle.position - shoe.sole.Position();
                var delta = leg.thigh.position - shoe.ankleTarget;
                float reach = LegLength(leg) * ((pair ? .89f : .86f) - compression);
                float vertical = Mathf.Sqrt(Mathf.Max(0f, reach * reach - Vector3.ProjectOnPlane(delta, Vector3.up).sqrMagnitude));
                height = Mathf.Min(height, vertical - delta.y);
            }
        }
    }

    internal sealed partial class FixedPerformerPlatformArms
    {
        internal void SteadyWaist(HumanoidModel passenger, BodyPart loss, float weight)
        {
            var leftWaist = passenger.Waist(true);
            var rightWaist = passenger.Waist(false);
            var waistAxis = (rightWaist - leftWaist).normalized;
            if ((loss & BodyPart.LeftArm) == 0 && left.Ready) Lift(left, 2);
            if ((loss & BodyPart.RightArm) == 0 && right.Ready) Lift(right, 3);

            void Lift(Arm arm, int segment)
            {
                var initial = arm.Read();
                var shoulderSide = arm.left ? -root.right : root.right;
                bool leftSide = Vector3.Dot(shoulderSide, waistAxis) < 0f;
                var target = leftSide ? leftWaist : rightWaist;
                var outward = leftSide ? -waistAxis : waistAxis;
                var along = Vector3.ProjectOnPlane(Vector3.up + root.forward * .26f, outward).normalized;
                var pole = shoulderSide + root.forward * .48f;
                if (fingers && fingers.joints.Length == 30)
                {
                    arm.FaceAnatomicalPalm(fingers, along, -outward);
                    int first = arm.left ? 0 : 15;
                    for (int i = first; i < first + 15; ++i)
                    {
                        var joint = fingers.joints[i];
                        if (joint.bone) joint.bone.localRotation =
                            joint.open * Quaternion.AngleAxis(joint.limit * .31f, joint.axis);
                    }
                }
                else arm.FacePalm(along, -outward);
                if (!arm.PlantPalm(wardrobe.segments[segment], target, pole))
                    arm.ReachPalm(target + outward * (.06f * arm.Length), pole);
                arm.AlignSleeve(wardrobe.segments[segment], root.forward);
                arm.BlendFrom(initial, weight);
            }
        }
    }
}

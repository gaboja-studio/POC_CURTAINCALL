using CurtainCall.Tightrope;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidPlayerPresentation
    {
        TightropeHangBook.Hang rescueHang;
        HumanoidPlayerPresentation rescuePartner;
        bool rescueReceiver, wasRescuer;
        string rescueMotion;
        float rescueExit;
        Vector3 rescueLastOffset;
        public string RescueMotion => rescueMotion;

        void ResetRescueMotion()
        {
            rescueHang=null;rescuePartner=null;rescueMotion=null;wasRescuer=false;rescueExit=0;rescueLastOffset=Vector3.zero;
        }

        bool PresentRopeRescue()
        {
            rescueHang=null;
            var hangs=TightropeHangSystem.Current;
            if(network!=null && network.IsSpawned && network.State==PlayerState.Normal && hangs!=null)
            {
                if (hangs.IsRescuing(network) && TightropeHangSystem.RescueDeviceOccupied(network))
                { ResetRescueMotion(); return false; }
                foreach(var h in hangs.Hangs)
                    if(h.IsPulling && (h.Id==network.OwnerClientId || h.Rescuer==network.OwnerClientId))
                    {
                        rescueReceiver = h.Id == network.OwnerClientId;
                        ulong partnerId = rescueReceiver ? h.Rescuer : h.Id;
                        if (!rescuePartner || !rescuePartner.network || !rescuePartner.network.IsSpawned
                            || rescuePartner.network.OwnerClientId != partnerId)
                        {
                            rescuePartner = null;
                            foreach (var p in NetworkPlayer.All)
                                if (p && p.IsSpawned && p.OwnerClientId == partnerId)
                                { p.TryGetComponent(out rescuePartner); break; }
                        }
                        if (CanClasp && rescuePartner && rescuePartner.CanClasp
                            && !TightropeHangSystem.RescueDeviceOccupied(rescueReceiver ? rescuePartner.network : network))
                            rescueHang = h;
                        break;
                    }
            }
            if(rescueHang==null)
            {
                if(wasRescuer)rescueExit=.30f;
                wasRescuer=false;rescueMotion=null;rescuePartner=null;
                return false;
            }
            ResetCircusMotion();airborne=false;landUntil=0;
            IsHanging=rescueReceiver;rescueExit=0;wasRescuer=!rescueReceiver;
            // Standing item-pull cannot reach a teammate hanging below the rope.
            // The shared rescue clips bend the body while keeping its support planted.
            string next=CircusVariant(rescueReceiver?"RopeLift":"RopePull");
            float progress=hangs.PullProgress(rescueHang);
            model.Play(next,2f/Mathf.Max(.1f,GameSettings.Tightrope.Hang.PullSeconds));
            if(rescueMotion!=next)
            {
                model.Animator.Play(next,0,Mathf.Min(.999f,progress));
                rescueMotion=next;
            }
            // The same replicated progress drives late joiners and both roles. Avoid drift on pauses/lag.
            var state=model.Animator.GetCurrentAnimatorStateInfo(0);
            if(state.IsName(next)&&Mathf.Abs(state.normalizedTime-progress)>.12f)
                model.Animator.Play(next,0,Mathf.Min(.999f,progress));
            return true;
        }

        bool CanClasp => isActiveAndEnabled && network && network.State == PlayerState.Normal
            && condition && condition.ArmCount > 0 && model && model.Animator
            && model.Animator.isActiveAndEnabled && model.Animator.isInitialized && model.Animator.isHuman;

        bool ApplyRescueAlignment()
        {
            if (!model || !model.Animator || !model.Animator.isActiveAndEnabled || !model.Animator.isHuman
                || condition.AllLimbsLost) return false;
            if(rescueHang==null)
            {
                if(rescueExit<=0 || IsHanging || (network!=null && network.State!=PlayerState.Normal))return false;
                var root=model.transform;var before=root.localPosition;
                root.localPosition+=rescueLastOffset*Mathf.SmoothStep(0,1,rescueExit/.30f);
                alignedModel=root;alignmentOffset=root.localPosition-before;
                rescueExit=Mathf.Max(0,rescueExit-Time.deltaTime);return true;
            }
            var hangs = TightropeHangSystem.Current;
            if (!hangs || !CanClasp || !rescuePartner || !rescuePartner.CanClasp
                || rescuePartner.rescuePartner != this || rescuePartner.rescueHang == null
                || rescuePartner.rescueHang.Id != rescueHang.Id || rescuePartner.rescueHang.Rescuer != rescueHang.Rescuer)
                return false;
            // Both animators have sampled. Only the helper writes the two models. Each
            // presenter restores its own root in Update, irrespective of LateUpdate order.
            if (rescueReceiver) return true;

            var helperLeft = new RescueHand(this, true);
            var helperRight = new RescueHand(this, false);
            var receiverLeft = new RescueHand(rescuePartner, true);
            var receiverRight = new RescueHand(rescuePartner, false);
            if ((!helperLeft.Valid && !helperRight.Valid) || (!receiverLeft.Valid && !receiverRight.Valid))
                return false;

            bool two = helperLeft.Valid && helperRight.Valid && receiverLeft.Valid && receiverRight.Valid;
            var helper = helperLeft.Valid && (receiverRight.Valid || !helperRight.Valid) ? helperLeft : helperRight;
            var receiver = (helper.Left && receiverRight.Valid) || !receiverLeft.Valid ? receiverRight : receiverLeft;
            Vector3 grip = hangs.GripPoint(rescueHang);
            Vector3 forward = Vector3.ProjectOnPlane(grip - transform.position, Vector3.up);
            if (forward.sqrMagnitude < .001f) forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < .0001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            var helperRoot = model.transform;
            var receiverRoot = rescuePartner.model.transform;
            Vector3 helperBefore = helperRoot.localPosition, receiverBefore = receiverRoot.localPosition;
            FaceRescuePartner(right);
            rescuePartner.FaceRescuePartner(-right);
            float pull = hangs.PullProgress(rescueHang);
            float progress = Mathf.SmoothStep(0f, 1f, pull);
            float landing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.36f, .98f, pull));
            helperRoot.position += Vector3.ProjectOnPlane(grip - forward * .30f - helperRoot.position, Vector3.up);
            Vector3 center = grip + Vector3.up * (.12f + .65f * progress);
            Vector3 landingShift = default, ropeSide = right;
            if (landing > 0f)
            {
                var course = TightropeCourse.Current;
                Vector3 landingPoint = grip;
                if (course)
                {
                    var lane = course.GetLanePosition(rescueHang.Lane, 1f) - course.GetLanePosition(rescueHang.Lane, 0f);
                    if (course.TryGetGripGeometry(rescueHang.Lane, rescueHang.Distance, out var rope, out var station))
                    {
                        lane = rope.Axis;
                        Vector3 top = Vector3.ProjectOnPlane(Vector3.up, lane).normalized;
                        landingPoint = station + top * rope.RadiusAt(station, top);
                    }
                    var side = Vector3.Cross(Vector3.up, lane).normalized;
                    if (side.sqrMagnitude > .5f) ropeSide = Vector3.Dot(side, right) < 0f ? -side : side;
                }
                if ((rescuePartner.condition.LostParts & BodyPart.RightLeg) != 0) ropeSide = -ropeSide;
                bool leadLeft = Vector3.Dot(ropeSide, right) < 0f;
                landingShift = landingPoint - rescuePartner.model.RescueLandingSupport(leadLeft);
                // Hand over at chest level, within reach of the receiver's grounded
                // shoulder. A seated helper can still give a lower underhand grip.
                float landedShoulder = receiver.Shoulder.y + landingShift.y;
                float finishHeight = Mathf.Clamp(helper.Shoulder.y, landedShoulder - .5f * receiver.Length,
                    landedShoulder + .5f * receiver.Length);
                center.y = Mathf.Lerp(center.y, finishHeight, landing);
                center -= forward * (.22f * helper.Length * landing);
            }
            float span = two ? .5f * Vector3.Dot(helperRight.Shoulder - helperLeft.Shoulder, right) : 0f;
            Vector3 along = Vector3.Slerp((.48f * forward - Vector3.up).normalized,
                (forward + .25f * Vector3.up).normalized, landing);
            Vector3 normal = Vector3.Cross(along, right).normalized;
            var first = SeatHelperHand(helper, receiver, center - right * span, along, normal, right, out var firstTarget);
            Vector3 secondTarget = default;
            var second = two
                ? SeatHelperHand(helperRight, receiverLeft, center + right * span, along, normal, right, out secondTarget)
                : default;

            // In translation space each wrist has a sphere of feasible visual-root
            // offsets. Start between their centers, then lower the receiver under load
            // until the first supporting arm reaches its working extension.
            Vector3 shift = two ? Vector3.Lerp(first.position, second.position,
                first.radius / (first.radius + second.radius)) : first.position;
            Vector3 down = (.48f * forward + Vector3.down).normalized;
            float drop = ReachAlong(first, shift, down);
            if (two) drop = Mathf.Min(drop, ReachAlong(second, shift, down));
            Vector3 loadOffset = down * drop;
            if (landing > 0f)
            {
                // Swing the body around the rope, clear the leading shoe and ease
                // it down. Keep both palms seated throughout the weight transfer.
                float arc = 4f * landing * (1f - landing);
                Vector3 offset = Vector3.Lerp(loadOffset, landingShift - shift, landing)
                    + arc * receiver.Length * (.44f * ropeSide + .23f * forward + .20f * Vector3.up);
                float distance = offset.magnitude;
                if (distance > .0001f)
                {
                    Vector3 direction = offset / distance;
                    float reach = ReachAlong(first, shift, direction);
                    if (two) reach = Mathf.Min(reach, ReachAlong(second, shift, direction));
                    offset = direction * Mathf.Min(distance, reach);
                }
                loadOffset = offset;
            }
            receiverRoot.position += shift + loadOffset;
            receiver.Reach(firstTarget, -right);
            if (two) receiverLeft.Reach(secondTarget, -right);

            alignmentOffset = helperRoot.localPosition - helperBefore;
            rescueLastOffset = alignmentOffset;
            rescuePartner.alignmentOffset = receiverRoot.localPosition - receiverBefore;
            return true;
        }

        void FaceRescuePartner(Vector3 right)
        {
            var root = model.transform;
            var a = model.Animator;
            var leftArm = a.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var rightArm = a.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Vector3 across = leftArm && rightArm ? rightArm.position - leftArm.position : a.bodyRotation * Vector3.right;
            alignedModel = root;
            alignmentRotation = root.localRotation;
            rotationAligned = true;
            root.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.ProjectOnPlane(across, Vector3.up),
                right, Vector3.up), Vector3.up) * root.rotation;
        }

        static BoundingSphere SeatHelperHand(RescueHand helper, RescueHand receiver, Vector3 site,
            Vector3 along, Vector3 normal, Vector3 right, out Vector3 receiverTarget)
        {
            helper.Orient(along, normal);
            // Let the fingers pass diagonally around the opposite palm.
            receiver.Orient(Quaternion.AngleAxis(helper.Left ? 12f : -12f, normal) * -along, -normal);
            helper.Reach(site - normal * helper.PadDepth, right);
            // Use the posed glove, including any reach clamp on the grounded helper.
            receiverTarget = helper.Center + normal * (helper.PadDepth + receiver.PadDepth);
            return receiver.ReachSphere(receiverTarget);
        }

        static float ReachAlong(BoundingSphere sphere, Vector3 origin, Vector3 direction)
        {
            Vector3 delta = origin - sphere.position;
            float along = Vector3.Dot(delta, direction);
            return Mathf.Max(0f, -along + Mathf.Sqrt(Mathf.Max(0f,
                along * along + sphere.radius * sphere.radius - delta.sqrMagnitude)));
        }

        readonly struct RescueHand
        {
            readonly HumanoidPlayerPresentation view;
            readonly Transform wrist, middle, upper, lower;
            public readonly bool Left;
            public bool Valid => upper && lower && wrist && Length > .001f;
            public Vector3 Shoulder => upper.position;
            public Vector3 Center => Palm(view.model.Animator, Left);
            public float Length => Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, wrist.position);
            public float PadDepth => middle ? .16f * Vector3.Distance(wrist.position, middle.position) : 0f;

            public RescueHand(HumanoidPlayerPresentation view, bool left)
            {
                this.view = view;
                Left = left;
                var a = view.model.Animator;
                wrist = (view.condition.LostParts & (left ? BodyPart.LeftArm : BodyPart.RightArm)) == 0
                    ? a.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand) : null;
                upper = a.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                lower = a.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                middle = a.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            }

            public BoundingSphere ReachSphere(Vector3 palmTarget) =>
                new BoundingSphere(palmTarget - (Center - wrist.position) - Shoulder, .94f * Length);

            public void Reach(Vector3 target, Vector3 right)
            {
                var sphere = ReachSphere(target);
                target += Vector3.ClampMagnitude(sphere.position, sphere.radius) - sphere.position;
                var forward = Vector3.Cross(right, Vector3.up);
                AlignArmToContact(view.model.Animator, Left, target, (Left ? -right : right) - .45f * forward);
            }

            public void Orient(Vector3 along, Vector3 normal)
            {
                if (!middle) return;
                var a = view.model.Animator;
                var index = a.GetBoneTransform(Left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
                var little = a.GetBoneTransform(Left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
                Vector3 distal = middle.position - wrist.position;
                Vector3 pad = index && little ? Vector3.Cross(index.position - little.position, distal)
                    * (Left ? 1f : -1f) : Vector3.zero;
                var rig = view.fingerRig;
                if (rig && rig.joints.Length == 30)
                {
                    int start = Left ? 0 : 15;
                    var hinge = rig.joints[start + 6];
                    if (hinge.bone == middle)
                        pad = middle.parent.rotation * hinge.open * Vector3.Cross(hinge.axis, rig.joints[start + 7].bindPosition);
                    for (int i = 0; i < 15; ++i)
                    {
                        var joint = rig.joints[start + i];
                        if (joint.bone) joint.bone.localRotation = joint.open *
                            Quaternion.AngleAxis(joint.limit * (i < 3 ? .36f : .54f), joint.axis);
                    }
                }
                if (distal.sqrMagnitude < 1e-10f || Vector3.Cross(pad.normalized, distal.normalized).sqrMagnitude < .001f) return;
                wrist.rotation = Quaternion.LookRotation(along, normal)
                    * Quaternion.Inverse(Quaternion.LookRotation(distal, pad)) * wrist.rotation;
            }
        }
    }
}

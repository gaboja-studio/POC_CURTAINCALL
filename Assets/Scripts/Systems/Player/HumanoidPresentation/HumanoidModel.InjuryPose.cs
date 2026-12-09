using CurtainCall.CharacterArt;
using UnityEngine;

namespace CurtainCall.Player
{
    public sealed partial class HumanoidModel
    {
        enum SupportMotion { None, Balance, Crouch, Walk, CrouchWalk, Run, Hang }

        static readonly int Idle = UnityEngine.Animator.StringToHash("Idle");
        static readonly int Crouch = UnityEngine.Animator.StringToHash("Crouch");
        static readonly int Walk = UnityEngine.Animator.StringToHash("Walk");
        static readonly int CrouchWalk = UnityEngine.Animator.StringToHash("CrouchWalk");
        static readonly int Run = UnityEngine.Animator.StringToHash("Run");
        static readonly int Tightrope = UnityEngine.Animator.StringToHash("Tightrope");
        static readonly int Hanging = UnityEngine.Animator.StringToHash("Hanging");
        static readonly int RopeHang = UnityEngine.Animator.StringToHash("RopeHang");
        static readonly int RopeHang1 = UnityEngine.Animator.StringToHash("RopeHang_Cut1");
        static readonly int RopeHang2 = UnityEngine.Animator.StringToHash("RopeHang_Cut2");
        static readonly int RopeHang3 = UnityEngine.Animator.StringToHash("RopeHang_Cut3");

        // Keep the neutral ankle height and orientation for each avatar. A penguin boot and a
        // seal flipper have different sole-to-ankle offsets. Capture before locomotion is sampled.
        struct SupportLeg
        {
            public Transform thigh, shin, ankle;
            public Vector3 neutralFoot;
            public Quaternion neutralRotation;
        }
        SupportLeg leftLeg, rightLeg;
        Transform hips, spine;
        PerformerWardrobe poseWardrobe;
        float gripHeight;
        int directSampleFrame = -1;
        // Local bone transforms survive removal of the mount's temporary world alignment.
        struct CutBone
        {
            public Transform bone;
            public Vector3 position;
            public Quaternion rotation;
        }
        CutBone[] cutPose;
        SupportMotion cutMotion;
        float cutAt, gaitOrigin, lastGaitPhase;
        SupportMotion gaitMotion;
        Vector3 catchFoot;
        Quaternion catchRotation;
        int intactGaitFrame = -2;
        Pose lastLeftFoot, lastRightFoot;
        Vector3 gaitRoot, gaitDisplacement, catchOrigin, catchDirection;
        bool mountedHang, twoHandPose;
        internal bool HasHangCut => cutMotion == SupportMotion.Hang;
        internal float CutAge => Mathf.Max(0f, Time.time - cutAt);
        internal const float HangSettle = .84f;

        void SaveCutPose()
        {
            if (cutPose == null)
            {
                cutPose = new CutBone[(int)HumanBodyBones.LastBone];
                for (int i = 0; i < cutPose.Length; i++)
                    cutPose[i].bone = Animator.GetBoneTransform((HumanBodyBones)i);
            }
            for (int i = 0; i < cutPose.Length; i++)
            {
                ref var entry = ref cutPose[i];
                if (!entry.bone) continue;
                entry.position = entry.bone.localPosition;
                entry.rotation = entry.bone.localRotation;
            }
        }

        void BlendFromCut(float weight)
        {
            foreach (var entry in cutPose)
            {
                if (!entry.bone) continue;
                entry.bone.SetLocalPositionAndRotation(
                    Vector3.Lerp(entry.position, entry.bone.localPosition, weight),
                    Quaternion.Slerp(entry.rotation, entry.bone.localRotation, weight));
            }
        }

        internal void RecordHangPose(bool bothHands)
        {
            mountedHang = true;
            twoHandPose = bothHands;
            if (bothHands) SaveCutPose(); // After the final palm IK on the mounted player.
        }

        internal void EndMountedHang()
        {
            if (mountedHang && HasHangCut) cutMotion = SupportMotion.None;
            mountedHang = twoHandPose = false;
        }

        internal void ResetCutPose()
        {
            EndMountedHang();
            platformArms?.ReleaseCrawl();
            intactGaitFrame = -2;
            cutMotion = gaitMotion = SupportMotion.None;
        }

        void CaptureCut(BodyPart previous, BodyPart current, bool live)
        {
            BodyPart arms = current & PlayerCondition.Arms, legs = current & PlayerCondition.Legs;
            if (!live || (HasHangCut ? ((previous ^ current) & PlayerCondition.Arms) != 0
                                     : ((previous ^ current) & PlayerCondition.Legs) != 0))
                cutMotion = gaitMotion = SupportMotion.None;
            BodyPart added = current & ~previous;
            if (!live || added == BodyPart.None || !Animator || !Animator.isActiveAndEnabled ||
                !Animator.isInitialized || !Animator.isHuman) return;

            var state = Animator.IsInTransition(0) ? Animator.GetNextAnimatorStateInfo(0) : Animator.GetCurrentAnimatorStateInfo(0);
            var motion = SupportFor(state.shortNameHash);
            if ((mountedHang || motion == SupportMotion.Hang) && (added & PlayerCondition.Arms) != 0 &&
                (arms == BodyPart.LeftArm || arms == BodyPart.RightArm))
            {
                if (!twoHandPose) SaveCutPose();
                cutMotion = SupportMotion.Hang;
                gaitMotion = SupportMotion.None;
            }
            else if (!mountedHang && (state.shortNameHash == Walk || state.shortNameHash == Run) &&
                     (added & PlayerCondition.Legs) != 0 && (legs == BodyPart.LeftLeg || legs == BodyPart.RightLeg))
            {
                var foot = legs == BodyPart.LeftLeg ? rightLeg.ankle : leftLeg.ankle;
                if (!foot) return;
                SaveCutPose();
                // A mover can already have advanced this frame before Changed fires.
                bool recent = intactGaitFrame >= Time.frameCount - 1;
                Pose contact = recent ? (legs == BodyPart.LeftLeg ? lastRightFoot : lastLeftFoot)
                                      : new Pose(foot.position, foot.rotation);
                catchFoot = contact.position;
                catchRotation = contact.rotation;
                catchOrigin = recent ? gaitRoot : transform.position;
                catchDirection = recent && gaitDisplacement.sqrMagnitude > .000001f ? gaitDisplacement.normalized : transform.forward;
                intactGaitFrame = -2;
                gaitOrigin = state.normalizedTime;
                lastGaitPhase = 0f;
                cutMotion = gaitMotion = motion;
            }
            else return;
            cutAt = Time.time;
        }

        static float Ramp(float start, float end, float time) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, time));

        void CaptureInjuryRig()
        {
            if (!Animator || !Animator.avatar || !Animator.avatar.isValid || !Animator.isHuman) return;
            hips = Animator.GetBoneTransform(HumanBodyBones.Hips);
            spine = Animator.GetBoneTransform(HumanBodyBones.Spine);
            leftLeg = CaptureLeg(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            rightLeg = CaptureLeg(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            var shoulder = Animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var elbow = Animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            var wrist = Animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (shoulder && elbow && wrist)
            {
                var a = transform.InverseTransformPoint(shoulder.position);
                var b = transform.InverseTransformPoint(elbow.position);
                var c = transform.InverseTransformPoint(wrist.position);
                gripHeight = a.y + .94f * (Vector3.Distance(a,b) + Vector3.Distance(b,c));
            }
        }

        SupportLeg CaptureLeg(HumanBodyBones thigh, HumanBodyBones shin, HumanBodyBones foot)
        {
            var ankle = Animator.GetBoneTransform(foot);
            if (!ankle) return default;
            return new SupportLeg {
                thigh = Animator.GetBoneTransform(thigh), shin = Animator.GetBoneTransform(shin), ankle = ankle,
                neutralFoot = transform.InverseTransformPoint(ankle.position),
                neutralRotation = Quaternion.Inverse(transform.rotation) * ankle.rotation
            };
        }

        static SupportMotion SupportFor(int state)
        {
            if (state == Idle) return SupportMotion.Balance;
            if (state == Crouch) return SupportMotion.Crouch;
            if (state == Walk || state == Tightrope) return SupportMotion.Walk;
            if (state == Run) return SupportMotion.Run;
            if (state == CrouchWalk) return SupportMotion.CrouchWalk;
            if (state == Hanging || state == RopeHang || state == RopeHang1 || state == RopeHang2 || state == RopeHang3)
                return SupportMotion.Hang;
            return SupportMotion.None;
        }

        /// <summary>Resolve a requested preview or player state for a grip with no surviving hand.</summary>
        public static string ResolveInjuryState(BodyPart lostParts, string baseState)
        {
            if ((lostParts & PlayerCondition.Arms) != PlayerCondition.Arms || string.IsNullOrEmpty(baseState))
                return baseState;
            if (SupportFor(UnityEngine.Animator.StringToHash(baseState)) != SupportMotion.Hang) return baseState;
            return PlayerCondition.IsAllLimbsLost(lostParts) ? "Death" : "Fall";
        }

        void LateUpdate()
        {
            // Studio tracks can change the wardrobe mask without going through a PlayerCondition.
            BodyPart loss = poseWardrobe ? poseWardrobe.LostParts : LostParts;
            if (directSampleFrame == Time.frameCount || !Animator ||
                !Animator.isActiveAndEnabled || !Animator.isInitialized)
            {
                platformArms?.ReleaseCrawl();
                return;
            }
            var state = Animator.IsInTransition(0) ? Animator.GetNextAnimatorStateInfo(0) : Animator.GetCurrentAnimatorStateInfo(0);
            if ((loss & PlayerCondition.Legs) == 0 && (state.shortNameHash == Walk || state.shortNameHash == Run)
                && leftLeg.ankle && rightLeg.ankle)
            {
                lastLeftFoot = new Pose(leftLeg.ankle.position, leftLeg.ankle.rotation);
                lastRightFoot = new Pose(rightLeg.ankle.position, rightLeg.ankle.rotation);
                gaitDisplacement = intactGaitFrame == Time.frameCount - 1
                    ? Vector3.ProjectOnPlane(transform.position - gaitRoot, transform.up) : Vector3.zero;
                gaitRoot = transform.position;
                intactGaitFrame = Time.frameCount;
            }
            PoseForSupport(loss, SupportFor(state.shortNameHash), state.normalizedTime);
            if (PlatformArmMotion) platformArms?.ApplyController(loss);
            else platformArms?.ReleaseCrawl();
        }

        /// <summary>Sample immediately after evaluating the base clip, before world grip IK or baking a skin.</summary>
        public void SampleInjuryPose(BodyPart lostParts, string baseState, float normalizedTime)
        {
            directSampleFrame = Time.frameCount;
            if (!Animator || !Animator.isActiveAndEnabled || !Animator.isInitialized || string.IsNullOrEmpty(baseState)) return;
            int state = UnityEngine.Animator.StringToHash(baseState);
            PoseForSupport(lostParts, SupportFor(state), normalizedTime);
            if (PlatformArmMotion) platformArms?.ApplySample(lostParts, state, normalizedTime);
        }

        void PoseForSupport(BodyPart lost, SupportMotion motion, float time)
        {
            if (gaitMotion != SupportMotion.None && motion != SupportMotion.Walk && motion != SupportMotion.Run)
                cutMotion = gaitMotion = SupportMotion.None;
            if (HasHangCut && motion != SupportMotion.Hang && !mountedHang) cutMotion = SupportMotion.None;
            if (lost == BodyPart.None || motion == SupportMotion.None || !float.IsFinite(time)) return;
            if (!hips) CaptureInjuryRig();
            if (!hips || !spine) return;
            float phase = Mathf.Repeat(time, 1f);
            if (motion == SupportMotion.Hang)
            {
                BodyPart arms = lost & PlayerCondition.Arms;
                if (arms == BodyPart.LeftArm || arms == BodyPart.RightArm)
                    SingleHandHang(arms == BodyPart.RightArm, phase);
                else if (arms == PlayerCondition.Arms)
                {
                    // A studio may sample the requested clip directly with Animator.Play.
                    // Evaluate the same unsupported pose that PlayState selects for the player.
                    string released = ResolveInjuryState(lost, "Hanging");
                    int hash = UnityEngine.Animator.StringToHash(released);
                    if (Animator.HasState(0, hash))
                    {
                        Animator.Play(hash, 0, phase);
                        Animator.Update(0f);
                    }
                }
                return;
            }
            BodyPart legs = lost & PlayerCondition.Legs;
            if (legs == BodyPart.LeftLeg || legs == BodyPart.RightLeg)
            {
                if (gaitMotion != SupportMotion.None)
                {
                    // Establish stance at impact. Retain the offset after recovery and across a gait crossfade.
                    if (gaitMotion != motion) gaitOrigin = time - lastGaitPhase;
                    gaitMotion = motion;
                    phase = lastGaitPhase = Mathf.Repeat(time - gaitOrigin, 1f);
                }
                // On the rope the same pose is applied with the planted shoe's phase.
                if (!footCourse || motion != SupportMotion.Walk)
                    GroundOn(legs == BodyPart.RightLeg ? leftLeg : rightLeg, motion, phase);
            }
        }

        // Change the frontal tilt while retaining the clip's forward lean and twist. Targeting
        // an angle (also while paused) avoids accumulating bone rotations between evaluations.
        void SetTorsoRoll(float degrees)
        {
            var axis = transform.InverseTransformDirection(spine.position - hips.position);
            float current = Mathf.Atan2(-axis.x, axis.y) * Mathf.Rad2Deg;
            hips.rotation = Quaternion.AngleAxis(Mathf.DeltaAngle(current, degrees), transform.forward) * hips.rotation;
        }

        void GroundOn(SupportLeg leg, SupportMotion motion, float phase)
        {
            if (!leg.thigh || !leg.shin || !leg.ankle) return;
            bool moving = motion == SupportMotion.Walk || motion == SupportMotion.Run || motion == SupportMotion.CrouchWalk;
            bool crouched = motion == SupportMotion.Crouch || motion == SupportMotion.CrouchWalk;
            bool running = motion == SupportMotion.Run;
            float side = Mathf.Sign(leg.neutralFoot.x);
            float wave = Mathf.Sin(2f * Mathf.PI * phase);
            float stance = running ? .48f : .68f;
            float travel = 0f, lift = 0f, load = 0f;
            if (moving)
            {
                // One compress/push-off and one flight per stride of the playing walk/run clip.
                // The planted ankle travels rearwards relative to the travelling player.
                bool planted = phase < stance;
                float t = planted ? phase / stance : (phase - stance) / (1f - stance);
                float arc = Mathf.Sin(Mathf.PI * t);
                load = planted ? arc : 0f;
                lift = planted ? 0f : arc;
                travel = (planted ? 1f - 2f*t : 2f*t - 1f) * (running ? .24f : .14f);
            }
            SetTorsoRoll(side * (moving ? 8f - 3f*lift : 8f + 2f*wave));
            float femur = Vector3.Distance(leg.thigh.position, leg.shin.position);
            float tibia = Vector3.Distance(leg.shin.position, leg.ankle.position);
            float length = femur + tibia;
            if (Mathf.Min(femur, tibia) < .0001f) return;
            Vector3 ankle = transform.TransformPoint(leg.neutralFoot)
                + length * (transform.forward * travel + transform.up * lift * (running ? .32f : .18f));
            Vector3 pelvis = transform.InverseTransformPoint(hips.position);
            pelvis.x = leg.neutralFoot.x * (.80f + .08f * wave);
            hips.position = transform.TransformPoint(pelvis);
            float height = (crouched ? .66f : moving ? .90f : .92f) - .15f*load - .09f*lift;
            hips.position += transform.up * (length * height - Vector3.Dot(leg.thigh.position - ankle, transform.up));
            Quaternion footRotation = Quaternion.AngleAxis(lift * 16f, transform.right) * transform.rotation * leg.neutralRotation;
            float kneeBlend = 1f;
            if (cutMotion == SupportMotion.Walk || cutMotion == SupportMotion.Run)
            {
                float age = CutAge;
                bool fast = cutMotion == SupportMotion.Run;
                float settled = fast ? .52f : .62f;
                if (age < settled)
                {
                    float recover = Ramp(0f, settled, age);
                    float impact = Ramp(0f, .14f, age) * (1f - Ramp(.14f, settled, age));
                    BlendFromCut(recover);
                    hips.position += length * impact * (catchDirection * (fast ? .13f : .08f) - transform.up * .18f);
                    hips.rotation = Quaternion.AngleAxis(impact * side * 12f, transform.forward) *
                        Quaternion.AngleAxis(impact * (fast ? 16f : 10f), Vector3.Cross(transform.up, catchDirection)) * hips.rotation;
                    // Catch beneath the actual airborne/stance foot, then let the next push follow the moving root.
                    Vector3 plant = catchFoot + Vector3.Project(transform.TransformPoint(leg.neutralFoot) - catchFoot, transform.up)
                        * Ramp(0f, .09f, age);
                    float travelled = Vector3.ProjectOnPlane(transform.position - catchOrigin, transform.up).magnitude;
                    float release = Mathf.Max(Ramp(fast ? .14f : .18f, settled, age), Ramp(length * .55f, length * 1.65f, travelled));
                    ankle = Vector3.Lerp(plant, ankle, release) + transform.up * (length * .16f * Mathf.Sin(Mathf.PI * release));
                    footRotation = Quaternion.Slerp(catchRotation, footRotation, Ramp(0f, .18f, age));
                    kneeBlend = Ramp(0f, .2f, age);
                }
                else cutMotion = SupportMotion.None;
            }
            // Keep the target reachable for wide-stance or long-striding source animations.
            var delta = ankle - leg.thigh.position;
            float reach = length * .995f;
            if (delta.magnitude > reach) hips.position += delta - delta.normalized * reach;
            var direction = (ankle - leg.thigh.position).normalized;
            var forward = Vector3.ProjectOnPlane(transform.forward, direction).normalized;
            if (kneeBlend < 1f)
            {
                var bend = Vector3.ProjectOnPlane(leg.shin.position - leg.thigh.position, direction);
                if (bend.sqrMagnitude > .000001f) forward = Vector3.Slerp(bend.normalized, forward, kneeBlend).normalized;
            }
            float distance = Mathf.Max(.0001f, Vector3.Distance(leg.thigh.position, ankle));
            float along = (femur*femur - tibia*tibia + distance*distance) / (2f*distance);
            var knee = leg.thigh.position + direction*along + forward*Mathf.Sqrt(Mathf.Max(0f, femur*femur - along*along));
            Aim(leg.thigh, leg.shin, knee);
            Aim(leg.shin, leg.ankle, ankle);
            leg.ankle.rotation = footRotation;
        }

        static void Aim(Transform joint, Transform child, Vector3 target)
        {
            joint.rotation = Quaternion.FromToRotation(child.position - joint.position, target - joint.position) * joint.rotation;
        }

        void SingleHandHang(bool left, float phase)
        {
            float side = left ? -1f : 1f;
            float sway = Mathf.Sin(2f * Mathf.PI * phase);
            float age = HasHangCut ? CutAge : HangSettle;
            float swing = Mathf.Sin(age * 13f) * Mathf.Exp(-3.8f * age) * (1f - Ramp(.55f, HangSettle, age));
            SetTorsoRoll(side * (15f + 3f*sway + 28f*swing));
            var shoulder = Animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var elbow = Animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var wrist = Animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (!shoulder || !elbow || !wrist) return;
            float reach = Vector3.Distance(shoulder.position, elbow.position) + Vector3.Distance(elbow.position, wrist.position);
            Vector3 palm = HumanoidPlayerPresentation.Palm(Animator, left);
            Vector3 raised = shoulder.position + reach * (.90f * transform.up - side*.16f * transform.right)
                + (palm - wrist.position);
            HumanoidPlayerPresentation.AlignArm(Animator, left, raised);
            // Pivot the suspended body about the only supporting palm. The player's final IK
            // moves this model-space grip to the replicated rope/pole point later in LateUpdate.
            hips.position += transform.TransformPoint(new Vector3(0f, gripHeight, 0f)) - HumanoidPlayerPresentation.Palm(Animator, left);
            if (age < .38f) BlendFromCut(Ramp(0f, .38f, age));
        }
    }
}

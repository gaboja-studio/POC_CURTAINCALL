using System.Collections.Generic;
using CurtainCall.CharacterArt;
using UnityEngine;

namespace CurtainCall.Player
{
    // Evaluate after finger curl and the single-leg pelvis solve. All targets use
    // the avatar's own shoulder width, arm length and anatomical palm frame.
    internal sealed partial class FixedPerformerPlatformArms
    {
        enum Motion { None, Idle, Walk, Run, Crouch, CrouchWalk, Rise, Air, Fall, Land, Crawl }

        static readonly Dictionary<int, Motion> motions = BuildMotionMap();
        readonly Animator animator;
        readonly Transform root, floor, chest, leftFoot, rightFoot;
        readonly PlayerMover mover;
        Vector3 supportPoint, supportNormal;
        Transform supportSurface;
        Transform crawlSurface;
        Vector3 previousBody, reachLead;
        Arm reaching, lastReach;
        float reachProgress, expectedSwingTravel;
        BodyPart crawlLoss;
        readonly Arm left, right;
        readonly PerformerFingerRig fingers;
        readonly PerformerWardrobe wardrobe;

        static Dictionary<int, Motion> BuildMotionMap()
        {
            var states = new Dictionary<int, Motion>();
            void Add(string name, Motion motion) => states.Add(Animator.StringToHash(name), motion);
            Add("Idle", Motion.Idle);
            Add("Walk", Motion.Walk);
            Add("Run", Motion.Run);
            Add("Crouch", Motion.Crouch);
            Add("CrouchWalk", Motion.CrouchWalk);
            Add("JumpStart", Motion.Rise);
            Add("JumpLoop", Motion.Air);
            Add("Fall", Motion.Fall);
            Add("JumpLand", Motion.Land);
            // Continue the two-foot recovery when control passes back to locomotion.
            Add("FlightLand", Motion.Idle);
            foreach (string suffix in new[] { "_Cut2", "_Cut3" })
            {
                Add("ItemCrawl" + suffix, Motion.Crawl);
                Add("TrampolineRise" + suffix, Motion.Rise);
                Add("PanicFall" + suffix, Motion.Fall);
                Add("FlightLand" + suffix, Motion.Land);
            }
            return states;
        }

        public FixedPerformerPlatformArms(Animator owner)
        {
            animator = owner;
            root = owner.transform;
            var slot = owner.GetComponentInParent<PlayerModelSlot>();
            floor = slot ? slot.Slot : root;
            mover = slot ? slot.GetComponent<PlayerMover>() : null;
            chest = owner.GetBoneTransform(HumanBodyBones.Chest) ?? owner.GetBoneTransform(HumanBodyBones.Spine);
            leftFoot = owner.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = owner.GetBoneTransform(HumanBodyBones.RightFoot);
            left = new Arm(owner, true);
            right = new Arm(owner, false);
            if (left.upper && right.upper)
                shoulderHalfWidth = .5f * Vector3.Distance(left.upper.position, right.upper.position);
            fingers = owner.GetComponent<PerformerFingerRig>();
            wardrobe = owner.GetComponent<PerformerWardrobe>();
        }

        public void ApplyController(BodyPart lost)
        {
            var state = animator.GetCurrentAnimatorStateInfo(0);
            var next = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : state;
            float mix = animator.IsInTransition(0) ? Mathf.Clamp01(animator.GetAnimatorTransitionInfo(0).normalizedTime) : 0f;
            Apply(lost, state.shortNameHash, state.normalizedTime, next.shortNameHash, next.normalizedTime, mix,
                floor != root && state.shortNameHash == next.shortNameHash);
        }

        public void ApplySample(BodyPart lost, int state, float time) => Apply(lost, state, time, state, time, 0f, false);

        internal struct CatchPose
        {
            internal Transform upper, lower, wrist;
            internal Quaternion upperRotation, lowerRotation, wristRotation;
            internal void Restore()
            {
                if (upper) upper.localRotation = upperRotation;
                if (lower) lower.localRotation = lowerRotation;
                if (wrist) wrist.localRotation = wristRotation;
            }
        }

        internal bool Catch(bool isLeft, Transform frame, out CatchPose pose)
        {
            pose = default;
            var arm = isLeft ? left : right;
            if (!arm.Ready || !fingers || fingers.joints.Length != 30) return false;
            pose = new CatchPose { upper = arm.upper, lower = arm.elbow, wrist = arm.hand,
                upperRotation = arm.upper.localRotation, lowerRotation = arm.elbow.localRotation, wristRotation = arm.hand.localRotation };
            var side = frame.right * (isLeft ? -1f : 1f);
            var upperDirection = (side * .65f + frame.forward * .53f + Vector3.up * .55f).normalized;
            var lowerDirection = (-side * .14f + frame.forward * .31f + Vector3.up).normalized;
            arm.Point(arm.upper, arm.elbow, upperDirection);
            arm.Point(arm.elbow, arm.hand, lowerDirection);
            arm.FaceAnatomicalPalm(fingers, lowerDirection, -side + frame.forward * .20f);
            return true;
        }

        void Apply(BodyPart lost, int state, float time, int next, float nextTime, float mix, bool useContacts)
        {
            motions.TryGetValue(state, out var a);
            motions.TryGetValue(next, out var b);
            if (a == Motion.None && b == Motion.None) { ReleaseCrawl(); return; }
            for (int layer = 1; layer < animator.layerCount; ++layer)
                if (animator.GetLayerWeight(layer) > 0f) { ReleaseCrawl(); return; }

            int legsLost = PlayerCondition.CountLimbs(lost & PlayerCondition.Legs);
            if (CarryWeight > 0f && (a == Motion.Crawl || b == Motion.Crawl))
                lost |= BodyPart.RightArm;
            bool singleArm = (lost & PlayerCondition.Arms) != 0;
            if (legsLost == 0 && chest && left.Ready && right.Ready)
            {
                float turn = Mathf.Lerp(ShoulderTurn(a), ShoulderTurn(b), mix);
                if (turn > 0f)
                {
                    float step = Mathf.Lerp(StepSwing(time, left.Length), StepSwing(nextTime, left.Length), mix);
                    var across = Vector3.ProjectOnPlane(right.upper.position - left.upper.position, root.up);
                    float clipTwist = Vector3.SignedAngle(root.right, across, root.up);
                    // Turn the rib cage with the opposing arm. Retain the clip's lean and rise.
                    float correction = Mathf.Clamp(Mathf.DeltaAngle(clipTwist, step * 7f), -15f, 15f);
                    chest.rotation = Quaternion.AngleAxis(correction * turn, root.up) * chest.rotation;
                }
            }
            if (a == Motion.Crawl || b == Motion.Crawl)
            {
                supportPoint = floor.position;
                supportNormal = root.up;
                supportSurface = null;
                if (mover && WalkableSupport.TryGetSupport(mover, floor.position, out var hit))
                {
                    supportPoint = hit.point;
                    supportNormal = hit.normal;
                    supportSurface = hit.collider.transform;
                }
            }
            useContacts = useContacts && a == Motion.Crawl && b == Motion.Crawl && supportSurface && legsLost == 2;
            if (useContacts) UpdateCrawlContacts(lost, time, singleArm);
            else ReleaseCrawl();
            if ((lost & BodyPart.LeftArm) == 0) Solve(left);
            if ((lost & BodyPart.RightArm) == 0) Solve(right);
            if (useContacts && wardrobe && wardrobe.segments != null && wardrobe.segments.Length >= 4)
            {
                if ((lost & BodyPart.LeftArm) == 0) FitGlove(left, 2);
                if ((lost & BodyPart.RightArm) == 0) FitGlove(right, 3);
            }

            void FitGlove(Arm arm, int segment)
            {
                if (!arm.Ready || !wardrobe.segments[segment]) return;
                Vector3 forward = Vector3.ProjectOnPlane(root.forward, supportNormal).normalized;
                Vector3 pole = -forward + root.right * (arm.left ? -.55f : .55f);
                Vector3 target = crawlSurface.TransformPoint(arm.crawlTarget) - supportNormal * (.027f * arm.Length);
                arm.FitGlovePad(wardrobe.segments[segment], target, supportNormal, pole);
            }

            void Solve(Arm arm)
            {
                if (!arm.Ready) return;
                if (mix <= 0f || useContacts) Pose(arm, a, time, legsLost, singleArm, useContacts);
                else
                {
                    var original = arm.Read();
                    Pose(arm, a, time, legsLost, singleArm, false);
                    var first = arm.Read();
                    arm.Write(original);
                    Pose(arm, b, nextTime, legsLost, singleArm, false);
                    arm.BlendFrom(first, mix);
                }
                if (!fingers || fingers.joints.Length != 30) return;
                float weight = Mathf.Lerp(FingerWeight(a, legsLost), FingerWeight(b, legsLost), mix);
                if (weight <= 0f) return;
                // The loaded palm spreads against the floor. In flight the fingers
                // gather loosely rather than inheriting a pole or panic grip.
                float curl = Mathf.Lerp(Curl(a), Curl(b), mix);
                int start = arm.left ? 0 : 15;
                for (int i = start; i < start + 15; i++)
                {
                    var j = fingers.joints[i];
                    if (!j.bone) continue;
                    int digit = (i - start) / 3;
                    float bend = j.limit * curl * (digit == 0 ? .32f : .80f + .08f * digit);
                    var target = j.open * Quaternion.AngleAxis(bend, j.axis);
                    j.bone.localRotation = Quaternion.Slerp(j.bone.localRotation, target, weight);
                }
            }
        }

        static float FingerWeight(Motion m, int legsLost) =>
            (legsLost == 2 && m != Motion.None) || (legsLost == 0 && (m == Motion.Crouch || m == Motion.CrouchWalk)) ? 1f : 0f;

        static float Curl(Motion motion) => motion == Motion.Crawl ? .065f :
            motion == Motion.Crouch ? .10f : .27f;

        static float ShoulderTurn(Motion motion) => motion == Motion.Run ? .85f : motion == Motion.Walk ? .55f : 0f;

        float StepSwing(float time, float length)
        {
            // Both standing clips start with the left arm back. Let it swing through
            // the foot's planted interval instead of holding at either end of its travel.
            float cycle = Mathf.Repeat(time, 1f) * (2f * Mathf.PI);
            return Mathf.Lerp(-Mathf.Cos(cycle), FootExcursion(root.forward, length * .82f), .20f);
        }

        float FootExcursion(Vector3 axis, float scale)
        {
            if (!leftFoot || !rightFoot) return 0f;
            float x = Vector3.Dot(rightFoot.position - leftFoot.position, axis) / Mathf.Max(.001f, scale);
            // A soft bound keeps the arm moving through the long end of a stride.
            return x / Mathf.Sqrt(1f + x * x);
        }

        void Pose(Arm arm, Motion motion, float time, int legsLost, bool singleArm, bool useContacts)
        {
            if (motion == Motion.None) return;
            Vector3 up = root.up, forward = root.forward;
            Vector3 outwards = arm.left ? -root.right : root.right;
            if (motion == Motion.Crawl)
            {
                if (legsLost == 2) Crawl(arm, time, singleArm, outwards, useContacts);
                return;
            }

            bool ground = motion <= Motion.CrouchWalk;
            bool low = motion == Motion.Crouch || motion == Motion.CrouchWalk;
            if (ground && legsLost == 1)
            {
                // The balance pose owns the entire arm swing, including the catch after a cut.
                if (low) arm.RelaxPalm(outwards, up);
                return;
            }
            if (ground && legsLost == 2) return;
            if (motion == Motion.Crouch && arm.thigh && arm.knee && wardrobe && arm.RestOnThigh(wardrobe, forward, up, outwards)) return;

            if (motion == Motion.Walk || motion == Motion.Run)
            {
                float length = arm.Length;
                float side = arm.left ? 1f : -1f;
                float step = side * StepSwing(time, length);
                float cycle = Mathf.Repeat(time, 1f) * (2f * Mathf.PI);
                float passing = side * Mathf.Lerp(Mathf.Sin(cycle), FootExcursion(up, length * .32f), .20f);
                bool running = motion == Motion.Run;
                float shoulderPitch = running ? -9f + 36f * step : -4f + 23f * step;
                // The elbow folds on the forward pass and opens on the return.
                // Opposite-foot lift distinguishes the passes even at the same foot separation.
                float elbowBend = running ? 44f + 14f * step - 8f * passing : 19f + 8f * step - 5f * passing;
                float width = (running ? 9f : 7f) + 2f * passing;
                var upper = Direction(shoulderPitch, width, up, forward, outwards);
                var lower = Direction(shoulderPitch + elbowBend, 3f + passing, up, forward, outwards);
                arm.Point(arm.upper, arm.elbow, upper);
                arm.Point(arm.elbow, arm.hand, lower);
                var fingersAlong = Quaternion.AngleAxis(4f * passing, root.right) * lower;
                arm.FacePalm(fingersAlong, Vector3.ProjectOnPlane(-outwards - up * .42f, fingersAlong).normalized);
                return;
            }

            // Use the opposite foot's excursion, so a reversed or slowed animation
            // keeps its arm swing in phase. A stationary character still breathes with the clip.
            float stride = leftFoot && rightFoot ? Mathf.Clamp(Vector3.Dot(rightFoot.position - leftFoot.position, forward)
                / Mathf.Max(.001f, arm.Length * .70f), -1f, 1f) : 0f;
            if (!arm.left) stride = -stride;
            float swing, bend, spread;
            switch (motion)
            {
                case Motion.Idle:
                    float breath = Mathf.Sin(Mathf.Repeat(time, 1f) * (2f * Mathf.PI));
                    swing = -3f + 1.4f * breath;
                    bend = 12f - .9f * breath;
                    spread = 6f;
                    break;
                case Motion.Crouch: swing = 0f; bend = 65f; spread = 7f; break;
                case Motion.CrouchWalk:
                    // Keep the elbow behind the ribs and let the opposite step
                    // carry the hand past the hip without lifting it in front.
                    swing = -49f + 9f * stride;
                    bend = 137f + 3f * stride;
                    spread = 14f;
                    break;
                default:
                    // A modest lead arm, elbow first on ascent; both hands move
                    // forward on impact. Keep the wrists below shoulder level.
                    float lead = arm.left ? 1f : -1f;
                    float balance = legsLost == 1 ? 8f : 0f;
                    float progress = Mathf.SmoothStep(0f, 1f, time);
                    if (motion == Motion.Rise) { swing = -4f + 19f * progress + 24f * lead; bend = 58f + 10f * progress + 12f * lead; spread = 13f + balance; }
                    else if (motion == Motion.Air) { swing = 12f - 13f * progress + 18f * lead; bend = 59f - 9f * progress + 8f * lead; spread = 17f + balance; }
                    else if (motion == Motion.Fall) { swing = 8f + 11f * progress + 8f * lead; bend = 49f - 9f * progress; spread = 19f + 5f * progress + balance; }
                    else
                    {
                        float settle = Mathf.SmoothStep(0f, 1f, time);
                        swing = Mathf.Lerp(31f, 7f, settle) + lead * 4f;
                        bend = Mathf.Lerp(53f, 29f, settle);
                        spread = Mathf.Lerp(18f, 10f, settle) + balance;
                    }
                    break;
            }
            // Retain a small amount of the clip's shoulder rhythm without letting
            // its lateral elevation or supinated forearm dictate the final silhouette.
            float pitch = Mathf.Atan2(Vector3.Dot(arm.UpperDirection, forward), -Vector3.Dot(arm.UpperDirection, up)) * Mathf.Rad2Deg;
            swing += Mathf.Clamp(Mathf.DeltaAngle(swing, pitch), -15f, 15f) * .20f;
            if ((motion == Motion.Idle || motion == Motion.CrouchWalk) && arm.thigh && arm.knee)
            {
                float side = Mathf.Max(Vector3.Dot(arm.thigh.position - arm.upper.position, outwards),
                    Vector3.Dot(arm.knee.position - arm.upper.position, outwards));
                bool walkingLow = motion == Motion.CrouchWalk;
                float clearance = side / arm.Length + (walkingLow ? .32f : .24f);
                float outerAngle = Mathf.Asin(Mathf.Clamp(clearance, 0f, walkingLow ? .48f : .40f)) * Mathf.Rad2Deg;
                spread = Mathf.Max(spread, outerAngle);
                if (walkingLow) spread += 4f; // Allow the fingers to clear the moving trouser cuff.
            }
            arm.Point(arm.upper, arm.elbow, Direction(swing, spread, up, forward, outwards));
            // The hand tracks just inside its elbow throughout a low step.
            float forearmSpread = motion == Motion.Idle ? spread : motion == Motion.CrouchWalk ? -4f : 3f;
            arm.Point(arm.elbow, arm.hand, Direction(swing + bend, forearmSpread, up, forward, outwards));
            arm.RelaxPalm(outwards, up);
        }

        static Vector3 Direction(float pitch, float spread, Vector3 up, Vector3 forward, Vector3 outward)
        {
            float p = pitch * Mathf.Deg2Rad, s = spread * Mathf.Deg2Rad;
            return (-up * Mathf.Cos(p) + forward * Mathf.Sin(p)) * Mathf.Cos(s) + outward * Mathf.Sin(s);
        }

        internal void ReleaseCrawl()
        {
            crawlSurface = null;
            reaching = lastReach = null;
        }

        Vector3 OnSupport(Vector3 point, float length) =>
            point + supportNormal * (Vector3.Dot(supportPoint - point, supportNormal) + .027f * length);

        Vector3 CrawlRest(Arm arm) => OnSupport(root.TransformPoint(arm.bodyRest), arm.Length);

        void UpdateCrawlContacts(BodyPart lost, float time, bool singleArm)
        {
            bool hasLeft = (lost & BodyPart.LeftArm) == 0 && left.Ready;
            bool hasRight = (lost & BodyPart.RightArm) == 0 && right.Ready;
            if (!hasLeft && !hasRight) { ReleaseCrawl(); return; }
            Vector3 body = mover.transform.position;
            Vector3 delta = crawlSurface ? body - crawlSurface.TransformPoint(previousBody) : Vector3.zero;
            float length = hasLeft ? left.Length : right.Length;
            if (!crawlSurface || lost != crawlLoss || delta.sqrMagnitude > length * length)
            {
                ReleaseCrawl();
                if (hasLeft) Initialize(left);
                if (hasRight) Initialize(right);
                delta = Vector3.zero;
            }
            else if (crawlSurface != supportSurface)
            {
                // Crossing a collider seam preserves the world contact on the handover frame.
                if (hasLeft) Transfer(left);
                if (hasRight) Transfer(right);
                reachLead = supportSurface.InverseTransformDirection(crawlSurface.TransformDirection(reachLead));
            }
            crawlSurface = supportSurface;
            crawlLoss = lost;
            previousBody = crawlSurface.InverseTransformPoint(body);

            Vector3 travel = Vector3.ProjectOnPlane(delta, supportNormal);
            Vector3 direction = travel.normalized;
            if (reaching == null)
            {
                bool stepLeft = hasLeft && NeedsStep(left);
                bool stepRight = hasRight && NeedsStep(right);
                if (!stepLeft && !stepRight) return;
                reaching = stepLeft && (!stepRight || lastReach != left) ? left : right;
                reachLead = crawlSurface.InverseTransformDirection(direction);
                reachProgress = 0f;
            }

            // Start the return at the actual loaded station. Distance drives the
            // swing at speed; a stopped performer can still finish lowering the hand.
            length = reaching.Length;
            float advance = Mathf.Clamp(travel.magnitude / (.66f * length), Time.deltaTime * 3.5f, Time.deltaTime * 7f);
            if (reachProgress == 0f)
                expectedSwingTravel = advance > 0f ? travel.magnitude / advance : 0f;
            reachProgress = Mathf.Min(1f, reachProgress + advance);
            // At steady velocity aim at the touchdown station from release.
            // Chasing today's shoulder until touchdown produces a late velocity spike.
            float remainingTravel = expectedSwingTravel * (1f - reachProgress);
            Vector3 directionOnFloor = Vector3.ProjectOnPlane(crawlSurface.TransformDirection(reachLead), supportNormal);
            Vector3 destination = CrawlRest(reaching) + directionOnFloor * (.41f * length + remainingTravel);
            float blend = Mathf.SmoothStep(0f, 1f, reachProgress);
            float lift = Mathf.Sin(Mathf.PI * reachProgress);
            Vector3 point = Vector3.Lerp(crawlSurface.TransformPoint(reaching.station), destination, blend)
                + supportNormal * (.16f * length * lift * lift);
            // After reversing, the second hand can start much farther from its
            // next station. Give that reach extra time instead of jumping to it.
            float maxTravel = Mathf.Max(travel.magnitude * 3f, length * 3f * Time.deltaTime);
            Vector3 next = Vector3.MoveTowards(crawlSurface.TransformPoint(reaching.crawlTarget), point, maxTravel);
            reaching.crawlTarget = crawlSurface.InverseTransformPoint(next);
            if (reachProgress >= 1f && (point - next).sqrMagnitude < .00000001f)
            {
                reaching.station = reaching.crawlTarget;
                lastReach = reaching;
                reaching = null;
            }

            bool NeedsStep(Arm arm)
            {
                Vector3 offset = Vector3.ProjectOnPlane(CrawlRest(arm) - crawlSurface.TransformPoint(arm.station), supportNormal);
                return Vector3.Dot(offset, direction) > .36f * arm.Length || offset.magnitude > .62f * arm.Length;
            }

            void Initialize(Arm arm)
            {
                Vector3 forward = Vector3.ProjectOnPlane(root.forward, supportNormal).normalized;
                Vector3 outward = arm.left ? -root.right : root.right;
                arm.bodyRest = root.InverseTransformPoint(arm.upper.position + arm.Length * (.10f * forward + .07f * outward));
                Vector3 pad = SampleCrawlTarget(arm, time, singleArm, outward, forward);
                arm.station = arm.crawlTarget = supportSurface.InverseTransformPoint(OnSupport(pad, arm.Length));
            }

            void Transfer(Arm arm)
            {
                arm.station = supportSurface.InverseTransformPoint(crawlSurface.TransformPoint(arm.station));
                arm.crawlTarget = supportSurface.InverseTransformPoint(crawlSurface.TransformPoint(arm.crawlTarget));
            }
        }

        void Crawl(Arm arm, float time, bool singleArm, Vector3 outward, bool useContacts)
        {
            Vector3 up = supportNormal, forward = Vector3.ProjectOnPlane(root.forward, up).normalized;
            Vector3 target = useContacts ? crawlSurface.TransformPoint(arm.crawlTarget)
                : SampleCrawlTarget(arm, time, singleArm, outward, forward);
            arm.FacePalm(Vector3.ProjectOnPlane(forward + outward * .14f, up).normalized, -up);
            arm.ReachPalm(target, -forward + outward * .55f);
        }

        Vector3 SampleCrawlTarget(Arm arm, float time, bool singleArm, Vector3 outward, Vector3 forward)
        {
            float phase = Mathf.Repeat(time + (arm.left || singleArm ? 0f : .5f), 1f);
            const float stance = .64f;
            bool planted = phase < stance;
            float t = planted ? phase / stance : (phase - stance) / (1f - stance);
            float stroke = planted ? Mathf.Lerp(.43f, -.20f, t) : Mathf.SmoothStep(-.20f, .43f, t);
            float lift = planted ? 0f : .18f * Mathf.Sin(Mathf.PI * t);
            float length = arm.Length;
            Vector3 target = arm.upper.position + forward * (length * stroke) + outward * (length * .07f);
            return target + supportNormal * (Vector3.Dot(supportPoint - target, supportNormal) + length * (.027f + lift));
        }

        sealed class Arm
        {
            public readonly bool left;
            public readonly Transform upper, elbow, hand;
            public readonly Transform thigh, knee;
            readonly Transform index, middle, little;
            public Vector3 bodyRest, station, crawlTarget;
            SkinnedMeshRenderer crawlGlove;
            Mesh crawlGloveMesh;
            FixedPerformerSurfacePin.Vertex[] crawlPads;
            public bool Ready => upper && elbow && hand && index && middle && little;
            public Vector3 UpperDirection => (elbow.position - upper.position).normalized;
            public float Length => Vector3.Distance(upper.position, elbow.position) + Vector3.Distance(elbow.position, hand.position);
            public Vector3 PalmOffset => (middle.position - hand.position) * .7f;
            Vector3 Distal => (middle.position - hand.position).normalized;
            Vector3 Pad => Vector3.Cross(index.position - little.position, Distal).normalized * (left ? 1 : -1);

            public void FitGlovePad(SkinnedMeshRenderer skin, Vector3 target, Vector3 up, Vector3 pole)
            {
                if (crawlGlove != skin || crawlGloveMesh != skin.sharedMesh)
                {
                    crawlGlove = skin;
                    crawlGloveMesh = skin.sharedMesh;
                    crawlPads = FixedPerformerSurfacePin.BindGlovePads(skin, hand, up);
                }
                if (crawlPads.Length == 0) return;
                float lowest = float.PositiveInfinity;
                foreach (var point in crawlPads)
                    lowest = Mathf.Min(lowest, Vector3.Dot(point.World() - target, up));
                var palm = Vector3.Lerp(hand.position, middle.position, .7f);
                ReachPalm(palm + up * (.001f - lowest), pole);
            }

            public Arm(Animator animator, bool left)
            {
                this.left = left;
                Transform Bone(HumanBodyBones l, HumanBodyBones r) => animator.GetBoneTransform(left ? l : r);
                upper = Bone(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
                elbow = Bone(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm);
                hand = Bone(HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
                thigh = Bone(HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg);
                knee = Bone(HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg);
                index = Bone(HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal);
                middle = Bone(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal);
                little = Bone(HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal);
            }

            public (Quaternion upper, Quaternion elbow, Quaternion hand) Read() =>
                (upper.localRotation, elbow.localRotation, hand.localRotation);

            public void Write((Quaternion upper, Quaternion elbow, Quaternion hand) pose)
            {
                upper.localRotation = pose.upper;
                elbow.localRotation = pose.elbow;
                hand.localRotation = pose.hand;
            }

            public void BlendFrom((Quaternion upper, Quaternion elbow, Quaternion hand) pose, float mix)
            {
                upper.localRotation = Quaternion.Slerp(pose.upper, upper.localRotation, mix);
                elbow.localRotation = Quaternion.Slerp(pose.elbow, elbow.localRotation, mix);
                hand.localRotation = Quaternion.Slerp(pose.hand, hand.localRotation, mix);
            }

            public void Point(Transform bone, Transform child, Vector3 direction) =>
                bone.rotation = Quaternion.FromToRotation(child.position - bone.position, direction) * bone.rotation;

            Mesh sleeveMesh;
            Quaternion upperFrame, lowerFrame;
            bool hasSleeveFrame;

            // Pointing each bone at its goal leaves a free roll around the bone.
            // Rebuild it from the elbow plane, independent of the underlying clip
            // or a balance pose that ran before a passenger took the hands.
            public void AlignSleeve(SkinnedMeshRenderer skin, Vector3 forward)
            {
                if (!skin || !skin.sharedMesh) return;
                if (sleeveMesh != skin.sharedMesh)
                {
                    sleeveMesh = skin.sharedMesh;
                    var bones = skin.bones;
                    int u = System.Array.IndexOf(bones, upper);
                    int e = System.Array.IndexOf(bones, elbow);
                    int w = System.Array.IndexOf(bones, hand);
                    hasSleeveFrame = u >= 0 && e >= 0 && w >= 0;
                    if (!hasSleeveFrame) return;
                    var bind = sleeveMesh.bindposes;
                    var shoulder = bind[u].inverse.MultiplyPoint3x4(Vector3.zero);
                    var joint = bind[e].inverse.MultiplyPoint3x4(Vector3.zero);
                    var wrist = bind[w].inverse.MultiplyPoint3x4(Vector3.zero);
                    var axis = Vector3.Cross(joint - shoulder, skin.transform.InverseTransformDirection(forward));
                    upperFrame = Frame(u, joint - shoulder);
                    lowerFrame = Frame(e, wrist - joint);

                    Quaternion Frame(int index, Vector3 link) => Quaternion.Inverse(
                        Quaternion.LookRotation(bind[index].MultiplyVector(link), bind[index].MultiplyVector(axis)));
                }
                if (!hasSleeveFrame) return;
                var first = UpperDirection;
                var second = (hand.position - elbow.position).normalized;
                var hinge = Vector3.Cross(first, second);
                if (hinge.sqrMagnitude < .0001f) return;
                var grip = hand.rotation;
                upper.rotation = Quaternion.LookRotation(first, hinge) * upperFrame;
                elbow.rotation = Quaternion.LookRotation(second, hinge) * lowerFrame;
                hand.rotation = grip;
            }

            FixedPerformerLapSurface trouserLeg, trouserTop;
            FixedPerformerSurfacePin glove, hipPin, thighPin;
            Mesh legMesh, handMesh;

            public bool PlantPalm(SkinnedMeshRenderer skin, Vector3 target, Vector3 pole)
            {
                if (skin.sharedMesh != handMesh)
                {
                    handMesh = skin.sharedMesh;
                    glove = FixedPerformerSurfacePin.Bind(skin, hand, middle, .68f, Vector3.down, index, little, left);
                }
                if (glove == null) return false;
                var centre = Vector3.Lerp(hand.position, middle.position, .7f);
                ReachPalm(target + centre - glove.Position(), pole);
                return true;
            }

            public bool RestOnThigh(PerformerWardrobe wardrobe, Vector3 forward, Vector3 up, Vector3 outward)
            {
                int side = left ? 0 : 1;
                var parts = wardrobe.segments;
                if (parts == null || parts.Length < 4 || !parts[side] || !parts[side+2]) return false;
                if (legMesh != parts[side].sharedMesh)
                {
                    legMesh = parts[side].sharedMesh;
                    trouserLeg = new FixedPerformerLapSurface(parts[side], thigh, knee);
                    trouserTop = new FixedPerformerLapSurface(wardrobe.torso as SkinnedMeshRenderer, thigh, knee);
                    var trunk = wardrobe.torso as SkinnedMeshRenderer;
                    Vector3 front = forward + outward * .68f;
                    // The seal's shorter trouser top meets the jacket lower on the hip.
                    float hipHeight = wardrobe.body == PerformerBody.Moss ? -.17f : -.22f;
                    hipPin = trunk ? FixedPerformerSurfacePin.Bind(trunk, thigh, knee, hipHeight, front) : null;
                    thighPin = FixedPerformerSurfacePin.Bind(parts[side], thigh, knee, .40f, front);
                }
                if (hipPin == null || thighPin == null) return false;
                trouserLeg.Refresh();
                trouserTop.Refresh();
                float length = Length;
                var femur = knee.position - thigh.position;
                float trail = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.05f, -.75f, Vector3.Dot(femur.normalized, up)));
                var lap = Vector3.ProjectOnPlane(femur, up) * .20f + length * (forward * .34f + outward * .42f + up * .46f);
                var desired = thigh.position + lap;
                // Follow a continuous strip of cloth from the lap toward the hip
                // when the leg trails, so the contact never jumps to the other fold.
                Vector3 target = Vector3.Lerp(hipPin.Position(), thighPin.Position(), Mathf.Lerp(.73f, .05f, trail));
                var normal = (desired-target).normalized;
                float elevation = Vector3.Dot(normal, up);
                if (elevation < .30f) normal = (normal + up * (.30f - elevation)).normalized;
                Vector3 along = Vector3.ProjectOnPlane(forward - outward * .18f - up * (.28f + trail * 1.6f), normal).normalized;
                if (along.sqrMagnitude < .001f) along = Vector3.ProjectOnPlane(-up, normal).normalized;
                float Height(Vector3 point, float minimum)
                {
                    float top = trouserLeg.OuterHeight(point, normal, length * .19f, minimum);
                    return trouserTop.OuterHeight(point, normal, length * .19f, top);
                }
                float shell = Height(target, -length * .16f);
                if (shell > -length * .16f) target += normal * shell;
                float span = length * .11f;
                float tip = Height(target + along * span, -span);
                float heel = Height(target - along * span, -span);
                float slope = Mathf.Clamp((tip - heel) / (2f * span), -.45f, .45f);
                Vector3 across = Vector3.Cross(along, normal);
                along = (along + normal * slope).normalized;
                normal = Vector3.Cross(across, along).normalized;
                elevation = Vector3.Dot(normal, up);
                if (elevation < .20f)
                {
                    normal = (normal + up * (.20f - elevation)).normalized;
                    along = Vector3.ProjectOnPlane(along, normal).normalized;
                }
                FacePalm(along, -normal);
                return PlantPalm(parts[side+2], target, -forward + outward * .65f);
            }

            public void RelaxPalm(Vector3 outward, Vector3 up)
            {
                var along = (hand.position - elbow.position).normalized;
                var normal = Vector3.ProjectOnPlane(-outward - up * .42f, along);
                if (normal.sqrMagnitude > .0001f) FacePalm(along, normal.normalized);
            }

            public void FacePalm(Vector3 along, Vector3 normal)
            {
                OrientPalm(along, normal, Pad);
            }

            public void FaceAnatomicalPalm(PerformerFingerRig rig, Vector3 along, Vector3 normal, bool shareRoll = true)
            {
                int i = left ? 6 : 21;
                var middleJoint = rig.joints[i];
                // Flexion of the middle finger points into the palm on either mirrored rig.
                var palm = hand.rotation * middleJoint.open * Vector3.Cross(middleJoint.axis, rig.joints[i + 1].bindPosition).normalized;
                OrientPalm(along, normal, palm, shareRoll);
            }

            void OrientPalm(Vector3 along, Vector3 normal, Vector3 palm, bool shareRoll = true)
            {
                Quaternion target = Quaternion.LookRotation(along, normal)
                    * Quaternion.Inverse(Quaternion.LookRotation(Distal, palm)) * hand.rotation;
                if (!shareRoll)
                {
                    hand.rotation = target;
                    return;
                }
                // Share axial roll with the forearm so the cuff does not take the whole twist.
                Vector3 axis = (hand.position - elbow.position).normalized;
                float twist = Vector3.SignedAngle(Vector3.ProjectOnPlane(palm, axis), Vector3.ProjectOnPlane(normal, axis), axis);
                elbow.rotation = Quaternion.AngleAxis(Mathf.Clamp(.5f * twist, -50f, 50f), axis) * elbow.rotation;
                hand.rotation = target;
            }

            public void ReachPalm(Vector3 target, Vector3 pole)
            {
                Quaternion orientation = hand.rotation;
                Vector3 wrist = target - PalmOffset;
                Vector3 delta = wrist - upper.position;
                float a = Vector3.Distance(upper.position, elbow.position), b = Vector3.Distance(elbow.position, hand.position);
                float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .0001f, (a + b) * .995f);
                Vector3 line = delta.normalized, bend = Vector3.ProjectOnPlane(pole, line).normalized;
                float along = (a*a + d*d - b*b) / (2f*d);
                Vector3 elbowDelta = line * along + bend * Mathf.Sqrt(Mathf.Max(0f, a*a - along*along));
                Point(upper, elbow, elbowDelta);
                Point(elbow, hand, upper.position + line*d - elbow.position);
                hand.rotation = orientation;
            }
        }
    }
}

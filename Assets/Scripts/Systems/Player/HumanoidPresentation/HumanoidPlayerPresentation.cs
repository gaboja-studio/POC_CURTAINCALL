using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Settings;
using CurtainCall.Tightrope;
using CurtainCall.WaitingRoom;
using UnityEngine;

namespace CurtainCall.Player
{
    /// <summary>World-space centerline of the visible gripping surface, in metres.</summary>
    public readonly struct HangGripGeometry
    {
        public readonly Vector3 Start, End;
        public readonly float Radius;
        public readonly MeshFilter RendererMesh;
        public Vector3 Axis => (End - Start).normalized;
        public Vector3 Nearest(Vector3 point) => Start + Axis * Mathf.Clamp(Vector3.Dot(point - Start, Axis), 0f, Vector3.Distance(Start, End));

        public HangGripGeometry(Vector3 start, Vector3 end, float radius, MeshFilter rendererMesh = null)
        {
            Start = start; End = end; Radius = radius; RendererMesh = rendererMesh;
        }

        public float RadiusAt(Vector3 station, Vector3 outward) => HangGripProfile.Radius(this, station, outward);
    }

    /// <summary>실제 Player 상태를 외형에 전달한다. 부상/이동/공연 판정은 소유하지 않는다.</summary>
    [DefaultExecutionOrder(650)]
    public sealed partial class HumanoidPlayerPresentation : MonoBehaviour
    {
        PlayerModelSlot slot;
        PlayerCondition condition;
        PlayerMover mover;
        PlayerBalance balance;
        NetworkPlayer network;
        HumanoidModel model;
        HumanoidModel detached;
        bool airborne;
        float jumpSince;
        float landUntil;
        Color color;
        public HumanoidModel Model => model;
        public bool IsHanging { get; private set; }
        [SerializeField, Tooltip("봉 매달림 손 접점의 높이 보정(m). 줄 매달림에는 적용하지 않는다.")]
        float poleGripHeightOffset = -.06f;
        Transform alignedModel;
        Vector3 alignmentOffset;
        Quaternion alignmentRotation;
        bool rotationAligned;
        // The last two-hand solve, expressed about the moving gameplay grip and its axis.
        bool haveTwoHandFrame, frameOnRope;
        Vector3 mountedRoot, mountedLeftPalm, mountedRightPalm;
        float mountedLeftExtension, mountedRightExtension;
        Quaternion mountedRotation;
        bool suppliedHang, suppliedRope;
        Vector3 suppliedGrip, suppliedAxis;
        TightropeCourse suppliedCourse;
        int suppliedLane;
        float suppliedDistance;
        HangGripGeometry surface;

        /// <summary>Supply the mount contact to a presentation driven without a replicated apparatus.</summary>
        public void SetPresentationHangGrip(Vector3 worldGrip, Vector3 worldAxis, bool onRope)
        {
            suppliedCourse = null;
            suppliedHang = true;
            suppliedGrip = worldGrip;
            suppliedAxis = worldAxis;
            suppliedRope = onRope;
        }

        public void SetPresentationRopeGrip(TightropeCourse course, int lane, float distance)
        {
            suppliedCourse = course;
            suppliedLane = lane;
            suppliedDistance = distance;
            suppliedHang = false;
        }

        public void ClearPresentationHangGrip() { suppliedHang = false; suppliedCourse = null; }

        void ForgetMount()
        {
            haveTwoHandFrame = false;
            leftGripVisible = rightGripVisible = false;
            leftAttachment.Release();
            rightAttachment.Release();
            if (model != null) model.EndMountedHang();
        }

        void RestoreHangAlignment()
        {
            // 분리된 래그돌은 건드리지 않고, 슬롯 아래 외형의 지난 프레임 보정만 해제한다.
            if (alignedModel != null && slot != null && slot.CurrentModel == alignedModel.gameObject)
            {
                alignedModel.localPosition -= alignmentOffset;
                if (rotationAligned) alignedModel.localRotation = alignmentRotation;
            }
            alignedModel = null;
            alignmentOffset = Vector3.zero;
            rotationAligned = false;
        }

        void OnEnable()
        {
            slot = GetComponent<PlayerModelSlot>();
            condition = GetComponent<PlayerCondition>();
            mover = GetComponent<PlayerMover>();
            balance = GetComponent<PlayerBalance>();
            network = GetComponent<NetworkPlayer>();
            slot.ModelChanged += BindModel;
            condition.Changed += Changed;
            mover.Teleported += ResetTravelMotion;
            NetworkPlayer.Restarted += Restarted;
            NetworkPlayer.Revived += Restarted;
            BindModel();
        }

        void BindModel()
        {
            var next = slot.CurrentModel != null ? slot.CurrentModel.GetComponent<HumanoidModel>() : null;
            if (model == next) return;
            ForgetMount();
            leftGrasp = rightGrasp = null;
            crawlCourse = null;
            ropeCrawlState = 0;
            crawlLeft.glove = crawlRight.glove = null;
            if (model != null)
            {
                if (next != null) model.ClearPieces();
                model.StopMotion();
                detached = model;
            }
            model = next;
            carryMotion = null;
            itemLayerState = null;
            ResetRescueMotion();
            airborne = false;
            landUntil = 0;
            if (model == null) return;
            model.TryGetComponent(out fingerRig);
            model.TryGetComponent(out gripWardrobe);
            model.Animator.enabled = true;
            color = network != null ? network.OutfitColor : GameSettings.Base.Character.GetPlayerColor(0);
            model.SetColor(color);
            ApplySurface(model);
            model.Apply(condition.LostParts, condition.LostParts, false, mover.Body);
        }

        void Changed(BodyPart previous, BodyPart current)
        {
            BindModel();
            // 사망 이벤트가 먼저 모델을 분리해도 마지막 사지는 현재 포즈에서 분리한다.
            var target = model != null ? model : detached;
            if (target != null)
            {
                bool live = network == null || !network.IsApplyingInitialCondition;
                if (!live || ((previous & ~current) & PlayerCondition.Arms) != 0) haveTwoHandFrame = false;
                ApplySurface(target);
                target.Apply(previous, current, live, mover.Body);
            }
        }

        void ApplySurface(HumanoidModel target)
        {
            if (target != null && target.TryGetComponent<CurtainCall.CharacterArt.PerformerWardrobe>(out var wardrobe))
            {
                wardrobe.SetSurface(network != null ? network.AppearanceOutfit : -1, CurtainCall.Damage.InjuryBloodEffects.IsVisible);
                return;
            }
            if (target == null || !target.TryGetComponent<CurtainCall.CharacterArt.RabbitSurfaceStates>(out var surface)) return;
            surface.SetVariant(network != null && network.AppearanceOutfit >= 0 ? network.AppearanceOutfit : network != null ? network.Slot : 0);
            // 혈흔 표시가 꺼져 있으면(게임 설정 또는 이 PC 설정) 부상과 상관없이 처음 의상을 유지한다. 매 프레임 다시 맞추므로 설정을 바꾸면 바로 반영된다.
            if (!CurtainCall.Damage.InjuryBloodEffects.IsVisible)
            {
                surface.SetState(CurtainCall.CharacterArt.RabbitSurfaceStates.SurfaceState.Clean);
                return;
            }
            bool dead = condition.AllLimbsLost || (network != null &&
                (network.State == PlayerState.Fallen || network.State == PlayerState.Retired));
            surface.SetState(dead || condition.LostCount >= 3
                ? CurtainCall.CharacterArt.RabbitSurfaceStates.SurfaceState.Heavy
                : condition.LostCount > 0 ? CurtainCall.CharacterArt.RabbitSurfaceStates.SurfaceState.Light
                : CurtainCall.CharacterArt.RabbitSurfaceStates.SurfaceState.Clean);
        }

        void Restarted(NetworkPlayer player)
        {
            if (player.gameObject != gameObject) return;
            ResetTravelMotion();
            ClearItemVisual();
            if (model != null) model.ClearPieces();
            if (detached != null) detached.ClearPieces();
        }

        void ResetTravelMotion()
        {
            lastCarrier = null;
            releasedAt = float.NegativeInfinity;
            crawlCourse = null;
            RestoreHangAlignment();
            ForgetMount();
            if (model != null) model.ResetCutPose();
            ClearPresentationHangGrip();
            IsHanging = false;
            CancelItemAction();
            ResetCircusMotion();
            ResetRescueMotion();
            airborne = false;
            landUntil = 0f;
            presentationSampleReady = false;
            presentationVelocity = Vector3.zero;
        }

        void Update()
        {
            ridingStack = false;
            ordinaryGroundArms = false;
            ropeCrawlState = 0;
            RestoreHangAlignment();
            IsHanging = false;
            SampleFlightVelocity();
            var catalog = CurtainCall.CharacterArt.PlayerAppearanceCatalog.Current;
            if (network != null && network.IsSpawned && catalog != null && catalog.Valid(network.AppearanceModel, network.AppearanceOutfit))
            {
                var desired = catalog.PrefabFor(network.AppearanceModel, network.AppearanceOutfit);
                if (slot.CurrentModel != null && slot.CurrentPrefab != desired) slot.SetModel(desired);
            }
            BindModel();
            ApplySurface(model != null ? model : detached);
            bool canUseItemHands = CanUseItemHands && !condition.AllLimbsLost;
            if (!canUseItemHands || model == null)
            {
                CancelItemAction();
                shownItem = null;
            }
            if (model == null) return;
            Color next = network != null ? network.OutfitColor : GameSettings.Base.Character.GetPlayerColor(0);
            model.PlatformArmMotion = false;
            supportedItemCrawl = false;
            if (model.HasPlatformArms) model.ItemArms.CarryWeight = 0f;
            if (color != next) { color = next; model.SetColor(color); }
            model.Animator.SetLayerWeight(1, 0f);
            ClearItemLayers(model.Animator);
            if (condition.AllLimbsLost) { ResetCircusMotion(); model.Play("Death"); return; }
            if (PresentRopeRescue()) return;
            if (TryHangGrip(out _, out _, out bool onRope))
            {
                IsHanging = condition.ArmCount > 0;
                ResetCircusMotion();
                airborne = false;
                landUntil = 0f;
                model.Play(onRope ? CircusVariant("RopeHang") : "Hanging");
                return;
            }
            if (balance != null && balance.HasFallen) { ResetCircusMotion(); return; }
            bool moving = network != null ? network.PresentationMoving : mover.IsMoving;
            bool sprinting = network != null ? network.PresentationSprinting : mover.IsSprinting;
            JumpKind jump = network != null ? network.CurrentJump : mover.CurrentJump;
            var stack = PiggybackSystem.Current;
            bool supported = false;
            if (stack != null && stack.GetBelow(network) != null && !PiggybackSystem.UsingDevice(network)
                && stack.TryGetComponent<PiggybackFollow>(out var follow))
            {
                jump = follow.PresentationJump(network);
                supported = follow.RestsOnCarrier(network);
            }
            // Remote movement is not simulated here. Its old local mover state must not
            // override the grounded state sent by its owner.
            bool inAir = jump != JumpKind.None || ((network == null || !network.IsSpawned || network.IsOwner) && mover.IsAirborne);
            if (PresentCircusMotion(inAir, moving)) return;
            // 운반 장치는 보통 상태의 운반자만 따라간다. 도착(탈출 성공 엔딩)처럼 보통이 아닌 상태에서는
            // 운반 소유가 늦게 풀려도 들고 달리는 자세를 쓰지 않는다(아이템 손 동작의 CanUseItemHands와 같은 기준).
            bool carrying = CarriedDevice() != null;
            // Jump/landing/legless returns still need the grip layer. Hands are solved after animation.
            model.Animator.SetLayerWeight(1, carrying ? 1f : 0f);
            PresentCarryLayer(carrying);
            bool itemMotion = canUseItemHands && PresentItemMotion(moving, inAir);
            model.PlatformArmMotion = !carrying && (balance == null || !balance.IsActive)
                && (shownItem == null || Reaching || supportedItemCrawl) && (!itemMotion || itemLayerState == null);
            if (itemMotion) return;
            // Keep the balance arms active across the handoff to the jump clips.
            if (inAir && !carrying && itemLayerState == null && jump != JumpKind.Fall &&
                (lastCarrier || Time.time - releasedAt < .95f))
            {
                // Ease out of the balance layer instead of cutting to the airborne arms.
                ridingStack = lastCarrier || Time.time - releasedAt < .7f;
                ordinaryGroundArms = true;
                model.PlatformArmMotion = false;
            }
            if (supported && !carrying && model.CanRideStack)
            {
                // A linked rider braces in place, including while the bottom player jumps.
                airborne = false;
                landUntil = 0f;
                model.PlatformArmMotion = false;
                ridingStack = itemLayerState == null;
                model.Play("Idle");
                return;
            }
            if (inAir && !airborne) jumpSince = Time.time;
            bool handLanding = condition.LostLegCount == 2 && model.UsesPlatformArms;
            if (!inAir && airborne) landUntil = Time.time + (handLanding ? .12f : .15f);
            airborne = inAir;
            if (carrying)
            {
                if (inAir) { model.Play(CircusVariant("CarryJump")); return; }
                if (Time.time < landUntil) { model.Play(CircusVariant("FlightLand")); return; }
                if (condition.LostLegCount == 2 || (condition.LostLegCount == 1 && !moving))
                { model.Play(CircusVariant("TrampolineCarry")); return; }
            }
            if (condition.LostLegCount == 2)
            {
                // The crawl is a ground pose. Reuse the existing injury-aware air
                // and impact clips so surviving arms still react during a jump.
                if (inAir)
                {
                    model.Play(CircusVariant(presentationVelocity.y > 0f ? "TrampolineRise" : "PanicFall"));
                    return;
                }
                if (Time.time < landUntil) { model.Play(CircusVariant("FlightLand")); return; }
                string crawl = CurtainCall.ItemArt.ItemVisualAssets.State("ItemCrawl",model.Stage);
                bool transferring = handLanding && landUntil > 0f && Time.time < landUntil + HumanoidModel.PalmTransferSeconds;
                if (supportedItemCrawl && model.UsesPlatformArms && !transferring &&
                    condition.ArmCount == 2 && heldItemVisual)
                    model.ItemArms.CarryWeight = CrawlCarryWeight();
                PlayGroundCrawl(crawl, moving && !transferring);
                return;
            }
            if (inAir)
            {
                model.Play(jump == JumpKind.Fall ? "Fall" : Time.time - jumpSince < .12f ? "JumpStart" : "JumpLoop");
                return;
            }
            if (Time.time < landUntil) { model.Play("JumpLand"); return; }
            ordinaryGroundArms = !carrying && shownItem == null && itemLayerState == null && rescueExit <= 0f;
            if (mover.IsCrouched)
            { if (moving) PlayLocomotion("CrouchWalk"); else model.Play("Crouch"); return; }
            if (moving) PlayLocomotion(balance != null && balance.IsActive ? "Tightrope" : sprinting ? "Run" : "Walk");
            else model.Play("Idle");
        }

        void PlayGroundCrawl(string motion, bool moving)
        {
            ropeCrawlState = Animator.StringToHash(motion);
            if (moving) PlayLocomotion(motion);
            else model.PlayLocomotion(motion, 0f, immediate: true);
        }

        /// <summary>막혀서 못 움직일 때 이동 동작의 최소 재생 배율(1 = 평소 속도).</summary>
        const float BlockedLocomotionRate = .8f;
        void PlayLocomotion(string motion)
        {
            var velocity = Vector3.ProjectOnPlane(presentationVelocity, Vector3.up);
            float speed = velocity.magnitude;
            if (balance != null && balance.IsActive && Vector3.Dot(velocity, transform.forward) < 0f) speed = -speed;
            float rate = speed / GameSettings.Base.Presentation.LocomotionAnimationSpeed(motion);
            if (balance != null && balance.IsActive && (motion == "Tightrope" || ropeCrawlState != 0))
                rate *= GameSettings.Base.Presentation.RopeMotionTempo;
            // 벽에 막혀 실제로는 못 나아가도 이동 입력 중이면 걷기·달리기 동작이 멈춘 자세로 굳지 않게 한다(2026-11-14 사용자).
            // 외줄 균형 중에는 속도·방향을 그대로 따른다(뒤로 걷기 포함).
            if (!(balance != null && balance.IsActive)) rate = Mathf.Max(rate, BlockedLocomotionRate);
            model.PlayLocomotion(motion, rate);
        }

        bool TryHangGrip(out Vector3 grip, out Vector3 axis, out bool onRope)
        {
            mountedPole = -1;
            surface = default;
            geometryCourse = null;
            onRope = false;
            if (suppliedCourse != null)
            {
                onRope = true;
                bool found = ReadRope(suppliedCourse, suppliedLane, suppliedDistance, out grip);
                axis = surface.Axis;
                return found;
            }
            if (suppliedHang)
            {
                grip = suppliedGrip;
                axis = suppliedAxis;
                onRope = suppliedRope;
                return true;
            }
            grip = default;
            axis = transform.right;
            if (network == null || network.State != PlayerState.Normal) return false;
            var hangs = TightropeHangSystem.Current;
            if (hangs != null && hangs.IsHanging(network))
            {
                onRope = true;
                axis = hangs.transform.forward;
                foreach (var hang in hangs.Hangs)
                    if (hang.Id == network.OwnerClientId)
                    {
                        grip = hangs.GripPoint(hang);
                        var course = hangs.GetComponent<TightropeCourse>();
                        if (course != null && ReadRope(course, hang.Lane, hang.Distance, out var center))
                        { grip = center; axis = surface.Axis; }
                        return true;
                    }
                // 소유자 예측 매달림은 첫 호스트 스냅샷 전에도 같은 줄 높이를 사용한다.
                grip = transform.position + Vector3.up * GameSettings.Tightrope.Hang.HangDrop;
                var predictedCourse = hangs.GetComponent<TightropeCourse>();
                if (predictedCourse != null && predictedCourse.TryGetRopePoint(grip, out var lane, out var distance)
                    && ReadRope(predictedCourse, lane, distance, out var predicted))
                { grip = predicted; axis = surface.Axis; }
                return true;
            }
            // 모든 봉은 현재 반동 각도와 실제 탑승 순서의 공통 위치로 손을 맞춘다.
            // 옛 외줄 어댑터의 중립 봉 위치/고정 높이를 먼저 쓰면 몸 외형만 판정 위치에서 이탈한다.
            var poles = HumanCannonPoleSystem.Current;
            int index = poles != null ? poles.HeldBy(network.OwnerClientId) : -1;
            if (index < 0) return false;
            var pole = poles.Pole(index);
            if (pole == null) return false;
            mountedPole = index;
            grip = poles.HangingPosition(index, network.OwnerClientId) + Vector3.up * pole.HangLength;
            axis = poles.RiderRotation(index, network.OwnerClientId) * Vector3.right;
            if (!poles.IsLower(network.OwnerClientId) && pole.TryGetGripGeometry(out surface))
            {
                grip = (surface.Start + surface.End) * .5f;
                axis = Vector3.Dot(axis, surface.Axis) >= 0f ? surface.Axis : -surface.Axis;
            }
            return true;
        }

        void LateUpdate()
        {
            bool onRopeFeet = ApplyRopeFooting();
            if (model) model.ApplyBalanceArms(transform, onRopeFeet || ridingStack,
                (ordinaryGroundArms || ridingStack) && catchArmFrame != Time.frameCount);
            ApplyItemAlignment();
            if (ApplyRescueAlignment()) { ForgetMount(); return; }
            ApplyCircusAlignment();
            SolveMountedPose();
        }

        void SolveMountedPose()
        {
            if (mountedFrame == Time.frameCount) return;
            mountedFrame = Time.frameCount;
            if (!IsHanging || model == null || !model.Animator.isHuman || !TryHangGrip(out var grip, out var axis, out bool onRope))
            {
                linkedUpper = null;
                ForgetMount();
                return;
            }
            if (mountedPole >= 0 && PoseSwingPassenger(axis)) return;
            linkedUpper = null;
            ApplyHangPose(grip, axis, onRope);
        }

        bool ordinaryGroundArms, ridingStack;
        int catchArmFrame = -1;
        internal void MarkCatchArmPose() => catchArmFrame = Time.frameCount;

        bool ApplyRopeFooting()
        {
            if (!model) return false;
            bool crawling = model.HasRopeCrawl && ropeCrawlState != 0 && rescueExit <= 0f;
            if (!crawling) crawlCourse = null;
            if (!model.HasRopeFooting && !crawling) { model.ReleaseRopeFeet(); return false; }
            bool online = network && network.IsSpawned;
            bool flying = online && !network.IsOwner ? network.IsAirborne : mover.IsAirborne;
            var course = balance && balance.IsActive && !balance.HasFallen && !IsHanging && !flying
                && (!online || network.State == PlayerState.Normal) ? TightropeCourse.Current : null;
            if (!course || !course.TryGetSupportingRope(mover, out int lane))
            {
                crawlCourse = null;
                model.ReleaseRopeFeet();
                return false;
            }
            Vector3 start = course.GetLanePosition(lane, 0f);
            Vector3 direction = (course.GetLanePosition(lane, 1f) - start).normalized;
            float distance = Vector3.Dot(transform.position - start, direction);
            if (!course.TryGetGripGeometry(lane, distance, out var rope, out var center))
            {
                crawlCourse = null;
                model.ReleaseRopeFeet();
                return false;
            }
            bool moving = online ? network.PresentationMoving : mover.IsMoving;
            if (crawling)
            {
                model.ReleaseRopeFeet();
                ApplyRopeCrawl(course, lane, distance, direction, rope, center, moving);
                return false;
            }
            model.ApplyRopeFeet(course, lane, distance, rope, center, transform.forward, moving, Time.deltaTime);
            return true;
        }

        void ApplyHangPose(Vector3 grip, Vector3 axis, bool onRope)
        {
            var animator = model.Animator;
            var left = (condition.LostParts & BodyPart.LeftArm) == 0 ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            var right = (condition.LostParts & BodyPart.RightArm) == 0 ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            int count = (left != null ? 1 : 0) + (right != null ? 1 : 0);
            if (count == 0) return;
            var root = model.transform;
            axis = axis.sqrMagnitude > .0001f ? axis.normalized : transform.right;
            alignmentRotation = root.localRotation;
            rotationAligned = true;
            if (onRope)
            {
                // 양손을 잇는 방향을 줄과 나란히 돌려, 팔만 줄을 가로지르지 않게 한다.
                Vector3 handAxis = Vector3.ProjectOnPlane(count == 2
                    ? Palm(animator, false) - Palm(animator, true) : root.right, Vector3.up);
                Vector3 ropeAxis = Vector3.ProjectOnPlane(axis, Vector3.up);
                if (handAxis.sqrMagnitude > .0001f && ropeAxis.sqrMagnitude > .0001f)
                {
                    // 몸은 줄 방향을 보고 있어 손 방향이 줄과 거의 수직이다. 손 방향 부호로 돌 쪽을 고르면 흔들림마다
                    // 좌우가 뒤집힌다(2026-11-01 버그). 바라볼 쪽을 고정 규칙으로 정한다: 코스 가운데를 본다.
                    var facingAxis = RopeHangHandAxis(ropeAxis, transform.position, transform.forward);
                    if (Vector3.Dot(axis, facingAxis) < 0f) axis = -axis;
                    root.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(handAxis, facingAxis, Vector3.up), Vector3.up) * root.rotation;
                }
            }
            else if (surface.Radius == 0f) grip += Vector3.up * poleGripHeightOffset;
            if (surface.Radius == 0f && onRope && TightropeCourse.Current != null)
                grip -= Vector3.up * (TightropeCourse.Current.Shape.RopeThickness * .5f);
            var frame = Quaternion.LookRotation(axis, Mathf.Abs(Vector3.Dot(axis, Vector3.up)) < .99f ? Vector3.up : transform.forward);
            bool transfer = count == 1 && model.HasHangCut && haveTwoHandFrame && frameOnRope == onRope;
            float load = transfer ? Mathf.SmoothStep(0f, 1f, model.CutAge / .38f) : 1f;
            Vector3 contact = transfer ? grip + frame * (left != null ? mountedLeftPalm : mountedRightPalm) : grip;
            float strength = onRope ? GameSettings.Base.Presentation.RopeHangSwayAngle : GameSettings.Base.Presentation.PoleHangSwayAngle;
            root.rotation = Quaternion.AngleAxis(Mathf.Sin(Time.time * Mathf.PI * 1.6f) * strength, axis) * root.rotation;
            if (load < 1f) root.rotation = Quaternion.Slerp(frame * mountedRotation, root.rotation, load);
            float spread = count == 2 ? .18f : 0f;
            Vector3 leftSite = contact - axis * spread, rightSite = contact + axis * spread;
            Vector3 leftTarget = leftSite, rightTarget = rightSite;
            leftGripVisible = left && surface.Radius > 0f;
            rightGripVisible = right && surface.Radius > 0f;
            if (leftGripVisible) leftTarget = PrepareGrasp(true, onRope, ref leftGrasp, ref leftSite);
            else leftAttachment.Release();
            if (rightGripVisible) rightTarget = PrepareGrasp(false, onRope, ref rightGrasp, ref rightSite);
            else rightAttachment.Release();
            var targetCenter = ((left ? leftTarget : Vector3.zero) + (right ? rightTarget : Vector3.zero)) / count;
            Vector3 leftPalm = Palm(animator, true), rightPalm = Palm(animator, false);
            Vector3 center = ((left != null ? leftPalm : Vector3.zero) + (right != null ? rightPalm : Vector3.zero)) / count;
            Vector3 before = root.localPosition;
            // 이동 루트·충돌체 대신 모델만 옮겨, 매 프레임 재생된 실제 손바닥을 봉/줄 높이에 맞춘다.
            // 팔을 끝까지 편 채 접점을 바꾸면 IK 목표가 도달 범위 밖이 된다. 몸을 조금 올려 팔꿈치 여유를 둔다.
            root.position += targetCenter - center + Vector3.up * .08f;
            if (load < 1f)
                root.position = Vector3.Lerp(grip + frame * mountedRoot, root.position, load);
            // Keep the shoulders within arm's reach even at the extrema of steady sway.
            // Move only the visual root; arm IK is free to redistribute the elbow bend.
            if (leftGripVisible || rightGripVisible || load < 1f)
            {
                var leftReach = ArmReach(animator, true, left, leftTarget);
                var rightReach = ArmReach(animator, false, right, rightTarget);
                var shift = Vector3.zero;
                for (int i = 0; i < 4; i++)
                {
                    var beforeShift = shift;
                    if (leftReach.radius > 0f) shift = leftReach.position + Vector3.ClampMagnitude(shift - leftReach.position, leftReach.radius);
                    if (rightReach.radius > 0f) shift = rightReach.position + Vector3.ClampMagnitude(shift - rightReach.position, rightReach.radius);
                    if ((shift - beforeShift).sqrMagnitude < 1e-10f) break;
                }
                if (leftGripVisible || rightGripVisible)
                {
                    // Settle the shorter-reaching side too, while leaving a bend in the
                    // arm nearest full extension. Either hand may become the sole support.
                    const float loadedExtension = .976f;
                    // Interpolate the arm's extension from the last two-hand pose. Scaling
                    // a root correction instead would compress the elbow again mid-transfer.
                    float extension = transfer ? Mathf.Lerp(left ? mountedLeftExtension : mountedRightExtension,
                        loadedExtension, load) : loadedExtension;
                    float drop = Mathf.Max(HangDrop(leftReach, shift, extension), HangDrop(rightReach, shift, extension));
                    if (leftReach.radius > 0f) drop = Mathf.Min(drop, HangDrop(leftReach, shift, .99f));
                    if (rightReach.radius > 0f) drop = Mathf.Min(drop, HangDrop(rightReach, shift, .99f));
                    shift += Vector3.down * drop;
                    if (count == 2 && leftReach.radius > 0f && rightReach.radius > 0f)
                    {
                        mountedLeftExtension = (leftReach.position - shift).magnitude / leftReach.radius;
                        mountedRightExtension = (rightReach.position - shift).magnitude / rightReach.radius;
                    }
                }
                root.position += shift;
            }
            alignedModel = root;
            alignmentOffset = root.localPosition - before;
            if (left != null) AlignArm(animator, true, leftTarget);
            if (right != null) AlignArm(animator, false, rightTarget);
            if (leftGripVisible) leftGrasp?.AlignSleeveRoll();
            if (rightGripVisible) rightGrasp?.AlignSleeveRoll();
            if (leftGripVisible && !leftAttachment.Reused) leftGrasp?.Close(leftSurface, leftSite);
            if (rightGripVisible && !rightAttachment.Reused) rightGrasp?.Close(rightSurface, rightSite);
            model.RecordHangPose(count == 2);
            if (count == 2)
            {
                var inverse = Quaternion.Inverse(frame);
                mountedRoot = inverse * (root.position - grip);
                mountedRotation = inverse * root.rotation;
                mountedLeftPalm = inverse * ((leftGripVisible ? leftSite : Palm(animator, true)) - grip);
                mountedRightPalm = inverse * ((rightGripVisible ? rightSite : Palm(animator, false)) - grip);
                haveTwoHandFrame = true;
                frameOnRope = onRope;
            }
            else if (!transfer) haveTwoHandFrame = false;
        }

        /// <summary>
        /// 줄 매달림의 손 방향(왼손 → 오른손). 몸은 줄에 수직으로, 코스 가운데 쪽을 바라본다
        /// (왼쪽 줄은 오른쪽, 오른쪽 줄은 왼쪽. 가운데 줄·코스 없음은 줄 왼쪽 = 오른손이 줄 진행 방향).
        /// 위치만으로 정하므로 모든 화면에서 같고 흔들림·애니메이션에 따라 바뀌지 않는다.
        /// </summary>
        internal static Vector3 RopeHangHandAxis(Vector3 ropeAxis, Vector3 position, Vector3 bodyForward)
        {
            ropeAxis = Vector3.ProjectOnPlane(ropeAxis, Vector3.up).normalized;
            // 줄 축의 부호는 의미가 없다. 매달림 시스템이 줄 진행 방향으로 세운 몸 정면에 맞춘다.
            if (Vector3.Dot(ropeAxis, bodyForward) < 0f) ropeAxis = -ropeAxis;
            Vector3 right = Vector3.Cross(Vector3.up, ropeAxis); // 줄 진행 방향의 오른쪽
            var course = TightropeCourse.Current;
            // 줄 축의 부호와 상관없이 코스 오른쪽(GetSide +)과 같은 쪽을 오른쪽으로 쓴다.
            if (course != null && Vector3.Dot(right, Vector3.Cross(Vector3.up, course.Forward)) < 0f) right = -right;
            Vector3 facing = course != null && course.GetSide(position) < -.05f ? right : -right;
            return Vector3.Cross(Vector3.up, facing); // 바라보는 방향의 오른쪽 = 오른손 쪽
        }

        internal static Vector3 Palm(Animator animator, bool left)
        {
            var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (hand == null) return Vector3.zero;
            var finger = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            return finger != null ? Vector3.Lerp(hand.position, finger.position, .7f) : hand.position;
        }

        static BoundingSphere ArmReach(Animator animator, bool left, Transform hand, Vector3 palmTarget)
        {
            if (!hand) return default;
            var upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            if (!upper || !lower) return default;
            return new BoundingSphere(palmTarget - (Palm(animator, left) - hand.position) - upper.position,
                Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position) - .0001f);
        }

        static float HangDrop(BoundingSphere reach, Vector3 shift, float extension)
        {
            if (reach.radius <= 0f) return 0f;
            // Under body weight the supporting elbow retains about 25 degrees of flex.
            Vector3 toWrist = reach.position - shift;
            float loadedReach = extension * reach.radius;
            float vertical = Mathf.Sqrt(Mathf.Max(0f, loadedReach * loadedReach
                - toWrist.x * toWrist.x - toWrist.z * toWrist.z));
            return Mathf.Max(0f, vertical - toWrist.y);
        }

        internal static void AlignArm(Animator animator, bool left, Vector3 contact)
            => AlignArmToContact(animator, left, contact, Vector3.zero);

        static void AlignArmToContact(Animator animator, bool left, Vector3 contact, Vector3 elbowPole)
        {
            var upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (upper == null || lower == null || hand == null) return;
            // 두 관절 길이를 보존한다. 손목·손가락 회전은 원본 매달림 애니메이션을 유지한다.
            for (int iteration = 0; iteration < 2; iteration++)
            {
                Vector3 target = contact - (Palm(animator, left) - hand.position);
                Vector3 from = lower.position - upper.position;
                Vector3 toHand = hand.position - lower.position;
                float a = from.magnitude, b = toHand.magnitude;
                Vector3 direction = target - upper.position;
                float distance = direction.magnitude;
                if (a < .0001f || b < .0001f || distance < .0001f) return;
                direction /= distance;
                distance = Mathf.Clamp(distance, Mathf.Abs(a - b) + .0001f, a + b - .0001f);
                Vector3 bend = Vector3.ProjectOnPlane(elbowPole == Vector3.zero ? from : elbowPole, direction);
                if (bend.sqrMagnitude < .000001f) bend = Vector3.ProjectOnPlane(-animator.transform.forward, direction);
                if (bend.sqrMagnitude < .000001f) bend = Vector3.ProjectOnPlane(animator.transform.right, direction);
                float along = (a * a + distance * distance - b * b) / (2f * distance);
                Vector3 elbow = upper.position + direction * along + bend.normalized * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
                Quaternion wrist = hand.rotation;
                upper.rotation = Quaternion.FromToRotation(from, elbow - upper.position) * upper.rotation;
                lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, target - lower.position) * lower.rotation;
                hand.rotation = wrist;
            }
        }

        void OnDisable()
        {
            ClearItemVisual();
            ResetTravelMotion();
            if (slot != null) slot.ModelChanged -= BindModel;
            if (condition != null) condition.Changed -= Changed;
            if (mover != null) mover.Teleported -= ResetTravelMotion;
            NetworkPlayer.Restarted -= Restarted;
            NetworkPlayer.Revived -= Restarted;
            if (model != null) model.ClearPieces();
            if (detached != null) detached.ClearPieces();
            model = null;
            detached = null;
        }
    }
}

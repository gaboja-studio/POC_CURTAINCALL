using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using CurtainCall.Tightrope;
using Unity.Netcode.Components;
using UnityEngine;

namespace CurtainCall.HumanCannon
{
    /// <summary>소유자 화면의 탑승 고정/발사 이동. 위치 공유는 기존 NetworkTransform을 그대로 쓴다.</summary>
    [DefaultExecutionOrder(-25)]
    public sealed partial class HumanCannonPilot : MonoBehaviour
    {
        readonly CannonInputLatch latch = new();
        readonly CannonAirControl airControl = new();
        HumanCannonSystem system;
        NetworkPlayer player;
        PlayerMover mover;
        PlayerCondition condition;
        PlayerController controller;
        HumanCannonControlScheme scheme;
        PlayerControlScheme previousScheme;
        bool previousAssigned;
        bool previousSimulation;
        int stationIndex = -1;
        int flightStationIndex = -1;
        uint launchRevision;
        uint flightSegment;
        bool awaitingBounce;
        bool awaitingLanding;
        double flightReplyDeadline;
        bool rejectedSurface;
        Vector3 velocity;
        Vector3 flightForward;
        float airControlSpeed;
        bool trampolineFlight;
        bool steerPoleMomentum;
        Vector3 returnPosition;
        Quaternion returnRotation;
        bool hasReturnPose;
        public bool IsFlying { get; private set; }
        public Vector3 FlightVelocity => velocity;
        public bool IsDriving => stationIndex >= 0 || IsFlying || groundRequest.Pending || onTransport;

        /// <summary>이 플레이어에 연결된 원본 조작 인스턴스. 다른 구간 조작을 마친 뒤 같은 Pilot으로 복귀할 때 쓴다.</summary>
        public PlayerControlScheme ControlScheme => scheme;

        internal void Initialize(HumanCannonSystem owner, NetworkPlayer local)
        {
            system = owner;
            player = local;
            mover = GetComponent<PlayerMover>();
            condition = GetComponent<PlayerCondition>();
            controller = GetComponent<PlayerController>();
            previousAssigned = controller.HasAssignedScheme;
            previousScheme = controller.Scheme;
            scheme = ScriptableObject.CreateInstance<HumanCannonControlScheme>();
            scheme.hideFlags = HideFlags.DontSave;
            scheme.Pilot = this;
            controller.SetScheme(scheme);
        }

        internal void ReadInput(in PlayerInputFrame input)
        {
            airControl.Clear();
            if (system == null || player.State != PlayerState.Normal || InputGate.IsBlocked) return;
            if (groundRequest.Pending || awaitingLanding) return;
            if (ReadPoleInput(input)) return;
            if (IsFlying)
            {
                // 확정된 비행 입력은 발판·운반 장치의 별도 복귀 동기화 대기에 막히면 안 된다.
                airControl.SetInput(new Vector2(input.Posture, input.Move), Time.frameCount);
                return;
            }
            if (input.UseDevicePressed && TryHandleCarryInput(input)) return;
            if (HumanCannonRouteSystem.Current != null && HumanCannonRouteSystem.Current.ReadInput(player, input)) return;
            if (TryHandleCarryInput(input)) return;
            if (stationIndex >= 0)
            {
                var action = CommonInteractionSelection.Allows(player, system)
                    ? latch.Read(input.InteractTapped, input.InteractLongPressed, input.InteractHoldProgress,
                        input.ActionPressed, input.ActionHeld) : CannonAction.Sync;
                if (action != CannonAction.Sync) system.Request(stationIndex, action);
            }
            else if (input.InteractTapped) TryRequestNearbyCannon();
        }

        internal bool TryRequestNearbyCannon()
        {
            if (system == null || player == null || IsDriving || InputGate.IsBlocked) return false;
            int nearest = system.FindBoardableStation(player);
            if (nearest < 0 || !CommonInteractionSelection.Consume(player, system.Station(nearest))) return false;
            system.Request(nearest, CannonAction.Board);
            return true;
        }

        // The active control scheme can change from platform to rope without changing ownership of the device.
        internal bool TryHandleCarryInput(in PlayerInputFrame input)
        {
            if (system == null || player == null || player.State != PlayerState.Normal
                || InputGate.IsBlocked || IsDriving || IsHoldingPole || awaitingLanding) return false;
            var carried = HumanCannonCarry.Held(player.OwnerClientId);
            if (carried != null)
            {
                var action = latch.Read(input.InteractTapped, input.InteractLongPressed, input.InteractHoldProgress);
                if (action == CannonAction.Cancel && CommonInteractionSelection.Consume(player, carried))
                    carried.RequestDrop();
                else if (input.UseDevicePressed) carried.RequestUse();
                return true;
            }
            if (!input.InteractTapped) return false;
            var target = HumanCannonCarry.SelectedGrabbable(player);
            if (target == null || !CommonInteractionSelection.Consume(player, target)) return false;
            target.RequestGrab();
            return true;
        }

        internal void SeatAt(int index)
        {
            if (stationIndex == index) return;
            airControl.Clear();
            // 소유자 화면에서 실제로 탑승하기 직전의 위치를 보관한다.
            // 호스트가 보간 중인 원격 위치는 네트워크 지연만큼 과거일 수 있다.
            returnPosition = transform.position;
            returnRotation = transform.rotation;
            hasReturnPose = true;
            CurtainCall.Tightrope.PiggybackSystem.Current?.GetComponent<CurtainCall.Tightrope.PiggybackFollow>()?.ReleaseForDevice(player);
            TakeMovement();
            stationIndex = index;
            IsFlying = false;
            latch.Reset();
            var seat = system.Station(index).Seat;
            Teleport(seat.position, seat.rotation);
        }

        internal void Launch(int index, uint revision, Vector3 position, Quaternion rotation, Vector3 launchVelocity)
        {
            airControl.Clear();
            steerPoleMomentum = false;
            airControl.BeginPoleFlight(0f);
            CurtainCall.Tightrope.PiggybackSystem.Current?.GetComponent<CurtainCall.Tightrope.PiggybackFollow>()?.ReleaseForDevice(player);
            TakeMovement();
            stationIndex = -1;
            flightStationIndex = index;
            launchRevision = revision;
            flightSegment = 0;
            trampolineFlight = false;
            awaitingBounce = awaitingLanding = rejectedSurface = false;
            IsFlying = true;
            hasReturnPose = false;
            velocity = launchVelocity;
            flightForward = mover.CourseForward;
            var station = index >= 0 ? system.Station(index) : null;
            airControlSpeed = station != null ? station.AirControlSpeed : 0f;
            Teleport(position, rotation);
        }

        internal void Cancel(Vector3 position, Quaternion rotation)
        {
            Teleport(hasReturnPose ? returnPosition : position, hasReturnPose ? returnRotation : rotation);
            ReleaseMovement();
        }

        internal void StartCarrying()
        {
            ReleaseMovement();
            latch.Reset();
        }

        internal void Rebound(int index, uint revision, uint segment, Vector3 contact, float upwardSpeed, bool fromTrampoline = false)
        {
            if (!MatchesFlight(index, revision, segment)) return;
            flightSegment++;
            if(fromTrampoline) player?.ResetEquipmentAirCycle();
            awaitingBounce = awaitingLanding = rejectedSurface = false;
            // 반동은 자동 전진 관성만 없앤다. WASD 보정은 누르는 동안 계속 적용한다.
            velocity = Vector3.up * upwardSpeed;
            trampolineFlight = fromTrampoline;
            if (fromTrampoline) airControlSpeed = GameSettings.Trampoline.AirControlSpeed;
            steerPoleMomentum = false;
            airControl.Clear();
            airControl.BeginPoleFlight(0f);
            Teleport(contact + Vector3.up * 0.05f, transform.rotation);
        }

        internal void RejectRebound(int index, uint revision, uint segment)
        {
            if (!MatchesFlight(index, revision, segment)) return;
            awaitingBounce = false;
            rejectedSurface = true;
        }

        internal void CompleteLanding(int index, uint revision, uint segment)
        {
            if (!MatchesFlight(index, revision, segment)) return;
            player?.ResetEquipmentAirCycle();
            ReleaseMovement();
            // 호스트가 확정한 실제 착지다. 이전 점프/옆줄 목표 없이 지지면 조작으로 인계한다.
            if (mover != null) mover.ResetExternalMotion(false);
        }

        internal void ReleaseSyncedSeat(int index)
        {
            if (stationIndex == index) ReleaseMovement();
        }

        internal void ReleaseFlight(int index, uint revision, uint segment)
        {
            if (MatchesFlight(index, revision, segment)) ReleaseMovement();
        }

        internal void ResumeAfterRejectedLanding(int index, uint revision, uint segment)
        {
            if (MatchesFlight(index, revision, segment)) awaitingLanding = false;
        }

        internal void ResetAfterRestart()
        {
            ReleaseMovement();
            // 늦은 발사/취소 응답이 먼저 위치를 옮겼어도 R의 출발 위치로 복구한다.
            if (mover != null && player != null && player.State == PlayerState.Normal) mover.ResetToStart();
            InputGate.RequireRelease();
        }

        bool MatchesFlight(int index, uint revision, uint segment) =>
            IsFlying && flightStationIndex == index && launchRevision == revision && flightSegment == segment;

        void TakeMovement()
        {
            if (!IsDriving) previousSimulation = mover.Simulated;
            mover.ClearPendingInput(); // 달리기·앉기 요청도 함께 비운다
            mover.TryStand(); // 대포가 이동을 맡는 동안 자세는 바뀌지 않으므로 공간이 있으면 일어선 채로 맡긴다(막혀 있으면 앉은 채 유지)
            mover.Simulated = false;
        }

        public void ClearMotionForInspection() => ReleaseMovement();

        internal void ReleaseMovement()
        {
            airControl.Clear();
            bool captured = player != null && player.State == PlayerState.EscapeCaptured;
            if (mover != null && IsDriving)
            {
                mover.ClearPendingInput();
                if (!captured) mover.Simulated = previousSimulation;
            }
            stationIndex = -1;
            if (IsHoldingPole && !captured && TryGetComponent(out PlayerBalance balance)) balance.IsSuspended = false;
            HeldPole = -1;
            onTransport = false;
            groundRequest.Cancel();
            groundSource = null;
            flightStationIndex = -1;
            launchRevision = 0;
            flightSegment = 0;
            awaitingBounce = awaitingLanding = rejectedSurface = false;
            IsFlying = false;
            velocity = Vector3.zero;
            flightForward = Vector3.zero;
            airControlSpeed = 0f;
            trampolineFlight = false;
            steerPoleMomentum = false;
            hasReturnPose = false;
        }

        void Update()
        {
            UpdateCannonView();
            if (player == null || !player.IsSpawned || player.State != PlayerState.Normal)
            {
                ReleaseMovement();
                return;
            }
            SampleGroundJump();
        }

        const double FlightReplyGraceSeconds = 2d;

        void SimulateFlight()
        {
            if (IsHoldingPole) return;
            if (awaitingLanding && Time.unscaledTimeAsDouble >= flightReplyDeadline) awaitingLanding = false;
            if (awaitingBounce && (HumanCannonTrampoline.Current == null || Time.unscaledTimeAsDouble >= flightReplyDeadline))
            {
                awaitingBounce = false;
                rejectedSurface = true;
            }
            if (!IsFlying || awaitingBounce || awaitingLanding || mover == null || !mover.Body.enabled) return;
            float dt = Time.deltaTime;
            float gravity = GameSettings.Base.Character.Gravity;
            // 입력이 막혀도 탄도는 계속된다. 보정은 이번 프레임의 수평 변위에만 더한다.
            float controlMultiplier = trampolineFlight ? 1f : GameSettings.Base.BodyDamage.MoveMultiplier(condition != null ? condition.LostLegCount : 0);
            if(BalloonPantsActive) controlMultiplier *= GameSettings.PerformanceEquipment.balloonSteering;
            Vector3 inputForward = cannonView != null && cannonView.UsesMouseLook ? cannonView.ViewForward : flightForward;
            float controlLimit = steerPoleMomentum ? poleFlightSpeedLimit
                : Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude + airControlSpeed * controlMultiplier;
            Vector3 correction = airControl.ConsumePoleVelocity(Time.frameCount, InputGate.IsBlocked, inputForward,
                airControlSpeed * controlMultiplier, velocity, controlLimit, dt);
            Vector3 wind = HumanCannonHazardCourse.Current != null
                ? HumanCannonHazardCourse.Current.WindVelocity(transform.position, mover.BodyHeight, true) : Vector3.zero;
            Vector3 displacement = BallisticMotion.Step(ref velocity, correction + wind, gravity, dt);
            displacement = ApplyBalloonPants(displacement);
            if (HumanCannonPoleSystem.Current != null)
                displacement = HumanCannonPoleSystem.Current.ConstrainFlight(transform.position, displacement, mover.BodyRadius);
            var trampoline = HumanCannonTrampoline.Current;
            if (!rejectedSurface && trampoline != null && !trampoline.GrabPending(player) &&
                trampoline.TryContact(transform.position, transform.position + displacement, mover.BodyRadius, mover.BodyHeight, out var contact))
            {
                // 호스트 반동 응답 전에는 바닥 사망을 요청하지 않는다. R/사망은 이 대기도 해제한다.
                awaitingBounce = true;
                flightReplyDeadline = Time.unscaledTimeAsDouble + FlightReplyGraceSeconds;
                Teleport(contact + Vector3.up * 0.05f, transform.rotation);
                trampoline.RequestBounce(flightStationIndex, launchRevision, flightSegment, contact);
                return;
            }
            Vector3 previousFeet = transform.position;
            var collision = mover.Body.Move(displacement);
            if ((collision & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
            // 동료 몸에 부딪혀 옆으로 밀려도 머리 위 착지로 보도록 충돌 전 의도한 경로로 판정한다.
            if (trampolineFlight && velocity.y < 0f && PiggybackSystem.Current is { } stack
                && stack.FindLandingTarget(player, mover, previousFeet + displacement, out var contactOnHead, previousFeet) != null)
            {
                awaitingLanding = true;
                flightReplyDeadline = Time.unscaledTimeAsDouble + FlightReplyGraceSeconds;
                system.RequestLanding(flightStationIndex, launchRevision, flightSegment, contactOnHead, piggyback: true);
                return;
            }
            // 운반자의 정상 몸 점프는 여기로 들어오지 않는다. 코스 밖으로 떨어진 비행도 종료한다.
            if (ShouldReportLanding(mover, collision, velocity.y, transform.position))
            {
                // 호스트가 쿠션/일반 바닥을 확정할 때까지 착지 위치와 비행 식별자를 유지한다.
                awaitingLanding = true;
                flightReplyDeadline = Time.unscaledTimeAsDouble + FlightReplyGraceSeconds;
                system.RequestLanding(flightStationIndex, launchRevision, flightSegment, transform.position);
            }
        }

        internal static bool ShouldReportLanding(PlayerMover mover, CollisionFlags collision, float verticalSpeed, Vector3 feet)
            => CurtainCall.Damage.CommonDamageRules.IsBelowWorldDeathY(feet.y)
                || (collision & CollisionFlags.Below) != 0 && verticalSpeed <= 0f
                    && HumanCannonSystem.IsSafeLandingSurface(mover, feet);

        void LateUpdate()
        {
            // 운반자 Update → 장치 LateUpdate(-30) → 비행 sweep(-25) 순서다.
            SimulateFlight();
            ApplyGroundWind();
            UpdatePolePose();
            DetectGroundBounce();
            if (stationIndex < 0 || system == null) return;
            var station = system.Station(stationIndex);
            if (station == null || !station.isActiveAndEnabled) return;
            var seat = station.Seat;
            transform.SetPositionAndRotation(seat.position, seat.rotation);
        }

        void Teleport(Vector3 position, Quaternion rotation)
        {
            var body = mover.Body;
            bool wasEnabled = body.enabled;
            body.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            body.enabled = wasEnabled;
            // CharacterController를 다시 켜면 플레이어끼리의 충돌 무시도 다시 연결해야 한다.
            if (wasEnabled)
                foreach (var other in PlayerMover.All)
                    if (other != mover && other.Body != null) Physics.IgnoreCollision(body, other.Body, true);
            var sync = GetComponent<NetworkTransform>();
            if (sync != null && sync.IsSpawned && sync.CanCommitToTransform)
                sync.Teleport(position, rotation, transform.localScale);
        }

        void ApplyGroundWind()
        {
            if (IsDriving || player == null || !player.IsSpawned || player.State != PlayerState.Normal
                || mover == null || !mover.Simulated || !mover.Body.enabled || HumanCannonHazardCourse.Current == null) return;
            Vector3 wind = HumanCannonHazardCourse.Current.WindVelocity(transform.position, mover.BodyHeight, mover.IsAirborne);
            if (wind.sqrMagnitude <= 0) return;
            // 접지 중 추가 Move가 접지 플래그를 지우지 않도록 작은 아래쪽 접촉만 유지한다.
            mover.Body.Move(wind * Time.deltaTime + (mover.Body.isGrounded ? Vector3.down * 0.001f : Vector3.zero));
        }

        internal void Detach()
        {
            DestroyCannonView();
            ReleaseMovement();
            if (scheme != null && controller != null && controller.Scheme == scheme)
                controller.SetScheme(previousAssigned ? previousScheme : null);
            if (scheme != null) Destroy(scheme);
            scheme = null;
            system = null;
        }

        void OnDestroy() => Detach();
    }
}

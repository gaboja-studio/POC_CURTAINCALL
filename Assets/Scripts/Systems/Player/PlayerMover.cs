using System;
using System.Collections.Generic;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Player
{
    /// <summary>점프 종류. 착지했을 때 균형 충격을 고르는 데 쓴다.</summary>
    public enum JumpKind
    {
        None,
        /// <summary>제자리 점프(기본 액션).</summary>
        InPlace,
        /// <summary>옆줄로 건너뛰기.</summary>
        Lane,
        /// <summary>점프 없이 발밑이 없어져 떨어짐.</summary>
        Fall,
    }

    /// <summary>
    /// 동작 부품: 코스 이동, 제자리 점프, 옆줄 점프. 키도 콘텐츠도 모르고, 조작 규칙이 함수를 불러 움직인다.
    /// 전진 방향은 카메라가 아니라 월드에 정해진 코스 방향(목적지 쪽)이다.
    /// 기본적으로 공중에서는 뛴 순간의 수평 움직임을 유지한다. FreeAirControl을 켠 일반 이동은 체공 중에도 조작한다.
    /// 옆줄 점프의 허용 여부·착지 판정(줄 유무·합체·보정)은 외줄 기능이 <see cref="LaneJumpFilter"/> 등으로 붙인다.
    /// 목마 중 점프 규칙은 목마 기능이 정한다.
    /// 플레이어끼리는 물리로 밀지 않는다: 몸통 충돌을 끄고, 같은 줄 앞뒤에 다른 플레이어가 있으면 닿기 직전까지만 간다.
    /// 걷기·몸통 크기는 세팅(<see cref="GameSettings"/>)에서 읽는다. 점프 높이·부상 배율·중력은 이륙 때 고정하며,
    /// 줄 위 높이·속도는 콘텐츠 override가 없으면 게임 기본 · 캐릭터 세팅, 줄 간격은 외줄 세팅을 쓴다.
    /// 달리기·앉기(<see cref="SetLocomotionInput"/>): 속도 = 기본 × 부상 배율 × 자세 배율, 앉으면 제자리 점프 금지·몸통이 발 기준으로 낮아지고,
    /// 머리 위가 막혀 있으면 떼도 앉은 채 유지한다(2026-10-19 PM, 배율·비율 = 게임 기본 · 캐릭터).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMover : MonoBehaviour
    {
        [Tooltip("목적지. 지정하면 시작 위치에서 이 지점을 향하는 방향이 전진이 된다.")]
        [SerializeField] Transform destination;

        [Tooltip("목적지가 없을 때 쓰는 월드 전진 방향. 높이(Y)는 무시한다.")]
        [SerializeField] Vector3 courseDirection = Vector3.forward;

        [Tooltip("임시(목마 기능 구현 전): 옆줄 점프 도착점이 다른 플레이어 몸통과 겹치면 점프하지 않는다. 목마 기능이 합체로 바꿀 때 끈다.")]
        [SerializeField] bool blockLaneJumpOntoPlayer = true;

        static readonly List<PlayerMover> active = new();
        static readonly Collider[] headroomHits = new Collider[16];
        static readonly RaycastHit[] groundHits = new RaycastHit[16];

        CharacterController controller;
        ConveyorSurface conveyorSupport;
        bool refreshGroundAfterTransition;
        float moveInput;
        float sideInput; // 일반 이동의 옆 입력(+1 오른쪽)
        bool sprintInput;
        bool crouchInput;
        bool jumpRequested;
        double jumpBufferedUntil = double.NegativeInfinity;
        int laneJumpRequested;
        Vector3 startPosition;
        Quaternion startRotation;
        float verticalSpeed;
        Vector3 groundVelocity; // 땅에서의 수평 속도
        Vector3 airVelocity;
        Vector3 sprintJumpVelocity; // 이륙 때의 달리기 속도와 방향. 현재 부상 배율은 공중에서 따로 적용한다.
        Vector3 unsupportedSlideVelocity;
        float laneTargetSide;   // 옆줄 점프 도착 줄의 옆 좌표(CourseRight 방향 월드 좌표)
        bool laneAlongLimited;  // 옆줄 점프 착지 지점을 앞뒤로 보정했으면 그 거리에서 멈춘다
        float laneTargetAlong;  // 보정한 착지 지점의 앞뒤 좌표(CourseForward 방향 월드 좌표)
        float laneSpacing;      // 옆줄 점프 거리. 외줄 코스가 자기 줄 간격으로 맞춘다

        static BaseGameSettings.CharacterSettings Character => GameSettings.Base.Character;

        /// <summary>땅에서 떨어질 때(true)·착지할 때(false) 보낸다. 점프·낙하 모두 포함. 착지 알림 때 <see cref="CurrentJump"/>는 아직 남아 있다.</summary>
        public event Action<bool> AirborneChanged;

        /// <summary>출발 위치 복귀 등으로 위치를 순간이동했을 때. 온라인 위치 공유가 보간 없이 옮기는 데 쓴다.</summary>
        public event Action Teleported;

        /// <summary>공중에 있는지.</summary>
        public bool IsAirborne { get; private set; }

        /// <summary>지금 공중에 있는 이유. 땅에서는 None.</summary>
        public JumpKind CurrentJump { get; private set; }

        /// <summary>옆줄 점프 중 고정된 방향(-1 왼쪽, +1 오른쪽). 옆줄 점프가 아니면 0.</summary>
        public int LaneJumpDirection { get; private set; }

        /// <summary>
        /// 옆줄 점프를 해도 되는지 묻는 함수(방향 → 허용). 비어 있으면 항상 허용.
        /// 외줄 기능이 "그 방향에 착지할 줄이 있는지·불타지 않는지·내 위에 사람이 없는지"를 여기서 판단한다. 허용하지 않으면 입력을 무시한다.
        /// </summary>
        public Func<int, bool> LaneJumpFilter { get; set; }

        /// <summary>
        /// 옆줄 점프를 뛰는 순간 착지 지점을 코스 앞뒤로 얼마나 옮길지 묻는 함수(방향 → 미터, 음수면 뒤쪽). 비어 있으면 0.
        /// 외줄 기능이 착지 자리에 동료가 있을 때 뒤쪽으로 보정하는 데 쓴다. 공중 이동 속도에 더해 착지까지 고정된다.
        /// </summary>
        public Func<int, float> LaneLandingShift { get; set; }
        public Func<int, Vector3?> LaneLandingTarget { get; set; }
        public Action<int> LaneJumpStarting { get; set; }

        /// <summary>이번 프레임 땅에서 코스 이동 중인지(조작 잠금 반영). 균형의 이동 중 흔들림 판정에 쓴다.</summary>
        public bool IsMoving { get; private set; }

        /// <summary>이번 프레임 코스 이동 입력. +1 전진, -1 후진. 매 프레임 넣어야 하며 넣지 않으면 정지. 공중 조작은 FreeAirControl이 허용한다.</summary>
        public void SetMoveInput(float forward) => moveInput = Mathf.Clamp(forward, -1f, 1f);

        /// <summary>
        /// 이번 프레임 일반 이동 입력(<see cref="FreeMovement"/>일 때). 코스 기준 옆(+1 오른쪽)·앞(+1 전진). 대각선도 같은 속도.
        /// 매 프레임 넣어야 하며 공중에서는 FreeAirControl을 켰을 때 반영한다.
        /// </summary>
        public void SetMoveInput(float side, float forward)
        {
            sideInput = Mathf.Clamp(side, -1f, 1f);
            moveInput = Mathf.Clamp(forward, -1f, 1f);
        }

        /// <summary>
        /// 이번 프레임 달리기·앉기 요청(누르고 있는지). 매 프레임 넣어야 하며 넣지 않으면 요청이 없는 것으로 본다(조작 규칙이 바뀌면 자동으로 풀린다).
        /// 앉기 요청이 달리기보다 우선한다. 앉기를 떼도 머리 위가 막혀 있으면 일어날 때까지 앉은 상태(<see cref="IsCrouched"/>)를 유지한다.
        /// </summary>
        public void SetLocomotionInput(bool sprint, bool crouch)
        {
            sprintInput = sprint;
            crouchInput = crouch;
        }

        /// <summary>실제로 앉아 있는지(앉기 요청과 다르다: 떼도 머리 위가 막혀 있으면 계속 앉아 있다). 앉으면 느리게 걷고 제자리 점프를 할 수 없다.</summary>
        public bool IsCrouched { get; private set; }

        /// <summary>지금 달리는 배율을 쓰는지. 앉아 있으면 달리지 않는다.</summary>
        public bool IsSprinting { get; private set; }

        /// <summary>
        /// 자세 때문에 줄어든 높이 비율(0~1). 서 있으면 1. 겉모습·1인칭 눈높이가 같이 낮아지는 데 쓴다.
        /// 부상으로 이미 낮아진 높이(<see cref="BodyHeightOverride"/>)를 기준으로 하므로 부상 높이를 두 번 줄이지 않는다.
        /// </summary>
        public float PostureHeightScale
        {
            get
            {
                float standing = StandingHeight;
                return controller != null && standing > 0.0001f ? Mathf.Clamp01(controller.height / standing) : 1f;
            }
        }

        /// <summary>남의 캐릭터(<see cref="Simulated"/>가 꺼짐)의 앉은 상태를 소유자가 보낸 값으로 맞춘다. 공간 검사는 소유자가 이미 했다.</summary>
        public void SetRemoteCrouched(bool crouched)
        {
            if (Simulated) return;
            IsCrouched = crouched;
            IsSprinting = false;
        }

        /// <summary>앉아 있으면 머리 위 공간이 있을 때만 일어선다. 대포 탑승처럼 이동을 다른 기능에 맡기기 직전에 부른다. 일어섰거나 원래 서 있으면 true.</summary>
        public bool TryStand()
        {
            crouchInput = false;
            IsSprinting = false;
            if (!IsCrouched) return true;
            if (!HasHeadroom(StandingHeight)) return false;
            IsCrouched = false;
            ApplyBodySize();
            return true;
        }

        /// <summary>
        /// 일반 이동(플랫폼): 코스 기준 8방향으로 걷고 이동 방향을 바라본다. 끄면 줄타기 이동(코스 앞뒤만, 코스 정면 바라봄).
        /// 옆줄 점프는 줄타기 이동에서만 한다.
        /// </summary>
        public bool FreeMovement { get; set; }

        /// <summary>일반 이동의 점프·낙하 중에도 매 프레임 방향 입력을 반영한다. 기본 꺼짐이며 옆줄 점프에는 적용하지 않는다.</summary>
        public bool FreeAirControl { get; set; }

        /// <summary>공간 정책으로 플레이어 간 이동 제한만 무시한다. 벽·바닥 등 환경 충돌은 유지한다.</summary>
        public bool IgnorePlayerBlocking { get; set; }

        /// <summary>
        /// 다른 플레이어가 이 플레이어 몸통을 통과하는지. 켜면 플레이어끼리 막기·옆줄 착지 겹침 검사에서 빠지고, 래그돌 등 물체와도 부딪히지 않는다.
        /// 예: 추락하면 모델은 래그돌로 떨어져 나가고 보이지 않는 몸통만 남으므로 외줄 기능이 켠다. 재시작하면 끈다.
        /// </summary>
        public bool PassThrough
        {
            get => passThrough || ParkedAtPerformanceFinish || OutOfPlay;
            set
            {
                passThrough = value;
                if (controller != null) controller.detectCollisions = !PassThrough;
            }
        }

        bool passThrough;
        bool outOfPlay;
        /// <summary>
        /// 확정된 사망·리타이어·포획 몸통(모든 화면). 탈출로에서 던져진 시체가 줄·바닥에 남아 겉모습이 사라진 뒤에도
        /// 보이지 않는 몸통이 산 사람을 막지 않게 한다. 장소별 기능이 <see cref="PassThrough"/>를 덮어써도 유지된다.
        /// </summary>
        internal bool OutOfPlay
        {
            get => outOfPlay;
            set
            {
                outOfPlay = value;
                if (controller != null) controller.detectCollisions = !PassThrough;
            }
        }
        bool parkedAtPerformanceFinish;
        internal bool ParkedAtPerformanceFinish
        {
            get => parkedAtPerformanceFinish;
            set
            {
                parkedAtPerformanceFinish = value;
                if (controller != null) controller.detectCollisions = !PassThrough;
            }
        }

        /// <summary>
        /// 이동 속도 배율(×, 0 이상). 줄 위·플랫폼 걷기 속도에 곱한다. 기본 1.
        /// 예: 두 다리를 잃으면 신체 손상 기능이 기어가기 배율을 넣는다.
        /// </summary>
        public float SpeedMultiplier
        {
            get => speedMultiplier;
            set => speedMultiplier = Mathf.Max(0f, value);
        }

        float speedMultiplier = 1f;

        /// <summary>콘텐츠의 줄 위 기본 이동 속도(m/s). 0 이하면 공통 세팅. 부상 배율과 별도로 적용한다.</summary>
        public float CourseSpeedOverride { get; set; }

        /// <summary>줄 위 점프 중력 배율. 점프 높이는 보존한다. 기본 1, 플랫폼에는 적용하지 않는다.</summary>
        public float CourseJumpGravityMultiplier { get; set; } = 1f;

        /// <summary>콘텐츠의 줄 위 기본 점프 높이(m). 0 이하면 공통 세팅. 플랫폼은 무시하며 부상 배율은 별도로 곱한다.</summary>
        public float CourseJumpHeightOverride { get; set; }

        float jumpGravity, jumpHeight;
        bool turnJumpRequested;
        Quaternion turnJumpStart;
        double turnJumpAt;
        float turnJumpDuration;
        Vector3 laneFlightRight, laneFlightForward;
        double laneFlightUntil;
        public bool IsPlannedLaneFlight => CurrentJump == JumpKind.Lane && Time.timeAsDouble <= laneFlightUntil;

        /// <summary>외줄 진행 방향과 몸을 즉시 180도 바꾼다. 진행 중인 점프 궤적은 유지한다.</summary>
        public void ReverseCourseDirection()
        {
            var direction = -CourseForward;
            CourseForwardOverride = direction;
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }

        internal void RequestRopeTurnJump()
        {
            if (!FreeMovement && !IsAirborne && ControlEnabled && Simulated && !InputGate.IsBlocked)
                turnJumpRequested = true;
        }

        float LaunchGravity => Character.Gravity * (FreeMovement ? 1f : Mathf.Max(0.1f, CourseJumpGravityMultiplier));
        float EffectiveGravity => CurrentJump != JumpKind.None && jumpGravity > 0f ? jumpGravity : LaunchGravity;
        float LaunchHeight => (FreeMovement || CourseJumpHeightOverride <= 0f ? Character.JumpHeight : CourseJumpHeightOverride) * jumpHeightMultiplier;
        float EffectiveJumpHeight => CurrentJump != JumpKind.None ? jumpHeight : LaunchHeight;

        /// <summary>현재 점프에 적용되는 중력(m/s²). 목마 위 제자리 점프도 같은 높이·체공 규칙을 쓴다.</summary>
        public float JumpGravity => EffectiveGravity;

        /// <summary>
        /// 점프 높이 배율(×, 0 이상). 콘텐츠가 고른 높이 또는 게임 기본 · 캐릭터 높이에 곱한다. 기본 1.
        /// 예: 다리를 잃으면 신체 손상 기능이 다리 단계별 배율을 넣는다(부상 기획: 탐색·공연 공통).
        /// </summary>
        public float JumpHeightMultiplier
        {
            get => jumpHeightMultiplier;
            set => jumpHeightMultiplier = Mathf.Max(0f, value);
        }

        float jumpHeightMultiplier = 1f;

        /// <summary>제자리 점프를 할 수 있는지. 끄면 점프 요청을 무시한다. 기본 켜짐.</summary>
        public bool JumpAllowed { get; set; } = true;

        /// <summary>옆줄 점프를 할 수 있는지. 끄면 옆줄 점프 요청을 무시한다(제자리 점프로 바뀌지 않음). 기본 켜짐.</summary>
        public bool LaneJumpAllowed { get; set; } = true;

        /// <summary>
        /// 몸통(캡슐) 높이를 세팅 대신 이 값(m)으로 쓴다. 0 이하면 세팅 값. 발 위치는 그대로다.
        /// 예: 두 다리를 잃어 기어가면 신체 손상 기능이 낮은 높이를 넣는다.
        /// </summary>
        public float BodyHeightOverride { get; set; }

        /// <summary>제자리 점프를 요청한다. 착지 직전 입력은 Base의 공통 유예 시간 동안 보관한다.</summary>
        public void RequestJump()
        {
            if (!ControlEnabled || !Simulated || InputGate.IsBlocked) return;
            jumpRequested = true;
            jumpBufferedUntil = Time.timeAsDouble + GameSettings.Base.Input.JumpInputBuffer;
        }

        /// <summary>옆줄 점프를 요청한다(-1 왼쪽, +1 오른쪽). 땅에 있고 조작이 켜져 있고 <see cref="LaneJumpFilter"/>가 허용할 때만 뛴다. 방향은 뛴 순간 고정된다.</summary>
        public void RequestLaneJump(int direction) => laneJumpRequested = Math.Sign(direction);

        /// <summary>
        /// 땅에 없어도 지금 자리에서 제자리 점프를 바로 시작한다(예: 목마 맨 위 앞·뒤 분리 점프). 이동을 계산 중(<see cref="Simulated"/>)이어야 한다.
        /// <paramref name="alongSpeed"/>: 코스 앞(+)·뒤(−) 수평 속도(m/s), 착지까지 고정. 높이·공중·착지 처리는 보통 점프와 같다.
        /// </summary>
        bool directionalLaunchPending;

        public void LaunchJump(float alongSpeed) => StartDirectionalJump(CourseForward * alongSpeed, false);

        internal void StartDirectionalJump(Vector3 horizontalVelocity, bool preserveFirstStep = true)
        {
            groundVelocity = Vector3.ProjectOnPlane(horizontalVelocity, Vector3.up);
            IsMoving = false;
            StartJump(JumpKind.InPlace, 0);
            sprintJumpVelocity = Vector3.zero;
            airVelocity = groundVelocity; // 방향 하차의 명시적인 발사 속도는 일반 공중 입력으로 덮지 않는다.
            directionalLaunchPending = preserveFirstStep;
        }

        /// <summary>봉 등 외부 이동과 인계할 때 이전 점프·옆줄 목표를 비운다. 위치·조작 규칙은 바꾸지 않는다.</summary>
        public void LaunchBounce(float speed)
        {
            if (!float.IsFinite(speed) || speed <= 0f || controller == null) return;
            ClearPendingInput();
            ClearJump();
            jumpGravity = Character.Gravity;
            jumpHeight = speed * speed / (2f * Mathf.Max(.01f, jumpGravity));
            CurrentJump = JumpKind.InPlace;
            verticalSpeed = speed;
            airVelocity = groundVelocity;
            SetAirborne(true);
        }

        bool throwFlight;
        Vector3 throwVelocity;
        float throwSteer;

        /// <summary>목마에서 던져져 날아가는 중인지. 착지하면 꺼진다.</summary>
        public bool IsThrown => throwFlight && CurrentJump != JumpKind.None;

        /// <summary>
        /// 목마 던지기 비행(Task-20261220-244). 수평 속도는 착지까지 유지하고, 일반 이동의 공중 조작은 <paramref name="steer"/> 비율만큼만 더한다.
        /// <paramref name="ropeTarget"/>이 있으면 옆줄 점프처럼 그 줄 위 지점에 정확히 내린다(수평 속도를 맞춤, 세로 속도는 그대로).
        /// 중력은 예상 궤적과 같도록 공통 중력을 쓴다. 이동을 계산 중(<see cref="Simulated"/>)이어야 한다.
        /// </summary>
        public void LaunchThrow(Vector3 velocity, float steer, Vector3? ropeTarget = null)
        {
            if (controller == null || !float.IsFinite(velocity.sqrMagnitude)) return;
            ClearPendingInput();
            ClearJump();
            float gravity = Mathf.Max(.01f, Character.Gravity);
            float up = Mathf.Max(0f, velocity.y);
            jumpGravity = gravity;
            jumpHeight = up * up / (2f * gravity);
            verticalSpeed = velocity.y;
            Vector3 horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
            CurrentJump = JumpKind.InPlace;
            if (ropeTarget.HasValue)
            {
                Vector3 delta = ropeTarget.Value - transform.position;
                float root = velocity.y * velocity.y - 2f * gravity * delta.y;
                if (root >= 0f)
                {
                    float duration = (velocity.y + Mathf.Sqrt(root)) / gravity;
                    if (duration > .05f)
                    {
                        horizontal = Vector3.ProjectOnPlane(delta, Vector3.up) / duration;
                        CurrentJump = JumpKind.Lane;
                        laneFlightRight = CourseRight;
                        laneFlightForward = CourseForward;
                        laneTargetSide = Vector3.Dot(ropeTarget.Value, laneFlightRight);
                        laneTargetAlong = Vector3.Dot(ropeTarget.Value, laneFlightForward);
                        laneAlongLimited = true;
                        laneFlightUntil = Time.timeAsDouble + duration + .2f;
                        LaneJumpDirection = Math.Sign(Vector3.Dot(delta, laneFlightRight));
                    }
                }
            }
            groundVelocity = horizontal;
            airVelocity = horizontal;
            throwVelocity = horizontal;
            throwSteer = Mathf.Clamp01(steer);
            throwFlight = true;
            IsMoving = false;
            SetAirborne(true);
        }

        public bool TryEquipmentJump(float height)
        {
            if(!Simulated || !ControlEnabled || !IsAirborne || !controller.enabled || height<=0) return false;
            // Keep the current horizontal trajectory and lane destination; only replace vertical momentum.
            verticalSpeed=Mathf.Sqrt(2f*Mathf.Max(.01f,EffectiveGravity)*height);
            if(CurrentJump==JumpKind.Lane) laneFlightUntil=Time.timeAsDouble+4f;
            return true;
        }

        bool equipmentGlide;
        public bool EquipmentGlide
        {
            get=>equipmentGlide;
            set { if(value && !equipmentGlide && CurrentJump==JumpKind.Lane) CurrentJump=JumpKind.InPlace; equipmentGlide=value; }
        }

        public void ResetExternalMotion(bool airborne)
        {
            conveyorSupport = null;
            ClearPendingInput();
            verticalSpeed = 0f;
            groundVelocity = Vector3.zero;
            unsupportedSlideVelocity = Vector3.zero;
            IsMoving = false;
            ClearJump();
            if (airborne) CurrentJump = JumpKind.Fall;
            SetAirborne(airborne);
        }

        /// <summary>목마 머리 위에서도 기존 허용·착지 규칙으로 옆줄 점프를 시작한다. 불가능하면 이동 상태를 바꾸지 않는다.</summary>
        public bool LaunchLaneJump(int direction)
        {
            direction = Math.Sign(direction);
            if (direction == 0 || !ControlEnabled || FreeMovement) return false;
            Vector3 before = groundVelocity;
            groundVelocity = Vector3.zero; // 위층에서 이동하지 않는 동안 남은 지상 속도는 쓰지 않는다
            if (!CanLaneJump(direction))
            {
                groundVelocity = before;
                return false;
            }
            IsMoving = false;
            StartJump(JumpKind.Lane, direction);
            SetAirborne(true); // 추종 부품이 공중 상태를 이동 부품에 바로 인계할 수 있게 한다
            return true;
        }

        /// <summary>지금 켜져 있는 모든 플레이어 이동 부품.</summary>
        public static IReadOnlyList<PlayerMover> All => active;

        /// <summary>몸통 충돌체.</summary>
        public CharacterController Body => controller;

        /// <summary>지상에서 마지막으로 계산한 월드 이동 속도. 줄 진입 때 모델 회전의 지연 대신 사용한다.</summary>
        public Vector3 GroundVelocity => groundVelocity;

        /// <summary>줄 간격(m). 옆줄 점프 거리와 같다. 처음에는 외줄 세팅의 줄 간격, 코스가 있으면 코스가 자기 줄 간격으로 맞춘다.</summary>
        public float LaneSpacing
        {
            get => laneSpacing;
            set => laneSpacing = Mathf.Max(0f, value);
        }

        /// <summary>옆줄 점프 도착점이 다른 플레이어와 겹치면 점프를 막을지. 목마 기능이 합체 규칙을 붙일 때 끈다.</summary>
        public bool BlockLaneJumpOntoPlayer
        {
            get => blockLaneJumpOntoPlayer;
            set => blockLaneJumpOntoPlayer = value;
        }

        /// <summary>몸통 반지름(m, 수평).</summary>
        public float BodyRadius => controller.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);

        /// <summary>몸통 높이(m).</summary>
        public float BodyHeight => controller.height * transform.lossyScale.y;

        /// <summary>
        /// 지금 그 방향(-1 왼쪽, +1 오른쪽)으로 옆줄 점프하면 도착점에서 겹치는 다른 플레이어. 없으면 null.
        /// 도착점 = 옆으로 줄 간격 + 앞뒤로 뛸 때 속도 × 공중 시간. 목마 기능은 이 결과로 합체할 상대를 고른다.
        /// </summary>
        public PlayerMover FindPlayerAtLaneLanding(int direction)
        {
            Vector3 landing = GetLaneLandingPosition(direction);

            foreach (var other in active)
            {
                if (other == this || other.PassThrough) continue;
                Vector3 delta = other.transform.position - landing;
                if (Mathf.Abs(delta.y) >= Mathf.Max(BodyHeight, other.BodyHeight)) continue; // 위아래로 떨어져 있음(목마 등)
                delta.y = 0f;
                if (delta.magnitude < BodyRadius + other.BodyRadius) return other;
            }
            return null;
        }

        /// <summary>지금 그 방향(-1 왼쪽, +1 오른쪽)으로 옆줄 점프하면 착지할 예상 위치. 옆으로 줄 간격 + 앞뒤로 뛸 때 속도 × 공중 시간.</summary>
        public Vector3 GetLaneLandingPosition(int direction) =>
            LaneLandingTarget?.Invoke(direction) ?? (transform.position
            + CourseRight * (Math.Sign(direction) * laneSpacing)
            + CourseForward * (Vector3.Dot(groundVelocity, CourseForward) * AirTime));

        /// <summary>점프 초속(m/s). 공중에서는 이륙 시 선택한 높이·부상 배율·중력으로 계산한 값을 유지한다.</summary>
        public float JumpSpeed => Mathf.Sqrt(2f * EffectiveGravity * EffectiveJumpHeight);

        /// <summary>같은 높이로 착지할 때까지의 공중 시간(초). 이륙 후 설정·조작 규칙·부상 배율이 바뀌어도 유지한다.</summary>
        public float AirTime => 2f * JumpSpeed / EffectiveGravity;

        /// <summary>이동 명령을 받는지. 꺼져 있으면 이동·점프를 무시한다(중력은 계속 적용).</summary>
        public bool ControlEnabled { get; private set; } = true;

        /// <summary>
        /// 이 컴퓨터가 이동을 계산하는지. 끄면 중력·이동·회전을 하지 않고 위치를 다른 곳(예: 온라인 위치 공유)에 맡긴다.
        /// 꺼져 있어도 다른 플레이어의 앞뒤 막힘·옆줄 착지 검사 대상에는 남는다.
        /// </summary>
        public bool Simulated { get; set; } = true;

        /// <summary>조작을 켜거나 끈다. 예: 추락한 플레이어는 재시작까지 끈다.</summary>
        public void SetControlEnabled(bool enabled)
        {
            ControlEnabled = enabled;
            if (!enabled) ClearPendingInput();
        }

        /// <summary>아직 실행하지 않은 입력만 비운다. 공중 속도·중력·착지 상태와 실제 앉은 상태(머리 위가 막혀 있을 수 있음)는 유지한다.</summary>
        public void ClearPendingInput()
        {
            turnJumpRequested = false;
            moveInput = sideInput = 0f;
            sprintInput = crouchInput = false;
            IsSprinting = false;
            jumpRequested = false;
            jumpBufferedUntil = double.NegativeInfinity;
            laneJumpRequested = 0;
        }

        /// <summary>출발 위치·방향으로 되돌린다(재시작).</summary>
        public void ResetToStart() => Relocate(startPosition, startRotation);

        /// <summary>출발 위치는 그대로 두고 지금 위치만 옮긴다(예: 코스 밖으로 떨어진 뒤 마지막 대포 앞으로). 다른 화면도 보간 없이 옮긴다.</summary>
        public void Relocate(Vector3 position, Quaternion rotation)
        {
            ClearPendingInput();
            controller.enabled = false; // CharacterController는 꺼야 위치를 바로 옮길 수 있다
            transform.SetPositionAndRotation(position, rotation);
            controller.enabled = true;
            IgnoreOtherPlayers();
            verticalSpeed = 0f;
            groundVelocity = Vector3.zero;
            unsupportedSlideVelocity = Vector3.zero;
            SetAirborne(false);
            IsMoving = false;
            ClearJump();
            Teleported?.Invoke();
        }

        /// <summary>출발 위치·방향을 바꾸고 그 자리로 옮긴다. 예: 온라인 접속 후 자리 번호에 맞는 출발점에 세울 때.</summary>
        public void SetStartPose(Vector3 position, Quaternion rotation) => SetStartPose(position, rotation, true);

        /// <summary>출발 위치·방향을 바꾼다. <paramref name="moveNow"/>가 false면 옮기지 않고 다음 재시작부터 쓴다.</summary>
        public void SetStartPose(Vector3 position, Quaternion rotation, bool moveNow)
        {
            startPosition = position;
            startRotation = rotation;
            if (moveNow) ResetToStart();
        }

        /// <summary>코스 전진 방향(수평, 정규화). 방향을 정할 수 없으면 Vector3.zero.</summary>
        public Vector3 CourseForward
        {
            get
            {
                Vector3 dir = CourseForwardOverride ?? (destination != null ? destination.position - startPosition : courseDirection);
                dir.y = 0f;
                return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.zero;
            }
        }

        /// <summary>코스 기준 오른쪽(수평, 정규화).</summary>
        public Vector3 CourseRight => Vector3.Cross(Vector3.up, CourseForward);

        /// <summary>구간 조작 동안만 사용할 전진축. null이면 원래 목적지/코스 방향을 사용하며 재시작 위치는 바꾸지 않는다.</summary>
        public Vector3? CourseForwardOverride { get; set; }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            // 높은 프레임에서 작은 이동·접지 보정도 누락 없이 적용한다.
            controller.minMoveDistance = 0f;
            laneSpacing = GameSettings.Tightrope.Course.LaneSpacing;
            ApplyBodySize(true);
            startPosition = transform.position;
            startRotation = transform.rotation;
        }

        void OnEnable()
        {
            active.Add(this);
            IgnoreOtherPlayers();
        }

        /// <summary>
        /// 플레이어 몸통끼리는 물리로 밀지 않는다(앞뒤 막힘은 LimitAlongCourse가 처리).
        /// IgnoreCollision은 콜라이더를 껐다 켜면 풀리므로 다시 켤 때마다 부른다.
        /// </summary>
        void IgnoreOtherPlayers()
        {
            foreach (var other in active)
                if (other != this) Physics.IgnoreCollision(controller, other.controller, true);
            CurtainCall.Damage.DismemberedLimb.IgnoreFor(controller);
        }

        internal static void IgnoreLimbForPlayers(Collider limb)
        {
            foreach (var mover in active)
                if (mover.controller != null && mover.controller.enabled && mover.gameObject.activeInHierarchy)
                    Physics.IgnoreCollision(mover.controller, limb);
        }

        void OnDisable() => active.Remove(this);

        /// <summary>서 있을 때 몸통 높이(m, 로컬). 부상 높이(<see cref="BodyHeightOverride"/>)가 있으면 그 값.</summary>
        float StandingHeight => BodyHeightOverride > 0f ? BodyHeightOverride : Character.CapsuleHeight;

        /// <summary>지금 자세의 목표 몸통 높이(m, 로컬). 앉으면 정상 캡슐 × 앉기 비율과 부상 높이 중 낮은 값(부상 높이를 두 번 줄이지 않는다).</summary>
        float TargetHeight => IsCrouched
            ? Mathf.Min(Character.CapsuleHeight * Character.CrouchHeightRatio, StandingHeight)
            : StandingHeight;

        /// <summary>자세에 따른 이동 속도 배율. 앉기가 달리기보다 우선한다.</summary>
        float PostureSpeedMultiplier => IsCrouched ? Character.CrouchSpeedMultiplier : IsSprinting ? Character.SprintSpeedMultiplier : 1f;

        /// <summary>
        /// 앉기 요청 → 실제 앉은 상태·달리기 상태를 정한다. 앉기를 떼면 머리 위 공간이 있을 때만 일어선다.
        /// 위치를 다른 곳에 맡긴 동안(<see cref="Simulated"/> 꺼짐)은 바꾸지 않는다(남의 캐릭터는 <see cref="SetRemoteCrouched"/>).
        /// </summary>
        void UpdatePosture()
        {
            if (!Simulated)
            {
                IsSprinting = false;
                return;
            }
            if (ControlEnabled && crouchInput) IsCrouched = true;
            else if (IsCrouched && HasHeadroom(StandingHeight)) IsCrouched = false;
            IsSprinting = ControlEnabled && sprintInput && !IsCrouched && !IsAirborne;
        }

        /// <summary>
        /// 몸통을 <paramref name="height"/>(m, 로컬)까지 늘려도 머리 위가 막히지 않는지. 지금 몸통 윗부분부터 목표 높이까지만 검사한다.
        /// 자기 몸·자식(모델)·트리거·다른 플레이어 몸통(서로 통과)은 무시한다.
        /// </summary>
        bool HasHeadroom(float height)
        {
            if (controller == null || !controller.enabled) return true;
            float scale = transform.lossyScale.y;
            float current = controller.height * scale;
            float target = height * scale;
            if (target <= current + 0.001f) return true;

            float radius = Mathf.Min(Character.CapsuleRadius, height * 0.5f)
                * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z) * 0.95f; // 옆벽에 닿은 것은 막힘으로 보지 않는다
            Vector3 feet = transform.position;
            Vector3 bottom = feet + Vector3.up * Mathf.Max(radius, current - radius);
            Vector3 top = feet + Vector3.up * Mathf.Max(radius, target - radius);
            if (FreeMovement)
            {
                var rise = Vector3.up * (target - current);
                if (CurtainCall.Tightrope.PiggybackFollow.LimitCarrierMotion(this, rise).y < rise.y - .001f)
                    return false;
            }
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, headroomHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = count == headroomHits.Length
                ? Physics.OverlapCapsule(bottom, top, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : headroomHits;
            if (hits != headroomHits) count = hits.Length;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (!WalkableSupport.CanCollideWithBody(hit, controller) || hit.GetComponentInParent<CurtainCall.Network.PlayerSync.NetworkPlayer>() != null) continue;
                if (hit is CharacterController && hit.TryGetComponent(out PlayerMover _)) continue;
                if (CurtainCall.Damage.DismemberedLimb.Contains(hit)) continue;
                return false;
            }
            return true;
        }

        /// <summary>
        /// 몸통(캡슐) 크기를 세팅(또는 <see cref="BodyHeightOverride"/>, 앉은 자세)에 맞춘다. 발 위치(원점)는 그대로 두고 중심만 옮긴다.
        /// 몸이 커질 때(기립·부상 회복·세팅 변경)는 머리 위가 막혀 있으면 지금 높이를 유지한다. <paramref name="force"/>면 검사하지 않는다(시작·남의 캐릭터).
        /// </summary>
        void ApplyBodySize(bool force = false)
        {
            float height = TargetHeight;
            if (!force && Simulated && height > controller.height + 0.001f && !HasHeadroom(height))
                height = controller.height;
            float radius = Mathf.Min(Character.CapsuleRadius, height * 0.5f);
            if (Mathf.Approximately(controller.height, height) && Mathf.Approximately(controller.radius, radius)) return;
            controller.height = height;
            controller.radius = radius;
            controller.center = new Vector3(0f, height * 0.5f, 0f);
        }

        void Update()
        {
            // 부상 높이·배율은 부상 기능이 따로 넣고(자세와 독립), 여기서 자세를 정한 뒤 둘을 합쳐 몸통 크기를 맞추고 이동한다.
            UpdatePosture();
            ApplyBodySize(!Simulated);
            if (CurtainCall.UI.SceneIntegration.SceneCurtainTransition.IsActive || CurtainCall.Dev.DevStartLauncher.HoldingPlayerMovement)
            {
                ResetExternalMotion(false);
                refreshGroundAfterTransition = true;
                return;
            }
            if (!Simulated || ParkedAtPerformanceFinish
                || CurtainCall.EscapeRoute.EscapeSceneTransfer.HoldingForDeparture
                || CurtainCall.EscapeRoute.EscapeDevelopmentSession.AwaitingEntrance)
            {
                IsMoving = false;
                ClearPendingInput();
                unsupportedSlideVelocity = Vector3.zero;
                return;
            }

            if (refreshGroundAfterTransition)
            {
                refreshGroundAfterTransition = false;
                // Placement toggles the controller, invalidating its last ground contact.
                if (!controller.isGrounded && WalkableSupport.Contains(this, transform.position))
                    SnapToGround(0f);
            }

            Vector3 forward = CourseForward;
            if (!FreeMovement && forward != Vector3.zero)
            {
                float progress = turnJumpDuration > 0f
                    ? Mathf.Clamp01((float)(Time.timeAsDouble - turnJumpAt) / turnJumpDuration) : 1f;
                transform.rotation = progress < 1f
                    ? Quaternion.AngleAxis(180f * Mathf.SmoothStep(0f, 1f, progress), Vector3.up) * turnJumpStart
                    : Quaternion.LookRotation(forward, Vector3.up);
            }

            bool grounded = controller.isGrounded && verticalSpeed <= 0f;
            float move = ControlEnabled ? moveInput : 0f;

            if (grounded)
            {
                if (FreeMovement)
                {
                    float side = ControlEnabled ? sideInput : 0f;
                    groundVelocity = ReadFreeMovement(forward, move, side);
                }
                else
                {
                    float speed = CourseSpeedOverride > 0f ? CourseSpeedOverride : Character.CourseMoveSpeed;
                    groundVelocity = forward * (move * speed * speedMultiplier * PostureSpeedMultiplier);
                    IsMoving = !Mathf.Approximately(move, 0f);
                }

                if (turnJumpRequested && ControlEnabled && !FreeMovement && JumpAllowed && !IsCrouched)
                {
                    turnJumpStart = transform.rotation;
                    CourseForwardOverride = forward = -forward;
                    groundVelocity = Vector3.zero;
                    IsMoving = false;
                    StartJump(JumpKind.InPlace, 0);
                    turnJumpAt = Time.timeAsDouble;
                    turnJumpDuration = Mathf.Min(AirTime, GameSettings.Tightrope.Camera.FramingSmoothTime);
                }
                else if (ControlEnabled && !FreeMovement && laneJumpRequested != 0)
                {
                    if (LaneJumpAllowed && CanLaneJump(laneJumpRequested)) StartJump(JumpKind.Lane, laneJumpRequested);
                    else verticalSpeed = -1f; // 옆줄 점프를 막아도 제자리 점프로 바꾸지 않는다
                }
                else if (ControlEnabled && (jumpRequested || Time.timeAsDouble <= jumpBufferedUntil) && JumpAllowed && !IsCrouched) // 앉아 있으면(일어설 공간이 없어 유지 중이어도) 뛰지 않는다
                    StartJump(JumpKind.InPlace, 0);
                else
                    verticalSpeed = -1f; // 땅에 붙어 있도록 작은 하강 속도를 유지한다
            }
            else
            {
                IsMoving = false;
                IsSprinting = false;
                if (throwFlight && CurrentJump != JumpKind.None)
                {
                    // 던져진 비행: 던진 속도를 유지하고 공중 조작은 정해진 비율만 더한다(줄 착지 보정 비행은 조작하지 않는다).
                    airVelocity = throwVelocity;
                    if (FreeMovement && ControlEnabled && CurrentJump != JumpKind.Lane && throwSteer > 0f)
                        airVelocity += ReadAirMovement(forward, move, sideInput) * throwSteer;
                }
                else if ((FreeMovement && FreeAirControl || EquipmentGlide) && ControlEnabled && CurrentJump != JumpKind.Lane && !directionalLaunchPending)
                {
                    airVelocity = ReadAirMovement(forward, move, sideInput);
                    // 걸어서 낭떠러지를 벗어난 첫 프레임도 같은 입력으로 이동한다.
                    if (CurrentJump == JumpKind.None) groundVelocity = airVelocity;
                }
            }

            Vector3 horizontal = CurrentJump != JumpKind.None ? airVelocity : groundVelocity;
            if (grounded && CurrentJump == JumpKind.None && conveyorSupport && conveyorSupport.isActiveAndEnabled)
                horizontal += conveyorSupport.Velocity;
            // The next controller move must establish support again, including after walking off the belt.
            conveyorSupport = null;
            directionalLaunchPending = false;
            bool ballistic = CurrentJump != JumpKind.None || !grounded;
            var velocity = new Vector3(horizontal.x, verticalSpeed, horizontal.z);
            Vector3 displacement = ballistic ? BallisticMotion.Step(ref velocity, Vector3.zero, EffectiveGravity, Time.deltaTime)
                : velocity * Time.deltaTime;
            verticalSpeed = velocity.y;
            if(ballistic && EquipmentGlide && verticalSpeed < 0)
            {
                verticalSpeed=Mathf.Max(verticalSpeed,-GameSettings.PerformanceEquipment.balloonFallSpeed);
                displacement.y=Mathf.Max(displacement.y,verticalSpeed*Time.deltaTime);
            }
            Vector3 horizontalStep = new(displacement.x, 0f, displacement.z);
            Vector3 step = FreeMovement
                ? LimitAgainstPlayers(horizontalStep)
                : LimitAlongCourse(horizontalStep, forward);
            if (CurrentJump == JumpKind.Lane) step = LimitToLaneTarget(step);
            MoveWithPassengers(step + Vector3.up * displacement.y);
            // 땅에서 걷다가 내리막·계단 때문에 발이 뜨면 같은 프레임에 발밑 땅으로 붙인다(전진 후 낙하 반복 방지).
            if (grounded && CurrentJump == JumpKind.None && !controller.isGrounded) SnapToGround(step.magnitude);
            SlideOffUnsupportedEdge(step);

            // 입력은 한 프레임만 유효하다. 조작 규칙이 매 프레임 다시 넣는다.
            moveInput = 0f;
            sideInput = 0f;
            sprintInput = crouchInput = false;
            jumpRequested = false;
            turnJumpRequested = false;
            laneJumpRequested = 0;

            UpdateAirborne();
        }

        Vector3 ReadFreeMovement(Vector3 forward, float move, float side)
            => ReadMovementDirection(forward, move, side) * (Character.FreeMoveSpeed * PostureSpeedMultiplier * speedMultiplier);

        Vector3 ReadAirMovement(Vector3 forward, float move, float side)
        {
            Vector3 direction = ReadMovementDirection(forward, move, side);
            float speed = GameSettings.Base.AirControl.Speed;
            if(EquipmentGlide) speed *= GameSettings.PerformanceEquipment.balloonSteering;
            if (sprintJumpVelocity != Vector3.zero && verticalSpeed > 0f)
            {
                // 이륙 방향으로만 남은 속도를 더하고, 점프 정점에서 공통 공중 속도로 돌아온다.
                float takeoffSpeed = Vector3.Dot(sprintJumpVelocity, direction.normalized);
                speed = Mathf.Lerp(speed, Mathf.Max(speed, takeoffSpeed), verticalSpeed / JumpSpeed);
            }
            return direction * (speed * (IsCrouched ? Character.CrouchSpeedMultiplier : 1f) * speedMultiplier);
        }

        Vector3 ReadMovementDirection(Vector3 forward, float move, float side)
        {
            Vector3 direction = Vector3.ClampMagnitude(forward * move + CourseRight * side, 1f);
            IsMoving = direction.sqrMagnitude > .0001f;
            if (IsMoving)
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(direction, Vector3.up), Character.TurnSpeed * Time.deltaTime);
            return direction;
        }

        void MoveWithPassengers(Vector3 displacement)
        {
            if (FreeMovement)
            {
                if (displacement.y > 0f)
                {
                    var allowed = CurtainCall.Tightrope.PiggybackFollow.LimitCarrierMotion(this, displacement);
                    if (allowed.y < displacement.y - .001f) verticalSpeed = 0f;
                    displacement = allowed;
                }
                else
                {
                    var horizontal = Vector3.ProjectOnPlane(displacement, Vector3.up);
                    displacement = CurtainCall.Tightrope.PiggybackFollow.LimitCarrierMotion(this, horizontal)
                        + Vector3.up * displacement.y;
                }
            }
            controller.Move(displacement);
        }

        /// <summary>
        /// 걷던 중 발밑이 살짝 꺼졌을 때(내리막 경사·계단 한 칸) 몸통을 아래 땅에 붙여 접지를 유지한다.
        /// 내려갈 수 있는 거리는 계단 높이(stepOffset)와 이번 수평 이동 × 최대 경사 중 큰 값. 그보다 깊거나
        /// 오를 수 없는 급경사·벽이면 붙이지 않고 기존처럼 떨어진다. 자기 몸·모델·트리거·다른 플레이어 몸통은 무시한다.
        /// </summary>
        void SnapToGround(float horizontalDistance)
        {
            float scaleY = transform.lossyScale.y;
            float skin = controller.skinWidth;
            float maxDrop = Mathf.Max(controller.stepOffset * scaleY,
                horizontalDistance * Mathf.Tan(Mathf.Clamp(controller.slopeLimit, 0f, 89f) * Mathf.Deg2Rad)) + skin;
            if (maxDrop <= skin) return;

            float radius = BodyRadius;
            Vector3 center = transform.TransformPoint(controller.center) + Vector3.up * skin; // 살짝 위에서 쏴 시작 겹침을 피한다
            float half = Mathf.Max(0f, BodyHeight * 0.5f - radius);
            Vector3 top = center + Vector3.up * half;
            Vector3 bottom = center - Vector3.up * half;
            int count = Physics.CapsuleCastNonAlloc(top, bottom, radius, Vector3.down, groundHits, maxDrop + skin,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            var hits = count == groundHits.Length
                ? Physics.CapsuleCastAll(top, bottom, radius, Vector3.down, maxDrop + skin, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : groundHits;
            if (hits != groundHits) count = hits.Length;
            float minNormalY = Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad) - 0.01f;
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                var col = hit.collider;
                if (hit.distance <= 0f || hit.distance >= nearest || !WalkableSupport.IsSupportCollider(col, controller)) continue;
                if (col is CharacterController && col.TryGetComponent(out PlayerMover _)) continue;
                if (!IsWalkable(hit, minNormalY)) continue;
                nearest = hit.distance;
            }
            if (nearest == float.MaxValue) return;

            // 위로 skin만큼 올려 쐈으므로 hit 거리만큼 내리면 땅을 살짝 누른다. CharacterController가 파고들지 않게 막고 접지 판정을 켠다.
            controller.Move(Vector3.down * nearest);
        }

        /// <summary>캡슐이 닿은 면이 걸을 수 있는 경사인지. 계단 모서리처럼 기울어진 접촉 법선이면 그 자리 면의 법선을 다시 확인한다.</summary>
        static bool IsWalkable(RaycastHit hit, float minNormalY)
        {
            // Rounded capsule edge normals can point upward against a vertical furniture side.
            // Confirm the supporting surface itself before accepting a ground snap.
            return hit.collider.Raycast(new Ray(hit.point + Vector3.up * 0.05f, Vector3.down), out var face, 0.1f)
                && face.normal.y >= minNormalY;
        }

        // PhysX can report a rounded capsule touching a furniture corner as grounded even
        // though there is no walkable face beneath its feet. Only idle free movement sheds
        // this false support; real platforms, input, jumps and externally driven motion keep
        // their existing paths. Gravity supplies the slide rather than a scene-specific push.
        void SlideOffUnsupportedEdge(Vector3 horizontalStep)
        {
            if (!FreeMovement || CurrentJump != JumpKind.None || !controller.isGrounded
                || horizontalStep.sqrMagnitude > 0f || moveInput != 0f || sideInput != 0f
                || WalkableSupport.TryGetSupport(this, transform.position, out var support)
                    && Mathf.Abs(transform.position.y - support.point.y) <= controller.skinWidth + Physics.defaultContactOffset)
            {
                unsupportedSlideVelocity = Vector3.zero;
                return;
            }

            float radius = BodyRadius, skin = controller.skinWidth;
            Vector3 origin = transform.position + Vector3.up * (radius * 2f + skin);
            float limit = (radius + skin) * 2f;
            int count = Physics.SphereCastNonAlloc(origin, radius,
                Vector3.down, groundHits, limit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = count == groundHits.Length
                ? Physics.SphereCastAll(origin, radius, Vector3.down, limit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : groundHits;
            if (hits != groundHits) count = hits.Length;
            float minNormalY = Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad);
            float nearest = float.PositiveInfinity;
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance <= 0f || hit.distance >= nearest || hit.normal.y <= 0f || hit.normal.y >= minNormalY
                    || !WalkableSupport.IsSupportCollider(hit.collider, controller)
                    || hit.collider.GetComponentInParent<PlayerMover>() != null) continue;
                nearest = hit.distance;
                normal = hit.normal;
            }
            if (normal == Vector3.zero)
            {
                unsupportedSlideVelocity = Vector3.zero;
                return;
            }

            Vector3 acceleration = Vector3.ProjectOnPlane(Vector3.down * EffectiveGravity, normal);
            // Keep its downward component too, so the corrective Move still samples the
            // contact below instead of turning a horizontal-only Move into a false takeoff.
            unsupportedSlideVelocity += acceleration * Time.deltaTime;
            Vector3 correction = Vector3.ClampMagnitude(unsupportedSlideVelocity * Time.deltaTime, skin);
            Vector3 horizontalCorrection = LimitAgainstPlayers(new Vector3(correction.x, 0f, correction.z));
            controller.Move(horizontalCorrection + Vector3.up * correction.y);
        }

        bool CanLaneJump(int direction)
        {
            if (LaneJumpFilter != null && !LaneJumpFilter(direction)) return false;
            return !blockLaneJumpOntoPlayer || FindPlayerAtLaneLanding(direction) == null;
        }

        /// <summary>
        /// 이번 프레임 수평 이동 중 코스 앞뒤 성분을, 같은 줄(옆으로 몸이 겹치는 범위) 앞뒤 플레이어에 닿기 직전까지로 줄인다.
        /// 옆 성분(옆줄 점프)은 그대로 둔다.
        /// </summary>
        Vector3 LimitAlongCourse(Vector3 step, Vector3 forward)
        {
            if (IgnorePlayerBlocking || forward == Vector3.zero) return step;
            float along = Vector3.Dot(step, forward);
            if (Mathf.Approximately(along, 0f)) return step;

            float sign = Mathf.Sign(along);
            float allowed = Mathf.Abs(along);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 origin = transform.position + (step - forward * along); // 옆으로 먼저 간 위치 기준

            foreach (var other in active)
            {
                if (!BlocksMovement(other)) continue;
                Vector3 delta = other.transform.position - origin;
                if (Mathf.Abs(delta.y) >= Mathf.Max(BodyHeight, other.BodyHeight)) continue;

                float reach = BodyRadius + other.BodyRadius;
                float side = Vector3.Dot(delta, right);
                if (Mathf.Abs(side) >= reach) continue; // 다른 줄

                float ahead = Vector3.Dot(delta, forward) * sign;
                if (ahead <= 0f) continue; // 가는 방향의 반대쪽

                float contact = Mathf.Sqrt(reach * reach - side * side) + Character.PlayerGap;
                allowed = Mathf.Min(allowed, Mathf.Max(0f, ahead - contact));
            }

            return step + forward * (sign * allowed - along);
        }

        /// <summary>
        /// 일반 이동(플랫폼): 이번 프레임 수평 이동이 다른 플레이어 몸통 안으로 들어가지 않게, 그 플레이어 쪽 성분을 뺀다(옆으로 미끄러짐).
        /// 이미 겹쳐 있어도 멀어지는 방향으로는 움직일 수 있다.
        /// </summary>
        Vector3 LimitAgainstPlayers(Vector3 step)
        {
            if (IgnorePlayerBlocking) return step;
            Vector3 position = transform.position;
            foreach (var other in active)
            {
                if (!BlocksMovement(other)) continue;
                Vector3 toOther = other.transform.position - position;
                if (Mathf.Abs(toOther.y) >= Mathf.Max(BodyHeight, other.BodyHeight)) continue;
                toOther.y = 0f;

                float reach = BodyRadius + other.BodyRadius + Character.PlayerGap;
                Vector3 next = toOther - step;
                if (next.sqrMagnitude >= reach * reach || Vector3.Dot(step, toOther) <= 0f) continue;

                Vector3 normal = toOther.sqrMagnitude > 0.0001f ? toOther.normalized : transform.forward;
                step -= normal * Vector3.Dot(step, normal);
            }
            return step;
        }

        bool BlocksMovement(PlayerMover other)
        {
            if (other == this || other.PassThrough || other.IgnorePlayerBlocking) return false;
            var stack = CurtainCall.Tightrope.PiggybackSystem.Current;
            // 균형으로 기울어진 위 사람의 발은 아래 사람 몸 높이보다 낮아질 수 있다.
            // 같은 목마를 앞/뒤의 별도 장애물로 계산하면 한쪽 이동만 막힌다.
            if (stack != null && TryGetComponent<CurtainCall.Network.PlayerSync.NetworkPlayer>(out var actor)
                && other.TryGetComponent<CurtainCall.Network.PlayerSync.NetworkPlayer>(out var partner)
                && stack.IsInStack(actor) && stack.GetCarrier(actor) == stack.GetCarrier(partner)) return false;
            return true;
        }

        /// <summary>몸통이 부딪힌 물체(래그돌 등 움직이는 Rigidbody)를 미는 방향으로 민다. 위에서 밟은 경우는 밀지 않는다.</summary>
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y >= .7f && hit.collider.TryGetComponent(out ConveyorSurface belt))
                conveyorSupport = belt;

            var body = hit.rigidbody;
            float pushSpeed = Character.PushSpeed;
            if (pushSpeed <= 0f || body == null || body.isKinematic || hit.moveDirection.y < -0.3f) return;

            Vector3 direction = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z);
            if (direction.sqrMagnitude < 0.0001f) return;
            direction.Normalize();
            float current = Vector3.Dot(body.linearVelocity, direction);
            if (current < pushSpeed) body.AddForce(direction * (pushSpeed - current), ForceMode.VelocityChange);
        }

        /// <summary>옆줄 점프 중 옆 이동이 도착 줄을 넘어가지 않게 줄인다. 착지 지점을 앞뒤로 보정했으면 앞뒤도 그 지점에서 멈춘다.</summary>
        Vector3 LimitToLaneTarget(Vector3 step)
        {
            step = LimitAxis(step, laneFlightRight, laneTargetSide);
            return laneAlongLimited ? LimitAxis(step, laneFlightForward, laneTargetAlong) : step;
        }

        Vector3 LimitAxis(Vector3 step, Vector3 axis, float target)
        {
            float amount = Vector3.Dot(step, axis);
            float remaining = target - Vector3.Dot(transform.position, axis);
            float limited = Mathf.Sign(amount) == Mathf.Sign(remaining) ? Mathf.Sign(remaining) * Mathf.Min(Mathf.Abs(amount), Mathf.Abs(remaining)) : 0f;
            return step + axis * (limited - amount);
        }

        void StartJump(JumpKind kind, int laneDirection)
        {
            jumpBufferedUntil = double.NegativeInfinity;
            sprintJumpVelocity = Vector3.zero;
            jumpGravity = LaunchGravity; // 착지 전 조작 규칙이 바뀌어도 궤적과 옆줄 도착 위치를 유지한다.
            jumpHeight = LaunchHeight;
            CurrentJump = kind;
            LaneJumpDirection = laneDirection;
            verticalSpeed = JumpSpeed;

            // 뛴 순간의 수평 움직임을 착지까지 고정한다
            airVelocity = groundVelocity;
            if (FreeMovement && FreeAirControl && kind == JumpKind.InPlace)
            {
                if (IsSprinting && speedMultiplier > 0f) sprintJumpVelocity = groundVelocity / speedMultiplier;
                IsSprinting = false;
                airVelocity = ReadAirMovement(CourseForward, ControlEnabled ? moveInput : 0f, ControlEnabled ? sideInput : 0f);
            }
            if (kind == JumpKind.Lane)
            {
                laneFlightRight = CourseRight;
                laneFlightForward = CourseForward;
                var target = LaneLandingTarget?.Invoke(laneDirection);
                if (target.HasValue)
                {
                    LaneJumpStarting?.Invoke(laneDirection);
                    Vector3 delta = target.Value - transform.position;
                    // 출발 높이는 공통 점프값을 유지한다. 목마 위층에서 같은 높이의 옆줄로
                    // 분리 점프하는 경우에는 몸의 출발점부터 실제 줄까지의 낙하 시간을 쓴다.
                    float duration = verticalSpeed / jumpGravity
                        + Mathf.Sqrt(2f * Mathf.Max(0f, jumpHeight - delta.y) / jumpGravity);
                    laneFlightUntil = Time.timeAsDouble + duration + .2f;
                    airVelocity = Vector3.ProjectOnPlane(delta, Vector3.up) / Mathf.Max(.01f, duration);
                    laneTargetSide = Vector3.Dot(target.Value, laneFlightRight);
                    laneTargetAlong = Vector3.Dot(target.Value, laneFlightForward);
                    laneAlongLimited = true;
                    return;
                }
                airVelocity += CourseRight * (laneDirection * laneSpacing / AirTime);
                laneTargetSide = Vector3.Dot(transform.position, CourseRight) + laneDirection * laneSpacing;

                float shift = LaneLandingShift != null ? LaneLandingShift(laneDirection) : 0f;
                laneAlongLimited = !Mathf.Approximately(shift, 0f);
                if (laneAlongLimited)
                {
                    airVelocity += CourseForward * (shift / AirTime);
                    laneTargetAlong = Vector3.Dot(transform.position, CourseForward)
                        + Vector3.Dot(groundVelocity, CourseForward) * AirTime + shift;
                }
            }
        }

        void UpdateAirborne()
        {
            bool airborne = !controller.isGrounded;
            if (airborne == IsAirborne) return;

            if (airborne && CurrentJump == JumpKind.None)
            {
                // 점프 없이 떨어지는 중: 걷던 속도를 그대로 유지
                jumpGravity = LaunchGravity;
                jumpHeight = LaunchHeight;
                CurrentJump = JumpKind.Fall;
                airVelocity = groundVelocity;
            }

            // 착지 프레임·땅 판정 여유로 생긴 옆 오차를 없애 도착 줄 위에 정확히 세운다
            if (!airborne && CurrentJump == JumpKind.Lane)
                controller.Move(laneFlightRight * (laneTargetSide - Vector3.Dot(transform.position, laneFlightRight))
                    + Vector3.down * controller.skinWidth); // 아래로 살짝 눌러 땅 판정을 유지한다

            SetAirborne(airborne);
            if (!airborne) ClearJump();
        }

        void SetAirborne(bool airborne)
        {
            if (IsAirborne == airborne) return;
            IsAirborne = airborne;
            AirborneChanged?.Invoke(airborne); // 착지 알림 때 CurrentJump를 읽을 수 있도록 지우기 전에 보낸다
        }

        void ClearJump()
        {
            turnJumpDuration = 0f;
            CurrentJump = JumpKind.None;
            jumpGravity = 0f;
            jumpHeight = 0f;
            LaneJumpDirection = 0;
            airVelocity = Vector3.zero;
            sprintJumpVelocity = Vector3.zero;
            directionalLaunchPending = false;
            laneAlongLimited = false;
            laneFlightUntil = 0;
            throwFlight = false;
            throwVelocity = Vector3.zero;
        }
    }
}

using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using CurtainCall.Tightrope.Prototype;
using UnityEngine;

namespace CurtainCall.Tightrope
{
    /// <summary>
    /// 목마 따라 움직이기·맨 위 점프(006). 연결된 위 사람을 바로 아래 사람의 머리 위(발 = 아래 사람 발 + 몸 높이)에 붙이고 같은 방향을 보게 한다.
    /// 모든 화면이 자기 화면의 아래 사람 위치로 맞추므로 위 사람이 늦게 따라오지 않는다(위 사람 소유자가 맞춘 위치는 007 위치 공유로도 나간다).
    /// 내 캐릭터가 위에 있는 동안은 위치를 추종한다. F를 길게 누르면 가까운 자리로 내려오고 방향과 Space는 분리 점프로 이어진다.
    /// 재시작·추락(내 균형 추락, 아래 사람 추락으로 인한 연쇄 추락)으로 풀린 경우는 내려놓지 않는다(재시작 위치·추락 처리를 따른다).
    /// 맨 위 점프(Harness/Project/Decisions/tightrope-rules.md 7, 2026-10-04):
    /// SB = 제자리 점프(목마 유지, 아래 사람 머리 기준으로 뛰었다가 다시 머리 위에 착지). W/S + SB = 앞·뒤 분리 점프(뛰는 순간 해제 요청, 이동 부품이 착지까지 처리).
    /// <see cref="PiggybackSystem"/>와 같은 오브젝트에 둔다. 위치 공유가 쓴 값을 덮어써야 하므로 늦게 실행한다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [RequireComponent(typeof(PiggybackSystem))]
    public sealed partial class PiggybackFollow : MonoBehaviour
    {
        const float RestartGrace = 1f;     // 재시작 직후 이 시간(초) 안에 풀린 연결은 내려놓지 않는다
        internal const float LaunchTimeout = 1.5f;  // 분리 점프 후 이 시간(초)이 지나도 해제되지 않으면(거부 등) 다시 머리 위로
        const float RemoteHopMin = 0.05f;  // 남의 위 사람: 머리보다 이만큼(m) 이상 높게 받으면 제자리 점프 중으로 보고 그 높이로 보인다
        static readonly RaycastHit[] passengerHits = new RaycastHit[32];
        static readonly Collider[] passengerOverlaps = new Collider[32];

        PiggybackSystem system;
        PlayerMover localMover;    // 이동 계산을 꺼 둔 내 캐릭터. 위에 있지 않으면 null
        NetworkPlayer localBottom; // 내가 타고 있던 목마의 맨 아래 사람(내려놓을 기준)
        float restartedAt = -10f;

        bool hopping;      // 내 캐릭터 제자리 점프 중(목마 유지)
        float hopHeight;   // 머리 위 높이(m)
        float hopSpeed;    // 위로 속도(m/s)
        float hopGravity;  // 점프 시작 때 고정한 중력(m/s²)
        float launchedAt = -1f; // 분리 점프를 시작한 시각. 해제될 때까지 머리 위에 붙이지 않는다
        PlayerMover controlRestore; // 내려놓은 뒤 한 프레임 조작을 껐다가 켤 이동 부품(위에서 누른 SB가 내려놓는 순간 점프로 나가지 않게)
        PlayerBalance carriedBalance; // 위층의 전체 점프·제자리 점프 공중 상태를 함께 관리한다
        NetworkPlayer fallingLocal; // Host unlink can arrive after the owner's fall RPC.
        internal bool IsReleasedForFall(NetworkPlayer player) => player != null && player == fallingLocal;

        static bool IsRopeHanging(NetworkPlayer player) => TightropeHangSystem.Current != null
            && TightropeHangSystem.Current.IsHanging(player);
        static bool IsCrossing(NetworkPlayer player) => PiggybackSystem.UsingDevice(player) || IsRopeHanging(player);
        public float LocalHopHeight(NetworkPlayer player) => player != null && player.IsLocal && hopping && launchedAt < 0f
            && system != null && system.GetSupportingPlayer(player) != null ? Mathf.Max(0f, hopHeight) : 0f;

        /// <summary>목마가 위치를 맡은 위 사람의 표시용 점프. 이동·높이·균형 판정은 바꾸지 않는다.</summary>
        public JumpKind PresentationJump(NetworkPlayer player)
        {
            if (player == null) return JumpKind.None;
            if (system == null || !system.IsGameplayActive || IsCrossing(player)
                || player.IsDroppingFromSupport || player == fallingLocal || (player.IsLocal && launchedAt >= 0f))
                return player.CurrentJump;
            var below = system.GetSupportingPlayer(player);
            if (below == null) return player.CurrentJump;
            if (player.IsLocal ? hopping : RemoteHop(player, below) > 0f) return JumpKind.InPlace;
            return Bottom(below).CurrentJump;
        }

        // The whole stack can be airborne without a passenger losing contact.
        internal bool RestsOnCarrier(NetworkPlayer player) =>
            system && system.GetSupportingPlayer(player) && !player.IsDroppingFromSupport &&
            (player.IsLocal ? !hopping && launchedAt < 0f : player.PiggybackHopHeight <= 0f);

        void Update() => UpdateCarriedAirborne(NetworkPlayer.Local);

        /// <summary>맨 아래의 공유된 공중 상태와 내 제자리 점프를 합친다. 둘 다 끝나야 착지 충격을 한 번 받는다.</summary>
        void UpdateCarriedAirborne(NetworkPlayer local)
        {
            if (IsCrossing(local))
            { carriedBalance = null; return; }
            var below = system?.GetSupportingPlayer(local);
            bool carried = below != null && local != fallingLocal && !local.IsDroppingFromSupport
                           && launchedAt < 0f && local.State == PlayerState.Normal
                           && local.TryGetComponent(out PlayerBalance balance) && !balance.HasFallen;
            if (!carried)
            {
                ClearCarriedAirborne();
                return;
            }
            carriedBalance = local.GetComponent<PlayerBalance>();
            carriedBalance.SetAirborne(hopping || Bottom(below).IsAirborne);
        }

        void ClearCarriedAirborne()
        {
            if (carriedBalance == null) return;
            // 분리 점프 중에는 이동 부품의 공중 상태를 유지한다(여기서 착지로 처리하지 않는다).
            var local = NetworkPlayer.Local;
            bool airborne = local != null && local.State == PlayerState.Normal && !carriedBalance.HasFallen
                            && carriedBalance.TryGetComponent(out PlayerMover mover) && mover.IsAirborne;
            if (!IsCrossing(local))
                carriedBalance.SetAirborne(airborne);
            carriedBalance = null;
        }

        void Awake() => system = GetComponent<PiggybackSystem>();

        void OnEnable()
        {
            NetworkPlayer.Restarted += HandleRestarted;
            NetworkPlayer.LocalDespawned += Release;
        }

        void OnDisable()
        {
            NetworkPlayer.Restarted -= HandleRestarted;
            NetworkPlayer.LocalDespawned -= Release;
            Release();
        }

        void LateUpdate()
        {
            if (system == null || !system.IsGameplayActive)
            {
                Release();
                return;
            }
            var local = NetworkPlayer.Local;
            if (TightropeCourse.Current != null && TightropeCourse.Current.UsesRopeRules(NetworkPlayer.Local)
                && TightropeRun.Current != null && TightropeRun.Current.State == TightropeRunState.Succeeded)
            {
                Release();
                return;
            }
            if (controlRestore != null)
            {
                controlRestore.ClearPendingInput();
                if (local == null || local.State != PlayerState.Normal) controlRestore = null;
                else if (!TightropeInputGate.IsBlocked)
                {
                    controlRestore.SetControlEnabled(true);
                    controlRestore = null;
                }
            }
            // A mount snapshot and Space can arrive in the same frame. Establish
            // the carried pose before consuming that frame's jump input.
            var newBelow = system.GetSupportingPlayer(local);
            if (localMover == null && newBelow != null && launchedAt < 0f)
            {
                if (local.TryGetComponent(out PlayerMover mover) && mover.IsCrouched && !mover.TryStand())
                {
                    system.RequestLocalRelease();
                    newBelow = null;
                }
                else
                {
                    UpdateLocal(local);
                    PlaceOnTop(local, newBelow, 0f);
                }
            }
            if (newBelow != null) UpdateHop(local);

            // 아래층부터 차례로 맞춰야 3층 이상도 이번 프레임 위치를 따른다
            foreach (var player in NetworkPlayer.All)
            {
                if (!system.CanFollowStack(player) || system.GetBelow(player) != null) continue;
                for (var below = player; below != null;)
                {
                    var above = system.GetAbove(below);
                    if (!system.CanFollowStack(above)) break;
                    if (above != local || (newBelow == below && launchedAt < 0f))
                    {
                        float hop = above != local ? RemoteHop(above, below) : hopping ? hopHeight : 0f;
                        PlaceOnTop(above, below, hop);
                        // The next rider needs this rider's final head position in the same frame.
                        if (!above.IsDroppingFromSupport &&
                            above.TryGetComponent(out HumanoidPlayerPresentation rider) &&
                            below.TryGetComponent(out HumanoidPlayerPresentation carrier))
                        {
                            var next = system.GetAbove(above);
                            rider.RestOnCarrier(carrier, next && RestsOnCarrier(next), hop);
                        }
                    }
                    below = above;
                }
            }

            // A jump release can unlink before either player's LateUpdate.
            foreach (var player in NetworkPlayer.All)
                if (player && !system.GetBelow(player) && player.TryGetComponent(out HumanoidPlayerPresentation view))
                    view.FinishStackLaunch(system);

            if (localMover != null || newBelow != null || system.GetBelow(local) == null) UpdateLocal(local);
            UpdateCarriedAirborne(local);
            UpdateLandingMount(local);
        }

        internal static Vector3 HeadOf(NetworkPlayer below)
        {
            float height = below.TryGetComponent(out PlayerMover mover) ? mover.BodyHeight : GameSettings.Base.Character.CapsuleHeight;
            Vector3 up = below.TryGetComponent(out PlayerModelSlot model) && model.Slot != null ? model.Slot.up : Vector3.up;
            return below.transform.position + up * height;
        }

        internal static Vector3 LimitCarrierMotion(PlayerMover mover, Vector3 displacement)
        {
            var stack = PiggybackSystem.Current;
            float distance = displacement.magnitude;
            if (distance <= .0001f || stack == null || !stack.IsGameplayActive
                || !mover.TryGetComponent(out NetworkPlayer carrier) || stack.GetBelow(carrier) != null)
                return displacement;

            Vector3 direction = displacement / distance;
            Vector3 feet = carrier.transform.position;
            float allowed = distance;
            for (var below = carrier; stack.GetAbove(below) is { } above; below = above)
            {
                if (!stack.CanFollowStack(above)) break;
                feet += HeadOf(below) - below.transform.position + Vector3.up * CurrentHop(stack, above);
                if (above.TryGetComponent(out PlayerMover passenger))
                    allowed = Mathf.Min(allowed, PassengerTravel(passenger, feet, direction, distance));
            }
            return direction * allowed;
        }

        internal static Vector3 HeadAboveStack(PiggybackSystem stack, NetworkPlayer carrier)
        {
            Vector3 head = HeadOf(carrier);
            for (var above = stack.GetAbove(carrier); above != null; above = stack.GetAbove(above))
            {
                if (!stack.CanFollowStack(above)) break;
                head += HeadOf(above) - above.transform.position + Vector3.up * CurrentHop(stack, above);
            }
            return head;
        }

        static float CurrentHop(PiggybackSystem stack, NetworkPlayer rider) => rider.IsLocal
            ? stack.GetComponent<PiggybackFollow>()?.LocalHopHeight(rider) ?? 0f
            : rider.PiggybackHopHeight;

        internal static bool HasRoomForPassenger(PlayerMover passenger, Vector3 feet)
        {
            PassengerCapsule(passenger, feet, out var bottom, out var top, out float radius);
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, passengerOverlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == passengerOverlaps.Length) return false;
            for (int i = 0; i < count; i++)
                if (BlocksPassenger(passenger, passengerOverlaps[i])) return false;
            return true;
        }

        static float PassengerTravel(PlayerMover passenger, Vector3 feet, Vector3 direction, float distance)
        {
            PassengerCapsule(passenger, feet, out var bottom, out var top, out float radius);
            int count = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction, passengerHits,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == passengerHits.Length) return 0f;
            for (int i = 0; i < count; i++)
            {
                var hit = passengerHits[i];
                if (BlocksPassenger(passenger, hit.collider) && Vector3.Dot(direction, hit.normal) < -.001f)
                    distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - .001f));
            }
            return distance;
        }

        static void PassengerCapsule(PlayerMover passenger, Vector3 feet, out Vector3 bottom, out Vector3 top, out float radius)
        {
            float height = passenger.BodyHeight;
            float outerRadius = Mathf.Min(passenger.BodyRadius, height * .5f);
            radius = Mathf.Max(.001f, outerRadius - passenger.Body.skinWidth);
            bottom = feet + Vector3.up * outerRadius;
            top = feet + Vector3.up * (height - outerRadius);
        }

        static bool BlocksPassenger(PlayerMover passenger, Collider obstacle) => obstacle != null
            && !Physics.GetIgnoreLayerCollision(passenger.gameObject.layer, obstacle.gameObject.layer)
            && obstacle.GetComponentInParent<PlayerMover>() == null
            && !CurtainCall.Damage.DismemberedLimb.Contains(obstacle);

        /// <summary>
        /// 아래 사람의 머리 위(겉모습이 기울어 있으면 기운 머리 끝)에 발을 둔다(제자리 점프 중이면 그만큼 위). 방향은 아래 사람 몸통 방향과 같고,
        /// 위 사람 몸의 기울기는 자기 균형으로 따로 보인다. 모든 화면의 기울기는 007 균형 공유로 같다.
        /// </summary>
        static void PlaceOnTop(NetworkPlayer above, NetworkPlayer below, float hop)
        {
            var rotation = below.transform.rotation;
            if (TightropeCourse.Current != null && TightropeCourse.Current.UsesRopeRules(above))
                rotation = above.IsLocal && above.TryGetComponent(out PlayerMover mover)
                    ? Quaternion.LookRotation(mover.CourseForward, Vector3.up) : above.transform.rotation;
            above.transform.SetPositionAndRotation(HeadOf(below) + Vector3.up * hop, rotation);
        }

        /// <summary>두 사람의 위치 보간 시차를 점프로 오인하지 않고 소유자가 보낸 실제 목마 점프 높이를 쓴다.</summary>
        static float RemoteHop(NetworkPlayer above, NetworkPlayer below)
        {
            return above.PiggybackHopHeight;
        }

        /// <summary>내 캐릭터가 맨 위에 있을 때 SB 입력을 처리하고 제자리 점프 높이를 갱신한다.</summary>
        void UpdateHop(NetworkPlayer local)
        {
            if (hopping)
            {
                hopSpeed -= hopGravity * Time.deltaTime;
                float step = hopSpeed * Time.deltaTime;
                if (step > 0f && localMover != null && localMover.FreeMovement && system.GetBelow(local) is { } carrier)
                {
                    float allowed = PassengerTravel(localMover, HeadOf(carrier) + Vector3.up * hopHeight, Vector3.up, step);
                    if (allowed < step) hopSpeed = 0f;
                    step = allowed;
                }
                hopHeight += step;
                if (hopHeight <= 0f && hopSpeed < 0f) EndHop(local);
                return;
            }

            if (TightropeInputGate.IsBlocked || local == null || localMover == null || launchedAt >= 0f) return;
            if (IsCrossing(local) || CurtainCall.HumanCannon.HumanCannonTrampoline.WaitingForRopeDrop(localMover)) return;
            if (system.GetBelow(local) == null) return;
            if (system.IsCarriedByChargingPlayer(local)) return;
            if (local.State != PlayerState.Normal || !local.TryGetComponent(out PlayerInputReader reader) || !reader.enabled) return;

            var input = reader.Current;
            // While carried, PlayerMover does not run its normal posture update.
            if (localMover.IsCrouched && !input.CrouchHeld) localMover.TryStand();
            if (system.GetAbove(local) != null || localMover.IsCrouched || (!input.ActionPressed && !input.LaneChangePressed)
                || local.TryGetComponent(out HumanoidPlayerPresentation presentation)
                && presentation.InteractionMovementLocked) return;
            int viewSign = TightropeControlScheme.LocalViewSign(localMover);
            if (input.AuxDirection != 0)
            {
                var carrier = system.GetCarrier(local);
                int side = carrier != null && Vector3.Dot(carrier.transform.forward, localMover.CourseForward) < 0f ? -1 : 1;
                if (localMover.LaneJumpAllowed) LaunchLane(input.AuxDirection * side);
                return;
            }

            if (!localMover.JumpAllowed) return;
            var rules = GameSettings.Tightrope.Piggyback;
            if (localMover.FreeMovement && (Mathf.Abs(input.Move) > .5f || Mathf.Abs(input.Posture) > .5f))
            {
                Vector2 move = PlatformControlScheme.ToCourseInput(PlatformControlScheme.LocalViewForward(local.gameObject),
                    localMover.CourseForward, input.Posture, input.Move);
                Vector3 direction = localMover.CourseForward * move.y + localMover.CourseRight * move.x;
                float speed = input.Move < -.5f && Mathf.Abs(input.Posture) <= .5f ? rules.BackwardJumpSpeed : rules.ForwardJumpSpeed;
                LaunchInDirection(direction * speed);
            }
            else if (!localMover.FreeMovement && Mathf.Abs(input.Posture) > .5f)
            {
                int side = input.Posture * viewSign > 0 ? 1 : -1;
                if (!localMover.LaneJumpAllowed || !LaunchLane(side))
                {
                    Vector3 direction = localMover.CourseForward * (input.Move * viewSign) + localMover.CourseRight * side;
                    LaunchInDirection(direction.normalized * rules.ForwardJumpSpeed);
                }
            }
            else if (input.Move * viewSign > 0.5f) Launch(local, rules.ForwardJumpSpeed);
            else if (input.Move * viewSign < -0.5f) Launch(local, -rules.BackwardJumpSpeed);
            else StartHop(local);
        }

        void StartHop(NetworkPlayer local)
        {
            hopping = true;
            hopHeight = 0f;
            hopGravity = localMover.JumpGravity;
            // 높이를 1.5배로 높이려면 수직 속도에는 sqrt(1.5)를 곱한다.
            hopSpeed = localMover.JumpSpeed * Mathf.Sqrt(GameSettings.Tightrope.Piggyback.JumpHeightMultiplier);
            if (local.TryGetComponent(out PlayerBalance balance)) balance.SetAirborne(true); // 공중에서는 균형 정지
        }

        /// <summary>제자리 점프를 끝낸다.</summary>
        void EndHop(NetworkPlayer local)
        {
            if (!hopping) return;
            hopping = false;
            hopHeight = 0f;
            hopSpeed = 0f;
            UpdateCarriedAirborne(local); // 전체 점프 중이면 아직 공중이므로 착지 충격을 주지 않는다
        }

        /// <summary>앞(+)·뒤(−) 분리 점프: 지금 자리에서 이동 부품의 점프로 날리고, 호스트에 해제를 요청한다.</summary>
        void Launch(NetworkPlayer local, float alongSpeed)
        {
            var mover = localMover;
            var gate = Saws.TightropeSaws.Current;
            float height = 0f, speed = 0f;
            bool assisted = alongSpeed > 0f && !mover.FreeMovement && gate != null
                && gate.TryGetCooperativeLaunch(local, out height, out speed);
            var course = TightropeCourse.Current;
            if (!assisted && alongSpeed > 0f && !mover.FreeMovement && gate != null
                && gate.IsFourStackFinaleGate && !gate.IsCooperativeGatePassable && course != null)
            {
                float distance = course.GetDistance(local.transform.position);
                // 마지막 관문에서 조건을 못 맞춘 앞점프는 목마를 유지한다.
                float blockedLead = Mathf.Min(12f, (Saws.TightropeSaws.Current != null ? Saws.TightropeSaws.Current.Settings : GameSettings.Tightrope.Saws).cooperativeGateTriggerLead);
                if (distance >= gate.CooperativeGateDistance - blockedLead
                    && distance < gate.CooperativeGateDistance) return;
            }
            var body = mover.Body;
            body.enabled = false; // 머리 위에 맞춰 둔 위치에서 바로 출발하도록 몸통 위치를 맞춘다
            body.enabled = true;
            mover.Simulated = true;
            // 짧아진 체공 시간에도 기존 발판까지의 앞뒤 점프 거리를 보존한다.
            float speedScale = Mathf.Sqrt(mover.JumpGravity / GameSettings.Base.Character.Gravity);
            float previousHeight = mover.CourseJumpHeightOverride;
            float previousMultiplier = mover.JumpHeightMultiplier;
            try
            {
                // 관문의 실제 목마 출발선에서만 동료가 밀어 주는 도약을 보정한다.
                // 기존 협동 도약의 부상 보정에도 목마 높이 배율을 한 번만 더한다.
                if (assisted)
                {
                    mover.CourseJumpHeightOverride = height / Mathf.Max(.01f,
                        previousMultiplier * GameSettings.Tightrope.Piggyback.JumpHeightMultiplier);
                    alongSpeed = speed;
                }
                else alongSpeed *= speedScale;
                mover.JumpHeightMultiplier = previousMultiplier * GameSettings.Tightrope.Piggyback.JumpHeightMultiplier;
                mover.LaunchJump(alongSpeed);
            }
            finally
            {
                mover.CourseJumpHeightOverride = previousHeight;
                mover.JumpHeightMultiplier = previousMultiplier;
            }
            launchedAt = Time.time;
            system.RequestLocalJumpRelease();
        }

        void LaunchInDirection(Vector3 velocity)
        {
            var mover = localMover;
            var body = mover.Body;
            body.enabled = false;
            body.enabled = true;
            mover.Simulated = true;
            float previousMultiplier = mover.JumpHeightMultiplier;
            try
            {
                mover.JumpHeightMultiplier *= GameSettings.Tightrope.Piggyback.JumpHeightMultiplier;
                mover.StartDirectionalJump(velocity);
            }
            finally { mover.JumpHeightMultiplier = previousMultiplier; }
            launchedAt = Time.time;
            system.RequestLocalJumpRelease();
        }

        bool LaunchLane(int direction)
        {
            var mover = localMover;
            float previousMultiplier = mover.JumpHeightMultiplier;
            try
            {
                mover.JumpHeightMultiplier = previousMultiplier * GameSettings.Tightrope.Piggyback.JumpHeightMultiplier;
                if (!mover.LaunchLaneJump(direction)) return false;
            }
            finally { mover.JumpHeightMultiplier = previousMultiplier; }
            var body = mover.Body;
            body.enabled = false;
            body.enabled = true;
            mover.Simulated = true;
            launchedAt = Time.time;
            system.RequestLocalJumpRelease();
            return true;
        }

        /// <summary>내 캐릭터가 위에 있으면 이동 계산을 끄고, 내려오면 켜고 내려놓는다.</summary>
        void UpdateLocal(NetworkPlayer local)
        {
            // A successful rope catch may arrive before the old stack's unlink.
            // Hand off without re-enabling the mover owned by the hang system.
            if (IsRopeHanging(local))
            {
                // A rescue can finish before a delayed unlink. Remember that the rope already took over.
                if (localMover != null || (local != fallingLocal && system.GetBelow(local) != null)) ReleaseForFall(local);
                if (system.GetBelow(local) == null) fallingLocal = null;
                return;
            }
            if (local != null && (local == fallingLocal || local.IsDroppingFromSupport))
            {
                if (localMover != null) ReleaseForFall(local);
                if (system.GetBelow(local) == null) fallingLocal = null;
                return;
            }
            if (IsCrossing(local))
            { ReleaseForDevice(local); return; }
            var below = system.GetSupportingPlayer(local);
            if (below == null && system.GetBelow(local) != null)
            {
                // Do not put down a passenger or disable their mover while the host unlinks a fallen stack.
                Release();
                return;
            }

            if (launchedAt >= 0f)
            {
                if (below == null)
                {
                    // 분리 점프로 해제됨: 이동 부품이 착지까지 처리하므로 내려놓지 않는다
                    launchedAt = -1f;
                    localMover = null;
                    localBottom = null;
                    return;
                }
                if (Time.time - launchedAt < LaunchTimeout || (localMover != null && localMover.IsAirborne)) return;
                launchedAt = -1f; // 해제가 거부됐다: 다시 머리 위로
                if (localMover != null) localMover.Simulated = false;
            }

            if (below != null)
            {
                localBottom = Bottom(below);
                if (localMover == null && local.TryGetComponent(out PlayerMover mover))
                {
                    localMover = mover;
                    localMover.Simulated = false;
                    localMover.ResetExternalMotion(false);
                }
                return;
            }

            EndHop(local);
            if (localMover == null) return;
            // 연쇄 추락·내 균형 추락으로 풀렸으면 내려놓지 않는다(그 자리에서 래그돌로 떨어진다)
            bool fell = local == null || local.State != PlayerState.Normal || system.WasDropped(local)
                        || (local.TryGetComponent(out PlayerBalance balance) && balance.HasFallen);
            // A deliberate rebound dismount resumes gravity where the rider is, at passenger height.
            bool putDown = !fell && !system.IsReboundDismount(local) && Time.time - restartedAt > RestartGrace
                && !IsCrossing(local) && localBottom != null && localBottom.State == PlayerState.Normal;
            // Capture/fall presentation can move the old carrier before this late unlink.
            // A surviving passenger then keeps their own position and resumes normal gravity.
            var bottom = localBottom;
            var released = localMover;
            Release();
            if (putDown && bottom != null)
            {
                PutDownBesideCarrier(released, bottom);
                released.SetControlEnabled(false);
                controlRestore = released;
            }
        }

        NetworkPlayer Bottom(NetworkPlayer player)
        {
            for (var below = system.GetBelow(player); below != null; below = system.GetBelow(player))
                player = below;
            return player;
        }

        static void PutDownBesideCarrier(PlayerMover mover, NetworkPlayer bottom)
        {
            if (!bottom.TryGetComponent(out PlayerMover bottomMover)) return;
            Vector3 forward = bottomMover.CourseForward;
            if (forward == Vector3.zero) forward = bottom.transform.forward;
            float gap = bottomMover.BodyRadius + mover.BodyRadius + GameSettings.Base.Character.PlayerGap;
            Vector3 feet = bottom.transform.position;
            foreach (var direction in new[] { forward, -forward })
            {
                Vector3 position = feet + direction * gap;
                if (!HasRoomForPassenger(mover, position) || PassengerTravel(mover, feet, direction, gap) < gap - .002f) continue;
                mover.Relocate(position, bottom.transform.rotation);
                return;
            }
            mover.ResetExternalMotion(true);
        }

        void HandleRestarted(NetworkPlayer player)
        {
            if (player == null || !player.IsLocal) return;
            restartedAt = Time.time;
            Release();
        }

        internal bool ReleaseForDevice(NetworkPlayer player)
        {
            if (player == null || !player.IsLocal || localMover == null || localMover.gameObject != player.gameObject) return false;
            var released = localMover;
            Release();
            // 다음 Update에 그네가 인계받더라도 목마의 Simulated=false를 복원값으로 저장하지 않는다.
            released.Simulated = true;
            return true;
        }

        internal void ReleaseForFall(NetworkPlayer player)
        {
            if (player == null || !player.IsLocal) return;
            Release();
            fallingLocal = player;
        }

        internal void ReleaseForSceneChange() => Release();

        internal void DismountOnPlatform(NetworkPlayer player, Vector3 position)
        {
            if (player == null || !player.IsLocal || player.State != PlayerState.Normal
                || !player.TryGetComponent(out PlayerMover mover)) return;
            if (PiggybackSystem.UsesOfficialPlatformRecovery
                && (IsCrossing(player) || player.IsDroppingFromSupport || launchedAt >= 0f)) return;
            if (player.TryGetComponent(out PlayerBalance balance))
            {
                if (balance.HasFallen) return;
                balance.SetBalanceActive(false);
            }
            // 기존 F 해제의 '맨 아래 사람 바로 앞' 위치는 쓰지 않는다.
            Release();
            mover.Relocate(position, player.transform.rotation);
        }

        /// <summary>내 캐릭터의 이동 계산을 되돌린다(내려놓지 않음).</summary>
        void Release()
        {
            fallingLocal = null;
            EndHop(NetworkPlayer.Local);
            ClearCarriedAirborne();
            if (controlRestore != null)
            {
                controlRestore.ClearPendingInput();
                var local = NetworkPlayer.Local;
                if (local != null && local.State == PlayerState.Normal) controlRestore.SetControlEnabled(true);
                controlRestore = null;
            }
            if (localMover != null)
            {
                localMover.ClearPendingInput();
                // Capture already owns movement when this late stack release runs.
                if (!IsCrossing(NetworkPlayer.Local) && NetworkPlayer.Local?.State != PlayerState.EscapeCaptured)
                    localMover.Simulated = true;
            }
            localMover = null;
            localBottom = null;
            launchedAt = -1f;
        }
    }
}

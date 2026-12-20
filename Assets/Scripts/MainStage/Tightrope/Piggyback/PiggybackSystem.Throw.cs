using System;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CurtainCall.Tightrope
{
    /// <summary>
    /// 목마 던지기·머리 위 착지 탑승(Task-20261220-244, 대기실·공연 공통 조작).
    /// F 짧게: 위 사람들을 목마 그대로 앞에 내려놓는다(PiggybackSystem.PutDown).
    /// 던지기: 목마 아래 사람(설정으로 중간 층 허용)이 F를 길게 누르고 있으면 힘이 최소~최대를 오르내리며 예상 궤적을 보여 주고,
    /// 떼면 화면 중앙 방향으로 바로 위 사람을 던진다. 그 위에 탄 사람은 함께 날아간다.
    /// 힘은 인원 수와 무관하다(차징 값이 같으면 몇 명이든 같은 속도). 호스트가 승인하면 먼저 날아갈 사람의 화면에 발사를 보내고, 그다음 연결을 끊는다(같은 순서 보장 채널).
    /// 던진 낙하는 일반 낙하 규칙을 따른다(목마 해제 감면 없음). 던져진 뒤 잠시는 목마 분리 점프처럼 높은 그네를 잡을 수 있다.
    /// 착지 탑승: 떨어지는 중에 다른 단원(목마면 맨 위) 머리에 닿으면 호스트가 바로 맨 위로 태운다. 탑승하면 낙하 피해가 없다.
    /// </summary>
    /// <summary>
    /// 받을 화면이 없는 단원(호스트가 직접 움직이는 테스트 AI 등)의 던지기 발사·앞에 내려놓기를 대신 처리한다.
    /// 단원 오브젝트에 붙어 있으면 네트워크 메시지 대신 이것을 부른다.
    /// </summary>
    public interface IThrowLaunchReceiver
    {
        bool ReceiveThrow(ulong throwerId, Vector3 velocity);
        void ReceivePutDown(Vector3 feet);
    }

    public sealed partial class PiggybackSystem
    {
        const string ThrowMessage = "CurtainCall.Tightrope.PiggybackThrow";
        const string ThrownResult = "던지기: 위 단원을 던짐";
        const string LandingLinkedResult = "착지 탑승: 머리 위에 올라탐";

        /// <summary>공통 F 선택에서 던지기를 가리키는 대상.</summary>
        public static readonly object ThrowToken = new();

        /// <summary>호스트: 던지기가 승인됐을 때(던진 사람, 날아간 사람).</summary>
        public event Action<NetworkPlayer, NetworkPlayer> Thrown;

        /// <summary>호스트: 착지 탑승이 승인됐을 때(올라탄 사람, 아래 목마의 맨 아래 사람).</summary>
        public event Action<NetworkPlayer, NetworkPlayer> LandingMounted;

        static TightropeSettings.PiggybackSettings Rules => GameSettings.Tightrope.Piggyback;

        /// <summary>
        /// 좌석·봉·외줄 장치를 쓰는 중인지. 대포 비행(트램펄린 반동 포함)은 빼고 본다.
        /// 대포에 탈 때 목마는 먼저 풀리므로, 비행 중에 위 사람이 있는 경우는 트램펄린 반동뿐이다.
        /// </summary>
        internal static bool UsingDeviceExceptFlight(NetworkPlayer player) => player != null && (
            HumanCannonSystem.Current != null && HumanCannonSystem.Current.IsSeated(player.OwnerClientId)
            || HumanCannonPoleSystem.Current != null && HumanCannonPoleSystem.Current.HeldBy(player.OwnerClientId) >= 0
            || TightropeSwingPole.Current != null && TightropeSwingPole.Current.IsCrossing(player)
            || TightropeRelayGate.Current != null && TightropeRelayGate.Current.IsHeld(player)
            || TightropeTrapeze.Current != null && TightropeTrapeze.Current.IsCrossing(player));

        /// <summary>지금 이 단원이 바로 위 사람을 던질 수 있는지. 입력·안내·호스트 판정이 함께 쓴다.</summary>
        public bool CanThrow(NetworkPlayer thrower)
        {
            if (!Rules.ThrowEnabled || !IsGameplayActive || CurtainCall.WaitingRoom.WaitingRoomCannonRehearsal.IsEnding) return false;
            if (thrower == null || !thrower.IsSpawned || thrower.State != PlayerState.Normal || !CanFollowStack(thrower)) return false;
            var above = GetAbove(thrower);
            if (above == null || !above.IsSpawned || !CanFollowStack(above)) return false;
            if (GetBelow(thrower) != null && (!Rules.MiddleCanThrow || GetSupportingPlayer(thrower) == null)) return false;
            // 손이 바쁜 상태(운반·치료·매달림·구조)는 던지지 못한다. 트램펄린 반동(비행)은 던질 수 있다.
            var hangs = TightropeHangSystem.Current;
            if (IsReleasedForFall(thrower) || HumanCannonCarry.Held(thrower.OwnerClientId) != null
                || CurtainCall.WaitingRoom.ExpertService.IsTreating(thrower.OwnerClientId)
                || hangs != null && (hangs.IsHanging(thrower) || hangs.IsRescuing(thrower))) return false;
            if (thrower.TryGetComponent(out PlayerBalance balance) && balance.HasFallen) return false;
            var carrier = GetCarrier(thrower);
            if (!Rules.AirborneThrow && carrier != null && carrier.IsAirborne) return false;
            return true;
        }

        // ── 던지기: 내 입력 ───────────────────────────────

        /// <summary>
        /// F가 던지기를 가리키면 다른 처리(탑승 등)로 넘기지 않는다. 실제 던지기는 차징(<see cref="UpdateLocalThrowCharge"/>)이 F를 뗄 때 한다.
        /// </summary>
        bool TryHandleThrowInput(NetworkPlayer local) => CanThrow(local) && CommonInteractionSelection.Allows(local, ThrowToken);

        void RequestThrow(NetworkPlayer local, float charge)
        {
            if (session == null || local == null) return;
            Vector3 velocity = LocalThrowVelocity(local, charge);
            CurtainCall.Telemetry.Pipeline.TelemetryRuntime.Mechanism(local, this, "PIGGYBACK_THROW", "ATTEMPT", local.transform.position);
            if (session.IsHost)
            {
                ShowResult(ServerTryThrow(LocalClientId, velocity));
                return;
            }
            var manager = Messaging;
            if (manager == null) return;
            using var writer = new FastBufferWriter(SceneHeaderBytes + 1 + 12, Allocator.Temp);
            writer.WriteValueSafe(ActiveSceneName());
            writer.WriteValueSafe((byte)Request.Throw);
            writer.WriteValueSafe(velocity);
            manager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        /// <summary>
        /// 던지는 사람 화면의 발사 속도. 화면 중앙(카메라 정면) 방향을 공통 각도 범위로 자른다.
        /// 외줄 위(코스 이동)는 카메라가 코스 뒤에 고정되어 옆을 겨눌 수 없으므로, A/D를 누른 쪽의 가장 가까운 닿는 줄로 수평 방향을 돌린다.
        /// </summary>
        internal Vector3 LocalThrowVelocity(NetworkPlayer thrower, float charge)
        {
            var camera = Camera.main;
            Vector3 aim = camera != null ? camera.transform.forward : thrower.transform.forward;
            Vector3 velocity = Rules.ThrowVelocity(aim, charge);
            var course = TightropeCourse.Current;
            if (course != null && course.UsesRopeRules(thrower) && thrower.TryGetComponent(out PlayerMover mover)
                && thrower.TryGetComponent(out PlayerInputReader reader) && reader.isActiveAndEnabled)
            {
                int side = Math.Sign(reader.Current.Posture) * TightropeControlScheme.LocalViewSign(mover);
                velocity = AimAtRope(course, thrower, mover, velocity, side);
            }
            return velocity;
        }

        /// <summary>같은 속도·각도로 닿을 수 있는 줄 중 <paramref name="side"/> 쪽에서 가장 가까운 줄로 수평 방향을 맞춘다. 0이면 코스 앞으로.</summary>
        internal static Vector3 AimAtRope(TightropeCourse course, NetworkPlayer thrower, PlayerMover mover, Vector3 velocity, int side)
        {
            Vector3 flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
            float horizontal = flat.magnitude, up = velocity.y, gravity = Mathf.Max(.01f, GameSettings.Base.Character.Gravity);
            Vector3 forward = course.Forward, right = course.Right;
            if (side == 0 || horizontal < .01f) return forward * horizontal + Vector3.up * up;
            // 날아갈 사람의 발은 던지는 사람 머리 높이에서 출발해 줄 높이(던지는 사람 발)로 내려온다.
            float drop = Mathf.Max(0f, mover.BodyHeight);
            float time = (up + Mathf.Sqrt(Mathf.Max(0f, up * up + 2f * gravity * drop))) / gravity;
            float reach = horizontal * time;
            Vector3 feet = thrower.transform.position;
            float mySide = course.GetSide(feet), myDistance = course.GetDistance(feet);
            float best = float.PositiveInfinity;
            Vector3 chosen = forward * horizontal;
            for (int lane = 0; lane < course.LaneCount; lane++)
            {
                float lateral = course.Layout.GetLaneSide(lane) - mySide;
                if (Math.Sign(lateral) != side || Mathf.Abs(lateral) < .2f || Mathf.Abs(lateral) > reach * .98f) continue;
                float along = Mathf.Sqrt(Mathf.Max(0f, reach * reach - lateral * lateral));
                if (!course.IsLaneUsable(lane, myDistance + along)) continue;
                if (Mathf.Abs(lateral) >= best) continue;
                best = Mathf.Abs(lateral);
                chosen = (forward * along + right * lateral).normalized * horizontal;
            }
            return chosen + Vector3.up * up;
        }

        // ── 던지기: 호스트 판정 ───────────────────────────

        internal string ServerTryThrow(ulong throwerId, Vector3 velocity)
        {
            var thrower = FindPlayer(throwerId);
            if (!CanThrow(thrower)) return "거부: 지금은 던질 수 없음";
            if (!float.IsFinite(velocity.x) || !float.IsFinite(velocity.y) || !float.IsFinite(velocity.z) || velocity.sqrMagnitude < .0001f)
                return "거부: 던지는 방향이 올바르지 않음";
            // 수평 방향·차징 힘은 던진 사람 화면 값을 쓰고, 힘 범위와 올려 각도는 호스트 세팅으로 다시 자른다.
            velocity = Rules.ClampThrowVelocity(velocity);
            var thrown = GetAbove(thrower);
            trapezeEntries[thrown.OwnerClientId] = (throwerId, Time.timeAsDouble + Rules.ThrowTrapezeWindow);
            // 날아갈 사람 화면이 먼저 발사해야 연결 해제를 일반 하차(내려놓기)로 처리하지 않는다.
            SendThrowLaunch(thrown, throwerId, velocity);
            belowOf.Remove(thrown.OwnerClientId);
            aboveOf.Remove(throwerId);
            ServerBroadcast();
            CurtainCall.Telemetry.Pipeline.TelemetryRuntime.Mechanism(thrower, this, "PIGGYBACK_THROW", "THROWN:" + thrown.OwnerClientId, thrower.transform.position);
            if (Thrown != null)
                foreach (Action<NetworkPlayer, NetworkPlayer> observer in Thrown.GetInvocationList())
                    try { observer(thrower, thrown); }
                    catch (Exception error) { Debug.LogException(error, this); }
            return ThrownResult;
        }

        void SendThrowLaunch(NetworkPlayer thrown, ulong throwerId, Vector3 velocity)
        {
            if (thrown.TryGetComponent(out IThrowLaunchReceiver receiver) && receiver.ReceiveThrow(throwerId, velocity)) return;
            if (thrown.OwnerClientId == LocalClientId)
            {
                ApplyLocalThrow(throwerId, velocity);
                return;
            }
            var manager = Messaging;
            if (manager == null) return;
            using var writer = new FastBufferWriter(SceneHeaderBytes + 8 + 12, Allocator.Temp);
            writer.WriteValueSafe(ActiveSceneName());
            writer.WriteValueSafe(throwerId);
            writer.WriteValueSafe(velocity);
            manager.SendNamedMessage(ThrowMessage, thrown.OwnerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        void HandleThrowMessage(ulong senderId, FastBufferReader reader)
        {
            if (senderId != NetworkManager.ServerClientId || !IsCurrentSceneMessage(ref reader, 20)) return;
            reader.ReadValueSafe(out ulong throwerId);
            reader.ReadValueSafe(out Vector3 velocity);
            if (!float.IsFinite(velocity.sqrMagnitude)) return;
            ApplyLocalThrow(throwerId, velocity);
        }

        /// <summary>내 캐릭터가 던져졌다. 아직 머리 위에 붙어 있으면 그 자리에서 발사한다.</summary>
        void ApplyLocalThrow(ulong throwerId, Vector3 velocity)
        {
            var local = NetworkPlayer.Local;
            if (local == null || local.State != PlayerState.Normal || GetBelow(local) == null) return;
            trapezeEntries[local.OwnerClientId] = (throwerId, Time.timeAsDouble + Rules.ThrowTrapezeWindow);
            local.MarkThrownFromStack();
            GetComponent<PiggybackFollow>()?.LaunchThrown(local, velocity);
            ShowResult("던져짐: 날아가는 중");
        }

        // ── 머리 위 착지 탑승 ─────────────────────────────

        /// <summary>
        /// 떨어지는 내 발이 다른 목마 맨 위(혼자면 그 사람) 머리 근처인지. 목마는 맨 아래 사람 하나로만 본다.
        /// 상대가 공중(트램펄린 반동 등)이어도 받는다. 최종 연결은 호스트가 다시 확인한다.
        /// </summary>
        internal NetworkPlayer FindLandingTarget(NetworkPlayer climber, PlayerMover mover, Vector3 feet, float slack = 0f)
        {
            if (!Rules.LandingMount || climber == null || mover == null || IsInStack(climber)) return null;
            NetworkPlayer target = null;
            float best = float.PositiveInfinity;
            foreach (var other in NetworkPlayer.All)
            {
                if (other == null || other == climber || !other.IsSpawned || belowOf.ContainsKey(other.OwnerClientId)) continue;
                if (!CanCarryLanding(other) || !other.TryGetComponent(out PlayerMover otherMover)) continue;
                Vector3 head = PiggybackFollow.HeadAboveStack(this, other);
                float dy = feet.y - head.y;
                if (dy < -Rules.LandingMountHeight - slack || dy > Rules.LandingMountHeight + slack) continue;
                Vector3 flat = Vector3.ProjectOnPlane(feet - head, Vector3.up);
                float radius = (mover.BodyRadius + otherMover.BodyRadius) * Rules.LandingMountRadius + slack;
                float distance = flat.sqrMagnitude;
                if (distance > radius * radius || distance >= best) continue;
                best = distance;
                target = other;
            }
            return target;
        }

        /// <summary>목마 전원(맨 아래부터)이 사람을 더 받을 수 있는 상태인지. 공중은 허용한다.</summary>
        bool CanCarryLanding(NetworkPlayer bottom)
        {
            if (BlocksNewPassenger(bottom)) return false;
            for (var member = bottom; member != null; member = GetAbove(member))
                if (member.State != PlayerState.Normal || member.IsDroppingFromSupport || UsingDeviceExceptFlight(member) || LeavesStackNow(member)
                    || CurtainCall.WaitingRoom.ExpertService.IsTreating(member.OwnerClientId)
                    || member.TryGetComponent(out PlayerBalance balance) && balance.HasFallen
                    || (TightropeHangSystem.Current?.IsHanging(member) ?? false)) return false;
            return true;
        }

        /// <summary>내 캐릭터가 떨어지다 동료 머리에 닿았다. 호스트에 탑승을 요청한다.</summary>
        internal void RequestLandingLink(NetworkPlayer target)
        {
            var local = NetworkPlayer.Local;
            if (session == null || local == null || target == null) return;
            Vector3 feet = local.transform.position;
            if (session.IsHost)
            {
                ShowResult(ServerTryLandingLink(LocalClientId, target.OwnerClientId, feet));
                return;
            }
            var manager = Messaging;
            if (manager == null) return;
            using var writer = new FastBufferWriter(SceneHeaderBytes + 1 + 8 + 12, Allocator.Temp);
            writer.WriteValueSafe(ActiveSceneName());
            writer.WriteValueSafe((byte)Request.LandingLink);
            writer.WriteValueSafe(target.OwnerClientId);
            writer.WriteValueSafe(feet);
            manager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        string ServerTryLandingLink(ulong climberId, ulong targetId, Vector3 feet)
        {
            if (!Rules.LandingMount) return "거부: 착지 탑승 꺼짐";
            var climber = FindPlayer(climberId);
            var target = FindPlayer(targetId);
            if (climber == null || target == null || climber == target) return "거부: 착지 탑승 대상을 찾지 못함";
            if (climber.State != PlayerState.Normal || IsInStack(climberId) || UsingDevice(climber) || LeavesStackNow(climber)
                || HumanCannonCarry.HasOccupiedHands(climber)) return "거부: 지금은 올라탈 수 없음";
            if (!float.IsFinite(feet.x) || !float.IsFinite(feet.y) || !float.IsFinite(feet.z)
                || (feet - climber.LatestOwnerPosition).sqrMagnitude > 9f) return "거부: 착지 위치가 올바르지 않음";
            if (!climber.TryGetComponent(out PlayerMover mover)) return "거부: 몸통을 찾지 못함";
            var bottom = FindPlayer(BottomOf(targetId));
            if (bottom == null || !CanCarryLanding(bottom)) return "거부: 상대 목마가 받을 수 없는 상태";
            // 두 화면의 위치 차이를 감안해 소유자 기준 머리 위치와 판정 여유를 함께 본다.
            var found = FindLandingTarget(climber, mover, feet, .6f);
            if (found == null || BottomOf(found.OwnerClientId) != bottom.OwnerClientId) return "거부: 머리 위가 아님";
            Vector3 head = PiggybackFollow.HeadAboveStack(this, bottom);
            if (mover.FreeMovement && !PiggybackFollow.HasRoomForPassenger(mover, head)) return "거부: 머리 위 공간이 부족함";
            ulong top = TopOf(bottom.OwnerClientId);
            belowOf[climberId] = top;
            aboveOf[top] = climberId;
            trapezeEntries.Remove(climberId);
            ServerBroadcast();
            if (LandingMounted != null)
                foreach (Action<NetworkPlayer, NetworkPlayer> observer in LandingMounted.GetInvocationList())
                    try { observer(climber, bottom); }
                    catch (Exception error) { Debug.LogException(error, this); }
            return LandingLinkedResult;
        }

        bool TryHandlePayloadRequest(ulong senderId, Request request, ref FastBufferReader reader)
        {
            switch (request)
            {
                case Request.Throw:
                    if (!reader.TryBeginRead(12)) return true;
                    reader.ReadValueSafe(out Vector3 velocity);
                    Reply(senderId, IsGameplayActive ? ServerTryThrow(senderId, velocity) : "거부: 목마 기능이 비활성 상태");
                    return true;
                case Request.LandingLink:
                    if (!reader.TryBeginRead(8 + 12)) return true;
                    reader.ReadValueSafe(out ulong target);
                    reader.ReadValueSafe(out Vector3 feet);
                    Reply(senderId, IsGameplayActive ? ServerTryLandingLink(senderId, target, feet) : "거부: 목마 기능이 비활성 상태");
                    return true;
                case Request.PutDown:
                    Reply(senderId, IsGameplayActive ? ServerTryPutDown(senderId) : "거부: 목마 기능이 비활성 상태");
                    return true;
            }
            return false;
        }
    }
}

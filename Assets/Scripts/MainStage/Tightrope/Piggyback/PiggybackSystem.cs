using System;
using System.Collections.Generic;
using CurtainCall.EscapeRoute;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.Settings;
using DG.Tweening;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using CurtainCall.HumanCannon;

namespace CurtainCall.Tightrope
{
    /// <summary>
    /// 목마 연결·해제. F 탭으로 타고 F 홀드로 내려오며, 방향 입력과 Space는 분리 점프를 요청한다.
    /// 호스트가 판정해 연결 상태(누가 누구 위에 있는지)를 모든 화면에 보낸다.
    /// 연결: 올라가는 사람은 단독(위아래 아무도 없음)이고, 가장 가까운 동료(목마면 맨 아래 사람 기준 거리)가 세팅 연결 거리 안이면 그 목마의 맨 위에 올라간다.
    /// 해제: 내 아래에 사람이 있고 내 위에 사람이 없을 때 본인만 내려온다.
    /// 연쇄 추락(Harness/Project/Decisions/tightrope-balance.md 2026-10-04): 목마에 속한 사람이 추락하면 호스트가 그 위 전원을 추락시키고(떨어짐 대상),
    /// 그 사람과 위쪽 연결을 모두 끊고, 바로 아래 사람에게 반동 충격 1회를 준다. 대상의 소유자 화면이 균형 추락(래그돌)·충격을 적용한다.
    /// 각 층의 균형에 전체 인원과 위층 균형값 합을 넣는다. 게이지는 각자 계산하며 남의 균형값은 기존 007 공유 값을 읽는다.
    /// 네트워크 오브젝트가 아니므로 NGO 이름 붙은 메시지로 주고받는다(<see cref="CourseShapeSync"/>와 같은 방식). 씬에 하나 둔다.
    /// </summary>
    [DefaultExecutionOrder(-100)] // PlayerBalance.Update 전에 목마 배율·위층 합계를 넣는다
    public sealed partial class PiggybackSystem : MonoBehaviour
    {
        const string RequestMessage = "CurtainCall.Tightrope.PiggybackRequest";
        const string LinksMessage = "CurtainCall.Tightrope.PiggybackLinks";
        const string ResultMessage = "CurtainCall.Tightrope.PiggybackResult";
        const int SceneHeaderBytes = 132;

        enum Request : byte { Interact, Release, Sync, LaneLanding, JumpRelease, Throw, LandingLink, PutDown, CancelCharge, BeginCharge }

        const string LaneLinkedResult = "옆줄 착지: 목마 탑승";

        [Tooltip("테스트 표시: 화면 왼쪽 아래에 목마 연결 상태와 마지막 결과를 쓴다.")]

        /// <summary>씬의 목마 기능. 없으면 null.</summary>
        public static PiggybackSystem Current { get; private set; }

        /// <summary>연결 상태가 바뀌었을 때(모든 화면, 호스트가 보낸 값 기준).</summary>
        public event Action LinksChanged;

        /// <summary>내 요청이 거부·처리됐을 때 결과 문구(내 화면만).</summary>
        public event Action<string> LocalResult;
        public event Action HandholdLanded;
        /// <summary>호스트가 옆줄 손잡기 착지를 확정한 두 사람(착지자·접촉 대상). 표시 이벤트와 구분한다.</summary>
        public event Action<NetworkPlayer, NetworkPlayer> HandholdConfirmed;
        public bool SuppressLegacyFeedback { get; set; }

        // 위 사람 clientId → 바로 아래 사람 clientId
        readonly Dictionary<ulong, ulong> belowOf = new();
        readonly Dictionary<ulong, ulong> aboveOf = new();
        readonly HashSet<ulong> carriersFromRope = new();
        readonly Dictionary<ulong, ulong> reboundDismounts = new();
        readonly Dictionary<ulong, (ulong Helper, double Until)> trapezeEntries = new();

        NetworkSessionManager session;
        CustomMessagingManager messaging; // 핸들러를 등록한 곳(접속마다 새로 생긴다)
        PlayerInteraction interaction;
        readonly HashSet<ulong> lastDropped = new(); // 마지막 연결 변경 때 연쇄로 떨어진 사람들
        Sequence handholdTween;
        float handholdAlpha;
        GUIStyle handholdStyle;
        bool gameplayActive;

        /// <summary>일시적인 목마 입력 차단. 일반 씬·대기실에서도 기본값은 false다.</summary>
        public static bool Suppressed { get; set; }
        internal bool IsGameplayActive => !Suppressed && isActiveAndEnabled;

        /// <summary>손잡기 착지 표시(내 화면만). 새 착지·재시작·사망에는 이전 연출을 정리한다.</summary>
        public void ShowHandholdLanding()
        {
            if (!IsGameplayActive) return;
            ClearHandhold();
            HandholdLanded?.Invoke();
            if (SuppressLegacyFeedback) return;
            handholdTween = DOTween.Sequence().SetUpdate(true)
                .Append(DOTween.To(() => handholdAlpha, value => handholdAlpha = value, 1f, 0.2f))
                .AppendInterval(1.2f)
                .Append(DOTween.To(() => handholdAlpha, value => handholdAlpha = value, 0f, 0.4f))
                .OnComplete(() => handholdTween = null);
        }

        void ClearHandhold()
        {
            handholdTween?.Kill();
            handholdTween = null;
            handholdAlpha = 0f;
        }

        /// <summary>옆줄 착지의 겹친 동료가 합체 가능한지. 최종 연결은 호스트가 다시 확인한다.</summary>
        public bool CanLaneLink(NetworkPlayer climber, NetworkPlayer target, bool predictTopRelease = false)
        {
            if (!IsGameplayActive || CurtainCall.WaitingRoom.WaitingRoomCannonRehearsal.IsEnding) return false;
            if (climber == null || target == null || climber == target) return false;
            if (HumanCannonCarry.HasOccupiedHands(climber) || UsingDevice(climber) || UsingDevice(target)
                || CurtainCall.WaitingRoom.ExpertService.IsTreating(target.OwnerClientId) || BlocksNewPassenger(target)) return false;
            if (TightropeCourse.Current == null || !TightropeCourse.Current.UsesRopeRules(climber) || !TightropeCourse.Current.UsesRopeRules(target)) return false;
            var pole = TightropeSwingPole.Current;
            if (pole != null && (pole.IsCrossing(climber) || pole.IsCrossing(target))) return false;
            if (TightropeRelayGate.Current != null && (TightropeRelayGate.Current.IsHeld(climber) || TightropeRelayGate.Current.IsHeld(target))) return false;
            if (TightropeTrapeze.Current != null && (TightropeTrapeze.Current.IsCrossing(climber) || TightropeTrapeze.Current.IsCrossing(target))) return false;
            if (IsInStack(climber) && (!predictTopRelease || GetAbove(climber) != null
                || BottomOf(climber.OwnerClientId) == BottomOf(target.OwnerClientId))) return false;
            if (climber.State != PlayerState.Normal || target.State != PlayerState.Normal || climber.IsDroppingFromSupport) return false;
            for (var member = FindPlayer(BottomOf(target.OwnerClientId)); member != null; member = GetAbove(member))
                if (member.State != PlayerState.Normal || member.IsAirborne || member.IsDroppingFromSupport || UsingDevice(member)) return false;
            return true;
        }

        /// <summary>옆줄 착지 순간 지정한 동료의 목마에 합류 요청. F 연결의 근처 탐색과 구분한다.</summary>
        public void RequestLaneLanding(NetworkPlayer target)
        {
            var local = NetworkPlayer.Local;
            if (session == null || !CanLaneLink(local, target)) return;
            CurtainCall.Telemetry.Pipeline.TelemetryRuntime.Mechanism(local,this,"HANDHOLD","ATTEMPT:"+target.OwnerClientId,local.transform.position);
            Vector3 landing = local.transform.position;
            if (session.IsHost)
            {
                Reply(LocalClientId, ServerTryLaneLink(LocalClientId, target.OwnerClientId, landing));
                return;
            }
            var manager = Messaging;
            if (manager == null) return;
            using var writer = new FastBufferWriter(SceneHeaderBytes + 21, Allocator.Temp);
            writer.WriteValueSafe(ActiveSceneName());
            writer.WriteValueSafe((byte)Request.LaneLanding);
            writer.WriteValueSafe(target.OwnerClientId);
            writer.WriteValueSafe(landing);
            manager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        string ServerTryLaneLink(ulong climberId, ulong targetId, Vector3 landing)
        {
            var climber = FindPlayer(climberId);
            var target = FindPlayer(targetId);
            if (!CanLaneLink(climber, target)) return "거부: 옆줄 착지 대상이 합체할 수 없는 상태";
            if (!float.IsFinite(landing.x) || !float.IsFinite(landing.y) || !float.IsFinite(landing.z)) return "거부: 착지 위치가 올바르지 않음";
            if (!climber.TryGetComponent(out PlayerMover climberMover) || !target.TryGetComponent(out PlayerMover targetMover)) return "거부: 몸통을 찾지 못함";
            Vector3 offset = target.transform.position - landing;
            float height = Mathf.Abs(offset.y);
            offset.y = 0f;
            float reach = climberMover.BodyRadius + targetMover.BodyRadius + GameSettings.Base.Character.PlayerGap;
            var course = TightropeCourse.Current;
            if (course == null || !course.TryGetRopePoint(landing, out int lane, out _) || !course.TryGetRopePoint(target.transform.position, out int targetLane, out _) || lane != targetLane
                || height >= Mathf.Max(climberMover.BodyHeight, targetMover.BodyHeight) || offset.sqrMagnitude > reach * reach
                || Vector3.Distance(climber.transform.position, landing) > GameSettings.Tightrope.Piggyback.LinkDistance)
                return "거부: 옆줄 착지 대상이 겹친 위치에서 벗어남";
            ulong top = TopOf(targetId);
            belowOf[climberId] = top;
            aboveOf[top] = climberId;
            ServerBroadcast();
            if (HandholdConfirmed != null)
                foreach (Action<NetworkPlayer, NetworkPlayer> observer in HandholdConfirmed.GetInvocationList())
                    try { observer(climber, target); }
                    catch (Exception error) { Debug.LogException(error, this); }
            return LaneLinkedResult;
        }

        bool runtimeFallback;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InitializeSceneHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (NetworkPlayer.All.Count > 0) EnsureExists();
        }

        static void OnActiveSceneChanged(Scene previous, Scene next)
        {
            if (!previous.IsValid() || previous == next || Current == null) return;
            Current.GetComponent<PiggybackFollow>()?.ReleaseForSceneChange();
            Current.LeaveGameplay();
        }

        public static void EnsureExists()
        {
            if (Current != null && Current.isActiveAndEnabled) return;
            var authored = FindAnyObjectByType<PiggybackSystem>();
            if (authored != null && authored.isActiveAndEnabled) { Current = authored; return; }
            var root = new GameObject("CommonPiggyback");
            root.SetActive(false);
            var system = root.AddComponent<PiggybackSystem>();
            system.runtimeFallback = true;
            system.SuppressLegacyFeedback = true;
            root.AddComponent<PiggybackFollow>();
            DontDestroyOnLoad(root);
            root.SetActive(true);
        }

        void Awake() => ClaimCurrent();

        void ClaimCurrent()
        {
            var previous = Current;
            if (previous != null && previous != this)
            {
                // 꺼진 리허설 루트는 다음 활성화 때 다시 OnEnable을 받아야 한다.
                if (previous.isActiveAndEnabled)
                {
                    previous.enabled = false;
                    if (previous.TryGetComponent(out PiggybackFollow follow)) follow.enabled = false;
                }
                if (previous.runtimeFallback) Destroy(previous.gameObject);
            }
            Current = this;
        }

        void OnEnable()
        {
            if (Current != this) ClaimCurrent();
            NetworkPlayer.LocalSpawned += Bind;
            NetworkPlayer.LocalDespawned += Unbind;
            NetworkPlayer.Restarted += HandleRestarted;
            if (NetworkPlayer.Local != null) Bind(NetworkPlayer.Local);
        }

        void OnDisable()
        {
            NetworkPlayer.LocalSpawned -= Bind;
            NetworkPlayer.LocalDespawned -= Unbind;
            NetworkPlayer.Restarted -= HandleRestarted;
            LeaveGameplay();
            Unregister();
            if (session != null)
            {
                session.ConnectionStateChanged -= HandleConnectionState;
                session = null;
            }
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (throwAimView != null) Destroy(throwAimView);
        }

        void Update()
        {
            var local = NetworkPlayer.Local;
            if (local == null || local.State != PlayerState.Normal || (local.TryGetComponent(out PlayerBalance balance) && balance.HasFallen)) ClearHandhold();

            // 세션 매니저는 접속 UI가 나중에 만들 수 있으므로 생길 때 붙는다
            if (session == null && NetworkSessionManager.Instance != null)
            {
                session = NetworkSessionManager.Instance;
                session.ConnectionStateChanged += HandleConnectionState;
                HandleConnectionState(session.ConnectionState);
            }

            if (!IsGameplayActive) { LeaveGameplay(); return; }
            bool entered = !gameplayActive;
            gameplayActive = true;
            if (local == null) Unbind();
            else if (interaction == null || interaction.gameObject != local.gameObject) Bind(local);
            // 공연 스냅샷보다 먼저 받은 연결 패킷은 버렸을 수 있으므로 실제 입장 때 다시 받는다.
            if (entered && session != null && session.ConnectionState == SessionConnectionState.Client) SendRequest(Request.Sync);
            UpdateLocalThrowCharge(local);

            if (session != null && session.IsHost)
            {
                ServerReleaseWaitingRoomStates();
                ServerResolveFalls();
                ServerPruneMissing();
                ServerResolvePlatformDismounts();
                bool landedAfterDismount = PruneReboundDismounts();
                if (PruneThrowCharges() || landedAfterDismount) ServerBroadcast();
                ServerResolvePendingThrows();
            }
            UpdateStackBalance();
        }

        /// <summary>계산 전 위층 값을 읽어 넣는다. 단독·사망한 사람에게는 이전 목마 영향을 남기지 않는다.</summary>
        void UpdateStackBalance()
        {
            if (!IsGameplayActive) return;
            foreach (var player in NetworkPlayer.All)
            {
                if (player == null || !player.TryGetComponent(out PlayerBalance balance)) continue;
                int size = 1;
                float sum = 0f;
                var supporting = GetSupportingPlayer(player);
                if (CanFollowStack(player) && !balance.HasFallen && (supporting != null || GetBelow(player) == null))
                {
                    for (var lower = supporting; lower != null; lower = GetBelow(lower)) size++;
                    for (var upper = GetAbove(player); upper != null; upper = GetAbove(upper))
                    {
                        if (!CanFollowStack(upper)) break;
                        size++;
                        if (upper.TryGetComponent(out PlayerBalance upperBalance)
                            && upperBalance.IsActive && !upperBalance.HasFallen)
                            sum += upperBalance.Value;
                    }
                }
                if (size > 1 && player.State == PlayerState.Normal && !balance.HasFallen)
                {
                    var course = TightropeCourse.Current;
                    bool onRope = course != null && course.IsTraversalActive
                        && course.PiggybackUsesRopeBalance(GetCarrier(player), balance.IsActive);
                    if (!onRope && balance.IsActive) balance.SetBalanceActive(false);
                }
                balance.SetStackSize(size);
                balance.SetUpperBalanceSum(sum);
            }
        }

        void ResetStackBalance()
        {
            foreach (var player in NetworkPlayer.All)
            {
                if (player == null || !player.TryGetComponent(out PlayerBalance balance)) continue;
                balance.SetStackSize(1);
                balance.SetUpperBalanceSum(0f);
            }
        }

        // ── 조회 (모든 화면) ─────────────────────────────

        /// <summary>바로 아래 사람. 없으면 null.</summary>
        public NetworkPlayer GetBelow(NetworkPlayer player) =>
            player != null && belowOf.TryGetValue(player.OwnerClientId, out ulong id) ? FindPlayer(id) : null;

        // A replicated link can outlive a fall or a handoff for a frame.
        // 2026-12-20(Task-244): 트램펄린 반동은 대포 비행 상태를 쓰지만 목마는 유지한다(함께 튀기·반동 중 던지기). 좌석·봉·외줄 장치는 기존대로 끊는다.
        internal bool CanFollowStack(NetworkPlayer player) => player != null && player.State == PlayerState.Normal
            && !IsReleasedForFall(player) && !UsingDeviceExceptFlight(player)
            && !(TightropeHangSystem.Current?.IsHanging(player) ?? false);

        internal NetworkPlayer GetSupportingPlayer(NetworkPlayer rider)
        {
            if (!IsGameplayActive || !CanFollowStack(rider)) return null;
            var below = GetBelow(rider);
            for (var current = below; current != null; current = GetBelow(current))
                if (!CanFollowStack(current)) return null;
            return below;
        }

        /// <summary>바로 위 사람. 없으면 null.</summary>
        public NetworkPlayer GetAbove(NetworkPlayer player) =>
            player != null && aboveOf.TryGetValue(player.OwnerClientId, out ulong id) ? FindPlayer(id) : null;

        /// <summary>목마에 속해 있는지(위나 아래에 누가 있음).</summary>
        public bool IsInStack(NetworkPlayer player) =>
            player != null && IsInStack(player.OwnerClientId);

        internal NetworkPlayer GetCarrier(NetworkPlayer player)
        {
            ulong bottom = BottomOf(player.OwnerClientId);
            return bottom == player.OwnerClientId ? player : FindPlayer(bottom);
        }

        /// <summary>내가 속한 목마의 전체 인원. 단독이면 1.</summary>
        public int GetStackSize(NetworkPlayer player)
        {
            if (player == null) return 1;
            ulong bottom = BottomOf(player.OwnerClientId);
            int size = 1;
            for (ulong id = bottom; aboveOf.TryGetValue(id, out ulong up); id = up) size++;
            return size;
        }

        /// <summary>몇 번째 층인지(맨 아래 1). 단독이면 1.</summary>
        public int GetFloor(NetworkPlayer player)
        {
            if (player == null) return 1;
            int floor = 1;
            for (ulong id = player.OwnerClientId; belowOf.TryGetValue(id, out ulong down); id = down) floor++;
            return floor;
        }

        /// <summary>두 사람이 같은 목마에 속해 있는지(위아래 어느 쪽이든). 같은 사람이거나 둘 중 하나가 단독이면 false.</summary>
        public bool IsSameStack(NetworkPlayer a, NetworkPlayer b)
        {
            if (a == null || b == null || a == b) return false;
            ulong idA = a.OwnerClientId, idB = b.OwnerClientId;
            if (!IsInStack(idA) || !IsInStack(idB)) return false;
            return BottomOf(idA) == BottomOf(idB);
        }

        /// <summary>마지막 연결 변경이 이 사람을 연쇄 추락시킨 것인지(내려놓기 대신 추락 처리).</summary>
        public bool WasDropped(NetworkPlayer player) =>
            player != null && lastDropped.Contains(player.OwnerClientId);

        internal bool IsReleasedForFall(NetworkPlayer player) => player != null
            && (player.IsDroppingFromSupport || TryGetComponent(out PiggybackFollow follow) && follow.IsReleasedForFall(player));

        bool IsInStack(ulong id) => belowOf.ContainsKey(id) || aboveOf.ContainsKey(id);

        ulong BottomOf(ulong id)
        {
            while (belowOf.TryGetValue(id, out ulong down)) id = down;
            return id;
        }

        ulong TopOf(ulong id)
        {
            while (aboveOf.TryGetValue(id, out ulong up)) id = up;
            return id;
        }

        static NetworkPlayer FindPlayer(ulong clientId)
        {
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.OwnerClientId == clientId) return player;
            return null;
        }

        // ── 내 입력 ─────────────────────────────────────

        void Bind(NetworkPlayer local)
        {
            Unbind();
            if (local == null || !IsGameplayActive) return;
            interaction = local.GetComponent<PlayerInteraction>();
            if (interaction == null) return;
            interaction.InteractRequested += HandleInteract;
            interaction.ReleaseRequested += HandleRelease;
        }

        void Unbind()
        {
            if (interaction != null)
            {
                interaction.InteractRequested -= HandleInteract;
                interaction.ReleaseRequested -= HandleRelease;
            }
            interaction = null;
        }

        /// <summary>내 캐릭터를 목마에서 가까운 자리로 내려 달라고 요청한다.</summary>
        public void RequestLocalRelease() => SendRequest(Request.Release);
        internal void RequestLocalJumpRelease() => SendRequest(Request.JumpRelease);

        void HandleInteract()
        {
            var local = NetworkPlayer.Local;
            if (TryHandleThrowInput(local)) return;
            if (GetSupportingPlayer(local) != null) return;
            if (CommonInteractionSelection.Consume(local, this)) SendRequest(Request.Interact);
        }

        void HandleRelease()
        {
            var local = NetworkPlayer.Local;
            if (!IsReleasedForFall(local) && CommonInteractionSelection.Consume(local, this)) SendRequest(Request.Release);
        }

        void SendRequest(Request request)
        {
            if (request != Request.Sync && !IsGameplayActive) return;
            if (session == null) return;
            if (request == Request.Interact && NetworkPlayer.Local != null) CurtainCall.Telemetry.Pipeline.TelemetryRuntime.Mechanism(NetworkPlayer.Local,this,"PIGGYBACK","ATTEMPT",NetworkPlayer.Local.transform.position);
            if (request is Request.Release or Request.JumpRelease) RememberTrapezeEntry(NetworkPlayer.Local);
            if (session.IsHost)
            {
                ServerHandle(LocalClientId, request);
                return;
            }
            var manager = Messaging;
            if (manager == null) return;
            using var writer = new FastBufferWriter(SceneHeaderBytes + 1, Allocator.Temp);
            writer.WriteValueSafe(ActiveSceneName());
            writer.WriteValueSafe((byte)request);
            manager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        // ── 호스트 판정 ─────────────────────────────────

        void HandleRequestMessage(ulong senderId, FastBufferReader reader)
        {
            if (!IsCurrentSceneMessage(ref reader, 1)) return;
            reader.ReadValueSafe(out byte request);
            if ((Request)request == Request.LaneLanding)
            {
                if (!reader.TryBeginRead(sizeof(ulong) + 3 * sizeof(float))) return;
                reader.ReadValueSafe(out ulong target);
                reader.ReadValueSafe(out Vector3 landing);
                Reply(senderId, ServerTryLaneLink(senderId, target, landing));
                return;
            }
            if (TryHandlePayloadRequest(senderId, (Request)request, ref reader)) return;
            ServerHandle(senderId, (Request)request);
        }

        void ServerHandle(ulong senderId, Request request)
        {
            if (!IsGameplayActive && request != Request.Sync)
            {
                Reply(senderId, "거부: 목마 기능이 비활성 상태");
                return;
            }
            switch (request)
            {
                case Request.Interact:
                    Reply(senderId, ServerTryLink(senderId));
                    break;
                case Request.Release:
                    Reply(senderId, ServerTryUnlink(senderId));
                    break;
                case Request.JumpRelease:
                    if (IsCarriedByChargingPlayer(senderId))
                        Reply(senderId, "거부: 던지기 준비 중입니다. F를 길게 눌러 취소하고 내려오세요.");
                    else if (FindPlayer(senderId) is { State: PlayerState.Normal } rider && !UsingDevice(rider))
                        Reply(senderId, UnlinkTop(senderId, null, jumping: true));
                    break;
                case Request.Sync:
                    SendLinks(senderId);
                    break;
            }
        }

        string ServerTryLink(ulong climberId)
        {
            if (!IsGameplayActive) return "거부: 목마 기능이 비활성 상태";
            var climber = FindPlayer(climberId);
            if (climber == null) return "거부: 내 캐릭터를 찾지 못함";
            if (climber.State != PlayerState.Normal) return "거부: 내 상태가 정상이 아님";
            if (TightropeSwingPole.Current != null && TightropeSwingPole.Current.IsCrossing(climber)) return "거부: 회전봉 사용 중";
            if (TightropeRelayGate.Current != null && TightropeRelayGate.Current.IsHeld(climber)) return "거부: 해제봉 사용 중";
            if (TightropeTrapeze.Current != null && TightropeTrapeze.Current.IsCrossing(climber)) return "거부: 공중 봉 사용 중";
            if (climber.IsAirborne) return "거부: 공중에서는 올라갈 수 없음";
            if (IsInStack(climberId)) return "거부: 이미 목마에 속해 있음(단독만 올라감)";

            var target = FindMountTarget(climber);
            if (target == null) return $"거부: {LinkReach(climber):0.##}m 안에 올라갈 동료가 없음";
            ulong top = TopOf(target.OwnerClientId);
            belowOf[climberId] = top;
            aboveOf[top] = climberId;
            reboundDismounts.Remove(climberId);
            ServerBroadcast();
            return $"연결: {top}번 위로 올라감";
        }

        /// <summary>F 입력·호스트 승인·상호작용 표시가 공유하는 구형 범위의 최근접 목마 대상.</summary>
        public NetworkPlayer FindMountTarget(NetworkPlayer climber)
        {
            // A request sent before the ending lock may arrive after the host unlinked the stack.
            if (!IsGameplayActive || CurtainCall.WaitingRoom.WaitingRoomCannonRehearsal.IsEnding
                || climber == null || !climber.IsSpawned || climber.State != PlayerState.Normal
                || climber.IsAirborne || IsInStack(climber) || HumanCannonCarry.HasOccupiedHands(climber)
                || !CanStand(climber) || LeavesStackNow(climber)) return null;
            float reach = LinkReach(climber), best = float.PositiveInfinity;
            bool sharedCourse = UsesOfficialPlatformRecovery;
            Vector3 origin = sharedCourse ? PlayerInteraction.LatestCenter(climber) : PlayerInteraction.Center(climber);
            NetworkPlayer target = null;
            foreach (var other in NetworkPlayer.All)
            {
                if (other == null || other == climber || !other.IsSpawned || other.State != PlayerState.Normal || UsingDevice(other)
                    || CurtainCall.WaitingRoom.ExpertService.IsTreating(other.OwnerClientId)) continue;
                if (!CanStand(other) || LeavesStackNow(other)) continue;
                // 목마는 맨 아래 사람 기준 거리로만 본다(같은 목마를 한 번만)
                if (belowOf.ContainsKey(other.OwnerClientId)) continue;
                if (BlocksNewPassenger(other)) continue;
                if (climber.TryGetComponent(out PlayerMover climberMover) && climberMover.FreeMovement
                    && other.TryGetComponent(out PlayerMover carrierMover) && carrierMover.FreeMovement)
                {
                    var head = PiggybackFollow.HeadAboveStack(this, other);
                    if (sharedCourse) head += other.LatestOwnerPosition - other.transform.position;
                    if (!PiggybackFollow.HasRoomForPassenger(climberMover, head)) continue;
                }
                Vector3 center = sharedCourse ? PlayerInteraction.LatestCenter(other) : PlayerInteraction.Center(other);
                float distance = (center - origin).sqrMagnitude;
                if (!PlayerInteraction.InRangeFrom(climber, origin, center, reach, null) || distance > best
                    || distance == best && target != null && other.OwnerClientId >= target.OwnerClientId) continue;
                best = distance;
                target = other;
            }
            return target;
        }

        // A grounded owner can still be waiting for the previous fall to finish.
        // Do not attach a new link that ServerResolveFalls would immediately detach.
        bool BlocksNewPassenger(NetworkPlayer target)
        {
            if (target == null || !GameSettings.Base.CarryDevices.BlockPiggybackOnSawCarrier) return false;
            for (var member = FindPlayer(BottomOf(target.OwnerClientId)); member != null; member = GetAbove(member))
                if (HumanCannonCarry.Held(member.OwnerClientId) is EscapeExitSaw) return true;
            return false;
        }

        static bool CanStand(NetworkPlayer player) => player != null && !player.IsAirborne && !player.IsDroppingFromSupport
            && (!player.TryGetComponent(out PlayerBalance balance) || !balance.HasFallen)
            // 대기실은 앉은 채로도 탑승·해제할 수 있다(2026-11-16). 탑승 뒤 일어설 공간이 없으면 PiggybackFollow가 바로 내린다.
            && (!player.TryGetComponent(out PlayerMover posture) || !posture.IsCrouched || CrouchedPiggybackAllowed)
            && (TightropeCourse.Current != null && player.TryGetComponent(out PlayerMover mover)
                && TightropeCourse.Current.TryGetSupportingRopeAt(mover,
                    UsesOfficialPlatformRecovery ? player.LatestOwnerPosition : player.transform.position, out _)
                || GroundSupport(player) != null);

        // 대기실 바닥 목마만 해당한다. 리허설·연습실 외줄 코스가 진행 중이면 공연과 같은 줄 위 규칙(연쇄 추락)을 유지한다.
        static bool InWaitingRoom => WaitingRoomScenes.IsWaitingRoom(SceneManager.GetActiveScene())
            && (TightropeCourse.Current == null || !TightropeCourse.Current.IsGameplayActive);
        static bool CrouchedPiggybackAllowed => InteractionFocusSettings.Current.Piggyback.allowCrouchedInWaitingRoom && InWaitingRoom;

        internal static bool UsesOfficialPlatformRecovery
        {
            get
            {
                var route = GameSettings.Base.SpaceTransition;
                var scene = SceneManager.GetActiveScene().name;
                return scene == route.HumanCannonScene || scene == route.TightropeScene || scene == route.EscapeRouteScene;
            }
        }

        internal static Collider GroundSupport(NetworkPlayer player)
        {
            if (player == null || player.State != PlayerState.Normal || player.IsAirborne
                || !player.TryGetComponent(out PlayerMover mover) || mover.Body == null
                || player.IsLocal && mover.IsAirborne) return null;
            if (UsesOfficialPlatformRecovery)
            {
                var scene = SceneManager.GetActiveScene();
                Predicate<Collider> accepts = surface => IsDismountGround(surface, mover.Body, scene);
                return WalkableSupport.TryGetSupport(mover, player.LatestOwnerPosition, scene, out var support, accepts)
                    && accepts(support.collider) ? support.collider : null;
            }
            var origin = player.transform.position + Vector3.up * .15f;
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, .45f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y < Mathf.Cos(mover.Body.slopeLimit * Mathf.Deg2Rad)
                    || hit.collider.GetComponentInParent<NetworkPlayer>() != null
                    || CurtainCall.Damage.DismemberedLimb.Contains(hit.collider)
                    || TightropeCourse.IsRopeSurface(hit.collider)) continue;
                return hit.collider;
            }
            return null;
        }

        public bool HandlePlatformInput(PlayerControlContext context, in PlayerInputFrame input)
        {
            var local = NetworkPlayer.Local;
            if (!IsGameplayActive || InputGate.IsBlocked || local == null || context.Player != local.gameObject
                || local.State != PlayerState.Normal || UsingDevice(local) || IsReleasedForFall(local)) return false;
            if (input.InteractTapped && TryHandleThrowInput(local)) return true;
            if (input.InteractLongPressed && GetSupportingPlayer(local) != null
                && CommonInteractionSelection.Consume(local, this))
            { RequestLocalRelease(); return true; }
            if (input.InteractTapped && FindMountTarget(local) != null && CommonInteractionSelection.Allows(local, this))
            { HandleInteract(); return true; }
            return false;
        }

        internal static bool UsingDevice(NetworkPlayer player) => player != null && (
            HumanCannonSystem.Current != null
                && (HumanCannonSystem.Current.IsSeated(player.OwnerClientId) || HumanCannonSystem.Current.IsFlying(player.OwnerClientId))
            || HumanCannonPoleSystem.Current != null && HumanCannonPoleSystem.Current.HeldBy(player.OwnerClientId) >= 0
            || player.TryGetComponent(out HumanCannonPilot pilot) && pilot.IsDriving
            ||
            TightropeSwingPole.Current != null && TightropeSwingPole.Current.IsCrossing(player)
            || TightropeRelayGate.Current != null && TightropeRelayGate.Current.IsHeld(player)
            || TightropeTrapeze.Current != null && TightropeTrapeze.Current.IsCrossing(player));

        static float LinkReach(NetworkPlayer climber) => GameSettings.Tightrope.Piggyback.LinkDistance
            * (climber != null && climber.TryGetComponent(out PlayerInteraction interaction) ? interaction.ReachMultiplier : 1f);

        // 목마에서 분리 점프한 직후에도 같은 협동 진입을 허용한다. 단독 점프에는 기록이 없다.
        void RememberTrapezeEntry(NetworkPlayer rider)
        {
            if (rider == null || GetAbove(rider) != null || GetBelow(rider) is not { } helper) return;
            trapezeEntries[rider.OwnerClientId] = (helper.OwnerClientId, Time.timeAsDouble + PiggybackFollow.LaunchTimeout);
        }

        internal bool CanEnterTrapeze(NetworkPlayer rider)
        {
            if (!IsGameplayActive || rider == null || !rider.IsSpawned || rider.State != PlayerState.Normal
                || GetAbove(rider) != null) return false;
            var helper = GetBelow(rider);
            if (helper == null)
            {
                if (!trapezeEntries.TryGetValue(rider.OwnerClientId, out var entry) || Time.timeAsDouble > entry.Until
                    || !(rider.IsLocal && rider.TryGetComponent(out PlayerMover mover) ? mover.IsAirborne : rider.IsAirborne)) return false;
                helper = FindPlayer(entry.Helper);
            }
            return helper != null && helper.IsSpawned && helper.State == PlayerState.Normal
                && (!helper.TryGetComponent(out PlayerBalance balance) || !balance.HasFallen);
        }

        internal void ConsumeTrapezeEntry(NetworkPlayer rider) => trapezeEntries.Remove(rider.OwnerClientId);

        // 봉 점유를 먼저 공유해 원격 Follow가 연결 해제를 일반 하차로 처리하지 않게 한다.
        internal bool TryReleaseTopForTrapeze(NetworkPlayer rider, Action transferred)
        {
            if (session == null || !session.IsHost || GetBelow(rider) == null || !CanEnterTrapeze(rider)) return false;
            UnlinkTop(rider.OwnerClientId, transferred);
            return true;
        }

        string ServerTryUnlink(ulong riderId)
        {
            // 명시적인 F 홀드 하차를 우선한다. 안전하게 내릴 자리가 없다면 연결은 기존 판정을 따른다.
            if (!aboveOf.ContainsKey(riderId) && FindPlayer(riderId) is { State: PlayerState.Normal }
                && CancelChargesBelow(riderId)) ServerBroadcast();
            return UnlinkTop(riderId, null);
        }

        // 로컬 접근 표시에도 쓰는 조회다. 실제 연결 해제 권한은 아래 실행 함수에서만 검사한다.
        internal bool CanReleaseForDevice(NetworkPlayer rider) => rider != null && rider.IsSpawned
            && rider.State == PlayerState.Normal && IsInStack(rider);

        // 공통 기물로 이동을 넘길 때 내 아래 연결과 내 위 사슬을 해제한다.
        internal bool TryReleaseForDevice(NetworkPlayer rider, Action transferred)
        {
            if (session == null || !session.IsHost || !CanReleaseForDevice(rider)) return false;
            var placements = DetachedPositions(GetAbove(rider));
            ulong actor = rider.OwnerClientId;
            if (belowOf.Remove(actor, out ulong below)) aboveOf.Remove(below);
            for (ulong current = actor; aboveOf.Remove(current, out ulong upper); current = upper) belowOf.Remove(upper);
            transferred?.Invoke(); // 기물 점유를 먼저 공유한 뒤 원격 목마 Follow를 해제한다.
            ServerBroadcast(placements: placements);
            return true;
        }

        public void ServerReleaseForInspection(ulong actor)
        {
            if (session == null || !session.IsHost) return;
            if (belowOf.Remove(actor, out ulong below)) aboveOf.Remove(below);
            for (ulong current = actor; aboveOf.Remove(current, out ulong upper); current = upper) belowOf.Remove(upper);
            ServerBroadcast();
        }

        /// <summary>승강기 등 위치 이동 전에 연결을 끊고 분리 순간 위치도 함께 공유한다.</summary>
        public void ServerReleaseForRelocation(ulong actor)
        {
            if (session == null || !session.IsHost) return;
            var player = FindPlayer(actor);
            if (player == null || !IsInStack(player)) return;
            // 아래 사람이 먼저 순간이동해도 승객을 이동한 사람 앞으로 내려놓지 않는다.
            var placements = DetachedPositions(player);
            if (belowOf.Remove(actor, out ulong below)) aboveOf.Remove(below);
            for (ulong current = actor; aboveOf.Remove(current, out ulong upper); current = upper) belowOf.Remove(upper);
            ServerBroadcast(placements: placements);
        }

        Dictionary<ulong, Vector3> DetachedPositions(NetworkPlayer first)
        {
            if (first == null) return null;
            var placements = new Dictionary<ulong, Vector3>();
            for (var rider = first; rider != null; rider = GetAbove(rider))
                placements[rider.OwnerClientId] = rider.transform.position;
            return placements;
        }

        string UnlinkTop(ulong riderId, Action transferred, bool jumping = false)
        {
            if (!belowOf.TryGetValue(riderId, out ulong below)) return "거부: 내 아래에 아무도 없음";
            if (aboveOf.ContainsKey(riderId)) return "거부: 내 위에 사람이 있어 내려올 수 없음";
            var rider = FindPlayer(riderId);
            if (rider == null || !rider.IsSpawned || rider.State != PlayerState.Normal) return "거부: 내 캐릭터를 찾지 못함";
            if (transferred == null && !jumping)
            {
                var carrier = FindPlayer(BottomOf(riderId));
                var course = TightropeCourse.Current;
                // 트램펄린 비행은 대포 조종기가 움직인다. 위 단원의 일반 이동 공중 상태만으로는 알 수 없다.
                bool trampolineFlight = carrier != null
                    && (HumanCannonSystem.Current?.IsTrampolineFlight(carrier.OwnerClientId) ?? false);
                if (trampolineFlight) reboundDismounts[riderId] = carrier.OwnerClientId;
                var platform = trampolineFlight ? null : GroundSupport(carrier);
                if (platform != null && ServerDismountOnPlatform(carrier, platform, rider)) return "해제: 발판에 내려옴";
                // 대기실 바닥은 여러 조각·가구로 나뉘어 발판 하나 안에서 자리를 못 찾는 일이 많다(2026-11-16 사용자: F 홀드 하차가 잘 안 됨).
                // 주변 아무 바닥에 내려 주고, 그래도 자리가 없으면 점프 하차처럼 그 자리에서 연결만 끊는다.
                bool waitingRoomFloor = platform != null && WaitingRoomScenes.IsWaitingRoom(SceneManager.GetActiveScene())
                    && (course == null || !course.PiggybackUsesRopeBalance(carrier, true));
                if (!trampolineFlight && (InWaitingRoom || waitingRoomFloor))
                {
                    if (ServerDismountNearby(carrier, rider)) return "해제: 근처 바닥에 내려옴";
                }
                else if (platform != null) return "거부: 발판에 내려설 자리가 없음";
                else if (!trampolineFlight && !rider.IsAirborne && (course == null || !course.PiggybackUsesRopeBalance(carrier, true)))
                    return "거부: 안전한 발판에 착지한 뒤 내려올 수 있음";
            }
            RememberTrapezeEntry(rider);
            belowOf.Remove(riderId);
            aboveOf.Remove(below);
            transferred?.Invoke();
            ServerBroadcast();
            return "해제: 내려옴";
        }

        internal bool HasDismountSupport(NetworkPlayer player)
        {
            return player != null && IsInStack(player)
                && GroundSupport(FindPlayer(BottomOf(player.OwnerClientId))) != null;
        }

        internal bool IsReboundDismount(NetworkPlayer player) => player != null && reboundDismounts.ContainsKey(player.OwnerClientId);

        bool PruneReboundDismounts()
        {
            List<ulong> finished = null;
            foreach (var dismount in reboundDismounts)
            {
                var rider = FindPlayer(dismount.Key);
                if (rider == null || rider.State != PlayerState.Normal || GroundSupport(rider) != null
                    || FindPlayer(dismount.Value) == null)
                    (finished ??= new List<ulong>()).Add(dismount.Key);
            }
            if (finished == null) return false;
            foreach (ulong rider in finished) reboundDismounts.Remove(rider);
            return true;
        }

        void ServerResolvePlatformDismounts()
        {
            if (belowOf.Count == 0) return;
            var course = TightropeCourse.Current;
            if (course == null) return;
            foreach (var carrier in NetworkPlayer.All)
            {
                if (carrier == null || carrier.State != PlayerState.Normal || carrier.IsAirborne
                    || GetBelow(carrier) != null || GetAbove(carrier) == null
                    || !carrier.TryGetComponent(out PlayerMover mover) || (carrier.IsLocal && mover.IsAirborne)) continue;
                if (course.TryGetSupportingRopeAt(mover,
                    UsesOfficialPlatformRecovery ? carrier.LatestOwnerPosition : carrier.transform.position, out _))
                {
                    carriersFromRope.Add(carrier.OwnerClientId);
                    continue;
                }
                Collider platform = carriersFromRope.Contains(carrier.OwnerClientId) ? GroundSupport(carrier) : null;
                if (platform != null) ServerDismountOnPlatform(carrier, platform);
            }
        }

        bool ServerDismountOnPlatform(NetworkPlayer carrier, Collider platform, NetworkPlayer onlyRider = null)
        {
            var placements = new Dictionary<ulong, Vector3>();
            for (var rider = onlyRider != null ? onlyRider : GetAbove(carrier); rider != null; rider = onlyRider != null ? null : GetAbove(rider))
            {
                if (rider.State != PlayerState.Normal || !rider.TryGetComponent(out PlayerMover mover)) return false;
                bool official = UsesOfficialPlatformRecovery;
                float radius = official ? mover.BodyRadius : Mathf.Max(mover.BodyRadius, GameSettings.Base.Character.CapsuleRadius);
                float height = official ? mover.BodyHeight : Mathf.Max(mover.BodyHeight, GameSettings.Base.Character.CapsuleHeight);
                bool found = official
                    ? TryFindCoursePlatformSeat(mover, platform, carrier.LatestOwnerPosition, radius, height, placements, out var feet)
                    : TryFindPlatformSeat(platform, carrier.transform.position, radius, height, placements, out feet);
                if (!found) return false; // 전원이 설 수 있을 때만 연결을 바꾼다.
                placements.Add(rider.OwnerClientId, feet);
            }
            if (placements.Count == 0) return false;
            foreach (ulong riderId in placements.Keys)
            {
                belowOf.Remove(riderId, out ulong lower);
                aboveOf.Remove(lower);
            }
            ServerBroadcast(placements: placements);
            return true;
        }

        // 대기실 F 홀드 하차: 아래 사람 주변(8방향, 가까운 고리부터)에서 발 높이가 비슷한 빈 바닥을 찾아 내려 준다.
        bool ServerDismountNearby(NetworkPlayer carrier, NetworkPlayer rider)
        {
            if (carrier == null || rider == null || rider.State != PlayerState.Normal || !rider.TryGetComponent(out PlayerMover mover)) return false;
            var placements = new Dictionary<ulong, Vector3>();
            if (!TryFindNearbyFloor(carrier, mover, placements, out var feet)) return false;
            placements[rider.OwnerClientId] = feet;
            belowOf.Remove(rider.OwnerClientId, out ulong lower);
            aboveOf.Remove(lower);
            ServerBroadcast(placements: placements);
            return true;
        }

        /// <summary>아래 사람 주변(뒤쪽부터 8방향, 가까운 고리부터)에서 발 높이가 비슷하고 이미 예약되지 않은 빈 바닥.</summary>
        static bool TryFindNearbyFloor(NetworkPlayer carrier, PlayerMover mover, Dictionary<ulong, Vector3> reserved, out Vector3 feet)
        {
            feet = default;
            float radius = Mathf.Max(mover.BodyRadius, GameSettings.Base.Character.CapsuleRadius);
            float height = Mathf.Max(mover.BodyHeight, GameSettings.Base.Character.CapsuleHeight);
            float separation = radius * 2f + GameSettings.Base.Character.PlayerGap + .12f;
            Vector3 origin = carrier.transform.position, back = -carrier.transform.forward;
            back.y = 0f;
            if (back.sqrMagnitude < .0001f) back = Vector3.back;
            back.Normalize();
            for (int ring = 0; ring < 3; ring++)
                for (int i = 0; i < 8; i++)
                {
                    // 뒤쪽부터 좌우로 번갈아 본다(앞을 막지 않게).
                    float angle = (i + 1) / 2 * 45f * (i % 2 == 0 ? 1f : -1f);
                    Vector3 candidate = origin + Quaternion.Euler(0f, angle, 0f) * back * (separation + .01f + ring * radius * 1.5f);
                    if (IsSeatReserved(candidate, separation * separation, reserved)
                        || !Physics.Raycast(candidate + Vector3.up * 1.2f, Vector3.down, out var hit, 2.4f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        || hit.normal.y < .7f || Mathf.Abs(hit.point.y - origin.y) > .5f
                        || hit.collider.GetComponentInParent<NetworkPlayer>() != null) continue;
                    Vector3 position = hit.point + Vector3.up * .035f;
                    if (Physics.CheckCapsule(position + Vector3.up * radius, position + Vector3.up * Mathf.Max(radius, height - radius), radius,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        || Physics.Linecast(origin + Vector3.up * .6f, position + Vector3.up * .6f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    feet = position;
                    return true;
                }
            return false;
        }

        internal static bool IsDismountGround(Collider surface, CharacterController body, Scene scene)
            => WalkableSupport.IsSupportCollider(surface, body) && !surface.isTrigger
                && surface.gameObject.scene == scene && !TightropeCourse.IsRopeSurface(surface)
                && !surface.GetComponentInParent<EscapePursuerDebris>();

        // The pad can be assembled from several concrete colliders. Validate the
        // complete footprint on the walkable plane, including seams and rotated edges.
        static bool TryFindCoursePlatformSeat(PlayerMover mover, Collider platform, Vector3 carrierFeet,
            float radius, float height, Dictionary<ulong, Vector3> placements, out Vector3 feet)
        {
            feet = default;
            Scene scene = platform.gameObject.scene;
            float separation = radius * 2f + GameSettings.Base.Character.PlayerGap + .12f;
            float separationSquared = separation * separation;
            var body = mover.Body;
            for (float distance = separation + .01f; distance <= 5f; distance += Mathf.Max(.2f, radius))
                for (int i = 0; i < 16; i++)
                {
                    var direction = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    var candidate = carrierFeet + direction * distance;
                    if (IsSeatReserved(candidate, separationSquared, placements)
                        || !TryNearbyFloor(candidate, carrierFeet.y, body, scene, out var center)) continue;
                    float margin = radius + .22f;
                    if (!TryNearbyFloor(candidate + Vector3.right * margin, center.y, body, scene, out _)
                        || !TryNearbyFloor(candidate + Vector3.left * margin, center.y, body, scene, out _)
                        || !TryNearbyFloor(candidate + Vector3.forward * margin, center.y, body, scene, out _)
                        || !TryNearbyFloor(candidate + Vector3.back * margin, center.y, body, scene, out _)) continue;
                    var position = center + Vector3.up * .035f;
                    if (!PlayerInteraction.ClearPathFrom(carrierFeet + Vector3.up * .6f, position + Vector3.up * .6f, null, mover)
                        || !CourseSeatHasClearance(body, position, radius, height)
                        || !HasContinuousDismountFloor(carrierFeet, center, body, scene)) continue;
                    feet = position;
                    return true;
                }
            return false;
        }

        static bool HasContinuousDismountFloor(Vector3 from, Vector3 to, CharacterController body, Scene scene)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / .12f));
            bool missed = false;
            for (int i = 1; i < steps; i++)
            {
                var feet = Vector3.Lerp(from, to, (float)i / steps);
                bool supported = TryNearbyFloor(feet, feet.y, body, scene, out _);
                if (!supported && missed) return false;
                missed = !supported;
            }
            return true;
        }

        static readonly RaycastHit[] dismountFloorHits = new RaycastHit[16];
        static bool TryNearbyFloor(Vector3 position, float referenceHeight, CharacterController body, Scene scene, out Vector3 ground)
        {
            const float step = .18f;
            position.y = referenceHeight;
            ground = default;
            float nearest = float.PositiveInfinity;
            var origin = position + Vector3.up * (step + .01f);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, dismountFloorHits, step * 2f + .01f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = count == dismountFloorHits.Length
                ? Physics.RaycastAll(origin, Vector3.down, step * 2f + .01f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : dismountFloorHits;
            if (hits != dismountFloorHits) count = hits.Length;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance >= nearest || hit.normal.y <= .9f || !IsDismountGround(hit.collider, body, scene)) continue;
                nearest = hit.distance;
                ground = hit.point;
            }
            return float.IsFinite(nearest);
        }

        internal static bool CourseSeatHasClearance(CharacterController body, Vector3 feet, float radius, float height)
        {
            foreach (var obstacle in Physics.OverlapCapsule(feet + Vector3.up * radius,
                feet + Vector3.up * Mathf.Max(radius, height - radius), radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (WalkableSupport.CanCollideWithBody(obstacle, body)
                    && !CurtainCall.Damage.DismemberedLimb.Contains(obstacle)) return false;
            return true;
        }

        static bool TryFindPlatformSeat(Collider platform, Vector3 carrierFeet, float radius, float height,
            Dictionary<ulong, Vector3> placements, out Vector3 feet)
        {
            feet = default;
            var bounds = platform.bounds;
            float edgeMargin = radius + .22f;
            float separation = radius * 2f + GameSettings.Base.Character.PlayerGap + .12f;
            float separationSquared = separation * separation;
            float nearest = float.PositiveInfinity;
            const float maxSearchDistance = 5f;
            // Sample immediately around the carrier before searching farther across the platform.
            for (int i = 0; i < 8; i++)
            {
                var offset = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (separation + .01f);
                if (TryCandidate(carrierFeet + offset, out feet)) return true;
            }
            for (float x = Mathf.Max(bounds.min.x + edgeMargin, carrierFeet.x - maxSearchDistance); x <= Mathf.Min(bounds.max.x - edgeMargin, carrierFeet.x + maxSearchDistance); x += separation)
            for (float z = Mathf.Max(bounds.min.z + edgeMargin, carrierFeet.z - maxSearchDistance); z <= Mathf.Min(bounds.max.z - edgeMargin, carrierFeet.z + maxSearchDistance); z += separation)
            {
                var candidate = new Vector3(x, carrierFeet.y, z);
                float distance = HorizontalDistanceSquared(candidate, carrierFeet);
                if (distance >= nearest || distance > maxSearchDistance * maxSearchDistance
                    || !TryCandidate(candidate, out var position)) continue;
                nearest = distance;
                feet = position;
            }
            return float.IsFinite(nearest);

            bool TryCandidate(Vector3 candidate, out Vector3 position)
            {
                position = default;
                if (candidate.x < bounds.min.x + edgeMargin || candidate.x > bounds.max.x - edgeMargin
                    || candidate.z < bounds.min.z + edgeMargin || candidate.z > bounds.max.z - edgeMargin
                    || HorizontalDistanceSquared(candidate, carrierFeet) < separationSquared
                    || IsSeatReserved(candidate, separationSquared, placements)
                    || !TrySeatFloor(platform, candidate, out var hit)
                    || (platform is not BoxCollider && !HasSeatEdgeClearance(platform, candidate, edgeMargin))) return false;
                candidate = hit.point + Vector3.up * .035f;
                if (Physics.CheckCapsule(candidate + Vector3.up * radius,
                    candidate + Vector3.up * Mathf.Max(radius, height - radius), radius,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    || Physics.Linecast(carrierFeet + Vector3.up * .6f, candidate + Vector3.up * .6f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
                position = candidate;
                return true;
            }
        }

        static bool TrySeatFloor(Collider platform, Vector3 point, out RaycastHit hit)
            => platform.Raycast(new Ray(point + Vector3.up * .35f, Vector3.down), out hit, .7f) && hit.normal.y > .9f;

        static bool HasSeatEdgeClearance(Collider platform, Vector3 point, float margin)
            => TrySeatFloor(platform, point + Vector3.right * margin, out _)
                && TrySeatFloor(platform, point - Vector3.right * margin, out _)
                && TrySeatFloor(platform, point + Vector3.forward * margin, out _)
                && TrySeatFloor(platform, point - Vector3.forward * margin, out _);

        static bool IsSeatReserved(Vector3 candidate, float separationSquared, Dictionary<ulong, Vector3> placements)
        {
            foreach (var position in placements.Values)
                if (HorizontalDistanceSquared(candidate, position) < separationSquared) return true;
            return false;
        }

        static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x;
            float z = a.z - b.z;
            return x * x + z * z;
        }

        /// <summary>호스트: 나간 사람이 낀 연결을 끊는다(위에 있던 사람들은 각각 아래와 떨어진다).</summary>
        void ServerPruneMissing()
        {
            List<ulong> missing = null;
            foreach (var pair in belowOf)
            {
                if (FindPlayer(pair.Key) == null || FindPlayer(pair.Value) == null)
                    (missing ??= new List<ulong>()).Add(pair.Key);
            }
            if (missing == null) return;
            foreach (ulong upper in missing)
            {
                if (!belowOf.TryGetValue(upper, out ulong lower)) continue;
                belowOf.Remove(upper);
                aboveOf.Remove(lower);
            }
            ServerBroadcast();
        }

        /// <summary>
        /// 호스트: 목마에 속한 사람이 추락하면 그 위 전원을 추락시키고, 그 사람부터 위쪽 연결을 모두 끊고, 바로 아래 사람에게 반동을 준다.
        /// 맨 위가 떨어지면 그 사람만 빠지고, 중간층이면 그 위까지 떨어진다. 아래층은 목마를 유지한다.
        /// </summary>
        void ServerResolveFalls()
        {
            if (belowOf.Count == 0) return;
            List<ulong> dropped = null, shocked = null;
            var fallingRiders = new List<NetworkPlayer>();
            bool changed = false;
            var members = new List<ulong>(belowOf.Keys);
            members.AddRange(aboveOf.Keys);
            foreach (ulong id in members)
            {
                if (!IsInStack(id)) continue; // 이번에 이미 끊긴 사람
                var player = FindPlayer(id);
                var hangs = TightropeHangSystem.Current;
                // M2: 줄에 매달린 사람도 목마에서 떨어진 것이다.
                bool hanging = hangs != null && player != null && player.State == PlayerState.Normal && hangs.IsHanging(player);
                if (player == null || (player.State != PlayerState.Fallen && player.State != PlayerState.Retired
                    && !hanging && !player.IsDroppingFromSupport)) continue;
                changed = true;

                for (ulong current = id; aboveOf.TryGetValue(current, out ulong up); current = up)
                {
                    var upper = FindPlayer(up);
                    // M2 목마 낙하: 아래부터 먼저 떨어진 순서로 근처 줄을 한 줄에 한 명씩 잡고, 잡을 줄이 없으면 낙사한다.
                    if (upper != null && upper.State == PlayerState.Normal) fallingRiders.Add(upper);
                    (dropped ??= new List<ulong>()).Add(up);
                }

                if (belowOf.Remove(id, out ulong below))
                {
                    aboveOf.Remove(below);
                    var lower = FindPlayer(below);
                    if (lower != null && lower.State == PlayerState.Normal) (shocked ??= new List<ulong>()).Add(below);
                }
                for (ulong current = id; aboveOf.Remove(current, out ulong up); current = up)
                    belowOf.Remove(up);
            }

            if (!changed) return;
            // Detach first. Fall/grip callbacks must never observe the old head-follow relationship.
            foreach (var upper in fallingRiders)
            {
                var hangs = TightropeHangSystem.Current;
                if (hangs != null && TightropeCourse.Current != null)
                    hangs.ServerTryHang(upper, TightropeCourse.Current.GetDistance(upper.transform.position));
                else if (!EscapeDevelopmentSession.FallConsequencesSuppressed(upper)) upper.ServerReleaseIntoFall();
            }
            ServerBroadcast(dropped, shocked);
        }

        /// <summary>
        /// 호스트(대기실 전용, 2026-11-16 상호작용 고도화): 침대에 눕기·사망·포획으로 목마를 할 수 없게 된 단원은
        /// 그 단원과 위 단원 전원을 목마에서 안전하게 내린다(추락 아님). 아래 단원은 목마를 유지한다.
        /// 최상단이면 자신만, 중간이면 자신과 위, 최하단이면 전원이 풀린다. 공연·탈출로는 기존 추락 처리를 따른다.
        /// </summary>
        void ServerReleaseWaitingRoomStates()
        {
            // 2026-11-26: 연습실 자유 연습 외줄이 켜져 있으면 InWaitingRoom이 거짓이라 침대에 누워도 목마가 풀리지 않았다.
            // 침대·포획은 외줄 위에서 일어나지 않으므로 대기실 씬이면 항상 푼다. 사망은 외줄 연습 중이면 기존 연쇄 추락을 따른다.
            if (belowOf.Count == 0 || !InteractionFocusSettings.Current.Piggyback.releaseOnWaitingRoomStateChange
                || !WaitingRoomScenes.IsWaitingRoom(SceneManager.GetActiveScene())) return;
            List<NetworkPlayer> leaving = null;
            foreach (var player in NetworkPlayer.All)
                if (player != null && IsInStack(player.OwnerClientId) && LeavesStackNow(player)) (leaving ??= new List<NetworkPlayer>()).Add(player);
            if (leaving == null) return;
            // 아래층부터 풀면 위층은 이미 함께 풀려 한 번만 처리된다.
            leaving.Sort((a, b) => GetFloor(a).CompareTo(GetFloor(b)));
            foreach (var player in leaving)
            {
                if (!IsInStack(player.OwnerClientId)) continue;
                if (player.State == PlayerState.Normal && player.RestingBed >= 0) ServerReleaseForBed(player);
                else ServerReleaseForRelocation(player.OwnerClientId);
            }
        }

        /// <summary>목마를 유지할 수 없는 상태: 침대에 누움·포획(어느 씬이든), 대기실 바닥에서의 사망.</summary>
        internal static bool LeavesStackNow(NetworkPlayer player) => player.RestingBed >= 0
            || CurtainCall.WaitingRoom.Pursuit.PursuitDirector.IsCaptured(player)
            || InWaitingRoom && player.State != PlayerState.Normal;

        /// <summary>
        /// 침대에 누운 단원(맨 위·중간·맨 아래)과 그 위 단원을 목마에서 내리고, 내려오는 사람은 맨 아래 단원 주변 바닥에 세운다.
        /// 누운 자세는 겉모습만 침대로 옮기므로 몸이 남은 자리(머리 위)에서 그대로 떨어지거나 공중에 떠 보이지 않게 한다(2026-11-26).
        /// 자리가 없으면 분리 순간 위치를 그대로 쓴다(기존 재배치 해제와 같음).
        /// </summary>
        void ServerReleaseForBed(NetworkPlayer resting)
        {
            ulong actor = resting.OwnerClientId;
            var carrier = FindPlayer(BottomOf(actor));
            var first = carrier == resting ? GetAbove(resting) : resting;
            var placements = new Dictionary<ulong, Vector3>();
            for (var rider = first; rider != null; rider = GetAbove(rider))
                placements[rider.OwnerClientId] = carrier != null && rider.TryGetComponent(out PlayerMover mover)
                    && TryFindNearbyFloor(carrier, mover, placements, out var feet) ? feet : rider.transform.position;
            if (belowOf.Remove(actor, out ulong below)) aboveOf.Remove(below);
            for (ulong current = actor; aboveOf.Remove(current, out ulong upper); current = upper) belowOf.Remove(upper);
            ServerBroadcast(placements: placements);
        }

        /// <summary>성공 집결 전에 각 화면의 목마·손잡기 연결을 해제한다.</summary>
        public void ReleaseForSuccess()
        {
            ClearHandhold();
            ResetThrowCharges();
            trapezeEntries.Clear();
            carriersFromRope.Clear();
            reboundDismounts.Clear();
            belowOf.Clear();
            aboveOf.Clear();
            lastDropped.Clear();
            if (session != null && session.IsHost) ServerBroadcast();
            else NotifyChanged();
        }

        void LeaveGameplay()
        {
            Unbind();
            ResetThrowCharges();
            bool hadState = gameplayActive || belowOf.Count > 0 || aboveOf.Count > 0;
            gameplayActive = false;
            ClearHandhold();
            if (!hadState) return;
            // 성공뿐 아니라 시간 종료·다음 시간대로 이동할 때도 연결을 해제한다.
            // 외줄을 사용하지 않은 프레임에는 공용 균형 값을 계속 덮어쓰지 않는다.
            ReleaseForSuccess();
            ResetStackBalance();
        }

        void HandleRestarted(NetworkPlayer player)
        {
            ClearHandhold();
            trapezeEntries.Clear();
            reboundDismounts.Clear();
            ResetThrowCharges();
            // 모두 재시작이면 목마도 모두 푼다(호스트가 정해 보낸다)
            if (session == null || !session.IsHost || belowOf.Count == 0) return;
            belowOf.Clear();
            aboveOf.Clear();
            ServerBroadcast();
        }

        /// <summary>호스트: 연결 상태를 모두에게 보내고 이 화면에도 적용한다. 연쇄 추락·반동 대상이 있으면 함께 보낸다.</summary>
        void ServerBroadcast(List<ulong> dropped = null, List<ulong> shocked = null,
            Dictionary<ulong, Vector3> placements = null)
        {
            PruneThrowCharges();
            RefreshLocalChargeFromHost();
            carriersFromRope.RemoveWhere(id => !aboveOf.ContainsKey(id) || belowOf.ContainsKey(id));
            float shock = GameSettings.Tightrope.Piggyback.FallShock;
            var manager = Messaging;
            if (manager != null)
            {
                using var writer = WriteLinks(dropped, shocked, shock, placements);
                manager.SendNamedMessageToAll(LinksMessage, writer, NetworkDelivery.ReliableSequenced);
            }
            ApplyEvents(dropped, shocked, shock, placements);
        }

        void SendLinks(ulong clientId)
        {
            if (!IsGameplayActive) LeaveGameplay();
            var manager = Messaging;
            if (manager == null) return;
            using var writer = WriteLinks();
            manager.SendNamedMessage(LinksMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
        }

        void Reply(ulong clientId, string result, uint rejectedCharge = 0)
        {
            var manager = Messaging;
            if (manager != null && clientId != LocalClientId)
            {
                using var writer = new FastBufferWriter(256, Allocator.Temp, 4096);
                writer.WriteValueSafe(result);
                if (rejectedCharge != 0) writer.WriteValueSafe(rejectedCharge);
                manager.SendNamedMessage(ResultMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
                Debug.Log($"[Piggyback] {clientId}번 요청: {result}");
                return;
            }
            ShowResult(result);
        }

        FastBufferWriter WriteLinks(List<ulong> dropped = null, List<ulong> shocked = null, float shock = 0f,
            Dictionary<ulong, Vector3> placements = null)
        {
            int dropCount = dropped?.Count ?? 0;
            int shockCount = shocked?.Count ?? 0;
            int placementBytes = (placements?.Count ?? 0) * 20;
            var writer = new FastBufferWriter(SceneHeaderBytes + 28 + (belowOf.Count * 2 + dropCount + shockCount + reboundDismounts.Count * 2) * 8
                + throwCharges.Count * (2 * sizeof(ulong) + sizeof(uint)) + placementBytes, Allocator.Temp);
            writer.WriteValueSafe(ActiveSceneName());
            writer.WriteValueSafe(belowOf.Count);
            foreach (var pair in belowOf)
            {
                writer.WriteValueSafe(pair.Key);
                writer.WriteValueSafe(pair.Value);
            }
            writer.WriteValueSafe(dropCount);
            for (int i = 0; i < dropCount; i++) writer.WriteValueSafe(dropped[i]);
            writer.WriteValueSafe(shockCount);
            for (int i = 0; i < shockCount; i++) writer.WriteValueSafe(shocked[i]);
            writer.WriteValueSafe(shock);
            writer.WriteValueSafe(placements?.Count ?? 0);
            if (placements != null)
            {
                foreach (var pair in placements)
                {
                    writer.WriteValueSafe(pair.Key);
                    writer.WriteValueSafe(pair.Value);
                }
            }
            writer.WriteValueSafe(throwCharges.Count);
            foreach (var charge in throwCharges)
            {
                writer.WriteValueSafe(charge.Key);
                writer.WriteValueSafe(charge.Value.Rider);
                writer.WriteValueSafe(charge.Value.Attempt);
            }
            writer.WriteValueSafe(reboundDismounts.Count);
            foreach (var dismount in reboundDismounts)
            {
                writer.WriteValueSafe(dismount.Key);
                writer.WriteValueSafe(dismount.Value);
            }
            return writer;
        }

        // ── 클라이언트 수신 ─────────────────────────────

        void HandleLinksMessage(ulong senderId, FastBufferReader reader)
        {
            if (senderId != NetworkManager.ServerClientId) return;
            if (!IsCurrentSceneMessage(ref reader, 16)) return;
            // 이전 공연의 늦은 연결 패킷이 휴식·다른 묘기에 목마를 되살리지 않는다.
            if (!IsGameplayActive) { LeaveGameplay(); return; }
            belowOf.Clear();
            aboveOf.Clear();
            reader.ReadValueSafe(out int count);
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong upper);
                reader.ReadValueSafe(out ulong lower);
                belowOf[upper] = lower;
                aboveOf[lower] = upper;
            }
            var dropped = ReadIds(ref reader);
            var shocked = ReadIds(ref reader);
            reader.ReadValueSafe(out float shock);
            Dictionary<ulong, Vector3> placements = null;
            if (reader.TryBeginRead(4))
            {
                reader.ReadValueSafe(out int placementCount);
                if (placementCount > 0 && placementCount <= (reader.Length - reader.Position) / 20)
                {
                    placements = new Dictionary<ulong, Vector3>(placementCount);
                    for (int i = 0; i < placementCount; i++)
                    {
                        reader.ReadValueSafe(out ulong id);
                        reader.ReadValueSafe(out Vector3 position);
                        placements[id] = position;
                    }
                }
            }
            ReadThrowCharges(ref reader);
            reboundDismounts.Clear();
            if (reader.TryBeginRead(sizeof(int)))
            {
                reader.ReadValueSafe(out int dismountCount);
                if (dismountCount > 0 && dismountCount <= (reader.Length - reader.Position) / (2 * sizeof(ulong)))
                    for (int i = 0; i < dismountCount; i++)
                    {
                        reader.ReadValueSafe(out ulong rider);
                        reader.ReadValueSafe(out ulong carrier);
                        reboundDismounts[rider] = carrier;
                    }
            }
            RefreshLocalChargeFromHost();
            ApplyEvents(dropped, shocked, shock, placements);
        }

        static FixedString128Bytes ActiveSceneName() => new(SceneManager.GetActiveScene().name);

        static bool IsCurrentSceneMessage(ref FastBufferReader reader, int minimumPayloadBytes)
        {
            if (!reader.TryBeginRead(sizeof(int))) return false;
            var activeScene = ActiveSceneName();
            int start = reader.Position;
            reader.ReadValueSafe(out int length);
            if (length != activeScene.Length || reader.Length - reader.Position < length + minimumPayloadBytes) return false;
            reader.Seek(start);
            reader.ReadValueSafe(out FixedString128Bytes scene);
            return scene.Equals(activeScene);
        }

        static List<ulong> ReadIds(ref FastBufferReader reader)
        {
            if (!reader.TryBeginRead(sizeof(int))) return null;
            reader.ReadValueSafe(out int count);
            if (count <= 0 || count > (reader.Length - reader.Position) / sizeof(ulong)) return null;
            var ids = new List<ulong>(count);
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong id);
                ids.Add(id);
            }
            return ids;
        }

        /// <summary>연쇄 추락·반동을 내 캐릭터에 적용하고 연결 변경을 알린다. 추락은 균형 추락으로 처리해 래그돌·조작 잠금이 평소처럼 따라온다.</summary>
        void ApplyEvents(List<ulong> dropped, List<ulong> shocked, float shock, Dictionary<ulong, Vector3> placements)
        {
            lastDropped.Clear();
            if (dropped != null) lastDropped.UnionWith(dropped);

            var local = NetworkPlayer.Local;
            if (local != null && local.TryGetComponent(out PlayerBalance balance))
            {
                ulong id = local.OwnerClientId;
                if (placements != null && placements.TryGetValue(id, out var position))
                {
                    GetComponent<PiggybackFollow>()?.DismountOnPlatform(local, position);
                }
                else if (lastDropped.Contains(id))
                {
                    // M2: 호스트가 줄을 잡게 했으면 매달림이 몸을 붙잡는다. 잡을 줄이 없었으면 호스트가 낙사로 바꾼다.
                    bool hanging = TightropeHangSystem.Current != null && TightropeHangSystem.Current.IsHanging(local);
                    ShowResult(hanging ? "목마 낙하: 줄을 잡고 매달림" : "연쇄 추락: 아래 사람이 떨어짐");
                    if (!hanging && TightropeHangSystem.Current == null) balance.ForceFall();
                }
                else if (shocked != null && shocked.Contains(id))
                {
                    ShowResult($"반동: 위 사람이 떨어짐(±{shock:0.#})");
                    balance.ApplyShock(shock);
                }
            }
            NotifyChanged();
        }

        void HandleResultMessage(ulong senderId, FastBufferReader reader)
        {
            if (senderId != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out string result);
            if (reader.TryBeginRead(sizeof(uint)))
            {
                reader.ReadValueSafe(out uint rejectedCharge);
                RejectLocalThrowCharge(rejectedCharge);
            }
            ShowResult(result);
        }

        void ShowResult(string result)
        {
            if (result == LaneLinkedResult) ShowHandholdLanding();
            ShowPutDownFeedback(result);
            Debug.Log($"[Piggyback] {result}");
            LocalResult?.Invoke(result);
        }

        void NotifyChanged()
        {
            UpdateStackBalance();
            LinksChanged?.Invoke();
        }

        // ── 접속 ────────────────────────────────────────

        void HandleConnectionState(SessionConnectionState state)
        {
            trapezeEntries.Clear();
            reboundDismounts.Clear();
            ResetThrowCharges();
            Unregister();
            switch (state)
            {
                case SessionConnectionState.Host:
                    Register(RequestMessage, HandleRequestMessage);
                    break;
                case SessionConnectionState.Client:
                    Register(LinksMessage, HandleLinksMessage);
                    Register(ResultMessage, HandleResultMessage);
                    Register(ThrowMessage, HandleThrowMessage);
                    SendRequest(Request.Sync);
                    break;
                case SessionConnectionState.Offline:
                    if (belowOf.Count == 0) break;
                    belowOf.Clear();
                    aboveOf.Clear();
                    NotifyChanged();
                    break;
            }
        }

        ulong LocalClientId =>
            session != null && session.NetworkManager != null ? session.NetworkManager.LocalClientId : NetworkManager.ServerClientId;

        CustomMessagingManager Messaging =>
            session != null && session.NetworkManager != null ? session.NetworkManager.CustomMessagingManager : null;

        void Register(string message, CustomMessagingManager.HandleNamedMessageDelegate handler)
        {
            var manager = Messaging;
            if (manager == null) return;
            messaging = manager;
            messaging.RegisterNamedMessageHandler(message, handler);
        }

        void Unregister()
        {
            if (messaging == null) return;
            messaging.UnregisterNamedMessageHandler(RequestMessage);
            messaging.UnregisterNamedMessageHandler(LinksMessage);
            messaging.UnregisterNamedMessageHandler(ResultMessage);
            messaging.UnregisterNamedMessageHandler(ThrowMessage);
            messaging = null;
        }

        // ── 테스트 표시 ─────────────────────────────────

        void OnGUI()
        {
            if (!SuppressLegacyFeedback && handholdAlpha > 0f)
            {
                handholdStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 24 };
                var previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, handholdAlpha);
                GUI.Label(new Rect(0f, Screen.height * 0.65f, Screen.width, 40f), "손 잡아줌", handholdStyle);
                GUI.color = previous;
            }
        }
    }
}

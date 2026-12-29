using System;
using System.Collections.Generic;
using System.Linq;
using CurtainCall.Network.Session;
using CurtainCall.Reward;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CurtainCall.Campaign
{
    /// <summary>
    /// 런 진행(세대·일차·시간대·쉬는 시간 타이머·밤 준비 완료)의 공개 진입점. 다른 기능은 이 클래스의 메서드·이벤트만 쓴다.
    /// 호스트가 <see cref="RunState"/>로 판정하고 모두에게 상태를 보낸다(이름 붙은 메시지, 별도 네트워크 프리팹 없음).
    /// 방이 진행(<see cref="GameSessionState.Playing"/>)이 되면 세대 1·1일차로 시작하고, 엔딩이면 방을 종료로 바꾼다.
    /// 공연 종료·대기실 나옴·무대 입구 집결·탈출 신호는 각 공간(지금은 테스트 씬 디버그 버튼)이 호스트에서 부른다.
    /// 접속하지 않은 상태에서는 <see cref="StartOfflineRun"/>으로 혼자 흐름을 확인할 수 있다.
    /// </summary>
    public sealed class CampaignRun : MonoBehaviour
    {
        const string StateMessage = "CurtainCall.Campaign.State";
        const string RequestMessage = "CurtainCall.Campaign.Request";
        const string ReadyMessage = "CurtainCall.Campaign.Ready";
        const string UnlockMessage = "CurtainCall.Campaign.Unlock";
        const string TutorialDoneMessage = "CurtainCall.Campaign.TutorialDone";
        const float TimerBroadcastInterval = 1f;
        public const float DemoEndingSeconds = 10f;

        static readonly ulong[] OfflinePlayers = { NetworkManager.ServerClientId };

        public static CampaignRun Instance { get; private set; }

        /// <summary>없으면 만들어 돌려준다(씬이 바뀌어도 유지).</summary>
        public static CampaignRun EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject(nameof(CampaignRun));
            DontDestroyOnLoad(go);
            return go.AddComponent<CampaignRun>();
        }

        NetworkSessionManager session;
        CustomMessagingManager messaging;
        RunState host;
        CampaignSnapshot state;
        bool offlineRun;
        bool preparingAfterSuccess;
        bool localReady;
        float nextBroadcastAt;

        /// <summary>지금 런 상태(모두 같게 본다). 런 전이면 <see cref="CampaignPhase.None"/>.</summary>
        public CampaignSnapshot State => state;

        /// <summary>이 화면이 판정하는지(호스트 또는 오프라인 런).</summary>
        public bool HasAuthority => host != null;

        /// <summary>접속 없이 혼자 돌리는 런인지.</summary>
        public bool IsOfflineRun => offlineRun;

        /// <summary>밤 정비에서 내가 준비 완료를 눌렀는지.</summary>
        public bool IsLocalReady => localReady;

        /// <summary>상태가 바뀌었다(타이머 남은 시간 포함, 매 프레임 올 수 있다).</summary>
        public event Action Changed;
        public static event Action<string, ulong> TrickDiscovered;

        /// <summary>시간대가 바뀌었다(세대·일차·시간대·쉬는 시간 종류·공연 순번). 시간대 시작 알림으로 쓴다.</summary>
        public event Action<CampaignSnapshot> StepChanged;

        /// <summary>쉬는 시간 소집 경보(종료 1분 전, 공통 세팅).</summary>
        public event Action RecallAlarm;
        /// <summary>판정 화면의 실제 시간 만료 직전 쉬는 시간. 표시 타이머 0과 구분한다.</summary>
        public event Action<CampaignSnapshot> RestExpired;
        /// <summary>실제로 만료된 제한 시간이 로컬 화면에 반영됐을 때.</summary>
        public event Action RestTimerElapsed;
        /// <summary>내 준비 상태가 바뀌었을 때. 마지막 준비자의 즉시 시간대 전환보다 먼저 알린다.</summary>
        public event Action<bool> LocalReadyChanged;

        /// <summary>런이 끝났다. 성공·기한 초과·전원 리타이어·포기 모두 엔딩 확인을 기다린다.</summary>
        public event Action<RunEndReason> RunEnded;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            gameObject.AddComponent<CurtainCall.UI.SceneIntegration.DemoRunEnding>();
            CurtainCall.EscapeRoute.FailureEndingPresentation.EnsureExists();
        }

        void Start()
        {
            session = NetworkSessionManager.EnsureExists();
            if (session == null) return;
            session.ConnectionStateChanged += HandleConnection;
            session.GameStateChanged += HandleGameState;
            HandleConnection(session.ConnectionState);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Unregister();
            if (session != null)
            {
                session.ConnectionStateChanged -= HandleConnection;
                session.GameStateChanged -= HandleGameState;
            }
            Instance = null;
        }

        /// <summary>연출 중에는 탐색 제한 시간이 멈춘다(2026-11-14 사용자: 모든 연출). 같은 연출을 재생하는 각 화면이 스스로 걸고, 판정은 호스트 화면의 정지를 따른다.</summary>
        static float clockHeldUntil;
        public static bool ClockHeld => Time.unscaledTime < clockHeldUntil;
        public static void HoldClock(float seconds) => clockHeldUntil = Mathf.Max(clockHeldUntil, Time.unscaledTime + seconds);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetClockHold() => clockHeldUntil = 0f;

        void Update()
        {
            if (host != null)
            {
                if (!state.IsRunning) return;
                bool changed = (state.Phase == CampaignPhase.Night || state.Phase == CampaignPhase.Dawn
                    || state.Phase == CampaignPhase.DemoEnding) && RefreshNight(host);
                if (host.IsGuideRestWaiting) changed |= host.RefreshGuideRest(Players());
                changed |= host.Tick(ClockHeld ? 0f : Time.deltaTime, Expired);
                if (changed) Apply(host.Snapshot);
            }
            else if (state.Timer == RestTimerState.Running && state.TimeRemaining > 0f && !ClockHeld)
            {
                // 받는 쪽은 다음 상태가 올 때까지 화면 표시만 줄인다(판정은 호스트).
                state.TimeRemaining = Mathf.Max(0f, state.TimeRemaining - Time.deltaTime);
                Changed?.Invoke();
            }
        }

        /// <summary>호스트: 탐색 구역 규칙에 따라 쉬는 시간 타이머를 멈추거나 다시 흘린다(<see cref="RunState.SetRestTimerPaused"/>).</summary>
        public bool SetRestTimerPaused(bool paused)
        {
            if (host == null || !host.SetRestTimerPaused(paused)) return false;
            Apply(host.Snapshot);
            return true;
        }

        /// <summary>호스트: 대기실 리허설 동안 쉬는 시간 타이머를 멈추고, 끝나면 복귀 보정과 함께 푼다(<see cref="RunState.HoldRestTimerForRehearsal"/>).</summary>
        public bool HoldRestTimerForRehearsal(bool held, float minimumOnRelease, float bonusOnRelease)
        {
            if (host == null || !host.HoldRestTimerForRehearsal(held, minimumOnRelease, bonusOnRelease)) return false;
            Apply(host.Snapshot);
            return true;
        }

        // ── 런 시작·종료 ──────────────────────────────────────

        /// <summary>접속하지 않은 상태에서 혼자 런을 시작한다(테스트용). 접속 중이면 false.</summary>
        public bool StartOfflineRun()
        {
            if (session != null && session.ConnectionState != SessionConnectionState.Offline)
            {
                Debug.LogWarning("[Campaign] 접속 중에는 오프라인 런을 시작할 수 없습니다. 방이 진행되면 자동으로 시작합니다.");
                return false;
            }
            offlineRun = true;
            host = new RunState(Application.version == "0.1.0", true, CurtainCall.Settings.WaitingRoomScenes.PursuitEnabled, true);
            host.StartSession(true);
            Apply(host.Snapshot);
            return true;
        }

        /// <summary>오프라인 런을 끝내고 런 전 상태로 돌린다.</summary>
        public void StopOfflineRun()
        {
            if (!offlineRun) return;
            ClearRun();
        }

        // ── 시간대 전환 신호 (호스트·오프라인 전용) ──────────

        /// <summary>도입 컷씬(세대 교체 연출)이 끝났다.</summary>
        public bool EndIntro() => HostDo(r => r.EndIntro(), nameof(EndIntro));

        public bool DebugFailureEnding(RunEndReason reason)
            => CurtainCall.Dev.DevMode.Enabled && HostDo(r => r.DebugFailureEnding(reason), nameof(DebugFailureEnding));

        /// <summary>최초 리허설이 끝나고 전원이 무대 입구 통로에 모였다 → 1일차 첫 공연(Task-097).</summary>
        public bool EndRehearsal() => HostDo(r => r.EndRehearsal(), nameof(EndRehearsal));

        /// <summary>공연이 끝났다(공연 결과 처리 뒤 부른다).</summary>
        public bool EndPerformance() => HostDo(r => r.EndPerformance(), nameof(EndPerformance));

        /// <summary>
        /// 가이드 쉬는 시간: 이 화면의 플레이어가 대기실 tutorial(연계 안내)을 마쳤다(누구나). 전원이 마치면 호스트가 탐색 타이머를 흘린다.
        /// 타이머가 기다리는 중이 아니면 false.
        /// </summary>
        public bool NotifyTutorialDone()
        {
            if (!state.IsRunning || (state.Phase != CampaignPhase.RestTime && state.Phase != CampaignPhase.Night)
                || state.Timer != RestTimerState.WaitingForExit) return false;
            if (host != null)
            {
                ulong me = offlineRun ? NetworkManager.ServerClientId : session.NetworkManager.LocalClientId;
                return HostDo(r => r.SetTutorialDone(me) | r.RefreshGuideRest(Players()), nameof(NotifyTutorialDone));
            }
            if (messaging == null) return false;
            using var writer = new FastBufferWriter(16, Allocator.Temp);
            writer.WriteValueSafe(state.Generation);
            writer.WriteValueSafe(state.Day);
            writer.WriteValueSafe((byte)state.Phase);
            writer.WriteValueSafe((byte)state.Rest);
            writer.WriteValueSafe(state.PerformanceIndex);
            messaging.SendNamedMessage(TutorialDoneMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            return true;
        }

        /// <summary>전원이 무대 입구 통로에 들어갔다(쉬는 시간 조기 종료).</summary>
        public bool NotifyAllAtStageEntrance() => HostDo(r => r.NotifyAllAtStageEntrance(), nameof(NotifyAllAtStageEntrance));

        /// <summary>전원이 탈출로 입구에 모여 탈출을 개시했다(쉬는 시간 타이머 정지).</summary>
        public bool StartEscape() => HostDo(r => r.StartEscape(), nameof(StartEscape));

        /// <summary>탈출로가 끝났다. 한 명 이상 도착이면 true(엔딩), 전원 리타이어면 false(런 실패).</summary>
        public bool EndEscape(bool anyoneArrived) => HostDo(r => r.EndEscape(anyoneArrived), nameof(EndEscape));

        public bool RestartAfterFailure() => HostDo(r => r.RestartAfterFailure(), nameof(RestartAfterFailure));

        /// <summary><paramref name="day"/>일차(2일차부터) 공연 순서를 정한다(밤 정비의 세트리스트).</summary>
        public bool SetSetlist(int day, string[] tricks) => HostDo(r => r.SetSetlist(day, tricks), nameof(SetSetlist));

        /// <summary><paramref name="day"/>일차 공연 순서와 묘기별 난이도 단계(1~3)를 함께 정한다(M2 난이도 선택).</summary>
        public bool SetSetlist(int day, string[] tricks, int[] tiers) => HostDo(r => r.SetSetlist(day, tricks, tiers), nameof(SetSetlist));

        /// <summary>호스트: 첫날 둘째 공연을 스케줄표에서 고른 묘기로 정한다(CC-215).</summary>
        public bool SetFirstDaySecondTrick(string trickId) => HostDo(r => r.SetFirstDaySecondTrick(trickId), nameof(SetFirstDaySecondTrick));

        /// <summary>호스트: 쉬는 시간에 다음 공연의 난이도 단계만 다시 고른다(깬 단계의 다음 단계까지).</summary>
        public bool AdjustNextTier(int tier) => HostDo(r => r.AdjustNextTier(tier), nameof(AdjustNextTier));

        /// <summary>호스트: 공연 성공 단계를 기록한다. 그 단계의 다음 단계를 고를 수 있게 된다.</summary>
        public bool RecordClear(string trickId, int tier) => HostDo(r => r.RecordClear(trickId, tier), nameof(RecordClear));

        /// <summary>호스트: 그 묘기에 고를 수 있는 가장 높은 단계(깬 단계 + 1, 최대 3). 판정 화면이 아니면 1.</summary>
        public int MaxSelectableTier(string trickId) => host != null ? host.MaxSelectableTier(trickId) : 1;

        /// <summary>호스트: 이번 런에서 그 묘기를 성공한 가장 높은 단계(없으면 0).</summary>
        public int ClearedTier(string trickId) => host != null ? host.ClearedTier(trickId) : 0;

        /// <summary>호스트/오프라인이 대기실의 쉬는 시간·밤 정비에서만 런을 포기할 수 있다.</summary>
        public bool CanAbandonRun => HasAuthority
            && (state.Phase == CampaignPhase.RestTime || state.Phase == CampaignPhase.Night)
            && CurtainCall.SpaceLink.SpaceLinkDirector.Instance != null
            && CurtainCall.SpaceLink.SpaceLinkDirector.Instance.Current == CurtainCall.SpaceLink.SpaceId.WaitingRoom
            && !CurtainCall.SpaceLink.SpaceLinkDirector.Instance.IsTransitioning
            && !CurtainCall.UI.SceneIntegration.SceneCurtainTransition.IsActive
            && !(CurtainCall.UI.SceneIntegration.PerformanceEndingPresentation.Current != null
                && CurtainCall.UI.SceneIntegration.PerformanceEndingPresentation.Current.ResultVisible);

        /// <summary>클라이언트 요청을 전달하지 않고 호스트 자신의 확인만 받는다.</summary>
        public bool AbandonRun(CampaignSnapshot expected)
        {
            if (!CanAbandonRun) return false;
            return HostDo(r => r.AbandonRun(expected), nameof(AbandonRun));
        }

        /// <summary>그 공연이 이번 런에서 열려 있는지(모든 화면).</summary>
        public bool IsTrickUnlocked(string trickId) => state.IsTrickUnlocked(trickId);

        /// <summary>
        /// 배치 기물을 이 화면에서 발견했다 → 호스트가 공연을 연다(런 동안·팀 공유). 손님은 호스트에 요청만 보낸다. 이미 열렸으면 아무것도 하지 않는다.
        /// </summary>
        public bool DiscoverTrick(string trickId)
        {
            if (!state.IsRunning || state.IsTrickUnlocked(trickId)) return false;
            if (host != null) {
                bool opened = HostDo(r => r.UnlockTrick(trickId), nameof(DiscoverTrick));
                if (opened) TrickDiscovered?.Invoke(trickId, NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0);
                return opened;
            }
            if (messaging == null) return false;
            using var writer = new FastBufferWriter(64, Allocator.Temp);
            writer.WriteValueSafe(trickId ?? "");
            writer.WriteValueSafe(state.Generation);
            messaging.SendNamedMessage(UnlockMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            return true;
        }

        /// <summary>디버그: 쉬는 시간 남은 시간을 바꾼다(0이면 바로 끝난다).</summary>
        public bool DebugSetRemaining(float seconds) => HostDo(r => r.DebugSetRemaining(seconds), nameof(DebugSetRemaining));

        public bool DebugResetRestTimer() => CurtainCall.Dev.DevMode.Enabled && HostDo(r => r.DebugResetRestTimer(), nameof(DebugResetRestTimer));
        public bool DebugBeginPursuit() => CurtainCall.Dev.DevMode.Enabled && HostDo(r => r.DebugBeginPursuit(), nameof(DebugBeginPursuit));
        public bool DebugAdvanceNightToMorning() => CurtainCall.Dev.DevMode.Enabled
            && HostDo(r => r.DebugAdvanceNightToMorning(), nameof(DebugAdvanceNightToMorning));
        public bool DebugAdvanceRestToPerformance() => CurtainCall.Dev.DevMode.Enabled
            && HostDo(r => r.DebugAdvanceRestToPerformance(), nameof(DebugAdvanceRestToPerformance));

        /// <summary>에디터/개발 빌드의 코스 전체 재시험. 방은 유지하고 새 세대 도입부터 시작한다(호스트 전용).</summary>
        public bool DebugRestartRun()
        {
            if ((!Application.isEditor && !CurtainCall.Dev.DevMode.Enabled) || !HasAuthority) return false;
            return HostDo(r => r.DebugRestartRun(), nameof(DebugRestartRun));
        }

        /// <summary>Dev 모드의 호스트/오프라인 전용. 선택 지점에서 새 테스트 런을 시작한다.</summary>
        public bool DebugStartAt(RunStartPoint point) => DebugStartAtPreservingUnlock(point, false);

        public bool DebugStartAtPreservingUnlock(RunStartPoint point, bool preserveUnlock,
            (int Tightrope, int HumanCannon) clearHistory = default)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !HasAuthority || !point.IsValid(out _)) return false;
            if (!host.DebugStartAt(point, preserveUnlock, clearHistory)) return false;
            localReady = false;
            Apply(host.Snapshot);
            return true;
        }

        // ── 밤 정비 준비 완료 (누구나) ────────────────────────

        /// <summary>밤 준비 / 전환 가림 완료 / 데모 확인을 보낸다. 현재 세대·일차·시간대에만 적용한다.</summary>
        public bool SetReady(bool value)
        {
            if (state.Phase == CampaignPhase.Night && state.Timer == RestTimerState.WaitingForExit) return false;
            if (state.Phase != CampaignPhase.Night && state.Phase != CampaignPhase.Dawn && state.Phase != CampaignPhase.DemoEnding) return false;
            if (state.Phase == CampaignPhase.Night && value
                && !CanSleep(Network.PlayerSync.NetworkPlayer.Local?.OwnerClientId ?? NetworkManager.ServerClientId)) return false;
            if (state.Phase != CampaignPhase.Night && !value) return false;
            if (state.Phase == CampaignPhase.Night && value)
            {
                var localPlayer = CurtainCall.Network.PlayerSync.NetworkPlayer.Local;
                if (localPlayer != null ? !CurtainCall.Player.PlayerInteraction.CanInteract(localPlayer)
                    : session != null && session.ConnectionState != SessionConnectionState.Offline) return false;
            }
            bool changedReady = localReady != value;
            localReady = value;
            if (changedReady && state.Phase == CampaignPhase.Night && LocalReadyChanged != null)
                foreach (Action<bool> observer in LocalReadyChanged.GetInvocationList())
                    try { observer(value); } catch (Exception error) { Debug.LogException(error, this); }

            if (host != null)
            {
                ulong me = offlineRun ? NetworkManager.ServerClientId : session.NetworkManager.LocalClientId;
                return HostDo(r =>
                {
                    bool changed = r.SetReady(me, value);
                    RefreshNight(r);
                    return changed;
                }, nameof(SetReady));
            }

            if (messaging == null) return false;
            using var writer = new FastBufferWriter(10, Allocator.Temp);
            writer.WriteValueSafe(value);
            writer.WriteValueSafe(state.Generation);
            writer.WriteValueSafe(state.Day);
            writer.WriteValueSafe((byte)state.Phase);
            messaging.SendNamedMessage(ReadyMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            Changed?.Invoke();
            return true;
        }

        // ── 판정·적용 ────────────────────────────────────────

        public bool NotifyAllPursuitCaught() => HostDo(r => r.NotifyAllPursuitCaught(), nameof(NotifyAllPursuitCaught));

        /// <summary>수면 보호는 침대 외형 대신 호스트가 받은 준비 상태로 판정한다.</summary>
        public bool IsPlayerSleeping(ulong clientId) => state.Phase == CampaignPhase.Night
            && (host != null ? host.IsReady(clientId) : session?.NetworkManager != null
                && session.NetworkManager.LocalClientId == clientId && localReady);

        internal static bool RehearsalPendingOrActive => WaitingRoom.WaitingRoomRehearsal.IsActive
            || WaitingRoom.WaitingRoomCannonRehearsal.IsActive;

        // A captured player remains Normal until retirement. Do not let a new rehearsal
        // move that player while the capture still owns input and presentation.
        internal static bool RehearsalEntryBlocked => WaitingRoom.ExpertService.IsMovingBuyer
            || Network.PlayerSync.NetworkPlayer.All.Any(p => p != null && p.IsSpawned
                && p.State != Network.PlayerSync.PlayerState.Retired && WaitingRoom.Pursuit.PursuitDirector.IsCaptured(p));

        // Shared by the bed and the host's late ready-message validation.
        public static bool CanSleep(ulong id) => !RehearsalPendingOrActive && !Network.PlayerSync.NetworkPlayer.All.Any(p => p != null && p.IsSpawned
            && p.OwnerClientId == id && (p.State != Network.PlayerSync.PlayerState.Normal
                || WaitingRoom.Pursuit.PursuitDirector.IsCaptured(p)));

        internal void WakeForRehearsal()
        {
            if (state.Phase != CampaignPhase.Night) return;
            SetReady(false);
            if (host == null) return;
            // Clear every participant before a late client wake message can advance the night.
            bool changed = false;
            foreach (var id in Players()) changed |= host.SetReady(id, false);
            if (changed) Apply(host.Snapshot);
        }

        void Expired(CampaignSnapshot snapshot)
        {
            if (RestExpired != null)
                foreach (Action<CampaignSnapshot> observer in RestExpired.GetInvocationList())
                    try { observer(snapshot); } catch (Exception error) { Debug.LogException(error, this); }
        }

        bool HostDo(Func<RunState, bool> op, string name)
        {
            if (host == null)
            {
                Debug.LogWarning($"[Campaign] {name}: 호스트(또는 오프라인 런)에서만 부를 수 있습니다.");
                return false;
            }
            if (!op(host))
            {
                Debug.Log($"[Campaign] {name}: 지금 시간대({state.Phase})에는 해당하지 않아 무시합니다.");
                return false;
            }
            Apply(host.Snapshot);
            return true;
        }

        void Apply(CampaignSnapshot next)
        {
            var previous = state;
            if (host != null && next.IsRunning && (next.Generation != previous.Generation || next.Day > previous.Day
                || next.SurvivalTeamSize == 0 && !offlineRun))
            {
                var rewards = PerformanceRewards.Instance?.State;
                long points = rewards?.Generation == next.Generation ? rewards.PerformancePoints : 0;
                host.UpdatePerformanceSurvival(points, Players().Count);
                next = host.Snapshot;
            }
            state = next;

            if (host != null && !offlineRun && (!previous.SameStep(next) || Time.unscaledTime >= nextBroadcastAt))
                Broadcast();

            RaiseEvents(previous, next);
        }

        void RaiseEvents(CampaignSnapshot previous, CampaignSnapshot next)
        {
            if (previous.Generation > 0 && previous.Generation == next.Generation
                && next.RestExpiryCount > previous.RestExpiryCount)
                RestTimerElapsed?.Invoke();
            bool newGeneration = previous.Generation > 0 && next.Generation > previous.Generation;
            bool stepChanged = previous.Generation != next.Generation || previous.Day != next.Day || previous.Phase != next.Phase
                || previous.Rest != next.Rest || previous.PerformanceIndex != next.PerformanceIndex;

            if (newGeneration && next.LastEnd != RunEndReason.None
                && !(previous.Phase == CampaignPhase.Ending && previous.LastEnd == next.LastEnd))
            {
                Debug.Log($"[Campaign] 런 실패({next.LastEnd}) → 세대 {next.Generation}로 교체");
                RunEnded?.Invoke(next.LastEnd);
            }
            if (next.Phase == CampaignPhase.Ending && previous.Phase != CampaignPhase.Ending)
            {
                Debug.Log($"[Campaign] {next.LastEnd} · {next.Day}일차 → 엔딩");
                RunEnded?.Invoke(next.LastEnd);
                if (host != null && !offlineRun && session != null && next.LastEnd == RunEndReason.EscapeSucceeded) session.EndGame();
            }
            if (stepChanged)
            {
                if (next.Phase != CampaignPhase.Night) localReady = false;
                Debug.Log($"[Campaign] 세대 {next.Generation} · {next.Day}일차 · {Describe(next)}");
                StepChanged?.Invoke(next);
            }
            if (next.AlarmRaised && !previous.AlarmRaised && (next.Phase == CampaignPhase.RestTime || next.Phase == CampaignPhase.Night))
            {
                Debug.Log($"[Campaign] 소집 경보: 쉬는 시간 {next.TimeRemaining:0}초 남음");
                RecallAlarm?.Invoke();
            }
            Changed?.Invoke();
        }

        void ClearRun()
        {
            host = null;
            preparingAfterSuccess = false;
            offlineRun = false;
            localReady = false;
            Apply(default);
        }

        IReadOnlyCollection<ulong> Players()
        {
            if (offlineRun || session == null || session.NetworkManager == null) return OfflinePlayers;
            return session.NetworkManager.ConnectedClientsIds;
        }

        bool RefreshNight(RunState current)
        {
            if (current.Snapshot.Phase == CampaignPhase.Night && RehearsalPendingOrActive) return false;
            var connected = Players();
            // Captured players cannot prepare for sleep, but are not finished until the
            // capture sequence retires them. An empty ready roster must not cut it short.
            if (current.Snapshot.Phase == CampaignPhase.Night && connected.Any(id =>
                CurtainCall.Network.PlayerSync.NetworkPlayer.All.Any(player => player != null && player.IsSpawned
                    && player.OwnerClientId == id && WaitingRoom.Pursuit.PursuitDirector.IsCapturePending(player)))) return false;
            var normal = connected.Where(id =>
            {
                var player = CurtainCall.Network.PlayerSync.NetworkPlayer.All.FirstOrDefault(p => p != null && p.IsSpawned && p.OwnerClientId == id);
                // A connected avatar which has not spawned yet is pending, not a confirmed death.
                return player == null || (CurtainCall.Player.PlayerInteraction.CanInteract(player)
                    && !WaitingRoom.Pursuit.PursuitDirector.IsCaptured(player));
            }).ToArray();
            return current.RefreshNight(connected, normal);
        }

        /// <summary>로그·디버그 화면용 시간대 이름.</summary>
        public static string Describe(in CampaignSnapshot s)
        {
            switch (s.Phase)
            {
                case CampaignPhase.None: return "런 전";
                case CampaignPhase.Intro: return s.IsGenerationChangeIntro ? "세대 교체 연출" : "도입 컷씬";
                case CampaignPhase.Performance: return $"공연 {s.PerformanceIndex + 1}({Trick(s)})";
                case CampaignPhase.RestTime:
                    string kind = s.Rest == RestKind.Morning ? (s.IsFinalMorning ? "마지막 아침 쉬는 시간" : "아침 쉬는 시간")
                        : s.Rest == RestKind.Guide ? "가이드 쉬는 시간" : "쉬는 시간";
                    return s.IsFinalMorning ? kind : $"{kind} → 공연 {s.PerformanceIndex + 1}({Trick(s)})";
                case CampaignPhase.Night: return "밤 정비";
                case CampaignPhase.Escape: return "탈출로";
                case CampaignPhase.Ending: return "엔딩";
                case CampaignPhase.DemoEnding: return "데모 플레이 종료";
                case CampaignPhase.Dawn: return "다음 날 아침으로 전환 중";
                case CampaignPhase.Rehearsal: return $"연습실 리허설 → 공연 1({Trick(s)})";
                default: return s.Phase.ToString();
            }
        }

        static string Trick(in CampaignSnapshot s) => string.IsNullOrEmpty(s.TrickId) ? "미정" : s.TrickId;

        // ── 접속·메시지 ──────────────────────────────────────

        void HandleConnection(SessionConnectionState connection)
        {
            Unregister();
            if (connection == SessionConnectionState.Connecting) return;

            if (connection == SessionConnectionState.Offline)
            {
                if (!offlineRun && (host != null || state.IsRunning)) ClearRun();
                return;
            }

            if (offlineRun) ClearRun();
            messaging = session.NetworkManager != null ? session.NetworkManager.CustomMessagingManager : null;
            if (messaging == null) return;

            if (connection == SessionConnectionState.Host)
            {
                messaging.RegisterNamedMessageHandler(RequestMessage, HandleRequest);
                messaging.RegisterNamedMessageHandler(ReadyMessage, HandleReady);
                messaging.RegisterNamedMessageHandler(UnlockMessage, HandleUnlock);
                messaging.RegisterNamedMessageHandler(TutorialDoneMessage, HandleTutorialDone);
                HandleGameState(session.GameState);
            }
            else
            {
                messaging.RegisterNamedMessageHandler(StateMessage, HandleState);
                using var writer = new FastBufferWriter(1, Allocator.Temp);
                messaging.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer);
            }
        }

        void HandleGameState(GameSessionState gameState)
        {
            if (session == null || !session.IsHost) return;

            if (gameState == GameSessionState.Playing && preparingAfterSuccess)
            {
                preparingAfterSuccess = false;
                if (host.RestartAfterSuccess()) Apply(host.Snapshot);
            }
            else if (gameState == GameSessionState.Playing && host == null)
            {
                host = new RunState(Application.version == "0.1.0", true, CurtainCall.Settings.WaitingRoomScenes.PursuitEnabled, true);
                host.StartSession(true);
                Apply(host.Snapshot);
            }
            else if (gameState == GameSessionState.Waiting && host != null)
            {
                // 로비에서 서명을 받는 동안 같은 방의 세대·가판대·교육 기록을 유지한다.
                if (state.Phase == CampaignPhase.Ending && state.LastEnd == RunEndReason.EscapeSucceeded)
                {
                    preparingAfterSuccess = true;
                    return;
                }
                ClearRun();
                Broadcast();
            }
        }

        void Broadcast()
        {
            if (messaging == null || session == null || !session.IsHost) return;
            nextBroadcastAt = Time.unscaledTime + TimerBroadcastInterval;
            using var writer = WriteState();
            messaging.SendNamedMessageToAll(StateMessage, writer, NetworkDelivery.ReliableSequenced);
        }

        FastBufferWriter WriteState()
        {
            var writer = new FastBufferWriter(128, Allocator.Temp, 1024);
            state.Write(writer);
            return writer;
        }

        void HandleRequest(ulong sender, FastBufferReader reader)
        {
            if (messaging == null || session == null || !session.IsHost) return;
            using var writer = WriteState();
            messaging.SendNamedMessage(StateMessage, sender, writer, NetworkDelivery.ReliableSequenced);
        }

        void HandleReady(ulong sender, FastBufferReader reader)
        {
            if (host == null) return;
            reader.ReadValueSafe(out bool value);
            reader.ReadValueSafe(out int generation);
            reader.ReadValueSafe(out int day);
            reader.ReadValueSafe(out byte phase);
            if (generation != state.Generation || day != state.Day || phase != (byte)state.Phase || !Players().Contains(sender)) return;
            if (state.Phase == CampaignPhase.Night && value
                && (!CurtainCall.Player.PlayerInteraction.CanInteract(sender) || !CanSleep(sender))) return;
            if (!host.SetReady(sender, value)) return;
            RefreshNight(host);
            Apply(host.Snapshot);
        }

        void HandleUnlock(ulong sender, FastBufferReader reader)
        {
            if (host == null) return;
            reader.ReadValueSafe(out string trickId);
            reader.ReadValueSafe(out int generation);
            if (generation != state.Generation || !Players().Contains(sender)) return;
            if (host.UnlockTrick(trickId)) { Apply(host.Snapshot); TrickDiscovered?.Invoke(trickId, sender); }
        }

        void HandleTutorialDone(ulong sender, FastBufferReader reader)
        {
            if (host == null) return;
            reader.ReadValueSafe(out int generation);
            reader.ReadValueSafe(out int day);
            reader.ReadValueSafe(out byte phase);
            reader.ReadValueSafe(out byte rest);
            reader.ReadValueSafe(out int performance);
            if (generation != state.Generation || day != state.Day || phase != (byte)state.Phase
                || rest != (byte)state.Rest || performance != state.PerformanceIndex || !Players().Contains(sender)) return;
            bool changed = host.SetTutorialDone(sender);
            changed |= host.RefreshGuideRest(Players());
            if (changed) Apply(host.Snapshot);
        }

        void HandleState(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || session == null || session.IsHost) return;
            Apply(CampaignSnapshot.Read(reader));
        }

        void Unregister()
        {
            if (messaging == null) return;
            messaging.UnregisterNamedMessageHandler(StateMessage);
            messaging.UnregisterNamedMessageHandler(RequestMessage);
            messaging.UnregisterNamedMessageHandler(ReadyMessage);
            messaging.UnregisterNamedMessageHandler(UnlockMessage);
            messaging.UnregisterNamedMessageHandler(TutorialDoneMessage);
            messaging = null;
        }
    }
}

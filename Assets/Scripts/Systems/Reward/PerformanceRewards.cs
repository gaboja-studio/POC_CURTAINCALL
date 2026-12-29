using System;
using System.Collections.Generic;
using CurtainCall.Campaign;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.Results;
using CurtainCall.Settings;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CurtainCall.Reward
{
    /// <summary>묘기 공통 결과·호응·공동 자금의 공개 진입점. 판정은 호스트 또는 명시적 오프라인 런만 한다.</summary>
    public sealed class PerformanceRewards : MonoBehaviour
    {
        /// <summary>모든 공연은 생존자 1명까지 계속하며, 0명이 되면 실패한다.</summary>
        public const int OfficialMinSurvivors = 1;

        const string StateMessage = "CurtainCall.Reward.State";
        const string RequestMessage = "CurtainCall.Reward.Request";
        const string PageMessage = "CurtainCall.Reward.LedgerPage";
        const string ForfeitMessage = "CurtainCall.Reward.Forfeit";
        const int MaxPayloadBytes = 64 * 1024;
        const string DefaultTablePath = "Settings/GameSettings/Tricks/Rewards/temporary-reward";

        public static PerformanceRewards Instance { get; private set; }
        public static PerformanceRewards EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject(nameof(PerformanceRewards));
            return go.AddComponent<PerformanceRewards>();
        }

        readonly Dictionary<NetworkPlayer, Action<PlayerState, PlayerState>> observers = new();
        readonly Dictionary<ulong, float> requestTimes = new();
        readonly List<PerformanceResult> receivedHistory = new();
        CampaignRun campaign;
        NetworkSessionManager session;
        CustomMessagingManager messaging;
        bool messagingHost;
        PerformanceRewardModel model;
        RewardSnapshot state;
        RewardSnapshot ledgerPage;
        RewardTable table;
        RewardRules? rulesOverride;
        int difficulty = 1;
        bool dummyRoster;
        bool ending;
        bool pendingTransition;
        bool applyingScenarioOutcomes;
        string retiredSession;
        float nextRequest;
        float nextTransitionRetry;
        float transitionAt;
        string finalPosePerformance, frozenPerformance;
        RewardFinalPoseData[] finalPoses;
        readonly Dictionary<ulong, Pose> remoteFinalPoses = new();
        float timeScaleBeforeResult;
        // 첫 생존 도착 뒤 여유 시간(2026-11-13). 호스트는 그동안 도착한 사람을 모으고, 모든 화면은 남은 초를 표시한다.
        string gracePerformance;
        float graceEndsAt;
        readonly Dictionary<string, string> graceArrivals = new();
        readonly HashSet<ulong> graceClients = new();

        public RewardSnapshot State => state;
        /// <summary>현재 공연의 종료 여유 시간 남은 초(모든 화면). 여유 시간이 아니면 0.</summary>
        public float FinishGraceRemaining => FinishGraceActive ? Mathf.Max(0f, graceEndsAt - Time.unscaledTime) : 0f;
        /// <summary>첫 생존 도착으로 정산 대기 중인지. 남은 초가 0이 된 뒤 호스트가 정산하기 전까지도 참이다.</summary>
        public bool FinishGraceActive => gracePerformance != null && state?.Performance?.Id == gracePerformance && state.IsOpen;
        public RewardSnapshot LedgerPage => ledgerPage;
        public long Balance => state?.Balance ?? 0;
        public long PerformancePoints => state?.PerformancePoints ?? 0;
        public PerformanceResult Latest => state?.Latest;
        public bool HasAuthority => campaign != null && campaign.HasAuthority && session != null
            && (session.IsHost || (campaign.IsOfflineRun && session.ConnectionState == SessionConnectionState.Offline));
        public bool HasRulesOverride => rulesOverride.HasValue;
        /// <summary>공연 시작 시 호스트가 확정한 현재 공연 난이도.</summary>
        public int Difficulty => difficulty;
        public bool TransitionPending => pendingTransition;
        public bool IsResultWorldFrozen => frozenPerformance != null;
        public IReadOnlyList<PerformanceResult> History => model != null ? model.History : receivedHistory.AsReadOnly();
        public EscapeRunStatistics RunStatistics { get; private set; } = new();
        public event Action Changed;
        public static event Action<string, int> AudienceReacted;
        public event Action SampleRecords;
        public bool RecordProgress(string identity, string participantId, double? elapsed, double length, double distance)
            => CanMutate() && model.Record(identity, participantId, elapsed, length, distance);
        void SamplePerformanceRecords()
        {
            if (SampleRecords == null) return;
            foreach (Action handler in SampleRecords.GetInvocationList())
                try { handler(); } catch (Exception error) { Debug.LogException(error); }
        }
        public event Action<PerformanceResult> ResultConfirmed;
        internal event Action<NetworkPlayer> BeforeFinisherPlacement;
        /// <summary>정산 직전 호스트 관찰. 도착 환호를 같은 공연의 정산에 포함한다.</summary>
        public event Action<IReadOnlyDictionary<string, string>> BeforeSettlement;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            if (!GetComponent<CurtainCall.MainStage.CheerPoints.PerformanceCheerRuntime>())
                gameObject.AddComponent<CurtainCall.MainStage.CheerPoints.PerformanceCheerRuntime>();
        }

        void Start() => Bind();

        void Update()
        {
            Bind();
            SyncCampaign();
            UpdateResultFreeze();
            if (HasAuthority && model != null && model.IsOpen && !ending)
            {
                long previous = model.Revision;
                model.ApplyRules(ReadRules());
                var audience = AudienceReactionSettings.Current;
                if (audience != null) model.Tick(Time.timeAsDouble, audience.interestGrace, audience.interestDecay);
                SamplePerformanceRecords();
                ObserveNetwork();
                if (model.Revision != previous) Publish();
                EndIfInsufficientSurvivors();
                UpdateFinishGrace();
            }
            if (pendingTransition && Time.unscaledTime >= nextTransitionRetry && Time.unscaledTime >= transitionAt)
            {
                nextTransitionRetry = Time.unscaledTime + 1f;
                CompleteTransition();
            }
            if (session != null && session.ConnectionState == SessionConnectionState.Client && Time.unscaledTime >= nextRequest)
            {
                nextRequest = Time.unscaledTime + 5f;
                RequestSnapshot();
            }
        }

        void LateUpdate()
        {
            if (frozenPerformance == null) return;
            foreach (var player in NetworkPlayer.All)
                if (remoteFinalPoses.TryGetValue(player.OwnerClientId, out var pose))
                    player.transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        void CaptureFinalPoses(PerformanceResult result)
        {
            var poses = new List<RewardFinalPoseData>();
            remoteFinalPoses.Clear();
            foreach (var player in NetworkPlayer.All)
                if (player.IsSpawned)
                {
                    var pose = player.PerformanceFinishPose ?? new Pose(player.transform.position, player.transform.rotation);
                    remoteFinalPoses[player.OwnerClientId] = pose;
                    poses.Add(new RewardFinalPoseData { client = player.OwnerClientId, position = pose.position, rotation = pose.rotation });
                }
            finalPosePerformance = result.Performance.Id;
            finalPoses = poses.ToArray();
        }

        void UpdateResultFreeze()
        {
            if (!Application.isPlaying || campaign == null) return;
            var result = state?.Latest;
            var current = campaign.State;
            // 성공과 공연 포기는 마지막 순간을 그대로 멈춰 결과 화면을 띄운다.
            bool currentSuccess = FreezesWorld(result) && state.Performance?.Id == result.Performance.Id
                && current.Phase == CampaignPhase.Performance && current.Generation == result.Performance.Generation
                && current.Day == result.Performance.Day && current.PerformanceIndex == result.Performance.Index
                && current.TrickId == result.Performance.TrickId;
            if (!currentSuccess)
            {
                ResumeResultTime();
                return;
            }
            if (frozenPerformance == result.Performance.Id) return;
            ResumeResultTime();
            timeScaleBeforeResult = Time.timeScale;
            frozenPerformance = result.Performance.Id;
            Time.timeScale = 0f;
        }

        void ResumeResultTime()
        {
            if (frozenPerformance == null) return;
            Time.timeScale = timeScaleBeforeResult;
            frozenPerformance = null;
            remoteFinalPoses.Clear();
        }

        void Bind()
        {
            if (campaign == null)
            {
                campaign = CampaignRun.EnsureExists();
                campaign.StepChanged += HandleStep;
                campaign.Changed += SyncCampaign;
            }
            if (session == null)
            {
                session = NetworkSessionManager.EnsureExists();
                if (session != null) session.ConnectionStateChanged += HandleConnection;
            }
            var next = session != null && (session.ConnectionState == SessionConnectionState.Host
                || session.ConnectionState == SessionConnectionState.Client) ? session.NetworkManager?.CustomMessagingManager : null;
            bool host = session != null && session.IsHost;
            if (next == messaging && messagingHost == host) return;
            Unregister();
            messaging = next;
            messagingHost = host;
            if (messaging == null) return;
            if (host)
            {
                messaging.RegisterNamedMessageHandler(RequestMessage, HandleRequest);
                messaging.RegisterNamedMessageHandler(ForfeitMessage, HandleForfeit);
            }
            else
            {
                messaging.RegisterNamedMessageHandler(StateMessage, HandleState);
                messaging.RegisterNamedMessageHandler(PageMessage, HandlePage);
                nextRequest = 0;
            }
        }

        void HandleConnection(SessionConnectionState connection)
        {
            if (connection == SessionConnectionState.Offline && campaign != null && !campaign.IsOfflineRun) Clear();
            Bind();
            SyncCampaign();
        }

        void HandleStep(CampaignSnapshot step)
        {
            // Campaign None is the host's run-end boundary. The separate session variable
            // can still be Ended, or coalesce Waiting into Playing during a quick restart.
            // Clear only at this campaign transition; a later session update must not
            // retire a new reward snapshot that arrived before its new campaign snapshot.
            if (step.Phase == CampaignPhase.None) Clear();
            SyncCampaign();
        }

        void SyncCampaign()
        {
            if (campaign == null) return;
            var current = campaign.State;
            if (!current.IsRunning)
            {
                // Campaign 메시지보다 보상 메시지가 먼저 도착할 수 있다. 클라이언트는 접속 종료에서만 지운다.
                if (model != null) Clear();
                return;
            }
            if (!HasAuthority) return;
            if (model == null)
            {
                model = new PerformanceRewardModel(Guid.NewGuid().ToString("N"), current.Generation);
                RunStatistics.Reset(current.Generation, 0);
                Publish();
            }
            else if (model.AdvanceGeneration(current.Generation, current.Day))
            {
                RunStatistics.Reset(current.Generation, model.Ledger.Count);
                pendingTransition = false;
                ClearObservers();
                Publish();
            }
        }

        /// <summary>실제 네트워크 참가 명부로 시작한다. 같은 공연의 재호출로 명부를 다시 고정하지 않는다.</summary>
        public bool BeginPerformance(int difficultyLevel, RewardTable rewardTable = null)
        {
            Bind();
            SyncCampaign();
            if (!CanBegin(difficultyLevel)) return false;
            if (SamePerformance()) return true;
            var people = new List<RewardParticipantSeed>();
            if (session.NetworkManager == null) return false;
            foreach (ulong id in session.NetworkManager.ConnectedClientsIds)
            {
                var player = FindPlayer(id, requireStableAvatar: true);
                // 아직 자리·초기 상태가 확정되지 않은 사람의 부상을 0으로 기록하지 않는다.
                if (player == null) return false;
                people.Add(new RewardParticipantSeed(ParticipantId(id), id, player.Slot, (int)player.LostParts, IsDead(player.State)));
            }
            return people.Count > 0 && Begin(people, difficultyLevel, rewardTable, false);
        }

        /// <summary>오프라인 테스트용 시작. 온라인에서는 더미 명부를 받지 않는다.</summary>
        public bool BeginOfflinePerformance(IReadOnlyList<RewardParticipantSeed> people, int difficultyLevel, RewardTable rewardTable = null)
        {
            Bind();
            SyncCampaign();
            if (!CanBegin(difficultyLevel) || !campaign.IsOfflineRun) return false;
            if (SamePerformance()) return true;
            return Begin(people, difficultyLevel, rewardTable, true);
        }

        bool CanBegin(int level) => !ending && !pendingTransition && HasAuthority && model != null
            && campaign.State.Phase == CampaignPhase.Performance && level >= 1 && level <= 3;
        bool SamePerformance() => model.Performance != null && model.Performance.Id == Identity().Id;
        PerformanceIdentity Identity()
        {
            var current = campaign.State;
            return new PerformanceIdentity(model.SessionId, current.Generation, current.Day, current.PerformanceIndex,
                string.IsNullOrWhiteSpace(current.TrickId) ? "Unassigned" : current.TrickId);
        }
        bool Begin(IReadOnlyList<RewardParticipantSeed> people, int level, RewardTable rewardTable, bool dummy)
        {
            difficulty = level;
            table = rewardTable != null ? rewardTable : Resources.Load<RewardTable>(DefaultTablePath);
            if (!model.Begin(Identity(), people, ReadRules())) return false;
            dummyRoster = dummy;
            Publish();
            return true;
        }

        public bool AddCheer(string participantId, bool positive = true)
        {
            if (!CanMutate()) return false;
            var rules = ReadRules();
            return AddAudienceReaction(participantId, positive ? rules.Cheer : -rules.Jeer);
        }

        public bool AddAudienceReaction(string participantId, int delta) => AddAudienceReaction(participantId, delta, false);

        /// <summary>관객 환호·야유. 시간 끌기 야유처럼 감점에도 관심 감소 유예를 다시 셀 때는 <paramref name="resetInterest"/>.</summary>
        public bool AddAudienceReaction(string participantId, int delta, bool resetInterest)
        {
            if (!CanMutate()) return false;
            long previous = model.Revision;
            ObserveNetwork();
            var audience = AudienceReactionSettings.Current;
            if (audience != null) delta = audience.ScaleReaction(delta, difficulty);
            bool changed = model.React(participantId, delta, ReadRules(), resetInterest);
            if (model.Revision != previous) Publish();
            if (changed) AudienceReacted?.Invoke(participantId, delta);
            return changed;
        }

        /// <summary>실제 도착. 호응도를 고정하고 정산에서 완주 보너스를 준다. 묘기가 도착을 확인한 즉시 부른다.</summary>
        public bool MarkArrived(string participantId)
        {
            if (!CanMutate()) return false;
            bool changed = model.MarkArrived(participantId);
            if (changed) Publish();
            return changed;
        }

        /// <summary>호스트 테스트/묘기 관찰 입력. 신체 손실은 0~15 비트마스크이며 결과에는 개수로 고정한다.</summary>
        public bool ObserveParticipant(string participantId, int lostParts, bool dead, bool connected = true)
            => ObserveParticipant(participantId, lostParts, dead, connected, false);

        /// <summary><paramref name="arrived"/>는 실제 도착(호응도 고정·완주 보너스 대상)이다.</summary>
        public bool ObserveParticipant(string participantId, int lostParts, bool dead, bool connected, bool arrived)
        {
            if (!CanMutate()) return false;
            long previous = model.Revision;
            SamplePerformanceRecords();
            bool changed = model.Observe(participantId, lostParts, dead, connected, ReadRules(), arrived);
            if (model.Revision != previous) Publish();
            if (changed) EndIfInsufficientSurvivors();
            return changed;
        }

        public bool SetRulesOverride(RewardRules? value)
        {
            if (!HasAuthority || ending || pendingTransition || model == null) return false;
            rulesOverride = value;
            model.ApplyRules(ReadRules());
            Publish();
            return true;
        }

        RewardRules ReadRules()
        {
            if (rulesOverride.HasValue) return rulesOverride.Value;
            // 단계별 상한·완주 보너스·절단 보너스는 보상 표 하나에서 읽는다(관객 설정이 상한을 100으로 덮어쓰던 문제 제거).
            return table != null ? table.ReadRules(difficulty) : RewardRules.Temporary(difficulty);
        }
        bool CanMutate() => HasAuthority && model != null && model.IsOpen && !ending && !pendingTransition;

        void EndIfInsufficientSurvivors()
        {
            if (!applyingScenarioOutcomes && CanMutate() && model.SurvivorCount < OfficialMinSurvivors && !CurtainCall.Dev.DevCheats.ShouldHoldCheckpointWipe())
                FinishPerformance(false, "NoSurvivors");
        }

        /// <summary>공연 포기 정산의 종료 사유와 포기한 사람의 판정 문자열.</summary>
        public const string ForfeitReason = "Forfeit";

        /// <summary>
        /// 호스트: 묘기가 살아 있는 도착자를 확인할 때마다 부른다(외줄·인간대포 공통, 2026-11-13).
        /// <paramref name="arrived"/>는 실제 도착자(여유 시간 동안 관전), <paramref name="nearFinish"/>는 완주로 인정할 사람(계속 플레이)이다.
        /// <paramref name="finishPose"/>는 도착 순번과 공연 참가 인원에 해당하는 대기 위치를 반환한다.
        /// 첫 도착에 종료 여유 시간(<see cref="BaseGameSettings.RunSettings.FinishGraceSeconds"/>)을 시작하고, 그동안 보고된 사람을 모은다.
        /// 여유 시간이 끝나면 아직 살아 있는 사람만 도착으로 성공 정산한다. 정산을 마쳤으면 true.
        /// </summary>
        public bool ReportArrivals(IReadOnlyCollection<string> arrived, IReadOnlyCollection<string> nearFinish = null,
            Func<int, int, Pose> finishPose = null)
        {
            if (arrived == null || !CanMutate() || campaign.State.Phase != CampaignPhase.Performance
                || !SamePerformance()) return false;
            bool start = gracePerformance != model.Performance.Id;
            if (start && arrived.Count == 0) return false;
            long priorRevision = model.Revision;
            ObserveNetwork();
            if (start) ClearGrace();

            var roster = model.Snapshot().Segments;
            var placements = new List<(ulong client, int rank)>();
            foreach (string id in arrived)
            {
                foreach (var person in roster)
                {
                    if (person.ParticipantId != id || !person.Connected || person.Dead) continue;
                    if (graceClients.Add(person.ClientId)) placements.Add((person.ClientId, graceClients.Count - 1));
                    break;
                }
            }
            if (start && placements.Count == 0)
            {
                if (model.Revision != priorRevision) Publish();
                return false;
            }
            if (nearFinish != null) foreach (string id in nearFinish) graceArrivals[id] = "Arrived";

            float seconds = GameSettings.Base.Run.FinishGraceSeconds;
            if (start)
            {
                gracePerformance = model.Performance.Id;
                graceEndsAt = Time.unscaledTime + seconds;
            }
            if (finishPose != null)
                foreach (var (client, rank) in placements)
                {
                    var player = FindPlayer(client);
                    if (player == null) continue;
                    // 마지막 장애물·착지 관찰은 순간이동 전 위치에서 처리한다.
                    if (BeforeFinisherPlacement != null)
                        foreach (Action<NetworkPlayer> observer in BeforeFinisherPlacement.GetInvocationList())
                            try { observer(player); } catch (Exception error) { Debug.LogException(error); }
                    player.ServerPlacePerformanceFinisher(finishPose(rank, roster.Count));
                }

            // 기다릴 사람이 없으면(나머지가 이미 도착했거나 사망·이탈) 여유 시간 없이 바로 정산한다.
            if (seconds <= 0f || NobodyLeftToWait()) return FinishGrace();
            if (start) Debug.Log($"[Reward] 첫 생존 도착: {seconds:0.#}초 뒤 공연 종료");
            if (placements.Count > 0) model.Touch();
            if (model.Revision != priorRevision) Publish();
            return false;
        }

        internal static float FinishWaitingSide(int rank, int participantCount, float width)
        {
            if (participantCount <= 1) return 0f;
            float radius = GameSettings.Base.Character.CapsuleRadius;
            float spacing = Mathf.Min(radius * 4f, Mathf.Max(0f, width - 2f * radius) / (participantCount - 1));
            return (rank - (participantCount - 1) * .5f) * spacing;
        }

        /// <summary>여유 시간 중 실제로 도착한 사람인지(모든 화면). 도착자는 탈락자처럼 관전한다.</summary>
        public bool IsFinishGraceArrival(ulong clientId) => FinishGraceActive && graceClients.Contains(clientId);

        /// <summary>이 플레이어가 종료 여유 시간 중 도착해 관전 중인지(모든 화면, 관전 카메라·표시용).</summary>
        public static bool IsFinishedSpectator(NetworkPlayer player) => player != null && Instance != null
            && Instance.IsFinishGraceArrival(player.OwnerClientId);

        void UpdateFinishGrace()
        {
            if (gracePerformance == null || !CanMutate()) return;
            if (model.Performance?.Id != gracePerformance) { ClearGrace(); return; }
            // A withdrawn finisher cannot keep the timer running or settle for the remaining crew.
            if (!HasLiveFinisher(model.Snapshot()) || Time.unscaledTime >= graceEndsAt || NobodyLeftToWait()) FinishGrace();
        }

        /// <summary>아직 코스를 진행 중인 생존자가 없는지. 실제 도착자가 아닌 살아 있는 사람이 하나라도 있으면 기다린다.</summary>
        bool NobodyLeftToWait()
        {
            foreach (var person in model.Snapshot().Segments)
                if (person.Connected && !person.Dead && !graceClients.Contains(person.ClientId)) return false;
            return true;
        }

        bool FinishGrace()
        {
            ObserveNetwork();
            var snapshot = model.Snapshot();
            if (HasLiveFinisher(snapshot))
            {
                var arrivals = new Dictionary<string, string>();
                foreach (var person in snapshot.Segments)
                    if (person.Connected && !person.Dead
                        && (graceClients.Contains(person.ClientId) || graceArrivals.ContainsKey(person.ParticipantId)))
                        arrivals[person.ParticipantId] = "Arrived";
                return FinishPerformance(true, "Completed", arrivals);
            }
            // 도착자가 여유 시간 안에 모두 사망·이탈했으면 공연을 이어 간다. 다음 도착이 새 여유 시간을 연다.
            ClearGrace();
            model.Touch();
            Publish();
            return false;
        }

        bool HasLiveFinisher(RewardSnapshot snapshot)
        {
            foreach (var person in snapshot.Segments)
                if (person.Connected && !person.Dead && graceClients.Contains(person.ClientId)) return true;
            return false;
        }

        void ClearGrace()
        {
            gracePerformance = null;
            graceEndsAt = 0f;
            graceArrivals.Clear();
            graceClients.Clear();
        }

        /// <summary>
        /// 공연 포기 선택 대상인지(모든 화면). 외줄·인간대포 공연이 열려 있고, 2명 이상 출연한 공연에서 생존자가 이 사람 1명뿐이며,
        /// 종료 여유 시간이 아닐 때. 혼자 출연한 공연은 묻지 않는다.
        /// </summary>
        public bool IsForfeitCandidate(ulong clientId)
        {
            var snapshot = state;
            if (snapshot?.Performance == null || !snapshot.IsOpen || FinishGraceActive || pendingTransition
                || (snapshot.Performance.TrickId != "Tightrope" && snapshot.Performance.TrickId != "HumanCannon")
                || snapshot.Segments.Count < 2) return false;
            int alive = 0;
            bool self = false;
            foreach (var person in snapshot.Segments)
            {
                if (!person.Connected || person.Dead) continue;
                alive++;
                self |= person.ClientId == clientId;
            }
            return alive == 1 && self;
        }

        /// <summary>현재 공연이 공연 포기로 끝났는지(모든 화면).</summary>
        public bool EndedByForfeit => state?.Latest != null && state.Performance != null
            && state.Latest.Performance.Id == state.Performance.Id && state.Latest.EndReason == ForfeitReason;

        /// <summary>내 캐릭터의 공연 포기를 호스트에 요청한다. 호스트가 대상인지 다시 확인한 뒤 정산한다.</summary>
        public bool RequestForfeit()
        {
            Bind();
            if (session?.NetworkManager == null) return false;
            if (session.IsHost) return ServerForfeit(session.NetworkManager.LocalClientId);
            if (messaging == null || session.ConnectionState != SessionConnectionState.Client) return false;
            using var writer = new FastBufferWriter(1, Allocator.Temp);
            messaging.SendNamedMessage(ForfeitMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            return true;
        }

        void HandleForfeit(ulong sender, FastBufferReader reader)
        {
            if (session == null || !session.IsHost || !ContainsClient(sender)) return;
            ServerForfeit(sender);
        }

        /// <summary>
        /// 포기는 정산만 사망과 같다(사망 호응 배율, 생존자 0명 실패). 캐릭터는 쓰러뜨리지 않고 지금 자리·자세·부상 그대로 둔다.
        /// 결과 화면 동안 성공 때처럼 세계를 멈춰 포기 순간을 유지하고, 다음 시간대에는 부활 없이 지금 부상으로 대기실에 돌아간다(2026-11-13).
        /// </summary>
        bool ServerForfeit(ulong clientId)
        {
            if (!CanMutate() || dummyRoster || !IsForfeitCandidate(clientId)) return false;
            var player = FindPlayer(clientId);
            if (player == null || player.State != PlayerState.Normal) return false;
            string id = null;
            foreach (var person in model.Snapshot().Segments)
                if (person.ClientId == clientId) { id = person.ParticipantId; break; }
            if (id == null || !model.Observe(id, (int)player.LostParts, true, true, ReadRules())) return false;
            Debug.Log($"[Reward] 마지막 생존자 공연 포기: client {clientId}");
            return FinishPerformance(false, ForfeitReason, new Dictionary<string, string> { [id] = ForfeitReason });
        }

        static bool FreezesWorld(PerformanceResult result) => result != null && (result.Succeeded || result.EndReason == ForfeitReason);

        /// <summary>닫기 → 최종 관찰 → 정산 → 상태 송신 enqueue → Campaign 종료. 묘기의 판정 문자열은 그대로 보존한다.</summary>
        public bool FinishPerformance(bool trickSucceeded, string endReason, IReadOnlyDictionary<string, string> judgements = null)
        {
            if (!CanMutate() || campaign.State.Phase != CampaignPhase.Performance || !SamePerformance()) return false;
            if (trickSucceeded && BeforeSettlement != null)
                foreach (Action<IReadOnlyDictionary<string, string>> observer in BeforeSettlement.GetInvocationList())
                    try { observer(judgements); } catch (Exception error) { Debug.LogException(error); }
            SamplePerformanceRecords();
            ending = true;
            PerformanceResult result = null;
            try
            {
                ObserveNetwork();
                if (!model.Confirm(trickSucceeded, endReason, judgements, OfficialMinSurvivors, ReadRules(), out result,
                    GameSettings.WaitingRoom.BodyRestoreBasePrice, GameSettings.Base.Run.PerformanceMinimumAllowance)) return false;
                ClearGrace();
                RunStatistics.Record(result, difficulty, client =>
                {
                    foreach (var player in NetworkPlayer.All)
                        if (player != null && player.IsSpawned && player.OwnerClientId == client) return player.AppearanceModel;
                    return -1;
                });
                if (FreezesWorld(result)) CaptureFinalPoses(result);
                else { finalPosePerformance = null; finalPoses = null; }
                // 성공한 단계를 런에 기록해 다음 밤 정비에서 다음 단계를 고를 수 있게 한다(M2 난이도 선택).
                if (result.Succeeded && !dummyRoster) campaign.RecordClear(result.Performance.TrickId, difficulty);
                ClearObservers();
                pendingTransition = true;
                // 결과는 즉시 확정/송신하고, 두 공연의 사망·결과·검은 전환 화면을 본 뒤 시간대를 넘긴다.
                float hold = PerformanceEndingSettings.HoldFor(result.Performance.TrickId);
                if (!result.Succeeded) hold = Mathf.Max(hold, GameSettings.Base.Run.FailedPerformanceHold);
                transitionAt = Time.unscaledTime + hold;
                if (Time.unscaledTime >= transitionAt) CompleteTransition();
                else Publish();
                return true;
            }
            finally
            {
                ending = false;
                if (result != null) NotifyResult(result);
            }
        }

        bool CompleteTransition()
        {
            if (!pendingTransition || !HasAuthority || model == null) return false;
            var settled = model.Performance;
            // 네트워크 공유 실패 시 확정 결과는 유지하고 송신만 재시도한다. 정산을 다시 하지 않는다.
            if (!Publish()) return false;
            // Changed 구독자가 Campaign을 먼저 진행시켜도 다음 공연을 종료하지 않는다.
            if (!pendingTransition) return true;
            var current = campaign.State;
            if (settled == null || current.Phase != CampaignPhase.Performance
                || current.Generation != settled.Generation || current.Day != settled.Day || current.PerformanceIndex != settled.Index)
            { pendingTransition = false; return true; }
            bool transitioned = campaign.EndPerformance();
            if (transitioned) pendingTransition = false;
            return transitioned;
        }

        public bool TrySpend(long amount, string description)
        {
            if (!HasAuthority || model == null || ending || pendingTransition || !model.Spend(amount, description, campaign.State.Day)) return false;
            Publish();
            return true;
        }
        public bool TryGrantDiscoveryFunds(long amount)
        {
            if (!HasAuthority || model == null || campaign == null || ending || pendingTransition || !model.GrantIncome(amount, campaign.State.Day, "낡은 상자 발견 자금")) return false;
            Publish(); return true;
        }

        /// <summary>호스트가 이미 결제한 미수행 구매분만 같은 세대의 공동 자금에 반환한다.</summary>
        public bool TryRefundPurchase(long amount, int generation, string description)
        {
            if (!HasAuthority || model == null || campaign == null || generation != campaign.State.Generation
                || model.Generation != generation || !model.GrantIncome(amount, campaign.State.Day, description)) return false;
            Publish(); return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>디버그 전용 공동 자금 입금(판정 화면만). 참가자는 대기실 상점 요청으로 판정 화면에 맡긴다.</summary>
        public bool TryDebugGrant(long amount)
        {
            if (!HasAuthority || model == null || ending || pendingTransition || !model.DebugGrant(amount, campaign.State.Day)) return false;
            Publish();
            return true;
        }
#endif

        /// <summary>Dev 모드 호스트 전용. 현재 생존 목표에 반영되는 팀 공연 포인트를 지급한다.</summary>
        public bool TryDebugGrantPerformancePoints(long amount)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !HasAuthority || model == null || campaign == null
                || ending || pendingTransition || model.Generation != campaign.State.Generation
                || !model.DebugGrantPerformancePoints(amount)) return false;
            return Publish();
        }

        /// <summary>개발 시나리오의 단원별 부상·탈락·완주를 실제 호스트 캐릭터와 보상 정산에 반영한다.</summary>
        public bool TryDebugSettleScenario(IReadOnlyList<CurtainCall.Dev.DevScenarioActor> actors, out string reason)
        {
            reason = "공연 중인 호스트와 실제 참가자가 필요합니다.";
            if (!CurtainCall.Dev.DevMode.Enabled || !HasAuthority || campaign.State.Phase != CampaignPhase.Performance
                || actors == null || actors.Count == 0 || pendingTransition) return false;
            if (!BeginPerformance(Mathf.Max(1, campaign.State.Difficulty))) return false;
            var segment = state.Segments;
            var selected = new List<(CurtainCall.Dev.DevScenarioActor outcome, NetworkPlayer player, string id)>();
            var used = new HashSet<int>();
            foreach (var outcome in actors)
            {
                if (outcome == null || outcome.outcome == CurtainCall.Dev.DevActorOutcome.Unchanged) continue;
                reason = $"단원 {outcome.slot + 1}은 연결된 실제 캐릭터가 없습니다.";
                if (!used.Add(outcome.slot)) return false;
                NetworkPlayer player = null;
                string id = null;
                foreach (var person in segment)
                {
                    if (person.Slot != outcome.slot) continue;
                    player = FindPlayer(person.ClientId);
                    id = person.ParticipantId;
                    break;
                }
                if (player == null || !player.IsServer || id == null) return false;
                reason = $"단원 {outcome.slot + 1}은 현재 공연에서 조작할 수 있는 상태가 아닙니다.";
                if (player.State != PlayerState.Normal) return false;
                if (outcome.outcome is CurtainCall.Dev.DevActorOutcome.Injured or CurtainCall.Dev.DevActorOutcome.InjuredFinished)
                {
                    reason = $"단원 {outcome.slot + 1}의 부상 수가 이미 잃은 부위와 합쳐 네 곳 이상입니다. 부상 수를 줄이거나 탈락을 선택하세요.";
                    if (PlayerCondition.CountLimbs(player.LostParts) + outcome.injuryCount >= 4) return false;
                }
                selected.Add((outcome, player, id));
            }
            reason = "공연 결과에 적용할 실제 단원이 없습니다.";
            if (selected.Count == 0) return false;
            bool success = false;
            var judgements = new Dictionary<string, string>();
            // 이 행동의 결과를 모두 적용한 뒤 한 번에 정산한다.
            applyingScenarioOutcomes = true;
            try
            {
                foreach (var (outcome, player, id) in selected)
                {
                    if (outcome.outcome == CurtainCall.Dev.DevActorOutcome.Fallen)
                    {
                        if (!player.ServerKill(NetworkPlayer.DeathOrigin.Debug))
                        { reason = $"단원 {outcome.slot + 1}의 탈락 판정이 거절됐습니다."; return false; }
                        judgements[id] = "Fallen";
                        continue;
                    }
                    if (outcome.outcome is CurtainCall.Dev.DevActorOutcome.Injured or CurtainCall.Dev.DevActorOutcome.InjuredFinished)
                    {
                        if (player.ServerCut(outcome.injuryCount, "DevScenario") == BodyPart.None)
                        { reason = $"단원 {outcome.slot + 1}의 부상 판정이 거절됐습니다."; return false; }
                    }
                    bool finish = outcome.outcome is CurtainCall.Dev.DevActorOutcome.Finished or CurtainCall.Dev.DevActorOutcome.InjuredFinished;
                    if (finish) ObserveNetwork(); // Record same-frame injuries before completion freezes the score.
                    if (finish && !MarkArrived(id))
                    { reason = $"단원 {outcome.slot + 1}의 완주 판정이 거절됐습니다."; return false; }
                    success |= finish;
                    judgements[id] = finish ? "Arrived" : "Injured";
                }
            }
            finally { applyingScenarioOutcomes = false; }
            reason = "공연 정산을 시작하지 못했습니다.";
            bool done = FinishPerformance(success, "DevScenario", judgements);
            if (done) reason = "공연 정산 완료";
            return done;
        }

        public bool RestoreDevBalance(long amount)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !HasAuthority || model == null || amount < 0) return false;
            if (amount == 0) return true;
            if (model.Balance != 0 || !model.DebugGrant(amount, campaign.State.Day)) return false;
            return Publish();
        }

        internal void RestoreDevCheckpointParticipant(NetworkPlayer player)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !CanMutate() || dummyRoster || !SamePerformance()) return;
            if (model.RestoreDevCheckpointParticipant(ParticipantId(player.OwnerClientId))) Publish();
        }

        void ObserveNetwork()
        {
            if (dummyRoster || model == null || !model.IsOpen || session?.NetworkManager == null) return;
            var currentRules = ReadRules();
            foreach (var segment in model.Snapshot().Segments)
            {
                var player = FindPlayer(segment.ClientId);
                bool connected = ContainsClient(segment.ClientId);
                if (player != null)
                {
                    if (!observers.ContainsKey(player))
                    {
                        string id = segment.ParticipantId;
                        Action<PlayerState, PlayerState> handler = (_, next) => ObserveParticipant(id, (int)player.LostParts, IsDead(next), true, next == PlayerState.Arrived);
                        observers.Add(player, handler);
                        player.StateChanged += handler;
                    }
                    model.Observe(segment.ParticipantId, (int)player.LostParts, IsDead(player.State), connected, currentRules, player.State == PlayerState.Arrived);
                }
                else if (!connected)
                    model.Observe(segment.ParticipantId, PartsForCount(segment.LostCount), segment.Dead, false, currentRules);
            }
        }

        bool ContainsClient(ulong id)
        {
            foreach (ulong client in session.NetworkManager.ConnectedClientsIds) if (client == id) return true;
            return false;
        }
        string ParticipantId(ulong id) => $"{model.SessionId}:{id}";
        static NetworkPlayer FindPlayer(ulong id, bool requireStableAvatar = false)
        {
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned && player.OwnerClientId == id
                    && (!requireStableAvatar || CurtainCall.SpaceLink.CampaignPerformanceEntry.CanPlaceAvatar(player))) return player;
            return null;
        }
        static bool IsDead(PlayerState value) => value == PlayerState.Fallen || value == PlayerState.Retired;
        static int PartsForCount(int count) => (1 << count) - 1;

        bool Publish()
        {
            if (model == null) return false;
            RunStatistics.ReadLedger(model.Ledger);
            state = model.Snapshot();
            ledgerPage = state;
            UpdateResultFreeze();
            bool sent = campaign.IsOfflineRun || SendState(StateMessage, state);
            NotifyChanged();
            return sent;
        }

        bool SendState(string message, RewardSnapshot snapshot, ulong? target = null)
        {
            if (messaging == null || session == null || !session.IsHost) return false;
            var data = RewardStateData.From(snapshot);
            data.runStatistics = RunStatistics;
            if (snapshot.Latest?.Performance.Id == finalPosePerformance)
            { data.finalPosePerformance = finalPosePerformance; data.finalPoses = finalPoses; }
            if (gracePerformance != null && snapshot.IsOpen && snapshot.Performance?.Id == gracePerformance)
            {
                data.finishGracePerformance = gracePerformance;
                data.finishGraceRemaining = Mathf.Max(0f, graceEndsAt - Time.unscaledTime);
                data.finishGraceClients = new List<ulong>(graceClients).ToArray();
            }
            string json = JsonUtility.ToJson(data);
            int size = FastBufferWriter.GetWriteSize(json);
            if (size > MaxPayloadBytes) { Debug.LogError("[Reward] 공유 상태가 메시지 상한을 넘었습니다."); return false; }
            try
            {
                using var writer = new FastBufferWriter(size, Allocator.Temp);
                writer.WriteValueSafe(json);
                if (target.HasValue) messaging.SendNamedMessage(message, target.Value, writer, NetworkDelivery.ReliableFragmentedSequenced);
                else messaging.SendNamedMessageToAll(message, writer, NetworkDelivery.ReliableFragmentedSequenced);
                return true;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                return false;
            }
        }

        public void RequestSnapshot() => SendRequest(-1);
        public bool RequestLedgerPage(int start)
        {
            if (state == null || start < 0 || start > state.LedgerCount) return false;
            if (HasAuthority && model != null)
            {
                ledgerPage = model.Snapshot(start);
                NotifyChanged();
                return true;
            }
            return SendRequest(start);
        }
        bool SendRequest(int start)
        {
            if (messaging == null || session == null || session.ConnectionState != SessionConnectionState.Client) return false;
            string json = JsonUtility.ToJson(new RewardRequestData
            {
                session = state?.SessionId, generation = state?.Generation ?? 0, revision = state?.Revision ?? 0, ledgerStart = start
            });
            using var writer = new FastBufferWriter(FastBufferWriter.GetWriteSize(json), Allocator.Temp);
            writer.WriteValueSafe(json);
            messaging.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            return true;
        }
        void HandleRequest(ulong sender, FastBufferReader reader)
        {
            if (!HasAuthority || model == null || !ContainsClient(sender) || reader.Length > 1024) return;
            if (requestTimes.TryGetValue(sender, out float last) && Time.unscaledTime - last < .2f) return;
            requestTimes[sender] = Time.unscaledTime;
            try
            {
                reader.ReadValueSafe(out string json);
                var request = JsonUtility.FromJson<RewardRequestData>(json);
                if (request == null || request.ledgerStart < -1) return;
                if (request.ledgerStart >= 0)
                {
                    if (request.session != model.SessionId || request.generation != model.Generation
                        || request.revision != model.Revision || request.ledgerStart > model.Ledger.Count)
                    { SendState(StateMessage, model.Snapshot(), sender); return; }
                    SendState(PageMessage, model.Snapshot(request.ledgerStart), sender);
                }
                else SendState(StateMessage, model.Snapshot(), sender);
            }
            catch (Exception error) when (InvalidMessage(error)) { Debug.LogWarning("[Reward] 잘못된 상태 요청을 거절했습니다."); }
        }
        void HandleState(ulong sender, FastBufferReader reader) => ReadState(sender, reader, false);
        void HandlePage(ulong sender, FastBufferReader reader) => ReadState(sender, reader, true);
        void ReadState(ulong sender, FastBufferReader reader, bool page)
        {
            if (sender != NetworkManager.ServerClientId || session == null || session.IsHost || reader.Length > MaxPayloadBytes) return;
            try
            {
                reader.ReadValueSafe(out string json);
                var data = JsonUtility.FromJson<RewardStateData>(json);
                var next = data?.Read();
                if (next == null || next.SessionId == retiredSession) return;
                if (page)
                {
                    if (state == null || next.SessionId != state.SessionId || next.Generation != state.Generation
                        || next.Revision != state.Revision || next.Balance != state.Balance
                        || next.PerformancePoints != state.PerformancePoints || next.LedgerCount != state.LedgerCount) return;
                    ledgerPage = next;
                    NotifyChanged();
                    return;
                }
                if (!next.IsNewerThan(state)) return;
                data.runStatistics?.Validate(next.Generation);
                string previousId = state?.Latest?.Performance.Id;
                RunStatistics = data.runStatistics ?? new EscapeRunStatistics { generation = next.Generation };
                state = next;
                ledgerPage = next;
                ClearGrace();
                if (next.IsOpen && next.Performance != null && data.finishGracePerformance == next.Performance.Id
                    && float.IsFinite(data.finishGraceRemaining) && data.finishGraceRemaining >= 0f && data.finishGraceRemaining <= 600f)
                {
                    gracePerformance = data.finishGracePerformance;
                    graceEndsAt = Time.unscaledTime + data.finishGraceRemaining;
                    if (data.finishGraceClients != null && data.finishGraceClients.Length <= 64)
                        foreach (ulong client in data.finishGraceClients) graceClients.Add(client);
                }
                remoteFinalPoses.Clear();
                if (FreezesWorld(next.Latest) && data.finalPosePerformance == next.Latest.Performance.Id
                    && data.finalPoses != null && data.finalPoses.Length <= 64)
                    foreach (var entry in data.finalPoses)
                        if (entry != null && float.IsFinite(entry.position.x) && float.IsFinite(entry.position.y)
                            && float.IsFinite(entry.position.z) && float.IsFinite(entry.rotation.x)
                            && float.IsFinite(entry.rotation.y) && float.IsFinite(entry.rotation.z) && float.IsFinite(entry.rotation.w))
                            remoteFinalPoses[entry.client] = new Pose(entry.position, entry.rotation);
                UpdateResultFreeze();
                if (next.Latest != null && next.Latest.Performance.Id != previousId)
                {
                    receivedHistory.Add(next.Latest);
                    if (receivedHistory.Count > 10) receivedHistory.RemoveAt(0);
                    NotifyResult(next.Latest);
                }
                NotifyChanged();
            }
            catch (Exception error) when (InvalidMessage(error)) { Debug.LogWarning("[Reward] 잘못된 공유 상태를 거절했습니다."); }
        }
        static bool InvalidMessage(Exception error) => error is ArgumentException || error is OverflowException
            || error is InvalidOperationException || error is IndexOutOfRangeException || error is NullReferenceException;

        void NotifyChanged()
        {
            if (Changed == null) return;
            foreach (Action handler in Changed.GetInvocationList())
                try { handler(); } catch (Exception error) { Debug.LogException(error); }
        }
        void NotifyResult(PerformanceResult result)
        {
            if (ResultConfirmed == null) return;
            foreach (Action<PerformanceResult> handler in ResultConfirmed.GetInvocationList())
                try { handler(result); } catch (Exception error) { Debug.LogException(error); }
        }
        void ClearObservers()
        {
            foreach (var pair in observers) if (pair.Key != null) pair.Key.StateChanged -= pair.Value;
            observers.Clear();
        }
        void Clear()
        {
            ResumeResultTime();
            finalPosePerformance = null;
            finalPoses = null;
            retiredSession = state?.SessionId ?? retiredSession;
            ClearObservers();
            model = null;
            RunStatistics = new EscapeRunStatistics();
            state = ledgerPage = null;
            pendingTransition = false;
            rulesOverride = null;
            ClearGrace();
            receivedHistory.Clear();
            requestTimes.Clear();
            NotifyChanged();
        }
        void Unregister()
        {
            if (messaging == null) return;
            messaging.UnregisterNamedMessageHandler(StateMessage);
            messaging.UnregisterNamedMessageHandler(RequestMessage);
            messaging.UnregisterNamedMessageHandler(PageMessage);
            messaging.UnregisterNamedMessageHandler(ForfeitMessage);
            messaging = null;
        }
        void OnDestroy()
        {
            if (Instance != this) return;
            ResumeResultTime();
            Unregister();
            ClearObservers();
            if (campaign != null) { campaign.StepChanged -= HandleStep; campaign.Changed -= SyncCampaign; }
            if (session != null) session.ConnectionStateChanged -= HandleConnection;
            Instance = null;
        }
    }
}

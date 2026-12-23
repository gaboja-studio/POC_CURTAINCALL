using System;
using System.Collections.Generic;
using CurtainCall.Campaign;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Reward;
using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>
    /// 대기실 탐색 진행(Task-079 3단계). 런 동안 남는다(DontDestroyOnLoad, 씬 사본은 버림).
    /// - 판정은 공동 자금과 같은 판정 화면(<see cref="PerformanceRewards.HasAuthority"/>)이 한다. 참가자는 요청만 보내고 받은 상태를 그린다.
    /// - 부술 수 있는 벽(<see cref="BreakableWall"/>): F 한 번이 한 번 내려치기. 맞는 도구를 손에 들어야 하고, 타격은 팀 모두에게 같게 쌓이며
    ///   손을 떼도 남는다. 필요한 수에 닿으면 열리고, 그때 연 사람의 도구 사용 횟수를 1 줄인다(item-durability.md).
    /// - 탐색 발견품(<see cref="FoundItemSpot"/>): 세대마다 한 번 바닥 기물로 놓는다(공통 기물 소지 <see cref="PropCarry"/>).
    /// - 세대 교체 때 비운다.
    /// </summary>
    public sealed class ExplorationState : MonoBehaviour
    {
        const int SyncRequest = 0, HitRequest = 1, DebugOpenRequest = 2, SeenRequest = 3;
        /// <summary>참가자 화면에서만 알 수 있는 "봤다" 기록(시선 연출)의 키 접두어. 이 접두어만 요청으로 기록할 수 있다.</summary>
        public const string SeenPrefix = "seen:";
        const float MinHitGap = .08f;

        public static ExplorationState Instance { get; private set; }

        /// <summary>진행이 바뀌었다(받은 상태 포함).</summary>
        public event Action Changed;
        public static event Action<string, string, int, Vector3> RewardDropped;
        public static event Action<ulong, IExplorationTarget, bool, bool, int, string> TelemetryAttempted;

        /// <summary>내 요청의 결과 문구.</summary>
        public event Action<string> RequestAnswered;

        public string LastMessage { get; private set; } = "";
        /// <summary>마지막 결과에서 도구를 다 썼는지. 문구는 사용자가 고칠 수 있어 문구 대신 이 값으로 판정한다.</summary>
        public bool LastUsedUp { get; private set; }
        /// <summary>마지막 결과에서 다 써서 파괴된 기물 이름(없으면 "").</summary>
        public string LastUsedUpItem { get; private set; } = "";
        public static string WrongCode => WaitingRoomText.Get("explore.wrong-code", "비밀번호가 다릅니다.");
        /// <summary>마지막 결과에 딸린 도구 상태 문구("남은 n회", 없으면 ""). 결과 문구와 따로 오른쪽 아래 패널에 띄운다(2026-11-14 사용자).</summary>
        public string LastNote { get; private set; } = "";
        /// <summary>마지막 결과가 치는 중의 진행 문구(n/전체)인지. F 안내에 이미 나오므로 가이드 패널에는 띄우지 않는다.</summary>
        public bool LastWasProgress { get; private set; }
        string answerNote = ""; bool answerProgress;
        bool answerUsedUp;
        string answerUsedUpItem = "";

        public bool HasAuthority
        {
            get
            {
                var rewards = PerformanceRewards.Instance;
                return rewards != null && rewards.HasAuthority;
            }
        }

        public bool CanReachLocal(IShopTarget target)
        { var body = FindBody(channel.LocalClientId); return PlayerInteraction.CanInteract(body) && PlayerInteraction.RestrictReach(target.Reach(body.position, body), body) >= 0f; }
        public Vector3? LocalFeet { get { var body = FindBody(channel.LocalClientId); return body != null ? body.position : null; } }

        public int Hits(string target) => book.Hits(target);
        public bool IsOpen(string target) => book.IsOpen(target);

        /// <summary>이번 런에서 누구든 탈출로 입구(B1_EscapeEntrance)에 들어갔다는 기록 키.</summary>
        public const string EscapeEntranceVisit = "visit:B1_EscapeEntrance";
        /// <summary>이번 런에서 누구든 그 장소에 들어갔는지(팀 공유, 세대 교체 때 비움).</summary>
        public bool HasVisited(string place) => book.IsOpen(place);
        /// <summary>판정 화면 전용: 장소 방문을 기록하고 모두에게 알린다. 이미 기록됐으면 아무것도 하지 않는다.</summary>
        public void MarkVisited(string place)
        {
            if (!HasAuthority || string.IsNullOrEmpty(place) || book.IsOpen(place)) return;
            book.Attempt(place, true, out _, out _);
            Debug.Log($"[Exploration] 방문 기록: {place}");
            Publish();
        }

        /// <summary>내 화면에서 본 것(시선 판정)을 판정 화면에 기록해 달라고 한다. 키는 <see cref="SeenPrefix"/>로 시작해야 한다.</summary>
        public void RequestSeen(string place)
        {
            if (string.IsNullOrEmpty(place) || !place.StartsWith(SeenPrefix) || book.IsOpen(place)) return;
            if (HasAuthority) MarkVisited(place);
            else channel.Request(JsonUtility.ToJson(new RequestData { kind = SeenRequest, target = place }));
        }

        readonly ExplorationBook book = new();
        readonly ExplorationCooperation cooperation = new();
        readonly Dictionary<ulong, float> lastHit = new();
        readonly HashSet<string> seeded = new();
        readonly HashSet<string> warnedDrops = new();
        readonly System.Random rng = new();
        ShopChannel channel;
        int seenGeneration;
        float generationSince;

        public sealed class DevSnapshot
        {
            internal string[] Targets, Opened, Seeded;
            internal int[] Hits;
        }

        public DevSnapshot CaptureDevSnapshot()
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !HasAuthority) return null;
            var state = StateData.From(book);
            return new DevSnapshot { Targets = state.targets, Hits = state.hits, Opened = state.opened, Seeded = new List<string>(seeded).ToArray() };
        }

        public void RestoreDevSnapshot(DevSnapshot snapshot, int generation)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !HasAuthority || snapshot == null) return;
            book.Load(snapshot.Targets, snapshot.Hits, snapshot.Opened);
            cooperation.Clear(); lastHit.Clear(); seeded.Clear();
            foreach (var key in snapshot.Seeded) seeded.Add(key);
            warnedDrops.Clear(); seenGeneration = generation; generationSince = Time.unscaledTime;
            Publish();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
            else Debug.LogWarning("[Exploration] 탐색 진행은 씬 최상위 오브젝트에 둬야 장소 전환 뒤에도 남습니다.", this);
            channel = new ShopChannel("CurtainCall.WaitingRoom.Exploration", HandleRequest, HandleState, HandleResult, HandleReset,
                () => channel.Request(JsonUtility.ToJson(new RequestData { kind = SyncRequest })));
        }

        void OnDestroy()
        {
            channel?.Dispose();
            if (Instance == this) Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Update()
        {
            channel.Update();
            if (!HasAuthority) return;
            WatchGeneration();
            SeedFoundItems();
            DeliverRewards();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>디버그 전용: 조건 없이 탐색 대상을 연 것으로 만든다(예: 로비 디버그 탈출로 열쇠). 판정 화면(호스트)이 처리한다.</summary>
        public void RequestDebugOpen(string target)
        {
            if (HasAuthority) DebugOpen(target, channel.LocalClientId);
            else channel.Request(JsonUtility.ToJson(new RequestData { kind = DebugOpenRequest, target = target }));
        }

        void DebugOpen(string target, ulong player)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || string.IsNullOrEmpty(target) || book.IsOpen(target)) return;
            if (ExplorationGate.IsKeyTarget(target))
            {
                var result = ReceiveKey(player, target, out _);
                if (!result.ok) { Answer(player, result); return; }
            }
            book.Attempt(target, true, out _, out _);
            Debug.Log($"[Exploration] 디버그로 {target} 열림");
            DeliverRewards();
            Publish();
        }
#endif

        /// <summary>F: 이 탐색 대상에 손에 든 도구를 한 번 쓴다.</summary>
        public void RequestUse(string target) => RequestCode(target, null);

        public void RequestCode(string target, string password)
        {
            if (HasAuthority) Answer(channel.LocalClientId, Use(channel.LocalClientId, target, password));
            else if (!channel.Request(JsonUtility.ToJson(new RequestData { kind = HitRequest, target = target, password = password })))
                Answer(channel.LocalClientId, (false, WaitingRoomText.Get("explore.offline", "접속 중이 아니라 내려칠 수 없습니다.")));
        }

        // ---- 판정 ----

        (bool ok, string text) ReceiveKey(ulong player, string target, out string reason)
        {
            if (!ExplorationKeys.Enabled) { reason = "KEY_DISABLED"; return (false, "열쇠를 사용할 수 없습니다."); }
            var carry = PropCarry.Instance;
            if (carry == null) { reason = "CARRY_UNAVAILABLE"; return (false, "기물 소지를 준비 중입니다."); }
            var item = ItemCatalog.NewProduct(ExplorationKeys.Uid(target, seenGeneration), ExplorationKeys.ItemId(target), ExplorationKeys.Name(target));
            if (carry.Exists(item.Uid)) { reason = "KEY_ALREADY_RECEIVED"; return (false, "이미 획득한 열쇠입니다."); }
            var refusal = carry.Receive(player, item);
            reason = refusal == CarryRefusal.None ? null : refusal == CarryRefusal.HandsFull ? "HANDS_FULL" : "CARRY_REFUSED";
            return refusal == CarryRefusal.None ? (true, item.Name + " 획득") : (false, PropCarry.Explain(refusal));
        }

        // 판정 화면: 탐색 대상에 손에 든 도구를 한 번 쓴다(벽 내려치기·자물쇠 따기·판자 뜯기·UV 비추기 공통).
        (bool, string) Use(ulong player, string targetId, string password = null)
        {
            var target = ExplorationTargets.Find(targetId);
            var result = UseCore(player, targetId, password, target);
            TelemetryAttempted?.Invoke(player, target, result.ok, book.IsOpen(targetId), book.Hits(targetId), result.reason);
            return (result.ok, result.text);
        }

        (bool ok, string text, string reason) UseCore(ulong player, string targetId, string password, IExplorationTarget target)
        {
            if (ExplorationTargets.ToolsBlocked && !string.IsNullOrEmpty(target?.ToolId))
                return (false, "공연 중에는 탐색 도구를 사용할 수 없습니다.", "PERFORMANCE_TOOL_LOCK");
            if (!ExplorationKeys.Enabled && ExplorationGate.IsKeyTarget(targetId))
                return (false, "열쇠를 사용할 수 없습니다.", "KEY_DISABLED");
            if (!PlayerInteraction.CanInteract(player))
                return (false, WaitingRoomText.Get("explore.not-alive", "살아 있는 사람만 상호작용할 수 있습니다."), "NOT_ALIVE");
            // 첫 공연 전에는 클라이언트의 F 입력뿐 아니라 호스트의 탐색 판정도 잠근다.
            if (WaitingRoomRehearsal.IsPreTutorialRestricted)
                return (false, WaitingRoomText.Get("explore.locked-before-tutorial", "첫 공연을 마친 뒤 대기실 안내에서 이용할 수 있습니다."), "PRE_TUTORIAL_LOCK");
            if (target == null) return (false, WaitingRoomText.Get("explore.no-target", "대상을 찾지 못했습니다."), "UNKNOWN_TARGET");
            if (target is ExplorationGate pointsGate && !pointsGate.MeetsPerformancePoints)
                return (false, pointsGate.PerformancePointsHint, "PERFORMANCE_POINTS_REQUIRED");
            if (target is ExplorationGate powerSocket && powerSocket.IsSocket) return UseSocket(player, targetId, powerSocket);
            if (book.IsOpen(targetId)) return (false, WaitingRoomText.Get("explore.already-open", "이미 열렸습니다."), "ALREADY_OPEN");
            var body = FindBody(player);
            if (body == null || (target is UvMark ? target.Reach(body.position, body) : CurtainCall.Player.PlayerInteraction.RestrictReach(target.Reach(body.position, body), body)) < 0f)
                return (false, WaitingRoomText.Get("explore.too-far", "너무 멉니다."), body == null ? "ACTOR_UNAVAILABLE" : "OUT_OF_REACH");
            var carry = PropCarry.Instance;
            var tool = carry != null ? carry.InHand(player) : default;
            bool needsTool = !string.IsNullOrEmpty(target.ToolId);
            // 장비(UV 등)는 어느 슬롯에 있든 자동 적용된다. 도구는 손에 든(선택한) 것만.
            if (needsTool && ItemCatalog.Get(target.ToolId)?.kind == ItemKind.Equipment && carry != null)
                foreach (var held in carry.Held(player)) if (held.ItemId == target.ToolId) { tool = held; break; }
            // 맨몸 겸용 대상(벽·상자·판자 등)은 도구가 없거나 다 쓴 도구를 들고 있으면 맨몸으로 친다.
            var bare = target as IBareHandTarget;
            bool strike = bare != null && bare.AllowsBareHands;
            if (strike && needsTool && (tool.Uid == 0 || tool.ItemId != target.ToolId || tool.Uses == 0)) needsTool = false;
            if (needsTool && (tool.Uid == 0 || tool.ItemId != target.ToolId)) return (false, WaitingRoomText.Format("explore.need-tool", "{hint}", ("hint", ExplorationTargets.Hint(target))), "REQUIRED_TOOL_MISSING");
            if (needsTool && tool.Uses == 0) return (false, PropCarry.Explain(CarryRefusal.UsedUp), "TOOL_DEPLETED");
            float now = Time.unscaledTime;
            if (lastHit.TryGetValue(player, out float last) && now - last < MinHitGap) return (false, "", "RATE_LIMITED");
            lastHit[player] = now;
            if (target is ExplorationGate gate)
            {
                if (!gate.ConditionsMet) return (false, WaitingRoomText.Get("explore.conditions", "선행 조건을 충족해야 합니다."), "PREREQUISITE_UNMET");
                if (gate.UsesKey && !gate.AcceptsKey(tool)) return (false, "맞는 열쇠를 슬롯에서 선택해야 합니다.", "WRONG_KEY");
                if (gate.NeedsPassword && !gate.MatchesPassword(password)) return (false, WrongCode, "WRONG_CODE");
                // 열쇠 구멍이 있는 문은 두 사람이 서로 다른 구멍에서 눌러야 한다.
                int slot = gate.HasKeySlots ? gate.SlotAt(body.position, body) : -1;
                if (gate.NeedsPartner && !cooperation.Press(targetId, player, Time.unscaledTimeAsDouble, gate.CooperationWindow,
                    id => {
                        if (!PlayerInteraction.CanInteract(id)) return false;
                        var other = FindBody(id);
                        if (other == null || CurtainCall.Player.PlayerInteraction.RestrictReach(gate.Reach(other.position, other), other) < 0f) return false;
                        if (gate.HasKeySlots && id != player && gate.SlotAt(other.position, other) == slot) return false;
                        var held = carry != null ? carry.InHand(id) : default;
                        if (gate.UsesKey && (!gate.AcceptsKey(held) || (id != player && held.ItemId == tool.ItemId))) return false;
                        return !needsTool || (held.Uid != 0 && held.ItemId == target.ToolId && held.Uses != 0);
                    }))
                    return (false, gate.HasKeySlots ? WaitingRoomText.Get("explore.partner-slot", "다른 한 명이 반대쪽 열쇠 구멍에서 함께 F를 눌러야 합니다.")
                        : WaitingRoomText.Get("explore.partner", "다른 한 명도 가까이에서 F를 눌러야 합니다."), "PARTNER_REQUIRED");
            }


            ExplorationRefusal refusal; int count; bool openedNow; string text;
            if (strike)
            {
                // 맨몸·도구 비율 합산(CC-255). 진행은 단위로 기록하고, 문구는 친 방식 기준 타격 수로 보여 준다.
                int total = StrikeProgress.Total(bare.BareHits, bare.ToolHits);
                refusal = book.Strike(targetId, StrikeProgress.Step(bare.BareHits, bare.ToolHits, needsTool), total, out count, out openedNow);
                if (refusal != ExplorationRefusal.None) return (false, WaitingRoomText.Get("explore.no-more", "더 쓸 수 없습니다."), "BOOK_REFUSED");
                // 맨몸은 게이지로만 진행을 보여 주므로(2026-11-13 사용자) 부서지기 전에는 횟수 문구를 보내지 않는다.
                text = !needsTool && !openedNow ? "" : bare.DescribeStrike(openedNow, StrikeProgress.Done(count, bare.BareHits, bare.ToolHits, needsTool),
                    needsTool ? bare.ToolHits : bare.BareHits, needsTool);
            }
            else
            {
                int attempt = book.Hits(targetId) + 1;
                bool success = target.Resolve(attempt, rng);
                if (success && target is ExplorationGate pickup && pickup.IsKeyPickup)
                {
                    var result = ReceiveKey(player, targetId, out var keyReason);
                    if (!result.ok) return (false, result.text, keyReason); // Full inventory must leave the key available in the world.
                }
                refusal = book.Attempt(targetId, success, out count, out openedNow);
                if (refusal != ExplorationRefusal.None) return (false, WaitingRoomText.Get("explore.no-more", "더 쓸 수 없습니다."), "BOOK_REFUSED");
                text = target.Describe(openedNow, count);
            }
            if (openedNow)
            {
                // 대상이 열리거나 파괴되거나 새로 발견된 때에만 도구를 한 번 쓴다.
                if (needsTool)
                {
                    var consumed = carry.UseItem(player, tool.Uid, out var after, out bool gone);
                    if (consumed == CarryRefusal.None) CurtainCall.Telemetry.Pipeline.TelemetryRuntime.Instance?.EmitFor(body.GetComponentInParent<CurtainCall.Network.PlayerSync.NetworkPlayer>(), "EXPLORATION_TOOL", new(){["itemType"]=tool.ItemId,["uid"]=tool.Uid,["targetId"]=targetId,["state"]="USED",["usesBefore"]=tool.Uses,["usesAfter"]=gone?0:after.Uses,["objectPosition"]=target is Component component ? CurtainCall.Telemetry.Pipeline.DetailLogIds.Position(component.transform.position) : null}, "HOST");
                    string item = ItemCatalog.DisplayName(after);
                    // 남은 횟수는 결과 문구에 붙이지 않고 따로 보낸다(오른쪽 아래 패널). 다 쓴 경우는 기물 파괴 알림이 알린다.
                    answerNote = consumed != CarryRefusal.None || gone || after.Uses < 0 ? "" : WaitingRoomText.Format("explore.uses-left", "{item} 남은 횟수 {n}회", ("item", item), ("n", after.Uses));
                    answerUsedUp = gone; answerUsedUpItem = gone ? item : "";
                }
                Debug.Log($"[Exploration] {targetId} 열림({count}번째) — {WaitingRoomShop.PlayerLabel(player)}");
            }
            DeliverRewards();
            Publish();
            answerProgress = strike && !openedNow;
            return (true, text, openedNow ? "OPENED" : "HIT_REGISTERED");
        }

        // 동력 소켓(2026-11-13 사용자): 배터리를 꽂으면 열리고, 꽂힌 배터리를 빼면 닫힌다. 배터리는 닳지 않는다.
        // 꽂을 때 손에서 사라지고(소켓 속으로), 뺄 때 같은 배터리가 손으로 돌아온다.
        readonly Dictionary<string, int> socketBattery = new();
        readonly Dictionary<string, string> socketItem = new();
        /// <summary>소켓에 기본 도구가 아닌 같은 계열 기물(낡은 비디오 테이프1·2)이 들어 있다는 공유 기록 키.</summary>
        public static string SocketContent(string targetId, string itemId) => targetId + "@" + itemId;
        (bool ok, string text, string reason) UseSocket(ulong player, string targetId, ExplorationGate gate)
        {
            var body = FindBody(player);
            if (body == null || CurtainCall.Player.PlayerInteraction.RestrictReach(gate.Reach(body.position, body), body) < 0f)
                return (false, WaitingRoomText.Get("explore.too-far", "너무 멉니다."), body == null ? "ACTOR_UNAVAILABLE" : "OUT_OF_REACH");
            if (!gate.ConditionsMet) return (false, WaitingRoomText.Get("explore.conditions", "선행 조건을 충족해야 합니다."), "PREREQUISITE_UNMET");
            var carry = PropCarry.Instance;
            if (carry == null) return (false, "기물 소지를 준비 중입니다.", "CARRY_UNAVAILABLE");
            float now = Time.unscaledTime;
            if (lastHit.TryGetValue(player, out float last) && now - last < MinHitGap) return (false, "", "RATE_LIMITED");
            lastHit[player] = now;
            string toolName = gate.ToolName;
            if (!book.IsOpen(targetId))
            {
                var tool = carry.InHand(player);
                if (tool.Uid == 0 || !ItemUses.ToolMatches(gate.ToolId, tool.ItemId)) return (false, WaitingRoomText.Format("explore.need-tool", "{hint}", ("hint", ExplorationTargets.Hint(gate))), "REQUIRED_TOOL_MISSING");
                if (carry.UseItem(player, tool.Uid, out _, out bool gone) != CarryRefusal.None || !gone) return (false, PropCarry.Explain(CarryRefusal.NotFound), "CARRY_REFUSED");
                socketBattery[targetId] = tool.Uid;
                // 어떤 테이프가 들어 있는지 모두에게 알린다(TV가 테이프마다 다른 영상을 튼다). 꺼낼 때 같은 테이프를 돌려준다.
                socketItem[targetId] = tool.ItemId;
                if (tool.ItemId != gate.ToolId) book.Attempt(SocketContent(targetId, tool.ItemId), true, out _, out _);
                toolName = ItemCatalog.Get(tool.ItemId)?.displayName ?? toolName;
                book.Attempt(targetId, true, out _, out _);
                Debug.Log($"[Exploration] {targetId} 배터리 꽂음 — {WaitingRoomShop.PlayerLabel(player)}");
                DeliverRewards(); Publish();
                return (true, WaitingRoomText.Format(WaitingRoomText.Has("target." + targetId + ".in") ? "target." + targetId + ".in" : "explore.socket-in", "{tool:을} 꽂았습니다. 다시 F를 누르면 빼서 다른 곳에 쓸 수 있습니다.", ("tool", toolName)), "OPENED");
            }
            var refusal = carry.CanReceive(player);
            if (refusal != CarryRefusal.None) return (false, PropCarry.Explain(refusal), "HANDS_FULL");
            int uid = socketBattery.TryGetValue(targetId, out int kept) ? kept : 900000 + Mathf.Abs(targetId.GetHashCode() % 90000);
            string inside = socketItem.TryGetValue(targetId, out var keptItem) ? keptItem : gate.ToolId;
            toolName = ItemCatalog.Get(inside)?.displayName ?? toolName;
            refusal = carry.Receive(player, ItemCatalog.NewProduct(uid, inside, toolName));
            if (refusal != CarryRefusal.None) return (false, PropCarry.Explain(refusal), "CARRY_REFUSED");
            socketBattery.Remove(targetId); socketItem.Remove(targetId);
            book.Close(SocketContent(targetId, inside));
            book.Close(targetId);
            Debug.Log($"[Exploration] {targetId} 배터리 뺌 — {WaitingRoomShop.PlayerLabel(player)}");
            Publish();
            return (true, WaitingRoomText.Format(WaitingRoomText.Has("target." + targetId + ".out") ? "target." + targetId + ".out" : "explore.socket-out", "{tool:을} 뺐습니다.", ("tool", toolName)), "CLOSED");
        }

        void WatchGeneration()
        {
            var run = CampaignRun.Instance;
            if (run == null) return;
            int generation = run.State.Generation;
            if (generation != seenGeneration)
            {
                if (seenGeneration > 0)
                {
                    var kept = new List<string>();
                    foreach (var id in keptAcrossGenerations) if (book.IsOpen(id)) kept.Add(id);
                    book.Clear();
                    foreach (var id in kept) book.Attempt(id, true, out _, out _);
                    cooperation.Clear();
                    lastHit.Clear();
                    Debug.Log($"[Exploration] 세대 교체 {seenGeneration} → {generation}: 탐색 진행을 비웠습니다.");
                    Publish();
                }
                seeded.Clear();
                warnedDrops.Clear();
                seenGeneration = generation;
                generationSince = Time.unscaledTime;
            }
        }

        // 세대마다 한 번, 대기실이 열려 있을 때 발견품을 바닥에 놓는다. 기물 소지가 세대 교체를 먼저 정리하도록 잠깐 기다린다.
        void SeedFoundItems()
        {
            var carry = PropCarry.Instance;
            if (carry == null || seenGeneration <= 0 || !FloorPropsView.Active || Time.unscaledTime - generationSince < .5f) return;
            foreach (var spot in FoundItemSpot.All)
            {
                if (spot == null || !spot.CanSeed || seeded.Contains(spot.SpotId)) continue;
                var item = spot.MakeItem(seenGeneration);
                var refusal = carry.Exists(item.Uid) ? CarryRefusal.None : carry.PlaceFound(item, spot.FloorPoint);
                if (refusal == CarryRefusal.None) seeded.Add(spot.SpotId);
            }
        }

        // 열린 보상은 기물 시스템이 준비될 때까지 재시도. 지급 완료 표식도 같은 스냅샷에 저장한다.
        // 기물이 나중에 소모되어 Exists가 false가 되어도 재지급하지 않는다.
        void DeliverRewards()
        {
            var carry = PropCarry.Instance;
            if (!HasAuthority || carry == null || seenGeneration <= 0 || !FloorPropsView.Active
                || Time.unscaledTime - generationSince < .5f) return;
            bool changed = false;
            foreach (var target in ExplorationTargets.All)
            {
                if (!book.IsOpen(target.TargetId)) continue;
                var component = target as Component;
                var drops = component != null ? component.GetComponent<ExplorationDrops>() : null;
                if (drops != null)
                {
                    if (drops.Pending) continue;
                    if (!drops.TryValidate(out var error))
                    {
                        if (warnedDrops.Add(target.TargetId)) Debug.LogWarning("[Exploration] " + target.TargetId + ": " + error);
                        continue;
                    }
                    int chosen = -2;
                    if (drops.exclusiveWeighted) {
                        string prefix = "loot-choice:" + target.TargetId + ":";
                        for (int n = -1; n < drops.entries.Length; n++) if (book.IsOpen(prefix + n)) { chosen = n; break; }
                        if (chosen == -2) { chosen = drops.Choose(rng.Next(100)); book.Attempt(prefix + chosen, true, out _, out _); changed = true; }
                    }
                    if (drops.entries != null) for (int i = 0; i < drops.entries.Length; i++)
                    {
                        if (drops.exclusiveWeighted && i != chosen) continue;
                        var entry = drops.entries[i];
                        if (entry != null) Deliver(target, i, entry.itemId, entry.uidOffset,
                            entry.point != null ? entry.point.position : target.RewardPoint);
                    }
                }
                else Deliver(target, 0, target.RewardItemId, target.RewardUidOffset, target.RewardPoint);
            }
            if (changed) Publish();

            void Deliver(IExplorationTarget owner, int index, string itemId, int offset, Vector3 at)
            {
                string receipt = "reward:" + owner.TargetId + ":" + index;
                if (book.IsOpen(receipt) || string.IsNullOrEmpty(itemId) || offset < 1 || offset > 99) return;
                if (!UniqueOffset(owner, index, offset))
                {
                    if (warnedDrops.Add(owner.TargetId + ":uid:" + offset))
                        Debug.LogWarning("[Exploration] " + owner.TargetId + ": 다른 발견품/보상과 드랍 UID가 겹칩니다. 지급을 보류합니다.");
                    return;
                }
                var item = new PropItem(ItemUses.FoundUidBase + seenGeneration * 100 + offset, itemId,
                    ExplorationDrops.IsToken(itemId) ? $"공연 토큰 (자금 {ExplorationDrops.TokenFunds(itemId)}원)" : ItemCatalog.Get(itemId)?.displayName ?? itemId, ItemCatalog.FoundUses(itemId));
                bool newlyPlaced = !carry.Exists(item.Uid);
                if (newlyPlaced && carry.PlaceFound(item, at) != CarryRefusal.None) return;
                book.Attempt(receipt, true, out _, out _);
                if (newlyPlaced) RewardDropped?.Invoke(owner.TargetId, itemId, item.Uid, at);
                changed = true;
            }
        }

        // 현재 등록된 대상 전체(아직 열리지 않은 대상 포함)의 UID를 예약한다.
        // 충돌을 이미 지급한 것으로 처리하지 않으므로 설정 수정 뒤 재시도할 수 있다.
        bool UniqueOffset(IExplorationTarget owner, int index, int offset)
        {
            int uid = ItemUses.FoundUidBase + seenGeneration * 100 + offset;
            foreach (var spot in FoundItemSpot.All) if (spot != null && spot.MakeItem(seenGeneration).Uid == uid) return false;
            foreach (var target in ExplorationTargets.All)
            {
                var component = target as Component;
                var drops = component != null ? component.GetComponent<ExplorationDrops>() : null;
                if (drops != null)
                {
                    if (drops.Pending || drops.entries == null) continue;
                    for (int i = 0; i < drops.entries.Length; i++)
                    {
                        var entry = drops.entries[i];
                        if (entry != null && !string.IsNullOrEmpty(entry.itemId) && entry.uidOffset == offset
                            && !(ReferenceEquals(target, owner) && (i == index || drops.exclusiveWeighted))) return false;
                    }
                }
                else if (!string.IsNullOrEmpty(target.RewardItemId) && target.RewardUidOffset == offset
                    && !(ReferenceEquals(target, owner) && index == 0)) return false;
            }
            return true;
        }

        static Transform FindBody(ulong clientId)
        {
            foreach (var player in NetworkPlayer.All)
                if (player.IsSpawned && player.OwnerClientId == clientId) return player.transform;
            if (NetworkPlayer.All.Count > 0) return null;
            var reader = CurtainCall.Player.OfflineLocalPlayer.Reader; // 접속하지 않은 씬 확인
            return reader != null ? reader.transform : null;
        }

        void Answer(ulong target, (bool ok, string text) result)
        {
            bool usedUp = answerUsedUp; string usedUpItem = answerUsedUpItem; answerUsedUp = false; answerUsedUpItem = "";
            string note = answerNote; bool progress = answerProgress; answerNote = ""; answerProgress = false;
            if (string.IsNullOrEmpty(result.text)) return;
            if (target == channel.LocalClientId || !channel.IsHost)
            {
                LastMessage = result.text; LastUsedUp = usedUp; LastUsedUpItem = usedUpItem; LastNote = note; LastWasProgress = progress;
                RequestAnswered?.Invoke(LastMessage);
                return;
            }
            channel.SendResult(target, JsonUtility.ToJson(new ResultData { ok = result.ok, text = result.text, usedUp = usedUp, usedUpItem = usedUpItem, note = note, progress = progress }));
        }

        /// <summary>
        /// 참가자 화면이 판정 화면의 상태를 한 번이라도 받았는가(판정 화면은 늘 참). 연출처럼 "방금 바뀜"을 보고 재생하는 쪽은
        /// 이 값이 참이 된 뒤의 변화만 본다. 그래야 늦게 들어온 사람에게 이미 끝난 연출이 다시 나오지 않는다(2026-11-14 사용자: 동기화).
        /// </summary>
        public bool StateReady => HasAuthority || receivedState;
        bool receivedState;

        /// <summary>세대가 바뀌어 탐색 진행을 비워도 남겨 둘 기록(한 번만 나오는 연출의 재생 여부 등). 새 게임(런 초기화) 때는 함께 지워진다.</summary>
        static readonly HashSet<string> keptAcrossGenerations = new();
        public static void KeepAcrossGenerations(params string[] ids) { foreach (var id in ids) if (!string.IsNullOrEmpty(id)) keptAcrossGenerations.Add(id); }

        void Publish()
        {
            channel.SendState(JsonUtility.ToJson(StateData.From(book)));
            Changed?.Invoke();
        }

        // ---- 메시지 ----

        void HandleRequest(ulong sender, string json)
        {
            if (!HasAuthority) return;
            var request = JsonUtility.FromJson<RequestData>(json);
            if (request == null) return;
            if (request.kind == SyncRequest) channel.SendState(JsonUtility.ToJson(StateData.From(book)), sender);
            else if (request.kind == HitRequest) Answer(sender, Use(sender, request.target, request.password));
            else if (request.kind == SeenRequest && request.target != null && request.target.StartsWith(SeenPrefix)) MarkVisited(request.target);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            else if (request.kind == DebugOpenRequest) DebugOpen(request.target, sender);
#endif
        }

        void HandleState(string json)
        {
            if (HasAuthority) return;
            var state = JsonUtility.FromJson<StateData>(json);
            if (state == null) return;
            book.Load(state.targets, state.hits, state.opened);
            receivedState = true;
            Changed?.Invoke();
        }

        void HandleResult(string json)
        {
            var result = JsonUtility.FromJson<ResultData>(json);
            if (result == null) return;
            LastMessage = result.text; LastUsedUp = result.usedUp; LastUsedUpItem = result.usedUpItem ?? ""; LastNote = result.note ?? ""; LastWasProgress = result.progress;
            RequestAnswered?.Invoke(LastMessage);
        }

        void HandleReset()
        {
            book.Clear();
            cooperation.Clear();
            seeded.Clear();
            warnedDrops.Clear();
            lastHit.Clear();
            seenGeneration = 0; receivedState = false;
            LastMessage = "";
            Changed?.Invoke();
        }

        [Serializable] sealed class RequestData { public int kind; public string target; public string password; }
        [Serializable] sealed class ResultData { public bool ok; public string text; public bool usedUp; public string usedUpItem; public string note; public bool progress; }

        [Serializable]
        sealed class StateData
        {
            public string[] targets;
            public int[] hits;
            public string[] opened;

            public static StateData From(ExplorationBook book)
            {
                var t = new List<string>(book.Targets);
                var h = new int[t.Count];
                for (int i = 0; i < t.Count; i++) h[i] = book.Hits(t[i]);
                return new StateData { targets = t.ToArray(), hits = h, opened = new List<string>(book.Opened).ToArray() };
            }
        }
    }
}

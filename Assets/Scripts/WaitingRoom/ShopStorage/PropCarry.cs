using System;
using System.Collections.Generic;
using CurtainCall.Campaign;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Reward;
using CurtainCall.Survival;
using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>
    /// 기물 소지의 공개 진입점: 손에 든 기물·바닥 기물. 판정은 상점과 같은 화면(호스트 또는 오프라인 런)이 한다.
    /// - 한도: 공용 <see cref="SurvivalRules.ItemSlots"/>(공통 세팅 · 기물 소지: 팔 개수와 무관하게 기본 2칸).
    /// - T(기물 내려놓기 키): 선택한 기물을 발밑에 내려놓는다(2026-11-16 F 길게에서 분리). 바닥 기물은 누구나 F로 줍는다(<see cref="FloorPropsView"/>).
    /// - 신체 손상으로 소지 한도가 줄거나 기물이 떨어지지 않는다. 공통 세팅의 한도 자체가 줄면 초과분을 내려놓는다. 사망 중·공연 중에는 떨어뜨리지 않는다(공연 사망·잡힘에도 기물 유지).
    /// - ④ 소품실: 바닥 기물은 런 동안 개수 제한 없이 남는다. 물려줄 선반 4칸(<see cref="HandoverShelfView"/>)에 올린 기물만 세대 교체 뒤에도 남는다.
    /// - 세대 교체(런 실패) 때 선반만 남기고 손·바닥 기물을 비운다(게임 흐름 기획 5-5·6-2). 방이 바뀌면 선반까지 비운다.
    /// 런 동안 남도록 씬이 바뀌어도 유지된다(DontDestroyOnLoad, 씬 최상위에 둔다). 표시·HUD·한도 초과 떨어뜨리기는 대기실 씬이 열려 있을 때만 한다.
    /// 탈출로 리타이어 때 소실은 이 범위 밖이다.
    /// </summary>
    public sealed partial class PropCarry : MonoBehaviour
    {
        const int SyncRequest = 0, DropRequest = 1, PickUpRequest = 2, ShelfRequest = 3, SelectRequest = 4, EquipmentRequest = 5;

        [Tooltip("바닥에 동시에 둘 수 있는 기물 수(메시지 크기 보호용 임시값).")]
        [SerializeField, Min(1)] int floorCapacity = 96;

        [Tooltip("내려놓을 때 캐릭터 앞쪽으로 떨어지는 거리(m).")]
        [SerializeField, Min(0f)] float dropAhead = .45f;

        [Tooltip("화면 왼쪽 아래에 내 소지·플레이어별 소지를 표시한다(공동 테스트 확인용).")]
        [SerializeField] bool showHud = true;
        public bool ShowLegacyHud { get => showHud; set => showHud = value; }

        public static PropCarry Instance { get; private set; }

        readonly Dictionary<ulong, int> selected = new();
        readonly Dictionary<ulong, int> rehearsalSelection = new();
        readonly Dictionary<ulong, List<PropItem>> receivedHeld = new();
        readonly List<FloorProp> receivedFloor = new();
        readonly PropItem[] receivedShelf = new PropItem[ItemCarryBook.ShelfSlots];
        readonly List<FloorProp> trimmed = new();
        readonly HashSet<ulong> keepHeldWhileRetired = new();
        static readonly IReadOnlyList<PropItem> Empty = new List<PropItem>().AsReadOnly();
        ItemCarryBook book;
        ShopChannel channel;
        int seenGeneration;

        public sealed class DevSnapshot
        {
            internal readonly Dictionary<ulong, List<PropItem>> Held = new();
            internal readonly List<FloorProp> Floor = new();
            internal readonly List<PropItem> Shelf = new();
            internal readonly Dictionary<ulong, int> Selected = new();
        }

        public DevSnapshot CaptureDevSnapshot()
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !HasAuthority) return null;
            var snapshot = new DevSnapshot();
            foreach (var id in book.Players) snapshot.Held[id] = new List<PropItem>(book.Held(id));
            snapshot.Floor.AddRange(book.Floor); snapshot.Shelf.AddRange(book.Shelf);
            foreach (var entry in selected) snapshot.Selected[entry.Key] = entry.Value;
            return snapshot;
        }

        public void RestoreDevSnapshot(DevSnapshot snapshot, int generation)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !HasAuthority || snapshot == null) return;
            book.Clear();
            foreach (var entry in snapshot.Held)
                foreach (var item in entry.Value) book.Take(entry.Key, int.MaxValue, item);
            foreach (var item in snapshot.Floor) book.Place(item.Item, item.X, item.Y, item.Z, item.Space);
            book.LoadShelf(snapshot.Shelf);
            selected.Clear(); foreach (var entry in snapshot.Selected) selected[entry.Key] = entry.Value;
            seenGeneration = generation;
            Publish();
        }

        /// <summary>바닥에 놓인 기물(모든 화면).</summary>
        public IReadOnlyList<FloorProp> Floor => HasAuthority ? book.Floor : receivedFloor;

        /// <summary>물려줄 선반 4칸(0 = 맨 아래, 빈 칸은 Uid 0).</summary>
        public IReadOnlyList<PropItem> Shelf => HasAuthority ? book.Shelf : receivedShelf;

        /// <summary>대기실 씬(기물 표시)이 열려 있다.</summary>
        static bool InWaitingRoom => FloorPropsView.Active;

        /// <summary>내 접속 번호.</summary>
        public ulong LocalClientId => channel != null ? channel.LocalClientId : 0;

        /// <summary>내 마지막 요청 결과 문구.</summary>
        public string LastMessage { get; private set; } = "";

        /// <summary>이 화면이 판정한다(공동 자금과 같은 기준).</summary>
        public bool HasAuthority
        {
            get
            {
                var rewards = PerformanceRewards.Instance;
                return rewards != null && rewards.HasAuthority;
            }
        }

        /// <summary>소지·바닥 상태가 바뀌었다(모든 화면).</summary>
        public event Action Changed;
        /// <summary>내 요청의 결과. 같은 실패가 반복되어도 매번 알린다.</summary>
        public event Action<string> RequestAnswered;
        /// <summary>판정 화면의 거절 결과: 요청자, 작업, 기물 UID(없으면 0), 실패 코드.</summary>
        public event Action<ulong, string, int, string> OperationRejected;

        (bool, string) Reject(ulong actor, string operation, int uid, string code, string text)
        {
            if (OperationRejected != null)
                foreach (Action<ulong, string, int, string> observer in OperationRejected.GetInvocationList())
                    try { observer(actor, operation, uid, code); }
                    catch (Exception error) { Debug.LogException(error, this); }
            return (false, text);
        }

        public IReadOnlyList<PropItem> Held(ulong player) => HasAuthority ? book.Held(player)
            : receivedHeld.TryGetValue(player, out var list) ? list.AsReadOnly() : Empty;

        /// <summary>신체 상태와 관계없이 지닐 수 있는 개수.</summary>
        public int Slots(ulong player) => SurvivalRules.ItemSlots();

        public static bool CanSelectItem(string itemId) => ExplorationKeys.ItemEnabled(itemId)
            && !(ExplorationTargets.SlotsBlocked && ItemCatalog.Get(itemId)?.use == ItemUse.Exploration);

        /// <summary>
        /// 1·2로 고른 칸(도구 또는 장비). 고르지 않았거나 집어넣었으면 빈 값. T(버리기)·가판대 대상이다.
        /// 선택은 UID로 저장해 목록이 밀려도 유지되고 소지 상태와 함께 공유된다.
        /// 2026-11-01 사용자: 아무것도 고르지 않았을 때 마지막 기물을 고른 것으로 보던 처리는 없앤다.
        /// </summary>
        public PropItem Selected(ulong player)
        {
            if (!selected.TryGetValue(player, out int uid) || uid <= 0) return default;
            var items = Held(player);
            int limit = Mathf.Min(items.Count, Slots(player));
            for (int i = 0; i < limit; i++) if (items[i].Uid == uid && CanSelectItem(items[i].ItemId)) return items[i];
            return default;
        }

        /// <summary>
        /// 손에 든 기물. 고른 칸이 도구일 때만 손에 든다(기물 시스템 31784961: 도구는 손에 들어 사용, 장비는 슬롯에서 자동 적용).
        /// 탐색 대상 사용·열쇠·손 외형은 이 값을 쓴다.
        /// </summary>
        public PropItem InHand(ulong player)
        {
            var item = Selected(player);
            return item.Uid != 0 && IsHoldable(item.ItemId) ? item : default;
        }

        internal void SaveRehearsalSelection()
        {
            rehearsalSelection.Clear();
            if (!HasAuthority) return;
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned) rehearsalSelection[player.OwnerClientId] = Selected(player.OwnerClientId).Uid;
        }

        internal void RestoreRehearsalSelection()
        {
            if (!HasAuthority || rehearsalSelection.Count == 0) return;
            foreach (var (actor, uid) in rehearsalSelection)
            {
                var held = book.Held(actor);
                int limit = Mathf.Min(held.Count, Slots(actor));
                selected[actor] = -1;
                for (int i = 0; i < limit; i++)
                    if (held[i].Uid == uid) { selected[actor] = uid; break; }
            }
            rehearsalSelection.Clear();
            Publish();
        }

        /// <summary>손에 들 수 있는 기물(도구)인가. 장비·오브제는 손에 들지 않는다.</summary>
        public static bool IsHoldable(string itemId) => ItemCatalog.Get(itemId)?.kind == ItemKind.Tool;

        /// <summary>
        /// 이 플레이어가 지닌 장비 중 이 ID의 첫 번째(남은 횟수가 있는 것). 장비는 고르지 않아도 슬롯에 있으면 자동 적용한다.
        /// 없으면 빈 값. 모든 화면에서 읽을 수 있다(참가자 화면은 공유받은 소지 상태).
        /// </summary>
        public PropItem Equipped(ulong player, string itemId)
        {
            var items = Held(player);
            int limit = Mathf.Min(items.Count, Slots(player));
            for (int i = 0; i < limit; i++)
                if (items[i].ItemId == itemId && items[i].Uses != 0) return items[i];
            return default;
        }

        /// <summary>빈손일 때 새로 받은 도구를 바로 손에 든다(2026-11-01 사용자). 장비는 슬롯에만 넣는다.</summary>
        void AutoHold(ulong player, PropItem item)
        {
            if (item.Uid == 0 || !IsHoldable(item.ItemId) || !CanSelectItem(item.ItemId) || InHand(player).Uid != 0 || IsDead(player) || CarryingDevice(player)) return;
            selected[player] = item.Uid;
        }

        /// <summary>
        /// 절단기·트램펄린 같은 운반 장치를 잡고 있는가. 2026-11-18 핫픽스: 잡는 동안은 고른 기물을 모두 넣고(선택 해제)
        /// 1·2로 들기·넣기를 막는다. 장치를 놓으면 다시 고를 수 있다.
        /// </summary>
        public static bool CarryingDevice(ulong player) => HumanCannon.HumanCannonCarry.Held(player) != null;

        public void RequestSelectSlot(int index)
        {
            if (CarryingDevice(LocalClientId)) return;
            var items = Held(LocalClientId);
            if (index < 0 || index >= 5) return;
            if (index < items.Count && (index >= Slots(LocalClientId) || !CanSelectItem(items[index].ItemId))) return;
            int uid = index < items.Count ? items[index].Uid : 0;
            if (HasAuthority) Select(LocalClientId, uid);
            else channel.Request(JsonUtility.ToJson(new RequestData { kind = SelectRequest, uid = uid }));
        }

        void Select(ulong player, int uid)
        {
            if (IsDead(player) || CarryingDevice(player)) return;
            if (uid == 0) { selected[player] = -1; Publish(); return; }
            var items = book.Held(player);
            for (int i = 0; i < Mathf.Min(5, Mathf.Min(items.Count, Slots(player))); i++)
                if (items[i].Uid == uid && CanSelectItem(items[i].ItemId)) { selected[player] = Selected(player).Uid == uid ? -1 : uid; Publish(); return; }
        }

        void Awake()
        {
            // 대기실 씬이 다시 열리면 씬에 놓인 사본은 버리고, 런 동안 남아 있던 장부를 그대로 쓴다.
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
            else Debug.LogWarning("[Carry] 기물 소지는 씬 최상위 오브젝트에 둬야 장소 전환 뒤에도 남습니다.", this);
            book = new ItemCarryBook(floorCapacity) { Carryable = item => ItemCatalog.Get(item.ItemId)?.kind != ItemKind.Object };
            channel = new ShopChannel("CurtainCall.WaitingRoom.Carry", HandleRequest, HandleState, HandleResult, HandleReset,
                () => channel.Request(JsonUtility.ToJson(new RequestData { kind = SyncRequest })));
        }

        void OnEnable() => ShopReach.DropPressed += RequestDrop;

        void OnDisable() => ShopReach.DropPressed -= RequestDrop;

        void OnDestroy()
        {
            channel?.Dispose();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            channel.Update();
            UpdateEquipmentReports();
            if (!HasAuthority) return;
            WatchGeneration();
            bool retired = false;
            foreach (var player in NetworkPlayer.All)
            {
                if (player == null || !player.IsSpawned) continue;
                ulong id = player.OwnerClientId;
                if (player.State != PlayerState.Retired) { keepHeldWhileRetired.Remove(id); continue; }
                // 소지 기물을 잃는 것은 탈출로 리타이어뿐이다. 대기실 추격자에게 잡혀 리타이어(다음 아침 복귀)한 사람은
                // 기물을 지키고, 리타이어한 채 장소가 탈출로로 바뀌어도 지킨 기물을 다시 지우지 않는다.
                if (SurvivalRules.ServerPlace != SurvivalPlace.EscapeRoute) { keepHeldWhileRetired.Add(id); continue; }
                if (!keepHeldWhileRetired.Contains(id) && book.Retire(id)) { selected.Remove(id); retired = true; }
            }
            // 운반 장치를 잡은 플레이어는 손에 든 기물을 넣는다(선택 해제).
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned && CarryingDevice(player.OwnerClientId)
                    && selected.TryGetValue(player.OwnerClientId, out int uid) && uid > 0)
                { selected[player.OwnerClientId] = -1; retired = true; }
            if (retired) Publish();
            if (InWaitingRoom) TrimOverLimit();
        }

        void WatchGeneration()
        {
            var run = CampaignRun.Instance;
            if (run == null) return;
            int generation = run.State.Generation;
            if (seenGeneration > 0 && generation > seenGeneration)
            {
                book.ResetGeneration();
                cooldownUntil.Clear();
                useMarks.Clear();
                equipmentReceipts.Clear();
                selected.Clear();
                rehearsalSelection.Clear();
                Debug.Log($"[Carry] 세대 교체 {seenGeneration} → {generation}: 물려줄 선반만 남기고 기물을 비웠습니다.");
                Publish();
            }
            if (generation > 0) seenGeneration = generation;
        }

        /// <summary>물려줄 선반을 쓴다(F): 들고 있으면 아래 빈 칸부터 올리고, 아니면 위 칸부터 꺼낸다.</summary>
        public void RequestShelf()
        {
            if (HasAuthority) Answer(LocalClientId, UseShelf(LocalClientId));
            else if (!channel.Request(JsonUtility.ToJson(new RequestData { kind = ShelfRequest })))
                Answer(LocalClientId, (false, WaitingRoomText.Get("carry.offline-shelf", "접속 중이 아니라 선반을 쓸 수 없습니다.")));
        }

        /// <summary>선택한 기물을 발밑에 내려놓는다(T).</summary>
        public void RequestDrop()
        {
            if (HasAuthority) Answer(LocalClientId, Drop(LocalClientId));
            else if (!channel.Request(JsonUtility.ToJson(new RequestData { kind = DropRequest })))
                Answer(LocalClientId, (false, WaitingRoomText.Get("carry.offline-drop", "접속 중이 아니라 내려놓을 수 없습니다.")));
        }

        /// <summary>바닥 기물을 줍는다(F).</summary>
        public void RequestPickUp(int uid)
        {
            if (HasAuthority) Answer(LocalClientId, PickUp(uid, LocalClientId));
            else if (!channel.Request(JsonUtility.ToJson(new RequestData { kind = PickUpRequest, uid = uid })))
                Answer(LocalClientId, (false, WaitingRoomText.Get("carry.offline-pick", "접속 중이 아니라 주울 수 없습니다.")));
        }

        /// <summary>기물 거절 문구인지(상점 수령·열쇠 줍기처럼 다른 채널로 온 거절도 같은 알림으로 띄우기 위해).</summary>
        public static bool IsRefusalText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            foreach (CarryRefusal refusal in Enum.GetValues(typeof(CarryRefusal)))
                if (refusal != CarryRefusal.None && text == Explain(refusal)) return true;
            return false;
        }

        public static string Explain(CarryRefusal refusal) => refusal switch
        {
            CarryRefusal.HandsFull => WaitingRoomText.Get("carry.hands-full", "손이 가득 찼습니다. T로 내려놓은 뒤 받으세요."),
            CarryRefusal.NothingHeld => WaitingRoomText.Get("carry.nothing-held", "고른 기물이 없습니다. 1·2로 칸을 고르세요."),
            CarryRefusal.NotCarryable => WaitingRoomText.Get("carry.not-carryable", "오브제는 슬롯에 넣을 수 없습니다."),
            CarryRefusal.FloorFull => WaitingRoomText.Get("carry.floor-full", "바닥에 더 놓을 수 없습니다."),
            CarryRefusal.ShelfFull => WaitingRoomText.Get("carry.shelf-full", "선반 4칸이 모두 찼고 손에도 자리가 없습니다."),
            CarryRefusal.ShelfEmpty => WaitingRoomText.Get("carry.shelf-empty", "선반이 비어 있습니다. 기물을 들고 오세요."),
            CarryRefusal.UsedUp => WaitingRoomText.Get("carry.used-up", "다 써서 더 쓸 수 없는 기물입니다."),
            _ => WaitingRoomText.Get("carry.gone", "이미 없는 기물입니다."),
        };

        // ---- 상점이 쓰는 판정 화면 전용 진입점 ----

        /// <summary>판정 화면: 상점 배송구에서 받을 수 있는지.</summary>
        public CarryRefusal CanReceive(ulong player) => book.CanTake(player, Slots(player));

        /// <summary>판정 화면: 상점 배송구에서 받은 기물을 들린다.</summary>
        public CarryRefusal Receive(ulong player, PropItem item)
        {
            if (!ExplorationKeys.ItemEnabled(item.ItemId)) return CarryRefusal.NotFound;
            var refusal = book.Take(player, Slots(player), item);
            if (refusal == CarryRefusal.None) { AutoHold(player, item); Publish(); }
            return refusal;
        }

        // ---- 탐색이 쓰는 판정 화면 전용 진입점(Task-079) ----

        /// <summary>
        /// 판정 화면: 플레이어가 든 기물을 한 번 쓴다. 상호작용 대상이 파괴되거나 보상을 얻은 때에만 부른다(item-durability.md).
        /// 마지막 사용이면 손에서 사라진다.
        /// </summary>
        public CarryRefusal UseItem(ulong player, int uid, out PropItem after, out bool destroyed)
        {
            foreach (var item in book.Held(player))
            {
                if (item.Uid != uid || ExplorationKeys.ItemEnabled(item.ItemId)) continue;
                after = default;
                destroyed = false;
                return CarryRefusal.NotFound;
            }
            var refusal = book.Use(player, uid, out after, out destroyed);
            if (refusal != CarryRefusal.None) return refusal;
            if (after.Uses != ItemUses.Unlimited) MarkUsed(player, uid, destroyed);
            Debug.Log($"[Carry] 사용 #{uid} {after.Name} 남은 {(after.Uses == ItemUses.Unlimited ? "∞" : after.Uses.ToString())}{(destroyed ? " — 다 써서 사라짐" : "")} — {WaitingRoomShop.PlayerLabel(player)}");
            Publish();
            return CarryRefusal.None;
        }

        /// <summary>판정 화면: 탐색 발견품을 바닥에 놓는다. 이미 어딘가에 있으면 무시한다.</summary>
        public CarryRefusal PlaceFound(PropItem item, Vector3 at)
        {
            if (!ExplorationKeys.ItemEnabled(item.ItemId)) return CarryRefusal.NotFound;
            var refusal = book.Place(item, at.x, at.y, at.z);
            if (refusal == CarryRefusal.None) { Debug.Log($"[Carry] 발견품 배치 #{item.Uid} {item.Name}"); Publish(); }
            return refusal;
        }

        /// <summary>판정 화면: 이 UID가 손·바닥·선반 어디든 남아 있는가.</summary>
        public bool Exists(int uid) => book.Exists(uid);

        // ---- 판정 ----

        (bool, string) Drop(ulong player)
        {
            if (!TryDropPoint(player, out var point)) return Reject(player, "DROP", 0, "PLAYER_NOT_FOUND", WaitingRoomText.Get("carry.no-character", "캐릭터를 찾지 못했습니다."));
            int uid = Selected(player).Uid;
            if (uid == 0) return Reject(player, "DROP", 0, "CARRY_NothingHeld", Explain(CarryRefusal.NothingHeld));
            if (FindPlayer(player)?.IsEquipmentReserved(uid)==true) return (false,"기물 사용 처리 중입니다.");
            var refusal = book.Drop(player, point.x, point.y, point.z, out var dropped, uid, FloorPropsView.CurrentSpace);
            if (refusal != CarryRefusal.None) return Reject(player, "DROP", uid, "CARRY_" + refusal, Explain(refusal));
            CurtainCall.Telemetry.Pipeline.TelemetryRuntime.Instance?.EmitFor(FindPlayer(player),"EXPLORATION_TOOL",new(){["itemType"]=dropped.Item.ItemId,["uid"]=uid,["usesAfter"]=dropped.Item.Uses,["state"]="DROPPED",["objectPosition"]=CurtainCall.Telemetry.Pipeline.DetailLogIds.Position(point)},"HOST");
            Debug.Log($"[Carry] 내려놓음 #{dropped.Item.Uid} {dropped.Item.Name} ← {WaitingRoomShop.PlayerLabel(player)}");
            if (string.IsNullOrEmpty(FloorPropsView.CurrentSpace))
            {
                var owner = FindPlayer(player);
                if (owner != null) owner.ShowDropRpc(point, uid);
                else FindBody(player)?.GetComponent<HumanoidPlayerPresentation>()?.ReceiveDropMotion(point, uid);
            }
            Publish();
            return (true, WaitingRoomText.Format("carry.dropped", "{item:을} 내려놓았습니다.", ("item", dropped.Item.Name)));
        }

        (bool, string) PickUp(int uid, ulong player)
        {
            // Use the same displayed position/range (including pile spreading) as the F selector.
            foreach (var floor in book.Floor)
                if (floor.Item.Uid == uid)
                {
                    if ((floor.Space ?? "") != FloorPropsView.CurrentSpace || !ExplorationKeys.ItemEnabled(floor.Item.ItemId))
                        return Reject(player, "PICK_UP", uid, "CARRY_NotFound", Explain(CarryRefusal.NotFound));
                    var body = FindBody(player);
                    if (body == null || !FloorPropsView.CanPickUp(uid, body.position, body))
                        return Reject(player, "PICK_UP", uid, "TOO_FAR", WaitingRoomText.Get("carry.too-far", "기물에 가까이 다가가세요."));
                    break;
                }
            foreach (var currency in book.Floor)
                if (currency.Item.Uid == uid && ExplorationDrops.IsToken(currency.Item.ItemId)) {
                    int tokenFunds = ExplorationDrops.TokenFunds(currency.Item.ItemId);
                    if (CurtainCall.Reward.PerformanceRewards.Instance == null || !CurtainCall.Reward.PerformanceRewards.Instance.TryGrantDiscoveryFunds(tokenFunds)) return (false, "자금 처리를 준비 중입니다.");
                    book.ConsumeFloor(uid); Publish(); return (true, $"공연 토큰 획득 · 공동 자금 +{tokenFunds}원");
                }
            var refusal = book.PickUp(uid, player, Slots(player), out var item);
            if (refusal != CarryRefusal.None) return Reject(player, "PICK_UP", uid, "CARRY_" + refusal, Explain(refusal));
            CurtainCall.Telemetry.Pipeline.TelemetryRuntime.Instance?.EmitFor(FindPlayer(player),"EXPLORATION_TOOL",new(){["itemType"]=item.ItemId,["uid"]=uid,["usesAfter"]=item.Uses,["state"]="PICKED_UP"},"HOST");
            Debug.Log($"[Carry] 주움 #{item.Uid} {item.Name} → {WaitingRoomShop.PlayerLabel(player)}");
            WaitingRoomShop.RecordAcquired(item.ItemId); // 처음 습득한 기물은 모든 플레이어의 상점에 추가된다.
            AutoHold(player, item);
            Publish();
            return (true, WaitingRoomText.Format("carry.picked", "{item:을} 주웠습니다.", ("item", item.Name)));
        }

        (bool, string) UseShelf(ulong player)
        {
            if (WaitingRoomShop.InPerformance) return Reject(player, "SHELF", Selected(player).Uid, "IN_PERFORMANCE", WaitingRoomText.Get("carry.shelf-in-performance", "공연 중에는 선반을 쓸 수 없습니다."));
            var body = FindBody(player);
            if (body == null || !HandoverShelfView.CanUse(body.position, body))
                return Reject(player, "SHELF", Selected(player).Uid, "TOO_FAR", "선반 앞에 가까이 다가가세요.");
            // 고른 칸이 있으면 올리고, 없으면 꺼낸다. 고르지 않은 채 빈 가판대 앞이면 고르라고 안내한다.
            int chosen = Selected(player).Uid;
            if (chosen == 0 && book.Count(player) > 0 && !System.Linq.Enumerable.Any(book.Shelf, s => !ItemCarryBook.IsEmpty(s)))
                return Reject(player, "SHELF", 0, "CARRY_NothingHeld", Explain(CarryRefusal.NothingHeld));
            var refusal = book.UseShelf(player, Slots(player), out int slot, out bool placed, out var item, chosen == 0 ? -1 : chosen);
            if (refusal != CarryRefusal.None) return Reject(player, "SHELF", chosen, "CARRY_" + refusal, Explain(refusal));
            Debug.Log($"[Carry] 선반 {slot + 1}칸 {(placed ? "올림" : "꺼냄")} #{item.Uid} {item.Name} — {WaitingRoomShop.PlayerLabel(player)}");
            if (!placed) { WaitingRoomShop.RecordAcquired(item.ItemId); AutoHold(player, item); }
            Publish();
            return (true, placed
                ? WaitingRoomText.Format("carry.shelf-placed", "{item:을} 선반 {n}칸에 올렸습니다.", ("item", item.Name), ("n", slot + 1))
                : WaitingRoomText.Format("carry.shelf-taken", "선반 {n}칸에서 {item:을} 꺼냈습니다.", ("n", slot + 1), ("item", item.Name)));
        }

        void TrimOverLimit()
        {
            var run = CampaignRun.Instance;
            if (ExplorationTargets.SlotsBlocked || (run != null && run.State.Phase == CampaignPhase.Performance)) return;
            bool changed = false;
            foreach (ulong player in new List<ulong>(book.Players))
            {
                if (IsDead(player) || !TryDropPoint(player, out var point)) continue;
                trimmed.Clear();
                if (book.Trim(player, Slots(player), point.x, point.y, point.z, trimmed) == 0) continue;
                changed = true;
                foreach (var prop in trimmed)
                    Debug.Log($"[Carry] 한도 초과로 떨어짐 #{prop.Item.Uid} {prop.Item.Name} ← {WaitingRoomShop.PlayerLabel(player)}");
            }
            if (changed) Publish();
        }

        void Answer(ulong target, (bool ok, string text) result)
        {
            if (target == LocalClientId || !channel.IsHost)
            {
                LastMessage = result.text;
                RequestAnswered?.Invoke(LastMessage);
                return;
            }
            channel.SendResult(target, JsonUtility.ToJson(new ResultData { ok = result.ok, text = result.text }));
        }

        void Publish()
        {
            channel.SendState(JsonUtility.ToJson(StateData.From(book, selected, CooldownsOf, UseMarkOf, useMarks.Keys)));
            Changed?.Invoke();
        }

        // ---- 캐릭터 찾기 ----

        static NetworkPlayer FindPlayer(ulong clientId)
        {
            foreach (var player in NetworkPlayer.All)
                if (player.IsSpawned && player.OwnerClientId == clientId) return player;
            return null;
        }

        static Transform FindBody(ulong clientId)
        {
            var player = FindPlayer(clientId);
            if (player != null) return player.transform;
            if (NetworkPlayer.All.Count > 0) return null;
            var reader = CurtainCall.Player.OfflineLocalPlayer.Reader; // 접속하지 않은 씬 확인
            return reader != null ? reader.transform : null;
        }

        static bool IsDead(ulong clientId)
        {
            var player = FindPlayer(clientId);
            return player != null && (player.State == PlayerState.Fallen || player.State == PlayerState.Retired);
        }

        bool TryDropPoint(ulong clientId, out Vector3 point)
        {
            var body = FindBody(clientId);
            point = default;
            if (body == null) return false;
            Vector3 ahead = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized * dropAhead;
            // 앞에 가구(선반 등)가 있으면 가구 밑·안으로 들어가지 않게 캐릭터 쪽으로 당긴다(2026-10-31: 선반 밑에 버리면 못 줍던 문제).
            // 허리 높이에서 앞으로 쏜 선이 막히면 막힌 곳 앞까지만, 떨어질 바닥은 캐릭터 허리 높이에서 아래로 찾는다.
            var waist = body.position + Vector3.up * .5f;
            float length = dropAhead;
            if (ahead.sqrMagnitude > 1e-4f && Physics.SphereCast(waist, .12f, ahead.normalized, out var block, dropAhead, ~0, QueryTriggerInteraction.Ignore)
                && block.collider.GetComponentInParent<CurtainCall.Player.PlayerMover>() == null)
                length = Mathf.Max(0f, block.distance - .1f);
            point = body.position + (ahead.sqrMagnitude > 1e-4f ? ahead.normalized * length : Vector3.zero);
            if (Physics.Raycast(new Vector3(point.x, waist.y, point.z), Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                point.y = hit.point.y;
            return true;
        }

        // ---- 메시지 ----

        void HandleRequest(ulong sender, string json)
        {
            if (!HasAuthority) return;
            var request = JsonUtility.FromJson<RequestData>(json);
            if (request == null) return;
            switch (request.kind)
            {
                case SyncRequest: channel.SendState(JsonUtility.ToJson(StateData.From(book, selected, CooldownsOf, UseMarkOf, useMarks.Keys)), sender); break;
                case DropRequest: Answer(sender, Drop(sender)); break;
                case PickUpRequest: Answer(sender, PickUp(request.uid, sender)); break;
                case SelectRequest: Select(sender, request.uid); break;
                case ShelfRequest: Answer(sender, UseShelf(sender)); break;
                case EquipmentRequest: HandleEquipmentReportRequest(sender, request); break;
            }
        }

        void HandleState(string json)
        {
            var state = JsonUtility.FromJson<StateData>(json);
            if (state == null) return;
            receivedHeld.Clear();
            selected.Clear();
            foreach (var p in state.players ?? Array.Empty<PlayerData>())
            {
                var list = new List<PropItem>();
                foreach (var item in p.held ?? Array.Empty<ItemData>()) list.Add(item.Read());
                receivedHeld[p.client] = list;
                selected[p.client] = p.selectedUid;
            }
            ReadCooldowns(state.players);
            ReadUseMarks(state.players);
            receivedFloor.Clear();
            foreach (var f in state.floor ?? Array.Empty<FloorData>()) receivedFloor.Add(new FloorProp(f.item.Read(), f.x, f.y, f.z, f.space));
            Array.Clear(receivedShelf, 0, receivedShelf.Length);
            var shelf = state.shelf ?? Array.Empty<ItemData>();
            for (int i = 0; i < shelf.Length && i < receivedShelf.Length; i++) receivedShelf[i] = shelf[i].Read();
            Changed?.Invoke();
        }

        void HandleResult(string json)
        {
            var result = JsonUtility.FromJson<ResultData>(json);
            if (result == null) return;
            if (result.equipmentAck != 0) { AcknowledgeEquipmentReport(result.equipmentAck, result.equipmentGeneration); return; }
            if (!string.IsNullOrEmpty(result.noticeItem)) { ShowItemNotice(result.noticeItem, result.noticeCue, result.noticeBroken); return; }
            LastMessage = result.text;
            RequestAnswered?.Invoke(LastMessage);
        }

        void HandleReset()
        {
            book.Clear();
            selected.Clear();
            rehearsalSelection.Clear();
            cooldownUntil.Clear();
            useMarks.Clear();
            equipmentReports.Clear(); equipmentReceipts.Clear(); equipmentSequence = 0; equipmentRetryAt = 0;
            receivedHeld.Clear();
            receivedFloor.Clear();
            Array.Clear(receivedShelf, 0, receivedShelf.Length);
            seenGeneration = 0;
            LastMessage = "";
            Changed?.Invoke();
        }

        [Serializable] sealed class RequestData { public int kind; public int uid; public string item; public int generation; public uint sequence; }
        // notice*: 공연용 장비 발동·파괴 알림(요청 결과가 아니다). noticeItem이 비어 있으면 일반 결과.
        [Serializable] sealed class ResultData { public bool ok; public string text; public string noticeItem; public string noticeCue; public bool noticeBroken; public uint equipmentAck; public int equipmentGeneration; }

        [Serializable]
        sealed class ItemData
        {
            public int uid; public string id; public string name; public int uses = ItemUses.Unlimited;
            public PropItem Read() => new(uid, id, name, uses);
            public static ItemData From(PropItem i) => new() { uid = i.Uid, id = i.ItemId, name = i.Name, uses = i.Uses };
        }

        [Serializable] sealed class PlayerData { public ulong client; public int selectedUid; public ItemData[] held; public CooldownData[] cooldowns; public int usedSerial; public int usedUid; public bool usedBroken; }
        /// <summary>서버 시각 기준 장비 쿨타임 종료 시각.</summary>
        [Serializable] sealed class CooldownData { public string id; public double until; }
        [Serializable] sealed class FloorData { public ItemData item; public float x, y, z; public string space; }

        [Serializable]
        sealed class StateData
        {
            public long revision;
            public PlayerData[] players;
            public FloorData[] floor;
            public ItemData[] shelf;

            public static StateData From(ItemCarryBook book, Dictionary<ulong, int> selected, Func<ulong, CooldownData[]> cooldowns = null,
                Func<ulong, UseMark> uses = null, IEnumerable<ulong> usedPlayers = null)
            {
                var players = new List<PlayerData>();
                // 마지막 기물을 다 써서 빈손이 된 사람도 사용 표시(소지 칸 연출)를 받도록 함께 보낸다.
                var clients = new List<ulong>(book.Players);
                if (usedPlayers != null) foreach (ulong client in usedPlayers) if (!clients.Contains(client)) clients.Add(client);
                foreach (ulong client in clients)
                {
                    var held = book.Held(client);
                    var items = new ItemData[held.Count];
                    for (int i = 0; i < items.Length; i++) items[i] = ItemData.From(held[i]);
                    var mark = uses?.Invoke(client) ?? default;
                    players.Add(new PlayerData { client = client, selectedUid = selected.TryGetValue(client, out int uid) ? uid : 0, held = items,
                        cooldowns = cooldowns?.Invoke(client) ?? Array.Empty<CooldownData>(),
                        usedSerial = mark.Serial, usedUid = mark.Uid, usedBroken = mark.Destroyed });
                }
                var floor = new FloorData[book.Floor.Count];
                for (int i = 0; i < floor.Length; i++)
                {
                    var f = book.Floor[i];
                    floor[i] = new FloorData { item = ItemData.From(f.Item), x = f.X, y = f.Y, z = f.Z, space = f.Space };
                }
                var shelf = new ItemData[ItemCarryBook.ShelfSlots];
                for (int i = 0; i < shelf.Length; i++) shelf[i] = ItemData.From(book.Shelf[i]);
                return new StateData { revision = book.Revision, players = players.ToArray(), floor = floor, shelf = shelf };
            }
        }

        // ---- 화면 ----

        void OnGUI()
        {
            if (!showHud || !InWaitingRoom) return;
            ulong me = LocalClientId;
            var mine = Held(me);
            var lines = new List<string>
            {
                $"소지 {mine.Count}/{Slots(me)}  [T] 내려놓기",
            };
            for (int i = 0; i < mine.Count; i++) lines.Add($"  {i + 1}. {mine[i].Name} #{mine[i].Uid}");
            if (NetworkPlayer.All.Count > 1)
                foreach (var player in NetworkPlayer.All)
                {
                    if (!player.IsSpawned || player.OwnerClientId == me) continue;
                    ulong id = player.OwnerClientId;
                    lines.Add($"{WaitingRoomShop.PlayerLabel(id)}: {Held(id).Count}/{Slots(id)}");
                }
            if (!string.IsNullOrEmpty(LastMessage)) lines.Add(LastMessage);

            float height = 25f * lines.Count + 12f;
            GUILayout.BeginArea(new Rect(10, Screen.height - height - 10, 360, height), GUI.skin.box);
            foreach (var line in lines) GUILayout.Label(line);
            GUILayout.EndArea();
        }
    }
}

using System.Collections.Generic;
using CurtainCall.Campaign;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.UI.SceneIntegration;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace CurtainCall.WaitingRoom
{
    /// <summary>
    /// 대기실 튜토리얼(Task-086, 2026-10-31 사용자 확정). 이미 있는 기능의 상태·이벤트만 보고 <see cref="WaitingRoomTutorialPanel"/>(가이드 전용, 나레이션 패널과 구분)로 안내를 하나씩 띄운다.
    /// 개인별·비강제. 연계 튜토리얼과 클로즈업 안내는 끝날 때까지 내 조작을 막는다(2026-10-31 사용자, 아래 <see cref="RestChain"/> 참고).
    /// 기물 안내는 막지 않고 바로 띄우되, 연계 튜토리얼 중이면 시점·조작이 돌아온 뒤 띄운다. 본 안내는 앱을 켜 둔 동안 기억한다(사용자 2026-10-31: 게임을 완전히 종료하고 다시 시작했을 때만 처음부터). 날·세대가 바뀌거나 로비에서 새 게임을 시작해도 다시 띄우지 않는다. PC에는 끄기 설정만 저장한다.
    /// 설정(게임 탭)에서 끄기·처음부터 다시 보기·본 안내 다시 읽기를 한다.
    /// 현재 개발된 동작만 안내하며 추격자는 안내하지 않는다. 게임 규칙·판정은 바꾸지 않는다.
    /// </summary>
    public sealed class WaitingRoomTutorial : MonoBehaviour
    {
        const string EnabledKey = "CurtainCall.WaitingRoom.Tutorial.Enabled";
        /// <summary>예전 PC 저장 본 안내 기록. 이제 쓰지 않으므로 지운다.</summary>
        const string LegacyProgressKey = "CurtainCall.WaitingRoom.Tutorial.v1";
        /// <summary>문구 파일: Assets/Resources/Settings/WaitingRoom/WaitingRoomTutorialTexts.txt (`ID | 제목 | 본문`).</summary>
        const string TextsPath = "Settings/WaitingRoom/WaitingRoomTutorialTexts";
        /// <summary>쉬는 시간 시작 뒤 숨은 공연 장비 안내까지(초, 사용자 결정 60초).</summary>
        const float HiddenGearDelay = 60f;
        /// <summary>클로즈업 없는 연계 안내가 조작을 막는 시간(초, 사용자 결정 4초). 클로즈업 안내는 <see cref="WaitingRoomTutorialCamera.Total"/>.</summary>
        const float TextLockSeconds = 4f;
        /// <summary>침대 등 상황 알림 표시 시간(초).</summary>
        const float NoticeSeconds = 5f;

        /// <summary>
        /// 연계 튜토리얼(2026-10-31 사용자 확정). 시간대가 시작되면 순서대로 띄우고, 모두 끝날 때까지 조작을 막는다.
        /// 클로즈업: G11 무대 입구 통로 · N02 상점 수화기·배송구 · N04 물려줄 선반 · N03 스케줄표. 단일 클로즈업: N05 숙소 침대(일정 확정 직후) · G10 신체 복구(상점 수화기).
        /// </summary>
        /// 2026-10-31 사용자: G03 상호작용은 연계에서 빼고 상호작용 가능한 대상을 처음 발견할 때 띄운다.
        /// N01(오늘 밤 할 일)은 왼쪽 설명 패널로, 밤 연계의 첫 안내(G01과 같은 텍스트 잠금)로 띄운다.
        /// 오른쪽에는 첫날 진행 퀘스트(<see cref="WaitingRoomFirstDayFlow"/>)를 띄운다.
        string[] RestChain,NightChain;
        /// 2026-11-17 사용자: N04 물려줄 선반은 밤 연계에서 빼고, 소품실 안으로 들어섰을 때(문틀이 아니라 방 안) 바로 카메라 안내로 띄운다. 그때 떠 있던 화면 위 알림(잠긴 문 해제 조건)은 잠시 내렸다가 안내가 끝나면 이어서 띄운다.
        const string ShelfId = "N04";
        static readonly HashSet<string> CloseUpIds = new() { "G11", "N02", "N04", "N03", "N05", "G10" };
        static readonly HashSet<string> LockedIds = new(CloseUpIds) { "G01", "N01" };

        static WaitingRoomTutorial instance;
        static WaitingRoomTutorialBook book;

        StageEntranceGather gather;
        ExplorationTimerZones zones;
        bool sceneDirty = true;
        float hiddenAt, restStartedAt;
        string stepKey = "";
        int lastHeldCount = -1;
        bool pendingRevived, pendingTeammateDown;
        PropCarry carry;
        ExplorationState exploration;
        string interactKey = "F", uvKey = "우클릭", dropKey = "T";
        WaitingRoomTutorialCamera closeUp;
        bool sequence;
        float stepEndsAt;

        /// <summary>연계·클로즈업 튜토리얼이 진행 중이다(조작 막힘).</summary>
        public static bool IsSequenceActive => instance != null && instance.sequence;

        /// <summary>본 안내 기록뿐 아니라 마지막 카메라 복귀와 대기열까지 끝난 뒤 전원 대기를 해제한다.</summary>
        public static bool TimeGuideFinished(CampaignSnapshot state)
        {
            if (SceneCurtainTransition.IsActive) return false;
            if (!Enabled) return instance == null || instance.closeUp == null || !instance.closeUp.IsBusy;
            if (instance == null || !instance.isActiveAndEnabled || SceneCurtainTransition.IsActive
                || WaitingRoomCannonRehearsal.IsActive) return false;
            string key = state.Generation + "/" + state.Day + "/" + state.Phase + "/" + state.Rest + "/" + state.PerformanceIndex;
            if (instance.stepKey != key || instance.sequence || instance.closeUp != null && instance.closeUp.IsBusy) return false;
            foreach (string id in LockedIds) if (Book.IsQueued(id)) return false;
            if (state.Phase == CampaignPhase.Night)
            {
                // 잠긴 장소의 안내는 해금 뒤로 미뤄지므로 전원 대기를 붙잡지 않는다.
                foreach (string id in instance.NightChain) if (id != ShelfId && !Book.IsDone(id) && !instance.PlaceLocked(id)) return false;
                return Book.IsDone("N05") || instance.PlaceLocked("N05");
            }
            if (state.Rest == RestKind.Guide)
                foreach (string id in instance.RestChain) if (!Book.IsDone(id)) return false;
            return true;
        }

        static bool memoryOnly, memoryEnabled = true;

        /// <summary>
        /// 테스트용: 켜 두는 동안 이 PC의 끄기 설정을 읽지도 쓰지도 않고 메모리에만 둔다.
        /// 테스트가 중간에 끊겨도 다음 플레이 시작 때 꺼지므로 PC 설정이 바뀐 채 남지 않는다(2026-10-31: 끊긴 테스트가 안내 끄기를 남김).
        /// </summary>
        public static bool MemoryOnly
        {
            get => memoryOnly;
            set { memoryOnly = value; memoryEnabled = true; book = null; HidePanel(); }
        }

        /// <summary>안내 표시 여부(이 PC). 끄면 새 안내를 띄우지 않는다.</summary>
        public static bool Enabled
        {
            get => memoryOnly ? memoryEnabled : PlayerPrefs.GetInt(EnabledKey, 1) != 0;
            set
            {
                if (memoryOnly) { memoryEnabled = value; return; }
                PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0); PlayerPrefs.Save();
            }
        }

        static WaitingRoomTutorialBook Book
        {
            get
            {
                if (book != null) return book;
                // 사람이 고치는 문구 파일. 없거나 빠진 줄은 코드 기본 문구.
                var texts = Resources.Load<TextAsset>(TextsPath);
                book = WaitingRoomHudProfile.Current.BuildBook(texts ? texts.text : "");
                return book;
            }
        }

        /// <summary>지금 런의 본 안내를 모두 지워 처음부터 다시 띄운다.</summary>
        public static void ResetProgress()
        {
            Book.ResetAll();
            HidePanel();
        }

        static void HidePanel()
        {
            if (instance != null) instance.EndSequence();
            WaitingRoomTutorialPanel.Hide();
        }

        public static void ShowNotice(string title,string body,Transform source=null)
        {
            if(IsSequenceActive || ScheduleScreenHold.IsHeld)return;
            var owner=source ? source : instance ? instance.transform : null;
            if(owner)WaitingRoomHudProfile.Emit(WaitingRoomHudProfile.Current.bedBlocked,owner,title,body,NoticeSeconds);
        }

        /// <summary>설정의 다시 보기 목록(본 순서가 아니라 안내 순서).</summary>
        public static string SeenSummary()
        {
            var lines = new System.Text.StringBuilder();
            foreach (var entry in Book.Seen())
            {
                if (lines.Length > 0) lines.Append("\n\n");
                lines.Append(entry.title).Append('\n')
                    .Append(WaitingRoomTutorialBook.Format(entry.body, instance != null ? instance.interactKey : "F", instance != null ? instance.uvKey : "우클릭", instance != null ? instance.dropKey : "T"));
            }
            return lines.Length > 0 ? lines.ToString() : "아직 본 안내가 없습니다.";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { instance = null; book = null; memoryOnly = false; memoryEnabled = true; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            if (PlayerPrefs.HasKey(LegacyProgressKey)) { PlayerPrefs.DeleteKey(LegacyProgressKey); PlayerPrefs.Save(); }
            var go = new GameObject(nameof(WaitingRoomTutorial));
            DontDestroyOnLoad(go);
            instance = go.AddComponent<WaitingRoomTutorial>();
        }

        void Awake()
        {
            var profile=WaitingRoomHudProfile.Current;
            RestChain=profile.Sequence(false);NightChain=profile.Sequence(true);
            closeUp = gameObject.AddComponent<WaitingRoomTutorialCamera>();
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneChanged;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            ClueInspectable.Inspected += OnInspected;
            UvMark.Discovered += OnUvFound;
            NetworkPlayer.Revived += OnRevived;
            InputBindingPreferences.Changed += RefreshKeys;
            RefreshKeys();
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            ClueInspectable.Inspected -= OnInspected;
            UvMark.Discovered -= OnUvFound;
            NetworkPlayer.Revived -= OnRevived;
            InputBindingPreferences.Changed -= RefreshKeys;
            Watch(null, null);
            EndSequence();
        }

        void OnDestroy() { if (instance == this) instance = null; }
        float nextGatherLookup;
        void OnSceneChanged(Scene scene, LoadSceneMode mode) => sceneDirty = true;
        void OnSceneUnloaded(Scene scene) => sceneDirty = true;

        void Update()
        {
            var run = CampaignRun.Instance;
            if (run == null) { if (sequence) HidePanel(); return; }
            var s = run.State;
            if (s.Phase == CampaignPhase.Performance) WatchTeammates();
            if (!Enabled) { HidePanel(); return; }
            if (sceneDirty || (gather == null && s.Phase is CampaignPhase.RestTime or CampaignPhase.Night && Time.unscaledTime >= nextGatherLookup))
            {
                sceneDirty = false;
                nextGatherLookup = Time.unscaledTime + 1f;
                gather = FindFirstObjectByType<StageEntranceGather>();
                zones = FindFirstObjectByType<ExplorationTimerZones>();
            }
            Watch(PropCarry.Instance, ExplorationState.Instance);
            var local = NetworkPlayer.Local;
            bool rest = s.Phase == CampaignPhase.RestTime, night = s.Phase == CampaignPhase.Night;
            // 대기실 씬의 쉬는 시간·밤에, 살아 있는 내 캐릭터가 화면 전환 중이 아닐 때만 안내한다.
            if (gather == null || local == null || local.State != PlayerState.Normal || (!rest && !night) || SceneCurtainTransition.IsActive)
            { lastHeldCount = -1; HidePanel(); return; }

            string key = s.Generation + "/" + s.Day + "/" + s.Phase + "/" + s.Rest + "/" + s.PerformanceIndex;
            // 시간대가 바뀌면 지난 시간대의 가이드는 닫고, 못 띄운 안내는 버린다(조건이 맞으면 다시 줄 선다).
            if (key != stepKey) { stepKey = key; restStartedAt = Time.time; Book.ClearQueue(); HidePanel(); }

            var b = Book;
            if (pendingRevived) { pendingRevived = false; b.Enqueue("S01"); }
            if (pendingTeammateDown) { pendingTeammateDown = false; b.Enqueue("S02"); }
            if (rest) CheckRest(s);
            if (night)
            {
                foreach (var id in NightChain) if (id != ShelfId) b.Enqueue(id);
                b.Enqueue("N05");
                // 숙소 문이 닫혀 잠자기 안내를 미루는 동안에는, 밤 연계 안내가 끝난 뒤 문부터 열라고 왼쪽 설명 패널로 알린다(2026-11-17 사용자).
                if (!sequence && !InputGate.IsBlocked && DormEntryEvent.IsDoorShut && !b.IsDone("N05") && NightChainShown()) b.Enqueue("N06");
                else if (b.IsQueued("N06") && !DormEntryEvent.IsDoorShut) b.Dequeue("N06");
            }
            CheckNearby();
            CheckHeld();
            // 해금되지 않은 장소의 안내는 줄에서 빼 두고, 그 장소가 열린 뒤에 띄운다(2026-11-17 사용자 규칙 변경).
            foreach (string id in PlaceIds) if (b.IsQueued(id) && PlaceLocked(id)) b.Dequeue(id);
            foreach (string id in NightChain) if (b.IsQueued(id) && PlaceLocked(id)) b.Dequeue(id);
            Pump();
        }

        static readonly string[] PlaceIds = { "N04", "N05" };
        const string PropRoomDoorId = "learning:craft-door", WorkshopGateName = "WorkshopGate";
        Collider propRoomDoor; NightDoorLock workshopGate; bool placeDoorsFound;

        /// <summary>
        /// 안내가 비추는 장소가 아직 잠겨 있는가(2026-11-17 사용자: 해금되지 않은 장소는 보여 주지 않고 해금한 다음에 안내한다).
        /// N05 숙소 침대 = 숙소 입구 문, N04 물려줄 선반 = 소품실 전실의 전기 문과 작업실 갈림길 셔터. 문이 없는 씬에서는 잠기지 않은 것으로 본다.
        /// </summary>
        bool PlaceLocked(string id)
        {
            if (IsExtra(id))
                id = WaitingRoomHudProfile.Current.Extra(id)?.shot switch { RoomShot.Shelf => "N04", RoomShot.Bed => "N05", _ => null };
            if (id != "N04" && id != "N05") return false;
            int slot = id == "N04" ? 0 : 1;
            // 문이 열리는 연출·움직임과 겹치지 않게, 이 화면에서 잠겨 있던 장소는 열린 뒤 연출이 끝나고(조작이 돌아오고) 잠시 지나서야 해금으로 본다(2026-11-17 사용자).
            if (DoorClosed(id)) { wasLocked[slot] = true; unlockedAt[slot] = Time.unscaledTime; return true; }
            if (!wasLocked[slot]) return false;
            if (!sequence && InputGate.IsBlocked) unlockedAt[slot] = Time.unscaledTime;
            if (Time.unscaledTime - unlockedAt[slot] < UnlockSettleSeconds) return true;
            wasLocked[slot] = false;
            return false;
        }
        /// <summary>문이 다 열리고 그 연출·알림이 지나간 뒤 안내를 시작하기까지 두는 간격(초).</summary>
        const float UnlockSettleSeconds = 2.5f;
        readonly bool[] wasLocked = new bool[2];
        readonly float[] unlockedAt = new float[2];

        bool DoorClosed(string id)
        {
            if (id == "N05") return DormEntryEvent.IsDoorClosed;
            if (!placeDoorsFound || propRoomDoor == null && workshopGate == null)
            {
                placeDoorsFound = true;
                foreach (var gate in FindObjectsByType<ExplorationGate>(FindObjectsSortMode.None))
                    if (gate.TargetId == PropRoomDoorId) propRoomDoor = gate.GetComponent<BoxCollider>();
                foreach (var gate in FindObjectsByType<NightDoorLock>(FindObjectsSortMode.None))
                    if (gate.GateId == WorkshopGateName) workshopGate = gate;
            }
            return propRoomDoor != null && propRoomDoor.enabled && propRoomDoor.gameObject.activeInHierarchy
                || workshopGate != null && workshopGate.isActiveAndEnabled && workshopGate.IsLocked;
        }

        /// <summary>밤 연계 안내 중 지금 띄울 수 있는 것(잠긴 장소 제외)을 모두 봤다.</summary>
        bool NightChainShown()
        {
            foreach (string id in NightChain) if (id != ShelfId && !Book.IsDone(id) && !PlaceLocked(id)) return false;
            return true;
        }

        /// <summary>지금 런의 본 안내 ID 목록. 테스트 확인용.</summary>
        public static string SeenIds => Book.Serialize();

        void CheckRest(CampaignSnapshot s)
        {
            var b = Book;
            if (s.Rest == RestKind.Guide || s.Day == 1 && s.Rest == RestKind.Morning)
                foreach (var id in RestChain) b.Enqueue(id);
            if (s.Timer == RestTimerState.Running && zones != null && ShopReach.TryLocalFeet(out var feet) && zones.IsRunningZone(feet)) b.Enqueue("G02");
            if (s.AlarmRaised) b.Enqueue("G11A");
            if (ExpertService.LocalLostLimbs > 0) b.Enqueue("G10");
            // 이미 찾았으면 숨은 장비 안내는 필요 없다.
            if (s.CannonUnlocked) b.MarkDone("G08");
            else if (Time.time - restStartedAt >= HiddenGearDelay) b.Enqueue("G08");
        }

        /// <summary>내 캐릭터가 소품실 방 안에 들어와 있다. 전실·갈림길(문틀 쪽)에서 0.8m 넘게 안쪽이어야 한다.</summary>
        bool InPropRoom()
        {
            if (zones == null || !ShopReach.TryLocalFeet(out var feet)) return false;
            var point = feet + Vector3.up * .5f; bool inside = false;
            foreach (var zone in zones.Zones)
            {
                if (zone == null || !zone.enabled || !zone.gameObject.activeInHierarchy) continue;
                var b = zone.bounds;
                var zoneId = zones.ZoneId(zone);
                if (zoneId == "Area_S04_PropRoom") inside |= b.Contains(point);
                else if (zoneId == "F8_PropRoom" || zoneId == "WorkshopBranch" || zoneId == "Area_S10_Workshop") { b.Expand(new Vector3(1.6f, 0f, 1.6f)); if (b.Contains(point)) return false; }
            }
            return inside;
        }

        void CheckNearby()
        {
            var b = Book;
            var focused = ShopReach.Focused;
            // 상호작용 가능한 대상을 처음 발견(바라봄)했을 때 상호작용 안내.
            if (focused != null) b.Enqueue("G03");
            if (focused is ShopPhone && CampaignRun.Instance.State.Phase == CampaignPhase.RestTime) b.Enqueue("G09");
            else if (focused is ExplorationGate gate && gate.NeedsPartner && gate.HasKeySlots) b.Enqueue("G12");
            if (InPropRoom()) b.Enqueue(ShelfId);
        }

        void CheckHeld()
        {
            if (carry == null) return;
            var held = carry.Held(carry.LocalClientId);
            if (lastHeldCount >= 0 && held.Count > lastHeldCount) Book.Enqueue("G05");
            lastHeldCount = held.Count;
            foreach (var item in held)
            {
                if (item.ItemId == ItemUses.MagicianHairpin) Book.Enqueue("G06a");
                else if (item.ItemId == ItemUses.StakePuller) Book.Enqueue("G06b");
                else if (item.ItemId == ItemUses.UvLamp) Book.Enqueue("G06c");
            }
        }

        static bool IsExtra(string id)=>id.StartsWith("extra:",System.StringComparison.Ordinal);
        static bool IsLocked(string id) => LockedIds.Contains(id) || IsExtra(id);
        static bool HasShot(string id) => CloseUpIds.Contains(id) || IsExtra(id) && WaitingRoomHudProfile.Current.Extra(id)?.shot is RoomShot shot && shot!=RoomShot.Text;

        void Pump()
        {
            var b = Book;
            if (sequence)
            {
                if (closeUp.IsActive) WaitingRoomTutorialPanel.KeepVisible();
                // 다음 안내도 클로즈업이면 플레이어에게 돌아가지 않고 지금 장소에서 바로 이어 간다(사용자 2026-11-04).
                if (closeUp.HoldEnded && TryContinueCloseUp(b)) return;
                // 복귀와 원래 카메라 블렌드 복원까지 끝난 다음에만 다음 안내로 넘어간다.
                if (Time.unscaledTime < stepEndsAt || closeUp.IsBusy) return;
                if (!b.TryNext(false, IsLocked, out _)) { EndSequence(); return; }
            }
            else
            {
                // 앞 클로즈업이 플레이어 시점으로 돌아오고 원래 카메라 전환까지 끝난 뒤에만 다음 안내를 띄운다.
                if (closeUp.IsBusy) { hiddenAt = Time.unscaledTime; return; }
                if (WaitingRoomTutorialPanel.IsVisible) { hiddenAt = Time.unscaledTime; return; }
                // 기물을 처음 얻으면 가운데 배너(요약)가 먼저 나오고, 배너가 사라진 뒤 왼쪽 안내를 띄운다(2026-11-26 사용자).
                if (ItemPickupGuide.Busy) { hiddenAt = Time.unscaledTime; return; }
                // 앞 안내가 사라진 뒤 쉬는 시간은 패널 설정 파일의 "간격".
                if (Time.unscaledTime - hiddenAt < WaitingRoomTutorialPanel.Settings.Gap) return;
            }
            // 연계 중에는 연계·클로즈업 안내만 꺼낸다. 기물 안내 등은 끝난 뒤 시점·조작이 돌아오면 뜬다.
            // 연계·클로즈업 안내(조작 잠금)를 일반 안내보다 먼저 꺼낸다(예: 확정 직후 잠자기가 상호작용 안내 뒤로 밀리지 않게).
            bool blocked = !sequence && InputGate.IsBlocked;
            if (!b.TryNext(blocked, IsLocked, out var entry) && (sequence || !b.TryNext(blocked, null, out entry))) return;
            string body = WaitingRoomTutorialBook.Format(entry.body, interactKey, uvKey, dropKey);
            if (!IsLocked(entry.id))
            {
                // 패널이 아직 사라지는 중이면 다음 프레임에 다시 시도한다.
                if (!ShowEntry(entry, body, entry.seconds)) return;
                b.MarkDone(entry.id);
                return;
            }
            bool framed = HasShot(entry.id) && TryFocus(entry.id, out var pos, out var rot, out var focus) && closeUp.Begin(pos, rot, focus, IsShelfShot(entry.id));
            float seconds = framed ? WaitingRoomTutorialCamera.Total : IsExtra(entry.id) ? entry.seconds : TextLockSeconds;
            if (!ShowEntry(entry, body, seconds)) { closeUp.Stop(); return; }
            if (!sequence) { sequence = true; InputGate.SetBlocking(this, true); }
            // 소품실 안내는 들어서는 즉시 시작한다. 떠 있던 화면 위 알림(잠긴 문 해제 조건 등)은 잠시 내렸다가 안내가 끝나면 이어서 띄운다(2026-11-17 사용자).
            if (entry.id == ShelfId) WaitingRoomGuidePanel.Suspend();
            stepEndsAt = Time.unscaledTime + seconds;
            b.MarkDone(entry.id);
        }

        string BadgeFor(string template) => template.Contains("{interact}") ? interactKey : template.Contains("{uv}") ? uvKey : template.Contains("{drop}") ? dropKey : null;
        bool ShowEntry(TutorialEntry entry,string body,float seconds)
        {
            var cue=WaitingRoomHudProfile.Current.Cue(entry.id);
            return WaitingRoomTutorialPanel.ShowAs(cue?.role ?? RoomNotice.Guide,
                WaitingRoomTutorialBook.Format(entry.title, interactKey, uvKey, dropKey),body,seconds,BadgeFor(entry.body));
        }
        public static void RecallPresented(){if(Enabled && instance && instance.isActiveAndEnabled)Book.MarkDone("G11A");}
        bool TryContinueCloseUp(WaitingRoomTutorialBook b)
        {
            if (!b.TryNext(false, IsLocked, out var entry) || !HasShot(entry.id)
                || !TryFocus(entry.id, out var pos, out var rot, out var focus)) return false;
            if (!ShowEntry(entry, WaitingRoomTutorialBook.Format(entry.body, interactKey, uvKey, dropKey), WaitingRoomTutorialCamera.Total)) return false;
            if (!closeUp.Continue(pos, rot, focus)) return false;
            stepEndsAt = Time.unscaledTime + WaitingRoomTutorialCamera.Total;
            b.MarkDone(entry.id);
            return true;
        }

        /// <summary>연계 튜토리얼을 끝낸다(다 봤거나 시간대 전환·대기실 이탈·끄기). 시점과 조작을 돌려준다.</summary>
        void EndSequence()
        {
            if (closeUp != null) closeUp.Stop();
            WaitingRoomGuidePanel.Resume();
            if (!sequence) return;
            sequence = false;
            InputGate.SetBlocking(this, false);
            hiddenAt = Time.unscaledTime;
        }

        /// <summary>소품실 선반 안내: 바닥 경로를 돌지 않고 곧장 선반으로 날아간다(2026-11-18 사용자).</summary>
        bool IsShelfShot(string id) => id == ShelfId || (IsExtra(id) && WaitingRoomHudProfile.Current.Extra(id)?.shot == RoomShot.Shelf);

        /// <summary>안내가 가리키는 곳을 비출 카메라 자리.</summary>
        bool TryFocus(string id, out Vector3 pos, out Quaternion rot, out Vector3 point)
        {
            pos = default; rot = Quaternion.identity; point = default;
            var main = Camera.main;
            if (main == null) return false;
            if(IsExtra(id))
            {
                var step=WaitingRoomHudProfile.Current.Extra(id);
                if(step==null)return false;
                if(step.shot==RoomShot.SceneView)
                {
                    if(!step.hasPose)return false;
                    pos=step.position;rot=Quaternion.Euler(step.angles);point=step.focus;return true;
                }
                id=step.shot switch { RoomShot.Entrance=>"G11",RoomShot.Shop=>"N02",RoomShot.Board=>"N03",
                    RoomShot.Shelf=>"N04",RoomShot.Bed=>"N05",_=>null };
            }
            Bounds? focus = null;
            switch (id)
            {
                case "G11":
                    var box = gather != null ? gather.GetComponent<Collider>() : null;
                    if (box != null) focus = box.bounds;
                    break;
                case "N02":
                    var phone = FindFirstObjectByType<ShopPhone>();
                    if (phone == null) break;
                    var shop = RendererBounds(phone.transform);
                    var slot = FindFirstObjectByType<ShopDeliverySlot>();
                    if (slot != null) shop.Encapsulate(RendererBounds(slot.transform));
                    focus = shop;
                    break;
                case "N04":
                    var shelf = FindFirstObjectByType<HandoverShelfView>();
                    if (shelf != null) focus = RendererBounds(shelf.VisualRoot);
                    break;
                case "N03":
                    var board = FindFirstObjectByType<ScheduleBoardView>();
                    if (board == null) break;
                    // 스케줄표 창이 쓰는 클로즈업 자리를 그대로 쓴다.
                    // 단, 스케줄표를 옮긴 뒤 클로즈업 자리가 옛 위치에 남아 있으면(2026-11-17: 23m 떨어져 있었음) 쓰지 않고 스케줄표 앞에 새로 잡는다.
                    var boardCenter = RendererBounds(board.VisualRoot).center;
                    if (board.CloseUpPose != null && (board.CloseUpPose.position - boardCenter).sqrMagnitude < 6f * 6f
                        && Vector3.Dot(board.CloseUpPose.forward, (boardCenter - board.CloseUpPose.position).normalized) > .5f)
                    { pos = board.CloseUpPose.position; rot = board.CloseUpPose.rotation; point = boardCenter; return true; }
                    focus = RendererBounds(board.VisualRoot);
                    break;
                case "N05":
                    foreach (var bed in NightBed.AllBeds())
                        if (focus == null) focus = bed.Footprint;
                        else { var all = focus.Value; all.Encapsulate(bed.Footprint); focus = all; }
                    break;
                case "G10":
                    // 의료용 서비스는 상점 수화기에서 산다(사용자 2026-10-31: 승강기가 아니라 상점을 비춘다).
                    var servicePhone = FindFirstObjectByType<ShopPhone>();
                    if (servicePhone != null) focus = RendererBounds(servicePhone.transform);
                    break;
            }
            if (focus == null) return false;
            point = focus.Value.center;
            WaitingRoomTutorialCamera.FramePose(focus.Value, main.transform.position, out pos, out rot);
            return true;
        }

        static Bounds RendererBounds(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(root.position, Vector3.one);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>공연 중 다른 단원이 쓰러지면 다음 대기실에서 한 번 알린다.</summary>
        void WatchTeammates()
        {
            if (pendingTeammateDown || Book.IsDone("S02")) return;
            foreach (var player in NetworkPlayer.All)
                if (player != null && !player.IsLocal && (player.State == PlayerState.Fallen || player.State == PlayerState.Retired))
                { pendingTeammateDown = true; return; }
        }

        void Watch(PropCarry nextCarry, ExplorationState nextExploration)
        {
            if (carry != nextCarry)
            {
                if (carry != null) carry.RequestAnswered -= OnCarryAnswered;
                carry = nextCarry; lastHeldCount = -1;
                if (carry != null) carry.RequestAnswered += OnCarryAnswered;
            }
            if (exploration != nextExploration)
            {
                if (exploration != null) exploration.RequestAnswered -= OnExplorationAnswered;
                exploration = nextExploration;
                if (exploration != null) exploration.RequestAnswered += OnExplorationAnswered;
            }
        }

        void OnCarryAnswered(string text) { if (text == PropCarry.Explain(CarryRefusal.HandsFull)) Book.Enqueue("S03"); }
        // 도구 소진은 결과 문구가 아니라 결과 표시로 안다(문구는 사용자가 고칠 수 있다).
        void OnExplorationAnswered(string text)
        {
            if (exploration != null && exploration.LastUsedUp) Book.Enqueue("S04");
            OnCarryAnswered(text); // 열쇠 줍기에서 손이 가득 찬 경우
        }
        void OnInspected(ClueInspectable clue) { Book.Enqueue("G04"); Book.Enqueue("G07"); }
        void OnUvFound(UvMark mark) => Book.Enqueue("G07");
        void OnRevived(NetworkPlayer player) { if (player != null && player.IsLocal) pendingRevived = true; }

        void RefreshKeys()
        {
            InputActionAsset draft = null;
            try
            {
                draft = InputBindingPreferences.CreateDraft();
                var map = draft != null ? draft.FindActionMap("Common", false) : null;
                interactKey = Display(map?.FindAction("Interact", false), "F");
                uvKey = Display(map?.FindAction("UvLight", false), "우클릭");
                dropKey = Display(map?.FindAction("DropItem", false), "T");
            }
            catch (System.Exception e) { Debug.LogWarning("[Tutorial] 키 이름을 읽지 못해 기본값을 씁니다: " + e.Message); }
            finally { if (draft != null) Destroy(draft); }
        }

        static string Display(InputAction action, string fallback)
        {
            // 자판 배치 표시(한글 자판이면 'ㄹ')가 아니라 키 위치 이름(F)을 쓴다. 설정 화면의 키 이름과 같다.
            string path = action != null && action.bindings.Count > 0 ? action.bindings[0].effectivePath : "";
            string text = string.IsNullOrEmpty(path) ? "" : InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            return text switch { "RMB" or "Right Button" => "우클릭", "MMB" or "Middle Button" => "휠 클릭", _ => text };
        }
    }
}

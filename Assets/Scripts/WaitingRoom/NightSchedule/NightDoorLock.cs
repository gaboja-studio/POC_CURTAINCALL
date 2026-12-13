using System;
using CurtainCall.Campaign;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>
    /// 밤 정비 동안 대기실 문(로비 ↔ ⑥ 무대 입구 통로)을 잠근다. 2026-11-13 사용자: 밤에는 무대 입구 통로 셔터만 닫고 다른 철창은 열어 둔다. 기준: night-maintenance.md — 문이 잠기고 무대 입구 통로로 갈 수 없으며 탐색 제한 시간이 없다.
    /// 문은 공장식 롤링 셔터다. 밤이 되면 위에서 내려와 닫히고(셔터 판의 충돌체가 통로를 막음), 아침 쉬는 시간이 되면 말려 올라가 열린다.
    /// 움직이는 동안 경고등이 깜박인다. 잠김 여부는 모두에게 공유되는 런 상태(<see cref="CampaignRun.State"/>)로만 정하므로 네 화면이 같다.
    /// 타이머는 밤에 공용 상태가 None이라 따로 멈추지 않고, 화면 위쪽에 밤 정비 안내만 띄운다.
    /// </summary>
    public sealed class NightDoorLock : MonoBehaviour
    {
        [Tooltip("셔터 판 묶음. 위쪽 끝이 기준점이고, 세로 크기를 줄여 말려 올라간 모습을 낸다. 4단계 씬 구성 메뉴가 만든다.")]
        [SerializeField] Transform shutter;

        [Tooltip("잠겼을 때만 켜는 오브젝트(잠김 표지).")]
        [SerializeField] GameObject lockedDoor;

        [Tooltip("셔터가 움직이는 동안 깜박이는 경고등.")]
        [SerializeField] Renderer warningLamp;

        [Tooltip("다 닫히거나 열리는 데 걸리는 시간(초).")]
        [SerializeField, Min(.1f)] float moveSeconds = 2.5f;

        [Tooltip("다 열렸을 때 남는 셔터 세로 비율(말림 통 아래로 살짝 보이는 정도).")]
        [SerializeField, Range(.01f, 1f)] float openScale = .06f;

        [Tooltip("경고등 깜박임 간격(초).")]
        [SerializeField, Min(.05f)] float blinkSeconds = .25f;

        [Tooltip("밤 정비 동안 화면 위쪽에 띄우는 안내.")]
        [SerializeField] string notice = "현재 시간대의 탐색 잠금 설정이 켜져 있습니다";
        [SerializeField] bool showLegacyNotice = true;

        GUIStyle style;
        float closed; // 0 = 다 열림, 1 = 다 닫힘
        BoxCollider tutorialBarrier;
        Vector3 originalShutterPosition;
        bool shutterPositionSaved, tutorialProtected;

        /// <summary>지금 문이 잠겨 있는가(셔터가 내려오는 중 포함).</summary>
        public bool IsLocked { get; private set; }

        /// <summary>셔터가 다 내려와 통로가 막혔는가.</summary>
        public bool IsFullyClosed => closed >= 1f;

        /// <summary>잠김이 바뀌었다(true = 잠김).</summary>
        public event Action<bool> LockChanged;

        void OnEnable()
        {
            if (!shutterPositionSaved && shutter != null)
            { originalShutterPosition = shutter.localPosition; shutterPositionSaved = true; }
            // 튜토리얼 보호용 투명 벽(이 오브젝트에 붙는 충돌체)이 생기기 전에 위 공간을 잰다.
            if (shutter != null) RoomAboveShutter();
            // 씬이 열릴 때는 움직이지 않고 지금 상태로 바로 둔다(밤에 대기실로 돌아오면 이미 닫혀 있다).
            Apply(ShouldLock(), true);
            closed = IsLocked ? 1f : 0f;
            UpdateTutorialBarrier();
            Pose();
        }

        void Update()
        {
            bool locked = ShouldLock();
            if (locked != IsLocked) Apply(locked, false);
            if (UpdateTutorialBarrier()) Pose();

            float target = IsLocked ? 1f : 0f;
            if (!Mathf.Approximately(closed, target))
            {
                closed = Mathf.MoveTowards(closed, target, Time.deltaTime / moveSeconds);
                Pose();
            }
            if (warningLamp != null)
            {
                bool moving = !Mathf.Approximately(closed, target);
                warningLamp.enabled = !moving || Mathf.Repeat(Time.time, blinkSeconds * 2f) < blinkSeconds;
            }
        }

        /// <summary>연습실 통로 철창 이름. 최초 리허설 동안 이 철창만 열어 둔다(Task-097, 기획서 2장: 리허설·공연 입구 이동에 필요한 공간 외에는 철창).</summary>
        public const string RehearsalPassageName = "PracticeGate";

        /// <summary>무대 입구 통로 셔터 이름. 밤에는 이 문만 닫는다(2026-11-13 사용자). 나머지 철창은 첫 공연 전 동선 제한·새벽·데모 엔딩에만 닫힌다.</summary>
        public const string StageEntranceName = "NightSchedule";

        [SerializeField] string gateId;
        public string GateId => gateId;
        public void SetGateId(string id) => gateId = id;

        bool CannonPracticeSeal => gateId == RehearsalPassageName && WaitingRoomCannonRehearsal.IsActive
            && GameSettings.WaitingRoom.Tutorial.SealCannonPracticeExit;

        bool ShouldLock()
        {
            var run = CampaignRun.Instance;
            if (run == null) return false;
            var phase = run.State.Phase;
            if (CannonPracticeSeal) return true;
            // 무대 입구 통로 철창은 정비 시간에만 닫는다(탐색 잠금·리허설 동선 제한과 무관, Task-129).
            if (gateId == StageCorridorClosure.GateName) return StageCorridorClosure.IsClosed(run.State);
            if (WaitingRoomRehearsal.IsPreTutorialRestricted) return WaitingRoomRehearsal.IsGateLocked(gateId);
            // 첫 공연 뒤 대기실 튜토리얼이 끝날 때까지 연습실·작업실 철창은 닫아 둔다(2026-11-15 사용자).
            if (WaitingRoomRehearsal.IsFirstTutorialPending && WaitingRoomRehearsal.IsHeldThroughTutorial(gateId)) return true;
            if (phase == CampaignPhase.Dawn || phase == CampaignPhase.DemoEnding) return true;
            // 밤(탐색 잠금 시간대)에는 무대 입구 통로로 가는 길만 닫는다.
            return gateId == StageEntranceName && GameSettings.Base.Run.IsExplorationLocked(run.State);
        }

        /// <summary>실행 중에 만든 철창(<see cref="StageCorridorClosure"/>)을 연결한다. 꺼진 오브젝트에 붙인 직후, 켜기 전에 부른다.</summary>
        internal void Configure(Transform bars, bool legacyNotice)
        {
            shutter = bars;
            showLegacyNotice = legacyNotice;
        }

        bool UpdateTutorialBarrier()
        {
            bool protect = IsLocked && gateId != RehearsalPassageName && WaitingRoomRehearsal.IsFirstTutorialPending;
            if (protect == tutorialProtected) return false;
            tutorialProtected = protect;
            if (protect && tutorialBarrier == null && shutter != null && shutter.GetComponentInChildren<BoxCollider>(true) is BoxCollider panel)
            {
                Vector3 center = transform.InverseTransformPoint(panel.transform.TransformPoint(panel.center));
                float width = Mathf.Abs(transform.InverseTransformVector(panel.transform.TransformVector(Vector3.right * panel.size.x)).x);
                if (width > .01f) tutorialBarrier = RehearsalLockdownGate.CreateBarrier(transform, center.x, center.z, width);
            }
            if (tutorialBarrier != null) tutorialBarrier.enabled = protect;
            return true;
        }

        void Apply(bool locked, bool initial)
        {
            IsLocked = locked;
            if (lockedDoor != null) lockedDoor.SetActive(locked);
            if (initial) return;
            Debug.Log(locked ? "[NightSchedule] 밤 정비 — 대기실 문(셔터) 닫힘" : "[NightSchedule] 대기실 문(셔터) 열림");
            LockChanged?.Invoke(locked);
        }

        void Pose()
        {
            if (shutter == null) return;
            // 끝으로 갈수록 천천히 닿게 한다.
            float eased = Mathf.SmoothStep(0f, 1f, closed);
            float authoredHeight = originalShutterPosition.y;
            float raised = tutorialProtected && authoredHeight > .01f
                ? Mathf.Min(Mathf.Max(0f, GameSettings.WaitingRoom.Tutorial.LockdownGateHeight - authoredHeight), RoomAboveShutter()) : 0f;
            shutter.localPosition = originalShutterPosition + Vector3.up * raised;
            var scale = shutter.localScale;
            scale.y = Mathf.Lerp(openScale, 1f, eased) * (raised > 0f ? 1f + raised / authoredHeight : 1f);
            shutter.localScale = scale;
        }

        // 셔터 위 문틀·천장까지 남은 높이(2026-11-16 버그 리포트: 튜토리얼 동안 높인 셔터가 문틀·지붕을 뚫고 위로 솟음). 처음 한 번 잰다.
        float roomAbove = -1f;
        float RoomAboveShutter()
        {
            if (roomAbove >= 0f) return roomAbove;
            var top = shutter.parent != null ? shutter.parent.TransformPoint(originalShutterPosition) : originalShutterPosition;
            // 셔터 판 자신은 위로 쏜 광선에 걸리지 않게 건너뛴다(윗변 바로 아래에서 쏜다).
            float max = GameSettings.WaitingRoom.Tutorial.LockdownGateHeight;
            roomAbove = Mathf.Max(0f, RehearsalLockdownGate.CeilingAbove(top + Vector3.down * .05f, shutter, max + .05f) - .05f);
            return roomAbove;
        }

        void OnGUI()
        {
            if (!showLegacyNotice || !IsLocked || CampaignRun.Instance?.State.Phase == CampaignPhase.DemoEnding
                || CampaignRun.Instance?.State.Phase == CampaignPhase.Rehearsal) return;
            style ??= new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            const float width = 420, height = 32;
            GUI.Box(new Rect((Screen.width - width) / 2f, 10, width, height), notice, style);
        }
    }
}

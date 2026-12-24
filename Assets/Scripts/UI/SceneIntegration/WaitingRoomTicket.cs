using System.Globalization;
using CurtainCall.Campaign;
using CurtainCall.UI.RestTimerV28;
using CurtainCall.WaitingRoom;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CurtainCall.UI.SceneIntegration
{
    // Presentation only. All gameplay values come from the same snapshot as the timer sound cues.
    internal sealed class WaitingRoomTicket
    {
        internal const string Path = "WaitingRoomTicket/";
        static readonly Color32 Gold = new(255, 206, 118, 255);
        static readonly Color32 Ivory = new(255, 239, 209, 255);
        static readonly Color32 Wine = new(121, 29, 50, 255);
        static readonly Color32 Alert = new(218, 50, 69, 255);
        static readonly Color32 Hot = new(255, 116, 100, 255);
        // Reserve the actual screen edge across the two different canvas scalers.
        static RectTransform activeFunds;
        static RectTransform activeStub;
        readonly RectTransform fundsPanel, stubPanel;

        // The shop ticket shows the balance itself and covers the timer stub, so hide this HUD while it is open.
        internal static bool ShopOpen;

        internal static Vector2 FitAnnouncement(RectTransform card, Vector2 position)
        {
            if (!activeStub || !activeStub.gameObject.activeInHierarchy || !activeFunds) return position;
            var parent = (RectTransform)card.parent;
            var ticketEdge = parent.InverseTransformPoint(activeStub.TransformPoint(new Vector3(activeStub.rect.xMax, activeStub.rect.yMin)));
            var fundsEdge = parent.InverseTransformPoint(activeFunds.TransformPoint(activeFunds.rect.min));
            Vector2 pivot = (Vector2)card.localPosition + position - card.anchoredPosition;
            const float gap = 16f;
            if (pivot.y + card.rect.yMax <= ticketEdge.y - gap) return position;
            float min = ticketEdge.x + gap - card.rect.xMin;
            float max = fundsEdge.x - gap - card.rect.xMax;
            if (min <= max) position.x += Mathf.Clamp(pivot.x, min, max) - pivot.x;
            else position.y += ticketEdge.y - gap - pivot.y - card.rect.yMax;
            return position;
        }

        internal static float FundsClearance(RectTransform parent)
        {
            if (!activeFunds || !activeFunds.gameObject.activeInHierarchy) return 0;
            Vector3 bottom = activeFunds.TransformPoint(activeFunds.rect.min);
            return parent.rect.yMax - parent.InverseTransformPoint(bottom).y + 16;
        }

        readonly TMP_FontAsset font;
        readonly RectTransform root;
        readonly Canvas canvas;
        readonly RawImage tab, meter;
        readonly TMP_Text time, day, title, goal, count, balance;
        int previousDay = -1, previousCount = -1, previousTotal = -1;
        long? previousFunds;
        bool previousNight, hadFunds;
        RestTimerVisualState previousVisual;
        int previousSecond = -1;
        RestTimerMode previousMode;

        public WaitingRoomTicket(Transform owner)
        {
            root = new GameObject("WaitingRoomTicket", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler)).GetComponent<RectTransform>();
            root.SetParent(owner, false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            font = Resources.Load<TMP_FontAsset>("Fonts/SettingsUi/Pretendard-SemiBold SDF") ?? TMP_Settings.defaultFontAsset;
            var stub = Plate("stub", root, 22, 28, 382, 79).rectTransform;
            stubPanel = stub;
            tab = Plate("tab", stub, 0, 0, 382, 79);
            time = Text("Time", stub, 12, 12, 108, 35, 30);
            day = Text("ClosingDay", stub, 10, 46, 112, 23, 14);
            title = Text("Phase", stub, 143, 10, 214, 25, 16, TextAlignmentOptions.MidlineLeft);
            goal = Text("Objective", stub, 143, 37, 149, 26, 17, TextAlignmentOptions.MidlineLeft);
            count = Text("Group", stub, 322, 36, 46, 26, 18);
            meter = Plate(null, stub, 143, 68, 212, 3);
            var funds = Plate("funds", root, -234, 28, 212, 57).rectTransform;
            fundsPanel = funds;
            funds.anchorMax = funds.anchorMin = Vector2.one;
            var caption = Text("Caption", funds, 54, 13, 65, 30, 14, TextAlignmentOptions.MidlineLeft);
            caption.text = "공동 자금";
            caption.color = Gold;
            balance = Text("Balance", funds, 118, 11, 69, 34, 21, TextAlignmentOptions.MidlineRight);
            balance.text = "—";
        }

        static T Element<T>(string name, RectTransform parent, float x, float top, float width, float height) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.up;
            rt.anchoredPosition = new Vector2(x, -top);
            rt.sizeDelta = new Vector2(width, height);
            var graphic = go.AddComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }

        static RawImage Plate(string key, RectTransform parent, float x, float top, float width, float height)
        {
            var image = Element<RawImage>(key ?? "Progress", parent, x, top, width, height);
            if (key != null) image.texture = Resources.Load<Texture2D>(Path + key);
            return image;
        }

        TMP_Text Text(string name, RectTransform parent, float x, float top, float width, float height, float size,
            TextAlignmentOptions align = TextAlignmentOptions.Midline)
        {
            var label = Element<TextMeshProUGUI>(name, parent, x, top, width, height);
            label.font = font;
            label.color = Ivory;
            label.alignment = align;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = 10;
            return label;
        }

        public static ExplorationGate FocusedTool => ShopReach.Focused is ExplorationGate gate && gate &&
            !gate.Opened && gate.IsAvailable && !ExplorationTargets.ToolsBlocked && !string.IsNullOrEmpty(gate.ToolId)
            && gate.ToolId != ItemUses.VideoTape ? gate : null;

        static readonly string[] BaseLayers = { "00_Shadow", "10_Body", "20_Frame" };

        public static void StyleSlot(RectTransform slot, bool active, bool selected, bool suggested)
        {
            var layer = slot.Find("TicketFrame");
            if (!layer && !active) return;
            if (!layer)
            {
                var created = Element<RawImage>("TicketFrame", slot, 0, 0, 0, 0).rectTransform;
                created.anchorMin = Vector2.zero;
                created.anchorMax = Vector2.one;
                created.SetAsFirstSibling();
                layer = created;
            }
            foreach (string name in BaseLayers)
            {
                var part = slot.Find(name);
                if (part && part.TryGetComponent<Image>(out var image)) image.enabled = !active;
            }
            var highlight = slot.Find("40_Selected");
            if (highlight && highlight.TryGetComponent<Image>(out var rim)) rim.enabled = !active && selected;
            layer.gameObject.SetActive(active);
            if (active)
                layer.GetComponent<RawImage>().texture = Resources.Load<Texture2D>(Path + (selected ? "held" : suggested ? "suggest" : "empty"));
        }

        public void Hide()
        {
            if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            Hide();
            if (root) Object.Destroy(root.gameObject);
        }

#if UNITY_EDITOR
        // Render examples in Game view without advancing the campaign or changing any replicated data.
        static WaitingRoomTicket preview;
        const string Menu = "Curtain Call/HUD/대기실 A안/";
        [UnityEditor.MenuItem(Menu + "1 아침")] static void Morning() => Preview(1);
        [UnityEditor.MenuItem(Menu + "2 자금 감소")] static void Spend() => Preview(2);
        [UnityEditor.MenuItem(Menu + "3 공연 임박")] static void Hurry() => Preview(3);
        [UnityEditor.MenuItem(Menu + "4 밤 정비")] static void Night() => Preview(4);
        [UnityEditor.MenuItem(Menu + "0 실제 HUD로 복귀")]
        static void EndPreview()
        {
            preview?.Dispose();
            preview = null;
        }

        static void Preview(int sample)
        {
            if (!Application.isPlaying)
            {
                Debug.Log("Play 모드에서 대기실 HUD를 미리 볼 수 있습니다.");
                return;
            }
            if (preview == null || !preview.root) preview = new WaitingRoomTicket(null);
            bool night = sample == 4;
            var state = new CampaignSnapshot
            {
                Day = 2, Phase = night ? CampaignPhase.Night : CampaignPhase.RestTime,
                Rest = night ? RestKind.None : RestKind.Morning,
                TimeRemaining = night ? 0 : sample == 3 ? 3 : 234,
                Timer = night ? RestTimerState.Unlimited : RestTimerState.Running,
                ReadyCount = 2, RequiredCount = 4
            };
            preview.Show(state, 300, sample == 3 ? 3 : 1, 4, sample == 2 ? 750 : 1200, sample == 2, sample);
        }
#endif

        public void Show(in CampaignSnapshot state, float duration, int gathered, int alive, long? funds, bool spent, int sample = 0)
        {
#if UNITY_EDITOR
            if (preview != null && preview.root && this != preview)
            {
                Hide();
                return;
            }
#endif
            activeFunds = fundsPanel;
            activeStub = stubPanel;
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            if (canvas.enabled == ShopOpen) canvas.enabled = !ShopOpen;
            var snapshot = RestTimer.Read(state, duration);
            var visual = RestTimerPresentation.Evaluate(snapshot);
            bool night = state.Phase == CampaignPhase.Night;
            bool waiting = state.Timer == RestTimerState.WaitingForExit;
            bool unlimited = visual == RestTimerVisualState.Unlimited;
            bool urgent = visual is RestTimerVisualState.Warning or RestTimerVisualState.Critical or RestTimerVisualState.Expired;
            int inside = night ? state.ReadyCount : gathered;
            int total = night ? state.RequiredCount : alive;
            bool complete = total > 0 && inside >= total;
            if (string.IsNullOrEmpty(count.text) || previousCount != inside || previousTotal != total)
            {
                count.text = total > 0 ? $"{inside}/{total}" : "—";
                previousCount = inside;
                previousTotal = total;
            }
            int second = Mathf.CeilToInt(state.TimeRemaining);
            if (previousDay != state.Day || previousNight != night || second != previousSecond || previousMode != snapshot.mode || visual != previousVisual)
            {
                time.text = waiting ? (night ? "밤 정비" : "안내 중") : unlimited ? (night ? "밤 정비" : "무제한") : RestTimerPresentation.FormatRemaining(snapshot);
                day.text = night ? $"{state.Day}일차" : RestTimerView.FormatDay(state.Day);
                previousDay = state.Day;
                previousSecond = second;
                previousMode = snapshot.mode;
                previousNight = night;
                previousVisual = visual;
            }
            bool chase = sample == 0 && CurtainCall.WaitingRoom.Pursuit.PursuitQuest.IsVisible;
            bool tutorial = waiting || visual == RestTimerVisualState.Paused;
            var gate = sample == 0 ? FocusedTool : null;
            bool tool = gate;
            title.text = chase ? "추격 중" : waiting ? "안내 진행 중" : night ? "취침 준비" : state.IsFinalMorning ? "폐막 당일" :
                tutorial ? "안내 진행 중" : urgent ? "공연 임박" : tool ? "대기실 탐색" :
                state.PerformanceIndex == 0 ? "첫 공연 준비" : "다음 공연 준비";
            goal.text = chase ? "추격자를 피하세요" : waiting ? "안내를 완료하세요" : night ? (complete ? "전원 취침 완료" : "침대에 누워 휴식") :
                state.IsFinalMorning ? "탈출로로 이동" : tutorial ? "안내를 완료하세요" :
                complete ? "전원 집결 완료" : urgent ? "무대 입구로 복귀" :
                tool ? "도구 확인" : "무대 입구에 집결";
            tab.color = urgent || chase ? Alert : night ? new Color32(37, 48, 75, 255) : Wine;
            title.color = meter.color = urgent || chase ? Hot : Gold;
            float fill = unlimited ? (total > 0 ? Mathf.Clamp01((float)inside / total) : 0f) : RestTimerPresentation.Fill(snapshot);
            meter.rectTransform.sizeDelta = new Vector2(212 * fill, 3);
            if (!hadFunds || previousFunds != funds)
            {
                balance.text = funds?.ToString("N0", CultureInfo.InvariantCulture) ?? "—";
                previousFunds = funds;
                hadFunds = true;
            }
            balance.color = spent ? Hot : Ivory;
        }

    }
}


using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CurtainCall.UI.SceneIntegration.Tests
{
    public sealed class WaitingRoomHudPlayTests
    {
        const string Room = "Assets/Scenes/InGame/WaitingRoom/WaitingRoom.unity";
        const string Common = "Assets/Scenes/InGame/UI/CommonWaitingRoomUI.unity";
        Component campaign, ui, actor, other;
        Behaviour director;
        static Type T(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
        static object Get(object target, string name) => target.GetType().GetProperty(name) is PropertyInfo property ? property.GetValue(target) : target.GetType().GetField(name).GetValue(target);
        static object Call(object target, string name, params object[] args) => target.GetType().GetMethods().Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(target, args);
        static Component Find(string type) => Object.FindFirstObjectByType(T(type)) as Component;
        static Component View(object target, string name) => (Component)Get(target, name);
        static string Text(Component target) => string.Join(" ", target.GetComponentsInChildren<TMP_Text>(true).Select(t => t.text));
        static object Private(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        Component Actor(string name, Vector3 position)
        {
            var root = new GameObject(name); Object.DontDestroyOnLoad(root);
            var mover = root.AddComponent(T("CurtainCall.Player.PlayerMover"));
            mover.GetType().GetProperty("Simulated").SetValue(mover, false);
            Call(mover, "SetStartPose", position, Quaternion.identity);
            return mover;
        }
        IEnumerator WaitFor(Func<bool> predicate)
        {
            float deadline = Time.realtimeSinceStartup + 30;
            while (!predicate() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(predicate(), "HUD scene did not reach the expected state within 30 seconds.");
        }
        [UnitySetUp]
        public IEnumerator Open()
        {
            actor = Actor("LocalHudTest", new Vector3(-2, .1f, 67));
            actor.gameObject.AddComponent(T("CurtainCall.Player.PlayerInputReader"));
            other = Actor("OtherHudTest", new Vector3(2, .1f, 67));
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Room, new LoadSceneParameters(LoadSceneMode.Single));
            director = Find("CurtainCall.SpaceLink.SpaceLinkDirector") as Behaviour;
            if (director != null) director.enabled = false;
            campaign = Find("CurtainCall.Campaign.CampaignRun");
            yield return null;
            Assert.IsTrue((bool)Call(campaign, "StartOfflineRun"));
            Assert.IsTrue((bool)Call(campaign, "EndIntro"));
            if (Get(Get(campaign, "State"), "Phase").ToString() == "Rehearsal")
                Assert.IsTrue((bool)Call(campaign, "EndRehearsal"));
            Assert.IsTrue((bool)Call(campaign, "EndPerformance"));
            yield return WaitFor(() => Find("CurtainCall.UI.SceneIntegration.CommonWaitingRoomUI") != null);
            ui = Find("CurtainCall.UI.SceneIntegration.CommonWaitingRoomUI");
            if (Get(Get(campaign, "State"), "Timer").ToString() == "WaitingForExit")
                Call(campaign, "NotifyTutorialDone");
            yield return WaitFor(() => ui.transform.Find("WaitingRoomTicket") is Transform root && root.gameObject.activeInHierarchy);
            var spawn = Find("CurtainCall.Network.PlayerSync.PlayerSpawnPoints");
            object[] pose = { 0, Vector3.zero, Quaternion.identity };
            Assert.IsTrue((bool)Call(spawn, "TryGetSlotPose", pose));
            var position = (Vector3)pose[1];
            var rotation = (Quaternion)pose[2];
            Call(actor, "SetStartPose", position, rotation);
            // The offline test actors have no network camera rig. Use the scene camera at eye level.
            foreach (var driver in Camera.main.GetComponents<Behaviour>())
                if (driver.GetType().Name == "CinemachineBrain") driver.enabled = false;
            Camera.main.transform.SetPositionAndRotation(position + Vector3.up * 1.55f, rotation);
            yield return new WaitForSecondsRealtime(.5f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RealRoom_ClockFundsInventoryAndGatherReadGameState()
        {
            var hud = Get(ui, "Hud");
            var clock = View(hud, "Clock");
            var legacyInventory = View(hud, "Inventory");
            yield return WaitFor(() => Find("CurtainCall.UI.SceneIntegration.CommonInventoryUI") != null);
            var inventoryUi = Find("CurtainCall.UI.SceneIntegration.CommonInventoryUI");
            var inventory = View(inventoryUi, "slots");
            void AssertInventory(int heldCount, int selectedIndex, string label)
            {
                Assert.AreEqual(0, legacyInventory.GetComponent<CanvasGroup>().alpha, "구형 HUD와 실제 소지 UI가 중복 표시되면 안 된다.");
                Assert.AreEqual(1, ((CanvasGroup)Get(inventoryUi, "group")).alpha);
                Assert.AreEqual(1, inventory.GetComponent<CanvasGroup>().alpha);
                Assert.AreEqual(2, Get(inventory, "SlotCount"), "소지 UI는 기획에 맞게 1–2번만 표시한다.");
                var inventoryRect = (RectTransform)inventory.transform;
                Assert.AreEqual(new Vector2(1, 0), inventoryRect.anchorMin);
                Assert.AreEqual(new Vector2(1, 0), inventoryRect.pivot);
                var carryState = Find("CurtainCall.WaitingRoom.PropCarry");
                ulong localId = (ulong)Get(carryState, "LocalClientId");
                Assert.AreEqual(heldCount, ((IEnumerable)Call(carryState, "Held", localId)).Cast<object>().Count());
                int capacity = (int)Call(carryState, "Slots", localId);
                for (int i = 0; i < 2; i++)
                {
                    var slot = (Component)Call(inventory, "GetSlot", i);
                    Assert.AreEqual(i < capacity ? 1f : .35f, slot.GetComponent<CanvasGroup>().alpha);
                    Assert.AreEqual(i < capacity ? (i + 1).ToString() : $"{i + 1} 잠금", ((TMP_Text)Private(slot, "keyText")).text);
                    var icon = (UnityEngine.UI.Image)Private(slot, "itemIcon");
                    Assert.AreEqual(i < heldCount, icon.enabled);
                    if (i < heldCount) Assert.IsNotNull(icon.sprite);
                    Assert.AreEqual(string.Empty, ((TMP_Text)Private(slot, "quantityText")).text);
                    var frame = ((Component)slot).transform.Find("TicketFrame").GetComponent<UnityEngine.UI.RawImage>();
                    Assert.IsTrue(frame.isActiveAndEnabled);
                    Assert.IsNotNull(frame.texture);
                    Assert.AreEqual(i < heldCount && i == selectedIndex, frame.texture.name == "held");
                }
                Assert.AreEqual(label, ((TMP_Text)Get(inventoryUi, "selectedLabel")).text);
            }
            // v2.8: 실제 남은 시간과 D-N/시간대만 표시하고 기존 W1은 숨긴다.
            Assert.IsFalse(clock.gameObject.activeSelf, "옛 W1 시계는 숨긴다");
            var dayClock = Get(ui, "RestTimerDisplay");
            Assert.IsNotNull(dayClock);
            Assert.AreEqual(true, Get(dayClock, "IsShown"));
            string dayText = (string)T("CurtainCall.UI.SceneIntegration.RestTimerView").GetMethod("FormatDay")
                .Invoke(null, new[] { Get(Get(campaign, "State"), "Day") });
            Assert.AreEqual(dayText, Get(dayClock, "DayText"));
            StringAssert.Contains(":", (string)Get(dayClock, "RemainingText"));
            Assert.AreEqual("Limited", Get(Get(dayClock, "Snapshot"), "mode").ToString());
            Assert.IsNotNull(((Component)dayClock).GetComponent(T("CurtainCall.UI.RestTimerV28.RestTimerView")), "제공 패키지 프리팹을 사용한다");
            Assert.IsFalse(((Component)Get(ui, "DayClockDisplay")).gameObject.activeSelf);
            Assert.AreSame(clock.transform.parent, ((Component)dayClock).transform.parent, "같은 HUD 자리에 붙인다");
            Assert.AreEqual(true, Get(View(hud, "Funds"), "HasValidData"));
            var rewards = Find("CurtainCall.Reward.PerformanceRewards");
            StringAssert.Contains(((long)Get(rewards, "Balance")).ToString("N0", System.Globalization.CultureInfo.InvariantCulture), Text(View(hud, "Funds")));
            var ticket = ((Component)ui).transform.Find("WaitingRoomTicket");
            Assert.IsTrue(ticket.gameObject.activeInHierarchy);
            Assert.AreEqual(dayText, Text(ticket.Find("stub/ClosingDay")));
            Assert.AreEqual(Get(dayClock, "RemainingText"), Text(ticket.Find("stub/Time")));
            Assert.AreEqual(((long)Get(rewards, "Balance")).ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                Text(ticket.Find("funds/Balance")));
            Assert.AreEqual("Running", Get(Get(campaign, "State"), "Timer").ToString(), "M2: 쉬는 시간 시작부터 흐른다");
            Assert.IsNull(GameObject.Find("ExplorationTimerCanvas"));
            Assert.IsNull(Find("CurtainCall.WaitingRoom.SharedFundsView"));
            yield return new WaitForSecondsRealtime(.2f);
            System.IO.Directory.CreateDirectory(".harness/local");
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(".harness/local/resttimer-day.png"));
            yield return null;
            var manager = T("CurtainCall.UI.SceneIntegration.HudUIManager").GetProperty("Current").GetValue(null);
            var feedback = (Component)Call(manager, "ShowFeedback", "공동 자금이 감소했습니다", ui.transform, "구매 완료", (float?)2f);
            yield return new WaitForSecondsRealtime(.35f);
            var fundsBounds = new Vector3[4];
            var feedbackBounds = new Vector3[4];
            ((RectTransform)ticket.Find("funds")).GetWorldCorners(fundsBounds);
            ((RectTransform)feedback.transform).GetWorldCorners(feedbackBounds);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(".harness/local/ticket-feedback.png"));
            Assert.Less(feedbackBounds[1].y, fundsBounds[0].y, "구매 알림은 공동 자금 아래에 표시한다");
            yield return null;
            var carry = Find("CurtainCall.WaitingRoom.PropCarry");
            Assert.AreEqual(false, Get(carry, "ShowLegacyHud"));
            const string emptyHand = ""; // 864a2877: 빈손이면 이름 칸을 비우고, 손에 든 도구는 손 아이콘으로 표시한다
            AssertInventory(0, -1, emptyHand);
            ulong me = (ulong)Get(carry, "LocalClientId");
            var itemType = T("CurtainCall.WaitingRoom.PropItem");
            object Item(int uid, string id) => Activator.CreateInstance(itemType, uid, id, id, -1); // 선택 인자는 리플렉션이 채우지 않는다.
            // 2026-11-01: 빈손일 때 받은 도구만 자동으로 손에 든다. 이미 손에 든 도구가 있으면 슬롯에만 넣는다.
            Assert.AreEqual("None", Call(carry, "Receive", me, Item(7001, "magician-hairpin")).ToString());
            yield return null;
            AssertInventory(1, 0, "마술사의 머리핀");
            Assert.AreEqual("None", Call(carry, "Receive", me, Item(7002, "stake-puller")).ToString());
            yield return null;
            AssertInventory(2, 0, "마술사의 머리핀");
            // 실제 소지 UI는 구형 HUD의 4초 자동 숨김 대신 계속 표시된다.
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(".harness/local/ticket-items.png"));
            yield return new WaitForSecondsRealtime(4.1f);
            AssertInventory(2, 0, "마술사의 머리핀");
            Call(carry, "RequestSelectSlot", 1); yield return null;
            AssertInventory(2, 1, "천막 말뚝 뽑개");
            Call(carry, "RequestSelectSlot", 1); yield return null;
            AssertInventory(2, -1, emptyHand); // 같은 칸을 다시 누르면 집어넣는다.
            Call(carry, "RequestDrop"); yield return null;
            AssertInventory(2, -1, emptyHand); // 고른 칸이 없으면 버리지 않는다.
            Call(carry, "RequestSelectSlot", 1); yield return null;
            Call(carry, "RequestDrop"); yield return null;
            AssertInventory(1, -1, emptyHand);

            var gather = View(hud, "Gather");
            Assert.AreEqual(0, gather.GetComponent<CanvasGroup>().alpha);
            var zone = Find("CurtainCall.WaitingRoom.StageEntranceGather");
            var bounds = zone.GetComponent<BoxCollider>().bounds;
            Call(actor, "SetStartPose", bounds.center - Vector3.up * .5f, Quaternion.identity);
            Physics.SyncTransforms();
            yield return WaitFor(() => gather.GetComponent<CanvasGroup>().alpha == 1 && Text(gather).Contains("1 / 2"));
            Assert.AreEqual(1, gather.GetComponent<CanvasGroup>().alpha);
            StringAssert.Contains("1 / 2", Text(gather));
            Assert.IsTrue((bool)Call(campaign, "NotifyAllAtStageEntrance"));
            Assert.IsTrue((bool)Call(campaign, "EndPerformance"));
            yield return null;
            Assert.IsFalse(clock.gameObject.activeSelf, "기존 W1 시계는 밤에도 숨겨야 한다.");
            var nightClock = Get(ui, "RestTimerDisplay");
            Assert.AreEqual(true, Get(nightClock, "IsShown"), "밤 정비에도 타이머를 보인다");
            yield return WaitFor(() => Get(Get(nightClock, "Snapshot"), "timeOfDay").ToString() == "Night");
            if (Get(Get(campaign, "State"), "Timer").ToString() == "WaitingForExit")
            {
                Assert.AreEqual("밤 정비", Text(ui.transform.Find("WaitingRoomTicket/stub/Time")));
                Assert.AreEqual("안내 진행 중", Text(ui.transform.Find("WaitingRoomTicket/stub/Phase")));
                Call(campaign, "NotifyTutorialDone");
            }
            bool unlimited = Get(Get(campaign, "State"), "Timer").ToString() == "Unlimited";
            yield return WaitFor(() => Get(Get(nightClock, "Snapshot"), "mode").ToString() == (unlimited ? "Unlimited" : "Limited"));
            Assert.AreEqual("Night", Get(Get(nightClock, "Snapshot"), "timeOfDay").ToString());
            var nightBanner = (RectTransform)View(Private(ui, "notifications"), "Banner").transform;
            var timerBounds = new Vector3[4]; var bannerBounds = new Vector3[4];
            var stub = (RectTransform)((Component)ui).transform.Find("WaitingRoomTicket/stub");
            Assert.AreEqual(unlimited ? "밤 정비" : (string)Get(nightClock, "RemainingText"), Text(stub.Find("Time")));
            Assert.AreEqual("취침 준비", Text(stub.Find("Phase")));
            stub.GetWorldCorners(timerBounds);
            nightBanner.GetWorldCorners(bannerBounds);
            Assert.IsTrue(bannerBounds[0].x > timerBounds[2].x || bannerBounds[2].x < timerBounds[0].x
                || bannerBounds[1].y < timerBounds[0].y || bannerBounds[0].y > timerBounds[2].y,
                "밤 정비 알림이 타이머를 가리지 않는다.");
            yield return new WaitForSecondsRealtime(.2f);
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(".harness/local/resttimer-night.png"));
            yield return null;
            Assert.IsTrue(View(hud, "Funds").gameObject.activeSelf);
            Assert.AreEqual(0, gather.GetComponent<CanvasGroup>().alpha);
        }

        [UnityTest]
        public IEnumerator AnnouncementsAndRepeatedSpaceRegistration_DoNotDuplicateHud()
        {
            var announcer = Find("CurtainCall.WaitingRoom.ExplorationTimerAnnouncer");
            announcer.GetType().GetMethod("Raise", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(announcer, new object[] {30, false});
            yield return new WaitForSecondsRealtime(.3f);
            yield return WaitFor(() => View(ui, "CurrentBroadcast").gameObject.activeInHierarchy);
            yield return new WaitForSecondsRealtime(.3f);
            var banner = View(ui, "CurrentBroadcast");
            ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(".harness/local/ticket-announcement.png"));
            Assert.AreEqual(true, banner.gameObject.activeInHierarchy);
            var ticketBounds = new Vector3[4];
            var noticeBounds = new Vector3[4];
            ((RectTransform)ui.transform.Find("WaitingRoomTicket/stub")).GetWorldCorners(ticketBounds);
            ((RectTransform)banner.transform).GetWorldCorners(noticeBounds);
            Assert.IsTrue(noticeBounds[0].x > ticketBounds[2].x || noticeBounds[1].y < ticketBounds[0].y,
                "공연 안내와 입장권이 겹치면 안 된다.");
            StringAssert.Contains("30초", Text(banner));
            announcer.GetType().GetMethod("Raise", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(announcer, new object[] {60, true});
            yield return new WaitForSecondsRealtime(.3f);
            yield return WaitFor(() => View(ui, "CurrentBroadcast").gameObject.activeInHierarchy);
            banner = View(ui, "CurrentBroadcast");
            StringAssert.Contains("1분", Text(banner));
            // 소집 종소리는 사운드 카탈로그의 UI-104 큐로 재생한다(임시 합성음 대체).
            var catalog = Resources.Load<ScriptableObject>("Settings/Sound/SoundCatalog");
            Assert.IsNotNull(catalog, "Recall bell cue catalog is missing.");
            Assert.AreEqual(true, catalog.GetType().GetMethod("Find").Invoke(catalog, new object[] {"UI-104"}) != null, "Recall bell cue UI-104 must exist.");
            var binding = Find("CurtainCall.UI.SceneIntegration.WaitingRoomUiBinding") as Behaviour;
            binding.enabled = false;
            yield return WaitFor(() => !SceneManager.GetSceneByPath(Common).isLoaded);
            binding.enabled = true;
            yield return WaitFor(() => SceneManager.GetSceneByPath(Common).isLoaded && Find("CurtainCall.UI.SceneIntegration.CommonWaitingRoomUI") != null && Find("CurtainCall.UI.SceneIntegration.CommonWaitingRoomUI") != ui);
            yield return null;
            Assert.AreEqual(1, Object.FindObjectsByType(T("CurtainCall.UI.SceneIntegration.CommonWaitingRoomUI"), FindObjectsSortMode.None).Length);
            var registeredUi = Find("CurtainCall.UI.SceneIntegration.CommonWaitingRoomUI");
            Assert.AreEqual(true, Get(Get(registeredUi, "RestTimerDisplay"), "IsShown"), "다시 붙은 HUD도 타이머를 보인다");
            Assert.AreEqual(1, Object.FindObjectsByType(T("CurtainCall.UI.SceneIntegration.CommonInventoryUI"), FindObjectsSortMode.None).Length);
            announcer.GetType().GetMethod("Raise", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(announcer, new object[] {30, false});
            yield return new WaitForSecondsRealtime(.3f);
            var registeredBanner = View(registeredUi, "CurrentBroadcast");
            Assert.AreEqual(true, registeredBanner.gameObject.activeInHierarchy);
            StringAssert.Contains("30초", Text(registeredBanner));
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (campaign != null) Call(campaign, "StopOfflineRun");
            foreach (string type in new[] { "CurtainCall.WaitingRoom.ScheduleBoard", "CurtainCall.WaitingRoom.WaitingRoomShop", "CurtainCall.WaitingRoom.PropCarry",
                "CurtainCall.Campaign.CampaignRun", "CurtainCall.Reward.PerformanceRewards", "CurtainCall.SpaceLink.SpaceLinkDirector", "CurtainCall.Network.Session.NetworkSessionManager" })
            {
                var target = Find(type);
                if (target != null) Object.Destroy(target.gameObject);
            }
            if (actor != null) Object.Destroy(actor.gameObject);
            if (other != null) Object.Destroy(other.gameObject);
            yield return null;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/InGame/Start.unity", new LoadSceneParameters(LoadSceneMode.Single));
        }
    }
}

using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace CurtainCall.UI.SceneIntegration.Tests
{
    public sealed partial class DevStartLauncherPlayTests
    {
        static Button TicketButtonNamed(string prefix) => GameObject.Find("BackstageShop").GetComponentsInChildren<Button>()
            .LastOrDefault(b => b.name.StartsWith(prefix));
        static void AssertOnScreen(GameObject card)
        {
            Assert.IsNotNull(card);
            var corners = new Vector3[4];
            ((RectTransform)card.transform).GetWorldCorners(corners);
            Assert.GreaterOrEqual(corners[0].x, 0); Assert.GreaterOrEqual(corners[0].y, 0);
            Assert.LessOrEqual(corners[2].x, Screen.width); Assert.LessOrEqual(corners[2].y, Screen.height);
        }

        [UnityTest]
        public IEnumerator Ticket_PurchaseNeedsConfirmation_AndClaimShowsItemCardOnScreen()
        {
            yield return Launch(2, "Morning", 0, "Tightrope", "WaitingRoom"); SeedShopFunds(1000);
            yield return OpenShop();
            var shop = Static("CurtainCall.WaitingRoom.WaitingRoomShop", "Instance");
            var phone = Find("CurtainCall.WaitingRoom.ShopPhone");
            var hud = ((Component)Find("CurtainCall.UI.SceneIntegration.CommonWaitingRoomUI")).transform.Find("WaitingRoomTicket").GetComponent<Canvas>();
            long before = (long)Get(shop, "Balance");
            Assert.IsFalse(hud.enabled, "상점이 덮는 상단 HUD는 상점이 열린 동안 숨긴다");

            TicketButtonNamed("구매").onClick.Invoke(); yield return null; yield return null;
            Assert.IsNotNull(TicketButtonNamed("구매 확정"));
            Assert.AreEqual(before, (long)Get(shop, "Balance"), "확정 전에는 자금을 쓰지 않는다");
            TicketButtonNamed("취소").onClick.Invoke(); yield return null; yield return null;
            Assert.IsNull(TicketButtonNamed("구매 확정"));
            Assert.AreEqual(before, (long)Get(shop, "Balance"));
            Assert.AreEqual(true, Get(phone, "IsOpen"), "취소는 확인창만 닫는다");

            TicketButtonNamed("구매").onClick.Invoke(); yield return null; yield return null;
            TicketButtonNamed("구매 확정").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.5f);
            Assert.Less((long)Get(shop, "Balance"), before);
            var orders = ((IEnumerable)Get(shop, "Waiting")).Cast<object>().ToArray();
            Assert.AreEqual(1, orders.Length);

            Call(phone, "SetOpen", false);
            yield return new WaitForSecondsRealtime(.5f);
            Assert.IsTrue(hud.enabled);
            Call(shop, "RequestClaim", Member(orders[0], "Order"));
            yield return new WaitForSecondsRealtime(.4f);
            AssertOnScreen(GameObject.Find("ItemTicket"));
            yield return new WaitForSecondsRealtime(3f);
            Assert.IsNull(GameObject.Find("ItemTicket"), "획득 설명은 3초 뒤 닫힌다");
        }

        [UnityTest]
        public IEnumerator Ticket_MenuKeepsPrimaryTextDark_AndHidesBehindConfirmation()
        {
            yield return Launch(2, "Morning", 0, "Tightrope", "WaitingRoom");
            var common = Find("CurtainCall.UI.SceneIntegration.CommonMenuUI");
            var menu = Get(common, "Menu");
            Call(common, "OpenMenu"); yield return new WaitForSecondsRealtime(.5f);
            var label = GameObject.Find("Button_Resume").GetComponentInChildren<TMP_Text>();
            Assert.Less(label.color.grayscale, .3f, "금색 버튼 글자는 상태가 바뀐 뒤에도 어두워야 한다");
            var header = ((Component)menu).GetComponentsInChildren<Transform>(true).First(t => t.name == "Tent").GetComponent<CanvasGroup>();
            Assert.AreEqual(1f, header.alpha);
            Call(menu, "RequestLeave"); yield return new WaitForSecondsRealtime(.4f);
            Assert.AreEqual(0f, header.alpha);
            Call(menu, "ReturnToMenu"); yield return new WaitForSecondsRealtime(.6f);
            Assert.AreEqual(1f, header.alpha);
            Call(common, "CloseAll");
        }
    }
}

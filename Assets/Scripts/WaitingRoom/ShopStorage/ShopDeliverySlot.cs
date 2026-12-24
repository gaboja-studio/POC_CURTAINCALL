using System;
using System.Collections.Generic;
using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>
    /// ③ 상점 수화기 아래 배송구. 주문한 물건이 배송구 입구에서 나와 앞바닥으로 떨어지고(대기실 2차 기획서 4.3.2), 위에 품목 이름이 뜬다.
    /// 가까이서 F를 누르면 가장 가까운 물건을 받는다. 받은 물건은 손에 들린다(<see cref="HeldPropsView"/>).
    /// 놓이는 자리는 주문 순서로만 정해서 네 화면이 같다. 도형은 화면마다 따로 그리는 표시용이다(충돌 없음).
    /// 씬을 열 때 이미 배송구에 있던 물건은 떨어지는 움직임 없이 제자리에 둔다.
    /// </summary>
    public sealed class ShopDeliverySlot : MonoBehaviour
    {
        /// <summary>새 주문의 실제 표시 단계. false=배출 시작, true=낙하 완료·수령 가능. 기존 재표시는 제외한다.</summary>
        public static event Action<ShopDeliverySlot, ShopDelivery, bool> DeliveryStageChanged;

        void NotifyStage(ShopDelivery delivery, bool available)
        {
            if (DeliveryStageChanged == null) return;
            foreach (Action<ShopDeliverySlot, ShopDelivery, bool> observer in DeliveryStageChanged.GetInvocationList())
                try { observer(this, delivery, available); }
                catch (Exception error) { Debug.LogException(error, this); }
        }
        [Tooltip("물건에 닿는 수평 거리(m).")]
        float CommonReach => CurtainCall.Settings.GameSettings.Base.Interaction.Distance;

        [Tooltip("배송구 로컬 +Z 기준으로 물건이 떨어지는 거리(m). 방 안쪽이 -Z면 음수.")]
        [SerializeField] float dropForward = .6f;

        [Tooltip("한 줄에 놓는 개수와 간격(m).")]
        [SerializeField, Min(1)] int perRow = 4;
        [SerializeField, Min(.1f)] float spacing = .4f;
        [SerializeField, Min(.05f)] float itemSize = .32f;

        [Tooltip("배송구에서 나와 바닥에 닿을 때까지 걸리는 시간(초).")]
        [SerializeField, Min(.05f)] float dropTime = .6f;
        [SerializeField] bool showLegacyLabels = true;

        public void CollectLabels(List<ShopWorldLabel> labels)
        {
            foreach (var item in shown.Values)
                if (item.View != null) labels.Add(new ShopWorldLabel(item.View.transform, item.Delivery.ItemName, Vector3.up * (itemSize + .12f)));
        }

        public static string FocusedItem(Transform target) =>
            ShopReach.Focused is Item i && i.VisualRoot == target ? i.Delivery.ItemId : null;

        readonly Dictionary<int, Item> shown = new();
        readonly List<int> stale = new();
        WaitingRoomShop shop;
        Material material;
        bool loaded;

        sealed class Item : IShopTarget, IShopPresentation, IShopPresentationDetails, IItemPickupTarget
        {
            public ShopDeliverySlot Slot;
            public ShopDelivery Delivery;
            public GameObject View;
            public Vector3 From, To;
            public float Started = -1f;
            public Transform VisualRoot => View != null ? View.transform : null;
            public Vector3 PresentationPoint => View != null ? View.transform.position : Vector3.zero;
            public string ActionLabel => WaitingRoomText.Format("prompt.receive-delivery", "{item} 받기", ("item", Delivery.ItemName));
            public string HelperLabel => WaitingRoomText.Format("prompt.receive-delivery-helper", "#{order} · {player} 주문", ("order", Delivery.Order), ("player", WaitingRoomShop.PlayerLabel(Delivery.Buyer)));
            public bool IsAvailable => View != null && Started < 0f && Slot.shop != null;

            public float Reach(Vector3 feet, Component actor = null)
            {
                if (Started >= 0f) return -1f; // 떨어지는 중에는 받지 않는다
                return View != null ? ExplorationReach.From(VisualRoot, PresentationPoint, feet, Slot.CommonReach, actor: actor) : -1f;
            }

            public void Interact()
            {
                if (Slot.shop != null) Slot.shop.RequestClaim(Delivery.Order);
            }
        }

        void OnDisable()
        {
            if (shop != null) shop.Changed -= Rebuild;
            shop = null;
            loaded = false;
            foreach (var item in shown.Values) Drop(item);
            shown.Clear();
        }

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }

        void Update()
        {
            if (shop == null && WaitingRoomShop.Instance != null)
            {
                shop = WaitingRoomShop.Instance;
                shop.Changed += Rebuild;
                Rebuild();
            }
            Animate();
            ShopReach.Pump();
        }

        /// <summary>주문 순서 i번째 물건이 놓이는 자리(바닥 위).</summary>
        public Vector3 DropPosition(int index)
        {
            int row = index / perRow, column = index % perRow;
            float x = (column - (perRow - 1) * .5f) * spacing;
            float z = dropForward + Mathf.Sign(dropForward) * row * spacing;
            // 배송구 도형의 크기(scale)와 상관없이 m 단위로 놓는다.
            Vector3 flat = transform.rotation * new Vector3(x, 0f, z);
            Vector3 point = transform.position + new Vector3(flat.x, 0f, flat.z);
            point.y = FloorHeight(point) + itemSize * .5f;
            return point;
        }

        /// <summary>물건이 나오는 배송구 입구(방 안쪽 면).</summary>
        Vector3 Mouth() => transform.position + transform.rotation * Vector3.forward * (Mathf.Sign(dropForward) * .1f);

        // 배송구는 벽에 떠 있으므로 아래로 바닥을 찾는다. 못 찾으면 배송구 높이.
        float FloorHeight(Vector3 point) =>
            Physics.Raycast(point + Vector3.up * .5f, Vector3.down, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore)
                ? hit.point.y : transform.position.y;

        void Rebuild()
        {
            if (shop == null) return;
            var waiting = shop.Waiting;

            stale.Clear();
            foreach (int order in shown.Keys) stale.Add(order);
            for (int i = 0; i < waiting.Count; i++)
            {
                var delivery = waiting[i];
                stale.Remove(delivery.Order);
                Vector3 target = DropPosition(i);
                if (!shown.TryGetValue(delivery.Order, out var item))
                {
                    item = new Item { Slot = this, Delivery = delivery, View = MakeView(delivery) };
                    shown.Add(delivery.Order, item);
                    ShopReach.Add(item);
                    if (loaded)
                    {
                        item.From = Mouth();
                        item.Started = Time.time;
                        NotifyStage(delivery, false);
                    }
                }
                item.To = target;
                if (item.Started < 0f) item.View.transform.position = target;
                item.View.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            }
            foreach (int order in stale)
            {
                Drop(shown[order]);
                shown.Remove(order);
            }
            loaded = true;
        }

        // 입구에서 앞으로 밀려 나오며 떨어진다(앞쪽은 고르게, 높이는 점점 빠르게).
        void Animate()
        {
            foreach (var item in shown.Values)
            {
                if (item.Started < 0f) continue;
                float t = Mathf.Clamp01((Time.time - item.Started) / dropTime);
                Vector3 p = Vector3.Lerp(item.From, item.To, t);
                p.y = Mathf.Lerp(item.From.y, item.To.y, t * t);
                item.View.transform.position = p;
                if (t >= 1f)
                {
                    item.Started = -1f;
                    NotifyStage(item.Delivery, true);
                }
            }
        }

        GameObject MakeView(ShopDelivery delivery)
        {
            // 기물 모델이 있으면 바닥 기물과 같은 모델을 보인다(Task-092: 구매한 기물이 노란 상자로 보이던 문제). 없을 때만 임시 상자.
            var artwork = CurtainCall.ItemArt.ItemVisualAssets.CreateWorld(delivery.ItemId);
            if (artwork != null)
            {
                artwork.name = $"Delivery_{delivery.Order}_{delivery.ItemId}";
                artwork.hideFlags = HideFlags.DontSave;
                return artwork;
            }
            var view = GameObject.CreatePrimitive(PrimitiveType.Cube);
            view.name = $"Delivery_{delivery.Order}_{delivery.ItemId}";
            Destroy(view.GetComponent<Collider>());
            view.hideFlags = HideFlags.DontSave;
            view.transform.localScale = Vector3.one * itemSize; // 배송구 크기에 묶이지 않게 부모 없이 둔다
            var renderer = view.GetComponent<Renderer>();
            if (material == null)
            {
                var color = new Color(1f, .78f, .25f);
                material = CurtainCall.ItemArt.ItemVisualAssets.CreateFallbackMaterial(color);
            }
            renderer.sharedMaterial = material;
            return view;
        }

        static void Drop(Item item)
        {
            ShopReach.Remove(item);
            if (item.View != null) Destroy(item.View);
        }

        void OnGUI()
        {
            if (shop == null) return;
            if (showLegacyLabels)
                foreach (var item in shown.Values)
                    PropLabels.Draw(item.View.transform.position + Vector3.up * itemSize, $"{item.Delivery.ItemName} #{item.Delivery.Order}");
            if (ShopReach.HasExternalPresentation) return;
            foreach (var item in shown.Values)
            {
                if (!ReferenceEquals(ShopReach.Focused, item)) continue;
                string buyer = WaitingRoomShop.PlayerLabel(item.Delivery.Buyer);
                GUI.Label(new Rect(Screen.width / 2f - 80, Screen.height * .62f, 320, 24),
                    $"[F] {item.Delivery.ItemName} 받기 (#{item.Delivery.Order}, {buyer} 주문)");
                return;
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, .78f, .25f, .6f);
            for (int i = 0; i < perRow * 2; i++) Gizmos.DrawWireCube(DropPosition(i), Vector3.one * itemSize);
        }
    }
}

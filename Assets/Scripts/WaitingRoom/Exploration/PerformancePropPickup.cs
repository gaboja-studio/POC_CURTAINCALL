using CurtainCall.Player;
using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>
    /// 공연 배치 기물 세트의 맵 기물 하나(인간 대포·트램펄린). 가까이서 외곽선이 보이고 F로 세트를 획득한다(<see cref="PerformancePropDiscovery"/>).
    /// 도구 없이 쓰며, 해금되면 기물이 사라지므로 더 닿지 않는다.
    /// </summary>
    public sealed class PerformancePropPickup : MonoBehaviour, IShopTarget, IShopPresentation
    {
        [SerializeField] PerformancePropDiscovery owner;
        bool inReach;

        public void Bind(PerformancePropDiscovery set) => owner = set;

        public Transform VisualRoot => transform;
        // 불꽃·연기와 꺼 둔 교체 전 모델은 안내 위치나 획득 범위에 포함하지 않는다.
        MeshRenderer[] parts;
        Vector3? point;
        public Vector3 PresentationPoint => point ??= Measure();
        Vector3 Measure()
        {
            parts = GetComponentsInChildren<MeshRenderer>();
            var bounds = new Bounds();
            bool found = false;
            foreach (var part in parts)
            {
                if (!part.enabled) continue;
                if (found) bounds.Encapsulate(part.bounds);
                else { bounds = part.bounds; found = true; }
            }
            if (!found) return transform.position + Vector3.up * .6f;
            return new Vector3(bounds.center.x, Mathf.Min(bounds.max.y, transform.position.y + 1.2f), bounds.center.z);
        }
        public bool IsAvailable => owner != null && owner.CanAcquire;
        public string ActionLabel => owner == null ? "" : WaitingRoomText.Format("prompt.performance-prop-pickup", "{trick} 기물 획득 (공연 해금)", ("trick", owner.TrickName));

        void OnEnable() { point = null; ShopReach.Add(this); }
        void OnDisable() { ShopReach.Remove(this); inReach = false; }

        public float Reach(Vector3 feet, Component actor = null)
        {
            if (!IsAvailable) return -1f;
            var settings = CurtainCall.Settings.GameSettings.Base;
            var origin = actor ? PlayerInteraction.Center(actor) : feet + Vector3.up * (settings.Character.CapsuleHeight * .5f);
            var label = PresentationPoint;
            // 대형 기물은 중심까지 걸어갈 수 없다. 각 부품의 회전과 크기를 반영한 경계에서 공통 거리와 시야를 검사한다.
            float best = -1f;
            bool visible = false;
            foreach (var part in parts)
            {
                if (!part || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                visible = true;
                var t = part.transform;
                var near = t.TransformPoint(part.localBounds.ClosestPoint(t.InverseTransformPoint(origin)));
                float distance = ExplorationReach.From(transform, near, feet, settings.Interaction.Distance, actor: actor);
                if (distance >= 0 && (best < 0 || distance < best)) best = distance;
            }
            return visible ? best : ExplorationReach.From(transform, label, feet, settings.Interaction.Distance, actor: actor);
        }

        public void Interact() { if (IsAvailable) owner.Acquire(); }

        void Update()
        {
            ShopReach.Pump();
            inReach = ShopReach.Focused == (IShopTarget)this;
        }

        void OnGUI()
        {
            if (inReach && IsAvailable && !ShopReach.HasExternalPresentation && !InputGate.IsBlocked)
                GUI.Box(new Rect((Screen.width - 360) / 2f, Screen.height * .62f, 360, 28), "[F] " + ActionLabel);
        }
    }
}

using CurtainCall.UI.SceneIntegration;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CurtainCall.StartLobby
{
    /// <summary>One rope can slip once per visit. Further clicks only rock the sign.</summary>
    public sealed class StartMenuHangingTitle : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        StartMenu menu;
        RectTransform title, canvas, main;
        [SerializeField] TitleRopeGraphic ropes;
        Vector2 restPosition, restSize, mainPosition;
        Quaternion restRotation;
        readonly Vector3[] corners = new Vector3[4];
        float leftStress, rightStress, lastPress = -10, nextPress;
        float spring, velocity, drop, dropVelocity;
        bool holding, holdLeft, released, leftReleased;
        public bool HasSlipped => released;
        public bool LeftSlipped => released && leftReleased;
        public float Drop => drop;

        internal void Initialize(StartMenu owner)
        {
            menu = owner;
            title = (RectTransform)transform;
            canvas = (RectTransform)title.parent;
            main = (RectTransform)menu.mainPage.transform;
            restPosition = title.anchoredPosition;
            restSize = title.sizeDelta;
            restRotation = title.localRotation;
            mainPosition = main.anchoredPosition;
        }

        bool CanUse => menu != null && menu.isActiveAndEnabled && menu.mainPage.activeInHierarchy
            && menu.Current == StartMenu.Page.Main && !menu.IsBusy
            && (CommonMenuUI.Current == null || !CommonMenuUI.Current.IsOpen) && !SceneCurtainTransition.IsActive;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || !CanUse) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(title, e.position, e.pressEventCamera, out var local)) return;
            holding = true;
            holdLeft = local.x < 0;
            Press(holdLeft);
        }

        public void OnPointerUp(PointerEventData e) => holding = false;
        public void OnPointerExit(PointerEventData e) => holding = false;

        void Press(bool left)
        {
            float now = Time.unscaledTime;
            if (now - lastPress > 1.2f) leftStress = rightStress = 0f;
            lastPress = now;
            nextPress = now + .17f;
            velocity = Mathf.Clamp(velocity + (left ? 7f : -7f), -24, 24);
            if (released) return;
            if (left) leftStress++; else rightStress++;
            if ((left ? leftStress : rightStress) < 6) return;
            released = true;
            leftReleased = left;
        }

        void LateUpdate()
        {
            if (title == null || canvas == null) return;
            if (!CanUse || !Application.isFocused || Mouse.current == null || !Mouse.current.leftButton.isPressed) holding = false;
            if (holding && Time.unscaledTime >= nextPress) Press(holdLeft);
            // Keep the authored position at landscape ratios. Only narrow windows need recentering.
            float width = canvas.rect.width;
            float narrow = 1f - Mathf.InverseLerp(1.04f, 1.45f, width / Mathf.Max(1, canvas.rect.height));
            main.anchoredPosition = mainPosition + Vector2.right * ((.5f - main.anchorMin.x) * width * narrow);
            float center = menu.Current == StartMenu.Page.Main ? narrow : 1;
            float offset = (.5f - title.anchorMin.x) * width * center;
            float scale = Mathf.Min(1, width * .82f / Mathf.Max(1, restSize.x));
            title.sizeDelta = restSize * scale;
            float height = title.rect.height;
            float menuTop = MenuTop();
            // A slipping sign can use the slack above it as it tips toward the menu.
            float available = Mathf.Max(0, canvas.rect.yMax + restPosition.y - height * .34f - menuTop + 10f);
            float limit = Mathf.Min(48f, available * .75f);
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            float target = released ? limit : 0;
            drop = Mathf.SmoothDamp(drop, target, ref dropVelocity, .2f, Mathf.Infinity, dt);
            velocity += (-30f * spring - 5.5f * velocity) * dt;
            spring = Mathf.Clamp(spring + velocity * dt, -2.4f, 2.4f);
            float t = Time.unscaledTime;
            float slope = Mathf.Atan2(drop, title.rect.width * .78f) * Mathf.Rad2Deg * (leftReleased ? 1 : -1);
            title.anchoredPosition = restPosition + new Vector2(offset + Mathf.Sin(t * .48f) * 1.7f, -drop * .5f);
            title.localRotation = restRotation * Quaternion.Euler(Mathf.Sin(t * .7f) * 1.5f, Mathf.Sin(t * .57f) * 1.1f,
                slope + spring + Mathf.Sin(t * .66f) * .18f);
            if (released)
            {
                // Only a dropped sign may need lifting. Preserve the designer's resting position.
                float bottom = float.PositiveInfinity;
                for (int side = -1; side <= 1; side += 2)
                {
                    var p = title.TransformPoint(new Vector3(title.rect.width * side * .48f, -height * .34f));
                    bottom = Mathf.Min(bottom, canvas.InverseTransformPoint(p).y);
                }
                if (bottom < menuTop + 24) title.anchoredPosition += Vector2.up * (menuTop + 24 - bottom);
            }
            if (ropes) ropes.Animate(t * .6f);
        }

        float MenuTop()
        {
            main.GetWorldCorners(corners);
            return Mathf.Max(canvas.InverseTransformPoint(corners[1]).y, canvas.InverseTransformPoint(corners[2]).y);
        }

        void OnDisable() => holding = false;
    }
}

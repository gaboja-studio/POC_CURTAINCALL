using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using CurtainCall.Player;
using Unity.Cinemachine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
#endif

namespace CurtainCall.BackStage
{
    // Local inspection only. Never move the player or transfer network ownership.
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class FoundryTourCamera : MonoBehaviour
    {
        public const string SplitTourPath = "Assets/Scenes/Tests/BackstageRework/FoundryTourSpaces/FoundryTour.unity";

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const string TourPath = "Assets/Scenes/Tests/BackstageRework/FoundryTour/FoundryTour.unity";
        CinemachineBrain brain;
        Pose previous;
        bool flying;
        bool resumeBrain;
        float speed = 12f;

        void Update()
        {
            var current = gameObject.scene;
            if (!Application.isFocused || (current.path != TourPath && current.path != SplitTourPath)
                || current != SceneManager.GetActiveScene())
            {
                Restore();
                return;
            }

            var keys = Keyboard.current;
            if (keys == null)
            {
                Restore();
                return;
            }
            if (keys.f6Key.wasPressedThisFrame)
            {
                if (flying)
                {
                    Restore();
                    return;
                }
                previous = new Pose(transform.position, transform.rotation);
                brain = GetComponent<CinemachineBrain>();
                resumeBrain = brain && brain.enabled;
                if (resumeBrain) brain.enabled = false;
                InputGate.SetBlocking(this, true);
                flying = true;
            }
            if (!flying) return;
            if (keys.escapeKey.wasPressedThisFrame)
            {
                Restore();
                return;
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    var delta = mouse.delta.ReadValue() * .18f;
                    float pitch = Mathf.DeltaAngle(0, transform.eulerAngles.x) - delta.y;
                    transform.rotation = Quaternion.Euler(Mathf.Clamp(pitch, -89.9f, 89.9f),
                        transform.eulerAngles.y + delta.x, 0);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0) speed = Mathf.Clamp(speed * (scroll > 0 ? 1.25f : .8f), 1, 65);
            }

            var direction = transform.forward * (keys.wKey.ReadValue() - keys.sKey.ReadValue())
                + transform.right * (keys.dKey.ReadValue() - keys.aKey.ReadValue())
                + Vector3.up * (keys.eKey.ReadValue() - keys.qKey.ReadValue());
            float boost = keys.shiftKey.isPressed ? 3 : 1;
            transform.position += Vector3.ClampMagnitude(direction, 1) * (speed * boost * Mathf.Min(.08f, Time.unscaledDeltaTime));
        }

        void OnDisable() => Restore();

        void Restore()
        {
            if (!flying) return;
            flying = false;
            transform.SetPositionAndRotation(previous.position, previous.rotation);
            if (resumeBrain && brain) brain.enabled = true;
            InputGate.SetBlocking(this, false);
        }
#endif
    }
}

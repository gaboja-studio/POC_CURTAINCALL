using UnityEngine;
using UnityEngine.InputSystem;

namespace CurtainCall.HumanCannon
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class HumanCannonAssetReviewViews : MonoBehaviour
    {
        [SerializeField] private Camera departureView;
        [SerializeField] private Camera hazardsView;

        private Camera output;
        private Framing overview;

        private void Awake()
        {
            output = GetComponent<Camera>();
            overview = new Framing(output);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.digit1Key.wasPressedThisFrame)
                overview.Apply(output);
            else if (keyboard.digit2Key.wasPressedThisFrame && departureView != null)
                new Framing(departureView).Apply(output);
            else if (keyboard.digit3Key.wasPressedThisFrame && hazardsView != null)
                new Framing(hazardsView).Apply(output);
        }

        private readonly struct Framing
        {
            private readonly Vector3 position;
            private readonly Quaternion rotation;
            private readonly bool orthographic;
            private readonly float orthographicSize;
            private readonly float fieldOfView;

            public Framing(Camera camera)
            {
                position = camera.transform.position;
                rotation = camera.transform.rotation;
                orthographic = camera.orthographic;
                orthographicSize = camera.orthographicSize;
                fieldOfView = camera.fieldOfView;
            }

            public void Apply(Camera camera)
            {
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.orthographic = orthographic;
                camera.orthographicSize = orthographicSize;
                camera.fieldOfView = fieldOfView;
            }
        }
    }
}
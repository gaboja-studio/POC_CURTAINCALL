using CurtainCall.StartLobby;
using UnityEngine;
using UnityEngine.UI;

namespace CurtainCall.ArtDirection
{
    // Start.unity owns the artwork. Animate the authored renderers without editing shared materials.
    internal sealed class CallboardStage : MonoBehaviour
    {
        [SerializeField] StartMenu menu;
        [SerializeField] Transform chair;
        [SerializeField] Light pin;
        [SerializeField] Image shade;
        [SerializeField] MeshRenderer[] litSurfaces;
        [SerializeField, Range(0, 1)] float submenuOpacity = .63f;

        static readonly int SeatId = Shader.PropertyToID("_Seat");
        static readonly int PinId = Shader.PropertyToID("_Pin");
        MaterialPropertyBlock properties;
        float strength, mainOpacity;

        void Awake()
        {
            properties = new MaterialPropertyBlock();
            strength = pin ? Mathf.Max(.01f, pin.intensity) : 1f;
            if (shade) mainOpacity = shade.color.a;
        }

        void LateUpdate()
        {
            if (!chair || !pin || !menu) return;
            float level = pin.intensity / strength;
            foreach (var surface in litSurfaces)
            {
                if (!surface) continue;
                surface.GetPropertyBlock(properties);
                properties.SetVector(SeatId, chair.position);
                properties.SetFloat(PinId, level);
                surface.SetPropertyBlock(properties);
            }
            if (shade)
            {
                var color = shade.color;
                color.a = menu.Current == StartMenu.Page.Main ? mainOpacity : submenuOpacity;
                shade.color = color;
            }
        }
    }
}

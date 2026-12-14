using UnityEngine;

namespace CurtainCall.ArtDirection
{
    /// <summary>Keep the painted border aligned to each authored deck, including resized courses.</summary>
    [ExecuteAlways, RequireComponent(typeof(MeshRenderer))]
    public sealed class DeckSurface : MonoBehaviour
    {
        static readonly int BoundsId = Shader.PropertyToID("_Bounds");
        MeshRenderer surface;
        MaterialPropertyBlock properties;
        Bounds last;

        void OnEnable()
        {
            surface = GetComponent<MeshRenderer>();
            properties = new MaterialPropertyBlock();
            Apply(surface.bounds);
        }

        void LateUpdate()
        {
            var bounds = surface.bounds;
            if (bounds != last) Apply(bounds);
        }

        void Apply(Bounds bounds)
        {
            surface.GetPropertyBlock(properties);
            properties.SetVector(BoundsId, new Vector4(bounds.center.x, bounds.center.z, bounds.extents.x, bounds.extents.z));
            surface.SetPropertyBlock(properties);
            last = bounds;
        }
    }
}

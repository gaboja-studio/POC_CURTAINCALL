using CurtainCall.CharacterArt;
using CurtainCall.Player;
using UnityEngine;

namespace CurtainCall.Tightrope
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(PlayerModelSlot))]
    public sealed class TightropeReviewPerformerLighting : MonoBehaviour
    {
        PlayerModelSlot slot;

        void OnEnable()
        {
            slot = GetComponent<PlayerModelSlot>();
            slot.ModelChanged += ApplyToCurrentModel;
            ApplyToCurrentModel();
        }

        void ApplyToCurrentModel()
        {
            // The preview uses a scene instance. Play mode can replace it with a fresh costume.
            var root = slot.CurrentModel ? slot.CurrentModel : gameObject;
            var wardrobe = root.GetComponentInChildren<PerformerWardrobe>(true);
            if (wardrobe) wardrobe.SetFlatFaceLighting(true);
        }

        void OnDisable()
        {
            if (slot) slot.ModelChanged -= ApplyToCurrentModel;
            foreach (var wardrobe in GetComponentsInChildren<PerformerWardrobe>(true))
                wardrobe.SetFlatFaceLighting(false);
        }
    }
}

using CurtainCall.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CurtainCall.HumanCannon
{
    /// <summary>Routes local input to one of the four offline players in the asset review scene.</summary>
    public sealed class HumanCannonReviewPerformers : MonoBehaviour
    {
        [SerializeField] private PlayerController[] performers;
        private int selected;

        private void Start()
        {
            for (int i = 0; i < performers.Length; i++)
                SelectInput(performers[i], i == selected);
        }

        private static void SelectInput(PlayerController player, bool selected)
        {
            player.GetComponent<PlayerInputReader>().enabled = selected;
            player.enabled = selected;
            player.GetComponent<PlayerMover>().ClearPendingInput();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.tabKey.wasPressedThisFrame)
            {
                SelectInput(performers[selected], false);
                selected = (selected + 1) % performers.Length;
                SelectInput(performers[selected], true);
            }
            if (keyboard.homeKey.wasPressedThisFrame)
                performers[selected].GetComponent<PlayerMover>().ResetToStart();
        }

        private void OnGUI()
        {
            GUI.Box(new Rect(12, 12, 362, 28),
                $"{performers[selected].name}    Tab  ·  Switch     1–3  ·  Camera     Home  ·  Reset");
        }
    }
}

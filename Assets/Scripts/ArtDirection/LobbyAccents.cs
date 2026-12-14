using CurtainCall.WaitingRoom.Pursuit;
using UnityEngine;

namespace CurtainCall.ArtDirection
{
    /// <summary>Let the pursuit take over the two authored work lights, then restore their individual intensities.</summary>
    [DefaultExecutionOrder(1190)]
    internal sealed class LobbyAccents : MonoBehaviour
    {
        [SerializeField] PursuitDirector director;
        [SerializeField] Light canvas, desk;
        PursuitLighting pursuit;
        float canvasStrength, deskStrength, level = 1;

        void Awake()
        {
            if (canvas) canvasStrength = canvas.intensity;
            if (desk) deskStrength = desk.intensity;
        }

        void LateUpdate()
        {
            if (!pursuit && director) director.TryGetComponent(out pursuit);
            float next = pursuit && pursuit.Engaged ? 0 : Mathf.MoveTowards(level, 1, Time.deltaTime * 1.5f);
            // PursuitLighting writes the collected scene lights every frame, even during blackout.
            if (level == next && next == 1f) return;
            level = next;
            if (canvas) canvas.intensity = canvasStrength * level;
            if (desk) desk.intensity = deskStrength * level;
        }
    }
}

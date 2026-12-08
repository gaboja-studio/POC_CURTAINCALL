using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Tightrope
{
    /// <summary>에셋 비교 씬에서 수평 톱과 정면 톱의 이동과 회전을 반복한다.</summary>
    [DisallowMultipleComponent]
    public sealed class TightropeAssetReviewPlayback : MonoBehaviour
    {
        [SerializeField] Transform horizontalSaw;
        [SerializeField] Transform horizontalBlade;
        [SerializeField, Min(0.01f)] float horizontalTravel = 15f;

        [SerializeField] Transform incomingSaw;
        [SerializeField] Transform incomingBlade;
        [SerializeField, Min(0.01f)] float incomingTravel = 9f;

        Vector3 horizontalStart;
        Vector3 incomingStart;
        float horizontalSpeed;
        float incomingSpeed;
        float horizontalSpin;
        float incomingSpin;
        float startedAt;

        void Start()
        {
            var tightrope = GameSettings.Tightrope;
            var horizontal = tightrope.SawsFor(1);
            var incoming = tightrope.SawsFor(3);
            horizontalSpeed = horizontal.GetHorizontalSpeed(0);
            incomingSpeed = incoming.verticalSpeed;
            horizontalSpin = horizontal.spinSpeed;
            incomingSpin = -incoming.VerticalSpinSpeed;
            if (horizontalSaw != null) horizontalStart = horizontalSaw.localPosition;
            if (incomingSaw != null) incomingStart = incomingSaw.localPosition;
            startedAt = Time.time;
        }

        void Update()
        {
            float elapsed = Time.time - startedAt;
            if (horizontalSaw != null)
                horizontalSaw.localPosition = horizontalStart + Vector3.right * Mathf.PingPong(elapsed * horizontalSpeed, horizontalTravel);
            if (incomingSaw != null)
                incomingSaw.localPosition = incomingStart - Vector3.forward * Mathf.PingPong(elapsed * incomingSpeed, incomingTravel);
            if (horizontalBlade != null)
                horizontalBlade.Rotate(Vector3.up, horizontalSpin * Time.deltaTime, Space.Self);
            if (incomingBlade != null)
                incomingBlade.Rotate(Vector3.up, incomingSpin * Time.deltaTime, Space.Self);
        }
    }
}

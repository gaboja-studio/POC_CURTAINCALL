using System;
using UnityEngine;

namespace CurtainCall.HumanCannon
{
    /// <summary>플레이어 없이 인간대포 비교 씬의 톱 외형을 반복해서 보여 준다.</summary>
    [DisallowMultipleComponent]
    public sealed class HumanCannonAssetReviewSaws : MonoBehaviour
    {
        [Serializable]
        private sealed class SawSweep
        {
            [SerializeField] private Transform root;
            [SerializeField] private Transform bladePivot;
            [SerializeField] private Vector3 halfTravel;

            private Vector3 center;
            private Quaternion restRotation;

            public void CapturePose()
            {
                if (root != null) center = root.localPosition;
                if (bladePivot != null) restRotation = bladePivot.localRotation;
            }

            public void Present(float travel, float angle)
            {
                if (root != null) root.localPosition = center + halfTravel * travel;
                if (bladePivot != null) bladePivot.localRotation = restRotation * Quaternion.AngleAxis(angle, Vector3.up);
            }
        }

        [SerializeField] private SawSweep[] saws = Array.Empty<SawSweep>();
        [SerializeField, Min(0.1f)] private float sweepPeriod = 4f;
        [SerializeField, Min(0f)] private float sawSpinSpeed = 720f;

        [SerializeField] private Transform gate;
        [SerializeField] private Transform[] leftGateParts = Array.Empty<Transform>();
        [SerializeField] private Transform[] rightGateParts = Array.Empty<Transform>();
        [SerializeField] private Transform[] gateBlades = Array.Empty<Transform>();
        [SerializeField] private Vector2 gateTravel;
        [SerializeField, Min(0.1f)] private float gateSlideTime = 1f;
        [SerializeField, Min(0f)] private float gateSpinSpeed = 180f;

        private Vector3[] leftRestPositions;
        private Vector3[] rightRestPositions;
        private Quaternion[] gateRestRotations;
        private double startedAt;

        private void Awake()
        {
            foreach (var saw in saws) saw.CapturePose();
            leftRestPositions = CapturePositions(leftGateParts);
            rightRestPositions = CapturePositions(rightGateParts);
            gateRestRotations = new Quaternion[gateBlades.Length];
            for (int i = 0; i < gateBlades.Length; i++)
                if (gateBlades[i] != null) gateRestRotations[i] = gateBlades[i].localRotation;
            startedAt = Time.timeAsDouble;
        }

        private void Update()
        {
            float elapsed = (float)(Time.timeAsDouble - startedAt);
            float sweep = Mathf.Sin(elapsed * (2f * Mathf.PI / sweepPeriod));
            float sawAngle = Mathf.Repeat(elapsed * sawSpinSpeed, 360f);
            foreach (var saw in saws) saw.Present(sweep, sawAngle);

            if (gate == null) return;

            const float closedTime = 3f;
            const float holdOpenTime = 2f;
            float closeAt = closedTime + gateSlideTime + holdOpenTime;
            float phase = Mathf.Repeat(elapsed, closeAt + gateSlideTime);
            float opening = Mathf.Clamp01(Mathf.Min(phase - closedTime, closeAt + gateSlideTime - phase) / gateSlideTime);
            Vector3 slideDirection = gate.right * opening;
            MoveGateParts(leftGateParts, leftRestPositions, -slideDirection * gateTravel.x);
            MoveGateParts(rightGateParts, rightRestPositions, slideDirection * gateTravel.y);

            var gateRotation = Quaternion.AngleAxis(Mathf.Repeat(elapsed * gateSpinSpeed, 360f), Vector3.forward);
            for (int i = 0; i < gateBlades.Length; i++)
                if (gateBlades[i] != null) gateBlades[i].localRotation = gateRestRotations[i] * gateRotation;
        }

        private static Vector3[] CapturePositions(Transform[] parts)
        {
            var positions = new Vector3[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] != null) positions[i] = parts[i].localPosition;
            return positions;
        }

        private static void MoveGateParts(Transform[] parts, Vector3[] closedPositions, Vector3 worldOffset)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part != null) part.localPosition = closedPositions[i] + part.parent.InverseTransformVector(worldOffset);
            }
        }
    }
}
using UnityEngine;

namespace CurtainCall.ArtDirection
{
    /// <summary>Animate the installed pulleys relative to their saved mounting points.</summary>
    internal sealed class Understage : MonoBehaviour
    {
        enum Motion { Wheel, Weight, Rotor }

        [System.Serializable]
        struct Drive
        {
            public Transform part;
            public float phase;
            public int direction;
            public Motion kind;
            [System.NonSerialized] public Vector3 center;
            [System.NonSerialized] public Quaternion facing;
        }

        [SerializeField] Drive[] drives;

        void Awake()
        {
            for (int i = 0; i < drives.Length; ++i)
            {
                ref var drive = ref drives[i];
                if (!drive.part) continue;
                drive.center = drive.part.localPosition;
                drive.facing = drive.part.localRotation;
            }
        }

        void LateUpdate()
        {
            float cycle = Time.time * .51f;
            foreach (var drive in drives)
            {
                if (!drive.part) continue;
                float angle = cycle + drive.phase;
                switch (drive.kind)
                {
                    case Motion.Weight:
                        drive.part.localPosition = drive.center + Vector3.up * (drive.direction * 1.45f * Mathf.Sin(angle));
                        break;
                    case Motion.Wheel:
                        drive.part.localRotation = drive.facing * Quaternion.AngleAxis(.46f * Mathf.Rad2Deg * Mathf.Sin(angle), Vector3.forward);
                        break;
                    case Motion.Rotor:
                        drive.part.localRotation = drive.facing * Quaternion.AngleAxis(-drive.direction * angle * Mathf.Rad2Deg, Vector3.forward);
                        break;
                }
            }
        }
    }
}

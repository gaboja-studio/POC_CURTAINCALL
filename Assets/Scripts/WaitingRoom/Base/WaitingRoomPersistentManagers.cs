using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>Groups persistent managers in the authored scene.</summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class WaitingRoomPersistentManagers : MonoBehaviour
    {
        void Awake()
        {
            // The individual managers call DontDestroyOnLoad in Awake, which requires scene roots.
            transform.DetachChildren();
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace CurtainCall.WaitingRoom
{
    /// <summary>References to authored spaces and their gameplay anchors.</summary>
    [DisallowMultipleComponent]
    public sealed class WaitingRoomLayout : MonoBehaviour
    {
        [Header("공간")]
        [SerializeField] bool finalLayout;
        [SerializeField] Transform practiceRoom;
        [SerializeField] Transform stageCorridor;
        [SerializeField] Transform stageEntrance;
        [SerializeField] Transform tutorialTent;
        [SerializeField] Renderer monitorBezel;

        [Header("연습실")]
        [SerializeField] Collider ringDeck;
        [SerializeField] Collider practiceEntryFloor;
        [SerializeField] GameObject ringBoundary;
        [SerializeField] Transform ringWalls;
        [SerializeField] GameObject[] ropePracticeProps = Array.Empty<GameObject>();
        [SerializeField] GameObject[] cannonPracticeProps = Array.Empty<GameObject>();

        [Header("출입과 안내")]
        [SerializeField] BoxCollider stageApproach;
        [SerializeField] BoxCollider stagePassage;
        [SerializeField] BoxCollider practiceArea;
        [SerializeField] Transform practiceGate;
        [SerializeField] BoxCollider practicePassage;
        [SerializeField] Collider practicePassageRoof;

        public bool IsFinalLayout => finalLayout;
        public Transform PracticeRoom => practiceRoom;
        public Transform StageCorridor => stageCorridor;
        public Transform StageEntrance => stageEntrance;
        public Transform TutorialTent => tutorialTent;
        public Renderer MonitorBezel => monitorBezel;
        public Collider RingDeck => ringDeck;
        public Collider PracticeEntryFloor => practiceEntryFloor;
        public GameObject RingBoundary => ringBoundary;
        public Transform RingWalls => ringWalls;
        public GameObject[] RopePracticeProps => ropePracticeProps;
        public GameObject[] CannonPracticeProps => cannonPracticeProps;
        public BoxCollider StageApproach => stageApproach;
        public BoxCollider StagePassage => stagePassage;
        public BoxCollider PracticeArea => practiceArea;
        public Transform PracticeGate => practiceGate;
        public BoxCollider PracticePassage => practicePassage;
        public Collider PracticePassageRoof => practicePassageRoof;

#if UNITY_EDITOR
        [Serializable]
        struct AuthoringLink
        {
            public Transform parent;
            public string key;
            public Transform target;
        }

        // Existing generators keep their authored keys while the scene uses descriptive names.
        [SerializeField, HideInInspector] AuthoringLink[] authoringLinks = Array.Empty<AuthoringLink>();

        internal Transform GetAuthoringChild(Transform parent, string key)
        {
            foreach (var link in authoringLinks)
                if (link.parent == parent && link.key == key && link.target != null)
                    return link.target;
            return parent.Find(key);
        }

        internal IEnumerable<(string key, Transform target)> GetAuthoringChildren(Transform parent)
        {
            var returned = new HashSet<Transform>();
            foreach (var link in authoringLinks)
                if (link.parent == parent && link.target != null && returned.Add(link.target))
                    yield return (link.key, link.target);
            foreach (Transform child in parent)
                if (returned.Add(child)) yield return (child.name, child);
        }
#endif
    }

#if UNITY_EDITOR
    public static class WaitingRoomAuthoringPath
    {
        public static Transform FindInWaitingRoom(string path)
        {
            var layout = Settings.WaitingRoomScenes.FindLayout();
            if (layout == null) return null;
            return string.IsNullOrEmpty(path) ? layout.transform : layout.transform.FindAuthored(path);
        }

        public static IEnumerable<(string key, Transform target)> AuthoredChildren(this Transform parent)
        {
            var layout = parent != null ? parent.GetComponentInParent<WaitingRoomLayout>(true) : null;
            if (layout != null)
            {
                foreach (var entry in layout.GetAuthoringChildren(parent)) yield return entry;
            }
            else if (parent != null)
            {
                foreach (Transform child in parent) yield return (child.name, child);
            }
        }

        public static Transform FindAuthored(this Transform parent, string path)
        {
            if (parent == null || string.IsNullOrEmpty(path)) return null;
            var layout = parent.GetComponentInParent<WaitingRoomLayout>(true);
            if (layout == null) return parent.Find(path);
            foreach (var key in path.Split('/'))
            {
                parent = layout.GetAuthoringChild(parent, key);
                if (parent == null) return null;
            }
            return parent;
        }
    }
#endif
}

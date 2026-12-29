using System;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using UnityEngine;

namespace CurtainCall.BackStage
{
    /// <summary>임시 구조물용 좌우 프레스. 모든 화면이 공유 시각으로 같은 위치를 계산하고, 끼임 사망은 호스트만 정한다.</summary>
    public sealed class StuntPress : MonoBehaviour
    {
        [Serializable]
        public struct Pair
        {
            public Transform west, east;
            [Tooltip("이 쌍이 늦게 시작하는 시간(초)")] public float delay;
        }

        [SerializeField] Pair[] pairs = Array.Empty<Pair>();
        [SerializeField, Min(.1f)] float openHalfGap = 3.1f;
        [Header("한 주기(초)")]
        [SerializeField, Min(0f)] float openSeconds = 1.5f;
        [Tooltip("열린 시간의 마지막에 판이 떨리는 예고 시간")]
        [SerializeField, Min(0f)] float warningSeconds = 1f;
        [SerializeField, Min(.05f)] float closeSeconds = .5f;
        [SerializeField, Min(0f)] float holdSeconds = .5f;
        [SerializeField, Min(.05f)] float returnSeconds = 1f;
        [SerializeField, Min(0f)] float bodyRadius = .3f;

        public float Cycle => openSeconds + closeSeconds + holdSeconds + returnSeconds;
        public int PairCount => pairs.Length;

        /// <summary>반쪽 틈(m)과, 닿으면 죽는 구간인지.</summary>
        public float HalfGap(int index, double clock, out bool deadly, out bool warning)
        {
            double cycle = Cycle;
            float t = (float)(((clock - pairs[index].delay) % cycle + cycle) % cycle);
            deadly = warning = false;
            if (t < openSeconds) { warning = t >= openSeconds - warningSeconds; return openHalfGap; }
            t -= openSeconds;
            if (t < closeSeconds) { deadly = true; float k = t / closeSeconds; return openHalfGap * (1f - k * k); }
            t -= closeSeconds;
            if (t < holdSeconds) { deadly = true; return 0f; }
            return openHalfGap * Mathf.Clamp01((t - holdSeconds) / returnSeconds);
        }

        void Update()
        {
            double clock = HumanCannonStation.MotionTime;
            var session = NetworkSessionManager.Instance;
            bool host = session != null && session.IsHost;
            for (int i = 0; i < pairs.Length; i++)
            {
                if (pairs[i].west == null || pairs[i].east == null) continue;
                float gap = HalfGap(i, clock, out bool deadly, out bool warning);
                float shake = warning ? Mathf.Sin((float)(clock % 60d) * 55f) * .05f : 0f;
                Place(pairs[i].west, -1f, gap + shake);
                Place(pairs[i].east, 1f, gap + shake);
                if (host && deadly) Crush(pairs[i], gap);
            }
        }

        void Place(Transform plate, float side, float gap)
        {
            var at = plate.position;
            at.x = transform.position.x + side * (gap + plate.lossyScale.x * .5f);
            plate.position = at;
        }

        void Crush(Pair pair, float gap)
        {
            var size = pair.west.lossyScale;
            var middle = pair.west.position;
            foreach (var player in NetworkPlayer.All)
            {
                if (player == null || !player.IsSpawned || player.State != PlayerState.Normal) continue;
                var feet = player.LatestOwnerPosition;
                if (Mathf.Abs(feet.z - middle.z) > size.z * .5f + bodyRadius
                    || feet.y > middle.y + size.y * .5f || feet.y < middle.y - size.y * .5f - 1.5f) continue;
                float side = Mathf.Abs(feet.x - transform.position.x);
                if (side + bodyRadius > gap && side < openHalfGap + size.x) player.ServerKill(NetworkPlayer.DeathOrigin.Hazard);
            }
        }
    }
}

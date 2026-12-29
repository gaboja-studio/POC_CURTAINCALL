using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using UnityEngine;

namespace CurtainCall.BackStage
{
    /// <summary>임시 구조물용 원통 즉사 영역(쇳물). 이 오브젝트 위치가 윗면 가운데다. 호스트만 판정한다.</summary>
    public sealed class StuntDeathVolume : MonoBehaviour
    {
        [SerializeField, Min(.1f)] float radius = 8.4f;
        [SerializeField, Min(.1f)] float depth = 8f;

        public bool Contains(Vector3 feet)
        {
            var offset = feet - transform.position;
            return offset.y <= 0f && offset.y >= -depth && offset.x * offset.x + offset.z * offset.z <= radius * radius;
        }

        void Update()
        {
            var session = NetworkSessionManager.Instance;
            if (session == null || !session.IsHost) return;
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned && player.State == PlayerState.Normal && Contains(player.LatestOwnerPosition))
                    player.ServerKill(NetworkPlayer.DeathOrigin.Hazard);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, .3f, 0f);
            Gizmos.DrawWireCube(transform.position + Vector3.down * depth * .5f, new Vector3(radius * 2f, depth, radius * 2f));
        }
    }
}

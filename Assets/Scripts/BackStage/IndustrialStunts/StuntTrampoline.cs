using CurtainCall.EscapeRoute;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using UnityEngine;

namespace CurtainCall.BackStage
{
    /// <summary>
    /// 임시 구조물용 고정 트램펄린. 낙하 피해 면제는 기존 <see cref="HumanCannonLandingZone"/>이 맡는다.
    /// 지정한 대포로 날아와 다른 곳에 내리면 즉사하고, 여기에 내리면 낮게 튀어 오른다.
    /// 들고 다니는 공통 트램펄린의 반동 속도는 쓰지도 바꾸지도 않는다.
    /// </summary>
    [RequireComponent(typeof(HumanCannonLandingZone))]
    public sealed class StuntTrampoline : MonoBehaviour
    {
        [Tooltip("HumanCannonSystem의 대포 번호")]
        [SerializeField, Min(0)] int station;
        [SerializeField, Min(0f)] float bounceSpeed = 8f;
        [Tooltip("다시 튈 때 남는 속도 비율")]
        [SerializeField, Range(0f, .9f)] float restitution = .7f;
        [Tooltip("이보다 낮게 떨어지면 튀지 않는다")]
        [SerializeField, Min(.1f)] float minimumDrop = 1f;

        HumanCannonLandingZone zone;
        HumanCannonSystem system;
        float peak = float.NegativeInfinity;

        void Awake() => zone = GetComponent<HumanCannonLandingZone>();
        void OnDisable() => Watch(null);

        void Watch(HumanCannonSystem next)
        {
            if (system == next) return;
            if (system != null) system.LandingConfirmed -= JudgeLanding;
            system = next;
            if (system != null) system.LandingConfirmed += JudgeLanding;
        }

        // 이 이벤트는 호스트에서만 온다.
        void JudgeLanding(ulong actor, int from, uint revision, uint segment, Vector3 feet, bool safe)
        {
            var session = NetworkSessionManager.Instance;
            if (from != station || session == null || !session.IsHost || zone.SupportsLanding(feet)) return;
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned && player.OwnerClientId == actor && player.State == PlayerState.Normal
                    && !EscapeDevelopmentSession.FallConsequencesSuppressed(player))
                    player.ServerKill(NetworkPlayer.DeathOrigin.Fall);
        }

        void LateUpdate()
        {
            Watch(HumanCannonSystem.Current);
            var local = NetworkPlayer.Local;
            if (local == null || local.State != PlayerState.Normal || !local.TryGetComponent(out PlayerMover mover))
            { peak = float.NegativeInfinity; return; }
            var feet = local.transform.position;
            bool flying = system != null && system.IsFlying(local.OwnerClientId);
            if (flying || mover.IsAirborne) { peak = Mathf.Max(peak, feet.y); return; }
            float drop = peak - feet.y;
            peak = float.NegativeInfinity;
            if (!mover.Simulated || drop < minimumDrop || !zone.SupportsLanding(feet)) return;
            float impact = Mathf.Sqrt(2f * CurtainCall.Settings.GameSettings.Base.Character.Gravity * drop);
            mover.LaunchBounce(Mathf.Min(bounceSpeed, impact * restitution));
        }
    }
}

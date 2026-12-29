using System.Collections.Generic;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using CurtainCall.UI.SceneIntegration;
using UnityEngine;

namespace CurtainCall.Tightrope
{
    /// <summary>
    /// 목마 아래 사람의 F 짧게 누르기 = 위 사람들을 앞에 내려놓기(Task-20261220-244, 2026-12-20 사용자 결정).
    /// 바로 위 사람만 아래 사람 앞 바닥에 세우고, 그 위에 탄 사람들은 목마를 유지한 채 함께 내려온다.
    /// 던지기와 같은 조건(손이 비어 있고 위 사람이 있음)에서 땅에 서 있을 때만 된다. 앞쪽에 설 자리가 없으면(벽 앞·외줄 위 등)
    /// "앞에 내려놓을 자리가 없어 내려놓을 수 없습니다." 안내를 띄우고 목마를 그대로 유지한다.
    /// </summary>
    public sealed partial class PiggybackSystem
    {
        const string PutDownResult = "내려놓기: 위 사람들을 앞에 내려놓음";
        const string NoPutDownSpace = "앞에 내려놓을 자리가 없어 내려놓을 수 없습니다.";
        HudRoleCard putDownFeedback;

        void ShowPutDownFeedback(string result)
        {
            if (result == NoPutDownSpace && (!putDownFeedback || putDownFeedback.Closing))
                putDownFeedback = HudUIManager.Current.ShowFeedback(result, transform);
        }

        void RequestPutDown(NetworkPlayer local)
        {
            if (session == null || local == null) return;
            if (session.IsHost) ShowResult(ServerTryPutDown(LocalClientId));
            else SendRequest(Request.PutDown);
        }

        internal string ServerTryPutDown(ulong carrierId)
        {
            var carrier = FindPlayer(carrierId);
            if (!CanThrow(carrier)) return "거부: 지금은 내려놓을 수 없음";
            if (carrier.IsAirborne) return "거부: 공중에서는 내려놓을 수 없음";
            var placed = GetAbove(carrier);
            if (!placed.TryGetComponent(out PlayerMover mover)) return "거부: 위 사람 몸통을 찾지 못함";
            // 내려놓은 사람 위에 탄 사람까지 모두 설 수 있는 높이가 있어야 한다.
            float height = 0f;
            for (var member = placed; member != null; member = GetAbove(member))
                height += member.TryGetComponent(out PlayerMover memberMover)
                    ? Mathf.Max(memberMover.BodyHeight, GameSettings.Base.Character.CapsuleHeight) : GameSettings.Base.Character.CapsuleHeight;
            if (!TryFindFrontFloor(carrier, mover, height, out var feet)) return NoPutDownSpace;
            belowOf.Remove(placed.OwnerClientId);
            aboveOf.Remove(carrierId);
            if (placed.TryGetComponent(out IThrowLaunchReceiver receiver)) receiver.ReceivePutDown(feet);
            ServerBroadcast(placements: new Dictionary<ulong, Vector3> { [placed.OwnerClientId] = feet });
            return PutDownResult;
        }

        /// <summary>
        /// 아래 사람 앞쪽(정면 → 좌우 45도, 가까운 고리부터)에서 발 높이가 비슷하고 위가 트인 빈 바닥.
        /// 옆(90도)이나 뒤로는 돌리지 않는다. 앞에 자리가 없으면 안내만 띄우고 내려놓기를 취소한다(2026-12-23 사용자 결정).
        /// </summary>
        static bool TryFindFrontFloor(NetworkPlayer carrier, PlayerMover mover, float stackHeight, out Vector3 feet)
        {
            feet = default;
            float radius = Mathf.Max(mover.BodyRadius, GameSettings.Base.Character.CapsuleRadius);
            float separation = radius * 2f + GameSettings.Base.Character.PlayerGap + .12f;
            Vector3 origin = carrier.transform.position, front = carrier.transform.forward;
            front.y = 0f;
            if (front.sqrMagnitude < .0001f) front = Vector3.forward;
            front.Normalize();
            float[] angles = { 0f, 45f, -45f };
            for (int ring = 0; ring < 3; ring++)
                foreach (float angle in angles)
                {
                    Vector3 candidate = origin + Quaternion.Euler(0f, angle, 0f) * front * (separation + .01f + ring * radius * 1.5f);
                    if (!Physics.Raycast(candidate + Vector3.up * 1.2f, Vector3.down, out var hit, 2.4f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        || hit.normal.y < .7f || Mathf.Abs(hit.point.y - origin.y) > .5f
                        || hit.collider.GetComponentInParent<NetworkPlayer>() != null
                        || TightropeCourse.IsRopeSurface(hit.collider)) continue;
                    Vector3 position = hit.point + Vector3.up * .035f;
                    if (Physics.CheckCapsule(position + Vector3.up * radius, position + Vector3.up * Mathf.Max(radius, stackHeight - radius), radius,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        || Physics.Linecast(origin + Vector3.up * .6f, position + Vector3.up * .6f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    feet = position;
                    return true;
                }
            return false;
        }
    }
}

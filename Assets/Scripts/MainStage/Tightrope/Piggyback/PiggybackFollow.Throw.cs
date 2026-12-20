using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Tightrope
{
    /// <summary>목마 던지기(내 캐릭터가 날아가는 쪽)와 떨어지는 중 머리 위 착지 탑승 감지(Task-20261220-244).</summary>
    public sealed partial class PiggybackFollow
    {
        const float LandingRequestInterval = .2f;
        float landingRequestedAt = -10f;
        float lastLocalFeetY = float.NaN;

        /// <summary>
        /// 호스트가 승인한 던지기를 내 캐릭터에 적용한다. 지금 머리 위 위치에서 이동 계산을 켜고 발사하며,
        /// 연결 해제가 도착할 때까지 머리 위로 되돌리지 않는다(분리 점프와 같은 대기 규칙).
        /// 외줄 위에서는 예상 착지점 근처의 쓸 수 있는 줄로 착지를 맞춘다.
        /// </summary>
        internal void LaunchThrown(NetworkPlayer local, Vector3 velocity)
        {
            if (local == null || !local.TryGetComponent(out PlayerMover mover)) return;
            hopping = false;
            hopHeight = hopSpeed = 0f;
            localMover = mover;
            var body = mover.Body;
            if (body != null) { body.enabled = false; body.enabled = true; }
            mover.Simulated = true;
            mover.LaunchThrow(velocity, GameSettings.Tightrope.Piggyback.ThrowAirSteer, RopeThrowTarget(local, mover, velocity));
            launchedAt = Time.time;
            lastLocalFeetY = local.transform.position.y;
        }

        /// <summary>외줄 이동 중이면 예상 착지점에서 보정 거리 안의 쓸 수 있는 줄 위 지점. 없으면 null(보정 없이 날아감).</summary>
        internal static Vector3? RopeThrowTarget(NetworkPlayer local, PlayerMover mover, Vector3 velocity)
        {
            var course = TightropeCourse.Current;
            float snap = GameSettings.Tightrope.Piggyback.RopeThrowSnap;
            if (snap <= 0f || course == null || !course.IsTraversalActive) return null;
            Vector3 start = local.transform.position;
            float gravity = Mathf.Max(.01f, GameSettings.Base.Character.Gravity);
            // 목마 위층은 위치를 아래 사람이 맡아 조작 방식이 줄 조작으로 바뀌지 않았을 수 있다.
            // 바로 아래(목마 4층 높이 안)에 쓸 수 있는 줄이 있으면 줄 위에서 던진 것으로 본다. 줄 높이 기준으로 착지 시각을 구한다.
            if (!course.TryGetRopePoint(start, out int lane, out float distance) || !course.IsLaneUsable(lane, distance)) return null;
            Vector3 below = course.GetLanePosition(lane, distance);
            float ropeY = below.y;
            float drop = start.y - ropeY;
            if (!course.UsesRopeRules(local)
                && (drop < -.2f || drop > 7f || Vector3.ProjectOnPlane(start - below, Vector3.up).sqrMagnitude > .8f * .8f)) return null;
            float root = velocity.y * velocity.y + 2f * gravity * drop;
            if (root < 0f) return null;
            float time = (velocity.y + Mathf.Sqrt(root)) / gravity;
            Vector3 landing = start + Vector3.ProjectOnPlane(velocity, Vector3.up) * time;
            landing.y = ropeY;
            if (!course.TryGetRopePoint(landing, out int targetLane, out float targetDistance)
                || !course.IsLaneUsable(targetLane, targetDistance)) return null;
            Vector3 point = course.GetLanePosition(targetLane, targetDistance);
            return Vector3.ProjectOnPlane(point - landing, Vector3.up).sqrMagnitude <= snap * snap ? point : null;
        }

        /// <summary>
        /// 내 캐릭터가 혼자 떨어지는 중(일반 이동)에 다른 단원·목마 맨 위 머리에 닿으면 호스트에 탑승을 요청한다.
        /// 외줄 이동은 기존 옆줄 착지 합류가 맡는다.
        /// </summary>
        void UpdateLandingMount(NetworkPlayer local)
        {
            if (local == null || !GameSettings.Tightrope.Piggyback.LandingMount || system == null || !system.IsGameplayActive)
            { lastLocalFeetY = float.NaN; return; }
            float y = local.transform.position.y;
            float previous = lastLocalFeetY;
            lastLocalFeetY = y;
            if (local.State != PlayerState.Normal || system.IsInStack(local) || local.IsDroppingFromSupport || IsCrossing(local)
                || !local.TryGetComponent(out PlayerMover mover) || !mover.Simulated || !mover.FreeMovement || !mover.IsAirborne) return;
            if (float.IsNaN(previous) || y >= previous - .0001f) return; // 내려가는 중에만
            if (Time.time - landingRequestedAt < LandingRequestInterval) return;
            var target = system.FindLandingTarget(local, mover, local.transform.position);
            if (target == null) return;
            landingRequestedAt = Time.time;
            system.RequestLandingLink(target);
        }
    }
}

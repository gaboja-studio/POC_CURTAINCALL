using System.Collections.Generic;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using CurtainCall.WorldIndicators;
using UnityEngine;

namespace CurtainCall.Tightrope
{
    /// <summary>
    /// 목마 던지기 차징·예상 궤적(Task-20261220-244).
    /// F를 짧게 누르면 위 사람들을 앞에 내려놓고(PutDown), 공통 길게 누르기 기준을 넘겨 누르고 있으면 힘이 최소→최대→최소를 반복하며
    /// 대포 탑승 때와 같은 공용 궤적 화살표로 날아갈 사람의 발 궤적을 보여 준다.
    /// F를 떼는 순간의 힘으로 던진다. 힘은 인원 수와 무관하다. 궤적은 던지는 사람 화면에만 보인다(2026-12-20 사용자 결정).
    /// </summary>
    public sealed partial class PiggybackSystem
    {
        bool throwCharging;
        float throwChargeStartedAt;
        NetworkPlayer previewThrown;
        Vector3 previewVelocity;
        int previewFrame = -1;
        TrajectoryIndicatorView previewView;
        readonly List<Vector3> previewPoints = new(128);
        static readonly RaycastHit[] previewHits = new RaycastHit[32];

        /// <summary>내 던지기 차징 값(0 최소 ~ 1 최대). 차징 중이 아니면 -1.</summary>
        public float LocalThrowCharge => throwCharging ? Rules.ThrowCharge(Time.time - throwChargeStartedAt) : -1f;

        void UpdateLocalThrowCharge(NetworkPlayer local)
        {
            if (local == null || !local.TryGetComponent(out PlayerInputReader reader) || !reader.isActiveAndEnabled)
            {
                throwCharging = false;
                return;
            }
            var input = reader.Current;
            bool can = !InputGate.IsBlocked && CanThrow(local);
            if (!throwCharging)
            {
                if (!can) return;
                // 짧게 눌렀다 떼면(공통 길게 누르기 기준 전) 던지지 않고 위 사람들을 앞에 내려놓는다(2026-12-20 사용자 결정).
                if (input.InteractTapped)
                {
                    if (CommonInteractionSelection.Consume(local, ThrowToken)) RequestPutDown(local);
                    return;
                }
                // 길게 누르기 기준에 닿은 순간부터 차징을 시작한다(그 전까지는 누르기 링이 찬다).
                if (!input.InteractHeld || input.InteractHoldProgress < 1f || !CommonInteractionSelection.Allows(local, ThrowToken)) return;
                throwCharging = true;
                throwChargeStartedAt = Time.time;
            }
            // 위 사람이 내리거나 손이 바빠지면 차징을 취소한다(던지지 않음).
            if (!can) { throwCharging = false; return; }
            float charge = Rules.ThrowCharge(Time.time - throwChargeStartedAt);
            if (input.InteractHeld)
            {
                ShowThrowPreview(GetAbove(local), LocalThrowVelocity(local, charge));
                return;
            }
            throwCharging = false;
            if (CommonInteractionSelection.Consume(local, ThrowToken)) RequestThrow(local, charge);
        }

        /// <summary>이번 프레임 던지기 예상 궤적을 보여 달라고 요청한다. 요청이 없는 프레임에는 숨긴다.</summary>
        public void ShowThrowPreview(NetworkPlayer thrown, Vector3 velocity)
        {
            if (thrown == null || !float.IsFinite(velocity.sqrMagnitude)) return;
            previewThrown = thrown;
            previewVelocity = velocity;
            previewFrame = Time.frameCount;
        }

        void LateUpdate()
        {
            if (previewFrame != Time.frameCount || previewThrown == null || !previewThrown.IsSpawned || !GameSettings.WorldUi.enabled)
            {
                previewView?.Hide();
                return;
            }
            if (previewView == null) previewView = WorldIndicatorFactory.Trajectory(transform);
            if (previewView == null) return;
            bool blocked = BuildThrowPath(previewThrown, previewVelocity, previewPoints);
            previewView.Show(previewPoints, blocked);
        }

        /// <summary>
        /// 날아갈 사람 발의 예상 궤적. 실제 발사(<see cref="PlayerMover.LaunchThrow"/>)와 같이 외줄 착지 보정을 반영하고,
        /// 바닥(위를 향한 면)에 닿으면 착지, 벽 등 옆면에 막히면 막힘으로 끝낸다. 공중 조작은 반영하지 않는다.
        /// </summary>
        internal static bool BuildThrowPath(NetworkPlayer thrown, Vector3 velocity, List<Vector3> points)
        {
            points.Clear();
            Vector3 position = thrown.transform.position;
            points.Add(position);
            float gravity = Mathf.Max(.01f, GameSettings.Base.Character.Gravity);
            float duration = float.PositiveInfinity;
            if (thrown.TryGetComponent(out PlayerMover mover) && PiggybackFollow.RopeThrowTarget(thrown, mover, velocity) is { } rope)
            {
                Vector3 delta = rope - position;
                float root = velocity.y * velocity.y - 2f * gravity * delta.y;
                float time = root >= 0f ? (velocity.y + Mathf.Sqrt(root)) / gravity : 0f;
                if (time > .05f)
                {
                    velocity = Vector3.ProjectOnPlane(delta, Vector3.up) / time + Vector3.up * velocity.y;
                    duration = time;
                }
            }
            var settings = GameSettings.WorldUi;
            float dt = Mathf.Clamp(settings.cannonStepSeconds, .01f, .15f), limit = Mathf.Max(.2f, settings.cannonArcLength);
            float distance = 0f, elapsed = 0f;
            int samples = Mathf.Clamp(settings.cannonMaxSamples, 32, 512);
            for (int i = 0; i < samples && distance < limit && elapsed < duration; i++)
            {
                float stepTime = Mathf.Min(dt, duration - elapsed);
                Vector3 step = BallisticMotion.Step(ref velocity, Vector3.zero, gravity, stepTime);
                elapsed += stepTime;
                float length = step.magnitude;
                if (length < .00001f) continue;
                if (distance + length > limit) { step *= (limit - distance) / length; length = step.magnitude; }
                int count = Physics.RaycastNonAlloc(position, step / length, previewHits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float nearest = length;
                bool hit = false, wall = false;
                for (int h = 0; h < count; h++)
                {
                    // 사람 몸은 막지 않는다(머리 위 착지 탑승은 별도 판정).
                    if (previewHits[h].collider.GetComponentInParent<NetworkPlayer>() != null || previewHits[h].distance > nearest) continue;
                    nearest = previewHits[h].distance;
                    hit = true;
                    wall = previewHits[h].normal.y < .5f;
                }
                position += step / length * nearest;
                distance += nearest;
                points.Add(position);
                if (hit) return wall;
            }
            return false;
        }
    }
}

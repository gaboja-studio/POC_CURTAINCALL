using System.Collections.Generic;
using CurtainCall.Cameras;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using CurtainCall.WorldIndicators;
using Unity.Collections;
using Unity.Netcode;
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
        const int ThrowAimViewPriority = 225;
        const float ThrowAimEnterDuration = .22f;
        const float ThrowAimReturnDuration = .30f;
        readonly Dictionary<ulong, (ulong Rider, uint Attempt, ulong[] Passengers)> throwCharges = new();
        readonly Dictionary<ulong, uint> lastChargeAttempts = new();
        readonly Queue<(ulong Thrower, uint Attempt, Vector3 Velocity, int Frame)> pendingThrows = new();
        readonly List<ulong> invalidThrowCharges = new();
        NetworkPlayer throwChargeRider;
        uint nextThrowChargeAttempt;
        uint localThrowChargeAttempt;
        bool throwChargeConfirmed;
        bool throwChargeNeedsRelease;
        CameraViewDirector throwAimDirector;
        CameraViewPreset throwAimView;
        float throwChargeStartedAt;
        NetworkPlayer previewThrown;
        Vector3 previewVelocity;
        int previewFrame = -1;
        TrajectoryIndicatorView previewView;
        readonly List<Vector3> previewPoints = new(128);
        static readonly RaycastHit[] previewHits = new RaycastHit[32];

        /// <summary>내 던지기 차징 값(0 최소 ~ 1 최대). 차징 중이 아니면 -1.</summary>
        public float LocalThrowCharge => throwChargeRider != null ? Rules.ThrowCharge(Time.time - throwChargeStartedAt) : -1f;

        void UpdateLocalThrowCharge(NetworkPlayer local)
        {
            if (local == null || !local.TryGetComponent(out PlayerInputReader reader) || !reader.isActiveAndEnabled)
            {
                CancelLocalThrowCharge();
                return;
            }
            var input = reader.Current;
            if (throwChargeNeedsRelease)
            {
                if (!input.InteractHeld) throwChargeNeedsRelease = false;
                return;
            }
            bool can = !InputGate.IsBlocked && CanThrow(local);
            var rider = GetAbove(local);
            if (ReferenceEquals(throwChargeRider, null))
            {
                if (!can || session == null) return;
                // 짧게 눌렀다 떼면(공통 길게 누르기 기준 전) 던지지 않고 위 사람들을 앞에 내려놓는다(2026-12-20 사용자 결정).
                if (input.InteractTapped)
                {
                    if (CommonInteractionSelection.Consume(local, ThrowToken)) RequestPutDown(local);
                    return;
                }
                // 길게 누르기 기준에 닿은 순간부터 차징을 시작한다(그 전까지는 누르기 링이 찬다).
                if (!input.InteractHeld || input.InteractHoldProgress < 1f || !CommonInteractionSelection.Allows(local, ThrowToken)
                    || !CanChargeFor(local, rider)) return;
                uint attempt = ++nextThrowChargeAttempt;
                if (!BeginThrowCharge(local, rider, attempt))
                {
                    throwChargeNeedsRelease = true;
                    return;
                }
                throwChargeRider = rider;
                localThrowChargeAttempt = attempt;
                throwChargeConfirmed = session.IsHost;
                throwChargeStartedAt = Time.time;
            }
            if (!can || rider != throwChargeRider) { CancelLocalThrowCharge(); return; }
            float charge = LocalThrowCharge;
            if (input.InteractHeld)
            {
                UpdateThrowAimView();
                ShowThrowPreview(rider, LocalThrowVelocity(local, charge));
                return;
            }
            // 조준하는 동안 새로 화면 중앙에 들어온 물체로 F 대상이 바뀌지 않는다.
            RequestThrow(local, charge, localThrowChargeAttempt);
            ClearLocalThrowCharge();
        }

        bool CanChargeFor(NetworkPlayer thrower, NetworkPlayer rider) => CanThrow(thrower) && rider != null
            && GetAbove(thrower) == rider && TryGetComponent(out PiggybackFollow follow) && follow.RestsOnCarrier(rider);

        bool BeginThrowCharge(NetworkPlayer thrower, NetworkPlayer rider, uint attempt)
        {
            if (session.IsHost) return ServerBeginThrowCharge(thrower.OwnerClientId, rider.OwnerClientId, attempt);
            var manager = Messaging;
            if (manager == null) return false;
            using var writer = new FastBufferWriter(SceneHeaderBytes + 1 + sizeof(ulong) + sizeof(uint), Allocator.Temp);
            writer.WriteValueSafe(ActiveSceneName());
            writer.WriteValueSafe((byte)Request.BeginCharge);
            writer.WriteValueSafe(rider.OwnerClientId);
            writer.WriteValueSafe(attempt);
            manager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            return true;
        }

        bool ServerBeginThrowCharge(ulong thrower, ulong rider, uint attempt)
        {
            if (attempt == 0 || (lastChargeAttempts.TryGetValue(thrower, out uint last) && attempt <= last)) return false;
            lastChargeAttempts[thrower] = attempt;
            if (throwCharges.ContainsKey(thrower) || IsCarriedByChargingPlayer(thrower)
                || !CanChargeFor(FindPlayer(thrower), FindPlayer(rider))) return false;

            var passengers = new List<ulong>();
            for (ulong lower = thrower; aboveOf.TryGetValue(lower, out ulong upper); lower = upper)
            {
                if (throwCharges.ContainsKey(upper) || !CanThrowPassenger(upper)) return false;
                passengers.Add(upper);
            }
            throwCharges.Add(thrower, (rider, attempt, passengers.ToArray()));
            ServerBroadcast();
            return true;
        }

        bool CanThrowPassenger(ulong id)
        {
            var passenger = FindPlayer(id);
            return passenger != null && passenger.IsSpawned && !LeavesStackNow(passenger)
                && (!passenger.TryGetComponent(out PlayerBalance balance) || !balance.HasFallen)
                && TryGetComponent(out PiggybackFollow follow) && follow.RestsOnCarrier(passenger);
        }

        bool MatchesPassengerLinks(ulong thrower, ulong[] passengers)
        {
            ulong lower = thrower;
            foreach (ulong expected in passengers)
            {
                if (!aboveOf.TryGetValue(lower, out ulong upper) || upper != expected) return false;
                lower = upper;
            }
            return !aboveOf.ContainsKey(lower);
        }

        bool IsChargeValid(ulong thrower, (ulong Rider, uint Attempt, ulong[] Passengers) charge)
        {
            if (!MatchesPassengerLinks(thrower, charge.Passengers)
                || !CanChargeFor(FindPlayer(thrower), FindPlayer(charge.Rider))) return false;
            foreach (ulong passenger in charge.Passengers)
                if (!CanThrowPassenger(passenger)) return false;
            return true;
        }

        void QueueThrow(ulong thrower, uint attempt, Vector3 velocity)
        {
            if (!throwCharges.TryGetValue(thrower, out var charge) || charge.Attempt != attempt) return;
            pendingThrows.Enqueue((thrower, attempt, velocity, Time.frameCount));
        }

        void ServerResolvePendingThrows()
        {
            // Resolve after the host's link updates. One frame lets same-frame dismount and fall reports win.
            while (pendingThrows.Count > 0 && pendingThrows.Peek().Frame != Time.frameCount)
            {
                var request = pendingThrows.Dequeue();
                if (!throwCharges.TryGetValue(request.Thrower, out var charge) || charge.Attempt != request.Attempt) continue;
                throwCharges.Remove(request.Thrower);
                if (!IsChargeValid(request.Thrower, charge) || !float.IsFinite(request.Velocity.sqrMagnitude)
                    || request.Velocity.sqrMagnitude < .0001f)
                {
                    ServerBroadcast();
                    Reply(request.Thrower, "취소: 던지기 조건이 바뀌었습니다.");
                    continue;
                }
                Reply(request.Thrower, ServerTryThrow(request.Thrower, request.Velocity));
            }
        }

        void ServerCancelThrowCharge(ulong thrower, uint attempt)
        {
            if (throwCharges.TryGetValue(thrower, out var charge) && charge.Attempt == attempt)
            {
                throwCharges.Remove(thrower);
                ServerBroadcast();
            }
        }

        bool PruneThrowCharges()
        {
            invalidThrowCharges.Clear();
            foreach (var charge in throwCharges)
                if (!IsChargeValid(charge.Key, charge.Value)) invalidThrowCharges.Add(charge.Key);
            foreach (ulong thrower in invalidThrowCharges)
            {
                throwCharges.Remove(thrower);
                Reply(thrower, "취소: 함께 던져질 단원의 상태가 바뀌었습니다.");
            }
            return invalidThrowCharges.Count > 0;
        }

        public bool IsCarriedByChargingPlayer(NetworkPlayer rider) =>
            rider != null && IsCarriedByChargingPlayer(rider.OwnerClientId);

        bool IsCarriedByChargingPlayer(ulong rider)
        {
            for (ulong above = rider; belowOf.TryGetValue(above, out ulong below); above = below)
                if (throwCharges.TryGetValue(below, out var charge) && charge.Rider == above) return true;
            return false;
        }

        bool CancelChargesBelow(ulong rider)
        {
            bool changed = false;
            for (ulong above = rider; belowOf.TryGetValue(above, out ulong below); above = below)
                changed |= throwCharges.Remove(below);
            return changed;
        }

        void ReadThrowCharges(ref FastBufferReader reader)
        {
            throwCharges.Clear();
            if (!reader.TryBeginRead(sizeof(int))) return;
            reader.ReadValueSafe(out int count);
            if (count < 0 || count > (reader.Length - reader.Position) / (2 * sizeof(ulong) + sizeof(uint))) return;
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong below);
                reader.ReadValueSafe(out ulong above);
                reader.ReadValueSafe(out uint attempt);
                throwCharges[below] = (above, attempt, null);
            }
        }

        void RefreshLocalChargeFromHost()
        {
            if (throwChargeRider == null) return;
            if (throwCharges.TryGetValue(LocalClientId, out var charge) && charge.Rider == throwChargeRider.OwnerClientId
                && charge.Attempt == localThrowChargeAttempt)
                throwChargeConfirmed = true;
            else if (throwChargeConfirmed)
            {
                ClearLocalThrowCharge();
                throwChargeNeedsRelease = true;
            }
        }

        void RejectLocalThrowCharge(uint attempt)
        {
            if (attempt == 0 || attempt != localThrowChargeAttempt) return;
            ClearLocalThrowCharge();
            throwChargeNeedsRelease = true;
        }

        void ClearLocalThrowCharge()
        {
            if (ReferenceEquals(previewThrown, throwChargeRider)) previewFrame = -1;
            throwChargeRider = null;
            localThrowChargeAttempt = 0;
            throwChargeConfirmed = false;
            throwAimDirector?.ReleaseView(this);
            throwAimDirector = null;
        }

        void CancelLocalThrowCharge()
        {
            if (ReferenceEquals(throwChargeRider, null)) return;
            uint attempt = localThrowChargeAttempt;
            ClearLocalThrowCharge();
            throwChargeNeedsRelease = true;
            if (session == null) return;
            if (session.IsHost) { ServerCancelThrowCharge(LocalClientId, attempt); return; }
            var manager = Messaging;
            if (manager == null) return;
            using var writer = new FastBufferWriter(SceneHeaderBytes + 1 + sizeof(uint), Allocator.Temp);
            writer.WriteValueSafe(ActiveSceneName());
            writer.WriteValueSafe((byte)Request.CancelCharge);
            writer.WriteValueSafe(attempt);
            manager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        void ResetThrowCharges()
        {
            ClearLocalThrowCharge();
            throwChargeNeedsRelease = false;
            throwCharges.Clear();
            lastChargeAttempts.Clear();
            pendingThrows.Clear();
        }

        void UpdateThrowAimView()
        {
            var director = CameraViewDirector.Current;
            if (throwAimDirector != director) throwAimDirector?.ReleaseView(this);
            throwAimDirector = director;
            if (director == null || director.Settings == null || director.Settings.FirstPerson == null) return;
            if (throwAimView == null)
            {
                throwAimView = Instantiate(director.Settings.FirstPerson);
                throwAimView.hideFlags = HideFlags.DontSave;
                throwAimView.TransitionDuration = ThrowAimEnterDuration;
            }
            director.RequestTemporaryAimView(this, throwAimView, ThrowAimViewPriority, ThrowAimReturnDuration);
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

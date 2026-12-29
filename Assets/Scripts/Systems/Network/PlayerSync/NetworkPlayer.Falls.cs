using System;
using CurtainCall.Damage;
using CurtainCall.EscapeRoute;
using CurtainCall.HumanCannon;
using CurtainCall.Player;
using CurtainCall.Settings;
using CurtainCall.Tightrope;
using CurtainCall.WaitingRoom;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CurtainCall.Network.PlayerSync
{
    public sealed partial class NetworkPlayer
    {
        readonly NetworkVariable<bool> droppingFromSupport = new(false);
        bool localSupportDrop;
        public bool IsDroppingFromSupport => droppingFromSupport.Value || IsOwner && localSupportDrop;
        float fallPeak;
        bool fallTracking, fallAirborne, landingPending, naturalFallQueued;
        int fallScene, fallRestart, fallRevive;
        uint fallSequence, acceptedFallSequence;
        uint ownerPeakSequence;
        float ownerFallPeak;
        float nextLandingReport, nextSupportReport;
        float nextWorldDeathReport;
        float pendingLandingPeak;
        Vector3 pendingLandingFeet;
        float reportedPeak;
        bool fallTeleportPending;
        Vector3 fallTeleportDestination;
        // 2026-11-26 사용자: 목마에서 해제해 떨어지는 것은 부상 규칙의 예외. 목마 위에 있던 높이(맨 아래 단원 발 기준)를
        // 이번 낙하 구간에서 빼고 판정한다. 4인 목마 맨 위(발 약 4.5m)가 내려와도 같은 바닥이면 다치지 않는다.
        // 구덩이로 떨어진 실제 낙차와 연쇄 추락(아래 단원 추락)은 기존 규칙대로다(PrepareNaturalFall이 지운다).
        float stackFallCredit;
        /// <summary>현재 낙하 구간에서 부상 판정 높이에서 빼는 목마 높이(m). 0이면 일반 낙하.</summary>
        public float StackFallCredit => stackFallCredit;
        float DamagePeak(float peak) => peak - stackFallCredit;
        // 2026-12-20 사용자(Task-244): 던지기는 일반 내리기가 아니라서 목마 높이를 빼 주지 않는다(던진 높이 그대로 낙하 판정).
        double throwCreditBlockedUntil = double.NegativeInfinity;
        bool throwCreditBlocked;

        /// <summary>소유자: 목마에서 던져졌다. 호스트가 연결을 끊은 뒤의 낙하에 목마 높이 감면을 적용하지 않는다.</summary>
        public void MarkThrownFromStack()
        {
            throwCreditBlocked = true;
            throwCreditBlockedUntil = Time.timeAsDouble + 2.0;
            stackFallCredit = 0f;
        }

        public void ResetFallTracking()
        {
            stackFallCredit = 0f;
            fallPeak = transform.position.y;
            reportedPeak = fallPeak;
            ownerPeakSequence = 0; ownerFallPeak = fallPeak;
            fallTracking = true; fallAirborne = landingPending = false;
            nextWorldDeathReport = 0f;
            fallTeleportPending = naturalFallQueued = false;
            localSupportDrop = false;
            fallScene = SceneManager.GetActiveScene().handle;
            fallRestart = restartCount.Value; fallRevive = reviveCount.Value;
            if (IsServer) droppingFromSupport.Value = false;
        }

        public void BeginFallAt(Vector3 feet)
        {
            ResetFallTracking();
            fallPeak = reportedPeak = feet.y;
        }

        internal void BeginFlightFallAt(Vector3 origin) => WaitForFallTeleport(origin);

        [Rpc(SendTo.Server, RequireOwnership = true)]
        void ReportFallPeakRpc(float peak, int restart, int revive, uint sequence)
            => AcceptFallPeak(peak, restart, revive, sequence);

        bool AcceptFallPeak(float peak, int restart, int revive, uint sequence)
        {
            if (!IsServer || !CurrentFallEpoch(restart, revive) || State != PlayerState.Normal || HeldAboveGround()
                || sequence == 0 || !NewerFallSequence(sequence, acceptedFallSequence)
                || NewerFallSequence(ownerPeakSequence, sequence) || !float.IsFinite(peak)
                || peak > transform.position.y + 2f) return false;
            ownerFallPeak = ownerPeakSequence == sequence ? Mathf.Max(ownerFallPeak, peak) : peak;
            ownerPeakSequence = sequence;
            fallPeak = Mathf.Max(fallPeak, peak);
            fallAirborne = true;
            return true;
        }

        static bool NewerFallSequence(uint sequence, uint previous) => unchecked((int)(sequence - previous)) > 0;

        [Rpc(SendTo.Server, RequireOwnership = true)]
        void ReportFallSupportRpc(uint sequence, int restart, int revive, Vector3 feet)
            => AcceptFallSupport(sequence, restart, revive, feet);

        bool AcceptFallSupport(uint sequence, int restart, int revive, Vector3 feet)
        {
            // A walking owner may never become airborne while interpolation briefly loses the host's
            // support probe. Only an acknowledged segment can replace that stale host-only peak.
            if (!IsServer || !CurrentFallEpoch(restart, revive) || sequence != acceptedFallSequence
                || NewerFallSequence(ownerPeakSequence, sequence)
                || State != PlayerState.Normal || HeldAboveGround() || !FiniteFallPoint(feet)
                || (feet - transform.position).sqrMagnitude > 25f || !WalkableSupport.Contains(mover, feet)
                || HumanCannonSystem.Current != null && HumanCannonSystem.Current.IsFlying(OwnerClientId)) return false;
            WaitForFallTeleport(feet);
            return true;
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        void ResetFallTeleportRpc(Vector3 feet, int restart, int revive)
        {
            if (!CurrentFallEpoch(restart, revive) || State != PlayerState.Normal || !FiniteFallPoint(feet)) return;
            CurtainCall.SpaceLink.CampaignPerformanceEntry.ConfirmPlayerPlacement(this, feet);
            CurtainCall.MainStage.CheerPoints.PerformanceCheerRuntime.InvalidateTraversal(OwnerClientId);
            WaitForFallTeleport(feet);
        }

        void WaitForFallTeleport(Vector3 feet)
        {
            BeginFallAt(feet);
            fallTeleportDestination = feet;
            fallTeleportPending = true;
            ResumeAfterFallTeleport();
        }

        bool CurrentFallEpoch(int restart, int revive) => restart == RestartVersion && revive == reviveCount.Value;

        bool ResumeAfterFallTeleport()
        {
            if (!fallTeleportPending) return true;
            // The owner's reset RPC can arrive before NetworkTransform's teleport.
            // One metre is transport tolerance, not fall height: never sample the old pose while waiting.
            if ((transform.position - fallTeleportDestination).sqrMagnitude > 1f) return false;
            // Owner peak reports remain valid while the exact destination pose is in transit.
            fallTeleportPending = false;
            return true;
        }

        /// <summary>목마 위에 서 있으면 맨 아래 단원 발부터 내 발까지의 높이. 목마가 아니면 0.</summary>
        float StackDismountCredit()
        {
            var stack = PiggybackSystem.Current;
            if (stack == null || stack.GetSupportingPlayer(this) == null) return 0f;
            var carrier = stack.GetCarrier(this);
            return carrier != null && carrier != this ? Mathf.Max(0f, transform.position.y - carrier.transform.position.y) : 0f;
        }

        bool HeldAboveGround() => IsBeingRescued || restingBed.Value >= 0
            || HumanCannonPoleSystem.Current != null && HumanCannonPoleSystem.Current.HeldBy(OwnerClientId) >= 0
            || HumanCannonSystem.Current != null && HumanCannonSystem.Current.IsSeated(OwnerClientId)
            || TightropeHangSystem.Current != null && TightropeHangSystem.Current.IsHanging(this)
            || PiggybackSystem.Current != null && PiggybackSystem.Current.GetSupportingPlayer(this) != null;

        void LateUpdate()
        {
            MaintainEscapeCapture();
            if (!IsSpawned || (!IsOwner && !IsServer) || mover == null) return;
            if (naturalFallQueued) { naturalFallQueued = false; BeginNaturalFall(); }
            if (!fallTracking || fallScene != SceneManager.GetActiveScene().handle
                || fallRestart != restartCount.Value || fallRevive != reviveCount.Value
                || State != PlayerState.Normal)
            { ResetFallTracking(); return; }
            if (CurtainCall.UI.SceneIntegration.SceneCurtainTransition.IsActive
                || CurtainCall.Dev.DevStartLauncher.HoldingPlayerMovement
                || EscapeSceneTransfer.HoldingForDeparture || EscapeDevelopmentSession.AwaitingEntrance)
            { ResetFallTracking(); return; }
            if (CheckWorldDeath()) return;
            if (HeldAboveGround())
            {
                // 목마 위에서는 매 프레임 구간을 새로 시작하되, 해제 직후 낙하에 쓸 목마 높이는 남긴다.
                // 던지기 요청 중이면(호스트 해제 전) 감면을 남기지 않는다. 거부되면 잠시 뒤 원래 규칙으로 돌아간다.
                if (throwCreditBlocked && Time.timeAsDouble > throwCreditBlockedUntil) throwCreditBlocked = false;
                float credit = throwCreditBlocked ? 0f : StackDismountCredit();
                ResetFallTracking();
                stackFallCredit = credit;
                return;
            }
            if (throwCreditBlocked) { throwCreditBlocked = false; stackFallCredit = 0f; }

            Vector3 feet = transform.position;
            bool flying = HumanCannonSystem.Current != null && HumanCannonSystem.Current.IsFlying(OwnerClientId);
            bool grounded = !flying && WalkableSupport.Contains(mover, feet)
                && (!IsOwner || mover.Body != null && mover.Body.enabled && mover.Body.isGrounded);
            // Placement acknowledgement already excludes pre-respawn poses. Do not
            // let a pending ordinary fall segment suppress this tutorial recovery.
            if (grounded && TryTutorialFloorRecovery(feet)) return;
            if (!ResumeAfterFallTeleport()) return;
            if (IsOwner && landingPending && Time.unscaledTime >= nextLandingReport) SendPendingFallLanding();
            if (!grounded)
            {
                fallAirborne = true;
                fallPeak = Mathf.Max(fallPeak, feet.y);
                if (IsOwner && !IsServer && fallPeak > reportedPeak + .1f)
                { reportedPeak = fallPeak; ReportFallPeakRpc(DamagePeak(fallPeak), RestartVersion, reviveCount.Value, fallSequence + 1u); }
                return;
            }
            if (!fallAirborne)
            {
                fallPeak = reportedPeak = feet.y;
                if (IsOwner && !IsServer && !landingPending && Time.unscaledTime >= nextSupportReport)
                {
                    nextSupportReport = Time.unscaledTime + .25f;
                    ReportFallSupportRpc(fallSequence, RestartVersion, reviveCount.Value, feet);
                }
                return;
            }
            // Flight landings are resolved by HumanCannonSystem with its revision/segment validation.
            if (flying || !IsOwner) return;
            QueueFallLanding(fallPeak, feet);
            SendPendingFallLanding();
        }

        bool CheckWorldDeath()
        {
            // The owner has the current pose. Sampling a remote host pose here could
            // kill a revived player again while their respawn teleport is in transit.
            if (!IsOwner || !CommonDamageRules.IsBelowWorldDeathY(transform.position.y)) return false;
            if (Time.unscaledTime >= nextWorldDeathReport)
            {
                nextWorldDeathReport = Time.unscaledTime + .25f;
                ReportWorldDeathRpc(transform.position, RestartVersion, reviveCount.Value);
            }
            return true;
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        void ReportWorldDeathRpc(Vector3 feet, int restart, int revive)
            => AcceptWorldDeath(feet, restart, revive);

        bool AcceptWorldDeath(Vector3 feet, int restart, int revive)
        {
            // A report from a scene being replaced is not a playable-world fall.
            if (CurtainCall.Dev.DevStartLauncher.HoldingPlayerMovement
                || CurtainCall.UI.SceneIntegration.SceneCurtainTransition.IsActive) return false;
            if (!IsServer || !CurrentFallEpoch(restart, revive) || State != PlayerState.Normal || !FiniteFallPoint(feet)
                || !CommonDamageRules.IsBelowWorldDeathY(feet.y)) return false;
            Vector3 observed = LatestOwnerPosition;
            if (!FiniteFallPoint(observed) || Vector3.ProjectOnPlane(feet - observed, Vector3.up).sqrMagnitude > 25f) return false;
            // Fast downward movement can outrun the host's interpolated Y by more than five metres.
            // Once both poses are below the common plane, vertical lag cannot make the fall safe.
            // A respawn above the plane still rejects the distant old pose, in addition to epoch checks.
            if ((feet - observed).sqrMagnitude > 25f
                && !CommonDamageRules.IsBelowWorldDeathY(observed.y)) return false;
            return ServerKill(DeathOrigin.MapExit);
        }

        bool TryTutorialFloorRecovery(Vector3 feet)
        {
            if (!IsServer || !IsTutorialFloorFall(feet)
                || !ServerKill(DeathOrigin.Fall)) return false;
            ResetFallTracking();
            return true;
        }

        bool IsTutorialFloorFall(Vector3 feet) => WaitingRoomRehearsal.ShouldRestartAfterFloorLanding(this, feet)
            || WaitingRoomCannonRehearsal.ShouldRestartAfterFloorLanding(this, feet);

        void QueueFallLanding(float peak, Vector3 feet)
        {
            fallSequence++;
            landingPending = true;
            // 목마 해제 구간은 목마 높이를 뺀 높이로 보고한다. 착지점보다 낮게 보내면 호스트가 거부하므로 착지 높이로 제한한다.
            peak = Mathf.Max(feet.y, DamagePeak(peak));
            stackFallCredit = 0f;
            pendingLandingPeak = peak; pendingLandingFeet = feet;
            // The host owner does not send peak RPCs to itself. Preserve its measured segment before
            // starting the next one, so the server's upper-bound check still accepts a real high fall.
            if (IsServer && IsOwner) { ownerPeakSequence = fallSequence; ownerFallPeak = peak; }
            // Begin the next movement segment immediately. An old ACK cannot erase its jump peak,
            // and retransmissions retain the original contact instead of a later point down the stairs.
            fallAirborne = false;
            fallPeak = reportedPeak = feet.y;
        }

        void SendPendingFallLanding()
        {
            nextLandingReport = Time.unscaledTime + .25f;
            ReportFallLandingRpc(fallSequence, RestartVersion, reviveCount.Value, pendingLandingPeak, pendingLandingFeet);
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        void ReportFallLandingRpc(uint sequence, int restart, int revive, float peak, Vector3 feet)
        {
            if (AcceptFallLanding(sequence, restart, revive, peak, feet)) ConfirmFallLandingRpc(sequence, restart, revive);
        }

        bool AcceptFallLanding(uint sequence, int restart, int revive, float peak, Vector3 feet)
        {
            if (!IsServer || !CurrentFallEpoch(restart, revive) || sequence == 0) return false;
            // A retry of an already accepted landing needs its ACK, never another damage evaluation.
            if (sequence == acceptedFallSequence) return true;
            float observedPeak = Mathf.Max(fallPeak, transform.position.y);
            if (ownerPeakSequence == sequence) observedPeak = Mathf.Max(observedPeak, ownerFallPeak);
            if (State != PlayerState.Normal || HeldAboveGround() || !NewerFallSequence(sequence, acceptedFallSequence)
                || !float.IsFinite(peak) || !FiniteFallPoint(feet)
                || (feet - transform.position).sqrMagnitude > 25f
                || peak < feet.y || peak > observedPeak + 2f
                || !WalkableSupport.Contains(mover, feet)
                || HumanCannonSystem.Current != null && HumanCannonSystem.Current.IsFlying(OwnerClientId)) return false;
            acceptedFallSequence = sequence;
            uint futureSequence = NewerFallSequence(ownerPeakSequence, sequence) ? ownerPeakSequence : 0;
            float futurePeak = ownerFallPeak;
            float segmentPeak = ownerPeakSequence == sequence ? Mathf.Max(peak, ownerFallPeak) : peak;
            // The owner reports the peak/contact of this exact segment. A host pose or owner peak
            // belonging to the following jump is an upper-bound check, not extra height for this landing.
            bool rebounded = CompleteFall(segmentPeak - feet.y, feet, null);
            // Valid owner landings can finish even if the exact teleport destination frame was skipped.
            // Every accepted ordinary landing uses reported contact, even when the server pose is delayed.
            if (!rebounded && State == PlayerState.Normal)
            {
                WaitForFallTeleport(feet);
                if (futureSequence != 0)
                {
                    ownerPeakSequence = futureSequence; ownerFallPeak = futurePeak;
                    fallPeak = Mathf.Max(fallPeak, futurePeak); fallAirborne = true;
                }
            }
            return true;
        }

        [Rpc(SendTo.Owner)]
        void ConfirmFallLandingRpc(uint sequence, int restart, int revive)
        {
            AcknowledgeFallLanding(sequence, restart, revive);
        }

        void AcknowledgeFallLanding(uint sequence, int restart, int revive)
        {
            if (!landingPending || !CurrentFallEpoch(restart, revive) || sequence != fallSequence) return;
            landingPending = false;
            // Host tracking resets on acceptance; a remote owner only receives this ACK.
            // Finish this contact without clearing the peak of a jump already in progress.
            localSupportDrop = false;
        }

        static bool FiniteFallPoint(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

        public float FallHeightAt(Vector3 feet) => Mathf.Max(0f, (fallTracking ? DamagePeak(fallPeak) : transform.position.y) - feet.y);

        /// <summary>모든 착지의 피해/장비 순서. 반동이 성공하면 착지 종료와 피해를 실행하지 않는다.</summary>
        public bool CompleteFall(float height, Vector3 feet, Func<bool> rebound = null, Action land = null)
        {
            if (!IsServer || !ServerCanTakeDamage() || !float.IsFinite(height)) { land?.Invoke(); ResetFallTracking(); return false; }
            if (IsTutorialFloorFall(feet))
            {
                land?.Invoke();
                ResetFallTracking();
                ServerKill(DeathOrigin.Fall);
                return false;
            }
            var outcome = IsSafeLandingSpot(feet) ? FallOutcome.Safe : CommonDamageRules.Fall(height);
            bool protectedFall = EscapeDevelopmentSession.FallConsequencesSuppressed(this);
            if (outcome != FallOutcome.Safe && !protectedFall && rebound != null && rebound())
            { ResetFallTracking(); return true; }
            land?.Invoke();
            ResetFallTracking();
            if (protectedFall || outcome == FallOutcome.Safe) return false;
            HumanCannonSystem.NotifyCommonFall(this);
            if (outcome == FallOutcome.Dead) ServerKill(DeathOrigin.Fall);
            else ServerCut(GameSettings.Base.BodyDamage.FallInjuryCutCount, null, DeathOrigin.Fall);
            return false;
        }

        /// <summary>높이와 무관하게 부상 없이 끝나는 착지 위치(외줄 접촉·안전 착지 구역·대기실 안전 낙하).</summary>
        bool IsSafeLandingSpot(Vector3 feet)
        {
            var course = TightropeCourse.Current;
            return GameSettings.Base.BodyDamage.SafeRopeLanding && course != null && course.IsTraversalActive
                    && course.TryGetSupportingRopeAt(mover, feet, out _)
                || GameSettings.Base.BodyDamage.SafeLandingZones && HumanCannonLandingZone.ContainsLanding(mover, feet)
                || GameSettings.WaitingRoom.SafeFallLandings && WaitingRoomScenes.IsWaitingRoom(SceneManager.GetActiveScene());
        }

        /// <summary>
        /// 표시용 예측: 지금 낙하가 이 발 위치에서 끝나면 부상·사망 없이 끝나는지. <see cref="CompleteFall"/>과 같은 규칙
        /// (교육 바닥 낙하 = 위험, 개발 보호·안전 착지 위치 = 안전, 그 밖은 지금까지의 최고점 기준 낙하 높이)을 쓴다.
        /// 반동 장비(스프링 신발)는 보지 않는다. 최고점은 소유자·호스트만 알고, 다른 화면은 현재 높이로 대신한다.
        /// </summary>
        public bool PredictsSafeLanding(Vector3 feet)
        {
            if (IsTutorialFloorFall(feet)) return false;
            if (EscapeDevelopmentSession.FallConsequencesSuppressed(this) || IsSafeLandingSpot(feet)) return true;
            return CommonDamageRules.Fall(FallHeightAt(feet)) == FallOutcome.Safe;
        }

        bool TryOrdinarySpringRebound()
        {
            var carry = PropCarry.Instance;
            if (carry == null || !carry.EquipmentReady(OwnerClientId, ItemUses.SpringShoes)) return false;
            float scale = ItemCatalog.Get(ItemUses.SpringShoes)?.effect ?? 1f;
            float speed = GameSettings.Trampoline.UpwardSpeed * (scale > 0f ? scale : 1f);
            if (!carry.UseEquipment(OwnerClientId, ItemUses.SpringShoes)) return false;
            SpringFromGroundRpc(speed, RestartVersion, reviveCount.Value);
            HumanCannonSystem.NotifyCommonSpring(this);
            return true;
        }

        [Rpc(SendTo.Owner)]
        void SpringFromGroundRpc(float speed, int restart, int revive)
        {
            if (!CurrentFallEpoch(restart, revive) || State != PlayerState.Normal) return;
            ResetFallTracking();
            if (balance != null) { balance.ResetBalance(); balance.SetBalanceActive(false); }
            if (ragdoll != null) ragdoll.Restore();
            mover.FreeMovement = true; mover.Simulated = true;
            mover.SetControlEnabled(true);
            mover.LaunchBounce(speed);
        }

        public void ServerReleaseIntoFall()
        {
            if (!IsServer || State != PlayerState.Normal) return;
            PrepareNaturalFall();
            droppingFromSupport.Value = true;
            ReleaseIntoFallRpc(RestartVersion, reviveCount.Value);
        }

        [Rpc(SendTo.Owner)]
        void ReleaseIntoFallRpc(int restart, int revive)
        {
            if (CurrentFallEpoch(restart, revive) && State == PlayerState.Normal) BeginNaturalFall();
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        void RequestNaturalFallRpc(int restart, int revive)
        {
            if (CurrentFallEpoch(restart, revive) && State == PlayerState.Normal) droppingFromSupport.Value = true;
        }

        public void RequestNaturalFall() { if (IsOwner && State == PlayerState.Normal && !IsDroppingFromSupport) naturalFallQueued = true; }

        void BeginNaturalFall()
        {
            if (!IsOwner || State != PlayerState.Normal || localSupportDrop) return;
            TightropeHangSystem.Current?.ReleaseLocalIntoFall(this);
            PrepareNaturalFall();
            localSupportDrop = true;
            PiggybackSystem.Current?.GetComponent<PiggybackFollow>()?.ReleaseForFall(this);
            if (balance != null) { balance.ResetBalance(); balance.SetBalanceActive(false); }
            if (ragdoll != null) ragdoll.Restore();
            mover.Simulated = true; mover.SetControlEnabled(true); mover.FreeMovement = true;
            if (mover.Body != null) mover.Body.enabled = true;
            var course = TightropeCourse.Current;
            if (course != null && course.TryGetRopePoint(transform.position, out int lane, out float distance)
                && Mathf.Abs(transform.position.y - course.GetLanePosition(lane, distance).y) <= course.RopeHeightTolerance)
            {
                Vector3 side = Vector3.Cross(Vector3.up, course.ForwardAt(transform.position)).normalized;
                Vector3 origin = transform.position;
                Vector3 step = side * (mover.BodyRadius + course.RopeWidthAt(lane) * .5f + .1f);
                mover.Body.Move(step);
                if (course.TryGetSupportingRope(mover, out int stillSupported) && stillSupported == lane)
                    mover.Body.Move(Vector3.ProjectOnPlane(origin - step - transform.position, Vector3.up));
            }
            mover.ResetExternalMotion(true);
            RequestNaturalFallRpc(RestartVersion, reviveCount.Value);
        }

        void PrepareNaturalFall()
        {
            // 줄을 벗어난 뒤 감지된 경우 이미 지나온 낙하 높이를 잃지 않는다.
            float peak = fallTracking && fallAirborne ? Mathf.Max(fallPeak, transform.position.y) : transform.position.y;
            ResetFallTracking();
            fallPeak = reportedPeak = peak;
            fallAirborne = true;
        }
    }
}

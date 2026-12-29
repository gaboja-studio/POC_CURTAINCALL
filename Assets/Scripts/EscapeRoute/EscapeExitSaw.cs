using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.Tightrope;
using UnityEngine;

namespace CurtainCall.EscapeRoute
{
    /// <summary>원본 운반 조작을 쓰는 출구 절단기. 호스트의 접지·날/케이블 접촉만 문 잠금을 해제한다.</summary>
    [DefaultExecutionOrder(-30)]
    public sealed partial class EscapeExitSaw : MonoBehaviour, IHumanCannonCarry
    {
        [SerializeField] Transform carryRoot, handle, blade, cableSocket, doorPanel, recoveryAnchor;
        [SerializeField, Min(0)] int deviceId;
        [Tooltip("현재 접속 인원당 한 대만 제공한다. 들고 있는 장치는 인원 감소로 숨기지 않는다.")]
        [SerializeField] bool scaleWithCrew;
        [SerializeField] EscapePursuerBoss finaleBoss;
        public EscapePursuerBoss FinaleBoss => finaleBoss;
        static readonly System.Collections.Generic.List<EscapeExitSaw> devices = new();
        public static System.Collections.Generic.IReadOnlyList<EscapeExitSaw> Devices => devices;
        [SerializeField] BoxCollider loadCollider;
        [SerializeField] GameObject intactCable, severedCable;
        [SerializeField] Renderer indicator;
        [SerializeField] ParticleSystem sparks;
        [SerializeField] AudioSource motor;
        [SerializeField, Min(0)] float carryHandleHeight = 1.05f;
        Vector3 authoredCarryScale;
        bool hasAuthoredCarryScale;
        [SerializeField, Min(.05f)] float bladeRadius = .5f;
        [SerializeField, Min(.01f)] float bladeHalfThickness = .12f;
        [SerializeField, Min(.01f)] float cableRadius = .08f;
        [SerializeField] Vector3 bladeAxis = Vector3.forward;
        [SerializeField, Min(.1f)] float cutSeconds = 3f;
        [SerializeField, Min(.1f)] float doorLift = 8.5f;
        [SerializeField, Min(.1f)] float doorSpeed = 5f;
        [SerializeField] Transform leftDoorHinge, rightDoorHinge;
        Quaternion closedLeftDoorRotation, closedRightDoorRotation;
        float doorAngle;
        bool audioDoorWasOpen;
        CurtainCall.Sound.SoundHandle doorSound;
        CannonSeatState ownership = new();
        readonly RaycastHit[] floorHits = new RaycastHit[24];
        readonly RouteResetBarrier resetBarrier = new();
        NetworkSessionManager session;
        EscapeInspectionSession inspection;
        Vector3 initialPosition, closedDoorPosition, lastSafeFeet;
        ulong followedCarrier = CannonSeatState.Nobody;
        Quaternion initialRotation, initialBladeRotation;
        MaterialPropertyBlock tint;
        const float BladeSpinDegreesPerSecond = 2200f;
        float cutProgress, bladeAngle;
        bool cutting, synchronized, initialized, carryBlocked;
        uint stateRevision;
        double nextPublish, nextSync;
        int resetFrame = -1;
        public static EscapeExitSaw Current { get; private set; }
        public ulong Carrier => ownership.Occupant;
        public Transform CarryRoot => carryRoot != null ? carryRoot : transform;
        public Transform Handle => handle != null ? handle : CarryRoot;
        public Vector3 GrabPoint => Handle.position;
        public Transform CableSocket => cableSocket;
        public Vector3 CarryFocus => blade != null ? blade.position : CarryRoot.position + Vector3.up;
        public Vector2 CarryHalfSize => loadCollider != null
            ? new Vector2(loadCollider.bounds.extents.x, loadCollider.bounds.extents.z) : new Vector2(.7f, .7f);
        public float CarryMoveSpeed => CurtainCall.Settings.GameSettings.Base.CarryDevices.SawCarrySpeed;
        [Tooltip("비우면 \"휴대 절단기\". 1회용 녹슨 휴대 절단기처럼 이름이 다른 장치에 적는다.")]
        [SerializeField] string carryNameOverride = "";
        public string CarryName => string.IsNullOrEmpty(carryNameOverride) ? "휴대 절단기" : carryNameOverride;
        /// <summary>켜면 장치가 보이지 않고 잡을 수 없다(아직 등장하지 않았거나, 한 번 쓰고 부서진 1회용 절단기). 들고 있던 사람은 놓게 된다.</summary>
        public bool Suppressed { get; set; }
        public float CutProgress01 => ProjectileMode ? RequiredCableCount > 0 ? CutCableCount / (float)RequiredCableCount : 0
            : Mathf.Clamp01(cutProgress / Mathf.Max(.1f, cutSeconds));
        public bool DoorOpen
        {
            get
            {
                if (!ProjectileMode) return cutProgress >= cutSeconds;
                return AllExitCablesCut && (!finaleBoss || finaleBoss.EncounterDefeated);
            }
        }
        public bool IsCutting => cutting && !DoorOpen;
        internal bool DevOpenExit(bool resolveFinale = false)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !SessionReady || !session.IsHost) return false;
            if (DoorOpen) return true;
            if (ProjectileMode)
            {
                uint required = RequiredMask;
                if (required == 0) return false;
                if (finaleBoss && !finaleBoss.EncounterDefeated && resolveFinale && !finaleBoss.TryDevResolveEncounter()) return false;
                for (int i = 0; i < cables.Length && i < 32; i++)
                {
                    uint bit = 1u << i;
                    if ((required & bit) == 0 || SharedCableCut(i, out _, out uint latest) || latest != courseEpoch) continue;
                    cables[i].SetCut(true);
                    cutMask |= bit;
                    cutPoints[i] = cables[i].CutPoint;
                    if (!string.IsNullOrEmpty(cables[i].OpenTarget))
                        CurtainCall.WaitingRoom.ExplorationState.Instance?.MarkVisited(cables[i].OpenTarget);
                    ShareCut(cables[i], cutPoints[i]);
                }
            }
            else cutProgress = cutSeconds;
            cutting = false;
            if (!finaleBoss && DoorOpen && !string.IsNullOrEmpty(openTarget))
                CurtainCall.WaitingRoom.ExplorationState.Instance?.MarkVisited(openTarget);
            Changed(); // Use the normal revision/snapshot path; presentation animates the door.
            return DoorOpen;
        }
        [Tooltip("배선 안내 위치 기준 팀 임무 구역. 마지막 통로의 절단기부터 출구까지 포함합니다.")]
        [SerializeField] Bounds objectiveZone = new(new Vector3(-3,2,0), new Vector3(34,10,14));
        public bool TeamReachedExitZone { get; private set; }
        void WatchObjectiveZone()
        {
            if (deviceId != 0 || TeamReachedExitZone || !SessionReady || !session.IsHost || !cableSocket
                || !EscapeCampaignContent.IsTraversalActive) return;
            foreach (var member in NetworkPlayer.All)
            {
                if (!Alive(member) || member.Slot == NetworkPlayer.NoSlot || member.IsApplyingInitialCondition
                    || !CanUseCampaignLauncher(member.OwnerClientId)
                    || (inspection && inspection.IsInspecting(member.OwnerClientId))
                    || !objectiveZone.Contains(cableSocket.InverseTransformPoint(RouteFeet(member)))) continue;
                TeamReachedExitZone = true;
                Changed();
                break;
            }
        }
        bool AllExitCablesCut => RequiredCableCount > 0 && CutCableCount == RequiredCableCount;
        internal string FinaleObjective
        {
            get
            {
                if (!finaleBoss) return null;
                if (finaleBoss.EncounterDefeated) return "절단기로 남은 배선을 끊으세요.";
                if (!AllExitCablesCut) return "추격자를 모두 제압하고 배선을 끊으면 문이 열립니다.";
                if (!finaleBoss.CombatStarted) return "추격자 등장 대기";
                return finaleBoss.HasSawTargets ? "남은 추격자를 모두 제압하세요." : ReinforcementWaitGuidance;
            }
        }

        public string Guidance => DoorOpen ? (finaleBoss ? "추격자 제압 및 배선 절단 완료 · 출구로 이동하세요" : "배선 절단 완료 · 출구로 이동하세요")
            : carryBlocked ? "장치가 설비에 걸렸습니다 · 한 걸음 물러나 방향을 바꾸세요"
            : finaleBoss && finaleBoss.CombatStarted && !finaleBoss.EncounterDefeated
                ? FinaleCombatGuidance()
            : ProjectileMode && RequiredCableCount == 0 ? $"{UseKey} · 톱날 한 발 발사 · 배선 절단용"
            : ProjectileMode ? WaitingRoom.WaitingRoomText.Fill("색 전선을 조준하고 {key}로 발사", new (string, object)[] { ("key", UseKey) })
            : IsCutting ? $"배선 절단 중 {Mathf.CeilToInt(CutProgress01 * 100)}% · 날을 계속 맞대세요"
            : $"출구 옆 노란 배선에 회전 날을 {cutSeconds:0.#}초 동안 맞대세요";
        string ReinforcementWaitGuidance => finaleBoss.HasIncomingLeap ? "추격자 착지 대기" : "추가 추격자 등장 대기";

        string FinaleCombatGuidance()
        {
            bool cablesCut = AllExitCablesCut;
            if (!finaleBoss.HasSawTargets)
                return cablesCut ? ReinforcementWaitGuidance : $"{ReinforcementWaitGuidance} · {UseKey}로 배선 절단";
            return cablesCut ? $"추격자를 조준하고 {UseKey}로 발사" : $"추격자 또는 배선을 조준하고 {UseKey}로 발사";
        }

        bool SessionReady => isActiveAndEnabled && synchronized && !resetBarrier.Waiting && session != null
            && session.GameState == GameSessionState.Playing;
        bool Ready => SessionReady && CarryRoot.gameObject.activeInHierarchy;
        bool ProjectileSessionReady => SessionReady && (CarryRoot.gameObject.activeInHierarchy || scaleWithCrew || shots.Count > 0);
        string UseKey => NetworkPlayer.Local != null && NetworkPlayer.Local.TryGetComponent(out PlayerInputReader input)
            ? input.BindingLabel(InputBindingPreferences.DeviceUseAction, InputBindingPreferences.LeftClickLabel)
            : InputBindingPreferences.LeftClickLabel;

        void ApplyCommonSize()
        {
            if (!hasAuthoredCarryScale) { authoredCarryScale = CarryRoot.localScale; hasAuthoredCarryScale = true; }
            CarryRoot.localScale = authoredCarryScale * CurtainCall.Settings.GameSettings.Base.CarryDevices.SawScale;
        }

        void OnEnable()
        {
            ApplyCommonSize();
            if (!devices.Contains(this)) devices.Add(this);
            if (Current == null) Current = this;
            InitializePose();
            inspection = FindFirstObjectByType<EscapeInspectionSession>();
            HumanCannonCarry.Register(this);
            NetworkPlayer.Restarted += Restart;
            Present(0, true);
        }
        void InitializePose()
        {
            if (initialized) return;
            initialPosition = CarryRoot.position; initialRotation = CarryRoot.rotation;
            if (doorPanel != null) closedDoorPosition = doorPanel.position;
            if (leftDoorHinge != null) closedLeftDoorRotation = leftDoorHinge.localRotation;
            if (rightDoorHinge != null) closedRightDoorRotation = rightDoorHinge.localRotation;
            if (blade != null) initialBladeRotation = blade.localRotation;
            InitializeProjectilePresentation();
            initialized = true;
        }
        // AddComponent 직후 필드를 연결하는 편집 도구도 첫 런타임 프레임에는 완성된 배치를 기준으로 한다.
        void Start() { initialized = false; InitializePose(); }
        // 2026-11-26 M3 피드백: 휴대 절단기를 발사가 아니라 "갖다 대는" 장치로 알았다.
        // 발사형 절단기를 내가 처음 잡으면 화면 위 시스템 알림으로 사용법을 한 번 알린다(게임 실행 중 1회). 문구: 대기실 문구 파일 `guide.saw-fire.*`.
        static bool fireGuideShown;
        bool localCarrying;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetFireGuide() => fireGuideShown = false;
        public static (string title, string body) FireGuideText(string name, string useKey) =>
            (CurtainCall.WaitingRoom.WaitingRoomText.Get("guide.saw-fire.title", "{item} 사용법").Replace("{item}", name),
             CurtainCall.WaitingRoom.WaitingRoomText.Get("guide.saw-fire.body", "갖다 대는 게 아니라 쏘는 장치입니다. 목표를 조준하고 {use}로 톱날을 발사하세요.").Replace("{use}", useKey));
        void ShowFireGuideOnGrab()
        {
            var local = NetworkPlayer.Local;
            bool carrying = Ready && local != null && Carrier == local.OwnerClientId;
            if (carrying && !localCarrying && ProjectileMode && !fireGuideShown)
            {
                fireGuideShown = true;
                var (title, body) = FireGuideText(CarryName, UseKey);
                CurtainCall.WaitingRoom.WaitingRoomGuidePanel.ShowAs(title, body, 8f, CurtainCall.WaitingRoom.RoomNotice.Notice);
            }
            localCarrying = carrying;
        }
        void Update()
        {
            ApplyCommonSize();
            Attach();
            ShowFireGuideOnGrab();
            WatchObjectiveZone();
            if (scaleWithCrew && session != null) RefreshCrewAvailability(session.PlayerCount);
            else if (!scaleWithCrew && carryRoot != null && carryRoot != transform && carryRoot.gameObject.activeSelf == Suppressed) carryRoot.gameObject.SetActive(!Suppressed);
            RefreshCarrierCollision(Ready ? FindPlayer(Carrier) : null);
            if (session != null && session.IsHost && pendingGrabs.Count > 0) TickPendingGrabs(Time.unscaledTimeAsDouble);
            if (!Ready && CrewAvailable && messaging != null && session != null && !session.IsHost && Time.unscaledTimeAsDouble >= nextSync)
            { nextSync = Time.unscaledTimeAsDouble + .5; SendRequest(0, resetBarrier.Waiting ? resetBarrier.Token : 0); }
        }
        void LateUpdate()
        {
            // A suppressed/hidden body is not Ready, but its old bearer must still be released.
            if (SessionReady && session.IsHost && resetFrame != Time.frameCount) ReleaseUnavailableCarrier();
            if (Ready)
            {
                var carrier = FindPlayer(Carrier);
                if (Alive(carrier)) FollowCarrier(carrier, false);
                if (session.IsHost && resetFrame != Time.frameCount) HostStep(Time.deltaTime);
                else if (!session.IsHost && ProjectileMode) StepProjectiles(Time.deltaTime, false);
            }
            else if (ProjectileSessionReady && ProjectileMode)
            {
                // Hiding an unoccupied spare must not freeze saws it has already fired.
                if (session.IsHost && resetFrame != Time.frameCount) HostProjectileStep(Time.deltaTime, null);
                else if (!session.IsHost) StepProjectiles(Time.deltaTime, false);
            }
            Present(Time.deltaTime);
            PresentProjectiles(Time.deltaTime);
        }

        public bool CanGrab(NetworkPlayer player) => TryGetGrabPose(player, out _, out _);

        bool TryGetGrabPose(NetworkPlayer player, out Vector3 position, out Quaternion rotation)
            => CheckGrab(player, out position, out rotation) == null;

        string CheckGrab(NetworkPlayer player, out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;
            if (Suppressed || !Ready) return "device unavailable";
            if (!Alive(player) || !CanUseCampaignLauncher(player.OwnerClientId)) return "actor unavailable";
            if (ownership.IsOccupied || HumanCannonCarry.Held(player.OwnerClientId) != null) return "already carrying";
            bool remoteOnHost = session.IsHost && !player.IsLocal;
            Vector3 feet = RouteFeet(player);
            if (!Grounded(player, requireReportedGrounded: !remoteOnHost)) return "no ground contact";
            var course = TightropeCourse.Current;
            if (CurtainCall.Settings.GameSettings.Base.CarryDevices.BlockRopeWithSaw
                && course != null && course.IsTraversalActive && player.TryGetComponent(out PlayerMover mover)
                && course.TryGetSupportingRopeAt(mover, feet, out _)) return "on rope";
            var cannon = HumanCannonSystem.Current;
            if (cannon == null || cannon.IsSeated(player.OwnerClientId) || cannon.IsFlying(player.OwnerClientId)) return "cannon unavailable or in use";
            if (HumanCannonPoleSystem.Current != null && HumanCannonPoleSystem.Current.HeldBy(player.OwnerClientId) >= 0
                || PiggybackSystem.Current != null && PiggybackSystem.Current.IsInStack(player)) return "mounted";
            float reach = player.TryGetComponent(out PlayerInteraction interaction) ? interaction.ReachMultiplier : 1f;
            float distance = CurtainCall.Settings.GameSettings.Base.Interaction.Distance * reach;
            Vector3 center = PlayerInteraction.Center(player) + (feet - player.transform.position);
            if (!(distance > 0f && (center - GrabPoint).sqrMagnitude <= distance * distance)
                || !PlayerInteraction.ClearPathFrom(center, GrabPoint, CarryRoot, player)) return "out of reach or obstructed";

            // Both sides grip the handle in its current direction. Camera-facing steering starts after pickup.
            Vector3 offset = Vector3.Scale(CarryRoot.InverseTransformPoint(GrabPoint), CarryRoot.lossyScale);
            return TrampolineCarryPose.TryCalculate(feet + Vector3.up * Mathf.Max(0f, carryHandleHeight),
                CarryRoot.position - GrabPoint, offset, out position, out rotation)
                // A projectile launcher may overlap scenery once held. Requiring an empty
                // body-sized volume here makes its valid handle ungrabbable beside a rail.
                // Reach, line of sight, support and exclusive ownership are still required.
                && (ProjectileMode || PoseFits(position, rotation, player)) ? null : "no carry pose";
        }
        public void RequestGrab() { if (CanGrab(NetworkPlayer.Local)) RequestAction(1); }
        public void RequestDrop() { if (NetworkPlayer.Local != null && Carrier == NetworkPlayer.Local.OwnerClientId) RequestAction(2); }
        public void RequestUse() { if (NetworkPlayer.Local != null && Carrier == NetworkPlayer.Local.OwnerClientId) RequestAction(3); }
        public void ServerReleaseForInspection(ulong actor)
        {
            if (session == null || !session.IsHost || Carrier != actor) return;
            ownership.TryApply(CannonAction.Release, actor, ownership.Revision);
            Recover(); Changed();
        }
        bool Grounded(NetworkPlayer player, bool requireReportedGrounded = true)
        {
            if (!Alive(player) || inspection != null && inspection.IsInspecting(player.OwnerClientId)
                || !player.TryGetComponent(out PlayerMover mover) || !mover.Body || !mover.Body.enabled
                || player.IsLocal && !mover.Simulated) return false;
            bool reportedAirborne = player.IsAirborne || mover.IsAirborne;
            if (reportedAirborne && (requireReportedGrounded || player.IsLocal)) return false;
            var cannon = HumanCannonSystem.Current;
            if (cannon != null && (cannon.IsFlying(player.OwnerClientId) || cannon.IsSeated(player.OwnerClientId))) return false;
            float maxFootGap = reportedAirborne
                ? mover.Body.skinWidth * Mathf.Abs(mover.transform.lossyScale.y) + Physics.defaultContactOffset : .25f;
            return HasFootprintSupport(mover, RouteFeet(player), maxFootGap);
        }
        bool OfficialEscapeScene => gameObject.scene.name == CurtainCall.Settings.GameSettings.Base.SpaceTransition.EscapeRouteScene;

        bool UseLatestOwnerPose => OfficialEscapeScene && session != null && session.IsHost;

        Vector3 RouteFeet(NetworkPlayer player) => UseLatestOwnerPose ? player.LatestOwnerPosition : player.transform.position;

        bool FollowCarrier(NetworkPlayer carrier, bool align)
        {
            if (followedCarrier != carrier.OwnerClientId)
            {
                followedCarrier = carrier.OwnerClientId;
                lastSafeFeet = carrier.transform.position;
            }
            RefreshCarrierCollision(carrier);
            if (!HumanCannonCarry.TryFollowPose(carrier, CarryRoot, Handle, carryHandleHeight, align,
                out var position, out var rotation, out var carrierRotation))
            {
                if (!ProjectileMode) return false;
                // The bearing of a level tool is still defined when a replicated
                // carrier pose looks straight down and its projected forward is zero.
                var bearing = Vector3.Cross(carrier.transform.right, Vector3.up);
                var hand = carrier.transform.position + Vector3.up * Mathf.Max(0, carryHandleHeight);
                var offset = Vector3.Scale(CarryRoot.InverseTransformPoint(Handle.position), CarryRoot.lossyScale);
                if (!TrampolineCarryPose.TryCalculate(hand, bearing, offset, out position, out rotation)) return false;
                carrierRotation = Quaternion.LookRotation(bearing);
            }
            if (ProjectileMode && UseLatestOwnerPose && !carrier.IsLocal)
            {
                // A click can arrive before interpolation has turned the displayed avatar.
                var latestFacing = Vector3.Cross(carrier.LatestOwnerRotation * Vector3.right, Vector3.up);
                var hand = RouteFeet(carrier) + Vector3.up * Mathf.Max(0, carryHandleHeight);
                var offset = Vector3.Scale(CarryRoot.InverseTransformPoint(Handle.position), CarryRoot.lossyScale);
                if (TrampolineCarryPose.TryCalculate(hand, latestFacing, offset, out var newestPosition, out var newestRotation))
                {
                    position = newestPosition;
                    rotation = newestRotation;
                }
                else position += RouteFeet(carrier) - carrier.transform.position;
            }
            // A held launcher follows the hand; the player's controller owns world movement.
            carryBlocked = (align || !ProjectileMode)
                && !HumanCannonCarry.CanMove(CarryRoot, loadCollider, position, rotation, carrier, !align, 0f, null, allowExistingOverlap: !align);
            if (carryBlocked && !align)
                carryBlocked = !TryFollowAlongContact(carrier, out position, out rotation, out carrierRotation);
            if (carryBlocked)
            {
                // Undo horizontal penetration only. Restoring the old height suspends a falling carrier in midair.
                if (carrier.IsLocal && carrier.TryGetComponent(out PlayerMover mover) && mover.Simulated && mover.Body && mover.Body.enabled)
                    mover.Body.Move(Vector3.ProjectOnPlane(lastSafeFeet - carrier.transform.position, Vector3.up));
                return false;
            }
            CarryRoot.SetPositionAndRotation(position, rotation);
            if (carrier.IsLocal) carrier.transform.rotation = carrierRotation;
            lastSafeFeet = carrier.transform.position;
            return true;
        }
        bool PoseFits(Vector3 position, Quaternion rotation, NetworkPlayer carrier)
        {
            return HumanCannonCarry.CanMove(CarryRoot, loadCollider, position, rotation, carrier, false);
        }
        void HostStep(float deltaTime)
        {
            ReleaseUnavailableCarrier();
            var carrier = FindPlayer(Carrier);
            if (ProjectileMode) { HostProjectileStep(deltaTime, carrier); return; }
            bool contact = !carryBlocked && !DoorOpen && ownership.IsOccupied && Grounded(carrier)
                && blade != null && blade.gameObject.activeInHierarchy && cableSocket != null && cableSocket.gameObject.activeInHierarchy
                && Vector3.Distance(Handle.position, carrier.transform.position + Vector3.up * carryHandleHeight) < .3f
                && BladeTouches(blade.position, blade.TransformDirection(bladeAxis), bladeRadius, bladeHalfThickness, cableSocket.position, cableRadius);
            bool wasOpen = DoorOpen, wasCutting = cutting;
            float before = cutProgress;
            TickCut(deltaTime, contact);
            if (before != cutProgress || wasCutting != cutting) stateRevision++;
            if (wasOpen != DoorOpen || wasCutting != cutting || Time.unscaledTimeAsDouble >= nextPublish)
            { nextPublish = Time.unscaledTimeAsDouble + .1; Publish(); }
        }
        bool CanUseCampaignLauncher(ulong owner) => EscapeCampaignContent.CanUseRouteDevice(gameObject.scene, owner);

        void ReleaseUnavailableCarrier()
        {
            if (!ownership.IsOccupied || !Suppressed && Alive(FindPlayer(Carrier))
                && CanUseCampaignLauncher(Carrier)
                && !(inspection != null && inspection.IsInspecting(Carrier))) return;
            ownership.TryApply(CannonAction.Release, Carrier, ownership.Revision);
            Recover(); Changed();
        }
        void TickCut(float deltaTime, bool contact)
        {
            if (!float.IsFinite(deltaTime) || deltaTime < 0) return;
            if (DoorOpen) { cutting = false; return; }
            cutting = contact;
            cutProgress = contact ? Mathf.Min(cutSeconds, cutProgress + Mathf.Min(deltaTime, .1f)) : 0;
            if (DoorOpen) cutting = false;
        }
        internal static bool BladeTouches(Vector3 center, Vector3 normal, float radius, float halfThickness, Vector3 cable, float cableThickness)
        {
            if (!Finite(center) || !Finite(normal) || !Finite(cable) || normal.sqrMagnitude < .001f
                || !float.IsFinite(radius) || !float.IsFinite(halfThickness) || !float.IsFinite(cableThickness)
                || radius <= 0 || halfThickness <= 0 || cableThickness < 0) return false;
            normal.Normalize(); Vector3 offset = cable - center;
            float depth = Vector3.Dot(offset, normal);
            return Mathf.Abs(depth) <= halfThickness + cableThickness
                && (offset - normal * depth).sqrMagnitude <= (radius + cableThickness) * (radius + cableThickness);
        }
        void Recover()
        {
            followedCarrier = CannonSeatState.Nobody;
            CarrierChanged();
            RecoverCarryPose();
            if (!DoorOpen) cutProgress = 0;
            cutting = carryBlocked = false;
        }
        void Present(float deltaTime, bool snapDoor = false)
        {
            if (Application.isPlaying && Ready && !snapDoor && this == Current && DoorOpen && !audioDoorWasOpen)
                doorSound = CurtainCall.Sound.SoundManager.PlayAt(CurtainCall.Sound.SoundCueIds.EscapeDoorOpen,
                    doorPanel ? doorPanel.position : CableSocket ? CableSocket.position : transform.position);
            if (snapDoor || !DoorOpen) doorSound.Stop();
            audioDoorWasOpen = DoorOpen;
            RefreshCarrierCollision(Ready ? FindPlayer(Carrier) : null);
            if (leftDoorHinge != null && rightDoorHinge != null)
            {
                var settings = CurtainCall.Settings.GameSettings.EscapeRoute;
                float target = DoorOpen ? settings.ExitDoorOpenAngle : 0f;
                doorAngle = snapDoor ? target : Mathf.MoveTowards(doorAngle, target,
                    settings.ExitDoorOpenAngle / settings.ExitDoorOpenSeconds * Mathf.Max(0, deltaTime));
                leftDoorHinge.localRotation = closedLeftDoorRotation * Quaternion.Euler(0, -doorAngle, 0);
                rightDoorHinge.localRotation = closedRightDoorRotation * Quaternion.Euler(0, doorAngle, 0);
            }
            else if (doorPanel != null)
            {
                Vector3 target = closedDoorPosition + (DoorOpen ? Vector3.up * doorLift : Vector3.zero);
                if (snapDoor) doorPanel.position = target;
                else if (deltaTime > 0) doorPanel.position = Vector3.MoveTowards(doorPanel.position, target, doorSpeed * deltaTime);
            }
            bool running = Ready && Carrier != CannonSeatState.Nobody && (ProjectileMode || !DoorOpen);
            if (blade != null && running)
            { bladeAngle = Mathf.Repeat(bladeAngle + BladeSpinDegreesPerSecond * deltaTime, 360); blade.localRotation = initialBladeRotation * Quaternion.AngleAxis(bladeAngle, bladeAxis); }
            if (!ProjectileMode && intactCable != null) intactCable.SetActive(!DoorOpen);
            if (!ProjectileMode && severedCable != null) severedCable.SetActive(DoorOpen);
            bool contactSparks = !ProjectileMode && IsCutting;
            if (sparks != null && sparks.isPlaying != contactSparks)
            { if (contactSparks) sparks.Play(); else sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
            if (motor != null && motor.isPlaying != running) { if (running) motor.Play(); else motor.Stop(); }
            if (indicator != null)
            {
                tint ??= new MaterialPropertyBlock(); Color color = DoorOpen ? Color.green : IsCutting ? Color.yellow : Color.red;
                tint.SetColor("_BaseColor", color); tint.SetColor("_Color", color); indicator.SetPropertyBlock(tint);
            }
        }
        static bool Alive(NetworkPlayer player) => player != null && player.IsSpawned && player.State == PlayerState.Normal;
        static NetworkPlayer FindPlayer(ulong actor)
        {
            if (actor != CannonSeatState.Nobody) foreach (var player in NetworkPlayer.All)
                if (Alive(player) && player.OwnerClientId == actor) return player;
            return null;
        }
        static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
        static bool Finite(Quaternion value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z)
            && float.IsFinite(value.w) && Quaternion.Dot(value, value) > .001f;
        void OnDisable()
        {
            doorSound.Stop();
            RestoreCarrierCollision();
            DisposeProjectiles();
            NetworkPlayer.Restarted -= Restart; HumanCannonCarry.Unregister(this); Detach(suspendHost: true);
            devices.Remove(this);
            if (Current == this) Current = devices.Count > 0 ? devices[0] : null;
            if (sparks != null) sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (motor != null) motor.Stop();
        }
    }
}

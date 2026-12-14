using System;
using System.Collections.Generic;
using CurtainCall.Campaign;
using CurtainCall.Damage;
using CurtainCall.EscapeRoute;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Tightrope
{
    /// <summary>
    /// 외줄 코스 스테이지(프리팹 루트)이자 코스 조회의 공개 진입점. 다른 기능은 <see cref="Current"/>로 이 코스를 찾는다.
    /// 직선 코스를 외줄 세팅(<see cref="TightropeSettings.Course"/>)의 값대로 만든다: 시작 플랫폼 → 나란한 줄(줄마다 끝 거리) → 도착 거리.
    /// 만들 때 세팅 값을 복사해 두고 그 값을 쓴다. 게임 시작 전에는 호스트의 코스 값을 모든 화면에 맞추고(<see cref="CourseShapeSync"/>), 게임이 시작되면 값을 잠근다.
    /// 코스 전진 방향은 이 오브젝트의 앞(+Z)이다. 플레이어 이동(<see cref="PlayerMover"/>)의 전진이 월드 +Z이므로 회전하지 않고 배치한다.
    /// 출발 위치는 <see cref="spawnPoints"/>를 자리 번호 순으로 옮겨 두며, 같은 오브젝트의 <see cref="PlayerSpawnPoints"/>(007)가 이 Transform들을 쓴다.
    /// 에디터에서는 기즈모로, 플레이 중에는 실제 메시·충돌체로 보인다. 플레이 중 세팅을 바꾸면 다시 만든다(잠겨 있으면 풀릴 때).
    /// 플레이 중에는 모든 플레이어의 옆줄 점프 거리를 줄 간격에 맞추고, 내 캐릭터가 줄 아래로 떨어지면 추락 처리한다.
    /// </summary>
    public sealed partial class TightropeCourse : MonoBehaviour
    {
        /// <summary>줄 없음.</summary>
        public const int NoLane = CourseLayout.NoLane;

        /// <summary>외줄 전용 이동·추락·카메라 판정을 적용할 때만 참. 독립 연습 코스는 활성 동안 적용한다.</summary>
        public bool IsGameplayActive
        {
            get
            {
                if (!isActiveAndEnabled) return false;
                var bridge = GetComponent<TightropeCampaignBridge>();
                return bridge == null || (bridge.isActiveAndEnabled && bridge.IsTightropePerformance && bridge.PerformanceOpen);
            }
        }

        /// <summary>로비·도입에서는 이동 연습만 허용한다. 공연 판정·장애물·보상은 IsGameplayActive를 따른다.</summary>
        public bool IsTraversalActive
        {
            get
            {
                if (!isActiveAndEnabled) return false;
                var bridge = GetComponent<TightropeCampaignBridge>();
                if (bridge == null) return true;
                if (!bridge.isActiveAndEnabled) return false;
                var phase = bridge.Campaign != null ? bridge.Campaign.State.Phase : CampaignPhase.None;
                return AllowsTraversal(phase, bridge.IsTightropePerformance, bridge.PerformanceOpen);
            }
        }

        public static bool AllowsTraversal(CampaignPhase phase, bool tightropePerformance, bool performanceOpen) =>
            phase == CampaignPhase.None || phase == CampaignPhase.Intro
            || (phase == CampaignPhase.Performance && tightropePerformance && performanceOpen);

        [Header("연결")]
        [Tooltip("자리 번호 0, 1, 2… 순서의 출발 위치. 코스가 줄 위치에 맞춰 옮긴다. 같은 오브젝트의 PlayerSpawnPoints에도 같은 순서로 넣는다.")]
        [SerializeField] Transform[] spawnPoints;

        [Header("공연 단계")]
        [Tooltip("테스트용 단계 고정(1~3). 1이면 캠페인 공연에서 대기실에서 고른 단계를 쓴다. 2 이상이면 캠페인 단계와 상관없이 이 단계로 고정한다 — 테스트가 끝나면 1로 되돌린다.")]
        [SerializeField, Range(1, TightropeSettings.StageCount)] int startStage = 1;
        /// <summary>테스트로 고정한 단계(2 이상). 고정이 없으면 0.</summary>
        public int TestStage => startStage > 1 ? TightropeSettings.ClampStage(startStage) : 0;

        [Header("기존 레벨의 외줄 구간")]
        [Tooltip("이미 제작된 줄 충돌체를 사용한다. 공연장 생성·스폰 이동·외줄 전용 그네 자동 추가를 하지 않는다.")]
        [SerializeField] bool useSceneGeometry;
        [SerializeField] TightropeSettings.CourseSettings sceneShape = new();
        [Tooltip("줄 번호 순서의 지지 충돌체. 각 줄은 연속된 충돌체 하나를 사용한다.")]
        [SerializeField] Collider[] sceneRopes = Array.Empty<Collider>();
        [Tooltip("실제 착지 시 목마를 안전하게 해제할 발판. 지정하지 않으면 기존 목마 규칙을 사용한다.")]
        [SerializeField] BoxCollider[] piggybackDismountPlatforms = Array.Empty<BoxCollider>();
        public bool UsesSceneGeometry => useSceneGeometry;
        internal bool UsesPlatformPiggyback => useSceneGeometry && piggybackDismountPlatforms.Length > 0;

        internal bool PiggybackUsesRopeBalance(NetworkPlayer carrier, bool wasOnRope)
        {
            if (carrier == null || carrier.State != PlayerState.Normal || HumanCannon.HumanCannonTrampoline.IsCarriedBy(carrier)
                || !carrier.TryGetComponent(out PlayerMover mover)) return false;
            if (!carrier.IsAirborne) return TryGetSupportingRope(mover, out _);
            // 의도한 외줄 점프는 유지하고, 지지가 끊긴 낙하나 줄 끝 이탈은 착지 전에 끈다.
            return wasOnRope && carrier.CurrentJump != JumpKind.Fall
                && !PastSceneRopeEnd(carrier.transform.position, mover.BodyRadius);
        }

        internal BoxCollider PiggybackDismountSupport(NetworkPlayer carrier)
            => FindPiggybackDismountSupport(carrier, false);

        internal BoxCollider ManualPiggybackDismountSupport(NetworkPlayer carrier)
            => FindPiggybackDismountSupport(carrier, UsesPlatformPiggyback);

        internal Collider PiggybackLandingGround(NetworkPlayer carrier)
        {
            if (!CanCheckPiggybackLanding(carrier, out var mover) || TryGetSupportingRope(mover, out _)) return null;
            var origin = carrier.transform.position + Vector3.up * .12f;
            if (!Physics.Raycast(origin, Vector3.down, out var hit, .24f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) || hit.normal.y < .9f) return null;
            var ground = hit.collider;
            return ground.gameObject.scene == gameObject.scene && ground.attachedRigidbody == null
                && !ropeSurfaces.ContainsKey(ground) && ground.GetComponentInParent<NetworkPlayer>() == null
                && !DismemberedLimb.Contains(ground) ? ground : null;
        }

        bool CanCheckPiggybackLanding(NetworkPlayer carrier, out PlayerMover mover)
        {
            mover = null;
            return UsesPlatformPiggyback && carrier != null && carrier.State == PlayerState.Normal && !carrier.IsAirborne
                && carrier.TryGetComponent(out mover) && mover.Body != null && mover.Body.enabled
                && (!carrier.IsLocal || mover.Simulated && !mover.IsAirborne);
        }

        BoxCollider FindPiggybackDismountSupport(NetworkPlayer carrier, bool allowOtherPlatform)
        {
            if (!CanCheckPiggybackLanding(carrier, out var mover)) return null;

            // 허공이나 발판 옆면은 통과하지 않는다. 줄과 발판이 맞닿는 곳에서는 실제 지지줄을 우선한다.
            var origin = carrier.transform.position + Vector3.up * .12f;
            foreach (var platform in piggybackDismountPlatforms)
                if (platform != null && platform.enabled && platform.gameObject.activeInHierarchy && !platform.isTrigger
                    && platform.Raycast(new Ray(origin, Vector3.down), out var hit, .24f) && hit.normal.y > .9f
                    && !TryGetSupportingRope(mover, out _))
                    return platform;
            if (allowOtherPlatform && Physics.Raycast(origin, Vector3.down, out var floor, .24f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && floor.normal.y > .99f
                && floor.collider is BoxCollider box && !TryGetSupportingRope(mover, out _)) return box;
            return null;
        }

        /// <summary>모든 맵에서 실제 외줄 조작 중인 사람에게만 균형·부상 규칙을 적용한다.</summary>
        public bool UsesRopeRules(NetworkPlayer player)
        {
            if (player == null) return false;
            if (player.IsLocal)
                return player.TryGetComponent(out PlayerController controller) && controller.Scheme is TightropeControlScheme;
            return player.TryGetComponent(out PlayerBalance balance) && balance.IsActive
                && TryGetRopePoint(player.transform.position, out _, out _);
        }

        [Header("색")]
        [SerializeField] Color ropeColor = new(0.85f, 0.75f, 0.55f);
        [SerializeField] Color platformColor = new(0.45f, 0.45f, 0.5f);
        [SerializeField] Color finishColor = new(0.3f, 0.8f, 0.4f);
        [SerializeField] Color netColor = new(0.2f, 0.2f, 0.25f);

        const string GeneratedName = "Generated";

        static TightropeCourse current;

        TightropeSettings.CourseSettings shape; // 플레이 중 코스를 만든 값(세팅 복사본 또는 받은 호스트 값)
        CourseLayout layout;
        bool[] blocked = Array.Empty<bool>();
        readonly System.Collections.Generic.List<(int lane, float from, float to, bool includeEnd)> blockedSegments = new();
        Transform generated;
        bool rebuildRequested;
        readonly Dictionary<Collider, int> ropeSurfaces = new();
        readonly Dictionary<BoxCollider, Vector3> originalRopeSizes = new();
        readonly RaycastHit[] supportHits = new RaycastHit[32];

        /// <summary>씬에 놓인 코스. 없으면 null.</summary>
        public static TightropeCourse Current
        {
            get
            {
                if (current == null) current = FindAnyObjectByType<TightropeCourse>();
                return current;
            }
        }

        /// <summary>코스가 다시 만들어졌을 때(플레이 중 세팅 변경·호스트 값 받기 포함).</summary>
        public event Action Rebuilt;

        /// <summary>막힌 구간(<see cref="BlockSegment"/>)이 바뀌었을 때.</summary>
        public event Action SegmentsChanged;

        /// <summary>줄 사용 가능 여부가 바뀌었을 때. 인자는 (줄, 막혔는지).</summary>
        public event Action<int, bool> LaneBlockedChanged;

        /// <summary>지금 코스 모양 값. 플레이 중에는 만들 때 붙잡아 둔 값(온라인이면 호스트 값), 플레이 전에는 세팅 그대로.</summary>
        public TightropeSettings.CourseSettings Shape => Application.isPlaying ? (shape ??= Settings.Clone()) : Settings;

        TightropeSettings.CourseSettings Settings => useSceneGeometry ? sceneShape : GameSettings.Tightrope.CourseFor(stage);

        int stage = 1;
        /// <summary>지금 코스가 쓰는 공연 단계(1~3). 대기실 스케줄에서 고른 단계를 공연 시작 전에 맞춘다.</summary>
        public int Stage => stage;
        /// <summary>공연 단계가 바뀌었을 때. 톱날 등 단계 값을 쓰는 기물이 다시 만든다.</summary>
        public event Action StageChanged;

        /// <summary>
        /// 공연 단계를 바꾸고, 그 단계 코스 값이 지금과 다르면 다시 만든다. 모든 화면이 같은 캠페인 단계로 각자 부른다.
        /// 장면 지형 코스는 단계 값을 쓰지 않는다. 진행 중 판에 부르지 않는다.
        /// </summary>
        public bool ApplyStage(int value)
        {
            value = TightropeSettings.ClampStage(value);
            if (value == stage) return false;
            stage = value;
            if (Application.isPlaying && !useSceneGeometry)
            {
                string json = Settings.ToJson();
                if (shape == null || shape.ToJson() != json)
                {
                    shape = TightropeSettings.CourseSettings.FromJson(json);
                    Rebuild();
                }
            }
            StageChanged?.Invoke();
            return true;
        }

        /// <summary>코스 모양 계산(읽기 전용).</summary>
        public CourseLayout Layout => Application.isPlaying ? (layout ??= CreateLayout()) : CreateLayout();

        public int LaneCount => Layout.LaneCount;
        public float LaneSpacing => Layout.LaneSpacing;
        public float RopeWalkWidth => !useSceneGeometry && GameSettings.Tightrope.RopeMovement.MatchVisualSupportWidth
            ? Shape.RopeThickness : GameSettings.Tightrope.Course.RopeWalkWidth;
        public float RopeHeightTolerance => GameSettings.Tightrope.Course.RopeHeightTolerance;

        /// <summary>도착 거리(m, 출발선에서).</summary>
        public float FinishDistance => Layout.FinishDistance;

        /// <summary>코스 전진 방향(수평, 정규화).</summary>
        public Vector3 Forward
        {
            get
            {
                if (HasIndependentRopes && NetworkPlayer.Local != null) return ForwardAt(NetworkPlayer.Local.transform.position);
                Vector3 forward = transform.forward;
                forward.y = 0f;
                return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            }
        }

        /// <summary>코스 오른쪽(수평, 정규화).</summary>
        public Vector3 Right => Vector3.Cross(Vector3.up, Forward);

        /// <summary>등록된 코스의 줄 지지면만 식별한다. 발판·벽은 제외하며 코스 없는 씬을 탐색하지 않는다.</summary>
        public static bool IsRopeSurface(Collider surface) => surface != null && current != null &&
            (current.ropeSurfaces.ContainsKey(surface)
                || current.useSceneGeometry && Array.IndexOf(current.sceneRopes, surface) >= 0);

        /// <summary>사망한 몸이 줄의 보행용 지지면에 걸리지 않고 아래로 떨어지게 한다. 플랫폼 충돌은 유지한다.</summary>
        public void IgnoreRopeCollision(Collider body)
        {
            if (body == null) return;
            foreach (var surface in ropeSurfaces.Keys)
                if (surface != null) Physics.IgnoreCollision(body, surface);
        }

        internal void IgnoreRopeCollision(Collider body, HashSet<Collider> changed)
        {
            foreach (var surface in ropeSurfaces.Keys)
            {
                if (surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy) continue;
                if (!Physics.GetIgnoreCollision(body, surface)) changed.Add(surface);
                if (changed.Contains(surface)) Physics.IgnoreCollision(body, surface, true);
            }
        }

        // Lower seats in a pole chain can already be underneath a walkable rope.
        // Find its real top beneath the common bar before starting the owner's downward flight.
        internal Vector3 PoleDropFeet(Vector3 bar, Vector3 feet)
        {
            float clearance = Physics.defaultContactOffset * 2f;
            var ray = new Ray(bar + Vector3.up * clearance, Vector3.down);
            float nearest = Mathf.Max(0f, bar.y - feet.y) + clearance * 2f;
            foreach (var surface in ropeSurfaces.Keys)
            {
                if (surface == null || !surface.enabled || surface.isTrigger || !surface.gameObject.activeInHierarchy
                    || !surface.Raycast(ray, out var hit, nearest) || hit.normal.y <= 0f) continue;
                nearest = hit.distance;
                feet.y = Mathf.Max(feet.y, hit.point.y + clearance);
            }
            return feet;
        }

        // ── 조회 ────────────────────────────────────────────

        /// <summary>위치의 진행 거리(m). 출발선이 0, 전진 방향이 +.</summary>
        public float GetDistance(Vector3 position) => HasIndependentRopes ? SceneDistance(position) : Vector3.Dot(position - transform.position, Forward);

        /// <summary>위치의 옆 좌표(m). 코스 가운데가 0, 오른쪽이 +.</summary>
        public float GetSide(Vector3 position) => HasIndependentRopes ? SceneSide(position) : Vector3.Dot(position - transform.position, Right);

        /// <summary>
        /// 위치를 가장 가까운 줄과 진행 거리로 바꾼다. 그 거리에 줄이 하나도 없으면(플랫폼 위, 도착 뒤) false이고 <paramref name="lane"/>은 <see cref="NoLane"/>.
        /// 줄과 얼마나 떨어져 있는지는 보지 않는다(줄 위에 있는지는 <see cref="GetLanePosition"/>과 비교).
        /// </summary>
        public bool TryGetRopePoint(Vector3 position, out int lane, out float distance)
        {
            if (HasIndependentRopes) return SceneRopePoint(position, out lane, out distance);
            distance = GetDistance(position);
            lane = Layout.FindNearestLane(GetSide(position), distance);
            return lane != NoLane;
        }

        /// <summary>
        /// 위치가 줄 위인지(발이 줄 높이 근처이고, 그 거리에 놓인 줄의 걸을 수 있는 폭 + <paramref name="radius"/> 안). 맞으면 그 줄 번호.
        /// 땅에 서 있는지는 보지 않으므로 공중 판정은 부르는 쪽이 한다. 플랫폼 위는 false.
        /// </summary>
        public bool IsOnRope(Vector3 position, float radius, out int lane)
        {
            lane = NoLane;
            if (Mathf.Abs(position.y - RopeHeightAt(position)) > RopeHeightTolerance) return false;
            if (!TryGetRopePoint(position, out int nearest, out float distance) || !IsLaneUsable(nearest, distance)) return false;
            if (Mathf.Abs(GetSide(position) - Layout.GetLaneSide(nearest)) > RopeWidthAt(nearest) * 0.5f + radius) return false;
            lane = nearest;
            return true;
        }

        /// <summary>
        /// 발밑에서 실제로 지지하는 표면이 이 코스가 만든 줄인지 확인한다.
        /// 같은 평면 좌표의 플랫폼·별도 바닥·다른 플레이어를 줄로 취급하지 않는다.
        /// 공중 여부는 이동 부품이 판단하며, 목마 위층에는 사용하지 않는다.
        /// </summary>
        public bool TryGetSupportingRope(PlayerMover mover, out int lane)
            => TryGetSupportingRopeAt(mover, mover != null ? mover.transform.position : Vector3.zero, out lane);

        internal static bool BlocksRopeForSaw(NetworkPlayer player) => player != null
            && GameSettings.Base.CarryDevices.BlockRopeWithSaw
            && HumanCannon.HumanCannonCarry.Held(player.OwnerClientId) is CurtainCall.EscapeRoute.EscapeExitSaw;

        /// <summary>원격 착지 요청 좌표도 소유자의 표면 전환과 같은 몸통·지지면 기준으로 검사한다.</summary>
        public bool TryGetSupportingRopeAt(PlayerMover mover, Vector3 feet, out int lane)
            => TryGetSupportingRopeAt(mover, feet, out lane, out _);

        internal bool TryGetSupportingRopeAt(PlayerMover mover, Vector3 feet, out int lane, out Collider support)
        {
            lane = NoLane;
            support = null;
            if (mover == null || mover.Body == null || !mover.Body.enabled || ropeSurfaces.Count == 0) return false;
            if (!float.IsFinite(feet.x) || !float.IsFinite(feet.y) || !float.IsFinite(feet.z)) return false;
            var trampoline = HumanCannon.HumanCannonTrampoline.Current;
            Transform heldTrampoline = trampoline != null && trampoline.Carrier != HumanCannon.CannonSeatState.Nobody
                && mover.TryGetComponent(out NetworkPlayer actor) && actor.OwnerClientId == trampoline.Carrier
                ? trampoline.transform : null;
            // 줄 모서리 착지는 실제 캡슐 반지름 전체가 닿는다. 축소한 탐색구나
            // 최근접 중심선의 높이로 먼저 거르면 다른 높이의 인접 줄에서 오판한다.
            float radius = Mathf.Max(0.01f, mover.BodyRadius);
            Vector3 origin = feet + Vector3.up * (radius + 0.1f);
            float distance = RopeHeightTolerance + 0.1f;
            int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, supportHits,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            // 드문 밀집 배치에서도 버퍼에 먼저 들어온 줄을 실제 바닥으로 잘못 고르지 않는다.
            var hits = count == supportHits.Length
                ? Physics.SphereCastAll(origin, radius, Vector3.down, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) : supportHits;
            if (hits != supportHits) count = hits.Length;
            float closest = float.PositiveInfinity;
            float minimumNormal = Mathf.Cos(mover.Body.slopeLimit * Mathf.Deg2Rad);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (!WalkableSupport.IsSupportCollider(hit.collider, mover.Body)
                    || heldTrampoline != null && hit.collider.transform.IsChildOf(heldTrampoline)
                    || hit.distance <= .0001f) continue;
                // 검사는 발보다 0.1m 위에서 시작한다. 처음부터 겹친 몸/절단 조각은
                // 발 아래 지지면이 아니므로 거리 0의 가짜 바닥으로 선택하지 않는다.
                int candidate = ropeSurfaces.TryGetValue(hit.collider, out int ropeLane) ? ropeLane : NoLane;
                // 외줄은 얇은 지지면이라 캡슐이 모서리에 걸치면 법선이 가파르다.
                // 실제 위쪽 접촉만 받아 중앙에 인계하며, 옆면/아랫면은 허용하지 않는다.
                float requiredNormal = candidate != NoLane ? .05f : minimumNormal;
                if (hit.normal.y < requiredNormal) continue;
                if (candidate != NoLane && Mathf.Abs(feet.y - hit.point.y) > RopeHeightTolerance) continue;
                if (hit.distance > closest + 0.001f) continue;
                // 겹친 바닥과 줄의 높이가 같다면 안전한 일반 바닥을 우선한다.
                if (Mathf.Abs(hit.distance - closest) <= 0.001f && lane == NoLane) continue;
                closest = hit.distance;
                lane = candidate;
                support = hit.collider;
            }
            return lane != NoLane;
        }

        /// <summary>
        /// 그 위치에서 왼쪽(-1)/오른쪽(+1)으로 옆줄 이동하면 착지할 줄. 바로 옆 줄이 그 거리에 놓여 있고 사용 가능할 때만 그 번호, 아니면 <see cref="NoLane"/>.
        /// 거리는 넘긴 위치로 판단하므로, 착지 예상 지점에서 보려면 앞뒤로 옮긴 위치를 넘긴다. 옆줄 이동 가능 구간은 <see cref="IsLaneChangeAllowed"/>로 따로 본다.
        /// </summary>
        public int FindLandingLane(Vector3 position, int direction)
            => TryFindLaneLanding(position, ForwardAt(position), direction, out int lane, out _) ? lane : NoLane;

        /// <summary>그 거리가 옆줄 이동 가능 구간 안인지.</summary>
        public bool IsLaneChangeAllowed(float distance) => true; // 모든 실재 줄은 공통 최대 거리로 판단한다.

        /// <summary>그 거리에 줄이 놓여 있고 막히지 않았는지(줄 전체 막힘 + 불타는 구간 등 구간 막힘).</summary>
        public bool IsLaneUsable(int lane, float distance) =>
            (!HasIndependentRopes || IsSceneLineActive(lane))
            && Layout.LaneExists(lane, distance) && !IsSwingGapOnLane(lane, distance) && !IsRelayGapClosed(lane, distance)
            && !IsTrapezeGapOnLane(lane, distance)
            && !IsLaneBlocked(lane) && !IsSegmentBlocked(lane, distance);

        /// <summary>그 줄의 그 거리가 막힌 구간 안인지.</summary>
        public bool IsSegmentBlocked(int lane, float distance)
        {
            foreach (var segment in blockedSegments)
                if (segment.lane == lane && distance >= segment.from
                    && (segment.includeEnd ? distance <= segment.to : distance < segment.to)) return true;
            return false;
        }

        /// <summary>
        /// 줄의 일부 구간을 막고 해당 시각 표시와 발판을 제거한다(예: 소각).
        /// 이 화면에만 적용되므로 온라인에서는 모든 화면이 같은 신호로 부른다. 화재 기능이 생기면 쓴다.
        /// </summary>
        public void BlockSegment(int lane, float from, float to, bool includeEnd = true)
        {
            if (lane < 0 || lane >= LaneCount) return;
            blockedSegments.Add((lane, Mathf.Min(from, to), Mathf.Max(from, to), includeEnd));
            RefreshLaneGeometry(lane);
            SegmentsChanged?.Invoke();
        }

        /// <summary>막은 구간을 모두 푼다(재시작 때 묘기 진행이 부른다).</summary>
        public void ClearBlockedSegments()
        {
            if (blockedSegments.Count == 0) return;
            var affected = new HashSet<int>();
            foreach (var segment in blockedSegments) affected.Add(segment.lane);
            blockedSegments.Clear();
            foreach (int lane in affected) RefreshLaneGeometry(lane);
            SegmentsChanged?.Invoke();
        }

        /// <summary>줄이 막혔는지.</summary>
        public bool IsLaneBlocked(int lane) => lane >= 0 && lane < blocked.Length && blocked[lane];

        /// <summary>
        /// 줄을 막거나 다시 연다(자리만 마련, 이후 화재용). 이 화면에만 적용되므로 온라인에서는 모든 화면이 같은 신호로 부른다.
        /// 재시작하면 기능 쪽에서 다시 연다.
        /// </summary>
        public void SetLaneBlocked(int lane, bool isBlocked)
        {
            if (lane < 0 || lane >= blocked.Length || blocked[lane] == isBlocked) return;
            blocked[lane] = isBlocked;
            RefreshLaneGeometry(lane);
            LaneBlockedChanged?.Invoke(lane, isBlocked);
        }

        /// <summary>줄 위 그 거리의 월드 위치(줄 윗면).</summary>
        public Vector3 GetLanePosition(int lane, float distance) => SceneLine(lane, out var start, out var forward, out _)
            ? start + forward * distance : transform.position + Right * Layout.GetLaneSide(lane) + Forward * distance;

        /// <summary>자리 번호의 출발 위치·방향. 자리 번호 = 줄 번호, 줄보다 많으면 뒤로 1m씩 줄 세운다.</summary>
        public Pose GetStartPose(int slot)
        {
            slot = Mathf.Max(0, slot);
            int lane = slot % LaneCount;
            float distance = Shape.SpawnDistance - slot / LaneCount;
            return new Pose(GetLanePosition(lane, distance), Quaternion.LookRotation(Forward, Vector3.up));
        }

        /// <summary>플랫폼에서 고른 자리는 유지하고, 줄 위 연습 중이면 고른 줄의 출발점으로 돌아온다.</summary>
        public Pose GetChosenStartPose(Vector3 position, int slot)
        {
            float side = GetSide(position), distance = GetDistance(position);
            float halfWidth = (LaneCount - 1) * LaneSpacing * 0.5f + Shape.SideMargin;
            bool onPlatform = distance >= -Shape.StartPlatformLength + 0.3f && distance <= -0.3f
                && Mathf.Abs(side) <= halfWidth - 0.3f
                && Mathf.Abs(position.y - transform.position.y) <= RopeHeightTolerance;
            if (onPlatform)
                return new Pose(transform.position + Right * side + Forward * distance, Quaternion.LookRotation(Forward, Vector3.up));
            bool byCourse = distance >= -Shape.StartPlatformLength && distance < FinishDistance
                && Mathf.Abs(side) <= halfWidth;
            if (!byCourse) return GetStartPose(slot);
            int lane = Layout.GetLaneSlotAt(side);
            float spawn = Shape.SpawnDistance - Mathf.Max(0, slot) / LaneCount;
            return new Pose(GetLanePosition(lane, spawn), Quaternion.LookRotation(Forward, Vector3.up));
        }

        /// <summary>자리 번호의 도착(세리머니 공간) 위치·방향. 자기 줄 자리, 도착선 뒤 세리머니 공간 가운데(최대 2m).</summary>
        public Pose GetFinishPose(int slot)
        {
            int available = 0;
            for (int i = 0; i < LaneCount; i++) if (Layout.GetLaneEnd(i) >= FinishDistance) available++;
            int lane = 0, chosen = Mathf.Max(0, slot) % Mathf.Max(1, available);
            for (int i = 0; i < LaneCount; i++)
                if (Layout.GetLaneEnd(i) >= FinishDistance && chosen-- == 0) { lane = i; break; }
            float length = TryGetFinishPlatformBounds(out var floor) ? floor.size.z : Shape.FinishPlatformLength;
            float distance = FinishDistance + Mathf.Clamp(length * 0.5f, 0.5f, 2f);
            return new Pose(GetLanePosition(lane, distance), Quaternion.LookRotation(Forward, Vector3.up));
        }

        /// <summary>런타임 도착대 가로/길이 배율. 공연 기본값은 1이며 출발대·중간 발판은 바꾸지 않는다.</summary>
        public float FinishPlatformScale { get; set; } = 1f;

        /// <summary>도착대의 코스 좌표 경계. 메시·충돌체·리허설 도착/벽 판정이 같은 치수를 사용한다.</summary>
        public bool TryGetFinishPlatformBounds(out Bounds floor)
        {
            return FinishPlatformBounds(Shape, Layout, FinishPlatformScale, out floor);
        }

        public static bool PreviewFinishPlatformBounds(TightropeSettings.CourseSettings shape, float scale, out Bounds floor)
            => FinishPlatformBounds(shape, new CourseLayout(shape.LaneCount, shape.LaneSpacing, shape.FinishDistance, shape.LaneEndDistances), scale, out floor);

        public static Bounds PreviewStartPlatformBounds(TightropeSettings.CourseSettings shape)
            => new(new Vector3(0f, -shape.PlatformThickness * .5f, -shape.StartPlatformLength * .5f),
                new Vector3((Mathf.Max(1, shape.LaneCount) - 1) * Mathf.Max(.01f, shape.LaneSpacing) + shape.SideMargin * 2f,
                    shape.PlatformThickness, shape.StartPlatformLength));

        static bool FinishPlatformBounds(TightropeSettings.CourseSettings shape, CourseLayout l, float requestedScale, out Bounds floor)
        {
            float min = float.MaxValue, max = float.MinValue;
            for (int lane = 0; lane < l.LaneCount; lane++)
            {
                if (l.GetLaneEnd(lane) < l.FinishDistance) continue;
                min = Mathf.Min(min, l.GetLaneSide(lane)); max = Mathf.Max(max, l.GetLaneSide(lane));
            }
            floor = default;
            if (min > max) return false;
            float scale = float.IsFinite(requestedScale) ? Mathf.Max(.1f, requestedScale) : 1f;
            float length = shape.FinishPlatformLength * scale;
            floor = new Bounds(new Vector3((min + max) * .5f, -shape.PlatformThickness * .5f, l.FinishDistance + length * .5f),
                new Vector3((max - min + shape.SideMargin * 2f) * scale, shape.PlatformThickness, length));
            return true;
        }

        internal Pose GetFinishWaitingPose(int rank, int participantCount)
        {
            if (!TryGetFinishPlatformBounds(out var floor)) return GetFinishPose(rank);
            float side = floor.center.x + CurtainCall.Reward.PerformanceRewards.FinishWaitingSide(rank, participantCount, floor.size.x);
            float distance = floor.center.z + floor.extents.z * .5f;
            return new Pose(transform.position + Right * side + Forward * distance, Quaternion.LookRotation(Forward, Vector3.up));
        }

        /// <summary>캐릭터 앞쪽이 최종 도착대 입구에 닿았는지 확인한다.</summary>
        public bool HasReachedFinish(Vector3 position)
        {
            float distance = GetDistance(position);
            if (useSceneGeometry) return distance >= FinishDistance;
            float radius = GameSettings.Base.Character.CapsuleRadius;
            if (!(distance >= FinishDistance - radius && position.y >= transform.position.y - RopeHeightTolerance)
                || !TryGetFinishPlatformBounds(out var floor) || distance > floor.max.z + radius) return false;
            float side = GetSide(position);
            if (!(side >= floor.min.x && side <= floor.max.x)) return false;
            if (distance >= FinishDistance) return true;
            return Layout.GetLaneEnd(Layout.GetLaneSlotAt(side)) >= FinishDistance;
        }

        // ── 생성 ────────────────────────────────────────────

        void Awake()
        {
            if (current == null) current = this;
            stage = TightropeSettings.ClampStage(startStage);
            Rebuild();
            if (useSceneGeometry)
            {
                if (GetComponent<TightropeRopeSway>() == null) gameObject.AddComponent<TightropeRopeSway>();
                return;
            }
            if (GetComponent<TightropeSwingPole>() == null) gameObject.AddComponent<TightropeSwingPole>();
            if (GetComponent<TightropeCannonAirControl>() == null) gameObject.AddComponent<TightropeCannonAirControl>();
            if (GetComponent<TightropeRelaySupport>() == null) gameObject.AddComponent<TightropeRelaySupport>();
            if (GetComponent<TightropeRopeSway>() == null) gameObject.AddComponent<TightropeRopeSway>();
            if (GetComponent<TightropeRelayGate>() == null) gameObject.AddComponent<TightropeRelayGate>();
            if (GetComponent<TightropeTrapeze>() == null) gameObject.AddComponent<TightropeTrapeze>();
        }

        void OnEnable()
        {
            current = this;
            GameSettings.Tightrope.Changed += HandleSettingsChanged;
        }

        void OnDisable()
        {
            if (current == this) current = null;
            GameSettings.Tightrope.Changed -= HandleSettingsChanged;
            ReleaseModelGrounding();
            foreach (var pair in originalRopeSizes)
                if (pair.Key != null) pair.Key.size = pair.Value;
            originalRopeSizes.Clear();
        }

        /// <summary>세팅이 바뀌면 다음 프레임에 다시 읽는다. 잠겨 있으면 풀릴 때 읽는다.</summary>
        void HandleSettingsChanged()
        {
            if (!Application.isPlaying) return;
            if (Locked)
            {
                if (!rebuildRequested)
                    Debug.LogWarning($"[Tightrope] 코스 세팅 변경은 잠금이 풀릴 때 반영됩니다: {lockReason}", this);
                rebuildRequested = true;
                return;
            }
            rebuildRequested = true; // OnValidate 안에서는 오브젝트를 만들지 않는다
        }

        void Update()
        {
            if (rebuildRequested && !Locked)
            {
                rebuildRequested = false;
                ReloadSettings();
            }
            if (useSceneGeometry) ApplyCommonRopeWidths();
            ApplyLaneSpacing();
            CheckLocalFall();
            GroundPlayerModels();
        }

        /// <summary>
        /// 모든 플레이어의 옆줄 점프 거리를 코스 줄 간격에 맞춘다(늦게 생성된 플레이어 포함).
        /// 코스 값은 호스트 값으로 맞춰지므로(<see cref="CourseShapeSync"/>) 모든 화면이 같은 거리가 된다.
        /// </summary>
        void ApplyLaneSpacing()
        {
            if (!IsGameplayActive) return;
            float spacing = Layout.LaneSpacing;
            foreach (var mover in PlayerMover.All)
                if (!useSceneGeometry && !Mathf.Approximately(mover.LaneSpacing, spacing))
                    mover.LaneSpacing = spacing;
        }

        /// <summary>
        /// 내 캐릭터가 줄 높이보다 세팅의 추락 깊이 넘게 내려가면 추락시킨다(→ 007 흐름으로 호스트에 추락 요청).
        /// 줄 밖 착지 자체의 판정은 줄 위 캐릭터 동작(011)이 한다. 이 검사는 어떤 이유로든 떨어진 경우를 놓치지 않기 위한 바닥선이다.
        /// </summary>
        void CheckLocalFall()
        {
            if (!IsGameplayActive) return;
            var player = NetworkPlayer.Local;
            // 단일 높이의 공연/리허설은 줄 밖 바닥에서도 낙사를 검사한다.
            // 복합 씬의 일반 이동은 낮은 대포대·정비대·그네 인계도 포함하므로
            // 옆의 외줄 높이를 적용하지 않는다. 허공 낙사는 씬의 낙사 영역이 맡는다.
            var run = GetComponent<TightropeRun>();
            if (!UsesRopeRules(player) && (useSceneGeometry || run == null || run.State != TightropeRunState.Running)) return;
            if (TightropeSwingPole.Current != null && TightropeSwingPole.Current.IsCrossing(player)) return;
            if (TightropeRelayGate.Current != null && TightropeRelayGate.Current.IsHeld(player)) return;
            if (TightropeTrapeze.Current != null && TightropeTrapeze.Current.IsCrossing(player)) return;
            if (TightropeHangSystem.Current != null && TightropeHangSystem.Current.IsHanging(player)) return; // 줄 아래에 매달려 버티는 중
            if (player == null || player.State != PlayerState.Normal) return;
            if (PiggybackSystem.Current != null && PiggybackSystem.Current.HasDismountSupport(player)) return;
            if (!player.TryGetComponent(out PlayerMover mover) || !IsBelowFallDepth(mover)) return;

            if (!player.IsDroppingFromSupport) player.RequestNaturalFall();
        }

        bool IsBelowFallDepth(PlayerMover mover)
        {
            if (mover == null) return false;
            if (EscapeDevelopmentSession.FallConsequencesSuppressed(this)) return false;
            if (mover.IsPlannedLaneFlight) return false; // 목마 분리 점프 등 유효한 옆줄 착지 궤적은 낙하 실패가 아니다.
            // A lower platform is still ground. Re-arming natural fall every time the
            // landing resets its flag leaves remote actors in a repeating falling pose.
            if (WalkableSupport.Contains(mover, mover.transform.position)) return false;
            // 복합 코스의 낮은 줄 착지/그네·대포 인계는 옆의 높은 줄 바닥선으로
            // 사망시키지 않는다. 실제 허공 추락은 기존 깊이 판정을 계속 사용한다.
            if (useSceneGeometry && (!mover.Simulated || TryGetSupportingRope(mover, out _))) return false;
            return mover.transform.position.y < RopeHeightAt(mover.transform.position) - Shape.FallDepth;
        }

        void OnValidate()
        {
#if UNITY_EDITOR
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null) PlaceSpawnPoints();
            };
#endif
        }

        /// <summary>세팅 값이 지금 코스와 다르면 복사해 다시 만든다.</summary>
        void ReloadSettings()
        {
            string json = Settings.ToJson();
            if (shape != null && json == shape.ToJson()) return;
            shape = TightropeSettings.CourseSettings.FromJson(json);
            Rebuild();
        }

        /// <summary>지금 코스 모양 값(<see cref="Shape"/>)으로 코스를 다시 만든다. 에디터(플레이 전)에서는 출발 위치만 옮긴다.</summary>
        public void Rebuild()
        {
            layout = CreateLayout();
            if (blocked.Length != layout.LaneCount) blocked = new bool[layout.LaneCount];
            if (!layout.HasLaneToFinish())
                Debug.LogWarning($"[Tightrope] 도착 거리({layout.FinishDistance}m)까지 가는 줄이 없습니다. 줄 끝 거리를 확인하세요.", this);
            if (!useSceneGeometry && Vector3.Angle(Forward, Vector3.forward) > 1f)
                Debug.LogWarning("[Tightrope] 코스가 회전되어 있습니다. 플레이어 전진(월드 +Z)과 어긋나므로 회전 없이 배치하세요.", this);

            if (useSceneGeometry)
            {
                ropeSurfaces.Clear();
                for (int lane = 0; lane < sceneRopes.Length && lane < LaneCount; lane++)
                    if (sceneRopes[lane] != null) ropeSurfaces[sceneRopes[lane]] = lane;
            }
            else if (Application.isPlaying)
            {
                PlaceSpawnPoints();
                BuildMeshes();
                UpdateLocalStartPose();
            }
            else PlaceSpawnPoints();
            if (Application.isPlaying && useSceneGeometry) ApplyCommonRopeWidths();
            Rebuilt?.Invoke();
        }

        void ApplyCommonRopeWidths()
        {
            foreach (var surface in sceneRopes)
            {
                if (surface is not BoxCollider box) continue;
                float scale = box.transform.TransformVector(Vector3.right).magnitude;
                if (scale <= .0001f) continue;
                if (!originalRopeSizes.ContainsKey(box)) originalRopeSizes.Add(box, box.size);
                var size = box.size;
                size.x = GameSettings.Tightrope.RopeMovement.MatchVisualSupportWidth
                    ? VisualRopeWidth(box, originalRopeSizes[box].x) : RopeWalkWidth / scale;
                if (box.size != size) box.size = size;
            }
        }

        public float RopeWidthAt(int lane)
        {
            if (useSceneGeometry && lane >= 0 && lane < sceneRopes.Length && sceneRopes[lane] is BoxCollider box)
                return box.size.x * box.transform.TransformVector(Vector3.right).magnitude;
            return RopeWalkWidth;
        }

        static float VisualRopeWidth(BoxCollider box, float authoredWidth)
        {
            // Only meshes owned by this rope are eligible; neighbouring props/platforms are not rope art.
            var mesh = box.GetComponent<MeshFilter>();
            return mesh != null && mesh.sharedMesh != null && mesh.sharedMesh.bounds.size.x > .001f
                ? mesh.sharedMesh.bounds.size.x : authoredWidth;
        }

        /// <summary>
        /// 내 캐릭터의 출발 위치를 바뀐 줄에 맞춘다(다음 재시작부터). 시작 플랫폼에 서 있으면 바로 옮긴다.
        /// 캐릭터 위치는 소유자가 정하므로 내 캐릭터만 처리한다.
        /// </summary>
        void UpdateLocalStartPose()
        {
            var player = NetworkPlayer.Local;
            if (player == null || player.Slot == NetworkPlayer.NoSlot || !player.TryGetComponent(out PlayerMover mover)) return;
            Pose pose = GetStartPose(player.Slot);
            bool onStartPlatform = player.State == PlayerState.Normal && !mover.IsAirborne && GetDistance(player.transform.position) < 0f;
            mover.SetStartPose(pose.position, pose.rotation, onStartPlatform);
        }

        // ── 코스 값 공유·잠금 ───────────────────────────────

        string lockReason;

        /// <summary>코스 값이 잠겼는지. 잠긴 동안 세팅 변경은 미뤄 두고 풀릴 때 반영한다.</summary>
        public bool Locked { get; private set; }

        /// <summary>지금 코스 값(JSON). 호스트가 클라이언트에 보낼 때 쓴다.</summary>
        public string ExportShape() => Shape.ToJson();

        /// <summary>받은 코스 값(JSON)으로 바꾸고 다시 만든다. 세팅 에셋은 바꾸지 않는다.</summary>
        public void ImportShape(string json)
        {
            if (string.IsNullOrEmpty(json) || json == ExportShape()) return;
            var imported = TightropeSettings.CourseSettings.FromJson(json);
            if (imported == null) return;
            shape = imported;
            Rebuild();
        }

        /// <summary>
        /// 코스 값을 잠그거나 푼다. <paramref name="reason"/>은 잠긴 동안 세팅을 바꿨을 때 경고 문구.
        /// 풀면 세팅을 다시 읽어 다르면 다시 만든다(예: 클라이언트가 접속을 끊으면 내 세팅으로, 게임 중 바꾼 값은 다음 대기 때).
        /// </summary>
        public void SetLocked(bool locked, string reason = null)
        {
            Locked = locked;
            lockReason = reason;
            if (!locked && Application.isPlaying) rebuildRequested = true;
        }

        CourseLayout CreateLayout()
        {
            var c = Shape;
            return new(c.LaneCount, c.LaneSpacing, c.FinishDistance, c.LaneEndDistances);
        }

        void PlaceSpawnPoints()
        {
            if (useSceneGeometry || spawnPoints == null) return;
            for (int slot = 0; slot < spawnPoints.Length; slot++)
            {
                if (spawnPoints[slot] == null) continue;
                Pose pose = GetStartPose(slot);
                spawnPoints[slot].SetPositionAndRotation(pose.position, pose.rotation);
            }
        }

        void BuildMeshes()
        {
            ropeSurfaces.Clear();
            if (generated != null) { generated.gameObject.SetActive(false); Destroy(generated.gameObject); }
            generated = new GameObject(GeneratedName).transform;
            generated.SetParent(transform, false);

            var l = layout;
            var c = Shape;
            // 시작 플랫폼: 출발선 뒤, 모든 줄 폭
            var startFloor = PreviewStartPlatformBounds(c);
            var startPlatform = CreateBox("StartPlatform", startFloor.center, startFloor.size, platformColor, true);
            TightropeOutline.AttachToHierarchy(startPlatform);
            AddSafeGround(startPlatform, startFloor);

            // 색상 경계와 무관하게 지지면은 연속이다. 불탄 줄은 메시와 지지면을 함께 제거한다.
            laneGeometry.Clear();
            for (int lane = 0; lane < l.LaneCount; lane++) RefreshLaneGeometry(lane);
            BuildSectionSigns();

            // 도착 선과 도착 플랫폼: 도착까지 가는 줄들을 덮는다
            if (TryGetFinishPlatformBounds(out var finishFloor))
            {
                CreateBox("FinishLine", new Vector3(finishFloor.center.x, 0.01f, l.FinishDistance),
                    new Vector3(finishFloor.size.x, 0.02f, 0.1f), finishColor, false);
                if (c.FinishPlatformLength > 0f)
                {
                    var finishPlatform = CreateBox("FinishPlatform", finishFloor.center, finishFloor.size, platformColor, true);
                    TightropeOutline.AttachToHierarchy(finishPlatform);
                    AddSafeGround(finishPlatform, finishFloor);
                }
            }

            // 중간 지점도 공연 발판의 동일한 생성/아트/충돌 경로를 쓴다.
            foreach (int lane in intermediatePlatformLanes)
            {
                if (lane < 0 || lane >= l.LaneCount || l.GetLaneEnd(lane) >= l.FinishDistance || c.FinishPlatformLength <= 0f) continue;
                var platform = CreateBox("FinishPlatform",
                    new Vector3(l.GetLaneSide(lane), -c.PlatformThickness * .5f, l.GetLaneEnd(lane) + c.FinishPlatformLength * .5f),
                    // 중간 발판이 옆 줄을 덮지 않도록 폭은 줄 간격을 넘지 않는다(리허설 발판 폭 확대, 2026-11-04).
                    new Vector3(Mathf.Min(c.SideMargin * 2f, l.LaneSpacing), c.PlatformThickness, c.FinishPlatformLength), platformColor, true);
                platform.name = $"IntermediatePlatform_Lane{lane}";
                TightropeOutline.AttachToHierarchy(platform);
            }

            // No safety net or hidden catch collider beneath this course.
        }

        readonly HashSet<int> intermediatePlatformLanes = new();

        /// <summary>지정한 짧은 줄 끝에 기존 공연 도착 발판을 재사용한다. 치수와 아트는 현재 코스 설정 그대로다.</summary>
        public void SetIntermediatePlatformLanes(int[] lanes)
        {
            intermediatePlatformLanes.Clear();
            if (lanes != null)
                foreach (int lane in lanes)
                    if (lane >= 0 && lane < LaneCount && Layout.GetLaneEnd(lane) < FinishDistance)
                        intermediatePlatformLanes.Add(lane);
            Rebuild();
        }

        GameObject CreateBox(string objectName, Vector3 localCenter, Vector3 size, Color color, bool withCollider)
        {
            if (objectName == "FinishLine")
            {
                var template = Resources.Load<GameObject>("Prefabs/LevelObjects/가구·소품/FinishLine19x0p02x0p1");
                if (template == null)
                {
                    // A missing presentation prefab must not abort course generation and remove the playable floor.
                    Debug.LogWarning("[Tightrope] FinishLine 프리팹을 찾지 못해 기본 표시로 생성합니다.", this);
                    var fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    fallback.name = objectName;
                    fallback.transform.SetParent(generated, false);
                    fallback.transform.localPosition = localCenter;
                    fallback.transform.localScale = size;
                    var fallbackCollider = fallback.GetComponent<Collider>();
                    if (fallbackCollider != null) Destroy(fallbackCollider);
                    var fallbackRenderer = fallback.GetComponent<Renderer>();
                    fallbackRenderer.sharedMaterial = CourseMaterial(fallbackRenderer.sharedMaterial, color);
                    return fallback;
                }
                var marker = Instantiate(template, generated, false);
                marker.name = objectName;
                marker.transform.localPosition = localCenter;
                marker.transform.localScale = Vector3.Scale(template.transform.localScale,
                    new Vector3(size.x / 19f, size.y / .02f, size.z / .1f));
                if (color != new Color(.3f, .8f, .4f))
                {
                    var surface = marker.GetComponent<Renderer>();
                    surface.sharedMaterial = CourseMaterial(surface.sharedMaterial, color);
                }
                return marker;
            }
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = objectName;
            box.transform.SetParent(generated, false);
            box.transform.localPosition = localCenter;
            box.transform.localScale = size;
            if (!withCollider)
            {
                box.GetComponent<Collider>().enabled = false;
                Destroy(box.GetComponent<Collider>());
            }
            var renderer = box.GetComponent<Renderer>();
            renderer.sharedMaterial = CourseMaterial(renderer.sharedMaterial, color);
            ApplyPreparedArt(box, objectName, color);
            return box;
        }

        // ── 에디터 표시 ─────────────────────────────────────

        void OnDrawGizmos()
        {
            if (Application.isPlaying) return; // 플레이 중에는 실제 메시가 보인다
            var l = Layout;
            var c = Shape;
            Vector3 origin = transform.position, forward = Forward, right = Right;
            float width = (l.LaneCount - 1) * l.LaneSpacing + c.SideMargin * 2f;

            Gizmos.color = platformColor;
            DrawRect(origin + forward * (-c.StartPlatformLength * 0.5f), width, c.StartPlatformLength, forward, right);

            for (int lane = 0; lane < l.LaneCount; lane++)
            {
                Gizmos.color = ropeColor;
                foreach (var span in GetUsableSpans(lane))
                    Gizmos.DrawLine(GetLanePosition(lane, span.x), GetLanePosition(lane, span.y));


            }

            Gizmos.color = finishColor;
            Vector3 finishCenter = origin + forward * l.FinishDistance;
            Gizmos.DrawLine(finishCenter - right * width * 0.5f, finishCenter + right * width * 0.5f);
            DrawPolePreview();
        }

        static void DrawRect(Vector3 center, float width, float length, Vector3 forward, Vector3 right)
        {
            Vector3 a = center - right * width * 0.5f - forward * length * 0.5f;
            Vector3 b = center + right * width * 0.5f - forward * length * 0.5f;
            Vector3 c = center + right * width * 0.5f + forward * length * 0.5f;
            Vector3 d = center - right * width * 0.5f + forward * length * 0.5f;
            Gizmos.DrawLine(a, b); Gizmos.DrawLine(b, c); Gizmos.DrawLine(c, d); Gizmos.DrawLine(d, a);
        }
    }
}

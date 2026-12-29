#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using CurtainCall.Campaign;
using CurtainCall.EscapeRoute;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.Reward;
using CurtainCall.SpaceLink;
using CurtainCall.Tightrope;
using CurtainCall.UI.SceneIntegration;
using CurtainCall.WaitingRoom;
using CurtainCall.WaitingRoom.Pursuit;

using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace CurtainCall.Dev
{
    /// <summary>Opt-in local multiplayer playback. Each editor drives only its own network player.</summary>
    public sealed class DevMultiplayerAutoplay : MonoBehaviour
    {
        internal const string HostTag = "CurtainCallAutoplayHost";
        internal const string CrewTag = "CurtainCallAutoplayCrew";
        public const string ScenarioPath = "Assets/Scenes/Tests/DevScenarios/ObserveFirstSurvival.asset";
        const ushort Port = 7789;

        internal static bool Observing { get; private set; }
        bool host, joined, finished;
        string status = "로컬 방 준비 중";
        DevScenario scenario;
        PlayerInputReader reader;
        NetworkPlayer player;
        PlayerMover mover;
        PlayerBalance balance;
        CampaignSnapshot visit;
        float stageStarted, nextInteraction, nextRoute, nextJump;
        Vector3[] corners;
        int corner;
        Vector3 routeGoal;
        NavMeshPath path;
        EscapeCuttableCable dormCable;
        bool priorBackground, priorMemoryOnly, priorTutorialEnabled;
        GUIStyle overlay;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var tags = Unity.Multiplayer.PlayMode.CurrentPlayer.ReadOnlyTags();
            bool host = tags.Contains(HostTag) && Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor;
            bool crew = tags.Contains(CrewTag) && !Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor;
            if (!host && !crew) return;

            var scenario = AssetDatabase.LoadAssetAtPath<DevScenario>(ScenarioPath);
            if (!DevMode.Enabled || scenario == null || !scenario.Validate(out _))
            {
                Debug.LogError("[DevMultiplayerAutoplay] 1인 개발 모드를 켜고 관전 시나리오 에셋을 확인하세요.");
                return;
            }
            if (scenario.steps.Any(step => step.action is not (DevScenarioAction.Wait or DevScenarioAction.Drive)))
            {
                Debug.LogError("[DevMultiplayerAutoplay] 관전 실행에는 대기와 조작 입력만 사용할 수 있습니다.");
                return;
            }

            var root = new GameObject(nameof(DevMultiplayerAutoplay));
            DontDestroyOnLoad(root);
            var playback = root.AddComponent<DevMultiplayerAutoplay>();
            playback.host = host;
            playback.scenario = scenario;
            playback.StartCoroutine(playback.Connect());
        }

        void Awake()
        {
            priorBackground = Application.runInBackground;
            priorMemoryOnly = WaitingRoomTutorial.MemoryOnly;
            priorTutorialEnabled = WaitingRoomTutorial.Enabled;
            Application.runInBackground = true;
            WaitingRoomTutorial.MemoryOnly = true;
            WaitingRoomTutorial.Enabled = false;
            path = new NavMeshPath();
        }

        IEnumerator Connect()
        {
            var session = NetworkSessionManager.EnsureExists();
            CampaignRun.EnsureExists().StopOfflineRun();
            if (session == null) { status = "네트워크 관리자를 찾지 못했습니다."; yield break; }
            if (host)
            {
                var request = session.HostLanAsync(Port);
                while (!request.IsCompleted) yield return null;
                if (request.IsCanceled || request.IsFaulted || !request.Result)
                { status = "로컬 방 생성 실패"; yield break; }
                status = "두 번째 에디터 접속 대기 중";
                float deadline = Time.realtimeSinceStartup + 120f;
                while (session.IsHost && session.PlayerCount != 2 && Time.realtimeSinceStartup < deadline) yield return null;
                if (!session.IsHost || session.PlayerCount != 2)
                { status = "단원 2 접속 실패 · Play Mode Scenario를 확인하세요."; yield break; }
                var launcher = DevStartLauncher.EnsureExists();
                if (launcher == null || !launcher.TryLaunch(DevScenarioRunner.StartPoint(scenario)))
                { status = launcher == null ? "시작 지점을 열 수 없습니다." : launcher.Status; yield break; }
                while (launcher.IsBusy) yield return null;
                if (!launcher.LastLaunchSucceeded) { status = launcher.Status; yield break; }
                Observing = true;
            }
            else
            {
                const string address = "127.0.0.1:7789";
                float deadline = Time.realtimeSinceStartup + 120f;
                while (session.ConnectionState != SessionConnectionState.Client && Time.realtimeSinceStartup < deadline)
                {
                    var request = session.JoinLanAsync(address);
                    while (!request.IsCompleted) yield return null;
                    if (!request.IsCanceled && !request.IsFaulted && request.Result) break;
                    yield return new WaitForSecondsRealtime(2f);
                }
                if (session.ConnectionState != SessionConnectionState.Client)
                { status = "로컬 방에 접속하지 못했습니다."; yield break; }
            }
            joined = true;
        }

        void Update()
        {
            if (!joined || finished) return;
            var run = CampaignRun.Instance;
            if (run == null || !run.State.IsRunning) return;
            var state = run.State;
            if (state.Phase == CampaignPhase.Ending || (!scenario.untilEnding && state.Day >= scenario.endDay
                && (state.Day > scenario.endDay || DevScenario.Matches(state, scenario.endMoment))))
            {
                status = state.Phase == CampaignPhase.Ending ? $"{state.Day}일차 · {state.LastEnd}" : $"완료 · {state.Day}일차 · 기한 {state.SurvivalDeadlineDay}일";
                finished = true;
                ClearInput();
                return;
            }
            if (NetworkSessionManager.Instance == null || NetworkSessionManager.Instance.PlayerCount < 2)
            {
                status = "연결 종료 · 단원이 방을 나갔습니다.";
                finished = true;
                ClearInput();
                return;
            }
            if (player != NetworkPlayer.Local || reader == null) BindLocalPlayer();
            if (player == null || reader == null || SceneCurtainTransition.IsActive || SpaceLinkDirector.Instance?.IsTransitioning == true) return;
            if (state.Generation != visit.Generation || state.Day != visit.Day || state.Phase != visit.Phase
                || state.PerformanceIndex != visit.PerformanceIndex)
            {
                visit = state;
                stageStarted = Time.time;
                nextRoute = nextInteraction = nextJump = 0f;
                corners = null;
                dormCable = null;
            }
            if (state.Timer == RestTimerState.WaitingForExit && Time.time >= nextInteraction)
            {
                run.NotifyTutorialDone();
                nextInteraction = Time.time + .75f;
            }
            status = $"{state.Day}일차 · {state.Phase} · 단원 {NetworkSessionManager.Instance.PlayerCount}명 · 팀 {PerformanceRewards.Instance?.PerformancePoints ?? 0}점";
        }

        void BindLocalPlayer()
        {
            ClearInput();
            player = NetworkPlayer.Local;
            if (player == null || !player.IsOwner) return;
            reader = player.GetComponent<PlayerInputReader>();
            mover = player.GetComponent<PlayerMover>();
            balance = player.GetComponent<PlayerBalance>();
            if (reader != null) reader.DevScenarioInput = ReadInput;
        }

        PlayerInputFrame ReadInput()
        {
            var run = CampaignRun.Instance;
            if (run == null || mover == null || !mover.ControlEnabled || player.State != PlayerState.Normal
                || SceneCurtainTransition.IsActive || SpaceLinkDirector.Instance?.IsTransitioning == true) return default;
            var state = run.State;
            float elapsed = Time.time - stageStarted - scenario.scenePauseSeconds;
            if (elapsed < 0f || state.Phase != visit.Phase || state.Timer == RestTimerState.WaitingForExit) return default;

            foreach (var action in scenario.steps)
            {
                if (action.day != state.Day || !DevScenario.Matches(state, action.moment)
                    || action.action == DevScenarioAction.Drive && action.actorSlot != player.Slot) continue;
                float duration = action.action == DevScenarioAction.Wait ? action.waitSeconds : action.driveSeconds;
                if (elapsed >= duration) { elapsed -= duration; continue; }
                if (action.action == DevScenarioAction.Wait) return default;
                bool first = elapsed < Time.deltaTime;
                return new PlayerInputFrame { Move = action.forward, Posture = action.side, SprintHeld = action.sprint,
                    ActionPressed = first && action.jumpAtStart, InteractTapped = first && action.interactAtStart,
                    UseDevicePressed = first && action.useDeviceAtStart };
            }

            switch (state.Phase)
            {
                case CampaignPhase.Performance:
                    return state.TrickId == CampaignSnapshot.TightropeId ? WalkTightrope() : default;
                case CampaignPhase.RestTime:
                    var entrance = FindFirstObjectByType<StageEntranceGather>();
                    return entrance != null && !entrance.IsInside(player) ? WalkTo(entrance.GuideDestination) : default;
                case CampaignPhase.Night:
                    return GoToBed(run);
                default:
                    return default;
            }
        }

        PlayerInputFrame WalkTightrope()
        {
            var course = TightropeCourse.Current;
            if (course == null || !course.IsTraversalActive || PerformanceRewards.IsFinishedSpectator(player)) return default;
            Vector3 feet = player.transform.position;
            bool hasRope = course.TryGetRopePoint(feet, out int lane, out float distance);
            if (mover.FreeMovement)
            {
                if (!hasRope) lane = course.Layout.GetLaneSlotAt(course.GetSide(feet));
                Vector3 target = course.GetLanePosition(lane, distance + 1.5f);
                return WalkDirection(target - feet);
            }
            if (!hasRope) return default;
            bool jump = !mover.IsAirborne && Time.time >= nextJump && !course.IsLaneUsable(lane, distance + 1.3f);
            if (jump) nextJump = Time.time + 1f;
            return new PlayerInputFrame { Move = 1f, Posture = balance != null ? TightropePracticeBotBrain.Correction(balance.Value) : 0f,
                ActionPressed = jump, InteractTapped = jump };
        }

        PlayerInputFrame GoToBed(CampaignRun run)
        {
            if (run.IsLocalReady) return default;
            Vector3 feet = player.transform.position;
            if (!DormEntryEvent.IsInsideDormitory(feet) && DormEntryEvent.EntranceGuideDestination() is Vector3 entrance)
            {
                if (DormEntryEvent.IsDoorShut) return OpenDormDoor();
                if (!DormEntryEvent.IsDoorClosed) return WalkTo(entrance);
                return default;
            }
            var beds = NightBed.AllBeds();
            if (beds.Length == 0) return default;
            var bed = beds[player.Slot % beds.Length];
            if (bed.Reach(feet, player) >= 0f)
            {
                if (bed.IsAvailable && Time.time >= nextInteraction)
                {
                    nextInteraction = Time.time + .75f;
                    bed.Interact();
                }
                return default;
            }
            return WalkTo(bed.PresentationPoint);
        }

        PlayerInputFrame OpenDormDoor()
        {
            var saw = DormEntryEvent.DevDoorCutter;
            if (saw == null || saw.Suppressed) return default;
            if (saw.Carrier == player.OwnerClientId)
            {
                if (dormCable == null)
                    dormCable = FindObjectsByType<EscapeCuttableCable>(FindObjectsSortMode.None)
                        .FirstOrDefault(cable => cable.OpenTarget == DormEntryEvent.DevDoorCableId && !cable.IsCut);
                if (dormCable == null || dormCable.IsCut) return default;
                Vector3 toward = Vector3.ProjectOnPlane(dormCable.CutPoint - saw.CarryFocus, Vector3.up).normalized;
                if (Time.time >= nextInteraction && Vector3.Dot(saw.CarryRoot.forward, toward) > .995f)
                {
                    nextInteraction = Time.time + .8f;
                    return new PlayerInputFrame { UseDevicePressed = true };
                }
                return WalkDirection(toward);
            }
            if (NetworkPlayer.All.Any(other => other != null && other.IsSpawned && other.Slot < player.Slot
                && other.State == PlayerState.Normal)) return default;
            if (!saw.CanGrab(player)) return WalkTo(saw.GrabPoint);
            if (Time.time >= nextInteraction)
            {
                nextInteraction = Time.time + .75f;
                saw.RequestGrab();
            }
            return default;
        }

        PlayerInputFrame WalkTo(Vector3 goal)
        {
            Vector3 feet = player.transform.position;
            if (Time.time >= nextRoute || (routeGoal - goal).sqrMagnitude > 1f)
            {
                nextRoute = Time.time + 1f;
                routeGoal = goal;
                corners = PursuitNavigation.TrySample(feet, NavMesh.AllAreas, out var from)
                    && PursuitNavigation.TryPlan(from, goal, NavMesh.AllAreas, path, out _)
                    && path.status == NavMeshPathStatus.PathComplete ? path.corners : null;
                corner = 1;
            }
            if (corners == null) return default;
            while (corner < corners.Length && Vector3.ProjectOnPlane(corners[corner] - feet, Vector3.up).sqrMagnitude < .35f) corner++;
            Vector3 target = corner < corners.Length ? corners[corner] : goal;
            return WalkDirection(target - feet);
        }

        PlayerInputFrame WalkDirection(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < .04f) return default;
            Vector3 forward = PlatformControlScheme.LocalViewForward(player.gameObject);
            if (forward.sqrMagnitude < .01f) forward = mover.CourseForward;
            forward.Normalize();
            direction.Normalize();
            return new PlayerInputFrame { Move = Vector3.Dot(direction, forward),
                Posture = Vector3.Dot(direction, Vector3.Cross(Vector3.up, forward)) };
        }

        void ClearInput()
        {
            if (reader == null || reader.DevScenarioInput != ReadInput) return;
            reader.DevScenarioInput = null;
            reader.ClearPendingInput();
        }

        void OnGUI()
        {
            if (!host) return;
            overlay ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleLeft, fontSize = 15 };
            float width = Mathf.Min(590, Screen.width - 24);
            GUI.Box(new Rect((Screen.width - width) * .5f, 12, width, 55),
                $"  멀티 자동 플레이 관전 · A / D 단원 전환\n  {status}", overlay);
        }

        void OnDestroy()
        {
            ClearInput();
            Observing = false;
            Application.runInBackground = priorBackground;
            WaitingRoomTutorial.MemoryOnly = priorMemoryOnly;
            WaitingRoomTutorial.Enabled = priorTutorialEnabled;
        }
    }
}
#endif

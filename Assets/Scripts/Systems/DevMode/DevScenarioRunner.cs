using System;
using System.Collections;
using System.Collections.Generic;
using CurtainCall.Campaign;
using CurtainCall.EscapeRoute;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Reward;
using CurtainCall.SpaceLink;
using CurtainCall.UI.SceneIntegration;
using CurtainCall.WaitingRoom;
using CurtainCall.WaitingRoom.Pursuit;
using UnityEngine;

namespace CurtainCall.Dev
{
    /// <summary>에디터에서 만든 일련의 개발 시나리오를 실제 호스트 런에 적용한다. 씬·결과 전환은 실제 시스템을 기다린다.</summary>
    public sealed class DevScenarioRunner : MonoBehaviour
    {
        public static DevScenarioRunner Instance { get; private set; }
        public static DevScenarioRunner EnsureExists()
        {
            if (Instance != null) return Instance;
            if (!DevMode.Enabled) return null;
            var go = new GameObject(nameof(DevScenarioRunner));
            DontDestroyOnLoad(go);
            return go.AddComponent<DevScenarioRunner>();
        }

        public DevScenario Selected { get; set; }
        public bool IsRunning { get; private set; }
        public bool IsPaused { get; private set; }
        public string Status { get; private set; } = "에디터의 연속 시나리오 편집기에서 에셋을 선택하세요.";
        bool cancel;
        string error;
        bool[] done;
        readonly List<DevCheats.TeleportPoint> points = new();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public bool StartScenario(DevScenario scenario)
        {
            if (!DevMode.Enabled || IsRunning || scenario == null) return false;
            if (!scenario.Validate(out var message)) { Status = message; return false; }
            Selected = scenario;
            IsRunning = true;
            IsPaused = cancel = false;
            error = null;
            Status = $"준비 중 · {scenario.startDay}일차";
            done = new bool[scenario.steps.Count];
            StartCoroutine(Run(Instantiate(scenario)));
            return true;
        }

        public void SetPaused(bool paused)
        {
            if (!IsRunning) return;
            IsPaused = paused;
            DevTimeScale.Instance?.SetPaused(paused);
        }
        public void StopScenario() { if (IsRunning) { cancel = true; IsPaused = false; Status = "시나리오 중지 중…"; } }

        IEnumerator Run(DevScenario scenario)
        {
            try
            {
                var launcher = DevStartLauncher.EnsureExists();
                var start = StartPoint(scenario);
                if (launcher == null || !launcher.TryLaunch(start))
                { error = launcher != null ? launcher.Status : "시작 지점을 열 수 없습니다."; yield break; }
                DevCheatPanel panel = DevCheatPanel.Instance;
                if (panel != null && panel.IsOpen) panel.Toggle();
                while (launcher.IsBusy && !cancel) yield return null;
                if (cancel) yield break;
                if (!launcher.LastLaunchSucceeded) { error = launcher.Status; yield break; }

                int lastVisit = -1;
                for (int guard = 0; guard < 10000 && !cancel; guard++)
                {
                    while (IsPaused && !cancel) yield return null;
                    if (cancel) break;
                    var run = CampaignRun.Instance;
                    if (run == null || !run.HasAuthority) { error = "호스트 런을 찾지 못했습니다."; break; }
                    float deadline = Time.realtimeSinceStartup + 90f;
                    // The stage director keeps successful ending presentation open for the result acknowledgement.
                    while (run != null && run.State.Phase != CampaignPhase.Ending
                        && TransitionBusy() && Time.realtimeSinceStartup < deadline && !cancel) yield return null;
                    if (cancel) break;
                    if (run == null || !run.HasAuthority) { error = "호스트 런을 찾지 못했습니다."; break; }
                    var state = run.State;
                    if (state.Phase == CampaignPhase.Ending)
                    {
                        Status = $"완료 · {state.Day}일차 엔딩 ({state.LastEnd})";
                        break;
                    }
                    if (TransitionBusy()) { error = "씬 전환/공연 결과 대기 시간이 초과됐습니다."; break; }
                    int visit = state.Generation * 100000 + state.Day * 100 + (int)state.Phase * 10 + state.PerformanceIndex;
                    if (visit != lastVisit)
                    {
                        lastVisit = visit;
                        Status = $"관찰 중 · {state.Day}일차 {state.Phase} ({scenario.scenePauseSeconds:0.#}초)";
                        yield return WaitGame(scenario.scenePauseSeconds);
                        if (cancel) break;
                        continue;
                    }
                    if (state.Day > RunStartPoint.MaxDebugDay) { error = "32일차까지 엔딩에 도달하지 못했습니다."; break; }
                    int next = NextStep(scenario, state);
                    if (next == -2) { error = "지나간 시간대의 행동이 남았습니다. 행동 순서와 전환 시점을 확인하세요."; break; }
                    if (next >= 0)
                    {
                        var step = scenario.steps[next];
                        done[next] = true;
                        Status = $"실행 중 · {state.Day}일차 {step.moment} / {step.action} ({next + 1}/{scenario.steps.Count})";
                        yield return Execute(step);
                        if (error != null) break;
                        continue;
                    }
                    if (!scenario.untilEnding && state.Day == scenario.endDay && DevScenario.Matches(state, scenario.endMoment))
                    { Status = $"완료 · {state.Day}일차 {scenario.endMoment}"; break; }
                    if (!scenario.untilEnding && state.Day > scenario.endDay)
                    { error = "종료 시점을 지나쳤습니다. 시작/종료 시점을 확인하세요."; break; }
                    yield return AutoAdvance(scenario, state);
                    if (error != null) break;
                }
                if (!cancel && error == null && !Status.StartsWith("완료")) error = "행동 반복 상한에 도달했습니다.";
            }
            finally
            {
                Destroy(scenario);
                IsRunning = false;
                IsPaused = false;
                DevTimeScale.Instance?.SetPaused(false);
                if (cancel) Status = "시나리오 중지";
                else if (error != null) { Status = "시나리오 중단 · " + error; Debug.LogWarning("[DevScenario] " + Status); }
                cancel = false;
            }
        }

        public static RunStartPoint StartPoint(DevScenario scenario)
        {
            var moment = scenario.startMoment;
            var phase = moment switch
            {
                DevScenarioMoment.Morning => RunStartPhase.Morning,
                DevScenarioMoment.Between => RunStartPhase.Between,
                DevScenarioMoment.Night => RunStartPhase.Night,
                DevScenarioMoment.Escape => RunStartPhase.Escape,
                _ => RunStartPhase.Performance
            };
            return new RunStartPoint(scenario.startDay, phase, DevScenario.PerformanceIndex(moment),
                phase == RunStartPhase.Night || phase == RunStartPhase.Escape ? "" : CampaignSnapshot.TightropeId);
        }

        static bool TransitionBusy() => SpaceLinkDirector.Instance != null && SpaceLinkDirector.Instance.IsTransitioning
            || CommonUiSceneLoader.IsLoading || SceneCurtainTransition.IsActive
            || PerformanceRewards.Instance != null && PerformanceRewards.Instance.TransitionPending;

        static int Order(DevScenarioMoment moment) => moment switch
        {
            DevScenarioMoment.Morning => 0, DevScenarioMoment.FirstPerformance => 1,
            DevScenarioMoment.Between => 2, DevScenarioMoment.SecondPerformance => 3,
            DevScenarioMoment.Night => 4, _ => 5
        };

        static int Position(int day, DevScenarioMoment moment) => day * 10 + Order(moment);

        int NextStep(DevScenario scenario, CampaignSnapshot state)
        {
            int current = state.Day * 10 + (state.Phase switch
            {
                CampaignPhase.Performance => state.PerformanceIndex == 0 ? 1 : 3,
                CampaignPhase.Night => 4,
                CampaignPhase.Escape => 5,
                _ => state.Rest == RestKind.Morning ? 0 : 2
            });
            for (int i = 0; i < scenario.steps.Count; i++)
            {
                if (done[i]) continue;
                var step = scenario.steps[i];
                if (Position(step.day, step.moment) < current) return -2;
                if (step.day == state.Day && DevScenario.Matches(state, step.moment)) return i;
            }
            return -1;
        }

        IEnumerator AutoAdvance(DevScenario scenario, CampaignSnapshot state)
        {
            var run = CampaignRun.Instance;
            switch (state.Phase)
            {
                case CampaignPhase.Performance:
                    var actors = new List<DevScenarioActor>();
                    foreach (var player in NetworkPlayer.All)
                        if (player != null && player.IsSpawned && player.Slot != NetworkPlayer.NoSlot)
                            actors.Add(new DevScenarioActor { slot = player.Slot, outcome = DevActorOutcome.Finished });
                    if (actors.Count == 0) { error = "공연에 참가할 캐릭터가 없습니다."; break; }
                    yield return Settle(actors);
                    break;
                case CampaignPhase.RestTime:
                    if (!run.DebugAdvanceRestToPerformance()) error = "다음 공연으로 이동하지 못했습니다.";
                    break;
                case CampaignPhase.Night:
                    var rewards = PerformanceRewards.Instance;
                    if (rewards == null || rewards.State == null || rewards.State.Generation != state.Generation)
                    { error = "팀 공연 포인트 상태를 찾지 못했습니다."; break; }
                    if (scenario.autoFillSurvivalGoal && state.Day == state.SurvivalDeadlineDay && state.Day <= scenario.autoFillThroughDay)
                    {
                        long needed = Math.Max(0, state.SurvivalGoal - state.SurvivalCredit - state.SurvivalEarned(rewards.PerformancePoints));
                        if (needed > 0 && !rewards.TryDebugGrantPerformancePoints(needed))
                        { error = "생존 포인트를 채우지 못했습니다."; break; }
                    }
                    if (!run.DebugAdvanceNightToMorning()) error = "다음 날 아침으로 이동하지 못했습니다.";
                    break;
                case CampaignPhase.Escape:
                    error = "탈출로 결과 행동이 필요합니다. FinishEscape 행동을 추가하세요.";
                    break;
                default:
                    error = $"자동 진행할 수 없는 시간대: {state.Phase}";
                    break;
            }
        }

        IEnumerator Settle(IReadOnlyList<DevScenarioActor> actors)
        {
            float until = Time.realtimeSinceStartup + 15f;
            var rewards = PerformanceRewards.Instance;
            while ((rewards == null || rewards.State == null || rewards.State.Generation != CampaignRun.Instance.State.Generation)
                && Time.realtimeSinceStartup < until && !cancel)
            { yield return null; rewards = PerformanceRewards.Instance; }
            if (cancel) yield break;
            if (rewards == null) error = "공연 정산기를 찾지 못했습니다.";
            else if (!rewards.TryDebugSettleScenario(actors, out var reason)) error = reason;
        }

        IEnumerator Execute(DevScenarioStep step)
        {
            var run = CampaignRun.Instance;
            var player = FindSlot(step.actorSlot);
            switch (step.action)
            {
                case DevScenarioAction.Wait:
                    yield return WaitGame(step.waitSeconds);
                    break;
                case DevScenarioAction.Drive:
                    if (player == null || player != NetworkPlayer.Local) { error = "입력 이동은 이 에디터의 로컬 단원만 수행할 수 있습니다."; break; }
                    yield return Drive(player, step);
                    break;
                case DevScenarioAction.TeleportCheckpoint:
                    if (player == null || !player.IsServer) { error = "이동할 단원이 호스트에 없습니다."; break; }
                    DevCheats.CollectTeleportPoints(player, points);
                    DevCheats.TeleportPoint? point = null;
                    foreach (var candidate in points) if (candidate.Order == step.checkpointOrder) { point = candidate; break; }
                    if (!point.HasValue) { error = $"{step.checkpointOrder + 1}번 체크포인트를 찾지 못했습니다."; break; }
                    var pose = DevCheats.PoseForTarget(point.Value, player);
                    if (!pose.ok || !player.ServerDevTeleport(pose.pose.position, pose.pose.rotation)) error = "체크포인트 이동 실패";
                    break;
                case DevScenarioAction.SetPerformanceOutcomes:
                    yield return Settle(step.actors);
                    break;
                case DevScenarioAction.StartPursuit:
                    var director = PursuitDirector.Current;
                    if (director == null || !director.DebugSetStage(step.pursuitStage)) error = "대기실 추격을 시작하지 못했습니다.";
                    break;
                case DevScenarioAction.CapturePlayer:
                    yield return Capture(run, step, player);
                    break;
                case DevScenarioAction.GrantPerformancePoints:
                    if (step.points <= 0 || PerformanceRewards.Instance == null || !PerformanceRewards.Instance.TryDebugGrantPerformancePoints(step.points))
                        error = "팀 공연 포인트 지급 실패";
                    break;
                case DevScenarioAction.OpenEscapeExit:
                    yield return OpenEscapeExit();
                    break;
                case DevScenarioAction.OpenEscapePassage:
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    var exploration = ExplorationState.Instance;
                    exploration?.RequestDebugOpen(StructureAKeyRoute.EscapeDoor);
                    if (exploration == null || !exploration.IsOpen(StructureAKeyRoute.EscapeDoor)) error = "대기실 탈출 통로 개방 실패";
#else
                    error = "탈출 통로 개방은 개발 빌드에서 지원합니다.";
#endif
                    break;
                case DevScenarioAction.EnterEscape:
                    yield return GatherAndDepart(run);
                    break;
                case DevScenarioAction.MoveCrewToEscapeFinish:
                    var route = EscapeCampaignContent.Current;
                    if (route == null || !route.TryDevPlaceCrewAtArrival()) { error = "갈대밭 도착 구역에 단원을 보낼 수 없습니다. 마지막 문과 탈출로 준비 상태를 확인하세요."; break; }
                    yield return WaitForPhase(run, CampaignPhase.Ending, "갈대밭 도착이 엔딩으로 이어지지 않았습니다.");
                    break;
                case DevScenarioAction.FinishEscape:
                    if (!run.EndEscape(step.escapeSuccess)) error = "탈출 결과를 적용하지 못했습니다.";
                    break;
            }
        }

        IEnumerator Capture(CampaignRun run, DevScenarioStep step, NetworkPlayer player)
        {
            var chase = PursuitDirector.Current;
            if (player == null || chase == null)
            { error = "추격 포획을 시작할 단원 또는 추격자가 없습니다."; yield break; }

            int generation = run.State.Generation;
            bool InCaptureMoment() => run != null && run.State.Generation == generation
                && run.State.Day == step.day && DevScenario.Matches(run.State, step.moment);

            float remaining = 10f;
            bool captured = false;
            while (!cancel && InCaptureMoment() && remaining > 0f)
            {
                if (!IsPaused)
                {
                    captured = chase != null && chase.DebugCapturePlayer(player);
                    if (captured) break;
                    remaining -= Time.unscaledDeltaTime;
                }
                yield return null;
            }
            if (cancel) yield break;
            if (!captured)
            { error = "추격 포획을 시작하지 못했습니다. 호스트 단원과 활성 추격자가 필요합니다."; yield break; }

            remaining = 30f;
            while (!cancel && InCaptureMoment() && player != null && player.State == PlayerState.Normal && remaining > 0f)
            {
                if (!IsPaused) remaining -= Time.unscaledDeltaTime;
                yield return null;
            }
            // All-caught can immediately enter the next scene and restore the avatar to Normal.
            if (!cancel && InCaptureMoment() && (player == null || player.State == PlayerState.Normal))
                error = "포획 연출이 시간 안에 끝나지 않았습니다.";
        }

        IEnumerator OpenEscapeExit()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            bool placedAtStart = false;
            while (!cancel && Time.realtimeSinceStartupAsDouble < deadline)
            {
                if (!IsPaused && EscapeCampaignContent.Current is { } route)
                {
                    if (route.DevOpenExit(out _, resolveFinale: true)) yield break;
                    if (!placedAtStart && EscapeRouteTimer.Current is { HasStarted: false })
                        placedAtStart = route.TryDevPlaceCrewAtRouteStart();
                }
                yield return null;
            }
            if (!cancel) error = "탈출로 마지막 문을 열지 못했습니다.";
        }

        IEnumerator GatherAndDepart(CampaignRun run)
        {
            var entrance = EscapeEntrance.Current;
            if (entrance == null || !entrance.TryDevGatherCrew())
            { error = "탈출 집결 실패. 대기실 통로 개방, 살아 있는 단원, 가이드 완료 상태를 확인하세요."; yield break; }
            yield return WaitForPhase(run, CampaignPhase.Escape, "전원 집결이 확인되지 않아 탈출로로 넘어가지 못했습니다.");
        }

        IEnumerator WaitForPhase(CampaignRun run, CampaignPhase phase, string failure)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            while (!cancel && run != null && run.State.Phase != phase && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            if (!cancel && (run == null || run.State.Phase != phase)) error = failure;
        }

        static NetworkPlayer FindSlot(int slot)
        {
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned && player.Slot == slot) return player;
            return null;
        }

        IEnumerator WaitGame(float seconds)
        {
            float left = Mathf.Max(0f, seconds);
            while (left > 0f && !cancel)
            {
                if (!IsPaused) left -= Time.deltaTime;
                yield return null;
            }
        }

        IEnumerator Drive(NetworkPlayer player, DevScenarioStep step)
        {
            var input = player.GetComponent<PlayerInputReader>();
            if (input == null || !input.isActiveAndEnabled)
            { error = "로컬 단원의 입력을 사용할 수 없습니다."; yield break; }
            float left = Mathf.Max(0f, step.driveSeconds);
            bool first = true;
            input.ClearPendingInput();
            input.DevScenarioInput = () =>
            {
                if (IsPaused || cancel) return default;
                var frame = new PlayerInputFrame { Move = step.forward, Posture = step.side,
                    SprintHeld = step.sprint, ActionPressed = first && step.jumpAtStart,
                    InteractTapped = first && step.interactAtStart, UseDevicePressed = first && step.useDeviceAtStart };
                first = false;
                left -= Time.deltaTime;
                return frame;
            };
            float idle = 0f;
            float lastLeft = left;
            try
            {
                while (left > 0f && !cancel && player != null && player.State == PlayerState.Normal)
                {
                    if (!IsPaused && Time.timeScale > 0f)
                    {
                        idle = left < lastLeft ? 0f : idle + Time.unscaledDeltaTime;
                        if (idle > 15f) { error = "조작이 잠겨서 이동을 시작하지 못했습니다."; break; }
                    }
                    lastLeft = left;
                    yield return null;
                }
            }
            finally
            {
                if (input != null)
                {
                    input.DevScenarioInput = null;
                    input.ClearPendingInput();
                }
            }
            if (!cancel && (player == null || player.State != PlayerState.Normal)) error = "이동 중 단원이 사망/리타이어했습니다. 시나리오를 확인하세요.";
        }
    }
}

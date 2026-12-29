using System;
using System.Collections.Generic;
using CurtainCall.Campaign;
using UnityEngine;

namespace CurtainCall.Dev
{
    public enum DevScenarioMoment { FirstPerformance, Morning, SecondPerformance, Between, Night, Escape }
    public enum DevScenarioAction
    {
        Wait, Drive, TeleportCheckpoint, SetPerformanceOutcomes, StartPursuit, CapturePlayer,
        GrantPerformancePoints, OpenEscapeExit, EnterEscape, FinishEscape, OpenEscapePassage, MoveCrewToEscapeFinish
    }
    public enum DevActorOutcome { Unchanged, Finished, InjuredFinished, Injured, Fallen }

    [Serializable]
    public sealed class DevScenarioActor
    {
        [Range(0, 3)] public int slot;
        public DevActorOutcome outcome = DevActorOutcome.Finished;
        [Range(0, 3)] public int injuryCount;
    }

    [Serializable]
    public sealed class DevScenarioStep
    {
        [Min(1)] public int day = 1;
        public DevScenarioMoment moment;
        public DevScenarioAction action;
        [Tooltip("이 단계에 도착한 뒤 기다릴 시간. 재생 속도를 따릅니다.")]
        [Min(0)] public float waitSeconds = 1f;
        [Range(0, 3)] public int actorSlot;
        [Tooltip("입력 이동 시간(초). 코스의 실제 조작 규칙을 통과합니다.")]
        [Min(0)] public float driveSeconds = 2f;
        [Range(-1, 1)] public float forward = 1f;
        [Range(-1, 1)] public float side;
        public bool sprint;
        public bool jumpAtStart;
        public bool interactAtStart;
        public bool useDeviceAtStart;
        [Min(0)] public int checkpointOrder;
        [Min(0)] public long points;
        [Range(0, 3)] public int pursuitStage;
        public bool escapeSuccess = true;
        public List<DevScenarioActor> actors = new() { new DevScenarioActor() };
    }

    /// <summary>기획자가 편집하는 순서형 개발 시나리오. 비어 있는 시간대는 성공 공연/쉬는 시간/목표 통과로 자동 진행한다.</summary>
    [CreateAssetMenu(menuName = "CurtainCall/Dev/연속 플레이 시나리오", fileName = "DevScenario")]
    public sealed class DevScenario : ScriptableObject
    {
        [Min(1)] public int startDay = 1;
        public DevScenarioMoment startMoment = DevScenarioMoment.FirstPerformance;
        [Min(1)] public int endDay = 3;
        public DevScenarioMoment endMoment = DevScenarioMoment.Morning;
        [Tooltip("엔딩까지 실행. 종료 조건이 없으면 32일차에서 멈춥니다.")]
        public bool untilEnding;
        [Tooltip("기본 밤은 점검 목표를 채워 다음 날로 진행합니다. 끄면 실제 획득 포인트만 사용합니다.")]
        public bool autoFillSurvivalGoal = true;
        [Tooltip("이 날짜 밤까지 마감일의 부족한 포인트를 채웁니다.")]
        [Min(1)] public int autoFillThroughDay = RunStartPoint.MaxDebugDay;
        [Tooltip("새 시간대가 시작되면 화면을 관찰할 시간(게임 시간 초). 0이면 즉시 다음 행동.")]
        [Min(0)] public float scenePauseSeconds = 2f;
        [Tooltip("각 시간대의 행동을 위에서 아래로 실행합니다. 같은 날짜·시점의 동작은 순서대로 실행합니다.")]
        public List<DevScenarioStep> steps = new();

        public static CampaignPhase Phase(DevScenarioMoment moment) => moment switch
        {
            DevScenarioMoment.FirstPerformance or DevScenarioMoment.SecondPerformance => CampaignPhase.Performance,
            DevScenarioMoment.Night => CampaignPhase.Night,
            DevScenarioMoment.Escape => CampaignPhase.Escape,
            _ => CampaignPhase.RestTime
        };

        public static int PerformanceIndex(DevScenarioMoment moment) => moment is DevScenarioMoment.SecondPerformance or DevScenarioMoment.Between ? 1 : 0;
        static int Order(DevScenarioMoment moment) => moment switch
        {
            DevScenarioMoment.Morning => 0,
            DevScenarioMoment.FirstPerformance => 1,
            DevScenarioMoment.Between => 2,
            DevScenarioMoment.SecondPerformance => 3,
            DevScenarioMoment.Night => 4,
            _ => 5
        };

        public static bool Matches(CampaignSnapshot state, DevScenarioMoment moment)
        {
            if (state.Phase != Phase(moment)) return false;
            return moment switch
            {
                DevScenarioMoment.FirstPerformance or DevScenarioMoment.SecondPerformance => state.PerformanceIndex == PerformanceIndex(moment),
                DevScenarioMoment.Morning => state.Rest == RestKind.Morning,
                DevScenarioMoment.Between => state.Rest is RestKind.Between or RestKind.Guide,
                _ => true
            };
        }

        public bool Validate(out string message)
        {
            message = "";
            if (startDay < 1 || startDay > RunStartPoint.MaxDebugDay
                || !untilEnding && (endDay < startDay || endDay > RunStartPoint.MaxDebugDay))
                message = "시작/종료 일차는 1~32일 범위에서 순서대로 지정하세요.";
            else if (startDay == 1 && startMoment == DevScenarioMoment.Morning)
                message = "1일차에는 아침 쉬는 시간이 없습니다.";
            else if (!untilEnding && endDay == startDay && Order(endMoment) < Order(startMoment))
                message = "종료 시점은 시작 시점보다 뒤여야 합니다.";
            else for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                if (step == null || step.day < startDay || step.day > (untilEnding ? RunStartPoint.MaxDebugDay : endDay))
                { message = $"{i + 1}번 행동의 날짜가 실행 범위를 벗어났습니다."; break; }
                if (step.day == startDay && Order(step.moment) < Order(startMoment)
                    || !untilEnding && step.day == endDay && Order(step.moment) > Order(endMoment))
                { message = $"{i + 1}번 행동이 시작/종료 시점 밖에 있습니다."; break; }
                if (step.action == DevScenarioAction.SetPerformanceOutcomes && Phase(step.moment) != CampaignPhase.Performance)
                { message = $"{i + 1}번 공연 결과는 공연 시간대에만 사용할 수 있습니다."; break; }
                if (step.action == DevScenarioAction.SetPerformanceOutcomes)
                {
                    var slots = new HashSet<int>();
                    if (step.actors == null || step.actors.Count == 0)
                    { message = $"{i + 1}번 공연 결과에 단원을 추가하세요."; break; }
                    foreach (var actor in step.actors)
                    {
                        if (actor == null || actor.slot is < 0 or > 3 || !slots.Add(actor.slot)
                            || (actor.outcome is DevActorOutcome.Injured or DevActorOutcome.InjuredFinished) && actor.injuryCount < 1)
                        { message = $"{i + 1}번 공연 결과의 단원 자리/부상 수를 확인하세요."; break; }
                    }
                    if (message.Length > 0) break;
                }
                if ((step.action is DevScenarioAction.StartPursuit or DevScenarioAction.CapturePlayer)
                    && Phase(step.moment) is not (CampaignPhase.RestTime or CampaignPhase.Night))
                { message = $"{i + 1}번 추격은 대기실 시간대에만 사용할 수 있습니다."; break; }
                if ((step.action is DevScenarioAction.EnterEscape or DevScenarioAction.OpenEscapePassage)
                    && Phase(step.moment) is not (CampaignPhase.RestTime or CampaignPhase.Night))
                { message = $"{i + 1}번 통로 개방·집결은 쉬는 시간/밤에만 사용할 수 있습니다."; break; }
                if ((step.action is DevScenarioAction.FinishEscape or DevScenarioAction.OpenEscapeExit or DevScenarioAction.MoveCrewToEscapeFinish)
                    && step.moment != DevScenarioMoment.Escape)
                { message = $"{i + 1}번 동작은 탈출로 시간대에만 사용할 수 있습니다."; break; }
            }
            return message.Length == 0;
        }
    }
}

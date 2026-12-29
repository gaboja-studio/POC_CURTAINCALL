using System.Collections;
using CurtainCall.Campaign;
using CurtainCall.Network.Session;
using CurtainCall.Reward;
using UnityEngine;

namespace CurtainCall.Dev
{
    public sealed partial class DevCheatPanel
    {
        bool scenarioRunning;
        int scenarioDeadline = 2;
        bool scenarioPass = true;

        void DrawSurvivalCheats()
        {
            var run = CampaignRun.Instance;
            var rewards = PerformanceRewards.Instance;
            var state = run != null ? run.State : default;
            long points = rewards != null && rewards.State != null && rewards.State.Generation == state.Generation
                ? rewards.PerformancePoints : 0;
            long earned = state.SurvivalEarned(points);
            long required = System.Math.Max(0, state.SurvivalGoal - state.SurvivalCredit);
            GUILayout.Label("1인 생존 주기 · 실제 런 판정", heading);
            GUILayout.Label($"{state.Day}일차 · 기한 {state.SurvivalDeadlineDay}일 · 이번 구간 {earned}/{required}점 (팀 누적 {points}점)", label);
            GUILayout.Label("통과: 기한 다음 아침에 +2일 · 새 일정표 해금 / 미달: 생존 목표 실패 엔딩", label);

            bool host = run != null && run.HasAuthority && rewards != null && rewards.HasAuthority;
            bool night = host && state.Phase == CampaignPhase.Night && !scenarioRunning;
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && night;
            if (GUILayout.Button($"목표까지 공연 포인트 채우기 (+{System.Math.Max(0, required - earned)}점)", button))
            {
                long needed = System.Math.Max(0, required - earned);
                Status = needed == 0 ? "이미 이번 구간 목표를 채웠습니다."
                    : rewards.TryDebugGrantPerformancePoints(needed) ? $"팀 공연 포인트 +{needed}점" : "공연 포인트 지급 실패 · 호스트와 세대를 확인하세요.";
            }
            if (GUILayout.Button("지금 밤 → 다음 아침 생존 점검", button))
            {
                bool passed = earned >= required;
                Status = run.DebugAdvanceNightToMorning()
                    ? passed ? $"통과 · {run.State.SurvivalDeadlineDay}일까지 연장 · 일정표 확인" : "미달 · 생존 목표 실패 엔딩"
                    : "밤 시간대의 호스트에서만 사용할 수 있습니다.";
                if (run.State.Phase == CampaignPhase.Ending && IsOpen) Toggle();
            }
            GUI.enabled = enabled;
            GUILayout.Space(6);
            GUILayout.Label("1인 시나리오 · 새 런에서 자동 점검", heading);
            GUILayout.Label("캐릭터 1명으로 LAN 호스트를 열고 해당 밤을 시작합니다. 포인트를 채운 뒤 다음 아침까지 자동 진행합니다.", label);
            bool canStart = !scenarioRunning && (DevStartLauncher.Instance == null || !DevStartLauncher.Instance.IsBusy)
                && (NetworkSessionManager.Instance == null || NetworkSessionManager.Instance.ConnectionState == SessionConnectionState.Offline
                    || NetworkSessionManager.Instance.IsHost);
            GUI.enabled = enabled && canStart;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("2일차 통과 → 3일차", button)) StartSurvivalCase(2, true);
            if (GUILayout.Button("2일차 미달 → 엔딩", button)) StartSurvivalCase(2, false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("4일차 통과 → 5일차", button)) StartSurvivalCase(4, true);
            if (GUILayout.Button("4일차 미달 → 엔딩", button)) StartSurvivalCase(4, false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("−2일", button)) scenarioDeadline = Mathf.Max(2, scenarioDeadline - 2);
            GUILayout.Label($"{scenarioDeadline}일차 점검", label);
            if (GUILayout.Button("+2일", button)) scenarioDeadline = Mathf.Min(RunStartPoint.MaxDebugDay, scenarioDeadline + 2);
            GUILayout.EndHorizontal();
            scenarioPass = GUILayout.Toggle(scenarioPass, " 목표 통과 (해제하면 1점 부족)", toggle);
            if (GUILayout.Button("선택한 시나리오 시작", button)) StartSurvivalCase(scenarioDeadline, scenarioPass);
            GUI.enabled = enabled;
            if (scenarioRunning) GUILayout.Label("시나리오 실행 중 · 씬과 보상 상태를 기다립니다…", label);
        }

        void StartSurvivalCase(int deadline, bool pass)
        {
            if (scenarioRunning || deadline < 2 || deadline > RunStartPoint.MaxDebugDay || deadline % 2 != 0) return;
            StartCoroutine(RunSurvivalCase(deadline, pass));
        }

        IEnumerator RunSurvivalCase(int deadline, bool pass)
        {
            scenarioRunning = true;
            var launcher = DevStartLauncher.EnsureExists();
            if (launcher == null || !launcher.TryLaunch(new RunStartPoint(deadline, RunStartPhase.Night, 0, "")))
            {
                Status = launcher != null ? launcher.Status : "Dev 모드를 켜 주세요.";
                scenarioRunning = false;
                yield break;
            }
            if (IsOpen) Toggle();
            while (launcher.IsBusy) yield return null;
            if (!launcher.LastLaunchSucceeded)
            {
                Status = launcher.Status;
                scenarioRunning = false;
                yield break;
            }
            var run = CampaignRun.Instance;
            float until = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < until && (run == null || PerformanceRewards.Instance?.State == null
                || PerformanceRewards.Instance.State.Generation != run.State.Generation)) yield return null;
            var rewards = PerformanceRewards.Instance;
            if (run == null || rewards?.State == null || rewards.State.Generation != run.State.Generation
                || run.State.Phase != CampaignPhase.Night || !rewards.HasAuthority)
            {
                Status = "생존 시나리오 중단 · 밤/보상 상태가 준비되지 않았습니다.";
                scenarioRunning = false;
                yield break;
            }
            var state = run.State;
            long required = System.Math.Max(0, state.SurvivalGoal - state.SurvivalCredit);
            long target = pass ? required : System.Math.Max(0, required - 1);
            long earned = state.SurvivalEarned(rewards.PerformancePoints);
            long grant = System.Math.Max(0, target - earned);
            if (grant > 0 && !rewards.TryDebugGrantPerformancePoints(grant))
            {
                Status = "생존 시나리오 중단 · 공연 포인트 지급 실패.";
                scenarioRunning = false;
                yield break;
            }
            if (!run.DebugAdvanceNightToMorning())
                Status = "생존 시나리오 중단 · 밤→아침 전환 실패.";
            else if (pass && run.State.Phase == CampaignPhase.RestTime && run.State.SurvivalDeadlineDay == deadline + 2)
                Status = $"{deadline}일차 통과 · {run.State.Day}일차 아침 · {run.State.SurvivalDeadlineDay}일까지 일정표 해금";
            else if (!pass && run.State.Phase == CampaignPhase.Ending && run.State.LastEnd == RunEndReason.PerformanceQuotaMissed)
                Status = $"{deadline}일차 1점 미달 · 생존 목표 실패 엔딩";
            else Status = "시나리오 결과가 예상과 다릅니다. 현재 런 상태를 확인하세요.";
            scenarioRunning = false;
        }
    }
}

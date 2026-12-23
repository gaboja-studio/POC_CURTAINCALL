using CurtainCall.Campaign;
using CurtainCall.Network.PlayerSync;
using UnityEngine;

namespace CurtainCall.Survival
{
    /// <summary>
    /// 런 진행(<see cref="CampaignRun.StepChanged"/>)을 받아 호스트에서 부상·생존 규칙을 적용한다. 연결 약속: 통합 meta 2026-10-14 (2).
    /// - 쉬는 시간·밤 정비 시작: 사망자를 외팔 상태로 부활(<see cref="NetworkPlayer.ServerReviveAllDead"/>). 생존자는 부상 그대로, 도착 완료자는 보통 상태로.
    /// - 쉬는 시간 만료: <see cref="RestTimeoutCatch"/>로 무대 입구 밖 인원을 잡힘 처리한다(추격자 구현 전 임시, 교체 가능).
    /// - 공연 시작: 쉬는 시간에 잡혀 사망한 사람을 외팔 상태로 부활해 출연시킨다(보상 박탈 없음, 2026-10-28).
    /// - 새 세대 도입(세대 2+): 모두 온전한 몸(<see cref="NetworkPlayer.ServerRestoreEveryone"/>).
    /// - 지금 장소(<see cref="SurvivalRules.ServerPlace"/>)의 기본값도 시간대로 맞춘다(공연 = 공연, 쉬는 시간·밤 = 탐색, 탈출 = 탈출로). 공간 연결(032)이 더 자세히 정해도 된다.
    /// 대기실로 옮기는 일은 공간 연결(032)이 한다. 게임을 시작하면 스스로 만들어져 씬이 바뀌어도 남는다.
    /// </summary>
    public sealed class InjuryRevival : MonoBehaviour
    {
        CampaignRun hooked;
        CampaignSnapshot previousStep;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var go = new GameObject(nameof(InjuryRevival));
            DontDestroyOnLoad(go);
            go.AddComponent<InjuryRevival>();
        }

        /// <summary>
        /// 호스트: 시간대 시작 규칙을 적용한다. 런 진행이 알릴 때 자동으로 부르며, 테스트 씬에서 시간대 시작을 흉내 낼 때도 쓴다.
        /// </summary>
        public static void ServerApplyStep(CampaignSnapshot step) => ApplyStep(step, false, false);

        static void ApplyStep(CampaignSnapshot step, bool recoveredAfterSettlement, bool preparePerformance)
        {
            switch (step.Phase)
            {
                case CampaignPhase.Performance:
                    SurvivalRules.ServerPlace = SurvivalPlace.Performance;
                    if (preparePerformance) { NetworkPlayer.ServerRestoreEveryone(); break; }
                    // 런 포기도 실패 엔딩 → 새 세대 1일차 아침(IsFirstMorningAfterEnding)에서 몸을 복구한다.
                    // 공연 사망자는 이미 쉬는 시간·밤 정비에 부활했으므로 여기 남은 사망자는 쉬는 시간에 잡혀 죽은 사람이다.
                    int caught = NetworkPlayer.ServerReviveAllDead();
                    if (caught > 0) Debug.Log($"[Survival] {CampaignRun.Describe(step)} 시작: 잡혀 사망한 {caught}명 외팔 상태로 부활 출연");
                    break;
                case CampaignPhase.RestTime:
                case CampaignPhase.Night:
                    SurvivalRules.ServerPlace = SurvivalPlace.Exploration;
                    if (recoveredAfterSettlement) { NetworkPlayer.ServerRestoreEveryone(); break; }
                    if (step.IsFirstMorningAfterEnding)
                        NetworkPlayer.ServerRestoreEveryone();
                    // 밤 추격으로 리타이어한 사람은 수면 연출이 끝난 다음 날 아침 대기실에서 복귀한다.
                    if (step.Phase == CampaignPhase.RestTime && step.Rest == RestKind.Morning)
                        foreach (var player in NetworkPlayer.All)
                            if (player != null && player.IsSpawned && player.State == PlayerState.Retired
                                && player.LastDeathOrigin == NetworkPlayer.DeathOrigin.Pursuit) player.ServerReleaseFromPursuit(true);
                    int revived = NetworkPlayer.ServerReviveAllDead();
                    if (revived > 0) Debug.Log($"[Survival] {CampaignRun.Describe(step)} 시작: 사망자 {revived}명 외팔 상태로 부활");
                    // 도착 완료는 공연 안의 상태다. 대기실 안내·상호작용은 보통 상태만 받으므로 완주자도 함께 되돌린다.
                    foreach (var player in NetworkPlayer.All)
                        if (player.State == PlayerState.Arrived) player.ServerSetState(PlayerState.Normal);
                    break;
                case CampaignPhase.Escape:
                    SurvivalRules.ServerPlace = SurvivalPlace.EscapeRoute;
                    break;
                case CampaignPhase.Intro when step.IsGenerationChangeIntro:
                    NetworkPlayer.ServerRestoreEveryone();
                    Debug.Log($"[Survival] 세대 {step.Generation} 도입: 모두 온전한 몸으로");
                    break;
            }
        }

        void Update()
        {
            var run = CampaignRun.Instance;
            if (run == hooked) return;
            Unhook();
            hooked = run;
            if (hooked == null) return;
            previousStep = hooked.State;
            hooked.StepChanged += HandleStep;
            hooked.RestExpired += HandleRestExpired;
        }

        void OnDestroy() => Unhook();

        void Unhook()
        {
            if (hooked != null)
            {
                hooked.StepChanged -= HandleStep;
                hooked.RestExpired -= HandleRestExpired;
            }
            hooked = null;
        }

        void HandleStep(CampaignSnapshot step)
        {
            bool performanceFinished = previousStep.Phase == CampaignPhase.Performance && previousStep.Generation == step.Generation;
            previousStep = step;
            if (hooked != null && hooked.HasAuthority)
                ApplyStep(step, recoveredAfterSettlement: performanceFinished, preparePerformance: step.Phase == CampaignPhase.Performance);
        }

        // 공연으로 넘어가기 전(아직 탐색 장소)에 잡힘을 정한다.
        void HandleRestExpired(CampaignSnapshot step)
        {
            if (hooked != null && hooked.HasAuthority && step.Timer != RestTimerState.Pursuit) RestTimeoutCatch.ServerHandleExpired(step);
        }
    }
}

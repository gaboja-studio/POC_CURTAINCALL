using CurtainCall.Campaign;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CurtainCall.WaitingRoom
{
    /// <summary>
    /// 대기실 안내 3종(2026-11-30 M3 피드백, 사용자: 문구는 작업노트에서 직접 고친다).
    /// - 공연 난이도: 2단계 이상이 처음 열리면, 스케줄표에서 단계를 고를 수 있다고 알린다(런마다 1회).
    /// - 부상 치료 위치: 팔·다리를 잃은 채 대기실에 있고 예약이 없으면, 치료 받는 곳을 다시 알린다(하루 1회).
    ///   (카메라 안내를 놓치면 치료 위치를 모르는 문제)
    /// - 예약 후 승강기: 신체 복구를 예약하면 예약 완료 알림이 사라진 뒤, 승강기에서 무엇을 하는지 알린다(예약마다 1회).
    /// 모두 왼쪽 가이드. 쉬는 시간·밤 정비, 내 캐릭터가 살아 있고 스케줄표·연출로 화면이 막히지 않은 때만 띄운다.
    /// 문구: 대기실 문구 파일 `guide.difficulty.*`, `guide.injury-treatment.*`, `guide.booked-lift.*`.
    /// </summary>
    public sealed class WaitingRoomServiceGuides : MonoBehaviour
    {
        public enum Kind { Difficulty, InjuryTreatment, BookedLift }

        static WaitingRoomServiceGuides instance;
        int difficultyGeneration = -1;
        (int generation, int day) injuryShown = (-1, -1);
        bool liftShownForBooking;
        float bookedAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject(nameof(WaitingRoomServiceGuides));
            DontDestroyOnLoad(go);
            instance = go.AddComponent<WaitingRoomServiceGuides>();
        }

        /// <summary>안내 문구(제목, 내용). 문구 파일에 같은 키가 있으면 그쪽을 쓴다.</summary>
        public static (string title, string body) Text(Kind kind) => kind switch
        {
            Kind.Difficulty => (WaitingRoomText.Get("guide.difficulty.title", "공연 난이도"),
                WaitingRoomText.Get("guide.difficulty.body", "새 난이도 단계가 열렸습니다. 스케줄표의 공연 카드에서 단계를 고를 수 있습니다. 단계가 높을수록 호응 상한과 완주 보너스가 커집니다.")),
            Kind.InjuryTreatment => (WaitingRoomText.Get("guide.injury-treatment.title", "부상 치료"),
                WaitingRoomText.Get("guide.injury-treatment.body", "잃은 팔·다리는 상점 전화기의 서비스 탭에서 신체 복구를 예약한 뒤, 로비의 ⑧ 신체 복구 승강기에서 받을 수 있습니다.")),
            _ => (WaitingRoomText.Get("guide.booked-lift.title", "신체 복구 승강기"),
                WaitingRoomText.Get("guide.booked-lift.body", "예약한 신체 복구는 로비의 ⑧ 신체 복구 승강기에서 받습니다. 승강기 앞에서 F를 눌러 타면 복구를 받고 다시 돌아옵니다.")),
        };

        /// <summary>안내를 띄워도 되는 때(쉬는 시간·밤 정비, 대기실, 내 캐릭터 정상, 화면이 막히지 않음).</summary>
        static bool CanShow(out NetworkPlayer local)
        {
            local = NetworkPlayer.Local;
            var run = CampaignRun.Instance;
            return run != null && run.State.Phase is CampaignPhase.RestTime or CampaignPhase.Night
                && WaitingRoomScenes.IsWaitingRoom(SceneManager.GetActiveScene())
                && local != null && local.IsSpawned && local.State == PlayerState.Normal
                && !ScheduleScreenHold.IsHeld && !InputGate.IsBlocked && !WaitingRoomRehearsal.IsActive;
        }

        /// <summary>2단계 이상이 열린 공연이 있는가.</summary>
        public static bool HigherTierOpen(CampaignRun run) => run != null
            && (run.MaxSelectableTier(CampaignSnapshot.TightropeId) >= 2 || run.MaxSelectableTier(CampaignSnapshot.HumanCannonId) >= 2);

        bool Show(Kind kind)
        {
            var (title, body) = Text(kind);
            return WaitingRoomHudProfile.Emit(RoomNotice.Guide, transform, RehearsalGuide.Format(title, "F", "Space"),
                RehearsalGuide.Format(body, "F", "Space"), 10f) != null;
        }

        void Update()
        {
            var service = ExpertService.Instance;
            bool booked = service != null && service.Phase == ExpertRoomPhase.Booked && service.LocalIsBuyer;
            if (!booked) { liftShownForBooking = false; bookedAt = -1f; }
            else if (bookedAt < 0f) bookedAt = Time.unscaledTime;

            if (!CanShow(out var local)) return;
            var run = CampaignRun.Instance;
            int generation = run.State.Generation, day = run.State.Day;

            // 예약 후 승강기: 예약 완료 알림(가운데·오른쪽)이 지나간 뒤 한 번.
            if (booked && !liftShownForBooking && Time.unscaledTime - bookedAt > 2f && !WaitingRoomGuidePanel.IsVisible)
            {
                if (Show(Kind.BookedLift)) liftShownForBooking = true;
                return;
            }
            // 부상 치료 위치: 다쳤고 예약이 없고 서비스를 받을 수 있는 시간이면 하루 한 번.
            if (!booked && ExpertService.LocalLostLimbs > 0 && ExpertService.IsServiceTime && !ExpertService.IsLocalInTreatment
                && injuryShown != (generation, day) && !WaitingRoomTutorialPanel.IsVisible)
            {
                if (Show(Kind.InjuryTreatment)) injuryShown = (generation, day);
                return;
            }
            // 공연 난이도: 2단계가 처음 열렸을 때 런마다 한 번.
            if (difficultyGeneration != generation && HigherTierOpen(run) && !WaitingRoomTutorialPanel.IsVisible)
            {
                if (Show(Kind.Difficulty)) difficultyGeneration = generation;
            }
        }
    }
}

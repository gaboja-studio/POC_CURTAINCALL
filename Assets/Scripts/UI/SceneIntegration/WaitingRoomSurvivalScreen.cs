using CurtainCall.Campaign;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Reward;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CurtainCall.UI.SceneIntegration
{
    /// <summary>World-space display of the host's shared survival status and settled team points.</summary>
    public sealed class WaitingRoomSurvivalScreen : MonoBehaviour
    {
        public const string PrefabPath = "Prefabs/UIs/WaitingRoom/SurvivalScreen";
        [SerializeField] TMP_Text total, target, credit, earned, deadline;
        [SerializeField, Tooltip("임시 배치 위치입니다. 대기실 출발 위치 기준으로 앞·옆·높이를 조정합니다.")]
        Vector3 offsetFromStart = new(2.1f, 1.52f, 2.8f);

        int generation = -1;
        long revision = -1;
        int lastDeadline = -1, lastTeamSize = -1;
        long lastTarget = -1, lastCredit = -1, lastStart = -1;

        public static void Install(Scene waitingRoom)
        {
            var roots = waitingRoom.GetRootGameObjects();
            foreach (var root in roots)
                if (root.GetComponentInChildren<WaitingRoomSurvivalScreen>(true)) return;

            PlayerSpawnPoints spawn = null;
            foreach (var root in roots)
            {
                spawn = root.GetComponentInChildren<PlayerSpawnPoints>();
                if (spawn != null) break;
            }
            if (!spawn || !spawn.TryGetSlotPose(0, out var position, out var facing)) return;
            var prefab = Resources.Load<WaitingRoomSurvivalScreen>(PrefabPath);
            if (!prefab) return;
            // A manually placed instance takes precedence over this temporary position.
            var instance = Instantiate(prefab, spawn.transform);
            var rotation = Quaternion.Euler(0, facing.eulerAngles.y, 0);
            instance.transform.SetPositionAndRotation(position + rotation * prefab.offsetFromStart, rotation);
        }

        void OnEnable() => Refresh();
        void LateUpdate() => Refresh();

        void Refresh()
        {
            var campaign = CampaignRun.Instance;
            if (campaign == null || !campaign.State.IsRunning ||
                PerformanceRewards.Instance?.State is not { } rewards || rewards.Generation != campaign.State.Generation)
            {
                if (generation == 0) return;
                generation = 0;
                total.text = target.text = credit.text = earned.text = "—";
                deadline.text = "점수 확인 중";
                return;
            }

            var snapshot = campaign.State;
            if (generation == snapshot.Generation && revision == rewards.Revision && lastDeadline == snapshot.SurvivalDeadlineDay
                && lastTeamSize == snapshot.SurvivalTeamSize && lastTarget == snapshot.SurvivalGoal
                && lastCredit == snapshot.SurvivalCredit && lastStart == snapshot.SurvivalPointsAtStart) return;

            generation = snapshot.Generation;
            revision = rewards.Revision;
            lastDeadline = snapshot.SurvivalDeadlineDay;
            lastTeamSize = snapshot.SurvivalTeamSize;
            lastTarget = snapshot.SurvivalGoal;
            lastCredit = snapshot.SurvivalCredit;
            lastStart = snapshot.SurvivalPointsAtStart;
            total.text = $"{rewards.PerformancePoints:N0}점";
            bool hasCheckpoint = lastDeadline > 0;
            target.text = hasCheckpoint ? $"{lastTarget:N0}점" : "—";
            credit.text = hasCheckpoint ? $"+{lastCredit:N0}점" : "—";
            earned.text = hasCheckpoint ? $"{snapshot.SurvivalEarned(rewards.PerformancePoints):N0}점" : "—";
            deadline.text = hasCheckpoint
                ? $"{lastDeadline}일차까지  ·  단원 {lastTeamSize}명 기준"
                : "예정된 생존 점검 없음";
        }
    }
}

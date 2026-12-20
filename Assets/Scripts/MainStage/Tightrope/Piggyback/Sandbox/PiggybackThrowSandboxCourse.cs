using CurtainCall.Network.Session;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Tightrope.Sandbox
{
    /// <summary>
    /// 씬에 비활성으로 배치한 실제 외줄 코스 프리팹(TightropeCoursePrepared)을 테스트 모양으로 바꾼 뒤 켠다.
    /// 리허설(WaitingRoomRehearsal.BuildCourse)과 같은 연습 모드·외부 진행·공통 부품 연결을 쓴다. 테스트 전용.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class PiggybackThrowSandboxCourse : MonoBehaviour
    {
        [SerializeField] GameObject courseRoot;
        [Tooltip("공연 세팅 위에 덮어쓸 코스 모양(JSON 일부). 예: {\"laneCount\":3,\"laneEndDistances\":[40,6,40]}")]
        [SerializeField, TextArea(2, 8)] string shapeOverride = "{}";
        [Tooltip("트리거(해제) 봉 자리: 봉 줄, 봉 거리, 끊긴 줄, 끊긴 시작, 끊긴 끝.")]
        [SerializeField] Vector3[] relayPoleLaneDistanceTarget = new Vector3[0];
        [SerializeField] Vector2[] relayGapFromTo = new Vector2[0];

        TightropeCourse course;
        TightropeRun run;
        bool started;

        void Awake()
        {
            if (courseRoot == null) { Debug.LogError("[PiggybackThrowSandbox] 외줄 코스 프리팹이 연결되지 않았습니다.", this); return; }
            courseRoot.SetActive(false);
            course = courseRoot.GetComponent<TightropeCourse>();
            var shape = GameSettings.Tightrope.Course.Clone();
            JsonUtility.FromJsonOverwrite(shapeOverride, shape);
            course.ImportShape(shape.ToJson());
            course.SetLocked(true, "목마 던지기 테스트 배치");
            var shapeSync = courseRoot.GetComponent<CourseShapeSync>();
            if (shapeSync != null) shapeSync.enabled = false;
            run = courseRoot.GetComponent<TightropeRun>();
            run.SetExternallyManaged(true);
            run.SetPracticeMode(true);
            course.CompactPracticeLayout = true;
            if (courseRoot.GetComponent<RopeLaneJumpRules>() == null) courseRoot.AddComponent<RopeLaneJumpRules>();
            if (TightropeCatchSystem.Current == null) courseRoot.AddComponent<TightropeCatchSystem>();
            if (courseRoot.GetComponent<TightropeBalancePoseView>() == null) courseRoot.AddComponent<TightropeBalancePoseView>();
            courseRoot.SetActive(true);
            int count = Mathf.Min(relayPoleLaneDistanceTarget.Length, relayGapFromTo.Length);
            if (count > 0)
            {
                var relay = courseRoot.GetComponent<TightropeRelayGate>() ?? courseRoot.AddComponent<TightropeRelayGate>();
                var spots = new RelaySpot[count];
                for (int i = 0; i < count; i++)
                {
                    var pole = relayPoleLaneDistanceTarget[i];
                    spots[i] = new RelaySpot((int)pole.x, pole.y, (int)pole.z, relayGapFromTo[i].x, relayGapFromTo[i].y);
                }
                relay.UseSpots(spots);
            }
        }

        void Update()
        {
            UpdateRelayGaps();
            var session = NetworkSessionManager.Instance;
            if (started || run == null || session == null || !session.IsHost || session.GameState != GameSessionState.Playing) return;
            started = run.StartExternalPerformance();
        }

        // 리허설 트리거 그네와 같은 방식: 각 화면이 복제된 봉 점유 상태를 읽어 끊긴 구간을 막거나 연다.
        void UpdateRelayGaps()
        {
            if (course == null) return;
            var relay = course.GetComponent<TightropeRelayGate>();
            int count = Mathf.Min(relayPoleLaneDistanceTarget.Length, relayGapFromTo.Length);
            for (int i = 0; i < count; i++)
            {
                int lane = (int)relayPoleLaneDistanceTarget[i].z;
                var gap = relayGapFromTo[i];
                bool connected = relay != null && relay.IsLaneConnected(lane);
                bool blocked = course.IsSegmentBlocked(lane, (gap.x + gap.y) * .5f);
                if (connected && blocked) course.ClearBlockedSegments();
                else if (!connected && !blocked) course.BlockSegment(lane, gap.x, gap.y, false);
            }
        }
    }
}

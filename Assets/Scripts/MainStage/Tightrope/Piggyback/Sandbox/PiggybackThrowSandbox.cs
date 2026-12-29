using System.Collections.Generic;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.UI.SceneIntegration;
using UnityEngine;

namespace CurtainCall.Tightrope.Sandbox
{
    /// <summary>
    /// 목마 던지기 테스트 씬(Task-20261220-244) 공통 진행: 방을 열면 호스트가 바로 게임을 시작하고, 화면 오른쪽 위에 시나리오 안내와 최근 결과를 보여 준다.
    /// 실제 게임 흐름(일차·보상·추격)은 쓰지 않는 테스트 전용 부품이다.
    /// </summary>
    public sealed class PiggybackThrowSandbox : MonoBehaviour
    {
        [SerializeField] string title = "목마 던지기 테스트";
        [SerializeField, TextArea(2, 6)] string[] scenarios = new string[0];
        [Tooltip("호스트가 방을 열면 최소 인원 확인 뒤 바로 게임을 진행 상태로 바꾼다.")]
        [SerializeField] bool autoStartGame = true;
        [Tooltip("이 테스트 씬이 켜져 있는 동안만 최소 시작 인원을 낮춘다(세션 공식 요청 API, 전역 세팅은 바꾸지 않음). 1이면 혼자서도 시험할 수 있다.")]
        [SerializeField, Min(1)] int minimumStartPlayers = 1;
        System.IDisposable minimumRequest;
        NetworkSessionManager minimumSession;

        readonly Queue<string> results = new();
        static readonly List<string> scoreLines = new();
        PiggybackSystem subscribed;
        GUIStyle box, label, heading;
        bool collapsed;

        void Awake()
        {
            if (!TryGetComponent<InteractionSceneBinding>(out _)) gameObject.AddComponent<InteractionSceneBinding>();
            // 혼자 역할을 골라 시험하는 AI 동료(7/8/9). 기존 씬을 다시 구성하지 않아도 붙는다.
            if (GetComponent<PiggybackThrowSandboxBot>() == null) gameObject.AddComponent<PiggybackThrowSandboxBot>();
        }

        /// <summary>점수판 한 줄(불고리 등). 매 프레임 다시 넣는다.</summary>
        public static void ReportScore(string line) => scoreLines.Add(line);

        void Update()
        {
            var session = NetworkSessionManager.Instance;
            if (session != minimumSession)
            {
                minimumRequest?.Dispose();
                minimumSession = session;
                minimumRequest = session != null ? session.RequestMinimumStartPlayers(minimumStartPlayers) : null;
            }
            if (autoStartGame && session != null && session.IsHost && session.GameState == GameSessionState.Waiting && session.CanStartGame)
                session.StartGame();
            var system = PiggybackSystem.Current;
            if (system != subscribed)
            {
                if (subscribed != null) subscribed.LocalResult -= Remember;
                subscribed = system;
                if (subscribed != null) subscribed.LocalResult += Remember;
            }
            if (PiggybackThrowSandboxKeys.Pressed(PiggybackThrowSandboxKeys.Panel)) collapsed = !collapsed;
            if (session != null && session.IsHost) HostRecover(PiggybackThrowSandboxKeys.Pressed(PiggybackThrowSandboxKeys.HealAll));
            LocalRecover(PiggybackThrowSandboxKeys.Pressed(PiggybackThrowSandboxKeys.Respawn));
        }

        readonly Dictionary<ulong, float> downSince = new();
        PlayerState lastState = PlayerState.Normal;

        /// <summary>호스트: 쓰러진(추락·사망) 단원은 2초 뒤 지금 몸 상태 그대로 되살린다. N은 전원 치료.</summary>
        void HostRecover(bool healAll)
        {
            foreach (var player in NetworkPlayer.All)
            {
                if (player == null || !player.IsSpawned) continue;
                if (healAll) player.ServerRestoreAll();
                ulong id = player.OwnerClientId;
                if (player.State == PlayerState.Normal) { downSince.Remove(id); continue; }
                if (!downSince.TryGetValue(id, out float since)) { downSince[id] = Time.time; continue; }
                if (Time.time - since < 2f) continue;
                downSince.Remove(id);
                PiggybackSystem.Current?.ServerReleaseForInspection(id);
                TightropeHangSystem.Current?.ServerReleaseForInspection(id);
                var parts = player.LostParts;
                // 테스트에서는 사망(네 팔다리)도 한 번 되살리되 부상 기록은 유지한다(전부 잃었으면 치료).
                player.ServerRestoreCondition(CountParts(player) >= 4 ? BodyPart.None : parts);
            }
        }

        /// <summary>내 캐릭터: 되살아나면(또는 Y) 출발점으로 옮긴다.</summary>
        void LocalRecover(bool requested)
        {
            var local = NetworkPlayer.Local;
            if (local == null || !local.IsSpawned) return;
            bool revived = lastState != PlayerState.Normal && local.State == PlayerState.Normal;
            lastState = local.State;
            if (!revived && !requested) return;
            if (PiggybackSystem.Current != null && PiggybackSystem.Current.IsInStack(local)) return;
            if (!local.TryGetComponent(out PlayerMover mover)) return;
            PlayerSpawnPoints.GetPose(local.Slot, 1.5f, out var position, out var rotation);
            mover.SetStartPose(position + Vector3.up * .05f, rotation, true);
        }

        void OnDisable()
        {
            if (subscribed != null) subscribed.LocalResult -= Remember;
            subscribed = null;
            minimumRequest?.Dispose();
            minimumRequest = null;
            minimumSession = null;
        }

        void Remember(string result)
        {
            results.Enqueue($"{Time.time:0.0}s  {result}");
            while (results.Count > 6) results.Dequeue();
        }

        void OnGUI()
        {
            box ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, padding = new RectOffset(10, 10, 8, 8) };
            label ??= new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 13 };
            heading ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 15 };
            float width = Mathf.Min(430f, Screen.width * .4f);
            var area = new Rect(Screen.width - width - 10f, 10f, width, collapsed ? 34f : Screen.height * .7f);
            GUILayout.BeginArea(area, box);
            GUILayout.Label($"{title}  ({PiggybackThrowSandboxKeys.Label(PiggybackThrowSandboxKeys.Panel)} 접기)", heading);
            if (!collapsed)
            {
                for (int i = 0; i < scenarios.Length; i++) GUILayout.Label($"{i + 1}. {scenarios[i]}", label);
                GUILayout.Space(6);
                GUILayout.Label("조작: 목마 아래에서 F 짧게 = 위 사람들을 앞에 내려놓기 · F 길게 누르고 있기 = 힘 오르내림·궤적 표시, 떼기 = 던지기(화면 가운데) · 위에서 F 길게 = 내리기", label);
                GUILayout.Label($"테스트: 쓰러지면 2초 뒤 부상 유지한 채 출발점 · {PiggybackThrowSandboxKeys.Label(PiggybackThrowSandboxKeys.Respawn)} = 출발점"
                    + $" · {PiggybackThrowSandboxKeys.Label(PiggybackThrowSandboxKeys.HealAll)}(호스트) = 전원 치료", label);
                var local = NetworkPlayer.Local;
                var stack = PiggybackSystem.Current;
                if (local != null && stack != null)
                    GUILayout.Label($"내 상태: {(stack.IsInStack(local) ? $"목마 {stack.GetFloor(local)}층 / {stack.GetStackSize(local)}명" : "혼자")}"
                        + $" · 잃은 팔다리 {CountParts(local)}", label);
                foreach (var line in scoreLines) GUILayout.Label(line, label);
                if (results.Count > 0)
                {
                    GUILayout.Space(6);
                    GUILayout.Label("최근 결과", heading);
                    foreach (var result in results) GUILayout.Label(result, label);
                }
            }
            GUILayout.EndArea();
            if (Event.current.type == EventType.Repaint) scoreLines.Clear();
        }

        static int CountParts(NetworkPlayer player)
        {
            int count = 0;
            for (int bits = (int)player.LostParts; bits != 0; bits &= bits - 1) count++;
            return count;
        }
    }
}

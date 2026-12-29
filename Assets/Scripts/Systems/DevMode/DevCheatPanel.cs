using System.Collections.Generic;
using CurtainCall.Cameras;
using CurtainCall.Campaign;
using CurtainCall.EscapeRoute;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.Settings;
using CurtainCall.UI.SceneIntegration;
using UnityEngine.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CurtainCall.Dev
{
    /// <summary>
    /// Dev 모드 테스트 치트 창(F9, Task-089). 공연·탈출로에서 특정 지점으로 바로 이동하고, 추락 무시·되살리기·재시작을 쓴다.
    /// 이동·균형·신체 복구·체크포인트 부활은 체크한 대상 플레이어에게만 적용한다(Task-127, 다른 플레이어 선택은 호스트만).
    /// 씬 배치 불필요(<see cref="DevModeBadge"/>가 만든다). 창이 열려 있는 동안은 게임 입력을 막고 커서를 푼다.
    /// </summary>
    public sealed partial class DevCheatPanel : MonoBehaviour
    {
        public const string ShortcutLabel = "F9";
        const float RefreshInterval = .5f;
        const float NudgeForward = 3f;
        const float NudgeUp = 2f;

        public static DevCheatPanel Instance { get; private set; }
        public bool IsOpen { get; private set; }
        public string Status { get; private set; } = "";

        readonly List<DevCheats.TeleportPoint> points = new();
        readonly List<NetworkPlayer> roster = new();
        readonly Dictionary<string, bool> expanded = new();

        UIInputBlocker input;
        float nextRefresh;
        Vector2 scroll;
        float panelWidth = 560f, panelHeight = 660f;
        GUIStyle label, button, heading, toggle;

        public static DevCheatPanel EnsureExists()
        {
            if (Instance != null) return Instance;
            if (!DevMode.Enabled) return null;
            var go = new GameObject(nameof(DevCheatPanel));
            DontDestroyOnLoad(go);
            return go.AddComponent<DevCheatPanel>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            input = gameObject.AddComponent<UIInputBlocker>();
            input.BlockWhileActive = false;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void LateUpdate()
        {
            if (DevMode.Enabled) DevCheats.TrackCheckpoints();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (!DevMode.Enabled)
            {
                if (IsOpen) { IsOpen = false; input.SetOpen(false); }
                return;
            }
            if (keyboard == null) return;
            if (keyboard.f9Key.wasPressedThisFrame)
            {
                if (keyboard.shiftKey.isPressed) TogglePursuitInvulnerability();
                else Toggle();
            }
        }

        public void Toggle()
        {
            if (!DevMode.Enabled) return;
            IsOpen = !IsOpen;
            input.SetOpen(IsOpen);
            if (IsOpen) scroll = Vector2.zero;
            nextRefresh = 0f;
        }

        void Refresh()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + RefreshInterval;
            DevCheats.CollectTeleportPoints(NetworkPlayer.Local, points);

        }

        void Report(bool done, string success, string failure) => Status = done ? success : failure;

        bool Fold(string key, string title, bool initiallyOpen = false)
        {
            if (!expanded.TryGetValue(key, out bool open)) open = initiallyOpen;
            if (GUILayout.Button($"{(open ? "▼" : "▶")} {title}", button)) open = !open;
            expanded[key] = open;
            return open;
        }

        public bool TryLaunchPerformance(string trick, int difficulty)
        {
            var launcher = DevStartLauncher.EnsureExists();
            bool done = launcher != null && launcher.TryLaunch(new RunStartPoint(1, RunStartPhase.Performance, 0, trick, difficulty));
            Status = launcher != null ? launcher.Status : "Dev 모드를 켜 주세요.";
            if (done && IsOpen) Toggle(); // The launcher owns the input lock before releasing this panel's lock.
            return done;
        }

        void OnGUI()
        {
            if (!DevMode.Enabled || !IsOpen) return;
            if (Event.current.type == EventType.Layout) Refresh();
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            button ??= new GUIStyle(GUI.skin.button) { fontSize = 15, fixedHeight = 32, wordWrap = true };
            toggle ??= new GUIStyle(GUI.skin.toggle) { fontSize = 15, wordWrap = true };
            heading ??= new GUIStyle(label) { fontSize = 19, fontStyle = FontStyle.Bold };
            float width = Mathf.Clamp(panelWidth, Mathf.Min(500f, Screen.width - 20f), Screen.width - 20f);
            float height = Mathf.Clamp(panelHeight, Mathf.Min(360f, Screen.height - 60f), Screen.height - 60f);
            var bounds = new Rect(10, 44, width, height);
            var outerBounds = bounds;
            ResizePanel(outerBounds);
            var color = GUI.color;
            GUI.color = new Color(.14f, .12f, .20f, 1);
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            GUI.color = color;
            if (ShowsPursuitControls)
            {
                var director = CurtainCall.WaitingRoom.Pursuit.PursuitDirector.Current;
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && director != null && director.CanDebug;
                if (GUI.Button(new Rect(bounds.x, bounds.y, width, 48),
                    $"추격 무적: {(director != null && director.DebugInvulnerable ? "ON" : "OFF")} · 클릭 / Shift+F9", button))
                    TogglePursuitInvulnerability();
                GUI.enabled = enabled;
                bounds.y += 50;
                bounds.height -= 50;
            }
            GUILayout.BeginArea(bounds, GUI.skin.box);
            scroll.x = 0f;
            scroll = GUILayout.BeginScrollView(scroll, false, true, GUIStyle.none, GUI.skin.verticalScrollbar, GUI.skin.scrollView);
            GUILayout.BeginVertical(GUILayout.Width(width - 38));
            bool waitingRoom = WaitingRoomScenes.IsWaitingRoom(SceneManager.GetActiveScene());
            bool escape = EscapeCampaignContent.IsTraversalActive;
            string space = escape ? "탈출로" : waitingRoom ? "대기실" : "공연관";
            GUILayout.Label($"DEV · {space} [{ShortcutLabel}]", heading);
            if (Fold("playback", "테스트 재생 속도", true))
            {
                GUILayout.BeginHorizontal();
                foreach (float speed in new[] { .5f, 1f, 2f, 3f })
                {
                    bool selected = DevTimeScale.Instance != null && Mathf.Approximately(DevTimeScale.Instance.Speed, speed);
                    if (GUILayout.Button($"{(selected ? "● " : "")}{speed:0.#}배", button)) DevTimeScale.Instance?.SetSpeed(speed);
                }
                GUILayout.EndHorizontal();
            }
            if (Fold("scenario", "에디터 연속 시나리오", true)) DrawScenarioControls();

            if (CommonMenuUI.Current != null && CommonMenuUI.HasSupportedSpace && !CommonMenuUI.IsStart
                && Fold("display", "화면 · 그래픽 설정")
                && GUILayout.Button(Localization.GameLanguage.Display("렌더링 비교 · 그래픽 설정"), button))
            {
                Toggle();
                if (!CommonMenuUI.Current.TryOpenDevGraphics()) Toggle();
            }

            var local = NetworkPlayer.Local;
            var session = NetworkSessionManager.Instance;
            bool host = session != null && session.IsHost;
            if (local == null || !local.IsSpawned) GUILayout.Label("내 캐릭터가 아직 없습니다. 대기실·공연·탈출로에 들어간 뒤 사용하세요.", label);
            else GUILayout.Label($"상태: {local.State} · 자리 {local.Slot + 1} · {(host ? "호스트" : "클라이언트")}", label);

            bool checkpointMode = DevCheats.CurrentCheckpointRoute() != null;
            if (Fold($"{space}/targets", "적용 대상 선택")) DrawTargets(local, host);
            if ((escape || checkpointMode) && Fold($"{space}/checkpoint", $"{space} 체크포인트 · 부활 / 문 열기", escape))
                DrawCheckpoints(local, host, checkpointMode);
            if (waitingRoom && Fold("waiting/pursuit", "대기실 · 추격 / 타이머", true)) DrawPursuitCheats();
            if (Fold("survival", "생존 주기 · 1인 시나리오 / 포인트", true)) DrawSurvivalCheats();
            if (Fold("performance", "공연관 · 난이도 바로가기"))
            {
            GUILayout.Label("새 테스트 런 · 접속한 팀원도 함께 이동합니다.", label);
            bool canLaunch = (session == null || session.ConnectionState == SessionConnectionState.Offline || host)
                && (DevStartLauncher.Instance == null || !DevStartLauncher.Instance.IsBusy);
            GUI.enabled = canLaunch;
            for (int trick = 0; trick < 2; trick++)
            {
                GUILayout.BeginHorizontal();
                for (int tier = 1; tier <= RunState.MaxDifficulty; tier++)
                    if (GUILayout.Button($"{(trick == 0 ? "외줄" : "대포")} {tier}단계", button))
                        TryLaunchPerformance(trick == 0 ? CampaignSnapshot.TightropeId : CampaignSnapshot.HumanCannonId, tier);
                GUILayout.EndHorizontal();
            }
            GUI.enabled = true;
            }
            if (Fold("ending", "엔딩 바로 확인")) DrawEndingCheats();
            if (Fold($"{space}/recovery", $"{space} · 생존 / 회복", !waitingRoom && !escape))
            {
            GUILayout.Space(6);
            bool suppress = GUILayout.Toggle(DevCheats.SuppressFalls, " 추락 무시 (균형·줄 밖 착지·대포 추락·목마·매달림 낙하)", toggle);
            if (suppress != DevCheats.SuppressFalls)
            {
                DevCheats.SuppressFalls = suppress;
                Status = suppress ? "추락 무시 켜짐 · 톱·화염 등 직접 피해는 그대로" : "추락 무시 꺼짐";
            }
            if (!host) GUILayout.Label("※ 사망 판정은 호스트가 하므로 호스트 화면에서 켜야 모두에게 적용됩니다.", label);
            if (GUILayout.Button("균형 중앙으로 (대상)", button))
            {
                DevCheats.ResetTargetsBalance(out var balanceMessage);
                Status = balanceMessage;
            }
            GUI.enabled = host;
            if (GUILayout.Button("제자리에서 신체 복구 (대상 · 사망자는 그 자리에서 부활)", button))
            {
                DevCheats.TryRestoreTargetsInPlace(out var restoreMessage);
                Status = restoreMessage;
            }
            GUI.enabled = true;
            if (GUILayout.Button("모두 재시작 (출발점)", button))
            {
                bool done = local != null && local.IsSpawned;
                if (done) local.RequestRestartAll();
                Report(done, "재시작을 요청했습니다(외줄 공연 중에는 호스트만).", "내 캐릭터가 없습니다.");
            }
            }

            if (Fold($"{space}/move", $"{space} · 위치 이동"))
            {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"앞으로 {NudgeForward:0}m", button))
            {
                Vector3 forward = CameraViewDirector.Current != null ? CameraViewDirector.Current.ViewForward : Vector3.zero;
                if (forward == Vector3.zero && local != null) forward = local.transform.forward;
                forward.y = 0f;
                forward = forward.sqrMagnitude > .0001f ? forward.normalized : Vector3.forward;
                var facing = Quaternion.LookRotation(forward);
                TeleportTargets(player => (true, new Pose(player.transform.position + forward * NudgeForward, facing)), $"앞으로 {NudgeForward:0}m 이동");
            }
            if (GUILayout.Button($"위로 {NudgeUp:0}m", button))
                TeleportTargets(player => (true, new Pose(player.transform.position + Vector3.up * NudgeUp, player.transform.rotation)), $"위로 {NudgeUp:0}m 이동");
            GUILayout.EndHorizontal();
            if (!checkpointMode) DrawTeleportPoints(local, false);
            }

            GUILayout.Space(8);
            if (Status.Length > 0) GUILayout.Label(Status, label);
            if (GUILayout.Button($"닫기 [{ShortcutLabel}] · 시작 지점 [{DevStartLauncher.ShortcutLabel} / F8]", button)) Toggle();
            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.Box(new Rect(outerBounds.xMax - 20, outerBounds.yMax - 20, 20, 20), "↘");
        }

        void ResizePanel(Rect bounds)
        {
            var grip = new Rect(bounds.xMax - 24, bounds.yMax - 24, 24, 24);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when grip.Contains(e.mousePosition):
                    GUIUtility.hotControl = id;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    panelWidth = Mathf.Clamp(panelWidth + e.delta.x, Mathf.Min(500f, Screen.width - 20f), Screen.width - 20f);
                    panelHeight = Mathf.Clamp(panelHeight + e.delta.y, Mathf.Min(360f, Screen.height - 60f), Screen.height - 60f);
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
        }

        void DrawScenarioControls()
        {
            var runner = DevScenarioRunner.EnsureExists();
            if (runner == null) return;
            GUILayout.Label(runner.Selected != null ? $"선택: {runner.Selected.name}" : "Curtain Call → 플레이 검증 → 연속 시나리오 편집기에서 에셋을 선택하세요.", label);
            GUILayout.Label(runner.Status, label);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !runner.IsRunning && runner.Selected != null;
            if (GUILayout.Button("선택한 시나리오 처음부터 실행", button))
            {
                if (runner.StartScenario(runner.Selected) && IsOpen) Toggle();
            }
            GUI.enabled = enabled && runner.IsRunning;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(runner.IsPaused ? "계속" : "일시 정지", button)) runner.SetPaused(!runner.IsPaused);
            if (GUILayout.Button("시나리오 중지", button)) runner.StopScenario();
            GUILayout.EndHorizontal();
            GUI.enabled = enabled;
        }

        void DrawCheckpoints(NetworkPlayer local, bool host, bool checkpointMode)
        {
            bool escape = EscapeCampaignContent.IsTraversalActive;
            if (!escape && !checkpointMode) return;
            GUILayout.Space(6);
            bool waitingRoom = WaitingRoomScenes.IsWaitingRoom(SceneManager.GetActiveScene());
            GUILayout.Label(escape ? "탈출로 체크포인트" : waitingRoom ? "대기실 체크포인트" : "공연 체크포인트", heading);
            if (escape)
            {
                GUI.enabled = host && !EscapeCampaignContent.Current.ExitOpen;
                if (GUILayout.Button("마지막 문 열기 (호스트)", button)) TryOpenEscapeExit();
                GUI.enabled = true;
            }
            if (!checkpointMode) { DrawTeleportPoints(local, true); return; }

            GUILayout.Label("부활 · 플레이어별 마지막 통과 지점 (체크한 대상만)", label);
            if (host)
            {
                bool canRevive = false;
                foreach (var player in NetworkPlayer.All)
                {
                    if (!player.IsSpawned || player.Slot == NetworkPlayer.NoSlot) continue;
                    string passed = DevCheats.LastCheckpointLabel(player);
                    bool dead = player.State is PlayerState.Fallen or PlayerState.Retired;
                    bool target = DevCheats.IsTarget(player);
                    canRevive |= dead && passed != null && target;
                    GUILayout.Label($"{(target ? "[대상]" : "[제외]")} 단원 {player.Slot + 1}{(dead ? " (사망)" : "")}: {passed ?? "통과 기록 없음"}", label);
                }
                DevCheats.HoldCheckpointWipe = GUILayout.Toggle(DevCheats.HoldCheckpointWipe, " 전원 사망 시 정산 보류 · F9 부활 대기 (끄면 바로 결과로 넘어감)", toggle);
                GUI.enabled = canRevive;
                if (GUILayout.Button("사망한 대상을 각자의 마지막 체크포인트에서 부활", button))
                {
                    DevCheats.TryRecoverTeamAtLastCheckpoint(out var recoveryMessage);
                    Status = recoveryMessage;
                }
                GUI.enabled = true;
            }
            else GUILayout.Label("체크포인트 부활은 호스트만 실행할 수 있습니다.", label);

            GUILayout.Label("순간이동 · 체크포인트 순서 (살아 있는 대상을 각자 자리에 배치)", label);
            if (points.Count == 0) GUILayout.Label("사용할 수 있는 체크포인트가 없습니다.", label);
            foreach (var point in points)
            {
                if (point.Order < 0 || !GUILayout.Button($"{point.Order + 1:00}. {point.Label}{(point.TeamRecovery ? "" : " (이동 전용)")}", button)) continue;
                TeleportToPoint(point);
            }
        }

        void DrawTeleportPoints(NetworkPlayer local, bool escape)
        {
            bool listed = false;
            foreach (var point in points)
            {
                if (EscapeDevTeleports.IsCheckpoint(point) != escape) continue;
                listed = true;
                if (GUILayout.Button(point.Label, button)) TeleportToPoint(point);
            }
            if (!listed) GUILayout.Label(escape ? "탈출로 체크포인트를 준비 중입니다." : "등록된 일반 이동 지점이 없습니다.", label);
        }

        void DrawTargets(NetworkPlayer local, bool host)
        {
            GUILayout.Space(6);
            GUILayout.Label("적용 대상", heading);
            if (!host)
            {
                GUILayout.Label("대상: 내 캐릭터만 · 다른 플레이어 선택·신체 복구·부활은 호스트 화면에서 합니다.", label);
                return;
            }
            GUILayout.Label("체크한 플레이어에게 이동·균형·신체 복구·체크포인트 부활을 적용합니다. 새로 들어온 플레이어는 포함됩니다.", label);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("전체 선택", button)) DevCheats.SelectAllTargets();
            if (GUILayout.Button("나만", button)) DevCheats.SelectOnlyLocalTarget();
            GUILayout.EndHorizontal();
            roster.Clear();
            foreach (var player in NetworkPlayer.All)
                if (player != null && player.IsSpawned && player.Slot != NetworkPlayer.NoSlot) roster.Add(player);
            roster.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            if (roster.Count == 0) GUILayout.Label("선택할 플레이어가 없습니다.", label);
            foreach (var player in roster)
            {
                bool included = DevCheats.IsTarget(player);
                string state = player.State == PlayerState.Normal ? "생존" : $"{player.State}";
                bool next = GUILayout.Toggle(included, $" 단원 {player.Slot + 1}{(player == local ? " (나)" : "")} · {state}", toggle);
                if (next != included) DevCheats.SetTarget(player, next);
            }
        }

        void TeleportToPoint(DevCheats.TeleportPoint point)
            => TeleportTargets(player => DevCheats.PoseForTarget(point, player), $"{point.Label}(으)로 이동");

        void TeleportTargets(System.Func<NetworkPlayer, (bool ok, Pose pose)> poseFor, string destination)
        {
            DevCheats.TeleportTargets(poseFor, destination, out var message);
            Status = message;
        }

        public bool TryOpenEscapeExit()
        {
            var content = EscapeCampaignContent.Current;
            string reason = "탈출로 플레이 중에만 사용할 수 있습니다.";
            bool done = content != null && content.DevOpenExit(out reason);
            Report(done, "마지막 문을 열었습니다. 갈대밭으로 이동하세요.", reason);
            if (done) nextRefresh = 0f;
            return done;
        }
    }
}

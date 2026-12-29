using System.Collections.Generic;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.WaitingRoom.Pursuit;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CurtainCall.Cameras
{
    /// <summary>
    /// 관전(2026-10-04 PM @MoHoDu): 내 캐릭터가 추락(사망)·리타이어하면 카메라가 살아 있는 플레이어를 따라가고, 화면에 "OO를 관전 중입니다"를 띄운다.
    /// A/D로 살아 있는 플레이어를 차례로 바꾼다. 보고 있던 사람이 죽으면 다음 사람으로, 아무도 없으면 그대로 둔다.
    /// 재시작 등으로 내 캐릭터가 다시 살아나면 내 캐릭터로 돌아오고 관전 표시를 지운다. 관전 중에는 가림 반투명(<see cref="CameraOcclusionFade"/>)을 끈다.
    /// 사망 중에는 화면 좌우 가장자리에 옅은 붉은 딤을 깔아 사망 상태를 알린다(2026-10-04 PM, 방해되지 않게 낮은 투명도).
    /// 표시는 임시(정식 UI는 016). 카메라 리그 프리팹(PlayerFollowCamera)에 둔다.
    /// </summary>
    [RequireComponent(typeof(CinemachineCamera))]
    public sealed class CameraSpectator : MonoBehaviour
    {
        /// <summary>내 화면이 관전 중인지.</summary>
        public static bool IsSpectating { get; private set; }

        /// <summary>관전 중인 플레이어. 관전 중이 아니거나 볼 사람이 없으면 null.</summary>
        public static NetworkPlayer Target { get; private set; }
        // The escape victim moves with an animated hand. Watch the pursuer's locomotion root,
        // never the hand, skinned body or victim, until the throw actually releases them.
        public static Transform EscapeCaptureAnchor { get; private set; }
        /// <summary>정본 UI 연결 시 임시 IMGUI만 숨긴다. 관전 카메라/입력은 계속 동작한다.</summary>
        public bool ShowLegacyOverlay { get; set; } = true;

        CinemachineCamera virtualCamera;
        CameraViewDirector director;
        int lastDirection; // 지난 프레임 A/D 입력(-1/0/+1). 누른 순간에만 바꾼다
        readonly List<NetworkPlayer> alive = new();
        GUIStyle labelStyle;

        [Header("사망 딤 (임시 표시)")]
        [Tooltip("좌우 가장자리 딤 색. 알파가 가장자리 최대 진하기(낮게 둘수록 덜 방해된다).")]
        [SerializeField] Color dimColor = new(0.55f, 0f, 0f, 0.28f);
        [Tooltip("딤이 덮는 폭(화면 너비 비율, 한쪽).")]
        [SerializeField, Range(0.05f, 0.5f)] float dimWidth = 0.22f;
        [Tooltip("딤이 나타나는 시간(초).")]
        [SerializeField, Min(0f)] float dimFadeIn = 0.4f;

        Texture2D dimTexture; // 가장자리(왼쪽 0)에서 안쪽으로 옅어지는 가로 그라데이션
        float spectateStartedAt;

        void Awake()
        {
            virtualCamera = GetComponent<CinemachineCamera>();
            director = GetComponent<CameraViewDirector>();
        }

        void OnEnable()
        {
            if (director != null) director.PreparingView += UpdateSpectating;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        void OnDisable()
        {
            if (director != null)
            {
                director.PreparingView -= UpdateSpectating;
                director.ResumeFromDeathView();
            }
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            Stop(NetworkPlayer.Local);
        }

        void OnActiveSceneChanged(Scene previous, Scene next) => Stop(NetworkPlayer.Local);

        void LateUpdate()
        {
            // Director가 있으면 PrePipeline에서 대상까지 정한다. LateUpdate 순서로 한 프레임 늦게 바꾸지 않는다.
            if (director == null || !director.isActiveAndEnabled) UpdateSpectating();
        }

        void UpdateSpectating()
        {
            var local = NetworkPlayer.Local;
#if UNITY_EDITOR
            if (CurtainCall.Dev.DevMultiplayerAutoplay.Observing && local != null)
            {
                FollowAutoplayCrew(local);
                return;
            }
#endif
            bool escapeCaptured = local != null && local.State == PlayerState.EscapeCaptured;
            var pursuer = CurtainCall.EscapeRoute.EscapeUnderstageChase.Current;
            var captureAnchor = escapeCaptured && pursuer != null && !pursuer.HasReleasedCaptured(local) ? pursuer.transform : null;
            if (EscapeCaptureAnchor != captureAnchor)
            {
                EscapeCaptureAnchor = captureAnchor;
                director?.SpectatorTargetChanged();
            }
            if (captureAnchor != null)
            {
                if (!IsSpectating) spectateStartedAt = Time.time;
                IsSpectating = true;
                SetTarget(local);
                virtualCamera.Target.TrackingTarget = captureAnchor;
                lastDirection = 0;
                return;
            }
            // 리타이어(탈출로 사망·잡힘)도 사망처럼 관전한다(2026-10-14 PM). 관전 대상은 Normal만
            bool dead = local != null && (escapeCaptured || local.State == PlayerState.Fallen || local.State == PlayerState.Retired
                                          || (local.TryGetComponent(out PlayerBalance balance) && balance.HasFallen));
            // 공연 종료 여유 시간에 도착한 사람도 탈락자처럼 남은 사람을 관전한다(2026-11-13).
            dead |= CurtainCall.Reward.PerformanceRewards.IsFinishedSpectator(local);
            // 리허설은 추락해도 바로 출발대로 돌아오므로 관전하지 않는다(사용자 2026-11-04).
            if (!dead || CurtainCall.WaitingRoom.WaitingRoomRehearsal.IsActive || CurtainCall.WaitingRoom.WaitingRoomCannonRehearsal.IsActive)
            {
                Stop(local);
                return;
            }

            if (!IsSpectating) spectateStartedAt = Time.time;
            IsSpectating = true;
            CollectAlive(local);
            if (!escapeCaptured && director != null && director.isActiveAndEnabled && director.IsShowingDeathFall)
            {
                SetTarget(null);
                lastDirection = 0;
                return;
            }
            // 보고 있던 사람이 추격자에게 잡히면 팔다리 절단 연출이 끝나 리타이어할 때까지 계속 본다(사용자 2026-11-11).
            // 새로 고를 때는 잡히지 않은 사람이 먼저다. 남은 사람이 모두 잡히는 중이면 그 연출을 본다.
            bool watchingCapture = IsWatchingCapture(Target);
            var thrownAt = escapeCaptured && pursuer != null ? alive.Find(p => p.OwnerClientId == pursuer.CapturedThrowTarget) : null;
            var next = thrownAt != null ? thrownAt : alive.Count > 0 ? alive[0] : FirstCapturePending(local);
            if (next != null && director != null) director.ResumeFromDeathView();
            if (!watchingCapture && (Target == null || !alive.Contains(Target))) SetTarget(next);

            int direction = ReadDirection(local);
            int index = alive.IndexOf(Target);
            if (direction != 0 && direction != lastDirection && alive.Count > (index >= 0 ? 1 : 0))
                SetTarget(index >= 0 ? alive[(index + direction + alive.Count) % alive.Count] : alive[direction > 0 ? 0 : alive.Count - 1]);
            lastDirection = direction;
        }

#if UNITY_EDITOR
        int lastAutoplaySwitchFrame = -1;

        void FollowAutoplayCrew(NetworkPlayer local)
        {
            EscapeCaptureAnchor = null;
            CollectAlive(local);
            if (local.State == PlayerState.Normal && !CurtainCall.Reward.PerformanceRewards.IsFinishedSpectator(local))
                alive.Insert(0, local);
            if (alive.Count == 0) { Stop(local); return; }
            if (!IsSpectating) spectateStartedAt = Time.time;
            IsSpectating = true;
            director?.ResumeFromDeathView();
            if (!alive.Contains(Target)) SetTarget(alive.Count > 1 && alive[0] == local ? alive[1] : alive[0]);
            var keys = UnityEngine.InputSystem.Keyboard.current;
            if (keys == null || InputGate.IsBlocked || lastAutoplaySwitchFrame == Time.frameCount) return;
            int direction = keys.dKey.wasPressedThisFrame ? 1 : keys.aKey.wasPressedThisFrame ? -1 : 0;
            if (direction != 0 && alive.Count > 1)
            {
                lastAutoplaySwitchFrame = Time.frameCount;
                SetTarget(alive[(alive.IndexOf(Target) + direction + alive.Count) % alive.Count]);
            }
        }
#endif

        void CollectAlive(NetworkPlayer local)
        {
            alive.Clear();
            foreach (var player in NetworkPlayer.All)
                if (player != null && player != local && player.isActiveAndEnabled
                    && player.State == PlayerState.Normal && !PursuitDirector.IsCaptured(player)
                    && !CurtainCall.Reward.PerformanceRewards.IsFinishedSpectator(player)
                    && (!player.TryGetComponent(out PlayerBalance balance) || !balance.HasFallen)) alive.Add(player);
            alive.Sort((a, b) => a.Slot.CompareTo(b.Slot)); // 자리 번호 순으로 돈다
        }

        /// <summary>관전 대상이 추격자에게 잡혀 절단 연출 중인가(아직 리타이어 전).</summary>
        static bool IsWatchingCapture(NetworkPlayer target) => target != null && target.isActiveAndEnabled
            && target.State == PlayerState.Normal && PursuitDirector.IsCapturePending(target);

        /// <summary>관전 대상이 잡혀 바닥에 눕혀진 동안 카메라가 볼 몸통 위치. 서 있던 자리 기준으로는 몸이 화면 아래로 빠진다.</summary>
        internal static bool TryGetCaptureFocus(out Vector3 focus, out Vector3 head)
        {
            focus = head = default;
            if (!IsSpectating || !IsWatchingCapture(Target) || !Target.TryGetComponent(out PursuitVictimPose pose)
                || !pose.IsReady || pose.Hidden) return false;
            head = pose.HeadDirection;
            // 가슴과 골반(마네킹이 붙는 자리) 사이를 본다.
            Vector3 hip = pose.AttackerPosition + head * .12f + Vector3.up * .15f;
            focus = Vector3.Lerp(pose.BloodPosition, hip, .5f);
            return true;
        }

        static NetworkPlayer FirstCapturePending(NetworkPlayer local)
        {
            NetworkPlayer first = null;
            foreach (var player in NetworkPlayer.All)
                if (player != null && player != local && IsWatchingCapture(player) && (first == null || player.Slot < first.Slot)) first = player;
            return first;
        }

        static int ReadDirection(NetworkPlayer local)
        {
            if (InputGate.IsBlocked || local == null) return 0;
            if (!local.TryGetComponent(out PlayerInputReader reader) || !reader.enabled) return 0;
            float posture = reader.Current.Posture; // A/D(균형 보정 키). 사망 중에는 균형에 쓰이지 않는다
            return posture > 0.5f ? 1 : posture < -0.5f ? -1 : 0;
        }

        void SetTarget(NetworkPlayer player)
        {
            if (Target != player && director != null) director.SpectatorTargetChanged();
            Target = player;
            var tracking = player != null ? player : NetworkPlayer.Local;
            virtualCamera.Target.TrackingTarget = tracking != null ? tracking.transform : null;
        }

        /// <summary>관전을 끝내고 카메라를 내 캐릭터로 돌린다.</summary>
        void Stop(NetworkPlayer local)
        {
            EscapeCaptureAnchor = null;
            if (!IsSpectating) return;
            IsSpectating = false;
            Target = null;
            lastDirection = 0;
            if (local != null) virtualCamera.Target.TrackingTarget = local.transform;
        }

        void OnDestroy()
        {
            if (dimTexture != null) Destroy(dimTexture);
        }

        void OnGUI()
        {
            if (!IsSpectating || !ShowLegacyOverlay || EscapeCaptureAnchor != null) return;
            DrawDeathDim();
            labelStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 22, richText = true };
            string text = Target != null
                ? $"<b>플레이어 {Target.Slot + 1}</b>를 관전 중입니다\n<size=15>A / D : 대상 변경 · 마우스 : 시점 회전</size>"
                : "관전할 수 있는 플레이어가 없습니다";
            GUI.Label(new Rect(0f, 20f, Screen.width, 70f), text, labelStyle);
        }

        /// <summary>좌우 가장자리 붉은 딤. 가장자리에서 안쪽으로 옅어진다.</summary>
        void DrawDeathDim()
        {
            if (dimTexture == null)
            {
                const int size = 128;
                dimTexture = new Texture2D(size, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                for (int x = 0; x < size; x++)
                {
                    float t = 1f - x / (size - 1f);
                    dimTexture.SetPixel(x, 0, new Color(1f, 1f, 1f, t * t)); // 가장자리 쪽이 진하게
                }
                dimTexture.Apply();
            }

            float appear = dimFadeIn > 0f ? Mathf.Clamp01((Time.time - spectateStartedAt) / dimFadeIn) : 1f;
            var previous = GUI.color;
            GUI.color = new Color(dimColor.r, dimColor.g, dimColor.b, dimColor.a * appear);
            float width = Screen.width * dimWidth;
            GUI.DrawTexture(new Rect(0f, 0f, width, Screen.height), dimTexture);
            GUI.DrawTextureWithTexCoords(new Rect(Screen.width - width, 0f, width, Screen.height), dimTexture, new Rect(1f, 0f, -1f, 1f)); // 오른쪽은 좌우 뒤집기
            GUI.color = previous;
        }
    }
}

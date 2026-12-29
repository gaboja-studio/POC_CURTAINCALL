using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace CurtainCall.Settings
{
    /// <summary>장소(공간 씬)를 바꾸는 방식. 결정: Task-20261013-032 plan.md (2026-10-16 PM)</summary>
    public enum SpaceTransitionMode
    {
        /// <summary>통째 교체(기본): 다음 공간 씬만 남기고 이전 씬을 모두 닫는다. 모두 같은 공간으로 함께 이동한다.</summary>
        Single = 0,
        /// <summary>추가 로드: 시작 씬(코어)은 남겨 두고 공간 씬만 붙였다 뗀다.</summary>
        Additive = 1,
    }

    /// <summary>
    /// 공통 세팅(세팅 5묶음 중 "공통"): 세션·런 진행·기물 소지·캐릭터·입력·균형 공통·연출·동기화·음성 채팅. 묘기·공간과 상관없이 쓰는 값.
    /// 에셋: Assets/Resources/Settings/GameSettings/BaseGameSettings.asset. <see cref="GameSettings.Base"/>로 읽는다.
    /// 기본값은 2026-10-03 프리팹 값(옮기기 전 값)과 같다. 런 진행·기물 소지는 2026-10-14 PM 결정값.
    /// </summary>
    [CreateAssetMenu(menuName = "CurtainCall/Settings/Base Game Settings", fileName = "BaseGameSettings")]
    public sealed class BaseGameSettings : ScriptableObject
    {
        [Header("프레임 제한")]
        [Tooltip("화면 프레임 상한. 기기 부담과 화면 부드러움을 조절한다.")]
        [SerializeField] FrameRateSettings frameRate = new();

        [Header("게임 렌더링")]
        [SerializeField] GameRenderingSettings rendering = new();

        [Header("세션")]
        [Tooltip("방 정원·게임 시작 최소 인원 등 온라인 방 기본값.")]
        [SerializeField] SessionSettings session = new();
        [Header("런 진행")]
        [Tooltip("하루·공연 수, 쉬는 시간 길이, 공연 종료 여유 시간·포기 선택 시간 등 런 전체 흐름.")]
        [SerializeField] RunSettings run = new();
        [Header("기물 소지")]
        [Tooltip("한 사람이 지닐 수 있는 기물 수.")]
        [SerializeField] ItemCarrySettings itemCarry = new();
        [Header("공통 운반 장치")]
        [Tooltip("톱날 등 들고 다니는 장치의 크기·이동 속도·발사 간격 공통값.")]
        [SerializeField] CarryDeviceSettings carryDevices = new();
        [Header("캐릭터")]
        [Tooltip("이동 속도·점프 높이·회전·걷기 애니메이션 등 캐릭터 공통 동작.")]
        [SerializeField] CharacterSettings character = new();
        [Header("입력")]
        [Tooltip("점프 입력 미리 받기·길게 누르기 판정 등 입력 공통값.")]
        [SerializeField] InputSettings input = new();
        [Header("공통 상호작용")]
        [Tooltip("상호작용 거리·구조 대상 우선 선택 등 모든 씬 공통 상호작용 규칙.")]
        [SerializeField] InteractionSettings interaction = new();
        [Header("공통 공중 조절")]
        [Tooltip("점프·발사 중 공중에서 방향을 조절하는 정도.")]
        [SerializeField] AirControlSettings airControl = new();
        [Header("균형 공통")]
        [Tooltip("줄 위 균형 게이지·몸 기울기 등 균형 공통 규칙.")]
        [SerializeField] BalanceSettings balance = new();
        [Header("HUD 배치")]
        [Tooltip("균형 게이지 등 HUD 요소를 화면 어디에 둘지.")]
        [SerializeField] HudLayoutSettings hudLayout = new();
        [Header("착지 표시")]
        [SerializeField] LandingMarkerSettings landingMarker = new();
        [Header("네비게이션 안내")]
        [Tooltip("바닥 화살표 길안내(리허설 완료 집결 안내 포함)의 공통 연출 값. 모든 네비가 기본으로 따르며, 코드에서 값을 지정한 안내만 개별 값을 쓴다. 플레이 중 수정도 바로 반영된다.")]
        [SerializeField] NavigationGuideSettings navigation = new();
        [Header("연출")]
        [Tooltip("걷기·달리기 애니메이션 재생 기준, 상호작용 동작 허용, 몸 기울기 등 캐릭터 연출.")]
        [SerializeField] PresentationSettings presentation = new();
        [Header("동기화")]
        [Tooltip("다른 플레이어 위치·상태를 맞추는 네트워크 동기화 값.")]
        [SerializeField] SyncSettings sync = new();
        [Header("신체 손상")]
        [Tooltip("추락·절단 부상과 재시작 때 부상 복구 규칙.")]
        [SerializeField] BodyDamageSettings bodyDamage = new();
        [Header("장소 전환")]
        [Tooltip("대기실·공연·탈출로 사이 장소 이동에 쓰는 씬과 전환 값.")]
        [SerializeField] SpaceTransitionSettings spaceTransition = new();
        [Header("음성 채팅")]
        [Tooltip("음성 채팅 사용 여부·사용 씬·거리 감쇠 등 공통값.")]
        [SerializeField] VoiceChatSettings voiceChat = new();

        public FrameRateSettings FrameRate => frameRate;
        public GameRenderingSettings Rendering => rendering;
        public SessionSettings Session => session;
        public RunSettings Run => run;
        public ItemCarrySettings ItemCarry => itemCarry;
        public CarryDeviceSettings CarryDevices => carryDevices;
        public CharacterSettings Character => character;
        public InputSettings Input => input;
        public InteractionSettings Interaction => interaction;
        public AirControlSettings AirControl => airControl;
        public BalanceSettings Balance => balance;
        public HudLayoutSettings HudLayout => hudLayout;
        public LandingMarkerSettings LandingMarker => landingMarker;
        public NavigationGuideSettings Navigation => navigation ??= new();
        public PresentationSettings Presentation => presentation;
        public SyncSettings Sync => sync;
        public BodyDamageSettings BodyDamage => bodyDamage;
        public SpaceTransitionSettings SpaceTransition => spaceTransition;
        public VoiceChatSettings VoiceChat => voiceChat;

        void OnValidate() => balance.Validate();

        [Serializable]
        public sealed class CarryDeviceSettings
        {
            [Tooltip("휴대 톱날 발사기 외형과 충돌체의 공통 크기 배율. 기본 0.7(원본의 70%). 손잡이 위치도 함께 줄어듭니다.")]
            [SerializeField, Range(.3f, 1.5f)] float sawScale = .7f;
            [Tooltip("휴대 톱날 발사기를 들고 움직이는 기본 속도(m/s). 부상 배율은 별도 적용됩니다.")]
            [SerializeField, Min(0)] float sawCarrySpeed = 3f;
            [Tooltip("사용 키를 한 번 누르면 톱날 한 발을 발사합니다. 0이면 클릭마다 발사합니다. 계속 누르고 있어도 자동 연사하지 않습니다.")]
            [SerializeField, Min(0f)] float sawShotInterval = 1.5f;
            [SerializeField] Material sawRechargeMaterial;
            [Tooltip("켜면 톱날 발사대를 들고 있는 팀원 또는 그 팀원이 포함된 목마에 새로 올라탈 수 없습니다. 모든 씬의 목마 대상 선택과 호스트 승인에 공통 적용됩니다.")]
            [SerializeField] bool blockPiggybackOnSawCarrier = true;
            [Tooltip("톱날 발사대 운반 중에는 외줄에 탑승하거나 외줄 위에서 발사대를 잡을 수 없습니다.")]
            [SerializeField] bool blockRopeWithSaw = true;
            [Tooltip("공연·리허설·탈출로에서는 탐색 기물의 슬롯 선택·내려놓기와 UV·탐색 도구 사용을 막습니다.")]
            [SerializeField] bool blockExplorationToolsDuringPerformance = true;
            [Tooltip("운반 장치의 충돌 검사에서 접촉 떨림을 줄이는 여유(m). 트램펄린과 톱날 발사기에 공통 적용합니다.")]
            [SerializeField, Range(.001f, .05f)] float collisionSkin = .02f;
            public float SawScale => Mathf.Clamp(sawScale, .3f, 1.5f);
            public float SawCarrySpeed => Mathf.Max(0, sawCarrySpeed);
            public float SawShotInterval => Mathf.Max(0f, sawShotInterval);
            public Material SawRechargeMaterial => sawRechargeMaterial;
            public bool BlockPiggybackOnSawCarrier => blockPiggybackOnSawCarrier;
            public bool BlockRopeWithSaw => blockRopeWithSaw;
            public bool BlockExplorationToolsDuringPerformance => blockExplorationToolsDuringPerformance;
            public float CollisionSkin => Mathf.Clamp(collisionSkin, .001f, .05f);
        }

        public enum BalanceHudPosition
        {
            [InspectorName("1안 · 하단 중앙")] BottomCenter = 0,
            [InspectorName("2안 · 상단 중앙")] TopCenter = 1,
        }

        public enum FixedCharacterLighting
        {
            [InspectorName("카툰")] Cartoon = 0,
            [InspectorName("언릿")] Unlit = 1,
        }

        [Serializable]
        public sealed class GameRenderingSettings
        {
            [SerializeField, InspectorName("캐릭터 셰이딩")] FixedCharacterLighting characterLighting;
            [SerializeField, InspectorName("장면 화면 효과")] bool sceneDither;
            [Tooltip("대기실과 탈출로는 점무늬 없는 명암, 공연은 무대 반사광을 사용합니다. 그래픽 설정에서 직접 선택할 수 있습니다.")]
            [SerializeField, InspectorName("장소별 화면 자동 전환")] bool venueLook = true;
            public bool VenueLook => venueLook;
            [Tooltip("고정 화면 스타일과 장소별 효과가 없는 씬에 적용하는 해상도·색 단계·노이즈 값입니다.")]
            [SerializeField, InspectorName("화면 질감")] ScreenTextureSettings screen = new();
            public FixedCharacterLighting CharacterLighting => characterLighting;
            public bool SceneDither => sceneDither;
            public ScreenTextureSettings ScreenTexture => screen ??= new();
        }

        /// <summary>장면 디더링 후처리의 화면 스타일(Task-231 시안). 값은 셰이더 패스 번호와 같다.</summary>
        public enum ScreenStyle
        {
            [InspectorName("리썰 질감 (저해상도·색 단계)")] LowFi = 0,
            [InspectorName("감시카메라 방송")] Broadcast = 1,
            [InspectorName("서커스 포스터 팔레트")] Poster = 2,
            [InspectorName("AI 공연 기록")] PerformanceFeed = 3,
        }

        /// <summary>장면 디더링 후처리의 화면 질감 값. 표시 전용이며 게임 규칙에는 영향을 주지 않는다.</summary>
        [Serializable]
        public sealed class ScreenTextureSettings
        {
            [SerializeField, InspectorName("화면 스타일")]
            [Tooltip("AI 공연 기록은 색 정보를 낮은 해상도로 묶고 명암 경계를 보존한다. 필름 노이즈 없이 고정된 미세 디더를 사용한다.")]
            ScreenStyle style = ScreenStyle.LowFi;
            [SerializeField, Range(0, 1080), InspectorName("가상 세로 해상도")]
            [Tooltip("화면을 이 세로 픽셀 수로 낮춰 보이게 한다(가로는 화면 비율에 맞춤). 0이면 픽셀화하지 않는다. 기본 400.")]
            int virtualHeight = 400;
            [SerializeField, Range(3, 31), InspectorName("색 단계")]
            [Tooltip("리썰 질감은 채널별로, AI 공연 기록은 이 값의 두 배로 밝기만 나눈다. 기본 12.")]
            int paletteSteps = 12;
            [SerializeField, Range(0f, 1f), InspectorName("디더 세기")]
            [Tooltip("리썰 질감의 4×4 점무늬와 AI 공연 기록의 미세 디더 세기. 0이면 점무늬를 끈다.")]
            float ditherStrength = 1f;
            [SerializeField, Range(0f, 1f), InspectorName("약한 디더 세기")]
            [Tooltip("그래픽 설정의 '리썰 질감 (약한 디더)'을 고르면 쓰는 디더 세기. 기본 0.35.")]
            float softDitherStrength = .35f;
            [SerializeField, Range(0f, .25f), InspectorName("필름 노이즈")]
            [Tooltip("픽셀마다 흔들리는 밝기 노이즈 세기. 0이면 끈다. 기본 0.04.")]
            float grain = .04f;
            [SerializeField, Range(1f, 30f), InspectorName("노이즈 갱신 속도")]
            [Tooltip("초당 노이즈 무늬가 바뀌는 횟수. 기본 12.")]
            float grainRate = 12f;
            [SerializeField, Range(0f, 1f), InspectorName("비네트")]
            [Tooltip("화면 가장자리를 어둡게 하는 정도. 0이면 끈다. 기본 0.35.")]
            float vignette = .35f;
            [SerializeField, InspectorName("감시카메라")] BroadcastScreenSettings broadcast = new();
            [SerializeField, InspectorName("포스터 팔레트")] PosterScreenSettings poster = new();

            public ScreenStyle Style => style;
            public BroadcastScreenSettings Broadcast => broadcast ??= new();
            public PosterScreenSettings Poster => poster ??= new();
            public int VirtualHeight => Mathf.Clamp(virtualHeight, 0, 1080);
            public int PaletteSteps => Mathf.Clamp(paletteSteps, 3, 31);
            public float DitherStrength => Mathf.Clamp01(ditherStrength);
            public float SoftDitherStrength => Mathf.Clamp01(softDitherStrength);
            public float Grain => Mathf.Clamp(grain, 0f, .25f);
            public float GrainRate => Mathf.Clamp(grainRate, 1f, 30f);
            public float Vignette => Mathf.Clamp01(vignette);
        }

        /// <summary>감시카메라 방송 스타일 값. 가상 세로 해상도는 주사선 수로, 필름 노이즈·비네트는 공통 값을 쓴다.</summary>
        [Serializable]
        public sealed class BroadcastScreenSettings
        {
            [SerializeField, Range(0f, .3f), InspectorName("화면 휨")]
            [Tooltip("브라운관처럼 가장자리가 휘는 정도. 휜 바깥은 검게 남는다. 기본 0.08.")]
            float curvature = .08f;
            [SerializeField, Range(0f, 6f), InspectorName("색 번짐(px)")]
            [Tooltip("화면 가장자리에서 빨강·파랑이 어긋나는 최대 픽셀 수. 기본 2.")]
            float chromaPixels = 2f;
            [SerializeField, Range(0f, 1f), InspectorName("주사선")]
            [Tooltip("가로줄 사이를 어둡게 하는 세기. 기본 0.3.")]
            float scanlines = .3f;
            [SerializeField, Range(0f, 1f), InspectorName("채도")]
            [Tooltip("1이면 원래 색, 0이면 흑백. 기본 0.7.")]
            float saturation = .7f;
            [SerializeField, Range(0f, 1f), InspectorName("테이프 흔들림")]
            [Tooltip("가끔 화면을 가로로 훑고 지나가는 줄 밀림의 세기. 0이면 끈다. 기본 0.35.")]
            float tracking = .35f;
            [SerializeField, InspectorName("REC 표시")]
            [Tooltip("화면 구석에 REC·카메라 번호·시간을 띄운다. 게임 HUD 아래에 그린다.")]
            bool overlay = true;

            public float Curvature => Mathf.Clamp(curvature, 0f, .3f);
            public float ChromaPixels => Mathf.Clamp(chromaPixels, 0f, 6f);
            public float Scanlines => Mathf.Clamp01(scanlines);
            public float Saturation => Mathf.Clamp01(saturation);
            public float Tracking => Mathf.Clamp01(tracking);
            public bool Overlay => overlay;
        }

        /// <summary>서커스 포스터 팔레트 스타일 값. 가상 세로 해상도·필름 노이즈·비네트는 공통 값을 쓴다.</summary>
        [Serializable]
        public sealed class PosterScreenSettings
        {
            public const int MaxColors = 32;

            [SerializeField, InspectorName("팔레트")]
            [Tooltip("화면을 이 색들로만 그린다(최대 32색). 길안내 청록·혈흔 빨강처럼 게임 신호 색은 남겨 둔다.")]
            Color[] palette = DefaultPalette();
            [SerializeField, Range(0f, 1f), InspectorName("디더 폭")]
            [Tooltip("이웃한 두 색 사이를 점무늬로 섞는 정도. 0이면 가장 가까운 색으로만 칠한다. 기본 0.35.")]
            float ditherSpread = .35f;

            public Color[] Palette => palette is { Length: > 0 } ? palette : palette = DefaultPalette();
            public float DitherSpread => Mathf.Clamp01(ditherSpread);

            // 낡은 서커스 포스터 색: 어두운 갈색·적갈·빨강·주황·금색·크림, 청록 계열, 무대 바닥 녹색, 피부·분홍·보라.
            static Color[] DefaultPalette() => new[]
            {
                Hex(0x14100E), Hex(0x3A2420), Hex(0x6E1E1E), Hex(0xB8322A), Hex(0xD9772B), Hex(0xE3B23C),
                Hex(0xF2E3C2), Hex(0xFFF8EC), Hex(0x12403F), Hex(0x1F7A72), Hex(0x1FFFDB), Hex(0x1B2440),
                Hex(0x4A5368), Hex(0x8A8A84), Hex(0x3E4A24), Hex(0x55702E), Hex(0x6E8A3A), Hex(0x8DA650), Hex(0xA9C25A), Hex(0xD9A07A),
                Hex(0xC76B7E), Hex(0x5B3A63),
            };

            static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        [Serializable]
        public sealed class HudLayoutSettings
        {
            [InspectorName("균형/추락 게이지 위치")]
            [Tooltip("1안은 기존 인벤토리 자리인 하단 중앙, 2안은 상단 중앙입니다. 플레이 중에도 즉시 반영되며, 상단 팝업은 게이지 아래로 이동합니다.")]
            [SerializeField] BalanceHudPosition balancePosition = BalanceHudPosition.BottomCenter;

            public BalanceHudPosition BalancePosition => balancePosition;
        }

        /// <summary>착지 그림자 외곽선을 켜고 끄는 공간 구분(<see cref="LandingMarkerSettings.ShowIn"/>). 리허설은 대기실 씬 안의 리허설 진행 중을 뜻한다.</summary>
        public enum LandingMarkerSpace { Performance, EscapeRoute, WaitingRoom, Lobby, Other, Rehearsal }

        /// <summary>박스 착지면에서의 그림자 처리(<see cref="LandingMarkerSettings.ShapeFor"/>). 셰이더 _ClipMode 값과 같다.</summary>
        public enum LandingSurfaceShape { Circle = 0, Clip = 1, FadeOutside = 2 }

        /// <summary>착지 그림자 외곽선 구간(<see cref="LandingMarkerSettings.BandAt"/>).</summary>
        public enum LandingOutlineBand { None, Outfit, SafetyCheck }

        /// <summary>모든 바닥 화살표 길안내의 공통 표시 값. 경로 계산·게임 규칙은 바꾸지 않는 표시 전용 값.</summary>
        [Serializable]
        public sealed class NavigationGuideSettings
        {
            [SerializeField, InspectorName("안내 색상")]
            [Tooltip("화살표·도착 표식·확산 링·대상 외곽선에 쓰는 색. 알파는 투명도로 곱한다. 기본 청록 (0.12, 1, 0.86).")]
            Color color = new(.12f, 1f, .86f, 1f);
            [SerializeField, Range(0f, 1f), InspectorName("밝기")]
            [Tooltip("안내 전체 불투명도 배율(0~1). 0이면 숨김, 1이 가장 밝다. 기본 1.")]
            float brightness = 1f;
            [SerializeField, Range(0f, 2f), InspectorName("경로 보정 시간")]
            [Tooltip("시작점·목적지가 움직여 경로가 바뀔 때 화살표가 새 위치로 따라가는 시간 상수(초). 작을수록 빠르게 보정하고 0이면 즉시 이동한다. 기본 0.12초.")]
            float followSeconds = .12f;
            [SerializeField, Range(.2f, 10f), InspectorName("화살표 파동 간격")]
            [Tooltip("새 화살표 파동이 출발하는 간격(초, 1배속 기준). 목적지가 멀어도 플레이어 근처 화살표가 이 간격마다 방향을 다시 보여 준다. 기본 1초.")]
            float pulseIntervalSeconds = 1f;
            [SerializeField, Range(0f, 10f), InspectorName("애니메이션 배속")]
            [Tooltip("파동 진행·점멸 전체의 재생 배속. 0이면 정지, 1이 기본. 실제 파동 간격은 간격/배속(초)이다.")]
            float animationSpeed = 1f;
            [SerializeField, Range(0f, 5f), InspectorName("플레이어 앞 비움 거리")]
            [Tooltip("시작점이 플레이어일 때 발밑을 비우고 목적지 방향으로 이 거리(m) 앞부터 화살표를 표시한다. 그 뒤 1m 동안 플레이어와의 거리에 따라 서서히 나타나므로 이동 중에도 발밑 화살표가 깜빡이지 않는다. 기본 1.5m.")]
            float playerStartGap = 1.5f;
            public Color Color => color;
            public float Brightness => Mathf.Clamp01(brightness);
            public float FollowSeconds => Mathf.Clamp(followSeconds, 0f, 2f);
            public float PulseIntervalSeconds => Mathf.Clamp(pulseIntervalSeconds, .2f, 10f);
            public float AnimationSpeed => Mathf.Clamp(animationSpeed, 0f, 10f);
            public float PlayerStartGap => Mathf.Clamp(playerStartGap, 0f, 5f);
        }

        /// <summary>
        /// 공중 플레이어 발밑의 원형 착지 그림자(Task-20261113-126). 그림자·번짐은 모든 공간에서 모든 플레이어에게 보이고, 높이 차이가 클수록 뿌옇게 번져 사라진다.
        /// 공간별 설정은 외곽선(옷 색·안전/비안전)만 켜고 끈다(기본: 공연·탈출로·리허설 켬, 대기실·로비 끔).
        /// 외곽선은 내 캐릭터(관전 중이면 관전 대상)의 그림자에만 그린다. 안전 체크 높이 이하는 안전/비안전 색, 그 위 선명 높이까지는 옷 색. 단, 그 플레이어가 트램펄린을 잡고 있으면 설정에 따라 모든 그림자에 그린다.
        /// 착지·이동 규칙은 바꾸지 않는 표시 전용 값.
        /// </summary>
        [Serializable]
        public sealed class LandingMarkerSettings
        {
            [Header("공간별 외곽선 표시")]
            [InspectorName("공연")]
            [Tooltip("켜면 모든 공연(외줄·인간대포 등 공연장 씬)에서 착지 그림자 외곽선을 표시합니다. 끄더라도 그림자·번짐은 그대로 보입니다.")]
            [SerializeField] bool showInPerformance = true;
            [InspectorName("탈출로")]
            [Tooltip("켜면 탈출로 씬에서 착지 그림자 외곽선을 표시합니다. 끄더라도 그림자·번짐은 그대로 보입니다.")]
            [SerializeField] bool showInEscapeRoute = true;
            [InspectorName("리허설")]
            [Tooltip("켜면 대기실에서 리허설(외줄·인간대포 리허설)이 진행 중일 때 착지 그림자 외곽선을 표시합니다. 끄더라도 그림자·번짐은 그대로 보입니다.")]
            [SerializeField] bool showInRehearsal = true;
            [InspectorName("대기실")]
            [Tooltip("켜면 대기실(탐색·밤 정비, 대기실 안의 연습실 포함, 리허설 진행 중 제외)에서 착지 그림자 외곽선을 표시합니다. 끄더라도 그림자·번짐은 그대로 보입니다. 기본 끔.")]
            [SerializeField] bool showInWaitingRoom;
            [InspectorName("로비")]
            [Tooltip("켜면 시작·로비 씬에서 착지 그림자 외곽선을 표시합니다. 끄더라도 그림자·번짐은 그대로 보입니다. 기본 끔.")]
            [SerializeField] bool showInLobby;
            [InspectorName("기타 씬")]
            [Tooltip("위 공간으로 구분되지 않는 테스트·샘플 씬에서 착지 그림자 외곽선을 표시할지 정합니다. 그림자·번짐은 항상 보입니다. 장소 전환에 등록되지 않은 씬은 이름·경로(WaitingRoom·Escape·MainStage)로 먼저 공간을 추정합니다.")]
            [SerializeField] bool showInOtherScenes = true;

            [Header("높이와 외곽선")]
            [InspectorName("선명 높이(m)")]
            [Tooltip("발과 착지 지점의 높이 차이가 이 값 이하이면 그림자가 선명한 원으로 보이고 외곽선이 나타납니다.")]
            [SerializeField, Min(0)] float clearHeight = 3f;
            [InspectorName("번짐 구간(m)")]
            [Tooltip("선명 높이 위로 이만큼 올라가면 그림자가 완전히 번져 보이지 않습니다. 그 사이는 점점 뿌옇고 넓게 번집니다. 0이면 선명 높이에서 바로 사라집니다.")]
            [SerializeField, Min(0)] float blurRange = 4f;
            [InspectorName("번짐 확산 배율")]
            [Tooltip("완전히 번졌을 때 그림자 크기 배율. 1이면 크기를 유지합니다.")]
            [SerializeField, Range(1f, 3f)] float blurSpread = 1.6f;
            [InspectorName("안전 체크 높이(m)")]
            [Tooltip("내 캐릭터(관전 중이면 관전 대상)의 발과 착지 지점 높이 차이가 이 값 이하이면, 외곽선을 옷 색 대신 안전/비안전 색으로 바꿔 지금 내려설 곳이 안전한지 알려줍니다. 안전 = 지금 떨어진 높이로 착지해도 부상이 없는 면(공통 낙하 부상 높이 미만, 외줄·안전 착지 구역 등 부상 면제 위치 포함) 또는 반동하는 트램펄린 위. 높은 곳에서 떨어지는 중이면 일반 바닥도 비안전입니다. 이 값과 선명 높이 사이에서는 옷 색 외곽선, 선명 높이보다 높으면 흐린 그림자만 보입니다. 선명 높이보다 크게 잡아도 선명 높이 위에서는 외곽선이 없습니다.")]
            [SerializeField, Min(0)] float safeCheckHeight = 1.5f;
            [InspectorName("안전 착지 색상")]
            [Tooltip("안전 체크 높이 안에서 발밑이 부상 없이 내려설 수 있는 면(또는 반동하는 트램펄린)일 때의 외곽선 색. 외곽선 두께·투명도는 아래 공통 값을 따릅니다. 외줄 착지 강조 표시도 이 색을 씁니다.")]
            [SerializeField, ColorUsage(false)] Color safeColor = new(.08f, 1f, .3f);
            [InspectorName("비안전 착지 색상")]
            [Tooltip("안전 체크 높이 안에서 발밑에 내려서면 부상을 입을 때(부상 높이 이상 낙하·위험한 면·가로막힌 면·교육 바닥)의 외곽선 색. 외곽선 두께·투명도는 아래 공통 값을 따릅니다.")]
            [SerializeField, ColorUsage(false)] Color unsafeColor = new(1f, .18f, .12f);
            [InspectorName("외곽선 두께(m)")]
            [Tooltip("그림자 바깥 가장자리에서 안쪽으로 그리는 외곽선 폭(미터). 옷 색·안전·비안전 외곽선에 모두 적용합니다. 그림자 반지름보다 크면 반지름으로 제한합니다.")]
            [SerializeField, Range(0f, .5f)] float outlineWidth = .1f;
            [InspectorName("외곽선 투명도")]
            [Tooltip("0이면 외곽선을 그리지 않고 1이면 불투명합니다. 옷 색·안전·비안전 외곽선에 모두 적용합니다. 옷 색은 플레이어 구분을 위해 각 플레이어의 옷 색(캐릭터 > 플레이어 자리 색상)을 그대로 씁니다.")]
            [SerializeField, Range(0f, 1f)] float outlineOpacity = .9f;
            [Header("착지면 모양")]
            [InspectorName("좁은 면 기준 폭(m)")]
            [Tooltip("착지면(외줄·발판 등 박스 모양 면)의 좁은 쪽 폭이 이 값보다 좁으면, 원에서 면 밖으로 나간 부분을 잘라 면 모양대로 그림자와 외곽선을 그립니다. 이때 외곽선은 면 폭에 맞춰 자동으로 얇아집니다. 이 값 이상인 면은 아래 '넓은 면 바깥 옅게' 설정을 따릅니다.")]
            [SerializeField, Min(0)] float narrowSurfaceWidth = .5f;
            [InspectorName("넓은 면 바깥 옅게")]
            [Tooltip("켜면 좁은 면 기준 폭 이상인 착지면에서는 원 모양을 그대로 두고, 면 밖으로 나간 그림자·외곽선만 아래 불투명도로 옅게 그립니다. 끄면 넓은 면도 면 모양대로 잘라 그립니다(외곽선 두께는 그대로). 박스가 아닌 면·트램펄린은 항상 원 그대로입니다.")]
            [SerializeField] bool fadeOutsideOnWideSurface = true;
            [InspectorName("면 밖 불투명도")]
            [Tooltip("'넓은 면 바깥 옅게'를 켰을 때 착지면 밖 그림자·외곽선의 불투명도 배율. 0이면 보이지 않고 1이면 면 안과 같습니다.")]
            [SerializeField, Range(0f, 1f)] float outsideOpacity = .25f;

            [InspectorName("트램펄린 운반자에게 모든 외곽선 표시")]
            [Tooltip("켜면 트램펄린을 잡고 있는 동안 내 그림자뿐 아니라 모든 플레이어의 착지 그림자에 외곽선을 그려, 떨어지는 동료 아래로 트램펄린을 옮기기 쉽게 합니다. 관전 중이면 관전 대상이 잡고 있을 때 적용됩니다. 선명 높이 조건은 같습니다. 끄면 항상 내 그림자(관전 대상)에만 그립니다.")]
            [SerializeField] bool outlineAllForTrampolineCarrier = true;

            public float ClearHeight => Mathf.Max(0, clearHeight);
            public bool ShowIn(LandingMarkerSpace space) => space switch
            {
                LandingMarkerSpace.Performance => showInPerformance,
                LandingMarkerSpace.EscapeRoute => showInEscapeRoute,
                LandingMarkerSpace.WaitingRoom => showInWaitingRoom,
                LandingMarkerSpace.Rehearsal => showInRehearsal,
                LandingMarkerSpace.Lobby => showInLobby,
                _ => showInOtherScenes,
            };
            public float SafeCheckHeight => Mathf.Max(0, safeCheckHeight);
            public Color SafeColor => OutlineColor(safeColor);
            public Color UnsafeColor => OutlineColor(unsafeColor);
            public float BlurRange => Mathf.Max(0, blurRange);
            public float BlurSpread => Mathf.Clamp(blurSpread, 1f, 3f);
            /// <summary>색(옷 색 등)에 외곽선 투명도를 적용한 외곽선 색.</summary>
            public Color OutlineColor(Color outfit) => new(outfit.r, outfit.g, outfit.b, OutlineOpacity);
            public float OutlineWidth => Mathf.Clamp(outlineWidth, 0f, .5f);
            public float OutlineOpacity => Mathf.Clamp01(outlineOpacity);
            public bool OutlineAllForTrampolineCarrier => outlineAllForTrampolineCarrier;
            public float NarrowSurfaceWidth => Mathf.Max(0, narrowSurfaceWidth);
            public bool FadeOutsideOnWideSurface => fadeOutsideOnWideSurface;
            public float OutsideOpacity => Mathf.Clamp01(outsideOpacity);

            /// <summary>좁은 면에서 외곽선 두께의 상한: 면 반폭에 대한 비율. 띠 가운데에 그림자 바탕이 남게 한다.</summary>
            public const float NarrowOutlineShare = .35f;

            /// <summary>
            /// 박스 착지면의 반폭(m) 두 축으로 그림자 처리 방식을 고른다. 좁은 면은 자르기, 넓은 면은 설정에 따라 바깥 옅게 또는 자르기.
            /// </summary>
            public LandingSurfaceShape ShapeFor(Vector2 halfMeters) =>
                Mathf.Min(halfMeters.x, halfMeters.y) * 2 < NarrowSurfaceWidth ? LandingSurfaceShape.Clip
                : FadeOutsideOnWideSurface ? LandingSurfaceShape.FadeOutside : LandingSurfaceShape.Clip;

            /// <summary>자를 때 쓸 외곽선 두께(m). 좁은 면이면 면 반폭의 일정 비율까지만 쓴다.</summary>
            public float ClippedOutlineWidth(Vector2 halfMeters) =>
                Mathf.Min(halfMeters.x, halfMeters.y) * 2 < NarrowSurfaceWidth
                    ? Mathf.Min(OutlineWidth, Mathf.Min(halfMeters.x, halfMeters.y) * NarrowOutlineShare) : OutlineWidth;

            /// <summary>
            /// 높이 차이(m)에 따른 외곽선 구간. 안전 체크 높이 이하 = 안전 판정 색, 선명 높이 이하 = 옷 색, 그 위 = 외곽선 없음(흐린 그림자).
            /// 안전 판정 구간은 내 캐릭터(관전 대상)에게만 쓰고, 다른 플레이어는 옷 색 구간으로 취급한다.
            /// </summary>
            public LandingOutlineBand BandAt(float height) =>
                height > ClearHeight ? LandingOutlineBand.None
                : height <= SafeCheckHeight ? LandingOutlineBand.SafetyCheck : LandingOutlineBand.Outfit;

            /// <summary>높이 차이(m)를 번짐 정도로 바꾼다. 0 = 선명, 1 = 완전히 번져 보이지 않음.</summary>
            public float BlurAt(float height)
            {
                float over = height - ClearHeight;
                if (over <= 0) return 0;
                return BlurRange <= 0 ? 1 : Mathf.Clamp01(over / BlurRange);
            }
        }

        [Serializable]
        public sealed class FrameRateSettings
        {
            [InspectorName("FPS 제한 사용")]
            [Tooltip("켜면 최대 FPS를 제한합니다. 끄면 FPS 제한을 해제합니다. 플레이 중 변경도 반영되며, 빌드에는 빌드 당시 값이 포함됩니다. VSync는 실행 중 꺼집니다.")]
            [SerializeField] bool limitEnabled = true;

            [InspectorName("최대 FPS")]
            [Tooltip("초당 최대 프레임 수(FPS). 기본 60. 제한을 켰을 때만 적용됩니다.")]
            [SerializeField, Min(1)] int maxFps = 60;

            public bool LimitEnabled => limitEnabled;
            public int MaxFps => Mathf.Max(1, maxFps);
            public int TargetFrameRate => limitEnabled ? MaxFps : -1;
        }

        /// <summary>세션(방) 인원.</summary>
        [Serializable]
        public sealed class SessionSettings
        {
            [Tooltip("방 정원(명). 이 인원이 차면 더 들어오지 못한다(자동 시작은 하지 않음). 방을 만들 때 적용된다.")]
            [SerializeField, Min(1)] int maxPlayers = 4;

            [Tooltip("호스트가 게임을 시작할 수 있는 최소 인원(명, 호스트 포함). 정원보다 크면 정원을 쓴다. 기획 2(2026-10-14 PM). 1인 테스트는 개발자 모드로 한다.")]
            [SerializeField, Min(1)] int minPlayers = 2;

            public int MaxPlayers => maxPlayers;
            public int MinPlayers => Mathf.Min(minPlayers, maxPlayers);
        }

        /// <summary>런(1~N일차 + 마지막 날 다음 날 아침 쉬는 시간) 진행. 기획: 게임 흐름 2-2·2-4, 결정: run-rules.md</summary>
        [Serializable]
        public sealed class RunSettings : ISerializationCallbackReceiver
        {
            [Tooltip("이전 고정 일정 호환 설정입니다. 실제 생존 기간은 생존 점검 간격과 통과 결과로 연장됩니다.")]
            [SerializeField, HideInInspector, Min(1)] int dayCount = 3;

            [Tooltip("에디터에서 설정하는 공연 포인트 생존 점검 간격(일). 완료한 일수 기준으로 다음 아침에 검사합니다.")]
            [SerializeField, Min(1)] int performanceSurvivalIntervalDays = 2;
            [InspectorName("첫 목표에 더할 점수"), Tooltip("첫 구간에서 모든 단원이 매 공연 기본 수당만 받은 합계에 더할 점수입니다. 팀에 한 번만 더합니다.")]
            [SerializeField, Min(0)] int survivalFirstGoalBonus = 10;
            [InspectorName("다음 구간 목표 증가"), Tooltip("구간이 한 번 지날 때마다 단원 한 명, 공연 한 번에 추가로 요구하는 점수입니다.")]
            [SerializeField, Min(0)] int survivalIncreasePerMemberPerShow = 5;
            [InspectorName("초과 점수 인정 한도 (%)"), Tooltip("직전 구간에서 목표를 넘긴 점수를 다음 목표의 몇 %까지 인정할지 정합니다. 팀 누적은 전부 유지됩니다.")]
            [SerializeField, Range(0, 100)] int survivalCarryPercent = 25;
            [Tooltip("신체복구비 선차감 뒤 참가자에게 보장하는 최소 공연 포인트.")]
            [SerializeField, Min(0)] int performanceMinimumAllowance = 10;

            [Tooltip("하루 공연 횟수(회). 공연 사이마다 쉬는 시간, 마지막 공연 뒤 밤 정비. 기획 2.")]
            [SerializeField, Min(1)] int performancesPerDay = 2;

            [Tooltip("1일차 공연 순서(묘기 이름, 고정). 2일차부터는 밤 정비 때 정하는 세트리스트를 쓴다. M2: 외줄타기 → 외줄타기(2026-10-29 사용자, Task-079).")]
            [SerializeField] string[] firstDayTricks = { "Tightrope", "Tightrope" };

            [Tooltip("2일차부터 스케줄표로 정하지 않은 공연에 쓰는 묘기. M2: 스케줄표 편성 보류 동안 외줄타기 고정(Task-079).")]
            [SerializeField] string defaultTrick = "Tightrope";

            [Tooltip("쉬는 시간 길이(초). 아침·공연 사이 공통. 시작하자마자 흐른다(M2, 안전한 곳 없음). 기획 5분 = 300.")]
            [SerializeField, HideInInspector, Min(1f)] float restDuration = 300f;

            [Tooltip("가이드 쉬는 시간 길이(초). 1일차 첫 공연 뒤 쉬는 시간. 기획 미정(플레이테스트로 결정) — 임시 300.")]
            [SerializeField, HideInInspector, Min(1f)] float guideRestDuration = 300f;

            [Header("시간대별 실제 제한시간 · 다음 단계 진입부터 적용")]
            [Tooltip("하루 첫 공연 전 아침 쉬는 시간의 제한시간·탐색 잠금.")]
            [SerializeField, InspectorName("아침 쉬는 시간")] RestTimeLimitSettings morningRest;
            [Tooltip("공연과 공연 사이 낮 쉬는 시간의 제한시간·탐색 잠금.")]
            [SerializeField, InspectorName("낮 쉬는 시간")] RestTimeLimitSettings noonRest;
            [Tooltip("1일차 첫 공연 뒤 안내가 나오는 가이드 쉬는 시간의 제한시간·탐색 잠금.")]
            [SerializeField, InspectorName("첫날 가이드 쉬는 시간")] RestTimeLimitSettings guideRest;
            [Tooltip("하루 마지막 공연 뒤 밤 정비 시간의 제한시간·탐색 잠금.")]
            [SerializeField, InspectorName("밤 정비")] RestTimeLimitSettings nightMaintenance;
            [SerializeField, HideInInspector] bool timeLimitsMigrated;

            /// <summary>단계 진입 때 적용하는 실제 제한시간. 무제한이어도 초 값은 유한하게 보관한다.</summary>
            [Serializable]
            public sealed class RestTimeLimitSettings
            {
                [Tooltip("켜면 이 시간대는 시간이 다 되어도 끝나지 않는다. 아래 초 값은 무시된다.")]
                [SerializeField, InspectorName("제한 없음")] bool unlimited;
                [Tooltip("제한 없음이 꺼져 있을 때 사용하는 실제 초. 하루 시계의 시작·끝 시각과 별개입니다.")]
                [SerializeField, Min(1f), InspectorName("제한시간(초)")] float seconds = 300f;

                [Tooltip("이 시간대에 탐색 통로의 문을 잠그고 탐색 구역 전원을 차단합니다. 플레이 중 변경도 즉시 반영됩니다.")]
                [SerializeField, InspectorName("탐색 잠금")] bool explorationLocked;

                public RestTimeLimitSettings() { }
                public RestTimeLimitSettings(bool unlimited, float seconds = 300f)
                { this.unlimited = unlimited; this.seconds = seconds; }

                public bool Unlimited => unlimited;
                public bool ExplorationLocked => explorationLocked;
                public float Seconds => float.IsNaN(seconds) || float.IsInfinity(seconds) ? 300f : Mathf.Max(1f, seconds);
            }

            // 기존 에셋은 Unity가 비어 있는 인라인 객체를 만들기 전에 저장한 공통/가이드 값을 이관한다.
            void EnsureTimeLimits()
            {
                if (!timeLimitsMigrated)
                {
                    morningRest = new RestTimeLimitSettings(false, restDuration);
                    noonRest = new RestTimeLimitSettings(false, restDuration);
                    guideRest = new RestTimeLimitSettings(false, guideRestDuration);
                    nightMaintenance = new RestTimeLimitSettings(false);
                    timeLimitsMigrated = true;
                }
                morningRest ??= new RestTimeLimitSettings(false, restDuration);
                noonRest ??= new RestTimeLimitSettings(false, restDuration);
                guideRest ??= new RestTimeLimitSettings(false, guideRestDuration);
                nightMaintenance ??= new RestTimeLimitSettings(false);
            }

            public void OnBeforeSerialize() => EnsureTimeLimits();
            public void OnAfterDeserialize() => EnsureTimeLimits();

            [Tooltip("소집 경보 시점(초). 쉬는 시간이 이만큼 남으면 경보를 울린다. 기획 1분 = 60.")]
            [SerializeField, Min(0f)] float recallAlarmLeadTime = 60f;

            [Tooltip("공연 실패 확정 뒤 묘기 화면을 비추는 시간(초). 이 시간이 지나야 다음 시간대·공간으로 넘어간다. 0이면 바로 넘어간다. 2026-10-19 PM 2초.")]
            [SerializeField, Min(0f)] float failedPerformanceHold = 2f;

            [Tooltip("공연(외줄·인간대포 전 난이도) 첫 생존 도착 뒤 정산까지 기다리는 여유 시간(초). 그동안 상단에 남은 초를 알리고, 도착한 생존자를 모두 완주로 정산한다. 0이면 바로 정산. 2026-11-13 사용자 5초.")]
            [SerializeField, Min(0f)] float finishGraceSeconds = 5f;

            [Tooltip("공연 중 생존자가 1명만 남았을 때 그 플레이어에게 띄우는 공연 포기 선택의 대기 시간(초). 선택이 없으면 계속하기로 처리한다. 2026-11-13 사용자 5초.")]
            [SerializeField, Min(1f)] float forfeitPromptSeconds = 5f;

            public int DayCount => dayCount;
            public int PerformanceSurvivalIntervalDays => Mathf.Max(1, performanceSurvivalIntervalDays);
            public int PerformanceMinimumAllowance => Mathf.Max(0, performanceMinimumAllowance);

            public long PerformanceSurvivalGoal(int checkpoint, int teamSize)
            {
                if (checkpoint < 1 || teamSize is < 2 or > 4) return 0;
                decimal perMemberPerShow = PerformanceMinimumAllowance
                    + (decimal)(checkpoint - 1) * Mathf.Max(0, survivalIncreasePerMemberPerShow);
                decimal goal = perMemberPerShow * teamSize * PerformancesPerDay * PerformanceSurvivalIntervalDays
                    + Mathf.Max(0, survivalFirstGoalBonus);
                return (long)System.Math.Min(goal, long.MaxValue);
            }

            public long PerformanceSurvivalCredit(long surplus, long nextGoal)
                => System.Math.Min(System.Math.Max(0, surplus),
                    (long)((decimal)nextGoal * Mathf.Clamp(survivalCarryPercent, 0, 100) / 100));
            public int PerformancesPerDay => performancesPerDay;
            public RestTimeLimitSettings MorningRest { get { EnsureTimeLimits(); return morningRest; } }
            public RestTimeLimitSettings NoonRest { get { EnsureTimeLimits(); return noonRest; } }
            public RestTimeLimitSettings GuideRest { get { EnsureTimeLimits(); return guideRest; } }
            public RestTimeLimitSettings NightMaintenance { get { EnsureTimeLimits(); return nightMaintenance; } }
            public float RestDuration => NoonRest.Seconds;
            public float GuideRestDuration => GuideRest.Seconds;

            public bool IsExplorationLocked(CurtainCall.Campaign.CampaignSnapshot state) => state.Phase switch
            {
                CurtainCall.Campaign.CampaignPhase.Night => NightMaintenance.ExplorationLocked,
                CurtainCall.Campaign.CampaignPhase.RestTime => TimeLimit(state.Rest).ExplorationLocked,
                _ => false,
            };

            public RestTimeLimitSettings TimeLimit(CurtainCall.Campaign.RestKind rest) => rest switch
            {
                CurtainCall.Campaign.RestKind.Morning => MorningRest,
                CurtainCall.Campaign.RestKind.Guide => GuideRest,
                _ => NoonRest,
            };
            public float RecallAlarmLeadTime => recallAlarmLeadTime;
            public float FailedPerformanceHold => failedPerformanceHold;
            public float FinishGraceSeconds => float.IsFinite(finishGraceSeconds) ? Mathf.Max(0f, finishGraceSeconds) : 5f;
            public float ForfeitPromptSeconds => float.IsFinite(forfeitPromptSeconds) ? Mathf.Max(1f, forfeitPromptSeconds) : 5f;

            /// <summary>1일차 <paramref name="index"/>번째(0부터) 공연 묘기. 없으면 빈 문자열.</summary>
            public string FirstDayTrick(int index) =>
                firstDayTricks != null && index >= 0 && index < firstDayTricks.Length ? firstDayTricks[index] : "";

            /// <summary>2일차부터 편성되지 않은 공연의 묘기.</summary>
            public string DefaultTrick => string.IsNullOrEmpty(defaultTrick) ? "Tightrope" : defaultTrick;
        }

        /// <summary>팔 개수와 관계없는 기물 소지 개수. 결정: injury-rules.md #8 (2026-10-28)</summary>
        [Serializable]
        public sealed class ItemCarrySettings
        {
            [Tooltip("신체 상태와 관계없이 지닐 수 있는 기물(개). 기본 2. 배낭·외팔 슬롯 감소 없음.")]
            [FormerlySerializedAs("twoArmSlots")]
            [SerializeField, Min(0)] int baseSlots = 2;

            public int BaseSlots => Mathf.Max(0, baseSlots);
        }

        /// <summary>캐릭터 몸과 일반 이동(플랫폼).</summary>
        [Serializable]
        public sealed class CharacterSettings
        {
            [Tooltip("플랫폼 위 이동 속도(m/s, 8방향 일반 이동). 2026-10-03 PM 테스트 값 3.")]
            [SerializeField, Min(0f)] float freeMoveSpeed = 3f;

            [Tooltip("코스 방향 걷기 속도(m/s, 앞뒤로만 걷는 줄타기 이동). 외줄 세팅에서 옮김(값 그대로, 2026-10-14 PM). 기획 0.5.")]
            [SerializeField, Min(0f)] float courseMoveSpeed = 0.5f;

            [Tooltip("점프 높이(m, 발 기준 최고점). 공중 시간은 이 값과 중력으로 정해진다. 다리를 잃으면 신체 손상 · 점프 높이 배율을 곱한다. 외줄 세팅에서 옮김(값 그대로, 2026-10-14 PM). 0.8.")]
            [SerializeField, Min(0f)] float jumpHeight = 0.8f;

            [Tooltip("플랫폼 위에서 이동 방향으로 몸을 돌리는 속도(도/초).")]
            [SerializeField, Min(0f)] float turnSpeed = 720f;

            [Tooltip("중력 크기(m/s²). 기획 기준 9.81. 점프 높이·공중 시간도 이 값으로 계산한다.")]
            [SerializeField, Min(0.1f)] float gravity = 9.81f;

            [Tooltip("몸통(충돌 캡슐) 높이(m). 2026-10-03 기준 1.5. ⚠ 모델 맞춤 키(1.73)와 다르다 — 모델 작업(017)에서 확정.")]
            [SerializeField, Min(0.1f)] float capsuleHeight = 1.5f;

            [Tooltip("몸통(충돌 캡슐) 지름(m). 2026-10-03 기준 0.6. 높이보다 클 수 없다.")]
            [SerializeField, Min(0.05f)] float capsuleDiameter = 0.6f;

            [Tooltip("모델을 맞출 캐릭터 키(m). 기획 1.73. ⚠ 캡슐 높이(1.5)와 다르다 — 모델 작업(017)에서 확정. 모델을 끼울 때 적용된다.")]
            [SerializeField, Min(0.1f)] float modelHeight = 1.73f;

            [Tooltip("몸통으로 래그돌 같은 물체를 밀 때 주는 속도(m/s). 0이면 밀지 않는다.")]
            [SerializeField, Min(0f)] float pushSpeed = 2f;

            [Tooltip("다른 플레이어와 닿을 때 남기는 틈(m).")]
            [SerializeField, Min(0f)] float playerGap = 0.05f;

            [Tooltip("달리기(LShift 홀드) 이동 속도 배율(×). 플랫폼 걷기 속도에 곱한다. 2026-10-19 PM 1.5. 플레이 중 바꾸면 바로 반영.")]
            [SerializeField, Range(1f, 5f)] float sprintSpeedMultiplier = 1.5f;

            [Tooltip("앉기(LCtrl 홀드) 이동 속도 배율(×). 플랫폼 걷기 속도에 곱한다. 2026-10-19 PM 0.5. 플레이 중 바꾸면 바로 반영.")]
            [SerializeField, Range(0.05f, 1f)] float crouchSpeedMultiplier = 0.5f;

            [Tooltip("앉았을 때 높이 비율(0~1, 몸통 캡슐 높이 기준). 발은 고정하고 겉모습·충돌 높이·1인칭 눈높이를 함께 낮춘다. 2026-10-19 PM 0.6. 플레이 중 바꾸면 바로 반영.")]
            [SerializeField, Range(0.2f, 1f)] float crouchHeightRatio = 0.6f;

            [Header("플레이어 자리 색상")]
            [InspectorName("플레이어 1 색상")]
            [Tooltip("첫 번째 자리(0번) 플레이어 색상. 자리가 정해지지 않았거나 범위를 벗어나면 이 색상을 쓴다. 기본 빨강.")]
            [SerializeField] Color playerColorRed = Color.red;

            [InspectorName("플레이어 2 색상")]
            [Tooltip("두 번째 자리(1번) 플레이어 색상. 기본 파랑.")]
            [SerializeField] Color playerColorBlue = Color.blue;

            [InspectorName("플레이어 3 색상")]
            [Tooltip("세 번째 자리(2번) 플레이어 색상. 기본 노랑.")]
            [SerializeField] Color playerColorYellow = Color.yellow;

            [InspectorName("플레이어 4 색상")]
            [Tooltip("네 번째 자리(3번) 플레이어 색상. 기본 초록.")]
            [SerializeField] Color playerColorGreen = Color.green;

            /// <summary>자리 번호(0부터)의 표시 색상. 미배정·범위 밖은 첫 번째 색상을 쓴다.</summary>
            public Color GetPlayerColor(int slot) => slot switch
            {
                1 => playerColorBlue,
                2 => playerColorYellow,
                3 => playerColorGreen,
                _ => playerColorRed,
            };

            public float FreeMoveSpeed => freeMoveSpeed;
            public float CourseMoveSpeed => courseMoveSpeed;
            public float JumpHeight => jumpHeight;
            public float TurnSpeed => turnSpeed;
            public float Gravity => gravity;
            public float CapsuleHeight => capsuleHeight;
            public float CapsuleRadius => Mathf.Min(capsuleDiameter, capsuleHeight) * 0.5f;
            public float ModelHeight => modelHeight;
            public float PushSpeed => pushSpeed;
            public float PlayerGap => playerGap;
            public float SprintSpeedMultiplier => sprintSpeedMultiplier;
            public float CrouchSpeedMultiplier => crouchSpeedMultiplier;
            public float CrouchHeightRatio => crouchHeightRatio;
        }

        [Serializable]
        public sealed class InteractionSettings
        {
            [SerializeField, Min(.1f), Tooltip("일반 물체 잡기·탑승·버튼·도구 접촉의 공통 거리(m). 플레이어 몸 중심과 대상의 실제 상호작용 지점 사이 3차원 거리이며 벽/층으로 가려지면 닿지 않는다. 팔 부상 배율은 별도 적용. 기본 2.5m.")]
            float distance = 2.5f;
            [InspectorName("구조 대상 먼저 선택"), Tooltip("F를 처음 누를 때 구조할 동료를 일반 물건보다 먼저 선택한다. 끄면 구조 대상도 일반 물건과 함께 가까운 순서로 선택한다. 이미 잡거나 사용 중인 대상은 항상 우선하며 F 한 번에는 하나만 반응한다. 기본 켬.")]
            [SerializeField] bool prioritizeRescue = true;
            [InspectorName("대기실 기물 거리 배율"), Tooltip("대기실 탐색 기물(벽·문·단서·상자·TV 등)에 다가가야 하는 수평 거리에만 곱하는 배율. 높이를 포함한 3차원 거리는 공통 거리 그대로 본다(머리 위 낙서·환풍구). 공연·로비·탈출로에는 적용하지 않는다. 기본 0.5(2.5m의 절반 1.25m, 2026-11-15).")]
            [SerializeField, Range(.1f, 1f)] float waitingRoomScale = .5f;
            public float Distance => Mathf.Max(.1f, distance);
            public float WaitingRoomScale => Mathf.Clamp(waitingRoomScale, .1f, 1f);
            public bool PrioritizeRescue => prioritizeRescue;
        }

        [Serializable]
        public sealed class AirControlSettings
        {
            [SerializeField, Min(0f), Tooltip("일반 점프·낙하의 수평 이동 속도 및 봉·대포·트램펄린 비행 중 입력으로 더하는 수평 조절 속도(m/s). 공중에는 Shift 달리기 배율을 적용하지 않으며, 기물 발사 속도와는 별개다.")]
            float speed = 4f;
            [Tooltip("봉·대포·트램펄린 비행의 수평 조절이 입력 방향을 따라가는 반응 시간(초). 작을수록 빠르게 방향을 바꾼다. 기본 0.1초.")]
            [SerializeField, Min(.001f)] float responseSeconds = .1f;
            [SerializeField, Min(0f), Tooltip("봉 도약 직후 반동을 주던 W/S가 공중 조절로 겹치지 않는 유예.")]
            float pumpReleaseGrace = .15f;
            public float Speed => Mathf.Max(0f, speed);
            public float ResponseSeconds => Mathf.Max(.001f, responseSeconds);
            public float PumpReleaseGrace => Mathf.Max(0f, pumpReleaseGrace);
        }

        /// <summary>입력 판정.</summary>
        [Serializable]
        public sealed class InputSettings
        {
            [Tooltip("착지 직전 점프 입력을 받아두는 공통 시간(초). 일반 바닥과 외줄에 동일하게 적용한다.")]
            [SerializeField, Min(0f)] float jumpInputBuffer = .15f;
            public float JumpInputBuffer => Mathf.Max(0f, jumpInputBuffer);
            [Tooltip("상호작용 키를 이 시간(초) 이상 누르면 '길게'(목마 해제 등). 기획 값이 없어 튜닝값 0.5.")]
            [SerializeField, Min(0.05f)] float longPressTime = 0.5f;

            public float LongPressTime => longPressTime;
        }

        /// <summary>균형 게이지 공통 규칙. 규칙: Harness/Project/Decisions/tightrope-balance.md</summary>
        [Serializable]
        public sealed class BalanceSettings
        {
            [Tooltip("중앙에서 이 값(±, 게이지 ±100 기준)까지 초록. 외줄 고도화 초기값 30.")]
            [SerializeField, Range(0f, 100f)] float greenLimit = 30f;

            [Tooltip("초록 바깥부터 이 값(±)까지 노란 경고 구간. 노랑은 느리게, 빨강은 정상 속도로 추락 게이지가 쌓인다. 초기값 50.")]
            [SerializeField, Range(0f, 100f)] float warningLimit = 50f;

            [Tooltip("빨강에 이 시간(초) 이상 머물면 추락. 기획 확정 2초.")]
            [SerializeField, Min(0.05f)] float fallTime = 2f;
            [Tooltip("노란 구간 추락 게이지 누적 속도(빨강=1). 초기 테스트 1/3. 초록에서는 회복 속도에 따라 서서히 줄인다.")]
            [SerializeField, Range(0f, 1f)] float warningFallRate = 1f / 3f;

            [Tooltip("줄 위 초록 구간에서 초당 회복하는 추락 바의 비율(0~1). 0.25 = 초당 25%, 50% 위험은 2초에 회복. 공중에서는 회복하지 않는다.")]
            [SerializeField, Range(0f, 1f)] float greenRecoveryRate = .25f;

            [Tooltip("균형 보정(A/D)을 끝까지 눌렀을 때 바늘이 움직이는 양(초당). 외줄 고도화 초기값 85(이전 60).")]
            [SerializeField, Min(0f)] float correctionSpeed = 85f;

            [Tooltip("걷는 중 자연 흔들림(초당). 기획 15.")]
            [SerializeField, Min(0f)] float movingSway = 15f;

            [Tooltip("서 있을 때 자연 흔들림(초당). 기획 5.")]
            [SerializeField, Min(0f)] float idleSway = 5f;

            [Tooltip("흔들림 방향이 바뀌는 간격(초). x~y 사이에서 랜덤. 기획 1~2초.")]
            [SerializeField] Vector2 swayDirectionInterval = new(1f, 2f);

            [Tooltip("기울기 가속: 초당 (현재 균형값 × 이 값)만큼 바깥으로 민다. 많이 기울수록 빨리 넘어간다. 기획 0.5.")]
            [SerializeField, Min(0f)] float tiltAcceleration = 0.5f;

            public float GreenLimit => Mathf.Clamp(greenLimit, 0f, 100f);
            public float WarningLimit => Mathf.Clamp(warningLimit, GreenLimit, 100f);
            public float FallTime => fallTime;
            public float WarningFallRate => Mathf.Clamp01(warningFallRate);
            public float GreenRecoveryRate => Mathf.Clamp01(greenRecoveryRate);
            public float CorrectionSpeed => correctionSpeed;
            public float MovingSway => movingSway;
            public float IdleSway => idleSway;
            public Vector2 SwayDirectionInterval => swayDirectionInterval;
            public float TiltAcceleration => tiltAcceleration;

            internal void Validate()
            {
                if (swayDirectionInterval.x < 0.05f) swayDirectionInterval.x = 0.05f;
                if (swayDirectionInterval.y < swayDirectionInterval.x) swayDirectionInterval.y = swayDirectionInterval.x;
            }
        }

        /// <summary>겉모습 연출(판정과 무관).</summary>
        [Serializable]
        public sealed class PresentationSettings
        {
            [Header("이동 애니메이션")]
            [InspectorName("걷기 모션 기준 속도"), Tooltip("걷기 애니메이션을 1배속으로 재생할 실제 이동 속도(m/s). 실제 이동이 느려지면 발동작도 함께 느려진다. 게임 이동 속도는 바꾸지 않는다.")]
            [SerializeField, Min(.01f)] float walkAnimationSpeed = 3f;
            [InspectorName("달리기 모션 기준 속도"), Tooltip("달리기 애니메이션의 1배속 기준(m/s). 이동·부상 설정 변경에 맞춰 발동작 속도만 조정한다.")]
            [SerializeField, Min(.01f)] float runAnimationSpeed = 6f;
            [InspectorName("앉아 걷기 모션 기준 속도"), Tooltip("앉아 걷기 애니메이션의 1배속 기준(m/s). 충돌 높이와 이동 속도에는 영향이 없다.")]
            [SerializeField, Min(.01f)] float crouchAnimationSpeed = 1.5f;
            [InspectorName("외줄 걷기 모션 기준 속도"), Tooltip("외줄 걷기 애니메이션의 1배속 기준(m/s). 뒤로 이동하면 발동작도 뒤로 재생한다. 줄 이동·균형 규칙은 바꾸지 않는다.")]
            [SerializeField, Min(.01f)] float ropeAnimationSpeed = .5f;
            [InspectorName("외줄 이동 동작 템포"), Tooltip("보폭과 손을 다시 잡는 간격, 이동 클립의 재생 속도를 함께 조절한다. 낮출수록 동작이 느려지며 코스 이동 속도는 유지한다.")]
            [SerializeField, Range(.5f, 1f)] float ropeMotionTempo = .55f;
            public float RopeMotionTempo => Mathf.Clamp(ropeMotionTempo, .5f, 1f);
            [InspectorName("기어가기 모션 기준 속도"), Tooltip("부상 후 기어가기 애니메이션의 1배속 기준(m/s). 남은 팔의 동작 속도를 실제 이동량에 맞춘다.")]
            [SerializeField, Min(.01f)] float crawlAnimationSpeed = 1.5f;
            public float LocomotionAnimationSpeed(string motion) => Mathf.Max(.01f, motion switch
            {
                "Run" => runAnimationSpeed, "CrouchWalk" => crouchAnimationSpeed,
                "Tightrope" => ropeAnimationSpeed, "Crawl" => crawlAnimationSpeed,
                _ when motion != null && motion.StartsWith("ItemCrawl") => crawlAnimationSpeed,
                _ => walkAnimationSpeed,
            });

            [Serializable]
            public sealed class InteractionAnimationPolicy
            {
                [Tooltip("애니메이션 중 이동과 점프 허용")]
                [SerializeField] bool allowMovement;
                [Tooltip("재생 중 다음 상호작용을 즉시 허용")]
                [SerializeField] bool allowInterrupt;
                public bool AllowMovement => allowMovement;
                public bool AllowInterrupt => allowInterrupt;
            }

            [Header("상호작용 애니메이션")]
            [Tooltip("때리기·부수기 상호작용 애니메이션 중 허용할 동작.")]
            [SerializeField] InteractionAnimationPolicy strike = new();
            [Tooltip("레버·버튼 등 조작 상호작용 애니메이션 중 허용할 동작.")]
            [SerializeField] InteractionAnimationPolicy manipulate = new();
            [Tooltip("당기기 상호작용 애니메이션 중 허용할 동작.")]
            [SerializeField] InteractionAnimationPolicy pull = new();
            [Tooltip("열쇠로 여는 상호작용 애니메이션 중 허용할 동작.")]
            [SerializeField] InteractionAnimationPolicy key = new();
            [Tooltip("바닥 또는 배송구의 기물 줍기")]
            [SerializeField] InteractionAnimationPolicy pickup = new();
            public InteractionAnimationPolicy InteractionPolicy(int kind) => kind switch
            {
                0 => strike, 1 => manipulate, 2 => pull, 3 => key, 4 => pickup, _ => manipulate
            };
            [Tooltip("균형이 끝(±100)일 때 몸 기울기(도).")]
            [SerializeField, Range(0f, 90f)] float maxTiltAngle = 25f;

            [Tooltip("몸 기울기가 목표를 따라가는 빠르기. 클수록 바로, 작을수록 부드럽게.")]
            [SerializeField, Min(0.1f)] float tiltFollowSharpness = 10f;

            [Tooltip("추락해 래그돌로 무너질 때 기울어 있던 쪽으로 밀어 주는 속도(m/s). 0이면 그냥 무너진다.")]
            [SerializeField, Min(0f)] float ragdollTiltPush = 1.5f;

            [Tooltip("줄에 매달린 외형의 추가 흔들림 최대 각도(도). 0이면 추가 흔들림 없음. 판정·버티기 시간에는 영향 없음.")]
            [SerializeField, Range(0f, 45f)] float ropeHangSwayAngle = 18f;

            [Tooltip("봉·그네·리프트에 매달린 외형의 추가 흔들림 최대 각도(도). 장치 자체 운동과 별개.")]
            [SerializeField, Range(0f, 45f)] float poleHangSwayAngle = 12f;

            public float RopeHangSwayAngle => Mathf.Clamp(ropeHangSwayAngle, 0f, 45f);
            public float PoleHangSwayAngle => Mathf.Clamp(poleHangSwayAngle, 0f, 45f);
            public float MaxTiltAngle => maxTiltAngle;
            public float TiltFollowSharpness => tiltFollowSharpness;
            public float RagdollTiltPush => ragdollTiltPush;
        }

        /// <summary>온라인 동기화.</summary>
        [Serializable]
        public sealed class SyncSettings
        {
            [Tooltip("균형 값이 이만큼(게이지 ±100 기준) 바뀌어야 다른 화면에 다시 보낸다. 작을수록 기울기가 촘촘히 맞고 전송이 늘어난다.")]
            [SerializeField, Min(0f)] float balanceSendThreshold = 0.5f;

            public float BalanceSendThreshold => balanceSendThreshold;
        }

        /// <summary>
        /// 묘기 재시작 때 잃은 부위를 어떻게 할지(프로토타입 시험용).
        /// 폐기 예정(2026-10-14): 기획상 묘기 재시작이 없고 사망자는 다음 시간대에 외팔 상태로 부활한다(injury-rules.md #4).
        /// 외줄 실패 후 재시작(<c>TightropeRun</c>)이 사라질 때(4단계) 함께 지운다.
        /// </summary>
        public enum BodyRestartRecovery
        {
            /// <summary>살아 있던 사람은 잃은 부위 그대로, 사망한 사람만 온전한 몸으로(정식 규칙과 같음).</summary>
            KeepSurvivors = 0,
            /// <summary>모두 온전한 몸으로.</summary>
            RestoreAll = 1,
        }

        /// <summary>신체 손상(팔·다리). 규칙: Harness/Project/Decisions/body-damage.md</summary>
        [Serializable]
        public sealed class BodyDamageSettings
        {
            [Header("공통 위험물·낙하")]
            [InspectorName("위험물 피해 간격"), Tooltip("한 플레이어가 일반 위험물로 다시 다칠 수 있는 최소 간격(초). 서로 다른 톱·일반 화염도 이 간격을 공유한다. 즉사형 위험물에는 적용하지 않는다. 기본 1초.")]
            [SerializeField, Min(0f)] float hazardHitCooldown = 1f;
            [InspectorName("일반 위험물 절단 개수"), Tooltip("톱·일반 화염 등에 한 번 다칠 때 잃는 사지 수(개, 1~4). 정해진 절단 순서대로 적용하며 남은 사지를 모두 잃으면 사망한다. 즉사형 화염은 별도다. 기본 1개.")]
            [SerializeField, Range(1, 4)] int hazardCutCount = 1;
            [InspectorName("부상 낙하 높이"), Tooltip("낙하 최고점에서 착지한 발 위치까지의 높이 차이가 이 값 이상이면 낙하 부상(m). 일반 바닥·외줄에서 바닥으로 추락·대포 착지에 공통 적용. 신발 반동이 먼저 성공하면 피해를 막는다. 기본 5m. 사망 낙하 높이 미만에서 사지 손실을 적용한다.")]
            [SerializeField, Min(0f)] float fallInjuryHeight = 5f;
            [InspectorName("낙하 부상 절단 개수"), Tooltip("부상 높이 이상·사망 높이 미만으로 착지할 때 잃는 사지 수(개, 1~4). 이미 다친 상태에서는 남은 사지를 모두 잃어 사망할 수 있다. 기본 2개.")]
            [SerializeField, Range(1, 4)] int fallInjuryCutCount = 2;
            [InspectorName("사망 낙하 높이"), Tooltip("이 높이 이상 떨어져 착지하면 사망(m). 실제 적용값은 부상 낙하 높이보다 낮아지지 않는다. 신발이나 트램펄린 반동이 먼저 성공하면 피해를 막는다. 기본 15m. 월드 Y 좌표가 아니라 낙하 최고점과 착지점의 높이 차이다.")]
            [SerializeField, Min(0f)] float fallDeathHeight = 15f;
            [InspectorName("월드 Y 즉사 기준"), Tooltip("플레이어 발 위치의 절대 월드 Y 좌표가 이 값 이하이면 착지를 기다리지 않고 사망 판정한다(m). 기본 -15. 낙하거리 기준(부상 5m·사망 15m)과 별개이며, 외줄·안전 착지대·반동 장비의 착지 보호로 막지 않는다. 사망 후 튜토리얼 복귀 등 기존 공통 복구 정책은 유지한다.")]
            [SerializeField] float worldDeathY = -15f;
            [SerializeField, InspectorName("외줄 착지 낙하 피해 면제")]
            [Tooltip("실제로 외줄 위에 정상 착지하면 높이에 관계없이 낙하 부상·사망 없이 줄을 탄다. 모든 씬 공통. 줄에서 떨어져 아래 바닥에 착지한 경우에는 일반 낙하 높이 기준을 적용한다. 기본 켬.")]
            bool safeRopeLanding = true;
            [SerializeField, InspectorName("안전 착지대 낙하 피해 면제")]
            [Tooltip("안전 착지대(HumanCannonLandingZone)의 실제 윗면에 착지하면 높이와 관계없이 낙하 피해를 받지 않는다. 대포·봉·일반 낙하 모두 공통이며 기존 부상을 회복하지 않는다. 일반 바닥·착지대 밖·비활성 착지대와 직접 위험물은 보호하지 않는다. 기본 켬.")]
            bool safeLandingZones = true;
            public float HazardHitCooldown => Mathf.Max(0f, hazardHitCooldown);
            public int HazardCutCount => Mathf.Clamp(hazardCutCount, 1, 4);
            public int FallInjuryCutCount => Mathf.Clamp(fallInjuryCutCount, 1, 4);
            public float FallInjuryHeight => Mathf.Max(0f, fallInjuryHeight);
            public float FallDeathHeight => Mathf.Max(FallInjuryHeight, fallDeathHeight);
            public float WorldDeathY => float.IsFinite(worldDeathY) ? worldDeathY : -15f;
            public bool SafeRopeLanding => safeRopeLanding;
            public bool SafeLandingZones => safeLandingZones;

            [Tooltip("[폐기 예정] 외줄 묘기 재시작 때 잃은 부위 처리(프로토타입 시험용). 기획상 재시작이 없어 외줄 재시작이 사라지면 지운다. 생존자 유지 = 살아 있던 사람은 그대로·사망자만 복구, 모두 복구 = 전원 온전한 몸.")]
            [SerializeField] BodyRestartRecovery restartRecovery = BodyRestartRecovery.KeepSurvivors;

            [Header("모든 씬 공통 부상 이동·매달리기")]
            [Tooltip("다리 하나를 잃었을 때 이동 속도 배율. 기본 0.9.")]
            [SerializeField, Range(0f, 1f)] float exploreOneLegMoveSpeed = .9f;

            [Tooltip("팔을 잃은 플레이어의 매달림 시간 배율. 기본 0.5 (봉 30초 → 15초).")]
            [SerializeField, Range(.1f, 1f)] float injuredHangTimeMultiplier = .5f;

            [Header("두 다리를 잃었을 때 (기어가기)")]
            [Tooltip("기어갈 때 이동 속도 배율. 기본 0.65.")]
            [SerializeField, Range(0f, 1f)] float crawlSpeedMultiplier = .65f;

            [Tooltip("기어갈 때 제자리 점프를 할 수 있는지. 기획상 금지 규칙 없음 — 기본 가능(2026-10-04 PM).")]
            [SerializeField] bool crawlCanJump = true;

            [Tooltip("기어갈 때 옆줄 이동(점프)을 할 수 있는지. 기획상 금지 규칙 없음 — 기본 가능(2026-10-04 PM).")]
            [SerializeField] bool crawlCanLaneJump = true;

            [Tooltip("기어갈 때 충돌 몸통(캡슐) 높이(m). 서 있을 때는 게임 기본 세팅 · 캐릭터의 캡슐 높이. 임시값 0.9.")]
            [SerializeField, Min(0.1f)] float crawlCapsuleHeight = 0.9f;

            [Header("잘린 부위 연출 (판정과 무관)")]
            [Tooltip("잘린 팔·다리가 몸 바깥쪽으로 날아가는 속도(m/s). 임시값 3.")]
            [SerializeField, Min(0f)] float limbFlingSpeed = 3f;

            [Tooltip("잘린 팔·다리가 위로 튀는 속도(m/s). 임시값 2.5.")]
            [SerializeField, Min(0f)] float limbFlingUpSpeed = 2.5f;

            [Tooltip("잘린 팔·다리가 도는 속도(라디안/초, 랜덤 방향). 임시값 8.")]
            [SerializeField, Min(0f)] float limbSpin = 8f;

            [Tooltip("잘린 부위에 Rigidbody가 없을 때 붙이는 질량(kg). 임시값 1.")]
            [SerializeField, Min(0.01f)] float limbMass = 1f;

            [Tooltip("잘린 부위가 사라지기까지 시간(초). 0이면 묘기 재시작까지 남는다.")]
            [SerializeField, Min(0f)] float limbLifetime = 0f;

            [Header("혈흔 연출 (판정과 무관, Task-090)")]
            [Tooltip("절단 순간 잘린 부위에서 혈흔이 튀는 연출과 부상에 따른 피 묻은 의상을 게임 전체에서 쓸지. 끄면 의상은 처음 상태를 유지하고, 모든 플레이어에게 보이지 않고 게임 설정 화면의 '혈흔 연출 표시' 항목도 사라진다.")]
            [SerializeField] bool bloodEffectEnabled = true;

            [Tooltip("혈흔 방울 양 배율(×). 파티클 프리팹(Resources/Effects/Blood/BloodSpurt)의 방출 수에 곱한다.")]
            [SerializeField, Range(0.1f, 3f)] float bloodAmount = 1f;

            [Tooltip("잘린 부위에서 피가 뿜어지는 시간(초). 처음 한 번 크게 튀고 이 시간 동안 약하게 이어진다.")]
            [SerializeField, Range(0.1f, 3f)] float bloodSpurtDuration = 0.8f;

            public BodyRestartRecovery RestartRecovery => restartRecovery;
            public float ExploreOneLegMoveSpeed => exploreOneLegMoveSpeed;
            public float MoveMultiplier(int lostLegs) => lostLegs <= 0 ? 1f : lostLegs == 1 ? exploreOneLegMoveSpeed : crawlSpeedMultiplier;
            public float ReachMultiplier(int lostArms) => 1f;
            public float JumpHeightForLostLegs(int lostLegs) => 1f;
            public float HangSeconds(float baseSeconds, int lostArms) =>
                lostArms <= 0 ? baseSeconds : baseSeconds * Mathf.Clamp(injuredHangTimeMultiplier, .1f, 1f);
            public float CrawlSpeedMultiplier => crawlSpeedMultiplier;
            public bool CrawlCanJump => crawlCanJump;
            public bool CrawlCanLaneJump => crawlCanLaneJump;
            public float CrawlCapsuleHeight => crawlCapsuleHeight;
            public float LimbFlingSpeed => limbFlingSpeed;
            public bool BloodEffectEnabled => bloodEffectEnabled;
            public float BloodAmount => bloodAmount;
            public float BloodSpurtDuration => bloodSpurtDuration;
            public float LimbFlingUpSpeed => limbFlingUpSpeed;
            public float LimbSpin => limbSpin;
            public float LimbMass => limbMass;
            public float LimbLifetime => limbLifetime;
        }

        /// <summary>장소 전환(공간 씬 바꾸기). 씬 이름은 빌드 목록에 있어야 한다(접속 중 전환은 NGO가 빌드 목록으로 찾는다).</summary>
        [Serializable]
        public sealed class SpaceTransitionSettings
        {
            [Tooltip("공간 씬을 바꾸는 방식. 통째 교체 = 다음 공간 씬만 남김(기본). 추가 로드 = 시작 씬을 남기고 공간 씬만 붙였다 뗌. 다음 전환부터 적용된다.")]
            [SerializeField] SpaceTransitionMode mode = SpaceTransitionMode.Single;

            [Tooltip("시작 씬(접속·런 시작, 도입·엔딩 때 돌아오는 곳). 추가 로드에서는 계속 떠 있는 코어 씬.")]
            [SerializeField] string hubScene = "Lobby";

            [Tooltip("묘기별 씬이 지정되지 않은 공연 시간대의 공간 씬.")]
            [SerializeField] string performanceScene = "Tightrope";

            [Tooltip("줄타기 공연 씬. 비어 있으면 기본 공연 씬을 쓴다.")]
            [SerializeField] string tightropeScene = "Tightrope";

            [Tooltip("인간 대포 공연 씬. 비어 있으면 기본 공연 씬을 쓴다.")]
            [SerializeField] string humanCannonScene = "HumanCannon";

            [Tooltip("공연 출발점 배치 확인이 늦어질 때 추락 사망을 보류할 최대 시간(초). 배치가 확인되면 즉시 보호가 해제된다.")]
            [SerializeField, Min(0f)] float performancePlacementGraceSeconds = 8f;


            [Tooltip("퇴장 시 같은 씬에서 탐색한다. 실제 대기실은 켜고, 별도 탐색 씬을 쓰는 더미 검증은 끈다.")]
            [SerializeField] bool keepWaitingRoomOnExit = true;

            [Tooltip("퇴장 시 같은 씬 유지가 꺼져 있을 때 이동할 공간 씬(백스테이지 탐색).")]
            [SerializeField] string explorationScene = WaitingRoomScenes.Name;

            [Tooltip("탈출 개시 뒤의 공간 씬(탈출로).")]
            [SerializeField] string escapeRouteScene = "DummyEscapeRoute";

            [Tooltip("생존 목표 미달 때 실패 엔딩 전에 재생하는 선택 컷씬. 빌드 목록의 씬 경로와 Playable Director를 사용하며, 비워 두면 실패 엔딩을 바로 표시합니다.")]
            [SerializeField] string performanceQuotaDisposalScene;

            public SpaceTransitionMode Mode => mode;
            public string HubScene => hubScene;
            public string PerformanceScene => performanceScene;
            public string TightropeScene => tightropeScene;
            public string HumanCannonScene => humanCannonScene;
            public float PerformancePlacementGraceSeconds => Mathf.Max(0f, performancePlacementGraceSeconds);
            public string WaitingRoomScene => WaitingRoomScenes.Name;
            public bool KeepWaitingRoomOnExit => keepWaitingRoomOnExit;
            public string ExplorationScene => explorationScene;
            public string EscapeRouteScene => escapeRouteScene;
            public string PerformanceQuotaDisposalScene => performanceQuotaDisposalScene;
        }

        /// <summary>
        /// 음성 채팅. Start 흐름의 확정 씬에서만. 생존자 = 거리 감쇠, 사망자(추락·리타이어) = 거리 무관. 결정: Harness/Project/Decisions/voice-chat.md
        /// 거리·감쇠 값은 채널에 들어갈 때 적용된다(플레이 중 바꾸면 다음 입장부터).
        /// </summary>
        [Serializable]
        public sealed class VoiceChatSettings
        {
            [Tooltip("음성 채팅 사용. 끄면 음성 로그인·채널 입장을 하지 않는다.")]
            [SerializeField] bool enabled = true;

            [Tooltip("LAN(직접 IP) 접속에서도 음성을 쓴다(기본 켬). Vivox 서버를 쓰므로 인터넷이 필요하다. 끄면 LAN 방에서는 음성 없음.")]
            [SerializeField] bool useOnLan = true;

            [Tooltip("음성을 쓰는 씬 이름. Start 씬부터 실행해 이어진 흐름에서, 지금 씬이 이 목록에 있을 때만 동작한다. 백스테이지·탈출로 씬이 확정되면 추가.")]
            [SerializeField] string[] scenes = { "Start", "Lobby", "WaitingRoom", "Tightrope", "HumanCannon" };

            [Tooltip("생존자: 이 거리(m) 안에서는 최대 음량. 정수.")]
            [SerializeField, Min(1)] int conversationalDistance = 5;

            [Tooltip("생존자: 이 거리(m) 밖은 들리지 않는다. 정수, 대화 거리보다 커야 한다.")]
            [SerializeField, Min(2)] int audibleDistance = 40;

            [Tooltip("생존자: 대화 거리~들리는 거리 사이에서 줄어드는 모양. 직선 = 일정하게 줄어 들리는 거리에서 0(기본). 반비례 = 처음에 빨리 줄고 멀수록 천천히. 지수 = 매우 빨리 줄어듦.")]
            [SerializeField] VoiceFadeModel fadeModel = VoiceFadeModel.Linear;

            [Tooltip("생존자: 줄어드는 세기(배). 1 = 보통, 2 = 두 배 빨리 작아짐, 0.5 = 절반.")]
            [SerializeField, Range(0.1f, 4f)] float fadeIntensity = 1f;

            [Tooltip("말하는/듣는 위치 높이(캐릭터 발에서 m).")]
            [SerializeField, Min(0f)] float mouthHeight = 1.55f;

            [Tooltip("내 마이크 끄기/켜기 키(pressed). 기획 미정 임시값 — 조작키 합의 필요(control-keys.md).")]
            [SerializeField] Key muteKey = Key.M;

            public bool Enabled => enabled;
            public bool UseOnLan => useOnLan;
            public IReadOnlyList<string> Scenes => scenes ?? Array.Empty<string>();
            public int ConversationalDistance => Mathf.Max(1, conversationalDistance);
            public int AudibleDistance => Mathf.Max(audibleDistance, ConversationalDistance + 1);
            public VoiceFadeModel FadeModel => fadeModel;
            public float FadeIntensity => fadeIntensity;
            public float MouthHeight => mouthHeight;
            public Key MuteKey => muteKey;
        }
    }

    /// <summary>생존자 음성이 거리에 따라 줄어드는 모양(Vivox AudioFadeModel과 같은 숫자).</summary>
    public enum VoiceFadeModel
    {
        /// <summary>반비례: 대화 거리를 벗어나면 빨리 줄고 멀수록 천천히.</summary>
        Inverse = 1,
        /// <summary>직선: 들리는 거리에서 0이 되도록 일정하게 줄어든다.</summary>
        Linear = 2,
        /// <summary>지수: 대화 거리를 벗어나면 매우 빨리 줄어든다.</summary>
        Exponential = 3,
    }
}

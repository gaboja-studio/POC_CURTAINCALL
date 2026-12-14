using CurtainCall.Dev;
using CurtainCall.Settings;
using CurtainCall.SpaceLink;
using CurtainCall.StartLobby;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CurtainCall.Cameras
{
    public static class GameRenderStyle
    {
        // Zero leaves material previews alone. In game, 1 and 2 match the cloth shader's Cartoon and Unlit values.
        static readonly int LightingId = Shader.PropertyToID("_CurtainCallCharacterLighting");
        static ScenePaletteDither.PalettePass palette;
        static ScenePaletteDither.PalettePass venue;

        public static bool Unlit
        {
            get => Shader.GetGlobalFloat(LightingId) > 1.5f;
            set { if (DevMode.Enabled) SetUnlit(value); }
        }

        public static bool Dither
        {
            get => palette != null;
            set { if (DevMode.Enabled) SetDither(value); }
        }

        static void SetUnlit(bool enabled) => Shader.SetGlobalFloat(LightingId, enabled ? 2f : 1f);

        static void SetDither(bool enabled)
        {
            if (enabled == Dither) return;
            if (enabled)
            {
                palette = new ScenePaletteDither.PalettePass();
                var shader = Resources.Load<Shader>("Prefabs/Controllers/Camera/VenueFinish");
                if (shader && shader.isSupported) venue = new ScenePaletteDither.PalettePass(shader);
                RenderPipelineManager.beginCameraRendering += RenderMainCamera;
                if (Application.isPlaying) BroadcastOverlay.Ensure();
            }
            else
            {
                RenderPipelineManager.beginCameraRendering -= RenderMainCamera;
                palette.Dispose();
                palette = null;
                venue?.Dispose();
                venue = null;
                BroadcastOverlay.Remove();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void ApplyProjectDefaults()
        {
            var settings = GameSettings.Base.Rendering;
            SetUnlit(settings.CharacterLighting == BaseGameSettings.FixedCharacterLighting.Unlit);
            SetDither(settings.SceneDither);
        }

        static void RenderMainCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game || camera != Camera.main) return;
            if (camera.TryGetComponent<ScenePaletteDither>(out var existing) && existing.isActiveAndEnabled) return;
            // Give the title the show's optical finish, without installing a gameplay venue.
            bool title = ClientSettings.VenueLook && camera.gameObject.scene.name == StartLobbyFlow.StartScene;
            if (title && venue == null) return;
            // Read every frame so edits to the shared settings asset show up during Play.
            var screen = GameSettings.Base.Rendering.ScreenTexture;
            // The active gameplay space owns the camera even when it persists across additive loads.
            int finish = title ? 2 : CurrentVenuePass;
            if (finish >= 0)
            {
                venue.Style = finish;
                venue.SetScreenTexture(camera, 0, 0, 0, 0);
                venue.Enqueue(camera);
                return;
            }
            var look = ManualLook;
            var style = StyleOf(look);
            palette.SetScreenTexture(camera, screen.VirtualHeight, screen.Grain, screen.GrainRate, screen.Vignette);
            palette.SetDitherStrength(look == ScreenLook.LowFiSoftDither ? screen.SoftDitherStrength : screen.DitherStrength);
            palette.Style = (int)style;
            if (style == BaseGameSettings.ScreenStyle.Broadcast)
            {
                var b = screen.Broadcast;
                palette.SetBroadcast(b.Curvature, b.ChromaPixels, b.Scanlines, b.Saturation, b.Tracking);
            }
            else if (style == BaseGameSettings.ScreenStyle.Poster)
                palette.SetPoster(screen.Poster.Palette, screen.Poster.DitherSpread);
            palette.Enqueue(camera, screen.PaletteSteps);
        }

        /// <summary>True while the broadcast REC overlay should show: scene dither on, broadcast style, overlay enabled.</summary>
        internal static bool BroadcastOverlayWanted
        {
            get
            {
                if (!Dither) return false;
                if (ClientSettings.VenueLook && SceneManager.GetActiveScene().name == StartLobbyFlow.StartScene) return false;
                return CurrentVenuePass < 0 && StyleOf(ManualLook) == BaseGameSettings.ScreenStyle.Broadcast && GameSettings.Base.Rendering.ScreenTexture.Broadcast.Overlay;
            }
        }

        /// <summary>기존 플레이어의 선택을 보존하기 위해 저장된 번호 뒤에 새 스타일을 추가한다.</summary>
        public enum ScreenLook { LowFi = 0, LowFiSoftDither = 1, Broadcast = 2, Poster = 3, PerformanceFeed = 4, Automatic = 5 }

        // Do not infer the look from loaded scenes. WaitingRoom can remain loaded during a show.
        internal static int VenuePass(string sceneName)
        {
            if (!SpaceRoute.TryFind(sceneName, GameSettings.Base.SpaceTransition, out var space)) return -1;
            return space switch
            {
                SpaceId.WaitingRoom or SpaceId.EscapeRoute => 0,
                SpaceId.Performance => 1,
                _ => -1
            };
        }

        static Scene lastScene;
        static int sceneStyle = -1;
        static int CurrentVenuePass
        {
            get
            {
                if (venue == null || !ClientSettings.VenueLook) return -1;
                var active = SceneManager.GetActiveScene();
                if (active != lastScene)
                {
                    lastScene = active;
                    sceneStyle = VenuePass(active.name);
                }
                return sceneStyle;
            }
        }

        /// <summary>이 PC에서 고른 화면 스타일. 고른 적이 없으면 게임 설정의 화면 스타일·디더 세기를 따른다.</summary>
        public static ScreenLook Look
        {
            get => ClientSettings.VenueLook ? ScreenLook.Automatic : ManualLook;
            set
            {
                ClientSettings.VenueLook = value == ScreenLook.Automatic;
                if (value != ScreenLook.Automatic) ClientSettings.ScreenLook = (int)value;
            }
        }

        static ScreenLook ManualLook
        {
            get
            {
                int saved = ClientSettings.ScreenLook;
                return saved >= 0 ? (ScreenLook)saved : DefaultManualLook;
            }
        }

        public static ScreenLook DefaultLook => GameSettings.Base.Rendering.VenueLook ? ScreenLook.Automatic : DefaultManualLook;

        static ScreenLook DefaultManualLook
        {
            get
            {
                var screen = GameSettings.Base.Rendering.ScreenTexture;
                return screen.Style switch
                {
                    BaseGameSettings.ScreenStyle.Broadcast => ScreenLook.Broadcast,
                    BaseGameSettings.ScreenStyle.Poster => ScreenLook.Poster,
                    BaseGameSettings.ScreenStyle.PerformanceFeed => ScreenLook.PerformanceFeed,
                    _ => screen.DitherStrength < 1f ? ScreenLook.LowFiSoftDither : ScreenLook.LowFi,
                };
            }
        }

        static BaseGameSettings.ScreenStyle StyleOf(ScreenLook look) => look switch
        {
            ScreenLook.Broadcast => BaseGameSettings.ScreenStyle.Broadcast,
            ScreenLook.Poster => BaseGameSettings.ScreenStyle.Poster,
            ScreenLook.PerformanceFeed => BaseGameSettings.ScreenStyle.PerformanceFeed,
            _ => BaseGameSettings.ScreenStyle.LowFi,
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Initialize()
        {
            Reset();
            Application.quitting -= Reset;
            Application.quitting += Reset;
        }

        static void Reset()
        {
            lastScene = default;
            sceneStyle = -1;
            Shader.SetGlobalFloat(LightingId, 0f);
            SetDither(false);
        }
    }
}

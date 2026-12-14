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
            var look = Look;
            if (look == ScreenLook.Original) return;
            if (look == ScreenLook.Automatic)
            {
                // A client may still be transitioning between gameplay scenes.
                // Never substitute a saved manual palette for an unavailable venue pass.
                if (venue == null) return;
                int finish = AutomaticPass(camera);
                if (finish < 0) return;
                venue.Style = finish;
                venue.SetScreenTexture(camera, 0, 0, 0, 0);
                venue.Enqueue(camera);
                return;
            }
            var screen = GameSettings.Base.Rendering.ScreenTexture;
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
                return Dither && Look == ScreenLook.Broadcast && GameSettings.Base.Rendering.ScreenTexture.Broadcast.Overlay;
            }
        }

        /// <summary>기존 플레이어의 선택을 보존하기 위해 저장된 번호 뒤에 새 스타일을 추가한다.</summary>
        public enum ScreenLook { LowFi = 0, LowFiSoftDither = 1, Broadcast = 2, Poster = 3, PerformanceFeed = 4, Automatic = 5, Original = 6 }

        // Do not infer the look from loaded scenes. WaitingRoom can remain loaded during a show.
        internal static int VenuePass(string sceneName)
        {
            if (!SpaceRoute.TryFind(sceneName, GameSettings.Base.SpaceTransition, out var space)) return -1;
            return space switch
            {
                SpaceId.WaitingRoom => 3,
                SpaceId.EscapeRoute => 0,
                SpaceId.Performance => 1,
                _ => -1
            };
        }

        static int AutomaticPass(Camera camera)
        {
            var active = SceneManager.GetActiveScene().name;
            // The returning client can still own a camera from the previous room.
            // A known active scene always wins, including the title and lobby.
            if (active == StartLobbyFlow.StartScene || active == GameSettings.Base.SpaceTransition.HubScene)
                return 2;
            int pass = VenuePass(active);
            if (pass >= 0) return pass;

            // A UI scene may temporarily be active on a network client. Resolve the
            // replicated destination only once its scene is actually loaded.
            var run = Campaign.CampaignRun.Instance;
            if (run != null)
            {
                var state = run.State;
                var space = SpaceRoute.ForPhase(state.Phase);
                if (space != SpaceId.Hub)
                {
                    var destination = SpaceRoute.SceneName(space, GameSettings.Base.SpaceTransition, state.TrickId);
                    if (SceneManager.GetSceneByName(destination).isLoaded) return VenuePass(destination);
                }
            }
            return VenuePass(camera.gameObject.scene.name);
        }

        /// <summary>이 PC에서 고른 화면 스타일. 고른 적이 없으면 게임 설정의 화면 스타일·디더 세기를 따른다.</summary>
        public static ScreenLook Look
        {
            get => ClientSettings.ScreenLook;
            set => ClientSettings.ScreenLook = value;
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
            Shader.SetGlobalFloat(LightingId, 0f);
            SetDither(false);
        }
    }
}

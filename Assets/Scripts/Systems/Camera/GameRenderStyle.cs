using CurtainCall.Dev;
using CurtainCall.Settings;
using CurtainCall.StartLobby;
using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.Cameras
{
    public static class GameRenderStyle
    {
        // Zero leaves material previews alone. In game, 1 and 2 match the cloth shader's Cartoon and Unlit values.
        static readonly int LightingId = Shader.PropertyToID("_CurtainCallCharacterLighting");
        static ScenePaletteDither.PalettePass palette;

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
                RenderPipelineManager.beginCameraRendering += RenderMainCamera;
                if (Application.isPlaying) BroadcastOverlay.Ensure();
            }
            else
            {
                RenderPipelineManager.beginCameraRendering -= RenderMainCamera;
                palette.Dispose();
                palette = null;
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
            // Read every frame so edits to the shared settings asset show up during Play.
            var screen = GameSettings.Base.Rendering.ScreenTexture;
            var look = Look;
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
                return StyleOf(Look) == BaseGameSettings.ScreenStyle.Broadcast && GameSettings.Base.Rendering.ScreenTexture.Broadcast.Overlay;
            }
        }

        /// <summary>기존 플레이어의 선택을 보존하기 위해 저장된 번호 뒤에 새 스타일을 추가한다.</summary>
        public enum ScreenLook { LowFi = 0, LowFiSoftDither = 1, Broadcast = 2, Poster = 3, PerformanceFeed = 4 }

        /// <summary>이 PC에서 고른 화면 스타일. 고른 적이 없으면 게임 설정의 화면 스타일·디더 세기를 따른다.</summary>
        public static ScreenLook Look
        {
            get
            {
                int saved = ClientSettings.ScreenLook;
                return saved >= 0 ? (ScreenLook)saved : DefaultLook;
            }
            set => ClientSettings.ScreenLook = (int)value;
        }

        public static ScreenLook DefaultLook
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

using CurtainCall.Dev;
using CurtainCall.Settings;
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
            palette.SetScreenTexture(camera, screen.VirtualHeight, screen.Grain, screen.GrainRate, screen.Vignette);
            palette.Style = (int)screen.Style;
            if (screen.Style == BaseGameSettings.ScreenStyle.Broadcast)
            {
                var b = screen.Broadcast;
                palette.SetBroadcast(b.Curvature, b.ChromaPixels, b.Scanlines, b.Saturation, b.Tracking);
            }
            else if (screen.Style == BaseGameSettings.ScreenStyle.Poster)
                palette.SetPoster(screen.Poster.Palette, screen.Poster.DitherSpread);
            palette.Enqueue(camera, screen.PaletteSteps);
        }

        /// <summary>True while the broadcast REC overlay should show: scene dither on, broadcast style, overlay enabled.</summary>
        internal static bool BroadcastOverlayWanted
        {
            get
            {
                if (!Dither) return false;
                var screen = GameSettings.Base.Rendering.ScreenTexture;
                return screen.Style == BaseGameSettings.ScreenStyle.Broadcast && screen.Broadcast.Overlay;
            }
        }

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

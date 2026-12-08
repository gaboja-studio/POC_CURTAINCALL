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
            }
            else
            {
                RenderPipelineManager.beginCameraRendering -= RenderMainCamera;
                palette.Dispose();
                palette = null;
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
            palette.Enqueue(camera);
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

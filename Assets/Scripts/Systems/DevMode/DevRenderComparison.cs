using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.Dev
{
    public static class DevRenderComparison
    {
        static readonly int UnlitId = Shader.PropertyToID("_CurtainCallDevUnlit");
        static ScenePaletteDither.PalettePass palette;

        public static bool Unlit
        {
            get => Shader.GetGlobalFloat(UnlitId) > .5f;
            set => Shader.SetGlobalFloat(UnlitId, value && DevMode.Enabled ? 1f : 0f);
        }

        public static bool Dither
        {
            get => palette != null;
            set
            {
                bool enabled = value && DevMode.Enabled;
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
        }

        static void RenderMainCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game || camera != Camera.main) return;
            if (camera.TryGetComponent<ScenePaletteDither>(out var existing) && existing.isActiveAndEnabled && existing.ApplyPalette) return;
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
            Unlit = false;
            Dither = false;
        }
    }
}

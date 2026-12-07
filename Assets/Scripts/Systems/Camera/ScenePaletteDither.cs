using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace CurtainCall
{
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class ScenePaletteDither : MonoBehaviour
    {
        [SerializeField, Range(3, 31)] int channelSteps = 15;
        [SerializeField, Range(1, 4)] int pixelSize = 2;
        public bool ApplyPalette { get; set; } = true;
        Camera output;
        Material palette;
        PalettePass pass;

        void OnEnable()
        {
            output = GetComponent<Camera>();
            var shader = Resources.Load<Shader>("Prefabs/Controllers/Camera/ScenePaletteDither");
            palette = CoreUtils.CreateEngineMaterial(shader);
            pass = new PalettePass(palette);
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            CoreUtils.Destroy(palette);
        }

        void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera != output || !palette || !ApplyPalette) return;
            palette.SetFloat("_PaletteSteps", channelSteps);
            palette.SetFloat("_PixelSize", pixelSize);
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        sealed class PalettePass : ScriptableRenderPass
        {
            readonly Material material;
            public PalettePass(Material material)
            {
                this.material = material;
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer data)
            {
                var resources = data.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                var source = resources.activeColorTexture;
                var descriptor = graph.GetTextureDesc(source);
                descriptor.name = "Scene palette";
                descriptor.clearBuffer = false;
                descriptor.msaaSamples = MSAASamples.None;
                var result = graph.CreateTexture(descriptor);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, result, material, 0), "Scene palette dither");
                resources.cameraColor = result;
            }
        }
    }
}

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace CurtainCall
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class ScenePaletteDither : MonoBehaviour
    {
        const int DefaultChannelSteps = 15;
        const int DefaultPixelSize = 2;
        [SerializeField, Range(3, 31)] int channelSteps = DefaultChannelSteps;
        [SerializeField, Range(1, 4)] int pixelSize = DefaultPixelSize;
        [Tooltip("Optional scene-specific palette shader. Also previews its result in the edit-mode Game view.")]
        [SerializeField] Shader paletteOverride;
        public bool ApplyPalette { get; set; } = true;
        Camera output;
        PalettePass pass;

        void OnEnable()
        {
            output = GetComponent<Camera>();
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            pass?.Dispose();
            pass = null;
        }

        void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera != output || !ApplyPalette || (!Application.isPlaying && !paletteOverride)) return;
            if (pass == null || pass.Override != paletteOverride)
            {
                pass?.Dispose();
                pass = new PalettePass(paletteOverride);
            }
            pass.Enqueue(camera, channelSteps, pixelSize);
        }

        internal sealed class PalettePass : ScriptableRenderPass, System.IDisposable
        {
            readonly Material material;
            public Shader Override { get; }

            public PalettePass(Shader paletteOverride = null)
            {
                Override = paletteOverride;
                material = CoreUtils.CreateEngineMaterial(paletteOverride ? paletteOverride : Resources.Load<Shader>("Prefabs/Controllers/Camera/ScenePaletteDither"));
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public void Dispose() => CoreUtils.Destroy(material);

            public void Enqueue(Camera camera, int steps = DefaultChannelSteps, int pixels = DefaultPixelSize)
            {
                if (!material) return;
                material.SetFloat("_PaletteSteps", steps);
                material.SetFloat("_PixelSize", pixels);
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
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

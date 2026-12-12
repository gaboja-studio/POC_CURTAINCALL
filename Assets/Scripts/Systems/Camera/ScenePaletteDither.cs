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
            static readonly int PaletteStepsId = Shader.PropertyToID("_PaletteSteps");
            static readonly int PixelSizeId = Shader.PropertyToID("_PixelSize");
            static readonly int ScreenTextureId = Shader.PropertyToID("_ScreenTexture");
            static readonly int GrainSeedId = Shader.PropertyToID("_GrainSeed");
            static readonly int TargetSizeId = Shader.PropertyToID("_TargetSize");
            static readonly int DitherSoftenId = Shader.PropertyToID("_DitherSoften");
            static readonly int ScreenTimeId = Shader.PropertyToID("_ScreenTime");
            static readonly int BroadcastId = Shader.PropertyToID("_Broadcast");
            static readonly int Broadcast2Id = Shader.PropertyToID("_Broadcast2");
            static readonly int PosterLabId = Shader.PropertyToID("_PosterLab");
            static readonly int PosterRgbId = Shader.PropertyToID("_PosterRgb");
            static readonly int PosterCountId = Shader.PropertyToID("_PosterCount");
            static readonly int PosterSpreadId = Shader.PropertyToID("_PosterSpread");
            const int MaxPosterColors = 32;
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
                material.SetFloat(PaletteStepsId, steps);
                material.SetFloat(PixelSizeId, pixels);
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
            }

            /// <summary>Low-resolution, grain and vignette for the game-wide pass (Task-231). Zeros match the plain palette dither.</summary>
            public void SetScreenTexture(Camera camera, int virtualHeight, float grain, float grainRate, float vignette)
            {
                if (!material) return;
                float aspect = camera.pixelHeight > 0 ? (float)camera.pixelWidth / camera.pixelHeight : 1f;
                // Never upscale: a virtual height at or above the real one means no pixelation.
                float height = virtualHeight > 0 && virtualHeight < camera.pixelHeight ? virtualHeight : 0f;
                material.SetVector(ScreenTextureId, new Vector4(height, aspect, grain, vignette));
                material.SetVector(TargetSizeId, new Vector4(camera.pixelWidth, camera.pixelHeight));
                material.SetFloat(GrainSeedId, grain > 0f ? Mathf.Floor(Time.unscaledTime * grainRate) % 997f : 0f);
                material.SetFloat(ScreenTimeId, Time.unscaledTime % 1000f);
            }

            /// <summary>Bayer dither strength for the low-fi pass: 1 full pattern, 0 nearest step without pattern.</summary>
            public void SetDitherStrength(float strength)
            {
                if (material) material.SetFloat(DitherSoftenId, 1f - Mathf.Clamp01(strength));
            }

            /// <summary>Shader pass: 0 low-fi palette, 1 surveillance broadcast, 2 poster palette. Override shaders only have pass 0.</summary>
            public int Style
            {
                get => style;
                set => style = material && value >= 0 && value < material.passCount ? value : 0;
            }
            int style;

            public void SetBroadcast(float curvature, float chromaPixels, float scanlines, float saturation, float tracking)
            {
                if (!material) return;
                material.SetVector(BroadcastId, new Vector4(curvature, chromaPixels, scanlines, saturation));
                material.SetVector(Broadcast2Id, new Vector4(tracking, 0f));
            }

            readonly Vector4[] posterLab = new Vector4[MaxPosterColors];
            readonly Vector4[] posterRgb = new Vector4[MaxPosterColors];

            public void SetPoster(Color[] palette, float spread)
            {
                if (!material || palette == null) return;
                int count = Mathf.Min(palette.Length, MaxPosterColors);
                for (int i = 0; i < count; i++)
                {
                    var linear = palette[i].linear;
                    posterRgb[i] = new Vector4(linear.r, linear.g, linear.b, 1f);
                    posterLab[i] = LinearToOklab(linear);
                }
                material.SetVectorArray(PosterLabId, posterLab);
                material.SetVectorArray(PosterRgbId, posterRgb);
                material.SetFloat(PosterCountId, count);
                material.SetFloat(PosterSpreadId, spread);
            }

            static Vector4 LinearToOklab(Color c)
            {
                float l = Mathf.Pow(Mathf.Max(0f, .4122214708f * c.r + .5363325363f * c.g + .0514459929f * c.b), 1f / 3f);
                float m = Mathf.Pow(Mathf.Max(0f, .2119034982f * c.r + .6806995451f * c.g + .1073969566f * c.b), 1f / 3f);
                float s = Mathf.Pow(Mathf.Max(0f, .0883024619f * c.r + .2817188376f * c.g + .6299787005f * c.b), 1f / 3f);
                return new Vector4(
                    .2104542553f * l + .7936177850f * m - .0040720468f * s,
                    1.9779984951f * l - 2.4285922050f * m + .4505937099f * s,
                    .0259040371f * l + .7827717662f * m - .8086757660f * s);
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
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, result, material, style), "Scene palette dither");
                resources.cameraColor = result;
            }
        }
    }
}

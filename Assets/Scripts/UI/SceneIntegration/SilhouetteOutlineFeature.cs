using UnityEngine;
using CurtainCall.CharacterArt;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace CurtainCall.UI.SceneIntegration
{
    /// <summary>Depth-aware exterior outlines and a fill for geometry hiding the local player.</summary>
    public sealed class SilhouetteOutlineFeature : ScriptableRendererFeature
    {
        Material composite, ink;
        OutlinePass pass, inkPass;
        public override void Create()
        {
            CoreUtils.Destroy(composite);
            CoreUtils.Destroy(ink);
            var shader=Resources.Load<Shader>("SilhouetteOutline");
            if(shader!=null)composite=CoreUtils.CreateEngineMaterial(shader);
            pass=new OutlinePass(composite){renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing};
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            var inkShader = Resources.Load<Shader>("FixedPerformerInk");
            if (inkShader) ink = CoreUtils.CreateEngineMaterial(inkShader);
            inkPass = new OutlinePass(ink, true) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
            inkPass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }
        public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData data)
        {
            var type = data.cameraData.cameraType;
            if (ink && FixedPerformerOutline.HasInstances && (type == CameraType.Game || type == CameraType.SceneView))
                renderer.EnqueuePass(inkPass);
            if(composite!=null&&SilhouetteOutline.ActiveCount>0&&data.cameraData.cameraType==CameraType.Game)renderer.EnqueuePass(pass);
        }
        protected override void Dispose(bool disposing){CoreUtils.Destroy(composite);CoreUtils.Destroy(ink);composite=null;ink=null;}

        sealed class OutlinePass : ScriptableRenderPass
        {
            readonly Material material;
            readonly bool performerInk;
            public OutlinePass(Material material, bool performerInk=false){this.material=material;this.performerInk=performerInk;}
            sealed class MaskData { public SilhouetteOutline.Draw[] draws; }
            sealed class CompositeData
            {
                public Material material;
                public TextureHandle mask, info, sceneDepth;
                public Vector4 texel, bounds;
                public bool hasExterior, performerInk;
            }
            static Vector4 ScreenBounds(SilhouetteOutline.Draw[] draws,Camera camera)
            {
                var min=Vector2.one;var max=Vector2.zero;
                Renderer previous = null;
                foreach(var draw in draws)
                {
                    if (draw.Renderer == previous) continue;
                    previous = draw.Renderer;
                    var b=draw.Renderer.bounds;
                    for(int corner=0;corner<8;corner++)
                    {
                        var p=b.center+Vector3.Scale(b.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1));
                        var screen=camera.WorldToViewportPoint(p);
                        if(screen.z<=camera.nearClipPlane)return new Vector4(0,0,1,1);
                        min=Vector2.Min(min,screen);max=Vector2.Max(max,screen);
                    }
                }
                // Conservative in Y for both backbuffer and render-texture projection conventions.
                float yMin=Mathf.Min(min.y,1-max.y),yMax=Mathf.Max(max.y,1-min.y);
                return new Vector4(min.x,yMin,max.x,yMax);
            }
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frameData)
            {
                var camera=frameData.Get<UniversalCameraData>();
                var draws=performerInk ? FixedPerformerOutline.Collect(camera.camera) : SilhouetteOutline.Collect(camera.camera);
                if(draws.Length==0)return;
                var resources=frameData.Get<UniversalResourceData>();
                if(!resources.cameraDepthTexture.IsValid())return;
                // Backbuffer handles can be valid attachments without a queryable TextureDesc.
                // Use the camera's dimensions and XR layout for our own single-sampled targets.
                var desc = new TextureDesc(camera.cameraTargetDescriptor)
                {
                    name = performerInk ? "Performer ink / actor and eye depth" : "Silhouette union color",
                    format = GraphicsFormat.R16G16B16A16_SFloat,
                    msaaSamples = MSAASamples.None,
                    bindTextureMS = false,
                    memoryless = RenderTextureMemoryless.None,
                    useMipMap = false,
                    autoGenerateMips = false,
                    enableRandomWrite = false,
                    clearBuffer = true,
                    clearColor = Color.clear
                };
                var mask=graph.CreateTexture(desc);
                desc.name="Silhouette width and eye depth";
                var info=performerInk ? TextureHandle.nullHandle : graph.CreateTexture(desc);
                var depthDesc=desc;
                depthDesc.name="Silhouette private depth";
                depthDesc.depthBufferBits=DepthBits.Depth32;
                var depth=graph.CreateTexture(depthDesc);
                using(var builder=graph.AddRasterRenderPass<MaskData>(performerInk ? "Performer ink / visible skins" : "Silhouette / whole target mask",out var data))
                {
                    data.draws=draws;
                    builder.SetRenderAttachment(mask,0,AccessFlags.Write);
                    if (!performerInk) builder.SetRenderAttachment(info,1,AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(depth,AccessFlags.Write);
                    builder.SetRenderFunc(static (MaskData d,RasterGraphContext context)=>
                    {
                        foreach(var draw in d.draws)if(draw.Renderer!=null&&draw.Material!=null)context.cmd.DrawRenderer(draw.Renderer,draw.Material,draw.Submesh,0);
                    });
                }
                using(var builder=graph.AddRasterRenderPass<CompositeData>(performerInk ? "Performer ink / exterior contour" : "Silhouette / exterior contour",out var data))
                {
                    data.material=material;data.mask=mask;data.info=info;data.sceneDepth=resources.cameraDepthTexture;
                    int height = camera.cameraTargetDescriptor.height;
                    data.texel=new Vector4(1f/camera.cameraTargetDescriptor.width,1f/height,1.45f*height/900f,0);
                    data.bounds=ScreenBounds(draws,camera.camera);
                    data.performerInk = performerInk;
                    data.hasExterior = !performerInk && System.Array.Exists(draws, draw => !draw.OccludedOnly);
                    builder.UseTexture(mask,AccessFlags.Read);
                    if (!performerInk) builder.UseTexture(info,AccessFlags.Read);
                    builder.UseTexture(data.sceneDepth,AccessFlags.Read);
                    // Blending preserves the scene; no color-target sampling or read/write feedback loop.
                    builder.SetRenderAttachment(resources.activeColorTexture,0,AccessFlags.ReadWrite);
                    builder.SetRenderFunc(static (CompositeData d,RasterGraphContext context)=>
                    {
                        var properties=new MaterialPropertyBlock();
                        properties.SetTexture("_SilhouetteMask",d.mask);
                        if (!d.performerInk) properties.SetTexture("_SilhouetteInfo",d.info);
                        properties.SetTexture("_SilhouetteSceneDepth",d.sceneDepth);
                        properties.SetVector("_SilhouetteTexel",d.texel);
                        properties.SetVector("_SilhouetteBounds",d.bounds);
                        properties.SetFloat("_SilhouetteHasExterior", d.hasExterior ? 1f : 0f);
                        context.cmd.DrawProcedural(Matrix4x4.identity,d.material,1,MeshTopology.Triangles,3,1,properties);
                    });
                }
            }
        }
    }
}

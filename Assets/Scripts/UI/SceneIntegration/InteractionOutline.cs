using UnityEngine;
using UnityEngine.Rendering;
using CurtainCall.Settings;

namespace CurtainCall.UI.SceneIntegration
{
    /// <summary>Camera-space union contour of the selected hierarchy; original meshes/materials/LODs stay untouched.</summary>
    public sealed class InteractionOutline : System.IDisposable
    {
        Material style;
        internal enum ObjectCue { Original, Nearby, Selected, Unavailable }
        ObjectCue cue;
        internal void Present(Material material, ObjectCue next)
        {
            if (style == material && cue == next) return;
            style = material;
            cue = next;
            Update();
        }
        /// <summary>외곽선 두께·색을 읽는 재질. 범위 안 대상(얇게)과 선택 대상(강조)을 바꿔 끼운다.</summary>
        public Material Style { get => style; set { if (style == value) return; style = value; Update(); } }
        readonly SilhouetteOutline silhouette;
        public Transform Target { get; }
        public InteractionOutline(Transform target, Material material)
        {
            Target=target;style=material;
            silhouette=new SilhouetteOutline(target,Color.white,3,priority:10);
            RenderPipelineManager.beginCameraRendering+=BeforeRender;
            Update();
        }
        void BeforeRender(ScriptableRenderContext _,Camera camera)=>Update();
        public void Update()
        {
            if(style==null)return;
            var color = style.GetColor("_OutlineColor");
            float pixels = style.GetFloat("_OutlinePixels");
            float tint = 0;
            if (cue != ObjectCue.Original)
            {
                var look = InteractionFocusSettings.Current.Outline;
                bool selected = cue == ObjectCue.Selected;
                bool blocked = cue == ObjectCue.Unavailable;
                var accent = blocked ? look.unavailableAccent : look.objectAccent;
                float opacity = (selected || blocked ? color.a : Mathf.Sqrt(Mathf.Clamp01(color.a))) * accent.a;
                color = selected ? Color.Lerp(accent, Color.white, .25f) : accent;
                color.a = opacity;
                // Distinguish selection by width too. Keep zero-width and alpha opt-outs.
                pixels = Mathf.Min(pixels, selected ? 2f : 1f);
                if (!blocked) tint = Mathf.Clamp(look.objectWash, 0, .12f) * (selected ? 1f : .7f);
            }
            silhouette.Color = color;
            silhouette.Pixels = pixels;
            silhouette.SurfaceTint = tint;
        }
        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=BeforeRender;
            silhouette.Dispose();
        }
    }
}

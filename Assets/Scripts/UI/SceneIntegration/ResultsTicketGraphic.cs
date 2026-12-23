using UnityEngine;
using UnityEngine.UI;

namespace CurtainCall.UI.SceneIntegration
{
    /// <summary>Clipped-corner ticket that preserves its border width when the ledger changes height.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ResultsTicketGraphic : MaskableGraphic
    {
        Color outline;
        float corner, border;

        public void Configure(Color fill, Color edge, float cut, float width)
        {
            color = fill;
            outline = edge;
            corner = cut;
            border = width;
            raycastTarget = false;
            SetVerticesDirty();
        }

        public void SetOutline(Color value)
        {
            if (outline == value) return;
            outline = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (border > 0)
            {
                AddTicket(mesh, rect, corner, VertexTint(outline));
                rect = new Rect(rect.x + border, rect.y + border, rect.width - 2 * border, rect.height - 2 * border);
            }
            AddTicket(mesh, rect, Mathf.Max(0, corner - border * .59f), VertexTint(color));
        }

        // The game canvas blends these vertex colors in linear space. Palette colors are authored in sRGB.
        static Color32 VertexTint(Color value) => QualitySettings.activeColorSpace == ColorSpace.Linear ? value.linear : value;

        static void AddTicket(VertexHelper mesh, Rect rect, float cut, Color32 tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(new Vector2(rect.xMin + cut, rect.yMax), tint, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax - cut, rect.yMax), tint, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMax - cut), tint, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMin + cut), tint, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax - cut, rect.yMin), tint, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin + cut, rect.yMin), tint, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMin + cut), tint, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMax - cut), tint, Vector2.zero);
            for (int i = 1; i < 7; i++) mesh.AddTriangle(start, start + i, start + i + 1);
        }
    }
}

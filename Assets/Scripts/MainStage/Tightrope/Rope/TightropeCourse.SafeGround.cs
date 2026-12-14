using UnityEngine;

namespace CurtainCall.Tightrope
{
    public sealed partial class TightropeCourse
    {
        [Header("안전 지면")]
        [Tooltip("코스 크기에 맞추는 기준점입니다. 실제 위치·재질은 자식 표면에서 편집하세요.")]
        [SerializeField] Transform startCover, finishCover;
        [Tooltip("씬에 표면이 없는 코스에서만 사용할 기존 생성용 재질입니다.")]
        [SerializeField] Material safeGroundMaterial;
        [Tooltip("재질 아틀라스에서 초록 칸의 UV.")]
        [SerializeField] Vector2 safeGroundUv = new(0.5347f, 0.2872f);
        // 발판 윗면과 겹쳐 깜빡이지 않도록 띄우는 높이(m).
        const float SafeGroundLift = 0.01f;

        /// <summary>기준점만 코스에 맞춘다. 하위 메시의 편집값과 재질은 유지한다.</summary>
        void AddSafeGround(GameObject platform, Bounds floor, Transform cover)
        {
            if ((!cover && !safeGroundMaterial) || !platform) return;
            float top = floor.max.y;
            foreach (var renderer in platform.GetComponentsInChildren<Renderer>())
                if (!TightropeOutline.IsOutlineRenderer(renderer))
                    top = Mathf.Max(top, generated.InverseTransformPoint(renderer.bounds.max).y);
            if (cover)
            {
                cover.localPosition = new Vector3(floor.center.x, top + SafeGroundLift, floor.center.z);
                cover.localScale = new Vector3(floor.size.x, 1, floor.size.z);
                return;
            }
            var green = new GameObject(platform.name + "SafeGround");
            green.transform.SetParent(generated, false);
            green.transform.localPosition = new Vector3(floor.center.x, top + SafeGroundLift, floor.center.z);
            float x = floor.extents.x, z = floor.extents.z;
            var mesh = new Mesh { name = green.name };
            mesh.SetVertices(new[] { new Vector3(-x, 0f, -z), new Vector3(-x, 0f, z), new Vector3(x, 0f, z), new Vector3(x, 0f, -z) });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.SetUVs(0, new[] { safeGroundUv, safeGroundUv, safeGroundUv, safeGroundUv });
            mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.RecalculateBounds();
            green.AddComponent<MeshFilter>().sharedMesh = mesh;
            var view = green.AddComponent<MeshRenderer>();
            view.sharedMaterial = safeGroundMaterial;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}

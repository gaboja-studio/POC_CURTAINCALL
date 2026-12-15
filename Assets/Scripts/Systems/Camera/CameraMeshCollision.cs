using System.Collections.Generic;
using UnityEngine;

namespace CurtainCall.Cameras
{
    /// <summary>Camera-only, two-sided swept sphere against a static decorative mesh.
    /// World-space triangles preserve openings and support non-uniform/negative scale.
    /// No physics colliders and no per-frame allocations: the mesh data is read once per mesh,
    /// and a moving renderer (swing bar, spotlight beam) re-transforms the same triangle array in place.
    /// 2026-11-26 그네 탑승 프레임 드랍: 움직이는 메시를 매 프레임 새 배열로 다시 만들고(프레임당 수백 KB 할당),
    /// 카메라가 흔들리며 처음 보는 대형 메시(3만 삼각형 이상)를 한 프레임에 몰아서 만들던 비용을 줄인다.</summary>
    internal sealed class CameraMeshCollision
    {
        struct Triangle
        {
            public Vector3 A, B, C, Normal;
            public Bounds Bounds;
        }

        sealed class LocalMesh
        {
            public Vector3[] Vertices;
            public int[] Indices;
            public int VertexCount;
            public Bounds Bounds;
            public Bounds[] LocalBlocks;
            // 코스 재생성처럼 같은 Mesh 객체의 내용을 다시 채운 경우를 할당 없이 알아챈다.
            public bool Matches(Mesh mesh) => mesh.vertexCount == VertexCount && mesh.bounds == Bounds;
        }

        /// <summary>한 프레임에 월드 좌표로 바꾸는 삼각형 수 상한. 넘으면 다음 프레임에 만든다.
        /// 가림 표시는 원래 35ms 확인 지연을 거치므로 1~2프레임 늦게 판정해도 화면 차이가 없다.</summary>
        internal const int TriangleBudgetPerFrame = 24000;
        static readonly Dictionary<Mesh, LocalMesh> localMeshes = new();
        static int budgetFrame = -1, budgetUsed;

        Mesh cachedMesh;
        Matrix4x4 cachedMatrix;
        Triangle[] triangles;
        // 공연장처럼 카메라를 통째로 둘러싸는 대형 메시의 시야 검사에만 사용한다.
        // 순서와 정밀 판정은 그대로 두고, 선분에서 벗어난 묶음만 건너뛴다.
        const int BlockSize = 32;
        readonly bool groupTriangles;
        LocalMesh stageMesh;
        Bounds[] blocks;
        Bounds bounds;
        bool built;

        public CameraMeshCollision() { }
        internal CameraMeshCollision(bool groupTriangles) => this.groupTriangles = groupTriangles;

        /// <summary>씬이 바뀌면 메시별 원본 캐시를 비운다(파괴된 런타임 메시를 붙잡지 않는다).</summary>
        internal static void ClearSharedCache() => localMeshes.Clear();

        /// <param name="deferrable">가림 표시처럼 한두 프레임 늦어도 되는 검사만 true. 카메라 벽 충돌은 항상 즉시 계산한다.</param>
        public bool Intersect(Mesh mesh, Matrix4x4 matrix, Vector3 origin, Vector3 direction,
            float radius, float maximum, out float distance, bool deferrable = false)
        {
            distance = maximum;
            if (mesh == null || !mesh.isReadable || direction.sqrMagnitude < .000001f) return false;
            if ((!built || cachedMesh != mesh || cachedMatrix != matrix) && !TryBuild(mesh, matrix, deferrable)) return false;
            direction.Normalize();
            var ray = new Ray(origin, direction);
            if (!MayHit(bounds, ray, radius, distance)) return false;
            bool found = false;
            int count = stageMesh != null ? stageMesh.Indices.Length / 3 : triangles.Length;
            for (int i = 0; i < count; i++) {
                if (blocks != null && i % BlockSize == 0 && !MayHit(blocks[i / BlockSize], ray, radius, distance)) {
                    i += BlockSize - 1;
                    continue;
                }
                var triangle = stageMesh != null ? WorldTriangle(stageMesh, i, cachedMatrix) : triangles[i];
                if (!MayHit(triangle.Bounds, ray, radius, distance)) continue;
                var a = triangle.A; var b = triangle.B; var c = triangle.C;
                var normal = triangle.Normal;
                float plane = Vector3.Dot(origin - a, normal);
                Vector3 projection = origin - normal * plane;
                if (Mathf.Abs(plane) <= radius && Inside(projection, triangle)) {
                    distance = 0; return true;
                }
                float speed = Vector3.Dot(direction, normal);
                if (Mathf.Abs(speed) > .000001f) {
                    // Both sides: the scene's visible material need not share mesh winding.
                    for (int side = -1; side <= 1; side += 2) {
                        float t = (side * radius - plane) / speed;
                        if (t >= 0 && t <= distance && Inside(origin + direction * t - normal * (side * radius), triangle)) {
                            distance = t; found = true;
                        }
                    }
                }
                found |= Edge(a, b, origin, direction, radius, ref distance);
                found |= Edge(b, c, origin, direction, radius, ref distance);
                found |= Edge(c, a, origin, direction, radius, ref distance);
            }
            return found;
        }

        /// <summary>이번 프레임 예산 안이면 월드 삼각형을 만든다. 첫 메시는 크기와 관계없이 허용해 항상 진행한다.</summary>
        bool TryBuild(Mesh mesh, Matrix4x4 matrix, bool deferrable)
        {
            var local = Local(mesh);
            int count = local.Indices.Length / 3;
            if (budgetFrame != Time.frameCount) { budgetFrame = Time.frameCount; budgetUsed = 0; }
            if (deferrable && budgetUsed > 0 && budgetUsed + count > TriangleBudgetPerFrame) return false;
            budgetUsed += Mathf.Max(1, count);
            Build(local, count, matrix);
            cachedMesh = mesh; cachedMatrix = matrix; built = true;
            return true;
        }

        static LocalMesh Local(Mesh mesh)
        {
            if (localMeshes.TryGetValue(mesh, out var local) && local.Matches(mesh)) return local;
            local = new LocalMesh { Vertices = mesh.vertices, Indices = mesh.triangles, VertexCount = mesh.vertexCount, Bounds = mesh.bounds };
            localMeshes[mesh] = local;
            return local;
        }

        void Build(LocalMesh local, int count, Matrix4x4 matrix)
        {
            // Only the two stage fade checks opt in. The physical camera wall path
            // keeps its immediate, fully cached triangles.
            if (groupTriangles && count >= BlockSize * 2) {
                stageMesh = local;
                BuildStageBlocks(local, matrix);
                return;
            }
            stageMesh = null;
            blocks = null;
            if (triangles == null || triangles.Length != count) {
                triangles = new Triangle[count];
            }
            bounds = new Bounds(matrix.MultiplyPoint3x4(count > 0 ? local.Vertices[local.Indices[0]] : Vector3.zero), Vector3.zero);
            for (int i = 0; i < count; i++) {
                triangles[i] = WorldTriangle(local, i, matrix);
                bounds.Encapsulate(triangles[i].Bounds);
            }
        }

        static Triangle WorldTriangle(LocalMesh local, int i, in Matrix4x4 matrix)
        {
            var vertices = local.Vertices; var indices = local.Indices;
            var a = matrix.MultiplyPoint3x4(vertices[indices[i * 3]]);
            var b = matrix.MultiplyPoint3x4(vertices[indices[i * 3 + 1]]);
            var c = matrix.MultiplyPoint3x4(vertices[indices[i * 3 + 2]]);
            var box = new Bounds(a, Vector3.zero); box.Encapsulate(b); box.Encapsulate(c);
            return new Triangle { A = a, B = b, C = c, Normal = Vector3.Cross(b - a, c - a).normalized, Bounds = box };
        }

        void BuildStageBlocks(LocalMesh local, Matrix4x4 matrix)
        {
            // Scan a mesh once, shared by all its renderers. Avoid expanding a large
            // venue into hundreds of thousands of world triangles on a camera cut.
            if (local.LocalBlocks == null) {
                var indices = local.Indices;
                var vertices = local.Vertices;
                const int stride = BlockSize * 3;
                local.LocalBlocks = new Bounds[(indices.Length + stride - 1) / stride];
                for (int i = 0; i < local.LocalBlocks.Length; i++) {
                    int start = i * stride, end = Mathf.Min(start + stride, indices.Length);
                    var min = vertices[indices[start]];
                    var max = min;
                    for (int j = start + 1; j < end; j++) {
                        var v = vertices[indices[j]];
                        if (v.x < min.x) min.x = v.x;
                        if (v.y < min.y) min.y = v.y;
                        if (v.z < min.z) min.z = v.z;
                        if (v.x > max.x) max.x = v.x;
                        if (v.y > max.y) max.y = v.y;
                        if (v.z > max.z) max.z = v.z;
                    }
                    local.LocalBlocks[i].SetMinMax(min, max);
                }
            }
            if (blocks == null || blocks.Length != local.LocalBlocks.Length)
                blocks = new Bounds[local.LocalBlocks.Length];
            // abs(M) * extents remains conservative under rotations, mirroring and shear.
            var abs = matrix;
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++) abs[row, col] = Mathf.Abs(matrix[row, col]);
            for (int i = 0; i < blocks.Length; i++) {
                var box = local.LocalBlocks[i];
                blocks[i].center = matrix.MultiplyPoint3x4(box.center);
                blocks[i].extents = abs.MultiplyVector(box.extents) + Vector3.one * .0001f;
                if (i == 0) bounds = blocks[i];
                else bounds.Encapsulate(blocks[i]);
            }
        }

        static bool MayHit(Bounds box, Ray ray, float radius, float maximum)
        {
            box.Expand(radius * 2);
            return box.Contains(ray.origin) || (box.IntersectRay(ray, out float hit) && hit <= maximum);
        }

        static bool Inside(Vector3 point, Triangle t) => t.Normal.sqrMagnitude > .5f
            && Vector3.Dot(Vector3.Cross(t.B - t.A, point - t.A), t.Normal) >= -.00001f
            && Vector3.Dot(Vector3.Cross(t.C - t.B, point - t.B), t.Normal) >= -.00001f
            && Vector3.Dot(Vector3.Cross(t.A - t.C, point - t.C), t.Normal) >= -.00001f;

        // A triangle's rounded boundary is three capsules: cylinder plus endpoint spheres.
        static bool Edge(Vector3 a, Vector3 b, Vector3 origin, Vector3 direction, float radius, ref float distance)
        {
            Vector3 edge = b - a;
            float length = edge.magnitude;
            bool found = Sphere(a, origin, direction, radius, ref distance);
            found |= Sphere(b, origin, direction, radius, ref distance);
            if (length < .000001f) return found;
            Vector3 axis = edge / length;
            Vector3 offset = origin - a;
            float along = Vector3.Dot(offset, axis), velocity = Vector3.Dot(direction, axis);
            Vector3 radial = offset - axis * along, radialVelocity = direction - axis * velocity;
            float c = radial.sqrMagnitude - radius * radius;
            if (along >= 0 && along <= length && c <= 0) { distance = 0; return true; }
            float aa = radialVelocity.sqrMagnitude, bb = Vector3.Dot(radial, radialVelocity);
            float discriminant = bb * bb - aa * c;
            if (aa < .000001f || discriminant < 0) return found;
            float t = (-bb - Mathf.Sqrt(discriminant)) / aa;
            float at = along + velocity * t;
            if (t >= 0 && t <= distance && at >= 0 && at <= length) { distance = t; return true; }
            return found;
        }

        static bool Sphere(Vector3 center, Vector3 origin, Vector3 direction, float radius, ref float distance)
        {
            Vector3 offset = origin - center;
            float c = offset.sqrMagnitude - radius * radius;
            if (c <= 0) { distance = 0; return true; }
            float b = Vector3.Dot(offset, direction), discriminant = b * b - c;
            if (discriminant < 0) return false;
            float t = -b - Mathf.Sqrt(discriminant);
            if (t < 0 || t > distance) return false;
            distance = t; return true;
        }
    }
}

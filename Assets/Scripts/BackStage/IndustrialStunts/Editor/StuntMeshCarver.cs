using System.Collections.Generic;
using UnityEngine;

namespace CurtainCall.BackStage.EditorTools
{
    /// <summary>볼록한 영역과 겹치는 부분을 잘라낸 새 메시를 만든다. 원본 메시는 건드리지 않는다.</summary>
    static class StuntMeshCarver
    {
        public sealed class Volume
        {
            public readonly List<Plane> Planes = new(); // 법선은 바깥쪽
            public Bounds Bounds;

            public static Volume Box(float x0, float x1, float y0, float y1, float z0, float z1)
            {
                var volume = new Volume { Bounds = new Bounds() };
                volume.Bounds.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));
                volume.Planes.Add(new Plane(Vector3.left, new Vector3(x0, 0, 0)));
                volume.Planes.Add(new Plane(Vector3.right, new Vector3(x1, 0, 0)));
                volume.Planes.Add(new Plane(Vector3.down, new Vector3(0, y0, 0)));
                volume.Planes.Add(new Plane(Vector3.up, new Vector3(0, y1, 0)));
                volume.Planes.Add(new Plane(Vector3.back, new Vector3(0, 0, z0)));
                volume.Planes.Add(new Plane(Vector3.forward, new Vector3(0, 0, z1)));
                return volume;
            }

            public static Volume Drum(float x, float z, float radius, float y0, float y1, int sides = 32)
            {
                var volume = new Volume { Bounds = new Bounds() };
                volume.Bounds.SetMinMax(new Vector3(x - radius, y0, z - radius), new Vector3(x + radius, y1, z + radius));
                volume.Planes.Add(new Plane(Vector3.down, new Vector3(0, y0, 0)));
                volume.Planes.Add(new Plane(Vector3.up, new Vector3(0, y1, 0)));
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides;
                    var normal = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    volume.Planes.Add(new Plane(normal, new Vector3(x, 0, z) + normal * radius));
                }
                return volume;
            }
        }

        struct Vertex
        {
            public Vector3 Position, Normal; public Vector2 A, B;
            public static Vertex Mix(Vertex a, Vertex b, float t) => new()
            {
                Position = Vector3.LerpUnclamped(a.Position, b.Position, t),
                Normal = Vector3.LerpUnclamped(a.Normal, b.Normal, t).normalized,
                A = Vector2.LerpUnclamped(a.A, b.A, t), B = Vector2.LerpUnclamped(a.B, b.B, t)
            };
        }

        /// <summary>바뀐 삼각형이 없으면 null.</summary>
        public static Mesh Carve(Mesh source, Matrix4x4 toWorld, IReadOnlyList<Volume> volumes)
        {
            var positions = source.vertices; var normals = source.normals; var a = source.uv; var b = source.uv2;
            bool hasNormals = normals.Length == positions.Length, hasA = a.Length == positions.Length, hasB = b.Length == positions.Length;
            var world = new Vector3[positions.Length];
            for (int i = 0; i < world.Length; i++) world[i] = toWorld.MultiplyPoint3x4(positions[i]);
            var toLocal = toWorld.inverse;
            var vertices = new List<Vertex>(positions.Length);
            for (int i = 0; i < positions.Length; i++)
                vertices.Add(new Vertex { Position = world[i], Normal = hasNormals ? normals[i] : Vector3.up,
                    A = hasA ? a[i] : default, B = hasB ? b[i] : default });
            bool changed = false;
            var output = new List<int>[source.subMeshCount];
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                output[sub] = new List<int>();
                var triangles = source.GetTriangles(sub);
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    var bounds = new Bounds(world[triangles[t]], Vector3.zero);
                    bounds.Encapsulate(world[triangles[t + 1]]); bounds.Encapsulate(world[triangles[t + 2]]);
                    var pieces = new List<List<Vertex>>();
                    bool cutTriangle = false;
                    foreach (var volume in volumes)
                    {
                        if (!volume.Bounds.Intersects(bounds)) continue;
                        if (pieces.Count == 0)
                            pieces.Add(new List<Vertex> { vertices[triangles[t]], vertices[triangles[t + 1]], vertices[triangles[t + 2]] });
                        var kept = new List<List<Vertex>>();
                        bool cut = false;
                        foreach (var piece in pieces) cut |= Subtract(piece, volume, kept);
                        if (!cut) continue;
                        pieces = kept; cutTriangle = changed = true;
                        if (kept.Count == 0) break;
                    }
                    if (!cutTriangle)
                    {
                        output[sub].Add(triangles[t]); output[sub].Add(triangles[t + 1]); output[sub].Add(triangles[t + 2]);
                        continue;
                    }
                    foreach (var piece in pieces)
                    {
                        int first = vertices.Count;
                        vertices.AddRange(piece);
                        for (int i = 1; i + 1 < piece.Count; i++) { output[sub].Add(first); output[sub].Add(first + i); output[sub].Add(first + i + 1); }
                    }
                }
            }
            if (!changed) return null;

            // 쓰지 않는 꼭짓점을 빼고 원래 로컬 좌표로 되돌린다.
            var remap = new Dictionary<int, int>();
            var p = new List<Vector3>(); var n = new List<Vector3>(); var ua = new List<Vector2>(); var ub = new List<Vector2>();
            foreach (var list in output)
                for (int i = 0; i < list.Count; i++)
                {
                    if (!remap.TryGetValue(list[i], out int index))
                    {
                        remap[list[i]] = index = p.Count;
                        var v = vertices[list[i]];
                        p.Add(toLocal.MultiplyPoint3x4(v.Position)); n.Add(v.Normal); ua.Add(v.A); ub.Add(v.B);
                    }
                    list[i] = index;
                }
            var mesh = new Mesh { indexFormat = p.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(p);
            if (hasNormals) mesh.SetNormals(n);
            if (hasA) mesh.SetUVs(0, ua);
            if (hasB) mesh.SetUVs(1, ub);
            mesh.subMeshCount = output.Length;
            for (int sub = 0; sub < output.Length; sub++) mesh.SetTriangles(output[sub], sub);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>영역 바깥 조각만 kept에 넣는다. 영역 안에 든 부분이 있었으면 true.</summary>
        static bool Subtract(List<Vertex> polygon, Volume volume, List<List<Vertex>> kept)
        {
            var rest = polygon;
            var outsides = new List<List<Vertex>>();
            foreach (var plane in volume.Planes)
            {
                Split(rest, plane, out var outside, out var inside);
                if (outside.Count >= 3) outsides.Add(outside);
                rest = inside;
                if (rest.Count < 3) { kept.Add(polygon); return false; }
            }
            kept.AddRange(outsides);
            return true;
        }

        static void Split(List<Vertex> polygon, Plane plane, out List<Vertex> outside, out List<Vertex> inside)
        {
            const float epsilon = 1e-4f;
            outside = new List<Vertex>(); inside = new List<Vertex>();
            bool anyOut = false, anyIn = false;
            foreach (var v in polygon)
            {
                float d = plane.GetDistanceToPoint(v.Position);
                anyOut |= d > epsilon; anyIn |= d < -epsilon;
            }
            if (!anyIn) { outside.AddRange(polygon); return; }
            if (!anyOut) { inside.AddRange(polygon); return; }
            for (int i = 0; i < polygon.Count; i++)
            {
                var from = polygon[i]; var to = polygon[(i + 1) % polygon.Count];
                float df = plane.GetDistanceToPoint(from.Position), dt = plane.GetDistanceToPoint(to.Position);
                if (df >= 0) outside.Add(from);
                if (df <= 0) inside.Add(from);
                if (df > 0 && dt < 0 || df < 0 && dt > 0)
                {
                    var middle = Vertex.Mix(from, to, df / (df - dt));
                    outside.Add(middle); inside.Add(middle);
                }
            }
        }
    }
}

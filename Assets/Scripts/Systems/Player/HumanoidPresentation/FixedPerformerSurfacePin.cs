using System;
using UnityEngine;

namespace CurtainCall.Player
{
    // Bind one point on a garment triangle. Only its three vertices need skinning
    // when a limb moves. Mesh reads and the ray search happen on binding only.
    internal sealed class FixedPerformerSurfacePin
    {
        internal readonly struct Vertex
        {
            readonly Transform[] bones;
            readonly BoneWeight weights;
            readonly Vector3 a, b, c, d;

            public Vertex(Vector3 p, BoneWeight w, Matrix4x4[] bind, Transform[] transforms)
            {
                bones = transforms;
                weights = w;
                a = bind[w.boneIndex0].MultiplyPoint3x4(p);
                b = bind[w.boneIndex1].MultiplyPoint3x4(p);
                c = bind[w.boneIndex2].MultiplyPoint3x4(p);
                d = bind[w.boneIndex3].MultiplyPoint3x4(p);
            }

            public Vector3 World()
            {
                Vector3 p = bones[weights.boneIndex0].TransformPoint(a) * weights.weight0;
                if (weights.weight1 > 0f) p += bones[weights.boneIndex1].TransformPoint(b) * weights.weight1;
                if (weights.weight2 > 0f) p += bones[weights.boneIndex2].TransformPoint(c) * weights.weight2;
                if (weights.weight3 > 0f) p += bones[weights.boneIndex3].TransformPoint(d) * weights.weight3;
                return p;
            }
        }

        // The fingers have already taken the crawl pose. Bind the low point on
        // each glove digit and the palm once, then skin just those points per frame.
        internal static Vertex[] BindGlovePads(SkinnedMeshRenderer skin, Transform wrist, Vector3 up)
        {
            var mesh = skin.sharedMesh;
            if (!mesh || !mesh.isReadable) return Array.Empty<Vertex>();
            var bones = skin.bones;
            var bind = mesh.bindposes;
            var weights = mesh.boneWeights;
            var positions = mesh.vertices;
            var onHand = Array.ConvertAll(bones, bone => bone && (bone == wrist || bone.IsChildOf(wrist)));
            var lowest = new float[bones.Length];
            var pads = new Vertex[bones.Length];
            for (int i = 0; i < lowest.Length; ++i) lowest[i] = float.PositiveInfinity;
            for (int i = 0; i < weights.Length; ++i)
            {
                var w = weights[i];
                int bone = w.boneIndex0;
                if (!onHand[bone]) continue;
                var vertex = new Vertex(positions[i], w, bind, bones);
                float height = Vector3.Dot(vertex.World() - wrist.position, up);
                if (height >= lowest[bone]) continue;
                lowest[bone] = height;
                pads[bone] = vertex;
            }
            int count = 0;
            for (int i = 0; i < pads.Length; ++i)
                if (lowest[i] < float.PositiveInfinity) pads[count++] = pads[i];
            Array.Resize(ref pads, count);
            return pads;
        }

        readonly Vertex a, b, c;
        readonly Vector3 barycentric;

        FixedPerformerSurfacePin(Vertex a, Vertex b, Vertex c, Vector3 barycentric)
        {
            this.a = a;
            this.b = b;
            this.c = c;
            this.barycentric = barycentric;
        }

        public Vector3 Position()
        {
            Vector3 p = a.World(), q = b.World(), r = c.World();

            return p * barycentric.x + q * barycentric.y + r * barycentric.z;
        }

        // A ray from inside the bind-pose limb finds its outermost cloth layer.
        public static FixedPerformerSurfacePin Bind(SkinnedMeshRenderer skin, Transform start, Transform end,
            float fraction, Vector3 outward, Transform index = null, Transform little = null, bool left = false)
        {
            var mesh = skin.sharedMesh;
            if (!mesh || !mesh.isReadable) return null;
            var bones = skin.bones;
            var bind = mesh.bindposes;
            var toWorld = skin.localToWorldMatrix;
            bool Rest(Transform t, out Vector3 p)
            {
                int i = Array.IndexOf(bones, t);
                p = i < 0 ? default : toWorld.MultiplyPoint3x4(bind[i].inverse.MultiplyPoint3x4(Vector3.zero));
                return i >= 0;
            }
            if (!Rest(start, out var from) || !Rest(end, out var to)) return null;
            if (index && little && Rest(index, out var radial) && Rest(little, out var ulnar))
                outward = Vector3.Cross(radial - ulnar, to - from) * (left ? 1f : -1f);
            outward = Vector3.ProjectOnPlane(outward, to - from).normalized;
            var toLocal = skin.worldToLocalMatrix;
            var origin = toLocal.MultiplyPoint3x4(Vector3.LerpUnclamped(from, to, fraction));
            var ray = toLocal.MultiplyVector(outward);
            return new Binder(skin).Ray(origin, ray);
        }

        // Several sole samples share a single read of the renderer arrays at bind time.
        internal sealed class Binder
        {
            readonly Transform[] bones;
            readonly Matrix4x4[] bind;
            readonly int[] faces;
            readonly BoneWeight[] weights;
            public readonly Vector3[] vertices;

            public Binder(SkinnedMeshRenderer skin)
            {
                var mesh = skin.sharedMesh;
                bones = skin.bones;
                bind = mesh.bindposes;
                vertices = mesh.vertices;
                faces = mesh.triangles;
                weights = mesh.boneWeights;
            }

            public FixedPerformerSurfacePin Ray(Vector3 origin, Vector3 ray)
            {
                int hit = -1;
                float far = 0f;
                Vector3 bary = default;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    Vector3 p = vertices[faces[i]], e = vertices[faces[i + 1]] - p, f = vertices[faces[i + 2]] - p;
                    Vector3 h = Vector3.Cross(ray, f), s = origin - p, q = Vector3.Cross(s, e);
                    float det = Vector3.Dot(e, h);
                    if (Mathf.Abs(det) <= 1e-7f * e.magnitude * h.magnitude) continue;
                    float u = Vector3.Dot(s, h) / det, v = Vector3.Dot(ray, q) / det;
                    if (u < 0f || v < 0f || u + v > 1f) continue;
                    float dist = Vector3.Dot(f, q) / det;
                    if (dist <= far) continue;
                    hit = i;
                    far = dist;

                    bary = new Vector3(1f - u - v, u, v);
                }
                if (hit < 0) return null;

                Vertex V(int i) => new Vertex(vertices[i], weights[i], bind, bones);
                return new FixedPerformerSurfacePin(V(faces[hit]), V(faces[hit + 1]), V(faces[hit + 2]), bary);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace CurtainCall.Player
{
    // Only the proximal trouser panels participate in lap contact. Cache their
    // topology at bind time and share the deformed vertices across hand probes.
    internal sealed class FixedPerformerLapSurface
    {
        readonly Vector3[] local, world;
        readonly BoneWeight[] weights;
        readonly int[] triangles, usedBones;
        readonly Transform[] bones;
        readonly Matrix4x4[] bind, matrices;

        public FixedPerformerLapSurface(SkinnedMeshRenderer skin, Transform thigh, Transform knee)
        {
            if (!skin || !skin.sharedMesh || !skin.sharedMesh.isReadable) return;
            var mesh = skin.sharedMesh;
            bones = skin.bones;
            bind = mesh.bindposes;
            int hipIndex = Array.IndexOf(bones, thigh), kneeIndex = Array.IndexOf(bones, knee);
            if (hipIndex < 0 || kneeIndex < 0) return;
            Vector3 hip = bind[hipIndex].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3 axis = bind[kneeIndex].inverse.MultiplyPoint3x4(Vector3.zero) - hip;
            var verts = mesh.vertices;
            var sourceWeights = mesh.boneWeights;

            var nearby = new bool[verts.Length];
            for (int i = 0; i < verts.Length; ++i)
            {
                Vector3 delta = verts[i] - hip;
                float t = Vector3.Dot(delta, axis) / axis.sqrMagnitude;
                nearby[i] = t > -.9f && t < 1f && (delta - axis * t).sqrMagnitude < axis.sqrMagnitude * .75f;
            }
            var indices = new Dictionary<int, int>();
            var faces = new List<int>();

            var source = mesh.triangles;
            for (int i = 0; i < source.Length; i += 3)
            {
                if (!nearby[source[i]] && !nearby[source[i + 1]] && !nearby[source[i + 2]]) continue;

                for (int j = i; j < i + 3; ++j)
                {
                    int v = source[j];
                    if (!indices.TryGetValue(v, out int dest))
                    {
                        dest = indices.Count;
                        indices.Add(v, dest);
                    }
                    faces.Add(dest);
                }
            }
            local = new Vector3[indices.Count];
            world = new Vector3[indices.Count];
            weights = new BoneWeight[indices.Count];
            var used = new HashSet<int>();
            foreach (var pair in indices)
            {
                local[pair.Value] = verts[pair.Key];
                var w = weights[pair.Value] = sourceWeights[pair.Key];
                used.Add(w.boneIndex0);
                if (w.weight1 > 0f) used.Add(w.boneIndex1);
                if (w.weight2 > 0f) used.Add(w.boneIndex2);
                if (w.weight3 > 0f) used.Add(w.boneIndex3);
            }
            triangles = faces.ToArray();

            usedBones = new int[used.Count];
            used.CopyTo(usedBones);
            matrices = new Matrix4x4[bones.Length];
        }

        public void Refresh()
        {
            if (triangles == null) return;
            foreach (int i in usedBones) matrices[i] = bones[i].localToWorldMatrix * bind[i];
            for (int i = 0; i < world.Length; ++i)
            {
                var w = weights[i];
                var v = local[i];
                Vector3 p = matrices[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0;
                if (w.weight1 > 0f) p += matrices[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1;
                if (w.weight2 > 0f) p += matrices[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2;
                if (w.weight3 > 0f) p += matrices[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
                world[i] = p;
            }
        }

        // Follow the visible layer where the belt, shirt hem or trouser fold covers the leg.
        public float OuterHeight(Vector3 origin, Vector3 axis, float limit, float height)
        {
            if (triangles == null) return height;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = world[triangles[i]], e = world[triangles[i + 1]] - a, f = world[triangles[i + 2]] - a;
                Vector3 h = Vector3.Cross(axis, f), s = origin - a, q = Vector3.Cross(s, e);
                float det = Vector3.Dot(e, h);
                if (Mathf.Abs(det) < 1e-10f) continue;
                float u = Vector3.Dot(s, h) / det, v = Vector3.Dot(axis, q) / det;
                if (u < 0f || v < 0f || u + v > 1f) continue;
                float d = Vector3.Dot(f, q) / det;
                if (d > height && d < limit) height = d;
            }
            return height;
        }

    }
}

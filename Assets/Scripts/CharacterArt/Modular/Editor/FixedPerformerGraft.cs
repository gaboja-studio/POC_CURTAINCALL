using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.CharacterArt.Editor
{
    // Both skins use the same receiver-space palette. The attached skin carries a strip
    // whose body-side edge uses the exact receiver positions and weights, even in motion.
    static class FixedPerformerGraft
    {
        sealed class Surface
        {
            public readonly List<Vector3> positions = new(), normals = new();
            public readonly List<BoneWeight> weights = new();
            public readonly List<Vector4>[] uv = Enumerable.Range(0,6).Select(_ => new List<Vector4>()).ToArray();
            public readonly List<int[]> triangles;
            public readonly Vector3[] sourcePositions;
            readonly Matrix4x4[] bindposes;

            public Surface(SkinnedMeshRenderer source, Transform target, Transform[] skeleton)
            {
                var mesh = source.sharedMesh;
                var byName = skeleton.Select((t,i) => (t.name,i)).ToDictionary(p => p.name,p => p.i);
                int[] remap = source.bones.Select(b => byName.TryGetValue(b.name,out int i) ? i :
                    throw new InvalidOperationException($"Missing donor bone {b.name} on {target.name}")).ToArray();
                var poses = mesh.bindposes;
                var transforms = remap.Select((j,i) => target.worldToLocalMatrix * skeleton[j].localToWorldMatrix * poses[i]).ToArray();
                var normalMatrices = transforms.Select(m => m.inverse.transpose).ToArray();
                var vertices = sourcePositions = mesh.vertices;
                var sourceNormals = mesh.normals;
                var sourceWeights = mesh.boneWeights;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var w = sourceWeights[i];
                    Vector3 point = default, normal = default;
                    void Blend(int bone, float weight)
                    {
                        if (weight <= 0) return;
                        point += weight * transforms[bone].MultiplyPoint3x4(vertices[i]);
                        normal += weight * normalMatrices[bone].MultiplyVector(sourceNormals[i]);
                    }
                    Blend(w.boneIndex0,w.weight0); Blend(w.boneIndex1,w.weight1);
                    Blend(w.boneIndex2,w.weight2); Blend(w.boneIndex3,w.weight3);
                    positions.Add(point);
                    normals.Add(normal.normalized);
                    w.boneIndex0 = remap[w.boneIndex0]; w.boneIndex1 = w.weight1 > 0 ? remap[w.boneIndex1] : 0;
                    w.boneIndex2 = w.weight2 > 0 ? remap[w.boneIndex2] : 0;
                    w.boneIndex3 = w.weight3 > 0 ? remap[w.boneIndex3] : 0;
                    weights.Add(w);
                }
                for (int i = 0; i < uv.Length; i++) mesh.GetUVs(i,uv[i]);
                bindposes = skeleton.Select(t => t.worldToLocalMatrix * target.localToWorldMatrix).ToArray();
                triangles = Enumerable.Range(0,mesh.subMeshCount).Select(i => mesh.GetTriangles(i)).ToList();
            }

            public int Append(Surface other, int index)
            {
                int next = positions.Count;
                positions.Add(other.positions[index]);
                normals.Add(other.normals[index]);
                weights.Add(other.weights[index]);
                for (int i = 0; i < uv.Length; i++) uv[i].Add(other.uv[i][index]);
                return next;
            }

            public Mesh Mesh(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(positions);
                mesh.SetNormals(normals);
                for (int i = 0; i < uv.Length; i++)
                    if (i == 1) mesh.SetUVs(i,uv[i]);
                    else mesh.SetUVs(i,uv[i].Select(v => (Vector2)v).ToList());
                mesh.bindposes = bindposes;
                mesh.boneWeights = weights.ToArray();
                mesh.subMeshCount = triangles.Count;
                for (int i = 0; i < triangles.Count; i++) mesh.SetTriangles(triangles[i],i,false);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // Weld UV splits only for traversing the triangulated cap boundary.
        static List<int[]> Rings(Surface surface, int[] triangles)
        {
            var weld = new Dictionary<Vector3,int>();
            int Vertex(int i)
            {
                var key = surface.sourcePositions[i];
                if (weld.TryGetValue(key,out int j)) return j;
                return weld[key] = i;
            }
            var counts = new Dictionary<(int,int),int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var p = Vertex(triangles[i]); var q = Vertex(triangles[i+1]); var r = Vertex(triangles[i+2]);
                if (p==q || q==r || p==r) continue;
                for (int j = 0; j < 3; j++)
                {
                    int a = Vertex(triangles[i+j]), b = Vertex(triangles[i+(j+1)%3]);
                    if (a == b) continue;
                    var edge = a < b ? (a,b) : (b,a);
                    counts.TryGetValue(edge,out int n);
                    counts[edge] = n + 1;
                }
            }
            var neighbors = new Dictionary<int,List<int>>();
            void Link(int a, int b)
            {
                if (!neighbors.TryGetValue(a,out var list)) neighbors[a] = list = new List<int>();
                list.Add(b);
            }
            foreach (var entry in counts)
            {
                if (entry.Value > 2) throw new InvalidOperationException("Non-manifold CutLining");
                if (entry.Value != 1) continue;
                var (a,b) = entry.Key;
                Link(a,b); Link(b,a);
            }
            if (neighbors.Count == 0 || neighbors.Values.Any(n => n.Count != 2))
                throw new InvalidOperationException("CutLining has no closed boundary");
            var remaining = new HashSet<int>(neighbors.Keys);
            var result = new List<int[]>();
            while (remaining.Count > 0)
            {
                int first = remaining.First(), current = first, previous = -1;
                var ring = new List<int>();
                do
                {
                    if (!remaining.Remove(current)) throw new InvalidOperationException("Intersecting cut boundaries");
                    ring.Add(current);
                    var next = neighbors[current];
                    (previous,current) = (current,next[0] == previous ? next[1] : next[0]);
                } while (current != first);
                result.Add(ring.ToArray());
            }
            return result;
        }

        static Vector3 Center(Surface surface, int[] ring) =>
            ring.Aggregate(Vector3.zero,(sum,i) => sum + surface.positions[i]) / ring.Length;

        // Some modeled clothing has a second small, disconnected cut contour (Monkey's
        // right shoulder). Keep that island's original lining when the other rig lacks it.
        static void CloseIsland(Surface source, Surface output, int[] cap, int[] ring, List<int> seam)
        {
            Vector3 Key(int i) => source.sourcePositions[i];
            var connected = new HashSet<Vector3>(ring.Select(Key));
            int before;
            do
            {
                before = connected.Count;
                for (int i=0;i<cap.Length;i+=3)
                    if (connected.Contains(Key(cap[i])) || connected.Contains(Key(cap[i+1])) || connected.Contains(Key(cap[i+2])))
                        for (int j=0;j<3;j++) connected.Add(Key(cap[i+j]));
            } while (before != connected.Count);
            var copies = new Dictionary<int,int>();
            for (int i=0;i<cap.Length;i+=3)
            {
                if (!connected.Contains(Key(cap[i]))) continue;
                for (int j=0;j<3;j++)
                {
                    int v = cap[i+j];
                    if (!copies.TryGetValue(v,out int dest)) copies[v] = dest = source==output ? v : output.Append(source,v);
                    seam.Add(dest);
                }
            }
        }

        static float[] Arc(Surface s, int[] ring)
        {
            var lengths = new float[ring.Length+1];
            for (int i = 0; i < ring.Length; i++)
                lengths[i+1] = lengths[i] + Vector3.Distance(s.positions[ring[i]],s.positions[ring[(i+1)%ring.Length]]);
            float perimeter = lengths[ring.Length];
            if (perimeter <= 0) throw new InvalidOperationException("Zero cut perimeter");
            for (int i = 1; i < lengths.Length; i++) lengths[i] /= perimeter;
            return lengths;
        }

        static void Join(Surface donor, int[] d, Surface host, int[] h, List<int> seam)
        {
            // Select phase and direction in the common renderer frame before zipper triangulation.
            var dc = Center(donor,d);
            var hc = Center(host,h);
            int start = Enumerable.Range(0,h.Length).OrderBy(i =>
                ((host.positions[h[i]]-hc).normalized - (donor.positions[d[0]]-dc).normalized).sqrMagnitude).First();
            Vector3 OrientedNormal(Surface s, int[] r, Vector3 center)
            {
                var n = Vector3.zero;
                for (int i = 0; i < r.Length; i++)
                    n += Vector3.Cross(s.positions[r[i]]-center,s.positions[r[(i+1)%r.Length]]-center);
                return n;
            }
            int step = Vector3.Dot(OrientedNormal(donor,d,dc),OrientedNormal(host,h,hc)) >= 0 ? 1 : -1;
            h = Enumerable.Range(0,h.Length).Select(i => h[(start+step*i+h.Length)%h.Length]).ToArray();
            var da = Arc(donor,d);
            var ha = Arc(host,h);
            var edge = h.Select(i => donor.Append(host,i)).ToArray();
            int a = 0, b = 0;
            while (a < d.Length || b < h.Length)
            {
                seam.Add(d[a%d.Length]);
                seam.Add(edge[b%h.Length]);
                if (b == h.Length || (a < d.Length && da[a+1] <= ha[b+1])) seam.Add(d[++a%d.Length]);
                else seam.Add(edge[++b%h.Length]);
            }
        }

        internal static (Mesh attached, Mesh loose) Build(string label, SkinnedMeshRenderer source,
            SkinnedMeshRenderer cap, Transform target, Transform[] skeleton, bool sameBody, int capSlot)
        {
            var donor = new Surface(source,target,skeleton);
            var cut = donor.triangles[capSlot];
            donor.triangles.RemoveAt(capSlot);
            donor.triangles.Add(cut); // BakePiece reads the last submesh.
            var loose = donor.Mesh(label + " Loose");
            try
            {
                donor.triangles.RemoveAt(donor.triangles.Count-1);
                if (!sameBody)
                {
                    var host = new Surface(cap,target,skeleton);
                    var targets = Rings(host,host.triangles.Single());
                    var sources = Rings(donor,cut);
                    var seam = new List<int>();
                    foreach (var ring in sources.OrderByDescending(r => r.Length))
                    {
                        if (targets.Count == 0) { CloseIsland(donor,donor,cut,ring,seam); continue; }
                        var center = Center(donor,ring);
                        var match = targets.OrderByDescending(r => r.Length).ThenBy(r => (Center(host,r)-center).sqrMagnitude).First();
                        targets.Remove(match);
                        Join(donor,ring,host,match,seam);
                    }
                    foreach (var extra in targets) CloseIsland(host,donor,host.triangles[0],extra,seam);
                    donor.triangles.Add(seam.ToArray());
                }
                return (donor.Mesh(label),loose);
            }
            catch { UnityEngine.Object.DestroyImmediate(loose); throw; }
        }
    }
}

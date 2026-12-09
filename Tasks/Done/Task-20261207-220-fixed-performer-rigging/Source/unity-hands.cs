using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CurtainCall.CharacterArt;
using UnityEditor;
using UnityEngine;

// Edit Mode Pipeline script.run_script --entry FixedHandReview.Run
public static class FixedHandReview
{
    const string Candidates = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/";
    static readonly string[] States = { "Idle", "Walk", "Run" };
    static readonly MethodInfo LateUpdate = typeof(PerformerFingerRig).GetMethod("LateUpdate",
        BindingFlags.NonPublic | BindingFlags.Instance);

    readonly struct Edge
    {
        readonly int a, b;
        readonly float t;
        public Edge(int a, int b, float t) { this.a = a; this.b = b; this.t = t; }
        public Vector3 At(Vector3[] points) => Vector3.LerpUnclamped(points[a], points[b], t);
    }

    // Follow opposite edges of the same triangles from the native graft into the pose.
    // Twelve diameters at each of three wrist stations detect directional flattening.
    sealed class Cuff
    {
        readonly SkinnedMeshRenderer skin;
        readonly List<(Edge a, Edge b, float length)> diameters = new();
        readonly Vector3[] rest, posed;
        readonly BoneWeight[] weights;
        readonly Transform[] bones;
        readonly Matrix4x4[] bind, skinning;
        public Cuff(SkinnedMeshRenderer skin, Transform lower, Transform wrist, Transform index, Transform little)
        {
            this.skin = skin;
            var mesh = skin.sharedMesh;
            rest = mesh.vertices;
            posed = new Vector3[rest.Length];
            weights = mesh.boneWeights;
            bones = skin.bones;
            bind = mesh.bindposes;
            skinning = new Matrix4x4[bones.Length];
            Vector3 At(Transform t) => bind[Array.IndexOf(bones, t)].inverse.GetColumn(3);
            var line = At(wrist) - At(lower);
            var normal = line.normalized;
            var across = Vector3.ProjectOnPlane(At(index) - At(little), normal).normalized;
            var triangles = mesh.triangles;
            foreach (float station in new[] { .92f, .98f, 1.04f })
            {
                var center = At(lower) + line * station;
                var edges = new List<Edge>();
                for (int i = 0; i < triangles.Length; i += 3)
                    for (int j = 0; j < 3; j++)
                    {
                        int a = triangles[i + j], b = triangles[i + (j + 1) % 3];
                        float da = Vector3.Dot(rest[a] - center, normal);
                        float db = Vector3.Dot(rest[b] - center, normal);
                        if ((da > 0) != (db > 0)) edges.Add(new Edge(a, b, da / (da - db)));
                    }
                if (edges.Count < 3) throw new InvalidDataException(skin.name + " missing wrist section");
                for (int deg = 0; deg < 180; deg += 15)
                {
                    var direction = Quaternion.AngleAxis(deg, normal) * across;
                    var sorted = edges.OrderBy(edge => Vector3.Dot(edge.At(rest), direction)).ToArray();
                    var a = sorted[0];
                    var b = sorted[sorted.Length - 1];
                    float length = skin.transform.TransformVector(a.At(rest) - b.At(rest)).magnitude;
                    if (!(length > 0)) throw new InvalidDataException(skin.name + " degenerate wrist diameter");
                    diameters.Add((a, b, length));
                }
            }
        }

        public float MinimumRatio()
        {
            for (int i = 0; i < bones.Length; i++) skinning[i] = bones[i].localToWorldMatrix * bind[i];
            for (int i = 0; i < rest.Length; i++)
            {
                var w = weights[i];
                var p = rest[i];
                posed[i] = skinning[w.boneIndex0].MultiplyPoint3x4(p) * w.weight0
                         + skinning[w.boneIndex1].MultiplyPoint3x4(p) * w.weight1
                         + skinning[w.boneIndex2].MultiplyPoint3x4(p) * w.weight2
                         + skinning[w.boneIndex3].MultiplyPoint3x4(p) * w.weight3;
            }
            return diameters.Min(pair => Vector3.Distance(pair.a.At(posed), pair.b.At(posed)) / pair.length);
        }
    }

    public static string Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Run in Edit Mode.");
        string dir = Directory.CreateDirectory("Library/FixedHandReview").FullName;
        string path = Path.Combine(dir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + ".csv");
        using var csv = new StreamWriter(path);
        csv.WriteLine("actor,state,phase,clip,path,side,mean_flex_deg,thumb_forward_dot,palm_inward_dot,min_cuff_diameter_vs_bind,repeat_drift_deg,repeat_drift_mm");
        int rows = 0, outside = 0;
        foreach (string name in new[] { "Penguin", "Seal", "Cat", "Monkey" })
        {
            var preview = new PreviewRenderUtility();
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Candidates + name + ".prefab");
                if (!prefab) throw new FileNotFoundException(name);
                var actor = preview.InstantiatePrefabInScene(prefab);
                var wardrobe = actor.GetComponent<PerformerWardrobe>();
                wardrobe.SendMessage("Awake");
                var rig = actor.GetComponent<PerformerFingerRig>();
                var anim = rig.animator;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.Rebind();
                var cuffs = new Cuff[2];
                for (int side = 0; side < 2; side++)
                {
                    int n = 15 * side;
                    var wrist = rig.joints[n].bone.parent;
                    cuffs[side] = new Cuff(wardrobe.segments[2 + side], wrist.parent, wrist,
                                           rig.joints[n + 3].bone, rig.joints[n + 12].bone);
                }
                var bones = rig.joints.Select(j => j.bone).Concat(new[] {
                    rig.joints[0].bone.parent, rig.joints[15].bone.parent,
                    rig.joints[0].bone.parent.parent, rig.joints[15].bone.parent.parent }).ToArray();

                foreach (var state in States)
                    for (int frame = 0; frame < 9; frame++)
                    {
                        float phase = frame / 8f;
                        int hash = Animator.StringToHash(state);
                        anim.Play("Base Layer." + state, 0, phase);
                        anim.Update(0);
                        if (anim.GetCurrentAnimatorStateInfo(0).shortNameHash != hash)
                            throw new InvalidOperationException("Unresolved state " + state);
                        var clip = anim.GetCurrentAnimatorClipInfo(0).Single(c => c.weight > .99f).clip;
                        foreach (bool direct in new[] { false, true })
                        {
                            if (direct)
                            {
                                // Deliberately leave the controller in a different state.
                                anim.Play("Base Layer." + (state == "Idle" ? "Run" : "Idle"), 0, 0);
                                anim.Update(0);
                                clip.SampleAnimation(actor, clip.length * phase);
                            }
                            void Correct()
                            {
                                if (direct) rig.ApplySampledPose(hash);
                                else LateUpdate.Invoke(rig, null);
                            }
                            Correct();
                            var rotation = bones.Select(b => b.localRotation).ToArray();
                            var position = bones.Select(b => b.position).ToArray();
                            for (int repeat = 0; repeat < 5; repeat++) Correct();
                            float drift = bones.Select((b,i) => Quaternion.Angle(rotation[i], b.localRotation)).Max();
                            float shift = bones.Select((b,i) => Vector3.Distance(position[i], b.position) * 1000).Max();
                            for (int side = 0; side < 2; ++side)
                            {
                                int n = side * 15;
                                Vector3 At(int joint) => rig.joints[n + joint].bone.position;
                                var wrist = rig.joints[n].bone.parent;
                                var radial = (At(3) - At(12)).normalized;
                                var distal = (At(6) - wrist.position).normalized;
                                var pad = Vector3.Cross(radial, distal).normalized * (side == 0 ? 1 : -1);
                                float inward = Vector3.Dot(pad, actor.transform.right * (side == 0 ? 1 : -1));
                                float forward = Vector3.Dot((At(2) - At(0)).normalized, actor.transform.forward);
                                float curl = rig.joints.Skip(n).Take(15).Average(j => Quaternion.Angle(j.open, j.bone.localRotation));
                                float ratio = cuffs[side].MinimumRatio();
                                csv.WriteLine(FormattableString.Invariant($"{name},{state},{phase:F3},{clip.name},{(direct ? "clip" : "controller")},{(side == 0 ? "Left" : "Right")},{curl:F3},{forward:F4},{inward:F4},{ratio:F4},{drift:F4},{shift:F5}"));
                                rows++;
                                if (!(curl > 15 && curl < 40 && forward > 0 && inward > .5f &&
                                      ratio > .85f && drift < .1f && shift < .05f)) outside++;
                            }
                        }
                    }
            }
            finally { preview.Cleanup(); }
        }
        return $"{rows} hand samples, {outside} outside hand limits. {path}";
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using CurtainCall.CharacterArt;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Pipeline run_script, FixedElbowReview.Run. Edit Mode, isolated gallery-prefab instances.
public static class FixedElbowReview
{
    const string Candidates = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/";
    const string Before = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~/Review/UnityElbows/Unity-20261208-010436";
    static readonly string[] States = { "Idle", "Walk", "Run", "RopeHang", "Hanging", "Carrying" };
    static readonly float[] Stations = { -.30f, -.12f, 0, .12f, .30f, .85f, .90f, .94f, .98f };
    static readonly Vector3 Missing = Vector3.one * float.NaN;
    struct Crossing { public int a,b; public float t; }

    // Slice the native cloth triangles once. Tracking the very same edge crossings
    // through deformation avoids measuring the palm or the other fold of a bent arm.
    sealed class Section
    {
        readonly Crossing[] edges;
        public Section(Vector3[] rest, int[] triangles, Vector3 center, Vector3 normal)
        {
            var found = new Dictionary<(int,int),Crossing>();
            for(int i=0;i<triangles.Length;i+=3)
                for(int j=0;j<3;j++)
                {
                    int a=triangles[i+j], b=triangles[i+(j+1)%3];
                    if(a>b) (a,b)=(b,a);
                    float da=Vector3.Dot(rest[a]-center,normal), db=Vector3.Dot(rest[b]-center,normal);
                    if ((da<0)==(db<0)) continue;
                    found[(a,b)] = new Crossing{a=a,b=b,t=da/(da-db)};
                }
            if(found.Count<3){edges=Array.Empty<Crossing>();return;}
            Vector3 Point(Crossing c) => Vector3.LerpUnclamped(rest[c.a],rest[c.b],c.t);
            var origin=found.Values.Aggregate(Vector3.zero,(s,c)=>s+Point(c))/found.Count;
            var x=Vector3.Cross(normal,Mathf.Abs(normal.y)<.8f?Vector3.up:Vector3.right).normalized;
            var y=Vector3.Cross(normal,x);
            edges=found.Values.OrderBy(c=>Mathf.Atan2(Vector3.Dot(Point(c)-origin,y),Vector3.Dot(Point(c)-origin,x))).ToArray();
        }
        public Vector3 Measure(Vector3[] vertices)
        {
            if(edges.Length==0)return Missing;
            var p=edges.Select(c=>Vector3.LerpUnclamped(vertices[c.a],vertices[c.b],c.t)).ToArray();
            var center=p.Aggregate(Vector3.zero,(s,v)=>s+v)/p.Length;
            Vector3 normal=Vector3.zero;
            for(int i=0;i<p.Length;i++) normal+=Vector3.Cross(p[i]-center,p[(i+1)%p.Length]-center);
            // Nested cuff bands can cancel the oriented area. Recover a plane from
            // the longest chord from the centroid and the widest triangle on it.
            // Manual normalization matters here: these cross products are in m².
            if(normal.sqrMagnitude < 1e-15f)
            {
                var chord=p.Select(v=>v-center).OrderByDescending(v=>v.sqrMagnitude).First();
                normal=p.Select(v=>Vector3.Cross(chord,v-center)).OrderByDescending(v=>v.sqrMagnitude).First();
            }
            if(!(normal.sqrMagnitude>1e-20f))return Missing;
            normal/=normal.magnitude;
            var x=Vector3.Cross(normal,Mathf.Abs(normal.y)<.8f?Vector3.up:Vector3.right).normalized;
            var y=Vector3.Cross(normal,x);
            var points=p.Select(v=>new Vector2(Vector3.Dot(v-center,x),Vector3.Dot(v-center,y)))
                .Distinct().OrderBy(v=>v.x).ThenBy(v=>v.y).ToArray();
            float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
            var hull=new List<Vector2>();
            void Half(IEnumerable<Vector2> sequence)
            {
                int start=hull.Count;
                foreach(var v in sequence)
                {
                    while(hull.Count>=start+2 && Cross(hull[hull.Count-1]-hull[hull.Count-2],v-hull[hull.Count-1])<=0)
                        hull.RemoveAt(hull.Count-1);
                    hull.Add(v);
                }
                hull.RemoveAt(hull.Count-1);
            }
            if(points.Length<3)return Missing;
            Half(points); Half(Enumerable.Reverse(points));
            if(hull.Count<3)return Missing;
            float narrow=float.PositiveInfinity, broad=0, area=0;
            for(int i=0;i<hull.Count;i++)
            {
                var a=hull[i]; var b=hull[(i+1)%hull.Count];
                area+=Cross(a,b);
                float length=(b-a).magnitude;
                if(length<1e-6f)continue;
                var axis=(b-a)/length; var across=new Vector2(-axis.y,axis.x);
                float Width(Vector2 u)=>hull.Max(v=>Vector2.Dot(v,u))-hull.Min(v=>Vector2.Dot(v,u));
                float thickness=Width(across);
                if(thickness<narrow){narrow=thickness;broad=Width(axis);}
            }
            if(!(narrow>1e-6f && broad>1e-6f && Mathf.Abs(area)>1e-12f))return Missing;
            return new Vector3(narrow,broad,Mathf.Abs(area)*.5f);
        }
    }

    sealed class Arm
    {
        public readonly Transform upper,lower,hand;
        public readonly SkinnedMeshRenderer skin;
        public readonly Section[] rings;
        public readonly Vector3[] native;
        readonly Matrix4x4[] bind;
        readonly Transform[] bones;
        readonly BoneWeight[] weights;
        readonly Vector3[] raw;
        public readonly Vector3 lowerBindPos,handBindPos,rollAxis;
        public readonly Quaternion lowerBindRot;
        public Arm(Animator anim,SkinnedMeshRenderer renderer,bool left,bool wholeBody)
        {
            upper=anim.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
            lower=anim.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
            hand=anim.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            skin=renderer; var mesh=skin.sharedMesh;
            raw=mesh.vertices; weights=mesh.boneWeights; bones=skin.bones; bind=mesh.bindposes;
            Matrix4x4 Bind(Transform t)=>skin.transform.localToWorldMatrix*bind[Array.IndexOf(bones,t)].inverse;
            var u=Bind(upper); var e=Bind(lower); var h=Bind(hand);
            Vector3 ToPoint(Matrix4x4 m)=>m.MultiplyPoint3x4(Vector3.zero);
            var upperLine=ToPoint(e)-ToPoint(u); var foreLine=ToPoint(h)-ToPoint(e);
            var local=Bind(lower.parent).inverse*e;
            lowerBindPos=ToPoint(local); lowerBindRot=local.rotation;
            handBindPos=ToPoint(Bind(hand.parent).inverse*h);
            rollAxis=e.inverse.MultiplyVector(foreLine).normalized;
            var rest=raw.Select(skin.transform.TransformPoint).ToArray();
            var tris=mesh.triangles;
            if(wholeBody)
            {
                var armBone=bones.Select(b=>b.IsChildOf(upper)).ToArray();
                float Weight(BoneWeight w)=>(armBone[w.boneIndex0]?w.weight0:0)+(armBone[w.boneIndex1]?w.weight1:0)+
                    (armBone[w.boneIndex2]?w.weight2:0)+(armBone[w.boneIndex3]?w.weight3:0);
                var selected=new List<int>();
                for(int i=0;i<tris.Length;i+=3)
                    if(Weight(weights[tris[i]])+Weight(weights[tris[i+1]])+Weight(weights[tris[i+2]])>1.5f)
                        selected.AddRange(new[]{tris[i],tris[i+1],tris[i+2]});
                tris=selected.ToArray();
            }
            rings=Stations.Select(s=>new Section(rest,tris,ToPoint(e)+s*(s<0?upperLine:foreLine),
                s<0?upperLine.normalized:s>0?foreLine.normalized:(upperLine.normalized+foreLine.normalized).normalized)).ToArray();
            native=rings.Select(r=>r.Measure(rest)).ToArray();
        }
        public float Twist()
        {
            var q=Quaternion.Inverse(lowerBindRot)*lower.localRotation;
            return Mathf.DeltaAngle(0,2*Mathf.Rad2Deg*Mathf.Atan2(Vector3.Dot(new Vector3(q.x,q.y,q.z),rollAxis),q.w));
        }
        public Vector3[] Sample(Mesh scratch)
        {
            skin.BakeMesh(scratch,false);
            var v=scratch.vertices;
            // Check the BakeMesh coordinate convention against independent world skinning.
            // Imported candidates may carry non-unit renderer scale.
            var matrix=bones.Select((b,i)=>b.localToWorldMatrix*bind[i]).ToArray();
            var unit=Matrix4x4.TRS(skin.transform.position,skin.transform.rotation,Vector3.one);
            var full=skin.transform.localToWorldMatrix;
            float Error(Matrix4x4 frame)
            {
                float worst=0;
                for(int i=0;i<v.Length;i+=Math.Max(1,v.Length/31))
                {
                    var w=weights[i];
                    var expected=matrix[w.boneIndex0].MultiplyPoint3x4(raw[i])*w.weight0+
                        matrix[w.boneIndex1].MultiplyPoint3x4(raw[i])*w.weight1+
                        matrix[w.boneIndex2].MultiplyPoint3x4(raw[i])*w.weight2+
                        matrix[w.boneIndex3].MultiplyPoint3x4(raw[i])*w.weight3;
                    worst=Mathf.Max(worst,Vector3.Distance(frame.MultiplyPoint3x4(v[i]),expected));
                }
                return worst;
            }
            float a=Error(unit),b=Error(full);
            if(Mathf.Min(a,b)>.003f) throw new InvalidOperationException($"Bake space mismatch {skin.name}: {a}, {b} m");
            var frame=a<b?unit:full;
            for(int i=0;i<v.Length;i++)v[i]=frame.MultiplyPoint3x4(v[i]);
            return rings.Select(r=>r.Measure(v)).ToArray();
        }
    }

    static Vector3 Ratios(Vector3[] sections)
    {
        if (sections.Take(5).Any(s => float.IsNaN(s.x))) return Missing;
        var refSize = (sections[0] + sections[4]) * .5f;
        var waist = Vector3.Min(sections[1], Vector3.Min(sections[2], sections[3]));
        return new Vector3(waist.x / refSize.x, waist.y / refSize.y, waist.z / refSize.z);
    }

    static string Pose(GameObject actor, Animator anim, string state, int frame)
    {
        bool carrying = state == "Carrying";
        int carry = anim.GetLayerIndex("Carry");
        float phase = frame / 7f;
        if (carry < 1) throw new InvalidOperationException("Missing Carry controller layer");
        anim.SetLayerWeight(carry, carrying ? 1 : 0);
        anim.Play("Base Layer." + (carrying ? "Idle" : state), 0, phase);
        if (carrying) anim.Play("Carry.Carrying", carry, phase);
        anim.Update(0);
        int layer = carrying ? carry : 0;
        if (anim.GetCurrentAnimatorStateInfo(layer).shortNameHash != Animator.StringToHash(state))
            throw new InvalidOperationException("Unresolved animator state " + state);
        actor.GetComponent<PerformerFingerRig>()?.ApplyAnimatedCurl(
            PerformerFingerRig.GripFor(anim.GetCurrentAnimatorStateInfo(0).shortNameHash));
        var clips = anim.GetCurrentAnimatorClipInfo(layer).Where(c => c.weight > 0 && c.clip).ToArray();
        if (clips.Length == 0) throw new InvalidOperationException("No active animation clip in " + state);
        return string.Join("+", clips.Select(c => c.clip.name));
    }

    static bool Photo(PreviewRenderUtility preview, Transform actor, Arm arm, bool left,
                      bool side, bool historic, string path)
    {
        var c = preview.camera;
        var center = historic ? arm.lower.position : Vector3.Lerp(arm.lower.position, arm.hand.position, .30f);
        var direction = side ? (left ? actor.right : -actor.right) : actor.forward;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            preview.BeginStaticPreview(new Rect(0, 0, 512, 512));
            c.orthographic = true;
            c.orthographicSize = historic ? .195f : Mathf.Max(.19f, .90f * Vector3.Distance(arm.lower.position, arm.hand.position));
            c.transform.position = center + direction * 1.4f;
            c.transform.LookAt(center, actor.up);
            c.nearClipPlane = .02f;
            c.farClipPlane = 5;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(.18f, .21f, .24f);
            preview.Render(true);
            var photo = preview.EndStaticPreview();
            try
            {
                var pixels = photo.GetPixels32();
                var first = pixels[0];
                int different = pixels.Count(v => Math.Abs(v.r-first.r) + Math.Abs(v.g-first.g) + Math.Abs(v.b-first.b) > 18);
                if (different < 512 && attempt < 2) continue;
                File.WriteAllBytes(path, photo.EncodeToPNG());
                return different >= 512;
            }
            finally { Object.DestroyImmediate(photo); }
        }
        return false;
    }

    static string Csv(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";

    public static string Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Run in Edit Mode");
        string dir = Path.Combine("Library/ElbowReview", "Final-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff"));
        Directory.CreateDirectory(dir);
        var imageDir = Directory.CreateDirectory(Path.Combine(dir, "photos")).FullName;
        using var csv = new StreamWriter(Path.Combine(dir, "measurements.csv"));
        using var photos = new StreamWriter(Path.Combine(dir, "photos.csv"));
        csv.WriteLine("actor,surface,side,pose,phase,trial,station,narrow_mm,broad_mm,hull_mm2,narrow_vs_bind,broad_vs_bind,area_vs_bind,narrow_vs_adj,broad_vs_adj,area_vs_adj,twist_deg,bend_deg,clip,section_status");
        photos.WriteLine("actor,surface,side,selection,pose,phase,bend_deg,clip,view,file,status");
        foreach (var name in new[]{"Penguin","Seal","Cat","Monkey"})
        {
            var frames = new Dictionary<string, List<(string label,string state,int frame)>>();
            foreach (bool imported in new[]{false,true})
            {
                var preview = new PreviewRenderUtility();
                var baked = new Mesh();
                try
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Candidates + name + ".prefab");
                    string surface = imported ? "FBX-Stage0" : "graft";
                    var asset = imported ? AssetDatabase.LoadAssetAtPath<GameObject>(
                        "Assets/_ThirdParty/CharacterArt/FixedPerformers/Game/" + name + ".fbx") : prefab;
                    if (!asset || !prefab) throw new FileNotFoundException(name + " " + surface);
                    var actor = preview.InstantiatePrefabInScene(asset);
                    var anim = actor.GetComponent<Animator>();
                    var wardrobe = actor.GetComponent<PerformerWardrobe>();
                    SkinnedMeshRenderer stage = null;
                    if (imported)
                    {
                        actor.transform.localScale = prefab.transform.localScale;
                        actor.transform.SetPositionAndRotation(prefab.transform.position, prefab.transform.rotation);
                        anim.runtimeAnimatorController = prefab.GetComponent<Animator>().runtimeAnimatorController;
                        foreach (var renderer in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        {
                            renderer.enabled = renderer.name == "Stage0";
                            if (renderer.enabled) stage = renderer;
                        }
                    }
                    else wardrobe.SendMessage("Awake");
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    anim.Rebind();
                    anim.Update(0);
                    preview.ambientColor = new Color(.55f,.55f,.55f);
                    preview.lights[0].intensity = 1.1f;
                    preview.lights[0].transform.rotation = Quaternion.Euler(25,155,0);
                    foreach (bool left in new[]{true,false})
                    {
                        var arm = new Arm(anim, imported ? stage : wardrobe.segments[left ? 2 : 3], left, imported);
                        string side = left ? "Left" : "Right";
                        float Bend() => Vector3.Angle(arm.lower.position-arm.upper.position, arm.hand.position-arm.lower.position);
                        void Record(Vector3[] m, string state, int frame, string clip)
                        {
                            var r = Ratios(m);
                            for (int i = 0; i < m.Length; i++)
                            {
                                var v = m[i]; var n = arm.native[i];
                                bool bind = state == "Bind";
                                string status = float.IsNaN(n.x) ? "missing-bind-section" :
                                    float.IsNaN(v.x) ? "degenerate-posed-section" : "ok";
                                csv.WriteLine(FormattableString.Invariant($"{name},{surface},{side},{state},{frame/7f:F3},{(bind?"native":"baseline")},{Stations[i]:F2},{1000*v.x:F3},{1000*v.y:F3},{1e6f*v.z:F3},{v.x/n.x:F4},{v.y/n.y:F4},{v.z/n.z:F4},{r.x:F4},{r.y:F4},{r.z:F4},{(bind?0:arm.Twist()):F2},{(bind?float.NaN:Bend()):F2},{Csv(clip)},{status}"));
                            }
                        }
                        Record(arm.native, "Bind", 0, "");
                        float worst = float.PositiveInfinity, wrist = float.PositiveInfinity, bent = -1;
                        int hangFrame = 0, wristFrame = 0, bentFrame = 0;
                        string bentPose = "";
                        foreach (var state in States)
                            for (int k = 0; k < 7; k++)
                            {
                                string clip = Pose(actor, anim, state, k);
                                var sizes = arm.Sample(baked);
                                Record(sizes, state, k, clip);
                                var ratio = Ratios(sizes).x;
                                float cuff = sizes[sizes.Length-1].x / arm.native[sizes.Length-1].x;
                                if (state == "Hanging" && ratio < worst) { worst = ratio; hangFrame = k; }
                                if (state == "Hanging" && cuff < wrist) { wrist = cuff; wristFrame = k; }
                                if (Bend() > bent) { bent = Bend(); bentPose = state; bentFrame = k; }
                            }
                        if (!imported) frames[side] = new List<(string,string,int)> {
                            ("hang-elbow","Hanging",hangFrame), ("hang-wrist","Hanging",wristFrame),
                            ("max-bend",bentPose,bentFrame), ("run","Run",3), ("idle","Idle",0)
                        };
                        var shots = new List<(string label,string state,int frame)>(frames[side]);
                        var old = Directory.GetFiles(Before, $"{name}-{surface}-{side}-Hanging-*-front.png").Single();
                        var parts = Path.GetFileNameWithoutExtension(old).Split('-');
                        string oldPhase = parts[parts.Length-2];
                        shots.Add(("historic", "Hanging", Mathf.RoundToInt(7 * float.Parse(oldPhase, CultureInfo.InvariantCulture))));
                        foreach (var shot in shots)
                        {
                            string clip = Pose(actor, anim, shot.state, shot.frame);
                            foreach (bool lateral in new[]{false,true})
                            {
                                string view = lateral ? "side" : "front";
                                string file = $"{name}-{surface}-{side}-{shot.label}-{view}.png";
                                bool ok = Photo(preview, actor.transform, arm, left, lateral, shot.label=="historic", Path.Combine(imageDir,file));
                                photos.WriteLine(FormattableString.Invariant($"{name},{surface},{side},{shot.label},{shot.state},{shot.frame/7f:F3},{Bend():F2},{Csv(clip)},{view},{file},{(ok?"ok":"empty-preview")}"));
                            }
                        }
                        csv.Flush();
                        photos.Flush();
                    }
                }
                finally { Object.DestroyImmediate(baked); preview.Cleanup(); }
            }
        }
        return Path.GetFullPath(dir);
    }
}

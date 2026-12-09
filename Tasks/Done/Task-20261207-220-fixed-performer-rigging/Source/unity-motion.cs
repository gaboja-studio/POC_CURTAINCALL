using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using BodyPart = CurtainCall.Player.BodyPart;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

// Run with Unity Pipeline run_script, entry FixedMotionReview.Run, while in Edit Mode.
public static class FixedMotionReview
{
    const string Root = "Assets/_ThirdParty/CharacterArt/FixedPerformers";
    static readonly string[] Names = { "Penguin", "Seal", "Cat", "Monkey" };
    static readonly string[] States = { "Idle","Walk","Run","Crouch","Crawl","JumpLand","Hanging","RopeHang","Carrying" };
    static readonly HumanBodyBones[] Bones = {
        HumanBodyBones.Head, HumanBodyBones.Neck, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm,
        HumanBodyBones.LeftHand, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleDistal,
        HumanBodyBones.RightHand, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot
    };

    static Dictionary<string,AnimationClip> Effective(RuntimeAnimatorController controller)
    {
        var source = controller as AnimatorOverrideController;
        var overrides = new List<KeyValuePair<AnimationClip,AnimationClip>>();
        if (source) source.GetOverrides(overrides);
        var clips = controller.animationClips.Distinct().GroupBy(c=>c.name).ToDictionary(g=>g.Key,g=>g.First());
        var animator = (source ? source.runtimeAnimatorController : controller) as AnimatorController;
        var replacements = overrides.ToDictionary(pair=>pair.Key,pair=>pair.Value);
        void Visit(AnimatorStateMachine machine)
        {
            foreach (var child in machine.states)
                if (child.state.motion is AnimationClip clip)
                    clips[child.state.name] = replacements.TryGetValue(clip,out var updated) && updated ? updated : clip;
            foreach (var child in machine.stateMachines) Visit(child.stateMachine);
        }
        if (animator) foreach (var layer in animator.layers) Visit(layer.stateMachine);
        return clips;
    }

    // Write the actual skinned surfaces used by the gameplay wardrobe. The Blender
    // verifier can then test finger/finger intersections in Unity's retargeted clips.
    public static string ExportHandSurfaces()
    {
        const string folder = "Library/FiveFingerReview/Unity";
        Directory.CreateDirectory(folder);
        using var curls=new StreamWriter(Path.Combine(folder,"curl.csv"));
        curls.WriteLine("actor,side,state,sample,mean_joint_flex_deg,max_joint_flex_deg");
        foreach (string name in Names)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Candidates/"+name+".prefab");
            using var review = new PreviewSession(prefab);
            var actor=review.actor;
            var clips=Effective(actor.GetComponent<Animator>().runtimeAnimatorController);
            var wardrobe=actor.GetComponent<PerformerWardrobe>();
            foreach (int limb in new[]{2,3})
            {
                string side=limb==2 ? "Left" : "Right";
                var skin=wardrobe.segments[limb];
                var source=skin.sharedMesh;
                var bones=skin.bones;
                var digits=new[]{"Thumb","Index","Middle","Ring","Pinky"};
                var digitByBone=bones.Select(b=>Array.FindIndex(digits,d=>b.name.Contains(side+"Hand"+d))).ToArray();
                var labels=source.boneWeights.Select(w=>{
                    float[] sums=new float[5];
                    void Add(int index,float weight){int d=digitByBone[index];if(d>=0)sums[d]+=weight;}
                    Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);
                    Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);
                    return Array.FindIndex(sums,total=>total>=.70f);
                }).ToArray();
                var faces=digits.Select(d=>new List<int>()).ToArray();
                var triangles=source.triangles;
                for(int i=0;i<triangles.Length;i+=3)
                {
                    int a=triangles[i],b=triangles[i+1],c=triangles[i+2],d=labels[a];
                    if(d>=0 && labels[b]==d && labels[c]==d)faces[d].AddRange(new[]{a,b,c});
                }
                if(faces.Any(f=>f.Count==0))throw new InvalidOperationException(name+" "+side+" missing digit surface");
                using var stream=new BinaryWriter(File.Create(Path.Combine(folder,name+"-"+side+".bin")));
                stream.Write(source.vertexCount);
                foreach(var face in faces){stream.Write(face.Count);foreach(int index in face)stream.Write(index);}
                var baked=new Mesh();
                try{
                    foreach(var state in States)
                    {
                        var clip=clips[state];
                        for(int i=0;i<9;i++)
                        {
                            clip.SampleAnimation(actor,clip.length*i/8f);
                            var handRig=actor.GetComponent<PerformerFingerRig>();
                            handRig.ApplySampledPose(Animator.StringToHash(state));
                            var angles=handRig.joints.Where(j=>j.bone.name.Contains(side+"Hand"))
                                .Select(j=>Quaternion.Angle(j.open,j.bone.localRotation)).ToArray();
                            curls.WriteLine(FormattableString.Invariant($"{name},{side},{state},{i},{angles.Average():F3},{angles.Max():F3}"));
                            skin.BakeMesh(baked,true);
                            foreach(var v in baked.vertices)
                            {
                                var p=skin.transform.TransformPoint(v);
                                stream.Write(p.x);stream.Write(p.y);stream.Write(p.z);
                            }
                        }
                    }
                }finally{Object.DestroyImmediate(baked);}
            }
        }
        File.WriteAllLines(Path.Combine(folder,"states.txt"),States);
        return "8 Unity gameplay hands, 81 sampled poses per hand";
    }

    // Angle between the elbow-to-wrist line and the palm towards the middle knuckle.
    public static string MeasureWrists()
    {
        var rows = new List<string>{"actor,side,state,sample,forearm_to_palm_degrees"};
        foreach (string name in Names)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Candidates/" + name + ".prefab");
            using var preview = new PreviewSession(prefab);
            var actor = preview.actor;
            var animator = actor.GetComponent<Animator>();
            var clips = Effective(animator.runtimeAnimatorController);
            foreach (var state in States)
            {
                var clip = clips[state];
                for (int frame = 0; frame <= 16; frame++)
                {
                    clip.SampleAnimation(actor, clip.length * frame / 16f);
                    actor.GetComponent<PerformerFingerRig>().ApplySampledPose(Animator.StringToHash(state));
                    foreach (bool left in new[]{true, false})
                    {
                        Vector3 At(HumanBodyBones bone) => animator.GetBoneTransform(bone).position;
                        var elbow = At(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                        var wrist = At(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                        var knuckle = At(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                        float bend = Vector3.Angle(wrist - elbow, knuckle - wrist);
                        rows.Add(FormattableString.Invariant($"{name},{(left ? "Left" : "Right")},{state},{frame},{bend:F3}"));
                    }
                }
            }
        }
        File.WriteAllLines(Root + "/Source~/Review/unity-wrists.csv", rows);
        return $"{rows.Count - 1} wrist measurements";
    }

    public static object Run()
    {
        var lines = new List<string>{"character,state,clip,samples,max_joint_angle_from_first,peak_finger_angle,max_wrist_travel_m"};
        foreach (var name in Names)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Candidates/"+name+".prefab");
            if (!prefab) throw new InvalidOperationException("Missing candidate "+name);
            using (var review = new PreviewSession(prefab))
            {
                var animator = review.actor.GetComponent<Animator>();
                var clips = Effective(animator.runtimeAnimatorController);
                var bones = Bones.Select(animator.GetBoneTransform).ToArray();
                if (bones.Any(b=>!b)) throw new InvalidOperationException(name+" is missing a hand, neck, or limb mapping");
                var sheet = new Texture2D(4*256,States.Length*256,TextureFormat.RGB24,false);
                try
                {
                    int row = 0;
                    foreach (string state in States)
                    {
                        if (!clips.TryGetValue(state,out var clip))
                            throw new InvalidOperationException(state+" missing; clips="+string.Join(" / ",clips.Keys));
                        Quaternion[] first=null;
                        Vector3 wrist=default;
                        float maxAngle=0, finger=0, travel=0;
                        for (int s=0; s<9; s++)
                        {
                            float phase=s/8f;
                            clip.SampleAnimation(review.actor,clip.length*phase);
                            review.actor.GetComponent<PerformerFingerRig>().ApplySampledPose(Animator.StringToHash(state));
                            var rotations=bones.Select(b=>b.localRotation).ToArray();
                            if (first==null) {first=rotations; wrist=bones[4].position;}
                            for (int i=0;i<bones.Length;i++)
                            {
                                float angle=Quaternion.Angle(first[i],rotations[i]);
                                if (!float.IsFinite(angle)) throw new InvalidOperationException(name+" "+state+" invalid rotation");
                                maxAngle=Mathf.Max(maxAngle,angle);
                                if (i==5 || i==6) finger=Mathf.Max(finger,angle);
                            }
                            travel=Mathf.Max(travel,Vector3.Distance(wrist,bones[4].position));
                            if (s==0 || s==2 || s==4 || s==6)
                            {
                                var cell=review.Render();
                                sheet.SetPixels(s/2*256,(States.Length-1-row)*256,256,256,cell.GetPixels());
                                Object.DestroyImmediate(cell);
                            }
                        }
                        lines.Add(FormattableString.Invariant($"{name},{state},{clip.name},9,{maxAngle:F3},{finger:F3},{travel:F5}"));
                        row++;
                    }
                    sheet.Apply();
                    File.WriteAllBytes(Root+"/Source~/Review/"+name+"-unity-motion.png",sheet.EncodeToPNG());
                    review.CaptureInjury(name,clips);
                }
                finally { Object.DestroyImmediate(sheet); }
            }
        }
        File.WriteAllLines(Root+"/Source~/Review/unity-motion.csv",lines);
        return $"Sampled {lines.Count-1} actual controller clips at nine times each";
    }

    public static string CaptureSections()
    {
        foreach (string name in new[]{"Penguin","Seal"})
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Candidates/"+name+".prefab");
            using var session=new PreviewSession(prefab);
            session.CaptureSection(name, name=="Penguin" ? 0 : 2);
        }
        return "Two costumes at two viewing angles, four states each";
    }

    sealed class PreviewSession : IDisposable
    {
        readonly PreviewRenderUtility preview = new PreviewRenderUtility();
        readonly List<(SkinnedMeshRenderer skin, Mesh mesh)> visible = new List<(SkinnedMeshRenderer, Mesh)>();
        public readonly GameObject actor;
        public PreviewSession(GameObject prefab)
        {
            actor=preview.InstantiatePrefabInScene(prefab);
            var wardrobe=actor.GetComponent<PerformerWardrobe>();
            wardrobe.SendMessage("Awake");
            wardrobe.SetSurface(0,false);
            var animator=actor.GetComponent<Animator>();
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            // Editor camera-only previews can reuse the first GPU skinning result.
            // Bake the active Unity renderer at the sampled bone pose before each photograph.
            foreach (var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (skin.forceRenderingOff || skin.name.StartsWith("Loose",StringComparison.Ordinal)) continue;
                var baked = new Mesh();
                visible.Add((skin,baked));
                skin.forceRenderingOff=true;
            }
            if (visible.Count == 0) throw new InvalidOperationException("No active skinned surfaces");
            // Bounds may include padding for raised arms; use actual head and toe positions.
            Vector3 feet=(animator.GetBoneTransform(HumanBodyBones.LeftFoot).position+
                          animator.GetBoneTransform(HumanBodyBones.RightFoot).position)*.5f;
            float height=Mathf.Max(.1f,animator.GetBoneTransform(HumanBodyBones.Head).position.y-feet.y);
            var center = new Vector3(actor.transform.position.x,feet.y+height*.52f,actor.transform.position.z);
            var camera=preview.camera;
            camera.orthographic=true;
            camera.orthographicSize=height*.95f;
            camera.transform.position=center+new Vector3(.34f,.10f,2.4f)*height;
            camera.transform.LookAt(center);
            camera.nearClipPlane=.01f;
            camera.farClipPlane=20f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.20f,.22f,.24f,1);
            preview.ambientColor=new Color(.45f,.45f,.45f);
            preview.lights[0].intensity=1.25f;
            preview.lights[0].transform.rotation=Quaternion.Euler(30,165,0);
        }
        public Texture2D Render()
        {
            preview.BeginStaticPreview(new Rect(0,0,256,256));
            var block=new MaterialPropertyBlock();
            var slotBlock=new MaterialPropertyBlock();
            foreach (var pair in visible)
            {
                if (!pair.skin.enabled) continue;
                pair.skin.BakeMesh(pair.mesh,true);
                pair.skin.GetPropertyBlock(block);
                var slots=pair.skin.sharedMaterials;
                for(int i=0;i<pair.mesh.subMeshCount;i++)
                {
                    pair.skin.GetPropertyBlock(slotBlock,i);
                    preview.DrawMesh(pair.mesh,pair.skin.localToWorldMatrix,slots[i],i,
                        slotBlock.isEmpty ? block : slotBlock);
                }
            }
            preview.Render(true);
            return preview.EndStaticPreview();
        }
        public void CaptureSection(string name, int limb)
        {
            var w=actor.GetComponent<PerformerWardrobe>();
            var part=PlayerCondition.CutOrder[limb];
            var cap=w.midEnds[limb];
            var mesh=new Mesh();
            var sheet=new Texture2D(1024,512,TextureFormat.RGB24,false);
            try
            {
                cap.BakeMesh(mesh,true);
                var p=mesh.vertices.Select(cap.transform.TransformPoint).ToArray();
                var triangles=mesh.triangles;
                var normal=Vector3.zero;
                for(int i=0;i<triangles.Length;i+=3)
                    normal+=Vector3.Cross(p[triangles[i+1]]-p[triangles[i]],p[triangles[i+2]]-p[triangles[i]]);
                var center=p.Aggregate(Vector3.zero,(a,b)=>a+b)/p.Length;
                var distal=actor.GetComponent<Animator>().GetBoneTransform(limb==0 ? HumanBodyBones.LeftFoot : HumanBodyBones.LeftHand);
                if(Vector3.Dot(normal,distal.position-center)<0)normal=-normal;
                normal.Normalize();
                var side=Vector3.Cross(normal,Vector3.forward).normalized;
                float radius=p.Max(v=>Vector3.Distance(center,v));
                for(int row=0;row<2;row++){
                    var camera=preview.camera;
                    camera.orthographicSize=radius*1.9f;
                    camera.transform.position=center+normal*.7f+side*(row==0?.12f:.75f);
                    camera.transform.LookAt(center);
                    Color32[] original=null,open=null;
                    for(int col=0;col<4;col++){
                        w.Attach(part,w.body,false);
                        if(col==1||col==2)w.DetachDistal(part);
                        w.SetSurface((int)w.body,col==2);
                        var frame=Render();
                        try {
                            var pixels=frame.GetPixels32();
                            if(col==0)original=pixels;
                            if(col==1)open=pixels;
                            int Changed(Color32[] a,Color32[] b)=>a.Where((x,i)=>Math.Abs(x.r-b[i].r)+Math.Abs(x.g-b[i].g)+Math.Abs(x.b-b[i].b)>24).Count();
                            if(col==1&&Changed(original,pixels)<100)throw new Exception(name+" open section not visible");
                            if(col==2&&Changed(open,pixels)<100)throw new Exception(name+" section stain not visible");
                            if(col==3&&Changed(original,pixels)>0)throw new Exception(name+" section did not restore");
                            sheet.SetPixels(col*256,(1-row)*256,256,256,frame.GetPixels());
                        } finally {Object.DestroyImmediate(frame);}
                    }
                }
                sheet.Apply();
                File.WriteAllBytes(Root+"/Source~/Review/"+name+"-section.png",sheet.EncodeToPNG());
            } finally {Object.DestroyImmediate(mesh);Object.DestroyImmediate(sheet);}
        }
        public void CaptureInjury(string name, Dictionary<string,AnimationClip> clips)
        {
            var w=actor.GetComponent<PerformerWardrobe>();
            var mask=PlayerCondition.PartsForLostCount(3);
            var sheet=new Texture2D(256*5,256,TextureFormat.RGB24,false);
            try
            {
                Color32[] clean=null;
                for (int col=0;col<5;col++)
                {
                    var loss=(col==1 || col==2)?mask:BodyPart.None;
                    w.ApplyLoss(loss);
                    w.SetSurface(0,col==2);
                    if(col==3 || col==4)
                    {
                        var donor=col==3?(PerformerBody)(((int)w.body+1)%4):w.body;
                        w.Attach(BodyPart.LeftArm,donor,col==3);
                    }
                    var motion=clips[col==3?"RopeHang":"Idle"];
                    motion.SampleAnimation(actor,motion.length*.5f);
                    actor.GetComponent<PerformerFingerRig>().ApplySampledPose(Animator.StringToHash(col==3?"RopeHang":"Idle"));
                    var frame=Render();
                    try
                    {
                        var pixels=frame.GetPixels32();
                        if(col==1) clean=pixels;
                        if(col==2)
                        {
                            int changed=pixels.Where((v,i)=>Math.Abs(v.g-clean[i].g)>6 || Math.Abs(v.r-clean[i].r)>6).Count();
                            if(changed<10)throw new InvalidOperationException(name+" blood toggle produced no visible difference");
                        }
                        sheet.SetPixels(col*256,0,256,256,frame.GetPixels());
                    }
                    finally {Object.DestroyImmediate(frame);}
                }
                sheet.Apply();
                File.WriteAllBytes(Root+"/Source~/Review/"+name+"-unity-injury.png",sheet.EncodeToPNG());
            }
            finally {Object.DestroyImmediate(sheet);}
        }
        public void Dispose()
        {
            preview.Cleanup();
            foreach(var pair in visible) Object.DestroyImmediate(pair.mesh);
        }
    }
}

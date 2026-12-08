using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using UnityEngine;
using Object=UnityEngine.Object;

public static class ArmCheck {
    const string Task="Task-20261206-219-performer-raised-arms";
    static string Dir=>Path.Combine(Directory.Exists("Tasks/Active/"+Task)?"Tasks/Active":"Tasks/Done",Task,"Evidence");
    static readonly BindingFlags methods=BindingFlags.NonPublic|BindingFlags.Instance;
    struct Endpoint {public int stitch,other;public bool host;}
    sealed class Seam
    {
        public SkinnedMeshRenderer segment,host;
        public Endpoint[] endpoints;
        public Vector3 center;
        public float max;
        readonly List<Vector3> segmentPose=new List<Vector3>(),hostPose=new List<Vector3>();
        static Vector3[] Rest(SkinnedMeshRenderer r)=>r.sharedMesh.vertices.Select(p=>r.transform.TransformPoint(p)).ToArray();
        static int Nearest(Vector3 source,Vector3[] pts,int[] ids)
        {
            int k=0;float best=float.MaxValue;
            foreach(int i in ids){float dist=(source-pts[i]).sqrMagnitude;if(dist<best){best=dist;k=i;}}
            return k;
        }
        public Seam(PerformerWardrobe w,int p)
        {
            segment=w.segments[p];host=w.sleeves[p].enabled?w.sleeves[p]:(SkinnedMeshRenderer)w.torso;
            var mesh=segment.sharedMesh;int seam=Array.FindIndex(segment.sharedMaterials,m=>m.name=="Stitch");
            if(seam<0 || !segment.enabled)throw new Exception("Missing graft "+mesh.name);
            var stitch=mesh.GetTriangles(seam).Distinct().ToArray();
            var donorIndices=Enumerable.Range(0,mesh.subMeshCount).Where(i=>i!=seam).SelectMany(i=>mesh.GetTriangles(i)).Distinct().ToArray();
            var a=Rest(segment);var b=Rest(host);var hostIndices=Enumerable.Range(0,b.Length).ToArray();
            endpoints=stitch.Select(j=>{
                int x=Nearest(a[j],b,hostIndices),y=Nearest(a[j],a,donorIndices);
                bool useHost=(b[x]-a[j]).sqrMagnitude<(a[y]-a[j]).sqrMagnitude;
                return new Endpoint{stitch=j,host=useHost,other=useHost?x:y};
            }).ToArray();
            if(!endpoints.Any(e=>e.host) || !endpoints.Any(e=>!e.host))throw new Exception("Missing side "+mesh.name);
        }
        public void Sample(Mesh scratch)
        {
            segment.BakeMesh(scratch,false);scratch.GetVertices(segmentPose);
            host.BakeMesh(scratch,false);scratch.GetVertices(hostPose);
            var a=segment.transform.localToWorldMatrix;var b=host.transform.localToWorldMatrix;
            center=Vector3.zero;
            foreach(var e in endpoints)
            {
                var point=a.MultiplyPoint3x4(segmentPose[e.stitch]);center+=point;
                var target=e.host?b.MultiplyPoint3x4(hostPose[e.other]):a.MultiplyPoint3x4(segmentPose[e.other]);
                max=Mathf.Max(max,Vector3.Distance(point,target));
            }
            center/=endpoints.Length;
        }
    }
    public static object Before()=>Schedule("Before");
    public static object After()=>Schedule("After");
    static object Schedule(string pass){
        var studio=Object.FindFirstObjectByType<PerformerAnimationStudio>();
        IEnumerator AtCenter(){
            while(Mathf.Abs(Mathf.Sin(Time.time*Mathf.PI*1.6f))>.06f)yield return null;
            Run(pass);
        }
        studio.StartCoroutine(AtCenter());return pass;
    }
    static object Run(string pass){
        if(!Application.isPlaying)throw new Exception("Play mode required");
        var folder=Path.Combine(Dir,pass);Directory.CreateDirectory(folder);
        var seamRows=new List<string>{"host,donor,side,sampledFrames,maxGapMM"};var scratch=new Mesh();
        var group=new GameObject("Shoulder QA "+pass);
        var player=Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),new Vector3(10,8,15),Quaternion.identity,group.transform);
        var presentation=player.GetComponent<HumanoidPlayerPresentation>();var slot=player.GetComponent<PlayerModelSlot>();
        var studio=Object.FindFirstObjectByType<PerformerAnimationStudio>();
        var lens=new GameObject("Shoulder review camera").AddComponent<Camera>();lens.transform.SetParent(group.transform);
        lens.CopyFrom(studio.studioCamera);lens.enabled=false;lens.rect=new Rect(0,0,1,1);
        lens.orthographic=true;lens.cullingMask=1<<30;lens.clearFlags=CameraClearFlags.SolidColor;lens.backgroundColor=new Color(.18f,.20f,.22f);
        var light=new GameObject("Shoulder review key").AddComponent<Light>();light.transform.SetParent(group.transform);
        light.type=LightType.Directional;light.intensity=.8f;light.transform.rotation=Quaternion.LookRotation(new Vector3(.45f,-.65f,-1));
        var rt=RenderTexture.GetTemporary(560,560,24);var tex=new Texture2D(560,560,TextureFormat.RGB24,false);lens.targetTexture=rt;
        var ropeMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        ropeMaterial.SetColor("_BaseColor",new Color(.32f,.25f,.18f));
        ropeMaterial.SetFloat("_Smoothness",.08f);
        var data=new List<string>{"host,donor,state,phase,leftShoulderWristCM,rightShoulderWristCM,leftWristOutCM,rightWristOutCM,leftElbowOutCM,rightElbowOutCM,leftMesh,rightMesh"};
        var align=typeof(HumanoidPlayerPresentation).GetMethod("ApplyHangPose",methods);
        var undo=typeof(HumanoidPlayerPresentation).GetMethod("RestoreHangAlignment",methods);
        PerformerWardrobe subject=null;GameObject prefabForPhoto=null;int photoDonor=0,photoOutfit=0;
        var photos=new List<(Func<GameObject> freeze,Action render)>();
        void Shot(string name,Vector3 pivot,Vector3 eye,float radius){
            var original=subject.transform;var prefab=prefabForPhoto;var donor=(PerformerBody)photoDonor;int outfit=photoOutfit;
            var pos=original.position;var rot=original.rotation;var scale=original.lossyScale;
            var pose=subject.skeleton.Select(b=>(b.localPosition,b.localRotation,b.localScale,b.position,b.rotation)).ToArray();
            var grip=player.transform.position+Vector3.up*1.92f;
            GameObject frozen=null;
            GameObject Freeze(){
                var clone=Object.Instantiate(prefab,pos,rot);clone.transform.localScale=scale;
                var w=clone.GetComponent<PerformerWardrobe>();w.model.Animator.enabled=false;
                w.Wear(PerformerMask.Bare);w.SetSurface(outfit,false);
                w.Attach(BodyPart.LeftArm,donor,false);w.Attach(BodyPart.RightArm,donor,false);w.ApplyLoss(BodyPart.None);
                for(int i=0;i<pose.Length;i++){
                    var b=w.skeleton[i];if(b==clone.transform)continue;
                    b.SetLocalPositionAndRotation(pose[i].localPosition,pose[i].localRotation);b.localScale=pose[i].localScale;
                }
                foreach(var tr in clone.GetComponentsInChildren<Transform>(true))tr.gameObject.layer=30;
                foreach(var skin in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))skin.updateWhenOffscreen=true;
                if(name.StartsWith("grip-")){
                    var line=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    line.transform.SetPositionAndRotation(grip+Vector3.up*.008f,Quaternion.FromToRotation(Vector3.up,Vector3.forward));
                    line.transform.localScale=new Vector3(.016f,.7f,.016f);
                    line.transform.SetParent(clone.transform,true);line.layer=30;
                    line.GetComponent<Renderer>().sharedMaterial=ropeMaterial;
                }
                frozen=clone;return clone;
            }
            void Render(){
                var bones=frozen.GetComponent<PerformerWardrobe>().skeleton;
                for(int i=0;i<bones.Length;i++){
                    if(Vector3.Distance(pose[i].position,bones[i].position)>.000025f || Quaternion.Angle(pose[i].rotation,bones[i].rotation)>.09f)
                        throw new InvalidOperationException("Capture differs from live bone "+name+" / "+bones[i].name);
                }
                lens.orthographicSize=radius;lens.transform.position=pivot+eye.normalized*3;
                lens.transform.LookAt(pivot,Vector3.up);
                light.transform.rotation=Quaternion.LookRotation(-eye.normalized+Vector3.down*.55f+lens.transform.right*.35f);
                lens.Render();
                var prev=RenderTexture.active;try{RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,560,560),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(folder,name+".jpg"),tex.EncodeToJPG(96));}finally{RenderTexture.active=prev;}
            }
            photos.Add((Freeze,Render));
        }
        IEnumerator Expose(){
            foreach(var shot in photos){
                var clone=shot.freeze();try{yield return null;yield return new WaitForEndOfFrame();shot.render();}finally{Object.DestroyImmediate(clone);}
            }
            lens.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(tex);Object.DestroyImmediate(ropeMaterial);Object.Destroy(group);
            File.WriteAllText(Path.Combine(folder,"complete.txt"),photos.Count+" native skin renders");
        }
        bool async=UnityEditor.ShaderUtil.allowAsyncCompilation;UnityEditor.ShaderUtil.allowAsyncCompilation=false;
        try{
            for(int h=0;h<4;h++){
                var option=PlayerAppearanceCatalog.Current.DefaultFor(h);
                var prefab=PlayerAppearanceCatalog.Current.PrefabFor(option.model,option.outfit);
                if(slot.CurrentPrefab!=prefab){if(slot.CurrentModel!=null)slot.CurrentModel.SetActive(false);slot.SetModel(prefab);}
                var w=slot.CurrentModel.GetComponent<PerformerWardrobe>();
                if(presentation.Model!=w.model)throw new Exception("Unbound player "+h);
                w.Wear(PerformerMask.Bare);w.SetSurface(option.outfit,false);
                subject=w;prefabForPhoto=prefab;photoOutfit=option.outfit;w.ApplyLoss(BodyPart.None);
                var a=w.model.Animator;a.enabled=true;a.speed=0;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.SetFloat(HumanoidModel.LocomotionRateParameter,1);
                if(pass=="Before" && h%2==1)a.runtimeAnimatorController=studio.actors[0].model.Animator.runtimeAnimatorController;
                Transform Bone(HumanBodyBones b)=>a.GetBoneTransform(b);
                var L=Bone(HumanBodyBones.LeftUpperArm);var R=Bone(HumanBodyBones.RightUpperArm);
                var le=Bone(HumanBodyBones.LeftLowerArm);var re=Bone(HumanBodyBones.RightLowerArm);
                var lw=Bone(HumanBodyBones.LeftHand);var rw=Bone(HumanBodyBones.RightHand);
                Vector3 Left()=>Vector3.ProjectOnPlane(L.position-R.position,Vector3.up).normalized;
                Vector3 Front()=>Vector3.Cross(Vector3.up,Left()).normalized;
                float Rise()=>Mathf.Min(lw.position.y-L.position.y,rw.position.y-R.position.y);
                void Pose(string name,float t,bool rope){
                    undo.Invoke(presentation,null);a.Play(name,0,t);a.Update(0);
                    if(!a.GetCurrentAnimatorStateInfo(0).IsName(name))throw new Exception("Wrong state "+name);
                    if(rope)align.Invoke(presentation,new object[]{player.transform.position+Vector3.up*1.92f,Vector3.forward,true});
                }
                void Log(int donor,string state,float phase){
                    var side=Left();data.Add(FormattableString.Invariant($"{h},{donor},{state},{phase:F6},{100*(lw.position.y-L.position.y):F3},{100*(rw.position.y-R.position.y):F3},{100*Vector3.Dot(lw.position-L.position,side):F3},{-100*Vector3.Dot(rw.position-R.position,side):F3},{100*Vector3.Dot(le.position-L.position,side):F3},{-100*Vector3.Dot(re.position-R.position,side):F3},{w.segments[2].sharedMesh.name},{w.segments[3].sharedMesh.name}"));
                }
                for(int donor=0;donor<4;donor++){
                    if(h%2==0 && donor!=h)continue;
                    photoDonor=donor;
                    w.Attach(BodyPart.LeftArm,(PerformerBody)donor,false);w.Attach(BodyPart.RightArm,(PerformerBody)donor,false);
                    Pose("Idle",.28f,false);Log(donor,"Idle",.28f);
                    var shoulders=(L.position+R.position)*.5f;
                    Shot($"idle-{h}-{donor}",shoulders-Vector3.up*.22f,Front(),.46f);
                    if(h%2==0)continue;
                    Pose("RopeHang",0,false);var clip=a.GetCurrentAnimatorClipInfo(0).First().clip;
                    int frames=Mathf.Max(1,Mathf.CeilToInt(clip.length*clip.frameRate));
                    var seams=donor==h?new Seam[0]:new[]{new Seam(w,2),new Seam(w,3)};
                    float best=float.NegativeInfinity,phase=0;
                    for(int f=0;f<=frames;f++){
                        float t=Mathf.Min(.99999f,(float)f/frames);Pose("RopeHang",t,true);
                        foreach(var seam in seams)seam.Sample(scratch);
                        if(Rise()>best){best=Rise();phase=t;}
                    }
                    for(int i=0;i<seams.Length;i++)seamRows.Add(FormattableString.Invariant($"{h},{donor},{i},{frames+1},{1000*seams[i].max:F6}"));
                    Pose("RopeHang",phase,true);Log(donor,"RopeHang",phase);
                    var left=Left();var front=Front();var center=L.position-left*.015f+Vector3.up*.018f;
                    Shot($"front-{h}-{donor}",center,front,.205f);
                    Shot($"side-{h}-{donor}",center,left,.205f);
                    Shot($"grip-{h}-{donor}",(R.position+L.position+lw.position+rw.position)*.25f,front,.405f);
                    undo.Invoke(presentation,null);
                }
            }
            File.WriteAllLines(Path.Combine(folder,"seams.csv"),seamRows);File.WriteAllLines(Path.Combine(folder,"poses.csv"),data);player.SetActive(false);studio.StartCoroutine(Expose());return folder;
        }finally{UnityEditor.ShaderUtil.allowAsyncCompilation=async;Object.DestroyImmediate(scratch);}
    }
}

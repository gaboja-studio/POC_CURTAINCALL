using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using Object=UnityEngine.Object;

public static class ShoulderReview
{
    const string Id="Task-20261206-214-performer-shoulder-mask-fit";
    static string Root => Path.Combine(Directory.Exists("Tasks/Active/"+Id)?"Tasks/Active":"Tasks/Done",Id,"Evidence");
    static readonly Vector3 Stage=new Vector3(16,45,32);
    const int Layer=30;
    public static object Before()=>Start("Before");
    public static object After()=>Start("After");
    static object Start(string pass)
    {
        if(!Application.isPlaying)throw new InvalidOperationException("Open Play Mode");
        var player=Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),Stage,Quaternion.identity);
        var slot=player.GetComponent<PlayerModelSlot>();foreach(var b in player.GetComponents<MonoBehaviour>())if(b!=slot)b.enabled=false;
        var rb=player.GetComponent<Rigidbody>();if(rb)rb.isKinematic=true;
        slot.StartCoroutine(Record(player,slot,pass));return true;
    }
    static IEnumerator Record(GameObject player,PlayerModelSlot slot,string pass)
    {
        var dir=Path.Combine(Root,pass);Directory.CreateDirectory(dir);
        var cam=new GameObject("Fitting lens").AddComponent<Camera>();cam.enabled=false;cam.orthographic=true;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.22f,.24f,.26f);cam.cullingMask=1<<Layer;
        var light=new GameObject("Fitting light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.4f;light.cullingMask=1<<Layer;
        light.transform.rotation=Quaternion.LookRotation(new Vector3(.4f,-.65f,-1));
        var ambient=RenderSettings.ambientLight;var mode=RenderSettings.ambientMode;
        RenderSettings.ambientLight=new Color(.65f,.65f,.65f);RenderSettings.ambientMode=AmbientMode.Flat;
        bool oldAsync=UnityEditor.ShaderUtil.allowAsyncCompilation;UnityEditor.ShaderUtil.allowAsyncCompilation=false;
        var rt=RenderTexture.GetTemporary(620,520,24);cam.targetTexture=rt;var tex=new Texture2D(620,520,TextureFormat.RGB24,false);
        var matrices=new List<string>{"host,pose,bone,m00,m01,m02,m03,m10,m11,m12,m13,m20,m21,m22,m23,m30,m31,m32,m33"};
        var review=new List<string>{"host,pose,phase,leftReach,rightReach,side,edges,p95PercentStretch,maxPercentStretch,maxExtensionMM"};
        var dimensions=new List<string>{"host,restHeightM,idleHeightM,mask,maskWidthM,idleMaskedHeightM"};
        void Shot(string name,Vector3 center,Vector3 eye,float radius){
            cam.orthographicSize=radius;cam.transform.position=center+eye.normalized*4;cam.transform.LookAt(center);
            cam.Render();var old=RenderTexture.active;RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,620,520),0,0);tex.Apply();RenderTexture.active=old;
            File.WriteAllBytes(Path.Combine(dir,name+".jpg"),tex.EncodeToJPG(94));
        }
        var bake=new Mesh();
        try{
            for(int h=0;h<4;h++){
                var cat=PlayerAppearanceCatalog.Current;var d=cat.DefaultFor(h);var prefab=cat.PrefabFor(d.model,d.outfit);
                if(slot.CurrentPrefab!=prefab){slot.CurrentModel.SetActive(false);slot.SetModel(prefab);}
                var w=slot.CurrentModel.GetComponent<PerformerWardrobe>();w.SetSurface(d.outfit,true);
                foreach(var tr in w.GetComponentsInChildren<Transform>(true))tr.gameObject.layer=Layer;
                var a=w.model.Animator;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.speed=0;
                a.SetFloat(HumanoidModel.LocomotionRateParameter,1);
                Transform Bone(HumanBodyBones b)=>a.GetBoneTransform(b);
                void Pose(string state,float time){a.Play(state,0,time);a.Update(0);if(!a.GetCurrentAnimatorStateInfo(0).IsName(state))throw new Exception(state);}
                float Reach(bool left){
                    var arm=Bone(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
                    return (Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand).position-arm.position).y;
                }
                var clothing=new[]{(SkinnedMeshRenderer)w.torso,w.segments[2],w.segments[3]};
                string fmt(float value)=>value.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
                void Sample(string label,float phase){
                    var bones=new Dictionary<string,Matrix4x4>();
                    var stretches=new[]{new List<float>(),new List<float>()};var extension=new float[2];
                    foreach(var r in clothing){
                        var points=r.sharedMesh.vertices;var mat=w.transform.worldToLocalMatrix*r.transform.localToWorldMatrix;
                        var rest=points.Select(p=>mat.MultiplyPoint3x4(p)).ToArray();
                        Matrix4x4[] bind=r.sharedMesh.bindposes;var skel=r.bones;
                        for(int b=0;b<bind.Length;b++)bones[skel[b].name]=w.transform.worldToLocalMatrix*skel[b].localToWorldMatrix*bind[b]*mat.inverse;
                        r.BakeMesh(bake,false);var live=bake.vertices.Select(p=>mat.MultiplyPoint3x4(p)).ToArray();
                        var tris=r.sharedMesh.triangles;var used=new HashSet<(int,int)>();
                        for(int i=0;i<tris.Length;i+=3)for(int k=0;k<3;k++){
                            int u=tris[i+k],v=tris[i+(k+1)%3];
                            if(!used.Add((Math.Min(u,v),Math.Max(u,v))))continue;
                            var p=(rest[u]+rest[v])/2;
                            if(p.y<1.20f||p.y>1.485f||Mathf.Abs(p.x)<.067f||Mathf.Abs(p.x)>.220f)continue;
                            float len=Vector3.Distance(rest[u],rest[v]);if(len<.004f)continue;
                            float extra=Vector3.Distance(live[u],live[v])-len;int side=p.x>0?1:0;
                            stretches[side].Add(100*extra/len);extension[side]=Mathf.Max(extra,extension[side]);
                        }
                    }
                    foreach(var pair in bones){
                        var numbers=new List<string>();for(int r=0;r<4;r++)for(int c=0;c<4;c++)numbers.Add(fmt(pair.Value[r,c]));
                        matrices.Add($"{h},{label},{pair.Key},"+string.Join(",",numbers));
                    }
                    for(int i=0;i<2;i++){
                        var e=stretches[i];e.Sort();review.Add(FormattableString.Invariant($"{h},{label},{phase:F5},{Reach(true):F5},{Reach(false):F5},{i},{e.Count},{e[(int)(.95f*(e.Count-1))]:F4},{e.Last():F4},{extension[i]*1000:F4}"));
                    }
                }
                w.Wear(PerformerMask.Bare);Pose("Idle",.1f);yield return new WaitForEndOfFrame();
                var skins=new[]{w.torso,w.humanHead}.Concat(w.segments).Cast<SkinnedMeshRenderer>().ToArray();
                float Height(IEnumerable<SkinnedMeshRenderer> renderers,bool rest){
                    float lo=float.PositiveInfinity,hi=float.NegativeInfinity;
                    foreach(var r in renderers){ if(!rest)r.BakeMesh(bake,false);foreach(var p in (rest?r.sharedMesh:bake).vertices){
                        var y=r.transform.TransformPoint(p).y;lo=Mathf.Min(lo,y);hi=Mathf.Max(hi,y);}}
                    return hi-lo;
                }
                float restHeight=Height(skins,true),idleHeight=Height(skins,false);
                Sample("idle",.1f);Shot($"body-{h}",Stage+Vector3.up*.96f,Vector3.forward,1.04f);
                for(int m=0;m<4;m++){
                    w.Wear((PerformerMask)(m+1));var shell=(SkinnedMeshRenderer)w.masks[m];
                    var face=Stage+new Vector3(0,1.69f,.01f);
                    Shot($"mask-{h}-{m}",face,Vector3.forward,.39f);
                    Shot($"overview-{h}-{m}",face+Vector3.up*.105f,Vector3.forward,.42f);
                    if(h==0)Shot($"profile-{m}",face,Vector3.right,.39f);
                    var inv=w.transform.worldToLocalMatrix*shell.transform.localToWorldMatrix;
                    var xs=shell.sharedMesh.vertices.Select(p=>inv.MultiplyPoint3x4(p).x).ToArray();
                    dimensions.Add(FormattableString.Invariant($"{h},{restHeight:F6},{idleHeight:F6},{m},{xs.Max()-xs.Min():F6},{Height(new[]{(SkinnedMeshRenderer)w.torso,shell}.Concat(w.segments),false):F6}"));
                }
                w.Wear(PerformerMask.Bare);
                float best=-1,phase=0;
                for(int k=0;k<=60;k++){float t=k/61f;Pose("Hanging",t);float reach=Mathf.Min(Reach(true),Reach(false));if(reach>best){best=reach;phase=t;}}
                foreach(var test in new[]{("walk","Walk",.25f),("jump","JumpLoop",.5f),("crawl","Crawl",.5f),("rope","RopeHang",.5f),("hang","Hanging",phase)}){
                    Pose(test.Item2,test.Item3);yield return new WaitForEndOfFrame();Sample(test.Item1,test.Item3);
                }
                var shoulder=(Bone(HumanBodyBones.LeftUpperArm).position+Bone(HumanBodyBones.RightUpperArm).position)*.5f;
                Shot($"raised-{h}",shoulder+Vector3.up*.00f,new Vector3(.27f,-.17f,1),.29f);
                Shot($"whole-{h}",Stage+Vector3.up*1.15f,Vector3.forward,1.22f);
                var left=Bone(HumanBodyBones.LeftUpperArm).position;
                Shot($"axilla-{h}",left+new Vector3(.006f,-.018f,0),new Vector3(-.46f,-.27f,1),.133f);
            }
            File.WriteAllLines(Path.Combine(dir,"matrices.csv"),matrices);
            File.WriteAllLines(Path.Combine(dir,"strain.csv"),review);
            File.WriteAllLines(Path.Combine(dir,"dimensions.csv"),dimensions);
        }finally{
            cam.targetTexture=null;Object.DestroyImmediate(cam.gameObject);Object.DestroyImmediate(light.gameObject);RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tex);Object.DestroyImmediate(bake);Object.Destroy(player);
            UnityEditor.ShaderUtil.allowAsyncCompilation=oldAsync;RenderSettings.ambientLight=ambient;RenderSettings.ambientMode=mode;
        }
    }
}


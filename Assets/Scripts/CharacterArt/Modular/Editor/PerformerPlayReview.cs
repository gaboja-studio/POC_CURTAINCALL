using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;
using System.Linq;
using CurtainCall.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using BodyPart=CurtainCall.Player.BodyPart;

namespace CurtainCall.CharacterArt.Editor
{
    public static class PerformerPlayReview
    {
        const string TaskFolder="Task-20261206-212-modular-performer-fitting";
        static string Output;
        static readonly Vector3 Origin=new(18,45,31);
        const int Layer=30;
        static readonly string[] Motions={"Walk","Run","CrouchWalk","Hanging","RopeHang"};
        static readonly string[] Models=PerformerPrefabBuilder.Bodies;
        static readonly BodyPart[] Parts={BodyPart.LeftLeg,BodyPart.RightLeg,BodyPart.LeftArm,BodyPart.RightArm};
        static Camera camera;
        static RenderTexture target;
        static List<string> results;

        [MenuItem("CurtainCall/Characters/Review performers in Play Mode")]
        public static void Run() => RunInto(Path.Combine(Directory.Exists(Path.Combine("Tasks/Done",TaskFolder)) ? "Tasks/Done" : "Tasks/Active",TaskFolder,"Evidence"));

        public static void RunInto(string evidenceFolder)
        {
            if(!Application.isPlaying)throw new InvalidOperationException("Review requires Play Mode");
            Output=evidenceFolder;
            Directory.CreateDirectory(Output);
            results=new List<string>{"host,donor,limb,depth,samples,endpoints,maxGapMM,bothSides"};
            var player=Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),Origin,Quaternion.identity);
            player.GetComponent<PlayerModelSlot>().StartCoroutine(RunFrames(player));
        }
        static IEnumerator RunFrames(GameObject player)
        {
            var slot=player.GetComponent<PlayerModelSlot>();
            var lights=new GameObject("Review light");
            var oldAmbient=RenderSettings.ambientLight;var oldMode=RenderSettings.ambientMode;
            try
            {
                camera=new GameObject("Review camera").AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;
                camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.18f,.20f,.22f);camera.cullingMask=1<<Layer;
                target=RenderTexture.GetTemporary(400,480,24);camera.targetTexture=target;
                var l=lights.AddComponent<Light>();l.type=LightType.Directional;l.intensity=1.55f;l.cullingMask=1<<Layer;
                lights.transform.rotation=Quaternion.LookRotation(new Vector3(.44f,-.66f,-1));
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.72f,.72f,.72f);
                var catalog=PlayerAppearanceCatalog.Current;
                if(slot.CurrentPrefab!=catalog.PrefabFor(catalog.defaults[0].model,catalog.defaults[0].outfit))throw new Exception("Starting prefab/catalog mismatch");
                // Keep the actual slot/rig/controller; sample motion in isolation from input and falls.
                foreach (var behaviour in player.GetComponents<MonoBehaviour>())
                    if (behaviour != slot && !(behaviour is PlayerCondition)) behaviour.enabled=false;
                var physicsBody=player.GetComponent<Rigidbody>();
                if(physicsBody)physicsBody.isKinematic=true;
                var headRecords=new List<string>{"host,mask,poses,hiddenHumanHead,headWeighted,frontTailPixels,rearTailPixels"};
                var motionRecords=new List<string>{"host,frame,time,handX,handY,handZ,legVisiblePixels,armVisiblePixels"};
                var diagnostics=new List<string>();
                for(int h=0;h<4;h++)
                {
                    var def=catalog.DefaultFor(h);if(h!=0){slot.CurrentModel.SetActive(false);slot.SetModel(catalog.PrefabFor(def.model,def.outfit));}
                    var w=slot.CurrentModel.GetComponent<PerformerWardrobe>();
                    if((int)w.body!=h)throw new Exception("Wrong default");
                    foreach(var tr in slot.CurrentModel.GetComponentsInChildren<Transform>(true))tr.gameObject.layer=Layer;
                    w.SetSurface(def.outfit,true);
                    w.model.Animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                    w.model.Animator.speed=0;
                    w.model.Animator.SetFloat(HumanoidModel.LocomotionRateParameter,1f);
                    w.model.Apply(BodyPart.None,BodyPart.None,false,player.GetComponent<CharacterController>());
                    for(int m=0;m<4;m++)
                    {
                        w.Wear((PerformerMask)(m+1));bool hidden=true;int front=0,back=0;
                        var mask=(SkinnedMeshRenderer)w.masks[m];var head=w.model.Animator.GetBoneTransform(HumanBodyBones.Head);
                        bool rigid=HeadBound(mask,head)&&(w.tails.Length==0||HeadBound((SkinnedMeshRenderer)w.tails[m],head));
                        for(int p=0;p<5;p++)
                        {
                            Pose(w,"Walk",p*.21f);
                            yield return new WaitForEndOfFrame();
                            head.localRotation*=Quaternion.Euler(p%2==0?22:-18,(p-2)*22,0);
                            hidden&=!w.humanHead.enabled && w.masks.Count(o=>o.enabled)==1 && mask.enabled;
                            if(p==2)Capture($"mask-{h}-{m}",head.position+Vector3.up*.18f,.51f,new Vector3(.13f,-.01f,1));
                            if(w.tails.Length!=0)
                            {
                                // Isolate pixels contributed by the external hair, excluding the neck opening.
                                int boneIndex=Array.IndexOf(mask.bones,head);
                                var skinMatrix=head.localToWorldMatrix*mask.sharedMesh.bindposes[boneIndex]*mask.transform.worldToLocalMatrix;
                                Vector3 face=skinMatrix.MultiplyVector(w.transform.forward).normalized;
                                front=Math.Max(front,TailPixels(w.tails[m],head.position+Vector3.up*.10f,face,.28f,true));
                                back=Math.Max(back,TailPixels(w.tails[m],head.position+Vector3.up*.10f,-face,.28f,false));
                                if(p==2)Capture($"tail-{m}",head.position+Vector3.up*.055f,.31f,new Vector3(-.4f,0,-1));
                            }
                        }
                        headRecords.Add($"{h},{m},5,{hidden},{rigid},{front},{back}");
                        if (!hidden || !rigid || front != 0 || (w.tails.Length > 0 && back == 0))
                            throw new InvalidOperationException($"Mask fit failed for {h}/{m}: {hidden}, {rigid}, {front}, {back}");
                    }
                    w.Wear((PerformerMask)(h+1));
                    for(int donor=0;donor<4;donor++)if(donor!=h)
                    for(int part=0;part<4;part++)for(int depth=0;depth<2;depth++)
                    {
                        w.Attach(Parts[part],(PerformerBody)donor,depth==1);
                        var seg=w.segments[part];var host=depth==0?(SkinnedMeshRenderer)w.torso:w.sleeves[part];
                        var stitch=Array.FindIndex(seg.sharedMaterials,m=>m.name=="Stitch");
                        if(stitch<0)throw new Exception("Missing stitch");
                        var seam=seg.sharedMesh.GetTriangles(stitch).Distinct().ToArray();
                        var outside=Enumerable.Range(0,seg.sharedMesh.subMeshCount).Where(i=>i!=stitch)
                            .SelectMany(i=>seg.sharedMesh.GetTriangles(i)).Distinct().ToArray();
                        var a=RestPositions(seg);var b=RestPositions(host);
                        var ids=new List<(int seam,int other,bool host)>();
                        foreach(int j in seam)
                        {
                            int hb=Nearest(b,a[j],null);int db=Nearest(a,a[j],outside);
                            bool parent=(b[hb]-a[j]).sqrMagnitude<(a[db]-a[j]).sqrMagnitude;
                            ids.Add((j,parent?hb:db,parent));
                        }
                        float max=0;int count=0;
                        foreach(string motion in Motions)for(int phase=0;phase<5;phase++)
                        {
                            Pose(w,motion,phase*.2f+.05f);var sa=WorldPositions(seg);var hb=WorldPositions(host);
                            foreach(var pair in ids)max=Mathf.Max(max,Vector3.Distance(sa[pair.seam],pair.host?hb[pair.other]:sa[pair.other]));
                            count++;
                        }
                        bool both=ids.Exists(x=>x.host)&&ids.Exists(x=>!x.host);
                        results.Add(FormattableString.Invariant($"{h},{donor},{part},{depth},{count},{ids.Count},{max*1000:F5},{both}"));
                        if (!both || max > .001f) throw new InvalidOperationException($"Open seam on {h}/{donor}/{part}/{depth}: {max} m");
                        w.Attach(Parts[part],w.body,false);
                        yield return null;
                    }
                    int other=(h+1)%4;w.Attach(BodyPart.LeftArm,(PerformerBody)other,true);w.Attach(BodyPart.RightLeg,(PerformerBody)other,false);
                    for(int frame=0;frame<3;frame++)
                    {
                        Pose(w,"Run",.12f+.28f*frame);
                        yield return new WaitForEndOfFrame();
                        var center=player.transform.position+Vector3.up*.99f;
                        var dir=new Vector3(-.68f,.07f,1);
                        Capture($"graft-{h}-{frame}",center,1.19f,dir);
                        var hand=w.model.Animator.GetBoneTransform(HumanBodyBones.LeftHand).position-player.transform.position;
                        int leg=TailPixels(w.segments[1],center,dir,1.19f,false);
                        int arm=TailPixels(w.segments[2],center,dir,1.19f,false);
                        if (arm == 0 || leg == 0) throw new InvalidOperationException("Grafted limb absent from capture");
                        foreach(var seg in new[]{w.segments[1],w.segments[2]})
                        {
                            var vv=WorldPositions(seg);var bb=new Bounds(vv[0],Vector3.zero);foreach(var v in vv)bb.Encapsulate(v);
                            diagnostics.Add($"{h}/{frame} {seg.name}: rendered={seg.enabled}/{seg.forceRenderingOff}/{seg.gameObject.activeInHierarchy}, bounds={seg.bounds}, baked={bb}, mats={string.Join(',',seg.sharedMaterials.Select(m=>m.name))}");
                        }
                        motionRecords.Add(FormattableString.Invariant($"{h},{Time.frameCount},{.12f+.28f*frame:F2},{hand.x:F4},{hand.y:F4},{hand.z:F4},{leg},{arm}"));
                    }
                    if(h==3)
                    {
                        w.Wear(PerformerMask.Bare);Pose(w,"Run",.12f);
                        yield return new WaitForEndOfFrame();
                        var elbow=w.model.Animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                        Capture("graft-close",elbow.position,.25f,new Vector3(-1,.12f,.65f));
                        for(int look=0;look<4;look++)
                        {
                            w.SetSurface(look,true);
                            Capture("outfit-"+look,Origin+Vector3.up*1.29f,.52f,new Vector3(.13f,.04f,1));
                        }
                    }
                    if(h==0)
                    {
                        w.DetachDistal(BodyPart.LeftArm);Capture("open-elbow",Origin+Vector3.up*1.12f,.85f,new Vector3(-.4f,.05f,1));
                        w.Attach(BodyPart.LeftArm,(PerformerBody)other,true);
                        w.model.Apply(BodyPart.None,BodyPart.LeftLeg,true,player.GetComponent<CharacterController>());
                        if(w.model.PieceCount!=1||!w.ends[0].enabled)throw new Exception("Gameplay detachment failed");
                        var dropped = w.model.GetPieceBody(0).GetComponentInChildren<SkinnedMeshRenderer>();
                        if (!dropped || WorldPositions(dropped).Any(p => (p-Origin).magnitude > 2.5f))
                            throw new Exception("Detached skin is outside the player's reach");
                        w.model.Apply(BodyPart.LeftLeg,BodyPart.None,false,player.GetComponent<CharacterController>());
                        if(w.model.PieceCount!=0||w.ends[0].enabled)throw new Exception("Gameplay recovery failed");
                        w.model.StopMotion();
                        var size = w.GetComponent<BoxCollider>().size;
                        if(size.y < .6f || size.y > 2.6f || size.x > 2.5f || size.z > 2.5f)
                            throw new Exception("Ragdoll collider has incorrect world scale: "+size);
                    }
                }
                File.WriteAllLines(Output+"/grafts.csv",results);File.WriteAllLines(Output+"/masks.csv",headRecords);
                File.WriteAllLines(Output+"/motion.csv",motionRecords);
                File.WriteAllLines(Output+"/bounds.txt",diagnostics);
                foreach(var render in player.GetComponentsInChildren<Renderer>())render.forceRenderingOff=true;
                MeasureGroup(catalog);
                File.WriteAllText(Output+"/review-ok.txt","Completed in Unity "+Application.unityVersion);
            }
            finally
            {
                File.WriteAllLines(Output+"/grafts.csv",results);
                RenderSettings.ambientLight=oldAmbient;RenderSettings.ambientMode=oldMode;
                Object.DestroyImmediate(player);Object.DestroyImmediate(lights);
                if(camera){camera.targetTexture=null;Object.DestroyImmediate(camera.gameObject);}if(target)RenderTexture.ReleaseTemporary(target);
            }
        }
        static void MeasureGroup(PlayerAppearanceCatalog catalog)
        {
            var roster=new List<GameObject>();
            var render=RenderTexture.GetTemporary(960,540,24);
            var sync=new Texture2D(1,1,TextureFormat.RGB24,false);
            var measurements=new List<string>{"players,frames,medianMS,p95MS,visibleTriangles"};
            try
            {
                camera.targetTexture=render;camera.orthographicSize=1.38f;camera.transform.position=Origin+new Vector3(0,1,5);camera.transform.LookAt(Origin+Vector3.up);
                for(int j=0;j<4;j++)
                {
                    var player=Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),Origin+Vector3.right*(j-1.5f)*.91f,Quaternion.identity);
                    roster.Add(player);
                    var slot=player.GetComponent<PlayerModelSlot>();var d=catalog.DefaultFor(j);
                    if(slot.CurrentPrefab!=catalog.PrefabFor(d.model,d.outfit)){slot.CurrentModel.SetActive(false);slot.SetModel(catalog.PrefabFor(d.model,d.outfit));}
                    foreach(var tr in slot.CurrentModel.GetComponentsInChildren<Transform>())tr.gameObject.layer=Layer;
                    if(j!=0&&j!=3)continue;
                    var wardrobes=roster.Select(p=>p.GetComponent<PlayerModelSlot>().CurrentModel.GetComponent<PerformerWardrobe>()).ToArray();
                    var ms=new List<double>();var timer=new System.Diagnostics.Stopwatch();
                    for(int frame=0;frame<75;frame++)
                    {
                        timer.Restart();
                        for(int k=0;k<wardrobes.Length;k++)Pose(wardrobes[k],"Run",(frame%60)/60f+k*.22f);
                        camera.Render();var old=RenderTexture.active;RenderTexture.active=render;
                        sync.ReadPixels(new Rect(0,0,1,1),0,0,false);RenderTexture.active=old;timer.Stop();
                        if(frame>=15)ms.Add(timer.Elapsed.TotalMilliseconds);
                    }
                    ms.Sort();int tris=wardrobes.SelectMany(w=>w.GetComponentsInChildren<SkinnedMeshRenderer>())
                        .Where(s=>s.enabled&&!s.forceRenderingOff).Sum(s=>(int)Enumerable.Range(0,s.sharedMesh.subMeshCount).Sum(k=>(long)s.sharedMesh.GetIndexCount(k))/3);
                    measurements.Add(FormattableString.Invariant($"{j+1},60,{ms[30]:F2},{ms[56]:F2},{tris}"));
                }
                File.WriteAllLines(Output+"/frame-cost.csv",measurements);
            }
            finally{camera.targetTexture=target;RenderTexture.ReleaseTemporary(render);Object.DestroyImmediate(sync);foreach(var p in roster)Object.DestroyImmediate(p);}
        }
        static bool HeadBound(SkinnedMeshRenderer s,Transform head)
        {
            var bones=s.bones;
            return s.sharedMesh.boneWeights.All(w=>w.weight0>.9999f&&bones[w.boneIndex0]==head);
        }
        static Vector3[] RestPositions(SkinnedMeshRenderer r)=>r.sharedMesh.vertices.Select(v=>r.transform.TransformPoint(v)).ToArray();
        static Vector3[] WorldPositions(SkinnedMeshRenderer renderer)
        {
            var mesh = renderer.sharedMesh;
            var points = mesh.vertices;
            var weights = mesh.boneWeights;
            var matrices = mesh.bindposes;
            var bones = renderer.bones;
            for (int i = 0; i < matrices.Length; i++)
                matrices[i] = bones[i].localToWorldMatrix * matrices[i];
            for (int i = 0; i < points.Length; i++)
            {
                var w = weights[i];
                var p = points[i];
                points[i] = matrices[w.boneIndex0].MultiplyPoint3x4(p) * w.weight0
                    + matrices[w.boneIndex1].MultiplyPoint3x4(p) * w.weight1
                    + matrices[w.boneIndex2].MultiplyPoint3x4(p) * w.weight2
                    + matrices[w.boneIndex3].MultiplyPoint3x4(p) * w.weight3;
            }
            return points;
        }
        static int Nearest(Vector3[] pts,Vector3 x,int[] subset){int index=0;float best=float.MaxValue;for(int k=0;k<(subset?.Length??pts.Length);k++){int i=subset==null?k:subset[k];float d=(pts[i]-x).sqrMagnitude;if(d<best){index=i;best=d;}}return index;}
        static void Pose(PerformerWardrobe w,string motion,float t)
        {
            var a=w.model.Animator;a.Play(motion,0,t);a.Update(0);
            if(!a.GetCurrentAnimatorStateInfo(0).IsName(motion))throw new Exception("Missing motion "+motion);
        }
        static Texture2D Shot(Vector3 center,float size,Vector3 direction)
        {
            camera.orthographicSize=size;camera.transform.position=center+direction.normalized*4;
            camera.transform.LookAt(center);camera.Render();
            var old=RenderTexture.active;RenderTexture.active=target;
            var tex=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);tex.Apply();RenderTexture.active=old;return tex;
        }
        static int TailPixels(Renderer tail,Vector3 center,Vector3 dir,float size,bool upperOnly)
        {
            var a=Shot(center,size,dir);tail.enabled=false;
            Texture2D b;
            try{b=Shot(center,size,dir);}finally{tail.enabled=true;}
            var x=a.GetPixels32();var y=b.GetPixels32();int visible=0;
            for(int i=upperOnly?x.Length/2:0;i<x.Length;i++)if(Math.Abs(x[i].r-y[i].r)+Math.Abs(x[i].g-y[i].g)+Math.Abs(x[i].b-y[i].b)>22)visible++;
            Object.DestroyImmediate(a);Object.DestroyImmediate(b);return visible;
        }
        static void Capture(string name,Vector3 center,float size,Vector3 direction)
        {
            var tex=Shot(center,size,direction);File.WriteAllBytes(Output+"/"+name+".png",tex.EncodeToPNG());Object.DestroyImmediate(tex);
        }
    }
}


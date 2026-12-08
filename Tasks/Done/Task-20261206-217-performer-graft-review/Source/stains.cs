using System;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEngine;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using Object=UnityEngine.Object;

public static class StainReview
{
    const string Task="Task-20261206-217-performer-graft-review";
    static string Root=>Directory.Exists("Tasks/Active/"+Task)?"Tasks/Active/"+Task:"Tasks/Done/"+Task;
    public static object Before()=>Run(true);
    public static object After()
    {
        var s=Object.FindFirstObjectByType<PerformerAnimationStudio>();s.StartCoroutine(Prepare(s));return true;
    }
    static IEnumerator Prepare(PerformerAnimationStudio s)
    {
        s.SelectActor(-1);s.ChooseMotion(Array.FindIndex(s.motions,m=>m.layer==0 && m.name=="Idle"));s.Seek(.28f);
        yield return new WaitForEndOfFrame();yield return new WaitForEndOfFrame();Run(false);
    }
    static object Run(bool before)
    {
        var s=Object.FindFirstObjectByType<PerformerAnimationStudio>();
        if(!Application.isPlaying || !s)throw new Exception("Open studio in Play Mode");
        var cam=new GameObject("Stain review camera").AddComponent<Camera>();cam.CopyFrom(s.studioCamera);cam.enabled=false;
        cam.rect=new Rect(0,0,1,1);cam.orthographic=true;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.17f,.19f,.21f);
        var rt=RenderTexture.GetTemporary(380,400,24);cam.targetTexture=rt;
        var tex=new Texture2D(380,400,TextureFormat.RGB24,false);
        string dir=Path.Combine(Root,"Evidence");
        void Shot(string key,Vector3 center,float radius,Vector3 direction)
        {
            cam.orthographicSize=radius;cam.transform.position=center+direction.normalized*4;cam.transform.LookAt(center);
            cam.Render();var old=RenderTexture.active;
            try{RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,380,400),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(dir,key+".png"),tex.EncodeToPNG());}
            finally{RenderTexture.active=old;}
        }
        bool async=UnityEditor.ShaderUtil.allowAsyncCompilation;UnityEditor.ShaderUtil.allowAsyncCompilation=false;
        try
        {
            s.SelectActor(-1);s.ChooseMotion(Array.FindIndex(s.motions,m=>m.layer==0 && m.name=="Idle"));s.Seek(.28f);
            for(int i=0;i<4;i++)
            {
                s.SelectActor(i);var w=s.actors[i];s.Wear((PerformerMask)(i+1));
                var r=w.masks[i];int layer=r.gameObject.layer;var head=w.model.Animator.GetBoneTransform(HumanBodyBones.Head);
                var center=head.position+Vector3.up*(i==0?.22f:.13f);var direction=new Vector3(-.42f,.04f,1);
                float size=i==0?.38f:.265f;
                if(!before)
                {
                    var mesh=new Mesh();((SkinnedMeshRenderer)r).BakeMesh(mesh,false);
                    var q=Quaternion.LookRotation(-direction);var points=mesh.vertices.Select(v=>Quaternion.Inverse(q)*r.transform.TransformPoint(v)).ToArray();
                    var bounds=new Bounds(points[0],Vector3.zero);foreach(var p in points)bounds.Encapsulate(p);
                    center=q*bounds.center;size=1.08f*Mathf.Max(bounds.extents.y,bounds.extents.x*400/380);Object.Destroy(mesh);
                }
                try
                {
                    r.gameObject.layer=30;cam.cullingMask=1<<30;
                    foreach(int cuts in before?new[]{0,3}:new[]{0,1,2,3})
                    {
                        w.ApplyLoss(PlayerCondition.PartsForLostCount(cuts));
                        Shot((before?"old":"new")+"-"+i+"-"+cuts,center,size,direction);
                    }
                    if(!before)
                    {
                        var palette=PlayerAppearanceCatalog.Current.DefaultFor(i).outfit;
                        w.SetSurface(palette,false);Shot("off-"+i,center,size,direction);
                        w.SetSurface(palette,true);
                    }
                }
                finally{r.gameObject.layer=layer;}
                if(i==0)
                {
                    cam.cullingMask=s.studioCamera.cullingMask;
                    Shot(before?"before-context":"after-context",w.transform.position+Vector3.up*1.36f,.80f,direction);
                    if(!before){
                        var palette=PlayerAppearanceCatalog.Current.DefaultFor(i).outfit;
                        w.SetSurface(palette,false);Shot("off-context",w.transform.position+Vector3.up*1.36f,.80f,direction);
                        w.SetSurface(palette,true);
                    }
                }
                w.ApplyLoss(BodyPart.None);
            }
        }
        finally{s.SelectActor(-1);UnityEditor.ShaderUtil.allowAsyncCompilation=async;cam.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Object.Destroy(tex);Object.Destroy(cam.gameObject);}
        return true;
    }
}

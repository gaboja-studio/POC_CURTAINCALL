using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using UnityEngine;
using Object=UnityEngine.Object;
public static class LineupReview {
    const string Task="Task-20261206-218-performer-silhouette-mask";
    static string Root=>Path.Combine(Directory.Exists("Tasks/Active/"+Task)?"Tasks/Active":"Tasks/Done",Task,"Evidence");
    public static object Before()=>Run("before");
    public static object After()=>Run("after");
    static object Run(string tag){
        var s=Object.FindFirstObjectByType<PerformerAnimationStudio>();
        if(!s || !Application.isPlaying)throw new Exception("Requires the studio in Play mode");
        UnityEditor.EditorWindow.GetWindow(typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
        s.StartCoroutine(Review(s,tag));return true;
    }
    static IEnumerator Review(PerformerAnimationStudio s,string tag){
        var end=new WaitForEndOfFrame();
        string folder=Path.Combine(Root,char.ToUpperInvariant(tag[0])+tag.Substring(1));Directory.CreateDirectory(folder);
        void Shot(string name){
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            try{File.WriteAllBytes(Path.Combine(folder,name+".png"),tex.EncodeToPNG());}finally{Object.Destroy(tex);}
        }
        s.SelectActor(-1);s.SetView(0,0);
        for(int h=0;h<4;h++){
            s.SelectActor(h);
            for(int p=0;p<4;p++)s.FitLimb(p,h,0);
            s.Wear(PerformerMask.Bare);s.Surface(PlayerAppearanceCatalog.Current.DefaultFor(h).outfit,true);
        }
        s.SelectActor(-1);s.ChooseMotion(Array.FindIndex(s.motions,m=>m.name=="Idle" && m.layer==0));s.Seek(.28f);
        yield return end;yield return end;Shot("body");
        var scratch=new Mesh();
        var info=new List<string>{"host,height,shoulder,hip"};
        for(int h=0;h<4;h++){
            var w=s.actors[h];var a=w.model.Animator;
            var all=new List<Vector3>();var upper=new List<Vector3>();var lower=new List<Vector3>();
            foreach(var r in new[]{(SkinnedMeshRenderer)w.torso,(SkinnedMeshRenderer)w.humanHead}.Concat(w.segments)){
                var m=r.sharedMesh;var bones=r.bones;var matrices=m.bindposes;
                for(int j=0;j<matrices.Length;j++)matrices[j]=bones[j].localToWorldMatrix*matrices[j];
                var weights=m.boneWeights;var rest=m.vertices;var pts=new List<Vector3>(rest.Length);
                for(int j=0;j<rest.Length;j++){
                    var b=weights[j];var p=rest[j];
                    pts.Add(matrices[b.boneIndex0].MultiplyPoint3x4(p)*b.weight0+matrices[b.boneIndex1].MultiplyPoint3x4(p)*b.weight1+
                        matrices[b.boneIndex2].MultiplyPoint3x4(p)*b.weight2+matrices[b.boneIndex3].MultiplyPoint3x4(p)*b.weight3);
                }
                all.AddRange(pts);
                if(r==w.torso || r==w.segments[2] || r==w.segments[3])upper.AddRange(pts);
                if(r==w.torso || r==w.segments[0] || r==w.segments[1])lower.AddRange(pts);
            }
            float y0=all.Min(p=>p.y),height=all.Max(p=>p.y)-y0;
            float width(List<Vector3> pts,float min,float max){
                var xs=pts.Where(p=>p.y>=y0+min*height && p.y<=y0+max*height).Select(p=>p.x).ToArray();
                return xs.Max()-xs.Min();
            }
            info.Add(FormattableString.Invariant($"{h},{height:F5},{width(upper,.717f,.774f):F5},{width(lower,.439f,.507f):F5}"));
        }
        Object.Destroy(scratch);File.WriteAllLines(Path.Combine(folder,"body.csv"),info);
        var boxes=new List<string>{"row,host,mask,minX,minY,maxX,maxY"};
        for(int row=0;row<4;row++){
            scratch=new Mesh();
            for(int h=0;h<4;h++){
                s.SelectActor(h);
                s.Wear((PerformerMask)(1+(new[]{0,1,3,2}[h]+row)%4)); s.Surface(new[]{2,0,3,1}[h],true);
            }
            s.SelectActor(-1);
            s.FitLimb(0,0,2);s.FitLimb(2,0,2);s.FitLimb(3,0,2);
            yield return end;yield return end;Shot(row+"-blood");
            for(int h=0;h<4;h++){
                var w=s.actors[h];var mask=(SkinnedMeshRenderer)w.masks[(int)w.mask-1];
                mask.BakeMesh(scratch,false);
                var pts=scratch.vertices.Select(v=>s.studioCamera.WorldToScreenPoint(mask.transform.TransformPoint(v))).ToArray();
                boxes.Add($"{row},{h},{(int)w.mask},{Mathf.FloorToInt(pts.Min(p=>p.x))-2},{Screen.height-Mathf.CeilToInt(pts.Max(p=>p.y))-2},{Mathf.CeilToInt(pts.Max(p=>p.x))+2},{Screen.height-Mathf.FloorToInt(pts.Min(p=>p.y))+2}");
            }
            for(int h=0;h<4;h++){s.SelectActor(h);s.Surface(new[]{2,0,3,1}[h],false);}
            s.SelectActor(-1);yield return end;yield return end;Shot(row+"-clean");
            foreach(var w in s.actors)w.masks[(int)w.mask-1].forceRenderingOff=true;
            yield return end;yield return end;Shot(row+"-behind");
            foreach(var w in s.actors)w.masks[(int)w.mask-1].forceRenderingOff=false;
            Object.Destroy(scratch);
        }
        File.WriteAllLines(Path.Combine(folder,"boxes.csv"),boxes);
        for(int h=0;h<4;h++){s.SelectActor(h);for(int p=0;p<4;p++)s.FitLimb(p,h,0);s.Wear(PerformerMask.Bare);s.Surface(PlayerAppearanceCatalog.Current.DefaultFor(h).outfit,true);s.FollowMotionCuts(true);}
        s.SelectActor(-1);s.ChooseMotion(Array.FindIndex(s.motions,m=>m.name=="Idle" && m.layer==0));s.Seek(.28f);
    }
}

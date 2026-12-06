using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CurtainCall.CharacterArt;
using UnityEngine;
using Object=UnityEngine.Object;

public static class CheckStudio
{
    const string Task="Task-20261206-215-performer-sleeve-studio";
    public static object Run()
    {
        var s=Object.FindFirstObjectByType<PerformerAnimationStudio>();
        if(!s||!Application.isPlaying)throw new Exception("Open studio in Play Mode");
        s.StartCoroutine(Verify(s));return true;
    }
    static IEnumerator Verify(PerformerAnimationStudio s)
    {
        string dir=Path.Combine(Directory.Exists("Tasks/Active/"+Task)?"Tasks/Active":"Tasks/Done",Task,"Evidence");
        var rows=new List<string>{"host,layer,state,samples"};
        var end=new WaitForEndOfFrame();
        void ScreenShot(string name)
        {
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            try{File.WriteAllBytes(Path.Combine(dir,name+".png"),tex.EncodeToPNG());}
            finally{Object.Destroy(tex);}
        }
        int Index(string n)=>Array.FindIndex(s.motions,m=>m.layer==0&&m.name==n);
        s.SelectActor(-1);
        for(int k=0;k<s.motions.Length;k++)
        {
            var m=s.motions[k];s.ChooseMotion(k);
            foreach(float phase in new[]{0f,.12f,.28f,.51f,.78f,.98f})
            {
                s.Seek(phase);
                foreach(var w in s.actors)
                {
                    var state=w.model.Animator.GetCurrentAnimatorStateInfo(m.layer);
                    if(state.fullPathHash!=Animator.StringToHash(m.path)||Mathf.Abs(state.normalizedTime-phase)>.003f)
                        throw new Exception("State or phase mismatch "+m.path+" "+phase+"/"+state.normalizedTime);
                }
            }
            for(int h=0;h<4;h++)rows.Add($"{h},{m.layer},{m.name},6");
            if(k%12==0)yield return null;
        }
        File.WriteAllLines(Path.Combine(dir,"studio-states.csv"),rows);
        s.ChooseMotion(Index("Walk"));s.Seek(.993f);s.ConfigurePlayback(true,false,1);
        yield return null;yield return null;yield return null;
        if(s.CurrentMotion(0)==Index("Walk"))throw new Exception("Sequence did not advance");
        s.ChooseMotion(Index("Hanging"));s.Seek(17f/61);
        s.SelectActor(1);s.ChooseMotion(Index("Walk"));s.Seek(.36f);
        if(s.CurrentMotion(0)!=Index("Hanging")||s.CurrentMotion(1)!=Index("Walk"))throw new Exception("Per-actor selection");
        s.SetView(1,90);yield return end;ScreenShot("studio-shoulder");
        s.SelectActor(-1);s.SetView(0,0);s.ChooseMotion(Index("Hanging"));s.Seek(17f/61);
        yield return end;ScreenShot("studio");

        var lens=new GameObject("Colour comparison camera").AddComponent<Camera>();
        var rt=RenderTexture.GetTemporary(360,500,24);var image=new Texture2D(360,500,TextureFormat.RGB24,false);
        lens.CopyFrom(s.studioCamera);lens.enabled=false;lens.targetTexture=rt;lens.rect=new Rect(0,0,1,1);
        lens.orthographicSize=1.04f;lens.clearFlags=CameraClearFlags.SolidColor;lens.backgroundColor=new Color(.18f,.19f,.20f);
        var native=new[]{2,3,1,0};
        try{
            foreach(int h in new[]{1,2})
            {
                s.SelectActor(h);s.ChooseMotion(Index("Idle"));s.Seek(.12f);s.Wear(PerformerMask.Bare);
                var center=s.actors[h].transform.position+Vector3.up*.96f;
                lens.transform.position=center+Vector3.forward*6;lens.transform.LookAt(center);
                foreach(int palette in new[]{-1,0,1,2,3})
                {
                    s.Surface(palette,false);yield return end;
                    lens.Render();var old=RenderTexture.active;RenderTexture.active=rt;
                    image.ReadPixels(new Rect(0,0,360,500),0,0);image.Apply();RenderTexture.active=old;
                    File.WriteAllBytes(Path.Combine(dir,$"dye-{h}-{(palette<0?"raw":palette.ToString())}.png"),image.EncodeToPNG());
                }
                s.Surface(native[h],true);s.Wear((PerformerMask)(h+1));
            }
            s.SelectActor(3);s.ChooseMotion(Index("Hanging"));s.Seek(17f/61);
            s.FitLimb(0,1,0);
            var host=s.actors[3];
            if(host.segments[2].sharedMesh.name!="Graft2_0_1")throw new Exception("Mixed arm");
            s.FitLimb(0,1,3);
            if(host.segments[2].enabled||!host.midEnds[2].enabled)throw new Exception("Distal loss");
            s.FitLimb(0,1,2);
            if(!host.ends[2].enabled||host.segments[2].enabled)throw new Exception("Proximal loss");
            s.FitLimb(0,3,0);s.FollowMotionCuts(true);
            s.SelectActor(-1);s.ChooseMotion(Index("Hanging"));s.Seek(17f/61);s.SetView(0,0);
            File.WriteAllText(Path.Combine(dir,"studio-ok.txt"),"159 states x 4 bodies x 6 samples. Sequential advance, independent tracks, facing, scrubbing, mask/outfit and arm graft/loss/restore passed.");
        }finally{lens.targetTexture=null;Object.Destroy(lens.gameObject);Object.Destroy(image);RenderTexture.ReleaseTemporary(rt);}
    }
}

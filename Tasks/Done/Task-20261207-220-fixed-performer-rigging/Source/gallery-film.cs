using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Globalization;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
public static class FilmCapture {
    const int Fps=24, Width=1280, Height=720, PairFrames=432;
    const string Root="Library/ArmsWristReview/Film/";
    static readonly string[] Names={"Penguin","Seal","Cat","Monkey"};
    public static string Run() {
        if(!Application.isPlaying || !SceneManager.GetActiveScene().name.Contains("Fixed Performer Gallery")) throw new Exception("Requires gallery Play Mode");
        var actors=Names.Select(n=>GameObject.Find(n).GetComponent<PerformerWardrobe>()).ToArray();
        var cam=GameObject.Find("Review Camera").GetComponent<Camera>();
        var view=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"));
        view.Focus();
        actors[0].StartCoroutine(Record(cam,actors));
        return "Recording gallery camera";
    }
    static IEnumerator Record(Camera cam,PerformerWardrobe[] actors) {
        var dir=Root+"frames";
        Directory.CreateDirectory(dir);
        var target=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32);
        var tex=new Texture2D(Width,Height,TextureFormat.RGB24,false);
        var oldRate=Time.captureFramerate;
        var oldTarget=cam.targetTexture;
        var positions=actors.Select(w=>w.transform.position).ToArray();
        var rotations=actors.Select(w=>w.transform.rotation).ToArray();
        cam.targetTexture=target;
        cam.orthographic=true;
        cam.orthographicSize=1.21f;
        cam.transform.position=new Vector3(0,1.42f,6);
        cam.transform.LookAt(new Vector3(0,1.04f,0));
        cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=new Color(.22f,.25f,.29f);
        var light=GameObject.Find("Review Light").GetComponent<Light>();
        light.transform.rotation=Quaternion.Euler(34,201,0);
        light.intensity=1.3f;
        var floor=new GameObject("Capture floor collider");
        var collider=floor.AddComponent<BoxCollider>(); collider.size=new Vector3(40,.2f,40); floor.transform.position=Vector3.down*.11f;
        var fill=new GameObject("Capture fill").AddComponent<Light>();
        fill.type=LightType.Directional; fill.intensity=.55f; fill.transform.rotation=Quaternion.Euler(20,125,0);
        Time.captureFramerate=Fps;
        var end=new WaitForEndOfFrame();
        using var visibility=new StreamWriter(Root+"arm-visibility.csv",false){AutoFlush=true};
        visibility.WriteLine("frame,actor,arm,changed_pixels");
        using var hands=new StreamWriter(Root+"live-grips.csv",false);
        hands.WriteLine("frame,actor,state,mean_degrees,max_off_axis_degrees");
        using(var log=new StreamWriter(Root+"frames.csv",false)){
          log.AutoFlush=true; log.WriteLine("frame,unityFrame,actor,clip,normalizedTime,stage,blood,pieces");
          try {
            for(int frame=0;frame<PairFrames*2;frame++){
              int group=frame/PairFrames,local=frame%PairFrames;
              if(local==0){
                for(int i=0;i<actors.Length;i++){
                  var w=actors[i]; w.transform.position=new Vector3(i/2==group?(i%2==0?.89f:-.89f):12+i,0,0);
                  w.transform.rotation=Quaternion.Euler(0,19,0)*rotations[i];
                  w.model.Animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                  w.model.Apply(PlayerCondition.PartsForLostCount(w.model.Stage),PlayerCondition.PartsForLostCount(0),false,null);
                  w.SetSurface(i,true);
                }
              }
              for(int i=2*group;i<2*group+2;i++){
                var w=actors[i]; var m=w.model;
                if(local==0 || local==72 || local==144 || local==384)
                    m.PlayLocomotion(local==72?"Run":local==144?"Hanging":"Walk",1,true);
                if(local>=216 && local<=306 && (local-216)%30==0){
                    int stage=1+(local-216)/30;
                    m.Apply(PlayerCondition.PartsForLostCount(m.Stage),PlayerCondition.PartsForLostCount(stage),true,null);
                    string motion=stage==1 ? "Walk" : stage==2 ? "Crawl" : stage==3 ? "Hanging" : "Death";
                    m.PlayLocomotion(motion,1,true);
                }
                if(local==336 || local==360) w.SetSurface(i,local==360);
                if(local==384){
                  m.Apply(PlayerCondition.PartsForLostCount(m.Stage),PlayerCondition.PartsForLostCount(0),true,null);
                  m.PlayLocomotion("Walk",1,true);
                }
              }
              yield return end;
              if(local==36 || local==108 || local==180 || local==408) {
                for(int i=2*group;i<2*group+2;i++) {
                  var fingerRig=actors[i].GetComponent<PerformerFingerRig>();
                  var animator=fingerRig.animator;
                  float sum=0f,offAxis=0f;
                  foreach(var j in fingerRig.joints) {
                    var delta=Quaternion.Inverse(j.open)*j.bone.localRotation;
                    float along=Vector3.Dot(j.axis,new Vector3(delta.x,delta.y,delta.z));
                    float angle=Mathf.DeltaAngle(0,2*Mathf.Rad2Deg*Mathf.Atan2(along,delta.w));
                    sum+=angle;
                    offAxis=Mathf.Max(offAxis,Quaternion.Angle(delta,Quaternion.AngleAxis(angle,j.axis)));
                  }
                  hands.WriteLine(FormattableString.Invariant($"{frame},{actors[i].name},{animator.GetCurrentAnimatorClipInfo(0)[0].clip.name},{sum/fingerRig.joints.Length:F2},{offAxis:F2}"));
                }
              }
              var prev=RenderTexture.active;
              try {
                RenderTexture.active=target;
                tex.ReadPixels(new Rect(0,0,Width,Height),0,0,false); tex.Apply(false,false);
                File.WriteAllBytes(Path.Combine(dir,frame.ToString("D4")+".jpg"),tex.EncodeToJPG(96));
                if(local==0 || local==108 || local==180 || local==251 || local==408 || local==431){
                    var recorded=tex.GetPixels32();
                    for(int i=2*group;i<2*group+2;i++) foreach(int limb in new[]{2,3}) {
                        var arm=actors[i].segments[limb];
                        bool original=arm.forceRenderingOff;
                        try {
                            cam.Render();
                            RenderTexture.active=target;
                            tex.ReadPixels(new Rect(0,0,Width,Height),0,0,false);
                            var shown=tex.GetPixels32();
                            arm.forceRenderingOff=true;
                            cam.Render();
                            RenderTexture.active=target;
                            tex.ReadPixels(new Rect(0,0,Width,Height),0,0,false);
                            var hidden=tex.GetPixels32();
                            if(local==180)SaveElbowProjection(cam,actors[i],limb,shown,hidden);
                            int matches=0;
                            for(int p=0;p<hidden.Length;p++){
                                var a=shown[p];var b=hidden[p];var c=recorded[p];
                                int contrast=Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
                                if(contrast>45 && Math.Abs(a.r-c.r)+Math.Abs(a.g-c.g)+Math.Abs(a.b-c.b)<contrast/2)matches++;
                            }
                            visibility.WriteLine($"{frame},{actors[i].name},{limb},{matches}");
                            if(matches<120)throw new InvalidOperationException($"Arm missing in recording at {frame}: {actors[i].name}/{limb} ({matches} pixels)");
                        } finally {arm.forceRenderingOff=original;}
                    }
                    cam.Render();
                }
              } finally { RenderTexture.active=prev; }
              for(int i=2*group;i<2*group+2;i++){
                var w=actors[i]; var a=w.model.Animator; var block=new MaterialPropertyBlock();w.ends[0].GetPropertyBlock(block);
                var clips=a.GetCurrentAnimatorClipInfo(0);
                log.WriteLine(string.Join(",",frame,Time.frameCount,w.name,clips.Length==0?"none":clips[0].clip.name,a.GetCurrentAnimatorStateInfo(0).normalizedTime.ToString("F4",CultureInfo.InvariantCulture),w.model.Stage,block.GetFloat("_CutFace"),w.model.PieceCount));
              }
              yield return null;
            }
            File.WriteAllText(Root+"complete.txt","864 frames at 24 fps");
          } finally {
            Time.captureFramerate=oldRate; cam.targetTexture=oldTarget;
            Object.Destroy(target);Object.Destroy(tex);Object.Destroy(fill.gameObject);Object.Destroy(floor);
            for(int i=0;i<actors.Length;i++){actors[i].transform.position=positions[i];actors[i].transform.rotation=rotations[i];}
          }
        }
    }
    // Store the visible sleeve pixels and actual joint projections from the same
    // hanging frame as the movie. Skin enabled flags cannot measure a pinched elbow.
    static void SaveElbowProjection(Camera camera,PerformerWardrobe actor,int limb,Color32[] shown,Color32[] hidden)
    {
        var animator=actor.model.Animator;
        bool left=limb==2;
        string stem=Root+actor.name+(left?"-Left":"-Right")+"-elbow";
        var joints=new[]{left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm,
            left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm,
            left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand};
        File.WriteAllLines(stem+".csv",joints.Select(id=>{
            Vector3 p=camera.WorldToViewportPoint(animator.GetBoneTransform(id).position);
            return FormattableString.Invariant($"{id},{p.x*Width:F3},{(1-p.y)*Height:F3}");
        }));
        var mask=new Texture2D(Width,Height,TextureFormat.RGB24,false);
        try {
            var pixels=new Color32[shown.Length];
            for(int i=0;i<shown.Length;i++){
                var a=shown[i];var b=hidden[i];
                byte value=(byte)(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>12?255:0);
                pixels[i]=new Color32(value,value,value,255);
            }
            mask.SetPixels32(pixels);mask.Apply();
            File.WriteAllBytes(stem+".png",mask.EncodeToPNG());
        } finally {Object.Destroy(mask);}
    }
}

using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using BodyPart = CurtainCall.Player.BodyPart;
using UnityEditor;
using UnityEngine;

// Run inside the temporary Play Mode gallery. Both camera views share a game frame.
public static class SupportFilm
{
    const int Frames = 36, Size = 448;
    static readonly string[] Names = { "Penguin", "Seal", "Cat", "Monkey" };
    static readonly string[] States = { "Idle", "Walk", "Run", "Idle", "Walk", "Run", "Crawl", "Hanging", "RopeHang", "Walk" };
    static readonly BodyPart Legs = BodyPart.LeftLeg | BodyPart.RightLeg;
    public static string Before() => Start(true);
    public static string Run() => Start(false);

    static string Start(bool reference)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Open gallery Play Mode");
        var actors = Names.Select(n => GameObject.Find(n).GetComponent<PerformerWardrobe>()).ToArray();
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();
        string dir = Path.Combine("Library/SupportReview", reference ? "before" : "final");
        Directory.CreateDirectory(dir);
        File.Delete(Path.Combine(dir, "complete.txt"));
        actors[0].StartCoroutine(Capture(dir, actors, reference));
        return dir;
    }

    static IEnumerator Capture(string dir, PerformerWardrobe[] actors, bool reference)
    {
        var camera = GameObject.Find("Review Camera").GetComponent<Camera>();
        var palmAt=(Func<Animator,bool,Vector3>)Delegate.CreateDelegate(typeof(Func<Animator,bool,Vector3>),
            typeof(HumanoidPlayerPresentation).GetMethod("Palm",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic));
        var target = new RenderTexture(Size, Size, 24);
        var pixels = new Texture2D(Size, Size, TextureFormat.RGB24, false);
        var light = GameObject.Find("Review Light").GetComponent<Light>();
        light.transform.rotation=Quaternion.Euler(32,202,0);
        light.intensity=1.25f;
        var fill = new GameObject("Support review fill").AddComponent<Light>();
        fill.type=LightType.Directional;
        fill.intensity=.55f;
        fill.transform.rotation=Quaternion.Euler(30,100,0);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        var floorMat = new Material(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline ? Shader.Find("Universal Render Pipeline/Lit") : Shader.Find("Standard"));
        floorMat.color = new Color(.22f,.24f,.26f);
        floor.GetComponent<Renderer>().sharedMaterial = floorMat;
        floor.transform.position=Vector3.down*.025f;
        var rail=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        rail.GetComponent<Collider>().enabled=false;
        rail.transform.rotation=Quaternion.Euler(0,0,90);
        rail.transform.localScale=new Vector3(.035f,.57f,.035f);
        rail.SetActive(false);
        camera.targetTexture = target;
        camera.orthographic=true;
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.22f,.25f,.29f);
        var wait = new WaitForEndOfFrame();
        int rate=Time.captureFramerate;
        Time.captureFramerate=24;
        foreach (var actor in actors) actor.transform.position=Vector3.right*20;
        using var log=new StreamWriter(Path.Combine(dir,"poses.csv"),false){AutoFlush=true};
        using var handLog=new StreamWriter(Path.Combine(dir,"hands.csv"),false);
        handLog.WriteLine("actor,chapter,frame,hand,thumb_side_forward,palm_inward,curl_degrees");
        log.WriteLine("actor,chapter,frame,state,clip,phase,missing,left_foot_y,right_foot_y,hips_y,left_hand_y,right_hand_y,grip_drift_mm");
        try
        {
            for (int a=0;a<actors.Length;a++)
            {
                var actor=actors[a];
                var model=actor.model;
                var anim=model.Animator;
                actor.transform.position=Vector3.zero;
                anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                model.Apply(PlayerCondition.PartsForLostCount(model.Stage),BodyPart.None,false,null);
                BodyPart lost=BodyPart.None;
                var leg=(a%2==0)?BodyPart.LeftLeg:BodyPart.RightLeg;
                var arm=(a%2==0)?BodyPart.LeftArm:BodyPart.RightArm;
                for(int chapter=0;chapter<(reference?3:States.Length);chapter++)
                {
                    BodyPart next=chapter<3 || chapter==9 ? BodyPart.None : chapter<6 ? leg : chapter==6 ? Legs : chapter==7 ? arm : Legs|arm;
                    rail.SetActive(false);
                    float height=chapter==7 || chapter==8 ? .36f : 0;
                    actor.transform.position=Vector3.up*height;
                    if(next!=lost) model.Apply(lost,next,false,null);
                    lost=next;
                    model.PlayLocomotion(States[chapter],1,true);
                    anim.Play(anim.GetCurrentAnimatorStateInfo(0).fullPathHash,0,0);
                    anim.Update(0);
                    string folder=Path.Combine(dir,Names[a],chapter.ToString("D2"));
                    Directory.CreateDirectory(folder);
                    for(int f=-8;f<Frames;f++)
                    {
                        yield return wait;
                        if(f<0 || (reference && f!=18))continue;
                        Vector3 Bone(HumanBodyBones id)=>anim.GetBoneTransform(id).position;
                        var hips=Bone(HumanBodyBones.Hips);
                        var leftFoot=Bone(HumanBodyBones.LeftFoot);
                        var rightFoot=Bone(HumanBodyBones.RightFoot);
                        var lh=Bone(HumanBodyBones.LeftHand);var rh=Bone(HumanBodyBones.RightHand);
                        var clip=anim.GetCurrentAnimatorClipInfo(0).OrderByDescending(c=>c.weight).First().clip;
                        var state=anim.GetCurrentAnimatorStateInfo(0);
                        if(chapter<3 || chapter==9)
                            foreach(bool left in new[]{true,false})
                                MeasureHand(handLog,actor,chapter,f,left);
                        float drift=0;
                        if(chapter==7 || chapter==8)
                        {
                            bool left=arm==BodyPart.RightArm;
                            var palm=palmAt(anim,left);
                            if(f==0){rail.transform.position=palm;rail.SetActive(true);}
                            drift=1000*Vector3.Distance(palm,rail.transform.position);
                        }
                        log.WriteLine(FormattableString.Invariant($"{Names[a]},{chapter},{f},{States[chapter]},{clip.name},{state.normalizedTime:F4},{(int)lost},{leftFoot.y:F4},{rightFoot.y:F4},{hips.y:F4},{lh.y:F4},{rh.y:F4},{drift:F3}"));
                        Shot(camera,target,pixels,new Vector3(0,height+(chapter==6?.56f:1.02f),0),new Vector3(.32f,.10f,1),chapter==6?.77f:1.22f,Path.Combine(folder,$"body-{f:D2}.jpg"));
                        bool hands=chapter<3 || chapter==9;
                        Vector3 hand=(chapter==7 || chapter==8) && arm==BodyPart.RightArm?lh:rh;
                        var center=hands ? Vector3.Lerp(hand,Bone(HumanBodyBones.RightMiddleProximal),.7f)
                            : chapter<6 ? ((leg==BodyPart.LeftLeg?rightFoot:leftFoot)+hips)*.5f
                            : chapter==6 ? hips : Vector3.Lerp(hand,hips,.30f);
                        var outward=Vector3.ProjectOnPlane(Bone(HumanBodyBones.RightUpperArm)-Bone(HumanBodyBones.LeftUpperArm),Vector3.up).normalized;
                        var direction=hands ? (outward+new Vector3(0,.08f,.7f)) : new Vector3(-.90f,.07f,.68f);
                        Shot(camera,target,pixels,center,direction,hands?.24f:chapter==6?.72f:.66f,Path.Combine(folder,$"detail-{f:D2}.jpg"));
                    }
                }
                actor.transform.position=Vector3.right*20;
            }
            File.WriteAllText(Path.Combine(dir,"complete.txt"),"ok");
        }
        finally
        {
            Time.captureFramerate=rate; camera.targetTexture=null;
            UnityEngine.Object.Destroy(pixels); target.Release(); UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(rail);UnityEngine.Object.Destroy(floor);UnityEngine.Object.Destroy(floorMat);UnityEngine.Object.Destroy(fill.gameObject);
        }
    }

    static void MeasureHand(StreamWriter log,PerformerWardrobe actor,int chapter,int frame,bool left)
    {
        var anim=actor.model.Animator;
        Vector3 Bone(HumanBodyBones id)=>anim.GetBoneTransform(id).position;
        var hand=Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
        var finger=Bone(left?HumanBodyBones.LeftMiddleProximal:HumanBodyBones.RightMiddleProximal);
        var thumbSide=Bone(left?HumanBodyBones.LeftIndexProximal:HumanBodyBones.RightIndexProximal)
            -Bone(left?HumanBodyBones.LeftLittleProximal:HumanBodyBones.RightLittleProximal);
        var along=(finger-hand).normalized;
        var radial=Vector3.ProjectOnPlane(thumbSide,along).normalized;
        var palm=Vector3.Cross(along,radial)*(left?-1:1);
        float front=Vector3.Dot(radial,actor.transform.forward);
        float inward=Vector3.Dot(palm,actor.transform.right)*(left?1:-1);
        var joints=actor.GetComponent<PerformerFingerRig>().joints;
        var wrist=anim.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
        float curl=joints.Where(j=>j.bone.IsChildOf(wrist)).Average(j=>Quaternion.Angle(j.open,j.bone.localRotation));
        log.WriteLine(FormattableString.Invariant($"{actor.name},{chapter},{frame},{(left?"Left":"Right")},{front:F4},{inward:F4},{curl:F3}"));
    }

    static void Shot(Camera cam, RenderTexture target, Texture2D pixels, Vector3 center, Vector3 direction, float size, string path)
    {
        cam.transform.position=center+direction.normalized*4;
        cam.transform.LookAt(center);cam.orthographicSize=size;cam.Render();
        var old=RenderTexture.active;
        try { RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,Size,Size),0,0,false);File.WriteAllBytes(path,pixels.EncodeToJPG(91)); }
        finally {RenderTexture.active=old;}
    }

}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CurtainCall.CharacterArt;
using CurtainCall.Cameras;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

public static class StudioControlsCheck
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Task = "Task-20261206-216-performer-studio-controls";
    static string Evidence => Path.Combine(Directory.Exists("Tasks/Active/" + Task) ? "Tasks/Active" : "Tasks/Done", Task, "Evidence");
    static void Require(bool ok, string message)
    {
        if (ok) return;
        File.WriteAllText(Path.Combine(Evidence, "result.txt"), "FAILED " + message);
        throw new InvalidOperationException(message);
    }
    static void Shot(string name)
    {
        var tex = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(Evidence,name + ".png"),tex.EncodeToPNG()); }
        finally { Object.Destroy(tex); }
    }
    public static object Run()
    {
        var studio = Object.FindFirstObjectByType<PerformerAnimationStudio>();
        if (!studio || !Application.isPlaying) throw new Exception("Open the studio in Play mode.");
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
        studio.StartCoroutine(Check(studio));
        return true;
    }
    static IEnumerator Check(PerformerAnimationStudio s)
    {
        File.WriteAllText(Path.Combine(Evidence,"result.txt"),"Running");
        var paint = new MaterialPropertyBlock();
        int Outfit(PerformerWardrobe w) { w.torso.GetPropertyBlock(paint); return (int)paint.GetFloat("_Outfit"); }
        int Mask(PerformerWardrobe w) => (int)w.mask;
        int Motion(string name) => Array.FindIndex(s.motions,m=>m.layer==0 && m.name==name);
        var end = new WaitForEndOfFrame();
        var counts = new List<string>();
        s.SelectActor(-1);
        s.ChooseMotion(Motion("Idle")); s.Seek(.31f);
        var byBody = s.actors.Select(w=>new HashSet<int>()).ToArray();
        for (int step=0; step<40; step++)
        {
            s.ShuffleAppearance();
            Require(s.actors.Select(Mask).Distinct().Count()==4 && s.actors.Select(Outfit).Distinct().Count()==4,"Crew duplicates");
            for (int i=0;i<4;i++)
            {
                var w=s.actors[i]; byBody[i].Add(Mask(w)*4+Outfit(w));
                Require(w.masks.Count(r=>r.enabled)==1 && w.masks[Mask(w)-1].enabled && !w.humanHead.enabled, "Visible mask");
                Require(s.CurrentMotion(i)==Motion("Idle") && Mathf.Abs(s.Phase(i)-.31f)<.001f,"Shuffle changed animation");
            }
        }
        s.SelectActor(2); s.Wear(PerformerMask.Bare); s.Surface(-1,false); s.FitLimb(0,1,2);
        var others=s.actors.Select(w=>(Mask(w),Outfit(w))).ToArray();
        for (int n=0;n<12;n++)
        {
            var w=s.actors[2]; var last=(Mask(w),Outfit(w)); s.ShuffleAppearance();
            Require(Mask(w)!=last.Item1 && Outfit(w)!=last.Item2,"Solo did not change both");
            Require(s.actors.Where((a,i)=>i!=2).All(a=>others[(int)a.body]==(Mask(a),Outfit(a))),"Solo changed a different actor");
            w.torso.GetPropertyBlock(paint);
            Require(w.ends[2].enabled && paint.GetVector("_ArmCuts")==Vector4.zero,"Shuffle changed limb or stains");
            Require(s.actors.All(a=>a.torso.forceRenderingOff==(a!=w) && a.model.Original.forceRenderingOff),"Solo render or hidden proxy");
        }
        s.FitLimb(0,2,0); s.FollowMotionCuts(true); s.SelectActor(-1);
        var groups=(Array)s.GetType().GetField("groups",Private).GetValue(s);
        var groupField=s.GetType().GetField("browserGroup",Private);
        var start=s.GetType().GetMethod("StartBrowserSequence",Private);
        var adjacent=s.GetType().GetMethod("AdjacentMotion",Private);
        void Group(string name) => groupField.SetValue(s,Enum.Parse(groupField.FieldType,name));
        Require(groups.Length==s.motions.Length && s.motions.Length==159,"Animation catalog");
        foreach (var name in new[]{"Basic","Tightrope","Cannon","Item"})
        {
            Group(name); var group=groupField.GetValue(s);
            var indices=Enumerable.Range(0,groups.Length).Where(i=>Equals(groups.GetValue(i),group)).ToArray();
            Require(indices.Length>0,"Empty group " + name);
            int index=indices[0];
            foreach(var expected in indices)
            {
                Require(index==expected,"Tab navigation " + name);
                s.ChooseMotion(index); s.Seek(.35f);
                Require(s.actors.All(w=>w.model.Animator.GetCurrentAnimatorStateInfo(s.motions[index].layer).fullPathHash==Animator.StringToHash(s.motions[index].path)),"Animator " + s.motions[index].path);
                index=(int)adjacent.Invoke(s,new object[]{index,1,group});
            }
            Require(index==indices[0],"Tab wrap " + name);
            s.ChooseMotion(indices.Last());s.Seek(.99999f);start.Invoke(s,null);
            yield return end; yield return end;
            Require(s.CurrentMotion(0)!=indices.Last() && Equals(groups.GetValue(s.CurrentMotion(0)),group),"Sequence escape " + name);
            counts.Add(name+"="+indices.Length);
        }
        foreach(var entry in new[]{"RopeHang","RopeLift","RopePull","Tightrope"})
            Require(groups.GetValue(Motion(entry)).ToString()=="Tightrope","Missing rope action " + entry);
        Group("Tightrope"); s.ChooseMotion(Motion("Tightrope"));s.Seek(.22f);s.SetView(0,0);
        for(int n=0;n<60;n++) {s.ShuffleAppearance(); if(s.actors.All(w=>Mask(w)!=(int)w.body+1))break;}
        Require(s.actors.All(w=>!w.torso.forceRenderingOff && w.model.Original.forceRenderingOff),"Restore group visibility");
        yield return end; Shot("crew");
        int[] finalMask=s.actors.Select(Mask).ToArray(), finalOutfit=s.actors.Select(Outfit).ToArray();
        s.SelectActor(2);Group("Cannon"); s.ChooseMotion(Motion("CannonRise"));s.Seek(.35f);
        s.SetView(3,0); var camera=s.studioCamera;
        var preset=Resources.Load<CameraViewSettings>("Settings/Camera/CameraViewSettings").DefaultThirdPerson;
        var position=CameraViewDirector.FreeThirdPersonPose(preset,s.actors[2].transform.position,180,0,out var rotation);
        Require(!camera.orthographic && Mathf.Approximately(camera.fieldOfView,preset.FieldOfView)
            && Vector3.Distance(camera.transform.position,position)<.002f && Quaternion.Angle(camera.transform.rotation,rotation)<.1f,"Gameplay camera pose");
        var originalMouse=Mouse.current;
        var mouse=InputSystem.AddDevice<Mouse>("StudioCheckMouse");
        mouse.MakeCurrent();
        var stage=camera.pixelRect.center;var panel=new Vector2(5,stage.y);
        var actorRotation=s.actors[2].transform.rotation;
        void Send(Vector2 point,bool down,Vector2 delta,float wheel=0)
        {
            var state=new MouseState {position=point,delta=delta,scroll=new Vector2(0,wheel)}.WithButton(MouseButton.Right,down);
            InputSystem.QueueStateEvent(mouse,state);
        }
        try
        {
            Send(stage,false,Vector2.zero);yield return end;
            Send(panel,true,new Vector2(50,20),120); yield return end;
            Require(Vector3.Distance(position,camera.transform.position)<.002f,"Panel consumed by orbit");
            Send(panel,false,Vector2.zero);yield return end;
            Send(stage,true,Vector2.zero);yield return end;
            Send(stage,true,new Vector2(420,100));yield return end;
            Require(Quaternion.Angle(camera.transform.rotation,rotation)>8,"RMB drag: focus="+Application.isFocused+", current="+Mouse.current.name);
            Require(Quaternion.Angle(s.actors[2].transform.rotation,actorRotation)<.01f,"Actor rotated instead of camera");
            var beforeZoom=camera.transform.position;
            Send(stage,false,Vector2.zero,120);yield return end;
            Require(Vector3.Distance(camera.transform.position,beforeZoom)>.1f,"Stage wheel zoom");
            Send(stage,false,Vector2.zero,120);yield return end;
            Send(stage,false,Vector2.zero,120);yield return end;
            Shot("orbit");
        }
        finally { InputSystem.RemoveDevice(mouse); if(originalMouse!=null)originalMouse.MakeCurrent(); }
        s.SetView(1,90);Require(camera.orthographic,"Inspection view");
        s.SelectActor(-1);s.SetView(0,0);
        File.WriteAllText(Path.Combine(Evidence,"result.txt"),"PASS\n40 crew shuffles, 12 solo shuffles, independent wardrobe, renderer, limb and animation checks\n" +
            string.Join(", ",counts) + "\nFour bodies: every catalog state sampled at phase 0.35; category wrap and real-time advancement passed in all four categories.\nGameplay preset position, orientation and FOV; synthetic Input System mouse RMB orbit, wheel zoom and panel exclusion passed.\n" +
            "Crew screenshot (ochre/moss/blue/rose): mask="+string.Join(",",finalMask)+"; outfit="+string.Join(",",finalOutfit)+
            "\nDistinct mask/outfit pairs per actor across 40 shuffles: "+string.Join(",",byBody.Select(x=>x.Count)));
    }
}

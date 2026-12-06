using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using CurtainCall.CharacterArt;
using UnityEditor;
using UnityEngine;

public static class StudioButtonCheck
{
    static readonly string Dir=Path.Combine(Directory.Exists("Tasks/Active/Task-20261206-216-performer-studio-controls")?"Tasks/Active":"Tasks/Done","Task-20261206-216-performer-studio-controls","Evidence");
    public static object Run()
    {
        var s=UnityEngine.Object.FindFirstObjectByType<PerformerAnimationStudio>();
        if(!s || !Application.isPlaying) throw new Exception("Studio must be in Play mode.");
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
        s.StartCoroutine(Check(s));
        return true;
    }
    static IEnumerator Click(float x,float y)
    {
        // The captured 1280x720 layout scales with the same minimum width/height rule as the panel.
        float k=Mathf.Clamp(Mathf.Min(Screen.height/650f,Screen.width/940f),.64f,1.55f)/(720f/650f);
        var point=new Vector2(x*k,y*k);
        var queue=typeof(EditorGUIUtility).GetMethod("QueueGameViewInputEvent",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(Event)},null);
        foreach(var type in new[]{EventType.MouseDown,EventType.MouseUp})
        {
            queue.Invoke(null,new object[]{new Event{type=type,button=0,mousePosition=point}});
            yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
        }
    }
    static void Require(bool ok,string message)
    {
        if(ok)return;
        File.WriteAllText(Path.Combine(Dir,"buttons.txt"),"FAILED "+message);
        throw new Exception(message);
    }
    static IEnumerator Check(PerformerAnimationStudio s)
    {
        s.SelectActor(-1);s.SetView(0,0);
        var paint=new MaterialPropertyBlock();
        int Outfit(PerformerWardrobe w){w.torso.GetPropertyBlock(paint);return (int)paint.GetFloat("_Outfit");}
        yield return new WaitForEndOfFrame();
        var before=s.actors.Select(w=>((int)w.mask,Outfit(w))).ToArray();
        yield return Click(118,98);Require(!s.actors.Select(w=>((int)w.mask,Outfit(w))).SequenceEqual(before),"crew shuffle button");
        yield return Click(155,67);Require(s.Target==1,"solo target button");
        var mask=s.actors[1].mask;int outfit=Outfit(s.actors[1]);
        yield return Click(118,98);Require(s.actors[1].mask!=mask && Outfit(s.actors[1])!=outfit,"solo shuffle button");
        yield return Click(255,133);Require(!s.studioCamera.orthographic,"game camera button");
        foreach(var pair in new[]{(90,"Idle"),(145,"Tightrope"),(200,"Flying")})
        {
            yield return Click(pair.Item1,325);yield return Click(125,393);
            Require(s.motions[s.CurrentMotion(1)].name==pair.Item2,"tab and direct motion: "+pair.Item2+" actual "+s.motions[s.CurrentMotion(1)].name);
        }
        yield return Click(119,290);Require(s.Sequencing(1),"tab playback button");
        File.WriteAllText(Path.Combine(Dir,"buttons.txt"),"PASS: Game View clicks, group and solo shuffle, actor selection, gameplay camera, Basic / Tightrope / Cannon tabs and direct motions, tab playback.");
    }
}

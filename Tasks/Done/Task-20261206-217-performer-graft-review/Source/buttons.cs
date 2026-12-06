using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using CurtainCall.CharacterArt;
using UnityEditor;
using UnityEngine;

public static class GraftButtonReview
{
    static IEnumerator Click(float x,float y)
    {
        float k=Mathf.Clamp(Mathf.Min(Screen.height/650f,Screen.width/940f),.64f,1.55f)/(720f/650f);
        var queue=typeof(EditorGUIUtility).GetMethod("QueueGameViewInputEvent",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(Event)},null);
        foreach(var type in new[]{EventType.MouseDown,EventType.MouseUp})
        {
            queue.Invoke(null,new object[]{new Event{type=type,button=0,mousePosition=new Vector2(x*k,y*k)}});
            yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
        }
    }
    public static object Run()
    {
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
        var s=UnityEngine.Object.FindFirstObjectByType<PerformerAnimationStudio>();s.StartCoroutine(Check(s));return true;
    }
    static IEnumerator Check(PerformerAnimationStudio s)
    {
        s.SelectActor(-1);s.SetMasksWorn(true);
        yield return new WaitForEndOfFrame();
        var before=s.actors.SelectMany(w=>w.segments.Select(r=>r.sharedMesh)).ToArray();
        yield return Click(231,98);
        if(s.actors.SelectMany(w=>w.segments.Select(r=>r.sharedMesh)).Where((m,i)=>m==before[i]).Any())throw new Exception("Graft shuffle button");
        yield return Click(224,195);
        var masks=s.actors.Select(w=>w.mask).ToArray();
        yield return Click(74,257);
        if(s.actors.Any(w=>w.mask!=PerformerMask.Bare || !w.humanHead.enabled))throw new Exception("Unmask button");
        yield return Click(210,257);
        if(!s.actors.Select(w=>w.mask).SequenceEqual(masks))throw new Exception("Rewear button");
        yield return Click(89,195);
        const string t="Task-20261206-217-performer-graft-review";
        var root=Directory.Exists("Tasks/Active/"+t)?"Tasks/Active":"Tasks/Done";
        File.WriteAllText(Path.Combine(root,t,"Evidence/buttons.txt"),"PASS: Play Mode Game View button clicks randomized all 16 limbs, removed four masks and restored their previous assignments.");
    }
}

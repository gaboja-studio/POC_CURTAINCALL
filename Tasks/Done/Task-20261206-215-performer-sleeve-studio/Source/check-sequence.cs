using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CurtainCall.CharacterArt;
using UnityEngine;

public static class CheckSequence
{
    public static object Run()
    {
        var studio=UnityEngine.Object.FindFirstObjectByType<PerformerAnimationStudio>();
        studio.StartCoroutine(Cycle(studio));return true;
    }
    static IEnumerator Cycle(PerformerAnimationStudio s)
    {
        const string name="Task-20261206-215-performer-sleeve-studio";
        string dir=Path.Combine(Directory.Exists("Tasks/Active/"+name)?"Tasks/Active":"Tasks/Done",name,"Evidence");
        s.SelectActor(-1);s.ChooseMotion(0);s.ConfigurePlayback(true,false,3f);
        int expected=0, frames=0;
        var rows=new List<string>{"index,state,layer,renderedFrames"};
        while(rows.Count<=s.motions.Length)
        {
            yield return new WaitForEndOfFrame();
            int index=s.CurrentMotion(0);
            if(s.actors.Where((w,i)=>s.CurrentMotion(i)!=index||w.model.Animator.GetCurrentAnimatorStateInfo(s.motions[index].layer).fullPathHash!=Animator.StringToHash(s.motions[index].path)).Any())
                throw new Exception("Performer skipped "+s.motions[index].path);
            if(index!=expected)
            {
                if(index!=(expected+1)%s.motions.Length||frames==0)throw new Exception("Missing state "+expected);
                rows.Add($"{expected},{s.motions[expected].name},{s.motions[expected].layer},{frames}");
                File.WriteAllLines(Path.Combine(dir,"sequence.csv"),rows);
                expected=index;frames=0;
            }
            frames++;
        }
        s.ChooseMotion(Array.FindIndex(s.motions,m=>m.layer==0&&m.name=="Hanging"));s.Seek(17f/61);
        File.WriteAllText(Path.Combine(dir,"sequence-ok.txt"),"Full sequence wrapped to the first state on all four actors.");
    }
}

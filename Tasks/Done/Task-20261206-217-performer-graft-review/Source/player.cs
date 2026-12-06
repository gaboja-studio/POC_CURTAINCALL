using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using CurtainCall.Damage;
using UnityEngine;
using Object=UnityEngine.Object;

public static class PlayerSurfaceCheck
{
    public static object Run()
    {
        var studio=Object.FindFirstObjectByType<PerformerAnimationStudio>();
        studio.StartCoroutine(Check());return true;
    }
    static IEnumerator Check()
    {
        var player=Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),new Vector3(50,45,38),Quaternion.identity);
        var slot=player.GetComponent<PlayerModelSlot>();var condition=player.GetComponent<PlayerCondition>();
        var body=player.GetComponent<Rigidbody>();if(body)body.isKinematic=true;
        var rows=new List<string>{"body,cutStage,setting,armReach,legReach,maskMaterialFlag"};
        try
        {
            for(int i=0;i<4;i++)
            {
                var d=PlayerAppearanceCatalog.Current.DefaultFor(i);
                var prefab=PlayerAppearanceCatalog.Current.PrefabFor(d.model,d.outfit);
                condition.SetLostParts(BodyPart.None);
                if(prefab!=slot.CurrentPrefab)slot.SetModel(prefab);
                yield return null;yield return null;
                var w=slot.CurrentModel.GetComponent<PerformerWardrobe>();
                if(!w || (int)w.body!=i)throw new Exception("Unexpected catalog body");
                w.Wear((PerformerMask)(i+1));condition.SetLostParts(PlayerCondition.OneArmParts);
                yield return null;yield return null;
                var paint=new MaterialPropertyBlock();w.masks[i].GetPropertyBlock(paint);
                float arm=paint.GetVector("_ArmCuts").x,leg=paint.GetVector("_LegCuts").x;
                if(w.model.Stage!=3 || !w.ends[0].enabled || !w.ends[1].enabled || !w.ends[2].enabled || w.ends[3].enabled ||
                    paint.GetFloat("_MaskSurface")!=1 || (arm>0)!=InjuryBloodEffects.IsVisible || (leg>0)!=InjuryBloodEffects.IsVisible)
                    throw new Exception("Player condition did not reach mask and caps "+i);
                rows.Add(FormattableString.Invariant($"{i},{w.model.Stage},{InjuryBloodEffects.IsVisible},{arm:F3},{leg:F3},{paint.GetFloat("_MaskSurface")}"));
            }
            const string task="Task-20261206-217-performer-graft-review";
            File.WriteAllLines(Path.Combine(Directory.Exists("Tasks/Active/"+task)?"Tasks/Active":"Tasks/Done",task,"Evidence/player.csv"),rows);
        }
        finally{condition.SetLostParts(BodyPart.None);Object.Destroy(player);}
    }
}

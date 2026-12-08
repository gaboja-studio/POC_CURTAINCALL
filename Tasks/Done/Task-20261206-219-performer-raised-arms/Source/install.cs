using UnityEditor;
using UnityEngine;
using CurtainCall.CharacterArt.Editor;
public static class IdleFit {
    public static object Install() {
        const string folder="Assets/_ThirdParty/CharacterArt/ModularPerformers/Game/";
        var shared=AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(folder+"PerformerJump.overrideController");
        var controller=PerformerPrefabBuilder.BuildNarrowIdle(shared);
        foreach(var i in new[]{1,3}){
            string path=PerformerPrefabBuilder.Prefabs+PerformerPrefabBuilder.Bodies[i]+".prefab";
            using(var edit=new PrefabUtility.EditPrefabContentsScope(path))
                edit.prefabContentsRoot.GetComponent<Animator>().runtimeAnimatorController=controller;
        }
        AssetDatabase.SaveAssets();return controller.name;
    }
}

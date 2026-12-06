using System;
using UnityEngine;
using UnityEditor;
using CurtainCall.CharacterArt;
using CurtainCall.CharacterArt.Editor;
public static class InstallArt {
    public static object Run(){
        const string dir="Assets/_ThirdParty/CharacterArt/ModularPerformers/Game/";
        foreach(string mask in new[]{"Bunny","Bear","Monkey","Pup"}){
            var path=dir+mask+"-stain-zone.png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture=false;importer.wrapMode=TextureWrapMode.Clamp;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled=true;importer.filterMode=FilterMode.Bilinear;importer.SaveAndReimport();
            var material=AssetDatabase.LoadAssetAtPath<Material>(dir+mask+".mat");
            material.SetTexture("_MaskWoundZone",AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            material.SetFloat("_MaskSurface",1);EditorUtility.SetDirty(material);
        }
        for(int h=0;h<4;h++){
            var path=PerformerPrefabBuilder.Prefabs+PerformerPrefabBuilder.Bodies[h]+".prefab";
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var w=prefab.GetComponent<PerformerWardrobe>();
            if(Array.Exists(w.grafts,g=>!g.mesh)||Array.Exists(w.loose,g=>!g.mesh))throw new Exception("Lost mesh reference "+path);
            var scale=Vector3.one*PerformerPrefabBuilder.HeightScale(w.body);
            if(prefab.transform.localScale!=scale){
                using(var edit=new PrefabUtility.EditPrefabContentsScope(path))edit.prefabContentsRoot.transform.localScale=scale;
            }
        }
        AssetDatabase.SaveAssets();
        return true;
    }
}

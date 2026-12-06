using System.IO;
using UnityEditor;
using UnityEngine;
using CurtainCall.CharacterArt;
public static class ExportMaskUV {
    public static object Run() {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Characters/Players/Starling.prefab");
        var masks=prefab.GetComponent<PerformerWardrobe>().masks;
        for(int i=0;i<masks.Length;i++){
            var mesh=((SkinnedMeshRenderer)masks[i]).sharedMesh;var pts=mesh.vertices;var uv=mesh.uv;var triangles=mesh.triangles;
            using(var f=new BinaryWriter(File.Create("Temp/218-mask"+i+".bin"))){
                f.Write(pts.Length);f.Write(triangles.Length);
                for(int j=0;j<pts.Length;j++){f.Write(uv[j].x);f.Write(uv[j].y);f.Write(pts[j].x);f.Write(pts[j].y);f.Write(pts[j].z);}
                foreach(var index in triangles)f.Write(index);
            }
        }
        return true;
    }
}

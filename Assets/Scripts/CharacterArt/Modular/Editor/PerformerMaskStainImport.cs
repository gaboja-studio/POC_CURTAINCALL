using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace CurtainCall.CharacterArt.Editor
{
    // These rigid masks share the performers' metre-scale, Z-up bind geometry.
    sealed class PerformerMaskStainImport : AssetPostprocessor
    {
        void OnPostprocessModel(GameObject root)
        {
            const string folder="Assets/_ThirdParty/CharacterArt/ModularPerformers/Game/";
            if(!assetPath.StartsWith(folder,System.StringComparison.Ordinal)) return;
            foreach(var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(renderer.name!="Mask0" && renderer.name!="Mask1" && renderer.name!="Mask2" && renderer.name!="Mask3") continue;
                var mesh=renderer.sharedMesh;
                var trim=new List<Vector4>();
                mesh.GetUVs(1,trim);
                var points=mesh.vertices;
                if(trim.Count!=points.Length) throw new System.InvalidOperationException("Missing mask trim in "+assetPath);
                var hips=new List<Vector2>(points.Length);
                var knees=new List<Vector2>(points.Length);
                var shoulders=new List<Vector2>(points.Length);
                var elbows=new List<Vector2>(points.Length);
                for(int i=0;i<points.Length;i++)
                {
                    var p=points[i];
                    var key=trim[i];
                    trim[i]=new Vector4(key.x,key.y,p.x,p.y);
                    float height=Mathf.Max(0,key.y-1.52f);
                    var lateral=new Vector2(Mathf.Abs(p.x+.14f),Mathf.Abs(p.x-.14f));
                    var jaw=Vector2.one*(height*1.13f)+lateral*.72f;
                    shoulders.Add(jaw+Vector2.one*.16f);
                    elbows.Add(jaw+Vector2.one*.27f);
                    hips.Add(jaw+Vector2.one*.35f);
                    knees.Add(jaw+Vector2.one*.43f);
                }
                mesh.SetUVs(1,trim);
                mesh.SetUVs(2,hips); mesh.SetUVs(3,knees);
                mesh.SetUVs(4,shoulders); mesh.SetUVs(5,elbows);
            }
        }
    }
}

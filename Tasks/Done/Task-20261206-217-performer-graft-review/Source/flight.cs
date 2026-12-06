using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using CurtainCall.CharacterArt;
using UnityEngine;
using Object=UnityEngine.Object;

public static class FlightProfile
{
    public static object Run()
    {
        var s=Object.FindFirstObjectByType<PerformerAnimationStudio>();var mesh=new Mesh();
        var cam=new GameObject("Flight side camera").AddComponent<Camera>();cam.CopyFrom(s.studioCamera);cam.enabled=false;
        cam.rect=new Rect(0,0,1,1);cam.orthographic=true;
        var rt=RenderTexture.GetTemporary(480,210,24);cam.targetTexture=rt;cam.aspect=480f/210;
        var tex=new Texture2D(480,210,TextureFormat.RGB24,false);
        try{
            var rows=File.ReadAllLines(Path.Combine(Dir,"photos.csv"));
            for(int i=2;i<4;i++)
            {
                s.SelectActor(i);var w=s.actors[i];var row=rows[i+1].Split(',');
                if(s.motions[s.CurrentMotion(i)].name!=row[4] || Math.Abs(s.Phase(i)-float.Parse(row[5],System.Globalization.CultureInfo.InvariantCulture))>.002)throw new Exception("Run immediately after joint review.");
                var q=Quaternion.LookRotation(new Vector3(1,-.04f,-.12f));var verts=new List<Vector3>();bool first=true;var bounds=new Bounds();
                foreach(var r in w.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r=>r.enabled && !r.forceRenderingOff)){
                    r.BakeMesh(mesh,false);mesh.GetVertices(verts);foreach(var v in verts){var p=Quaternion.Inverse(q)*r.transform.TransformPoint(v);if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);}
                }
                var center=q*bounds.center;cam.transform.SetPositionAndRotation(center-q*Vector3.forward*4,q);
                cam.orthographicSize=1.1f*Mathf.Max(bounds.extents.y,bounds.extents.x/cam.aspect);
                cam.Render();var last=RenderTexture.active;
                try{RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,480,210),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(Dir,"flight-profile-"+i+".jpg"),tex.EncodeToJPG(95));}finally{RenderTexture.active=last;}
            }
        }finally{s.SelectActor(-1);cam.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Object.Destroy(tex);Object.Destroy(mesh);Object.Destroy(cam.gameObject);}
        return true;
    }
    const string Task="Task-20261206-217-performer-graft-review";
    static string Dir=>Path.Combine(Directory.Exists("Tasks/Active/"+Task)?"Tasks/Active":"Tasks/Done",Task,"Evidence");
}

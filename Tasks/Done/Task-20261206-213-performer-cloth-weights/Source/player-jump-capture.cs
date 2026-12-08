using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using CurtainCall.Player;
using Object=UnityEngine.Object;

public static class PlayerJumpCapture
{
    public static object Start()
    {
        if(!Application.isPlaying)throw new InvalidOperationException("Play Mode required");
        var origin=new Vector3(24,62,37);
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position=origin-Vector3.up*.1f;floor.transform.localScale=new Vector3(10,.2f,10);
        var player=Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),origin+Vector3.up*.03f,Quaternion.identity);
        player.GetComponent<PlayerController>().enabled=false;
        player.GetComponent<PlayerBalance>().SetBalanceActive(false);
        player.GetComponent<PlayerMover>().FreeMovement=true;
        player.GetComponent<PlayerModelSlot>().StartCoroutine(Shoot(player,floor,origin));
        return true;
    }
    static IEnumerator Shoot(GameObject player,GameObject floor,Vector3 origin)
    {
        const string task="Task-20261206-213-performer-cloth-weights";
        string dir=Path.Combine(Directory.Exists("Tasks/Active/"+task)?"Tasks/Active":"Tasks/Done",task,"Evidence","Game-jump");
        Directory.CreateDirectory(dir);
        int oldRate=Time.captureFramerate;float oldTime=Time.timeScale;
        var camera=new GameObject("Jump camera").AddComponent<Camera>();camera.enabled=false;
        var lamp=new GameObject("Jump light");var light=lamp.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;
        const int layer=30;light.cullingMask=1<<layer;lamp.transform.rotation=Quaternion.LookRotation(new Vector3(.5f,-.7f,-1));
        var target=RenderTexture.GetTemporary(400,480,24);camera.targetTexture=target;camera.orthographic=true;camera.orthographicSize=1.76f;
        camera.backgroundColor=new Color(.19f,.22f,.24f);camera.clearFlags=CameraClearFlags.SolidColor;camera.cullingMask=1<<layer;
        var center=origin+Vector3.up*1.50f;camera.transform.position=center+new Vector3(.41f,.10f,1).normalized*6;camera.transform.LookAt(center);
        foreach(var tr in player.GetComponent<PlayerModelSlot>().CurrentModel.GetComponentsInChildren<Transform>(true))tr.gameObject.layer=layer;
        floor.layer=layer;var tex=new Texture2D(400,480,TextureFormat.RGB24,false);
        var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.SetColor("_BaseColor",new Color(.26f,.23f,.21f));floor.GetComponent<Renderer>().sharedMaterial=mat;
        var rows=new List<string>{"frame,motion,height"};var mover=player.GetComponent<PlayerMover>();
        var view=player.GetComponent<HumanoidPlayerPresentation>();
        try{
            Time.timeScale=1;Time.captureFramerate=30;
            for(int f=0;f<65;f++){
                if(f==9)mover.RequestJump();
                yield return new WaitForEndOfFrame();
                camera.Render();var old=RenderTexture.active;RenderTexture.active=target;
                tex.ReadPixels(new Rect(0,0,400,480),0,0);tex.Apply();RenderTexture.active=old;
                File.WriteAllBytes(Path.Combine(dir,f.ToString("D3")+".jpg"),tex.EncodeToJPG(89));
                rows.Add(FormattableString.Invariant($"{f},{view.Model.Motion},{player.transform.position.y-origin.y:F3}"));
            }
            File.WriteAllLines(Path.Combine(dir,"mover.csv"),rows);
        }finally{
            Time.captureFramerate=oldRate;Time.timeScale=oldTime;camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(camera.gameObject);Object.DestroyImmediate(lamp);Object.DestroyImmediate(tex);Object.DestroyImmediate(floor);Object.DestroyImmediate(mat);Object.Destroy(player);
        }
    }
}


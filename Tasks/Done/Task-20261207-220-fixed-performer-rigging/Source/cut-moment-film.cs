using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using CurtainCall.CharacterArt;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using BodyPart = CurtainCall.Player.BodyPart;

// Two cameras, one live player, one actual PlayerCondition loss per uninterrupted take.
public static class CutMomentFilm
{
    const int Size=512, Fps=30, Count=108, Event=30;
    const string Prefabs="Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/";
    static readonly string[] Names={"Penguin","Seal","Cat","Monkey"};
    public static string Pilot() => Begin(true);
    public static string Run() => Begin(false);

    static string Begin(bool pilot)
    {
        if(!Application.isPlaying) throw new InvalidOperationException("Play Mode required");
        var host=GameObject.Find("Penguin").GetComponent<PerformerWardrobe>();
        foreach(string name in Names) GameObject.Find(name).transform.position=Vector3.right*80;
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();
        string dir="Library/CutMomentReview/"+(pilot?"pilot":"final");
        Directory.CreateDirectory(dir);
        File.Delete(Path.Combine(dir,"complete.txt"));
        File.Delete(Path.Combine(dir,"error.txt"));
        host.StartCoroutine(Guard(Record(dir,pilot),dir));
        return dir;
    }

    static IEnumerator Guard(IEnumerator recording,string dir)
    {
        while(true)
        {
            bool more;
            try {more=recording.MoveNext();}
            catch(Exception e){File.WriteAllText(Path.Combine(dir,"error.txt"),e.ToString());throw;}
            if(!more) yield break;
            yield return recording.Current;
        }
    }

    static GameObject Shape(PrimitiveType type,string name,Vector3 scale,Vector3 position,Material material,bool collide=false)
    {
        var obj=GameObject.CreatePrimitive(type);
        obj.name=name;obj.transform.localScale=scale;obj.transform.position=position;
        obj.GetComponent<Collider>().enabled=collide;obj.GetComponent<Renderer>().sharedMaterial=material;
        return obj;
    }

    static IEnumerator Record(string dir,bool pilot)
    {
        var wait=new WaitForEndOfFrame();
        var studio=new GameObject("Cut moment studio");
        var poles=HumanCannonPoleSystem.Ensure(studio);
        var pole=new GameObject("Fixed review pole").AddComponent<HumanCannonPole>();
        pole.transform.position=Vector3.up*2.55f;
        int slotIndex=poles.Register(pole);
        var cam=GameObject.Find("Review Camera").GetComponent<Camera>();
        var target=new RenderTexture(Size,Size,24);
        var picture=new Texture2D(Size,Size,TextureFormat.RGB24,false);
        cam.targetTexture=target;cam.orthographic=true;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.20f,.23f,.27f);
        var shader=UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline ? Shader.Find("Universal Render Pipeline/Lit") : Shader.Find("Standard");
        var floorMat=new Material(shader){color=new Color(.25f,.27f,.30f)};
        var lineMat=new Material(shader){color=new Color(.42f,.43f,.42f)};
        Shape(PrimitiveType.Cube,"Floor",new Vector3(110,.1f,110),Vector3.down*.05f,floorMat,true);
        for(int z=-8;z<=32;z+=2)
            Shape(PrimitiveType.Cube,"Floor marking",new Vector3(8,.002f,.017f),new Vector3(0,.001f,z),lineMat);
        var light=GameObject.Find("Review Light").GetComponent<Light>();
        light.transform.rotation=Quaternion.Euler(34,201,0);light.intensity=1.2f;
        var fill=new GameObject("Cut fill").AddComponent<Light>();
        fill.type=LightType.Directional;fill.intensity=.6f;fill.transform.rotation=Quaternion.Euler(25,105,0);
        var palm=(Func<Animator,bool,Vector3>)Delegate.CreateDelegate(typeof(Func<Animator,bool,Vector3>),
            typeof(HumanoidPlayerPresentation).GetMethod("Palm",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic));
        var prefab=Resources.Load<GameObject>("Prefabs/Characters/Players/Player");
        int oldRate=Time.captureFramerate;Time.captureFramerate=Fps;
        using var log=new StreamWriter(Path.Combine(dir,"poses.csv"),false){AutoFlush=true};
        log.WriteLine("actor,take,frame,unity_frame,phase,mask,pieces,motion,root_z,hips_x,hips_y,hips_z,lean_deg,foot_x,foot_y,foot_z,palm_x,palm_y,palm_z,elbow_y,stance_x,stance_y,stance_z");
        try
        {
            for(int a=0;a<(pilot?1:Names.Length);a++)
            for(int take=0;take<3;take++)
            {
                bool hang=take==2, sprint=take==1, lostLeft=(a+take)%2==0;
                var part=hang?(lostLeft?BodyPart.LeftArm:BodyPart.RightArm):(lostLeft?BodyPart.LeftLeg:BodyPart.RightLeg);
                var player=Object.Instantiate(prefab,Vector3.zero,Quaternion.identity);
                player.GetComponent<PlayerController>().enabled=false;
                var mover=player.GetComponent<PlayerMover>();
                mover.FreeMovement=true;
                player.GetComponent<PlayerBalance>().SetBalanceActive(false);
                var modelSlot=player.GetComponent<PlayerModelSlot>();
                modelSlot.SetModel(AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs+Names[a]+".prefab"));
                var model=modelSlot.CurrentModel.GetComponent<HumanoidModel>();
                var animator=model.Animator;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                var condition=player.GetComponent<PlayerCondition>();
                var presentation=player.GetComponent<HumanoidPlayerPresentation>();
                var occupant=player.GetComponent<NetworkPlayer>().OwnerClientId;
                var state=poles.State(slotIndex);
                foreach(var renderer in pole.GetComponentsInChildren<Renderer>(true))renderer.enabled=hang;
                if(hang)
                {
                    mover.Simulated=false;
                    player.transform.position=pole.HangingPosition(0);
                    if(!state.TryGrab(occupant,state.Revision,poles.Clock,pole.HoldSeconds))
                        throw new InvalidOperationException("Pole seat unavailable");
                }
                Physics.SyncTransforms();
                string path=Path.Combine(dir,Names[a],take.ToString());Directory.CreateDirectory(path);
                for(int frame=-48;frame<Count;frame++)
                {
                    if(!hang){mover.SetMoveInput(0,1);mover.SetLocomotionInput(sprint,false);}
                    if(frame==Event)condition.LosePart(part);
                    yield return wait;
                    if(frame<0)continue;
                    Vector3 At(HumanBodyBones id)=>animator.GetBoneTransform(id).position;
                    Vector3 hip=At(HumanBodyBones.Hips),spine=At(HumanBodyBones.Chest);
                    Vector3 foot=At(lostLeft?HumanBodyBones.RightFoot:HumanBodyBones.LeftFoot);
                    Vector3 hand=palm(animator,!lostLeft),elbow=At(lostLeft?HumanBodyBones.RightLowerArm:HumanBodyBones.LeftLowerArm);
                    Vector3 stance=player.transform.InverseTransformPoint(foot);
                    Vector3 localHip=player.transform.InverseTransformPoint(hip);
                    Vector3 trunk=player.transform.InverseTransformDirection(spine-hip);
                    float lean=Mathf.Atan2(trunk.x,trunk.y)*Mathf.Rad2Deg;
                    log.WriteLine(FormattableString.Invariant($"{Names[a]},{take},{frame},{Time.frameCount},{animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F5},{(int)condition.LostParts},{model.PieceCount},{model.Motion},{player.transform.position.z:F5},{localHip.x:F5},{hip.y:F5},{hip.z:F5},{lean:F3},{foot.x:F5},{foot.y:F5},{foot.z:F5},{hand.x:F5},{hand.y:F5},{hand.z:F5},{elbow.y:F5},{stance.x:F5},{stance.y:F5},{stance.z:F5}"));
                    if(hang && !presentation.IsHanging)throw new InvalidOperationException("Player failed to engage the pole");
                    if(frame==Event && (model.PieceCount<1 || condition.LostParts!=part))throw new InvalidOperationException("Limb did not detach");
                    Vector3 center=hang?pole.BarPosition(0)-Vector3.up*.82f:player.transform.position+Vector3.up*.90f;
                    float side=lostLeft?1f:-1f;
                    Shot(cam,target,picture,center,new Vector3(.32f,.13f,1),1.20f,Path.Combine(path,$"front-{frame:D3}.jpg"));
                    Shot(cam,target,picture,center,new Vector3(side*.93f,.10f,.50f),1.20f,Path.Combine(path,$"side-{frame:D3}.jpg"));
                }
                if(hang)state.Reset();
                model.ClearPieces();Object.Destroy(player);
                yield return wait;
            }
            File.WriteAllText(Path.Combine(dir,"complete.txt"),"ok");
        }
        finally {Time.captureFramerate=oldRate;cam.targetTexture=null;target.Release();Object.Destroy(target);Object.Destroy(picture);}
    }

    static void Shot(Camera cam,RenderTexture rt,Texture2D image,Vector3 center,Vector3 offset,float size,string path)
    {
        cam.transform.position=center+offset.normalized*5;cam.transform.LookAt(center);cam.orthographicSize=size;cam.Render();
        var old=RenderTexture.active;
        try{RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,Size,Size),0,0,false);File.WriteAllBytes(path,image.EncodeToJPG(91));}
        finally{RenderTexture.active=old;}
    }
}

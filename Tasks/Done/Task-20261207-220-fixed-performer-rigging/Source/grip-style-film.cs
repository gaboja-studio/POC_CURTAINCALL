using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CurtainCall;
using CurtainCall.CharacterArt;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.Tightrope;
using Unity.Cinemachine;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using BodyPart = CurtainCall.Player.BodyPart;

// Runs inside the gallery's Play Mode session. Each quartet captures exactly one simulation tick.
public static class GripStyleFilm
{
    const string Root = "Library/GripStyleReview/";
    const string Candidates = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/";
    const int Size = 448, Rate = 18, Count = 54, Cut = 18;
    static readonly string[] Actors = {"Seal","Penguin","Cat","Monkey"};
    static int cameraFrame;
    public static string Pilot() => Start(true);
    public static string Run() => Start(false);
    static string Start(bool pilot)
    {
        string dir=Root+(pilot?"pilot":"final");
        Directory.CreateDirectory(dir);
        File.Delete(dir+"/done"); File.Delete(dir+"/error");
        var host=GameObject.Find("Penguin").GetComponent<PerformerWardrobe>();
        foreach(string actor in Actors) GameObject.Find(actor).transform.position=Vector3.right*90;
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();
        host.StartCoroutine(Guard(Record(dir,pilot),dir));
        return dir;
    }
    static IEnumerator Guard(IEnumerator capture,string dir)
    {
        while(true)
        {
            bool more;
            try { more=capture.MoveNext(); }
            catch(Exception e){ File.WriteAllText(dir+"/error",e.ToString()); throw; }
            if(!more)break;
            yield return capture.Current;
        }
        File.WriteAllText(dir+"/done","ok");
    }
    static void Frame(CinemachineCamera shot,CinemachineBrain brain,Vector3 center,Vector3 direction,float size)
    {
        Vector3 offset=direction.normalized*1.2f;
        shot.transform.SetPositionAndRotation(center+offset,Quaternion.LookRotation(-offset));
        shot.Lens.OrthographicSize=size;
        brain.ManualUpdate(++cameraFrame,-1f);
        if(!ReferenceEquals(brain.ActiveVirtualCamera,shot))throw new Exception("Review virtual camera did not go live");
        if(Mathf.Abs(brain.OutputCamera.orthographicSize-size)>.002f)throw new Exception("Review lens did not reach requested framing");
    }
    static void WriteImage(Camera camera,RenderTexture target,Texture2D pixels,string path)
    {
        camera.Render();
        var old=RenderTexture.active;
        try{
            RenderTexture.active=target;
            pixels.ReadPixels(new Rect(0,0,Size,Size),0,0,false);
            File.WriteAllBytes(path,pixels.EncodeToPNG());
        }finally{ RenderTexture.active=old; }
    }
    static IEnumerator RaisedSleeve(string actor,string dir,CinemachineCamera shot,CinemachineBrain brain,
        Camera camera,RenderTexture target,Texture2D pixels)
    {
        var rig=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Candidates+actor+".prefab"),Vector3.left*20,Quaternion.identity);
        var model=rig.GetComponent<HumanoidModel>();
        var wardrobe=rig.GetComponent<PerformerWardrobe>();
        var animator=model.Animator;
        animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        foreach(var skin in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))skin.updateWhenOffscreen=true;
        model.Apply(BodyPart.None,BodyPart.None,false,null);
        animator.Play("Hanging",0,.32f);animator.Update(0);animator.speed=0;
        var wait=new WaitForEndOfFrame();
        try{
            for(int stage=0;stage<3;stage++){
                if(stage==1)wardrobe.DetachDistal(BodyPart.RightArm);
                if(stage==2)model.Apply(BodyPart.None,BodyPart.RightArm,false,null);
                var head=animator.GetBoneTransform(HumanBodyBones.Head).position;
                Frame(shot,brain,head-Vector3.up*.06f,new Vector3(.20f,.06f,1),.89f);
                // Skinning buffers are cached for each game frame. Let the actual renderer
                // consume the changed bone palette before photographing the open sleeve.
                yield return wait;yield return wait;
                WriteImage(camera,target,pixels,$"{dir}/{actor}-raise-{stage}.png");
            }
        }finally{Object.Destroy(rig);}
    }
    // Contact evidence is independent of the IK target. Both surfaces are the triangles
    // currently drawn in the frame, including the trapeze wraps and twisted rope strands.
    struct Face
    {
        public Vector3 a,b,c;
        public Bounds bounds;
        static Vector3 Edge(Vector3 point,Vector3 start,Vector3 end)
        {
            Vector3 line=end-start;
            return start+line*Mathf.Clamp01(Vector3.Dot(point-start,line)/Mathf.Max(1e-12f,line.sqrMagnitude));
        }
        public float SquaredDistance(Vector3 point)
        {
            var normal=Vector3.Cross(b-a,c-a);
            var projection=point-normal*(Vector3.Dot(normal,point-a)/Mathf.Max(1e-12f,normal.sqrMagnitude));
            if(Vector3.Dot(Vector3.Cross(b-a,projection-a),normal)>=0 &&
               Vector3.Dot(Vector3.Cross(c-b,projection-b),normal)>=0 &&
               Vector3.Dot(Vector3.Cross(a-c,projection-c),normal)>=0)
                return (projection-point).sqrMagnitude;
            return Mathf.Min((point-Edge(point,a,b)).sqrMagnitude,
                Mathf.Min((point-Edge(point,b,c)).sqrMagnitude,(point-Edge(point,c,a)).sqrMagnitude));
        }
    }
    static List<Face> SupportFaces(GameObject apparatus,Vector3 wrist)
    {
        var faces=new List<Face>();
        foreach(var filter in apparatus.GetComponentsInChildren<MeshFilter>()){
            var renderer=filter.GetComponent<MeshRenderer>();
            var mesh=filter.sharedMesh;
            if(!renderer || !renderer.enabled || renderer.forceRenderingOff || !mesh || renderer.bounds.SqrDistance(wrist)>.09f)continue;
            using var array=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh);
            var data=array[0];
            using var verts=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
            data.GetVertices(verts);
            var world=new Vector3[verts.Length];
            for(int i=0;i<world.Length;i++)world[i]=filter.transform.TransformPoint(verts[i]);
            for(int sub=0;sub<data.subMeshCount;sub++){
                var part=data.GetSubMesh(sub);
                if(part.topology!=MeshTopology.Triangles)continue;
                using var indices=new NativeArray<int>(part.indexCount,Allocator.Temp);
                data.GetIndices(indices,sub);
                for(int k=0;k<indices.Length;k+=3){
                    var tri=new Face{a=world[indices[k]],b=world[indices[k+1]],c=world[indices[k+2]]};
                    tri.bounds=new Bounds(tri.a,Vector3.zero);tri.bounds.Encapsulate(tri.b);tri.bounds.Encapsulate(tri.c);
                    if(tri.bounds.SqrDistance(wrist)<.065f)faces.Add(tri);
                }
            }
        }
        if(faces.Count==0)throw new Exception("No rendered support triangles near "+wrist);
        return faces;
    }
    static void Contact(StreamWriter log,string actor,int mount,int frame,bool left,HumanoidModel model,GameObject apparatus)
    {
        var hand=model.Animator.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
        var faces=SupportFaces(apparatus,hand.position);
        float palm=1, fingers=1;int points=0,near=0;
        var inwardDistances=new List<float>();
        var proximal=left?HumanBodyBones.LeftThumbProximal:HumanBodyBones.RightThumbProximal;
        var digits=Enumerable.Range(0,5).Select(i=>model.Animator.GetBoneTransform((HumanBodyBones)((int)proximal+3*i))).ToArray();
        var pads=new[]{1f,1f,1f,1f,1f};
        var baked=new Mesh();
        foreach(var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>()){
            if(!skin.enabled || skin.forceRenderingOff || !skin.sharedMesh || skin.bounds.SqrDistance(hand.position)>.08f)continue;
            var bones=skin.bones;
            var mask=bones.Select(b=>b==hand?1:b && b.IsChildOf(hand)?2:0).ToArray();
            var digit=bones.Select(b=>Array.FindIndex(digits,d=>b && d && (d==b || b.IsChildOf(d)))).ToArray();
            if(!mask.Any(k=>k!=0))continue;
            var weights=skin.sharedMesh.boneWeights;
            skin.BakeMesh(baked);
            var vertices=baked.vertices;
            int sample=Array.FindIndex(weights,w=>mask[w.boneIndex0]!=0);
            if(sample<0)continue;
            var bind=skin.sharedMesh.bindposes;var rest=skin.sharedMesh.vertices[sample];
            var weight=weights[sample];
            Vector3 FromBone(int i)=>bones[i].TransformPoint(bind[i].MultiplyPoint3x4(rest));
            var actual=weight.weight0*FromBone(weight.boneIndex0)+weight.weight1*FromBone(weight.boneIndex1)
                +weight.weight2*FromBone(weight.boneIndex2)+weight.weight3*FromBone(weight.boneIndex3);
            var scaled=skin.localToWorldMatrix;
            var metres=Matrix4x4.TRS(skin.transform.position,skin.transform.rotation,Vector3.one);
            var world=(scaled.MultiplyPoint3x4(vertices[sample])-actual).sqrMagnitude <
                (metres.MultiplyPoint3x4(vertices[sample])-actual).sqrMagnitude ? scaled : metres;
            if(Vector3.Distance(world.MultiplyPoint3x4(vertices[sample]),actual)>.001f)throw new Exception("World skin calibration failed");
            for(int i=0;i<weights.Length;i++){
                int kind=mask[weights[i].boneIndex0]; if(kind==0)continue;
                var p=world.MultiplyPoint3x4(vertices[i]);float nearest=.04f;bool inside=false;
                foreach(var tri in faces){
                    if(tri.bounds.SqrDistance(p)>=nearest)continue;
                    float d=tri.SquaredDistance(p);
                    if(d>=nearest)continue;
                    nearest=d;
                    inside=Vector3.Dot(Vector3.Cross(tri.b-tri.a,tri.c-tri.a),p-tri.a)<0;
                }
                inwardDistances.Add(inside ? Mathf.Sqrt(nearest)*1000 : 0);
                if(kind==1)palm=Mathf.Min(palm,nearest);else fingers=Mathf.Min(fingers,nearest);
                int which=digit[weights[i].boneIndex0];
                if(which>=0)pads[which]=Mathf.Min(pads[which],nearest);
                points++;if(nearest<.000025f)near++;
            }
        }
        Object.Destroy(baked);
        if(points==0 || near==0 || palm>.0004f || fingers>.0004f)throw new Exception("No measured palm or finger contact on the rendered apparatus");
        var padDistances=string.Join(",",pads.Select(p=>(1000*Mathf.Sqrt(p)).ToString("F3",System.Globalization.CultureInfo.InvariantCulture)));
        inwardDistances.Sort();
        float inward95=inwardDistances[(int)(.95f*(points-1))];
        var joints=model.GetComponent<PerformerFingerRig>().joints;
        float Flex(int offset){var joint=joints[(left?0:15)+offset];return Quaternion.Angle(joint.open,joint.bone.localRotation);}
        log.WriteLine(FormattableString.Invariant($"{actor},{mount},{frame},{(left?"left":"right")},{Mathf.Sqrt(palm)*1000:F3},{Mathf.Sqrt(fingers)*1000:F3},{near},{points},{faces.Count},{padDistances},{inward95:F3},{Flex(6):F1},{Flex(7):F1},{Flex(8):F1}"));
    }
    static IEnumerator Record(string dir,bool pilot)
    {
        var wait=new WaitForEndOfFrame();
        var cam=GameObject.Find("Review Camera").GetComponent<Camera>();
        var target=new RenderTexture(Size,Size,24); var pixels=new Texture2D(Size,Size,TextureFormat.RGB24,false);
        cam.targetTexture=target;cam.orthographic=true;cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=new Color(.23f,.27f,.31f);
        var brain=cam.GetComponent<CinemachineBrain>()??cam.gameObject.AddComponent<CinemachineBrain>();
        brain.UpdateMethod=CinemachineBrain.UpdateMethods.ManualUpdate;
        brain.DefaultBlend=new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut,0);
        var shot=new GameObject("Review virtual camera").AddComponent<CinemachineCamera>();
        shot.Priority=10000;shot.Lens.ModeOverride=LensSettings.OverrideModes.Orthographic;
        shot.Lens.NearClipPlane=.02f;
        var palette=cam.gameObject.AddComponent<ScenePaletteDither>();
        var key=GameObject.Find("Review Light").GetComponent<Light>();
        key.transform.rotation=Quaternion.Euler(32,206,0);key.intensity=1.6f;
        var host=new GameObject("Review trapeze");
        var service=HumanCannonPoleSystem.Ensure(host);
        var pole=new GameObject("Review bar").AddComponent<HumanCannonPole>();
        pole.transform.position=new Vector3(16,2.6f,0);
        int index=service.Register(pole);
        var ropePrefab=Resources.Load<GameObject>("Prefabs/Objects/ETCs/TightropeArtKit/Prepared/TightropeCoursePrepared");
        var courseObject=Object.Instantiate(ropePrefab,new Vector3(38,2.6f,2),Quaternion.identity);
        var course=courseObject.GetComponentInChildren<TightropeCourse>();
        var hangs=course.GetComponent<TightropeHangSystem>()??course.gameObject.AddComponent<TightropeHangSystem>();
        var book=(TightropeHangBook)typeof(TightropeHangSystem).GetField("book",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hangs);
        var actorPrefab=Resources.Load<GameObject>("Prefabs/Characters/Players/Player");
        int oldRate=Time.captureFramerate;Time.captureFramerate=Rate;
        using var log=new StreamWriter(dir+"/frames.csv",false){AutoFlush=true};
        using var contact=new StreamWriter(dir+"/contacts.csv",false){AutoFlush=true};
        contact.WriteLine("actor,mount,frame,hand,palm_min_mm,finger_min_mm,within_5mm,glove_vertices,support_triangles,thumb_mm,index_mm,middle_mm,ring_mm,pinky_mm,inward_face_distance_p95_mm,middle_mcp_deg,middle_pip_deg,middle_dip_deg");
        log.WriteLine("actor,mount,frame,unityFrame,mask,motion,grip_x,grip_y,grip_z");
        int lightingId=Shader.PropertyToID("_CurtainCallCharacterLighting");
        float gameLighting=Shader.GetGlobalFloat(lightingId);
        try{
            Shader.SetGlobalFloat(lightingId,0); // The four review views set lighting on their cloned materials.
            for(int warm=0;warm<12;warm++)yield return wait;
            for(int a=0;a<(pilot?1:4);a++)for(int m=0;m<2;m++)
            {
                bool rope=m==1, loseLeft=(a+m)%2!=0;
                string take=dir+"/"+Actors[a]+"-"+(rope?"rope":"pole");
                Directory.CreateDirectory(take);
                var player=Object.Instantiate(actorPrefab);
                player.GetComponent<PlayerController>().enabled=false;
                player.GetComponent<PlayerBalance>().SetBalanceActive(false);
                player.GetComponent<PlayerMover>().Simulated=false;
                var slot=player.GetComponent<PlayerModelSlot>();
                slot.SetModel(AssetDatabase.LoadAssetAtPath<GameObject>(Candidates+Actors[a]+".prefab"));
                var model=slot.CurrentModel.GetComponent<HumanoidModel>();
                var condition=player.GetComponent<PlayerCondition>();
                var presentation=player.GetComponent<HumanoidPlayerPresentation>();
                var id=player.GetComponent<NetworkPlayer>().OwnerClientId;
                var clones=new Dictionary<Material,Material>();
                foreach(var skin in model.GetComponentsInChildren<Renderer>(true)){
                    var mats=skin.sharedMaterials;
                    for(int j=0;j<mats.Length;j++){
                        var original=mats[j];
                        if(!original||!original.HasProperty("_FixedToon"))continue;
                        if(!clones.TryGetValue(original,out var clone)){clone=new Material(original);clones.Add(original,clone);}
                        mats[j]=clone;
                    }
                    skin.sharedMaterials=mats;
                }
                if(clones.Count==0)throw new Exception("Performer has no style materials");
                Vector3 grip;
                // The studio has no network host. Feed the same pendulum step the host uses
                // into the occupied service seat so both the rider and rendered trapeze travel.
                var states=(Array)typeof(HumanCannonPoleSystem).GetField("states",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(service);
                var runtime=states.GetValue(index);
                var angleField=runtime.GetType().GetField("Angle");
                float poleAngle=8f, poleSpeed=0f;
                if(rope){
                    int lane=0;float distance=4;
                    var hang=book.Begin(id,lane,distance,60);
                    grip=hangs.GripPoint(hang);
                    player.transform.position=grip-Vector3.up*CurtainCall.Settings.GameSettings.Tightrope.Hang.HangDrop;
                }else{
                    if(!service.State(index).TryGrab(id,service.State(index).Revision,service.Clock,pole.HoldSeconds))throw new Exception("Pole occupied");
                    grip=pole.BarPosition(0);
                    player.transform.position=pole.HangingPosition(0);
                }
                Physics.SyncTransforms();
                for(int f=-24;f<Count;f++)
                {
                    if(!rope){
                        pole.Step(ref poleAngle,ref poleSpeed,0f,1f/Rate,CurtainCall.Settings.GameSettings.Base.Character.Gravity);
                        angleField.SetValue(runtime,poleAngle);
                        player.transform.position=service.HangingPosition(index,id);
                        grip=pole.BarPosition(poleAngle);
                    }
                    if(f==Cut)condition.LosePart(loseLeft?BodyPart.LeftArm:BodyPart.RightArm);
                    yield return wait;
                    if(f<0)continue;
                    if(!presentation.IsHanging)throw new Exception($"Lost support: {take}, frame {f}, {model.Motion}, book={book.Count}, course={course.IsGameplayActive}");
                    log.WriteLine(FormattableString.Invariant($"{Actors[a]},{m},{f},{Time.frameCount},{(int)condition.LostParts},{model.Motion},{grip.x:F5},{grip.y:F5},{grip.z:F5}"));
                    var anim=model.Animator;
                    Vector3 palm=anim.GetBoneTransform(loseLeft?HumanBodyBones.RightHand:HumanBodyBones.LeftHand).position;
                    Vector3 head=anim.GetBoneTransform(HumanBodyBones.Head).position;
                    // A quarter orbit follows the shoulder, with fixed lens and pose across the four outputs.
                    Vector3 view=Vector3.ProjectOnPlane(model.transform.forward,Vector3.up).normalized;
                    Vector3 angle=Quaternion.AngleAxis(Mathf.Lerp(-19,35,(float)f/(Count-1)),Vector3.up)*view+Vector3.up*.12f;
                    Frame(shot,brain,Vector3.Lerp(grip,head,.7f)-Vector3.up*.22f,angle,.72f);
                    for(int style=0;style<4;style++){
                        foreach(var mat in clones.Values)mat.SetFloat("_FixedToon",style<2?1:2);
                        palette.ApplyPalette=(style&1)!=0;
                        WriteImage(cam,target,pixels,$"{take}/{style}-{f:D2}.png");
                    }
                    if(f==Cut-1 || f==Cut+18){
                        var apparatus=rope?courseObject:pole.CommonVisual.Find("VisualBar").gameObject;
                        if(f<Cut || !loseLeft)Contact(contact,Actors[a],m,f,true,model,apparatus);
                        if(f<Cut || loseLeft)Contact(contact,Actors[a],m,f,false,model,apparatus);
                        foreach(var mat in clones.Values)mat.SetFloat("_FixedToon",1);
                        palette.ApplyPalette=false;
                        Frame(shot,brain,palm+Vector3.up*.045f,angle,.23f);
                        WriteImage(cam,target,pixels,$"{take}/hand-{f}.png");
                        Frame(shot,brain,palm+Vector3.up*.045f,Quaternion.AngleAxis(153,Vector3.up)*angle+Vector3.up*.22f,.22f);
                        WriteImage(cam,target,pixels,$"{take}/back-{f}.png");
                        var thumb=anim.GetBoneTransform(loseLeft?HumanBodyBones.RightThumbDistal:HumanBodyBones.LeftThumbDistal);
                        var middle=anim.GetBoneTransform(loseLeft?HumanBodyBones.RightMiddleProximal:HumanBodyBones.LeftMiddleProximal);
                        if(!presentation.TryGetHangContact(!loseLeft,out var station,out var shaft,out _))
                            throw new Exception("Missing grip geometry for thumb close-up");
                        var thumbSide=Mathf.Sign(Vector3.Dot(thumb.position-middle.position,shaft))*shaft;
                        var thumbNormal=Vector3.ProjectOnPlane(thumb.position-station,shaft).normalized;
                        Frame(shot,brain,Vector3.Lerp(palm,thumb.position,.75f),thumbNormal+.6f*thumbSide,.15f);
                        WriteImage(cam,target,pixels,$"{take}/thumb-{f}.png");
                        Frame(shot,brain,(grip+head)*.5f-Vector3.up*.10f,Quaternion.AngleAxis(68,Vector3.up)*angle,.49f);
                        WriteImage(cam,target,pixels,$"{take}/side-{f}.png");
                    }
                }
                if(rope)book.Clear();else service.State(index).Reset();
                model.ClearPieces();Object.Destroy(player);yield return wait;
                foreach(var mat in clones.Values)Object.Destroy(mat);
                if(rope){
                    palette.ApplyPalette=false;
                    var raised=RaisedSleeve(Actors[a],dir,shot,brain,cam,target,pixels);
                    while(raised.MoveNext())yield return raised.Current;
                }
            }
        }finally{ Shader.SetGlobalFloat(lightingId,gameLighting);Time.captureFramerate=oldRate;cam.targetTexture=null;target.Release();Object.Destroy(target);Object.Destroy(pixels); }
    }
}

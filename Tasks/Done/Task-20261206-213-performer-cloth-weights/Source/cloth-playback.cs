using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using CurtainCall.CharacterArt;
using CurtainCall.Player;
using Object = UnityEngine.Object;

// Run in Play Mode using Unity Pipeline run_script, on the current player's actual catalog and controller.
public static class ClothPlayback
{
    const string TaskName = "Task-20261206-213-performer-cloth-weights";
    static string Folder => Directory.Exists("Tasks/Active/"+TaskName) ? "Tasks/Active/"+TaskName : "Tasks/Done/"+TaskName;
    const int Layer = 30;
    static readonly Vector3 Stage = new Vector3(42,80,54);
    class Surface
    {
        public SkinnedMeshRenderer skin;
        public Vector3[] rest,live;
        public BoneWeight[] weights;
        public Transform[] bones;
        public Matrix4x4[] bind, matrices;
        public (int a,int b,float length)[] edges;
        public Surface(SkinnedMeshRenderer r)
        {
            skin=r; var m=r.sharedMesh; rest=m.vertices; live=new Vector3[rest.Length]; weights=m.boneWeights;
            bones=r.bones;bind=m.bindposes;matrices=new Matrix4x4[bind.Length];
            var pairs=new HashSet<(int,int)>();var tris=m.triangles;
            for(int i=0;i<tris.Length;i+=3)for(int j=0;j<3;j++){
                int a=tris[i+j],b=tris[i+(j+1)%3];pairs.Add((Math.Min(a,b),Math.Max(a,b)));}
            edges=pairs.Select(p=>(p.Item1,p.Item2,(r.transform.TransformVector(rest[p.Item1]-rest[p.Item2])).magnitude)).ToArray();
        }
        public void Sample()
        {
            for(int j=0;j<bind.Length;j++)matrices[j]=bones[j].localToWorldMatrix*bind[j];
            for(int i=0;i<rest.Length;i++){
                var w=weights[i];var p=rest[i];
                var v=matrices[w.boneIndex0].MultiplyPoint3x4(p)*w.weight0;
                if(w.weight1>0)v+=matrices[w.boneIndex1].MultiplyPoint3x4(p)*w.weight1;
                if(w.weight2>0)v+=matrices[w.boneIndex2].MultiplyPoint3x4(p)*w.weight2;
                if(w.weight3>0)v+=matrices[w.boneIndex3].MultiplyPoint3x4(p)*w.weight3;
                live[i]=v;
            }
        }
    }
    class Actor
    {
        public GameObject player;
        public PerformerWardrobe wardrobe;
        public Animator anim;
        public Surface[] parts;
        public List<(Surface a,int i,Surface b,int j)> seams=new List<(Surface,int,Surface,int)>();
        public float stretch,gap,ratio;
        public string worstPart;public int worstA,worstB;
        public Actor(int h)
        {
            player=Object.Instantiate(Resources.Load<GameObject>("Prefabs/Characters/Players/Player"),Stage+Vector3.right*(1.5f-h)*1.16f,Quaternion.identity);
            var slot=player.GetComponent<PlayerModelSlot>();
            foreach(var b in player.GetComponents<MonoBehaviour>())if(b!=slot)b.enabled=false;
            var rb=player.GetComponent<Rigidbody>();if(rb)rb.isKinematic=true;
            var cat=PlayerAppearanceCatalog.Current;var d=cat.DefaultFor(h);
            if(slot.CurrentPrefab!=cat.PrefabFor(d.model,d.outfit)){slot.CurrentModel.SetActive(false);slot.SetModel(cat.PrefabFor(d.model,d.outfit));}
            wardrobe=slot.CurrentModel.GetComponent<PerformerWardrobe>();wardrobe.SetSurface(d.outfit,true);
            foreach(var tr in wardrobe.GetComponentsInChildren<Transform>(true))tr.gameObject.layer=Layer;
            anim=wardrobe.model.Animator;anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            anim.applyRootMotion=false;anim.SetFloat(HumanoidModel.LocomotionRateParameter,1);anim.speed=0;
            parts=new[]{(SkinnedMeshRenderer)wardrobe.torso}.Concat(wardrobe.segments).Concat(wardrobe.ends).ToArray().Select(r=>new Surface(r)).ToArray();
            var lookup=new Dictionary<Vector3Int,(Surface s,int i)>();
            foreach(var s in parts)for(int i=0;i<s.rest.Length;i++){
                var p=s.skin.transform.TransformPoint(s.rest[i])-player.transform.position;
                var key=Vector3Int.RoundToInt(p*100000);
                if(lookup.TryGetValue(key,out var v))seams.Add((v.s,v.i,s,i));else lookup[key]=(s,i);
            }
        }
        public void Measure()
        {
            foreach(var s in parts)if(s.skin.enabled){
                s.Sample();
                foreach(var e in s.edges){
                    float len=(s.live[e.a]-s.live[e.b]).magnitude;
                    if(float.IsNaN(len)||float.IsInfinity(len))throw new Exception("Invalid vertex");
                    if(len-e.length>stretch){stretch=len-e.length;worstPart=s.skin.name;worstA=e.a;worstB=e.b;}
                    if(e.length>.006f)ratio=Math.Max(ratio,len/e.length);
                }
            }
            foreach(var e in seams)if(e.a.skin.enabled&&e.b.skin.enabled)
                gap=Math.Max(gap,(e.a.live[e.i]-e.b.live[e.j]).magnitude);
        }
    }
    public static object Before()=>Start("before");
    public static object After()=>Start("after");
    public static object Preview()=>Start("preview");
    static object Start(string pass){
        if(!Application.isPlaying)throw new Exception("Enter Play Mode first");
        var actors=Enumerable.Range(0,4).Select(h=>new Actor(h)).ToArray();
        actors[0].wardrobe.StartCoroutine(Run(pass,actors));return pass;
    }
    static IEnumerator Run(string pass,Actor[] actors)
    {
        string output=Path.Combine(Folder,"Evidence",char.ToUpperInvariant(pass[0])+pass.Substring(1));
        Directory.CreateDirectory(output);
        string marker=Path.Combine(output,"complete.txt");
        if(File.Exists(marker))File.Delete(marker);
        var holder=new GameObject("Cloth check lighting");
        var light=holder.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.cullingMask=1<<Layer;
        light.transform.rotation=Quaternion.LookRotation(new Vector3(.45f,-.6f,-1));
        var camera=new GameObject("Cloth check camera").AddComponent<Camera>();camera.enabled=false;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.19f,.21f,.24f);camera.orthographic=true;camera.cullingMask=1<<Layer;
        var target=RenderTexture.GetTemporary(960,528,24);camera.targetTexture=target;
        var texture=new Texture2D(960,528,TextureFormat.RGB24,false);
        var ambient=RenderSettings.ambientLight;var mode=RenderSettings.ambientMode;
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.gray;
        var rows=new List<string>{"layer,state,clip,body,samples,maxEdgeExtensionMM,maxEdgeRatio,seamMM,worstMesh,vertexA,vertexB"};
        bool asyncShaders=UnityEditor.ShaderUtil.allowAsyncCompilation;
        UnityEditor.ShaderUtil.allowAsyncCompilation=false;
        void Capture(string file,Vector3 dir){
            var center=Stage+Vector3.up*.95f;camera.orthographicSize=1.34f;
            camera.transform.position=center+dir.normalized*8;camera.transform.LookAt(center);camera.Render();
            var old=RenderTexture.active;RenderTexture.active=target;texture.ReadPixels(new Rect(0,0,960,528),0,0);texture.Apply();RenderTexture.active=old;
            File.WriteAllBytes(Path.Combine(output,file.ToLowerInvariant().Replace('_','-')+".jpg"),texture.EncodeToJPG(91));
        }
        try{
            var overrideController=actors[0].anim.runtimeAnimatorController as AnimatorOverrideController;
            var controller=(AnimatorController)(overrideController ? overrideController.runtimeAnimatorController : actors[0].anim.runtimeAnimatorController);
            if(pass=="preview"){
                var path="Assets/_ThirdParty/Kevin Iglesias/Human Animations/Animations/Male/Movement/Jump/HumanM@Jump01.fbx";
                var testClip=UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().First(c=>!c.name.StartsWith("__preview"));
                foreach(var ac in actors){var test=new AnimatorOverrideController(controller);test["JumpLoop"]=testClip;ac.anim.runtimeAnimatorController=test;}
                for(int f=0;f<=46;f+=2){
                    foreach(var ac in actors){ac.anim.Play("JumpLoop",0,f/46f);ac.anim.Update(0);}
                    yield return new WaitForEndOfFrame();
                    Capture("sample-"+f,Vector3.forward);
                    if(f==22){
                        foreach(var ac in actors)ac.wardrobe.SetSurface(-1,true);
                        Capture("albedo",Vector3.forward);
                        foreach(var ac in actors)ac.wardrobe.SetSurface(PlayerAppearanceCatalog.Current.DefaultFor((int)ac.wardrobe.body).outfit,true);
                        Capture("outfit",Vector3.forward);
                    }
                }
                yield break;
            }
            yield return null;
            for(int layer=0;layer<controller.layers.Length;layer++)foreach(var child in controller.layers[layer].stateMachine.states){
                var state=child.state;var clip=state.motion as AnimationClip;
                if(overrideController && clip)clip=overrideController[clip] ?? clip;
                if(!clip)throw new Exception("Unhandled motion "+state.name);
                if(pass=="before" && !new[]{"JumpStart","JumpLoop","JumpLand","Run","Crawl","Hanging"}.Contains(state.name))continue;
                int cut=state.name.Contains("_Cut") ? state.name.Last()-'0' : 0;
                int count=Math.Max(9,(int)Math.Ceiling(clip.length*15));
                foreach(var ac in actors){
                    var a=ac.anim;ac.wardrobe.ApplyLoss(PlayerCondition.PartsForLostCount(cut));ac.stretch=ac.gap=ac.ratio=0;ac.worstPart="";
                    for(int k=1;k<a.layerCount;k++)a.SetLayerWeight(k,k==layer?1:0);
                    if(layer!=0)a.Play("Walk",0,0);
                    a.Play(state.name,layer,0);a.Update(0);
                }
                for(int frame=0;frame<=count;frame++){
                    foreach(var ac in actors){
                        var a=ac.anim;if(frame>0){a.speed=1;a.Update(clip.length*.999f/(count*state.speed));a.speed=0;}
                        if(a.GetCurrentAnimatorStateInfo(layer).shortNameHash!=Animator.StringToHash(state.name))throw new Exception("Wrong state: "+state.name);
                        ac.Measure();
                    }
                    if(frame==count/2){
                        yield return new WaitForEndOfFrame();
                        Capture(layer+"-"+state.name,Vector3.forward);
                        if(state.name.StartsWith("Jump"))Capture(layer+"-"+state.name+"-back",Vector3.back);
                        if(pass=="after" && state.name=="JumpLoop"){
                            Capture("jump-three-quarter",new Vector3(.46f,.08f,1));
                            foreach(var ac in actors)ac.wardrobe.SetSurface(-1,true);
                            Capture("original-dye",Vector3.forward);
                            for(int option=0;option<4;option++){
                                foreach(var ac in actors)ac.wardrobe.SetSurface(option,true);
                                Capture("palette-"+option,Vector3.forward);
                            }
                            foreach(var ac in actors)ac.wardrobe.SetSurface(PlayerAppearanceCatalog.Current.DefaultFor((int)ac.wardrobe.body).outfit,true);
                        }
                    }
                }
                for(int i=0;i<4;i++){
                    var ac=actors[i];var info=ac.anim.GetCurrentAnimatorStateInfo(layer);
                    if(info.normalizedTime<.97f)throw new Exception($"Incomplete playback {state.name} {info.normalizedTime}");
                    rows.Add(FormattableString.Invariant($"{layer},{state.name},{clip.name},{i},{count+1},{ac.stretch*1000:F3},{ac.ratio:F3},{ac.gap*1000:F4},{ac.worstPart},{ac.worstA},{ac.worstB}"));
                }
                File.WriteAllLines(Path.Combine(output,"poses.csv"),rows);yield return null;
            }
            foreach(var ac in actors){
                ac.wardrobe.ApplyLoss(BodyPart.None);for(int k=1;k<ac.anim.layerCount;k++)ac.anim.SetLayerWeight(k,0);
                ac.anim.Play("Idle",0,0);ac.anim.Update(0);
            }
            var jumps=new List<string>{"target,step,body,edgeMM,seamMM"};
            foreach(string motion in new[]{"JumpStart","JumpLoop","JumpLand","Idle"}){
                foreach(var ac in actors){ac.wardrobe.model.Play(motion);ac.anim.speed=0;}
                for(int f=0;f<12;f++){
                    foreach(var ac in actors){ac.stretch=ac.gap=0;ac.anim.speed=1;ac.anim.Update(1f/60);ac.anim.speed=0;ac.Measure();
                        jumps.Add(FormattableString.Invariant($"{motion},{f},{ac.wardrobe.body},{ac.stretch*1000:F3},{ac.gap*1000:F4}"));}
                    if(f==7 || f==11){yield return new WaitForEndOfFrame();Capture("blend-"+motion+"-"+f,Vector3.forward);}
                }
            }
            File.WriteAllLines(Path.Combine(output,"jump-transitions.csv"),jumps);
            File.WriteAllText(marker,(rows.Count-1)+" state/body runs");
        }
        finally{
            UnityEditor.ShaderUtil.allowAsyncCompilation=asyncShaders;
            camera.targetTexture=null;Object.DestroyImmediate(camera.gameObject);RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(texture);Object.DestroyImmediate(holder);
            RenderSettings.ambientLight=ambient;RenderSettings.ambientMode=mode;
            foreach(var ac in actors)Object.Destroy(ac.player);
        }
    }
}


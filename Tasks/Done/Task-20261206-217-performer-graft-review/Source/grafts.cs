using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using CurtainCall.CharacterArt;
using UnityEngine;
using Object=UnityEngine.Object;

public static class GraftReview
{
    const string Task="Task-20261206-217-performer-graft-review";
    static string Dir=>Path.Combine(Directory.Exists("Tasks/Active/"+Task)?"Tasks/Active":"Tasks/Done",Task,"Evidence");
    static readonly string[] States={"RopeHang","CannonRise","FlightApex","PanicFall","FlightLand"};
    // The studio uses arm-first UI slots. The game wardrobe serializes legs first.
    static int UiPart(int p)=>(p+2)%4;
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    struct Endpoint {public int stitch,other;public bool host;}
    sealed class Seam
    {
        public SkinnedMeshRenderer segment,host;
        public Endpoint[] endpoints;
        public Vector3 center;
        public float max;
        readonly List<Vector3> segmentPose=new List<Vector3>(),hostPose=new List<Vector3>();
        static Vector3[] Rest(SkinnedMeshRenderer r)=>r.sharedMesh.vertices.Select(p=>r.transform.TransformPoint(p)).ToArray();
        static int Nearest(Vector3 source,Vector3[] pts,int[] ids)
        {
            int k=0;float best=float.MaxValue;
            foreach(int i in ids){float dist=(source-pts[i]).sqrMagnitude;if(dist<best){best=dist;k=i;}}
            return k;
        }
        public Seam(PerformerWardrobe w,int p)
        {
            segment=w.segments[p];host=w.sleeves[p].enabled?w.sleeves[p]:(SkinnedMeshRenderer)w.torso;
            var mesh=segment.sharedMesh;int seam=Array.FindIndex(segment.sharedMaterials,m=>m.name=="Stitch");
            Require(seam>=0 && segment.enabled,"Missing visible graft rim "+mesh.name);
            var stitch=mesh.GetTriangles(seam).Distinct().ToArray();
            var donorIndices=Enumerable.Range(0,mesh.subMeshCount).Where(i=>i!=seam).SelectMany(i=>mesh.GetTriangles(i)).Distinct().ToArray();
            var a=Rest(segment);var b=Rest(host);var hostIndices=Enumerable.Range(0,b.Length).ToArray();
            endpoints=stitch.Select(j=>{
                int x=Nearest(a[j],b,hostIndices),y=Nearest(a[j],a,donorIndices);
                bool useHost=(b[x]-a[j]).sqrMagnitude<(a[y]-a[j]).sqrMagnitude;
                return new Endpoint{stitch=j,host=useHost,other=useHost?x:y};
            }).ToArray();
            Require(endpoints.Any(e=>e.host) && endpoints.Any(e=>!e.host),"Missing one side "+mesh.name);
        }
        public void Sample(Mesh scratch)
        {
            segment.BakeMesh(scratch,false);scratch.GetVertices(segmentPose);
            host.BakeMesh(scratch,false);scratch.GetVertices(hostPose);
            var a=segment.transform.localToWorldMatrix;var b=host.transform.localToWorldMatrix;
            center=Vector3.zero;
            foreach(var e in endpoints)
            {
                var point=a.MultiplyPoint3x4(segmentPose[e.stitch]);center+=point;
                var target=e.host?b.MultiplyPoint3x4(hostPose[e.other]):a.MultiplyPoint3x4(segmentPose[e.other]);
                max=Mathf.Max(max,Vector3.Distance(point,target));
            }
            center/=endpoints.Length;
        }
        public void Mark(Texture2D tex,Camera camera)
        {
            var pixels=tex.GetPixels32();
            foreach(var e in endpoints)
            {
                var position=segment.transform.TransformPoint(segmentPose[e.stitch]);
                var vp=camera.WorldToViewportPoint(position);
                int x=Mathf.RoundToInt(vp.x*tex.width),y=Mathf.RoundToInt(vp.y*tex.height);
                for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
                {
                    int ix=x+dx,iy=y+dy;
                    if(ix>=0 && ix<tex.width && iy>=0 && iy<tex.height)pixels[iy*tex.width+ix]=new Color32(50,242,183,255);
                }
            }
            tex.SetPixels32(pixels);tex.Apply();
        }
    }
    public static object Run()
    {
        var s=Object.FindFirstObjectByType<PerformerAnimationStudio>();
        Require(Application.isPlaying && s,"Open the studio in Play mode");
        s.StartCoroutine(Check(s));return true;
    }
    static IEnumerator Check(PerformerAnimationStudio s)
    {
        var csv=new List<string>{"host,donor,limb,distal,state,frames,endpoints,maxGapMM"};
        var shots=new List<string>{"host,donor,limb,distal,state,phase,focusX,focusY,cropHalfHeight,visibleRimPixels"};
        var end=new WaitForEndOfFrame();var scratch=new Mesh();
        var camera=new GameObject("Graft close-up camera").AddComponent<Camera>();camera.CopyFrom(s.studioCamera);camera.enabled=false;
        camera.rect=new Rect(0,0,1,1);camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.17f,.19f,.21f);
        var rt=RenderTexture.GetTemporary(480,440,24);camera.targetTexture=rt;var tex=new Texture2D(480,440,TextureFormat.RGB24,false);
        void Shot(string name,Vector3 center,Vector3 eye,float radius)
        {
            camera.orthographicSize=radius;camera.transform.position=center+eye.normalized*4;camera.transform.LookAt(center);
            camera.Render();var last=RenderTexture.active;
            try{RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,480,440),0,0);tex.Apply();if(name!=null)File.WriteAllBytes(Path.Combine(Dir,name+".jpg"),tex.EncodeToJPG(95));}
            finally{RenderTexture.active=last;}
        }
        int Index(string state)=>Array.FindIndex(s.motions,m=>m.name==state && m.layer==0);
        float worst=0;
        try
        {
            s.SelectActor(-1);s.ChooseMotion(Index("RopeHang"));s.Seek(.62f);
            var masks=s.actors.Select(a=>a.mask).ToArray();s.SetMasksWorn(false);
            Require(s.actors.All(w=>w.humanHead.enabled && w.masks.All(m=>!m.enabled)),"Bare head and hair");
            s.SetMasksWorn(true);Require(masks.SequenceEqual(s.actors.Select(a=>a.mask)),"Restore individual masks");
            s.SelectActor(1);s.Wear(PerformerMask.Pup);s.SetMasksWorn(false);s.SetMasksWorn(true);
            Require(s.actors[1].mask==PerformerMask.Pup && s.actors[1].masks[3].enabled,"Selected non-native mask");
            s.SelectActor(-1);
            var combos=new HashSet<string>();
            for(int n=0;n<15;n++)
            {
                var last=s.actors.SelectMany(w=>w.segments.Select(r=>r.sharedMesh.name)).ToArray();s.ShuffleLimbs();
                foreach(var w in s.actors)for(int p=0;p<4;p++)
                {
                    var mesh=w.segments[p].sharedMesh.name;var bits=mesh.Substring(5).Split('_');
                    Require(int.Parse(bits[2])!=(int)w.body && mesh!=last[4*(int)w.body+p],"Shuffle picked host or previous");
                    combos.Add((int)w.body+"_"+mesh);
                }
            }
            var others=s.actors.Select(w=>string.Join(",",w.segments.Select(r=>r.sharedMesh.name))).ToArray();
            s.SelectActor(2);s.ShuffleLimbs();
            for(int i=0;i<4;i++)if(i!=2)Require(others[i]==string.Join(",",s.actors[i].segments.Select(r=>r.sharedMesh.name)),"Solo bleed");
            File.WriteAllText(Path.Combine(Dir,"shuffle.txt"),"15 group shuffles and one solo shuffle. Verified donor exclusion, reroll, selection, bare head and previous mask restoration. Distinct host/part/depth/donor combinations seen: "+combos.Count);
            for(int h=0;h<4;h++)
            {
                s.SelectActor(h);var w=s.actors[h];
                // Validate all three foreign donors and both joint depths on both sides.
                foreach(int donor in Enumerable.Range(0,4).Where(x=>x!=h))
                for(int d=0;d<2;d++)
                {
                    for(int p=0;p<4;p++)s.FitLimb(UiPart(p),donor,d);
                    var seams=Enumerable.Range(0,4).Select(p=>new Seam(w,p)).ToArray();
                    foreach(string state in States)
                    {
                        s.ChooseMotion(Index(state));
                        var clip=w.model.Animator.GetCurrentAnimatorClipInfo(0).First().clip;
                        int intervals=Math.Max(1,Mathf.CeilToInt(clip.length*clip.frameRate));
                        foreach(var seam in seams)seam.max=0;
                        for(int f=0;f<=intervals;f++)
                        {
                            s.Seek(Mathf.Min(.99999f,f/(float)intervals));
                            foreach(var seam in seams)seam.Sample(scratch);
                            if(f%32==31)yield return null;
                        }
                        for(int p=0;p<4;p++)
                        {
                            var seam=seams[p];worst=Mathf.Max(worst,seam.max);
                            csv.Add(FormattableString.Invariant($"{h},{donor},{p},{d},{state},{intervals+1},{seam.endpoints.Length},{seam.max*1000:F6}"));
                        }
                    }
                    File.WriteAllLines(Path.Combine(Dir,"seams.csv"),csv);yield return null;
                }
            }
            s.SelectActor(-1);s.ShuffleLimbs();
            var live=s.actors.SelectMany(w=>Enumerable.Range(0,4).Select(p=>new Seam(w,p))).ToArray();
            var playback=new List<string>{"state,renderedFrames,maximumGapMM"};
            foreach(string state in new[]{"RopeHang","CannonRise","FlightApex"})
            {
                int id=Index(state);
                s.ChooseMotion(id);s.ConfigurePlayback(false,false,1);
                foreach(var seam in live)seam.max=0;
                float start=Time.realtimeSinceStartup;int frames=0;bool moved=false;
                do
                {
                    yield return end;
                    moved|=s.Phase(0)>.01f;
                    foreach(var seam in live)seam.Sample(scratch);
                    frames++;
                } while(Time.realtimeSinceStartup-start<s.motions[id].seconds || frames<4);
                Require(moved && s.actors.All(w=>w.model.Animator.GetCurrentAnimatorStateInfo(0).IsName(state)),"Live playback "+state);
                float gap=live.Max(seam=>seam.max);worst=Mathf.Max(worst,gap);
                playback.Add(FormattableString.Invariant($"{state},{frames},{gap*1000:F6}"));
            }
            File.WriteAllLines(Path.Combine(Dir,"live.csv"),playback);
            for(int h=0;h<4;h++)
            {
                s.SelectActor(h);var w=s.actors[h];
                int p=new[]{2,3,0,1}[h];int depth=new[]{0,1,0,1}[h];
                for(int attempt=0;attempt<40 && w.sleeves[p].enabled!=(depth==1);attempt++)s.ShuffleLimbs();
                Require(w.sleeves[p].enabled==(depth==1),"Representative joint depth");
                string name=h<2?"RopeHang":h==2?"CannonRise":"FlightApex";
                float phase=h<2?.58f:.43f;s.ChooseMotion(Index(name));s.Seek(phase);yield return end;
                var seam=new Seam(w,p);seam.Sample(scratch);
                var a=w.model.Animator;
                var left=a.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
                var right=a.GetBoneTransform(HumanBodyBones.RightUpperArm).position;
                var side=(p%2==0?left-right:right-left).normalized;
                var direction=Vector3.forward;float radius=depth==1?.14f:.185f;
                int stitch=Array.FindIndex(seam.segment.sharedMaterials,m=>m.name=="Stitch");
                var original=new MaterialPropertyBlock();seam.segment.GetPropertyBlock(original,stitch);
                var marked=new MaterialPropertyBlock();seam.segment.GetPropertyBlock(marked);
                marked.SetColor("_ClothColor",new Color(.035f,2.6f,.48f));
                var occluders=w.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r=>r.enabled && !r.forceRenderingOff && r!=seam.segment && r!=seam.host).ToArray();
                var legAxis=(a.GetBoneTransform(p%2==0?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg).position-
                    a.GetBoneTransform(p%2==0?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg).position).normalized;
                var across=Vector3.Cross(legAxis,side).normalized;
                float bestScore=-1;int pixels=0;
                try
                {
                    foreach(var eye in new[]{side*.9f+Vector3.forward,side-.5f*Vector3.forward,side+.6f*Vector3.up,
                        side+Vector3.forward-Vector3.up*.55f,Vector3.forward+side*.28f,side-Vector3.up*.65f,
                        side*.45f+Vector3.back,Vector3.back+side*.25f+Vector3.up*.65f,side*.4f+Vector3.back-Vector3.up*.55f,
                        Vector3.up*.8f-side*.2f+Vector3.forward,side*.2f-Vector3.up*.95f+Vector3.forward*.45f,
                        side,side*.75f+across,side*.75f-across,across,-across,side*.25f-across})
                    {
                        if(p<2 && Mathf.Abs(Vector3.Dot(legAxis,eye.normalized))>.72f)continue;
                        Shot(null,seam.center,eye,radius);var plain=tex.GetPixels32();
                        seam.segment.SetPropertyBlock(marked,stitch);Shot(null,seam.center,eye,radius);var markedPixels=tex.GetPixels32();
                        seam.segment.SetPropertyBlock(original.isEmpty?null:original,stitch);
                        foreach(var other in occluders)other.forceRenderingOff=true;
                        Shot(null,seam.center,eye,radius);var isolated=tex.GetPixels32();
                        foreach(var other in occluders)other.forceRenderingOff=false;
                        int count=0,covered=0;
                        for(int y=90;y<350;y++)for(int x=90;x<390;x++){
                            int k=y*480+x;
                            if(markedPixels[k].g-plain[k].g>24)count++;
                            if(Math.Abs(isolated[k].r-plain[k].r)+Math.Abs(isolated[k].g-plain[k].g)+Math.Abs(isolated[k].b-plain[k].b)>32)covered++;
                        }
                        float score=(count+1)/(1+covered*.01f);
                        if(score>bestScore){bestScore=score;pixels=count;direction=eye.normalized;}
                    }
                    if(pixels<=15)direction=(side+Vector3.forward).normalized;
                }
                finally{foreach(var other in occluders)other.forceRenderingOff=false;seam.segment.SetPropertyBlock(original.isEmpty?null:original,stitch);}
                Shot("joint-"+h,seam.center,direction,radius);
                seam.Mark(tex,camera);File.WriteAllBytes(Path.Combine(Dir,"rim-"+h+".jpg"),tex.EncodeToJPG(95));
                // Bound the displayed body in camera space to keep hands, feet and ears in context.
                var verts=new List<Vector3>();var rot=Quaternion.LookRotation(-direction,Vector3.up);
                Bounds bounds=new Bounds();bool any=false;
                foreach(var renderer in w.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r=>r.enabled && !r.forceRenderingOff))
                {
                    renderer.BakeMesh(scratch,false);scratch.GetVertices(verts);
                    foreach(var v in verts){var pt=Quaternion.Inverse(rot)*renderer.transform.TransformPoint(v);if(!any){bounds=new Bounds(pt,Vector3.zero);any=true;}else bounds.Encapsulate(pt);}
                }
                Shot("pose-"+h,rot*bounds.center,direction,Mathf.Max(bounds.extents.y,bounds.extents.x*440/480)*1.09f);
                var bits=w.segments[p].sharedMesh.name.Substring(5).Split('_');
                var focus=camera.WorldToViewportPoint(seam.center);
                shots.Add(FormattableString.Invariant($"{h},{bits[2]},{p},{bits[1]},{name},{phase},{focus.x},{1-focus.y},{radius/camera.orthographicSize/2},{pixels}"));
            }
            File.WriteAllLines(Path.Combine(Dir,"photos.csv"),shots);
            Require(worst<=.001f,"Stitch separation exceeded 1 mm: "+worst*1000);
            File.WriteAllText(Path.Combine(Dir,"graft-result.txt"),FormattableString.Invariant($"PASS. {csv.Count-1} graft/state checks. Largest endpoint separation {worst*1000:F6} mm."));
        }
        finally{s.SelectActor(-1);camera.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Object.Destroy(scratch);Object.Destroy(tex);Object.Destroy(camera.gameObject);}
    }
}

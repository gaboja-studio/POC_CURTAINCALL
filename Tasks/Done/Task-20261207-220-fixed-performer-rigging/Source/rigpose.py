"""Author rest-returning actions and verify the saved rig against evaluated mesh vertices."""
import json
import hashlib
import math
import struct
import zlib
import bpy
import numpy as np
from mathutils import Quaternion,Vector
from righands import DIGITS
P="mixamorig:"
SIDES=("Left","Right")
ACTIONS=("FingerCurl","HeadNeck","ShoulderRaise","ElbowFlex","KneeFlex")

def rotation(rig,name,axis,degrees):
    pb=rig.pose.bones[P+name]
    local=pb.bone.matrix_local.to_quaternion().inverted() @ Vector(axis)
    pb.rotation_quaternion=Quaternion(local.normalized(),math.radians(degrees))
    return pb

def pose(rig,kind,only=None):
    changed=[]
    if kind=="HeadNeck":
        changed.append(rotation(rig,"Neck",(0,0,1),15))
        changed.append(rotation(rig,"Head",(.25,0,1),25))
    for side,sgn in zip(SIDES,[1,-1]):
        if kind in ("ElbowFlex","KneeFlex"):
            elbow=kind=="ElbowFlex"
            label=side+("ForeArm" if elbow else "Leg")
            b=rig.data.bones[P+label]
            toward=(0,-1,0) if elbow else (0,1,0)
            axis=(b.tail_local-b.head_local).cross(Vector(toward))
            changed.append(rotation(rig,label,axis,95 if elbow else 90))
        if kind=="ShoulderRaise":
            changed.append(rotation(rig,side+"Shoulder",(0,-sgn,0),18))
            changed.append(rotation(rig,side+"Arm",(0,-sgn,0),83))
        if kind=="FingerCurl":
            for digit in DIGITS:
                if only and only!=(side,digit):continue
                for j,angle in enumerate((38,48,30),1):
                    name=side+"Hand"+digit+str(j)
                    b=rig.data.bones[P+name]
                    toward=(-sgn*.75,-.72,.15) if digit=="Thumb" else (0,-1,0)
                    axis=(b.tail_local-b.head_local).cross(Vector(toward)).normalized()
                    changed.append(rotation(rig,name,axis,angle))
    return changed

def reset(rig):
    for pb in rig.pose.bones:pb.rotation_quaternion=(1,0,0,0)
    bpy.context.view_layer.update()

def make_samples(rig):
    rig.animation_data_create()
    for kind in ACTIONS:
        action=bpy.data.actions.new("QA_"+kind)
        action.use_fake_user=True
        rig.animation_data.action=action
        changed=pose(rig,kind)
        for pb in changed:
            pb.keyframe_insert(data_path="rotation_quaternion",frame=13)
            pb.rotation_quaternion=(1,0,0,0)
            for frame in (1,25):pb.keyframe_insert(data_path="rotation_quaternion",frame=frame)
        rig.animation_data.action=None
        reset(rig)
    bpy.context.scene.frame_start=1
    bpy.context.scene.frame_end=25
    for o in bpy.context.selected_objects:o.select_set(False)
    rig.select_set(True)
    bpy.context.view_layer.objects.active=rig

def meshes_at(meshes):
    graph=bpy.context.evaluated_depsgraph_get()
    arrays=[]
    for o in meshes:
        ev=o.evaluated_get(graph)
        data=np.empty(len(ev.data.vertices)*3,dtype=np.float32)
        ev.data.vertices.foreach_get("co",data)
        arrays.append(data.reshape(-1,3))
    return np.concatenate(arrays)

def surface_sweep(meshes,rest):
    triangles=[]
    offset=0
    for o in meshes:
        o.data.calc_loop_triangles()
        triangles.extend(np.array(t.vertices)+offset for t in o.data.loop_triangles)
        offset+=len(o.data.vertices)
    ids=np.array(triangles)
    a,b,c=rest[ids].transpose(1,0,2)
    norm=lambda p:np.linalg.norm(p,axis=1)
    length=norm(b-a)
    tangent=(b-a)/np.maximum(length[:,None],1.e-10)
    u=np.sum((c-a)*tangent,axis=1)
    v=norm(c-a-u[:,None]*tangent)
    valid=(length>1.e-6)&(v>1.e-6)
    ids,length,u,v=ids[valid],length[valid],u[valid],v[valid]
    area=length*v
    def measure(pos):
        a,b,c=pos[ids].transpose(1,0,2)
        dx=(b-a)/length[:,None]
        dy=(c-a-u[:,None]*dx)/v[:,None]
        l=np.sum(dx*dx,axis=1);r=np.sum(dy*dy,axis=1);dot=np.sum(dx*dy,axis=1)
        delta=np.sqrt((l-r)**2+4*dot**2)
        def quantile(val,t):
            order=np.argsort(val);acc=np.cumsum(area[order])
            return float(val[order[np.searchsorted(acc,t*acc[-1])]])
        return quantile(np.sqrt(np.maximum((l+r+delta)*.5,0)),.99),quantile(np.sqrt(np.maximum((l+r-delta)*.5,0)),.01)
    return measure

def contact_sheet(folder,meshes,views,centers,extents,directions,filename):
    """Orthographic texture preview of the evaluated triangles (no editor or renderer)."""
    triangles=[]
    uvs=[]
    images=[]
    offset=0
    tiles=[]
    for o in meshes:
        m=o.data
        m.calc_loop_triangles()
        mat=m.materials[0]
        image=next(n.image for n in mat.node_tree.nodes if n.type=="TEX_IMAGE" and n.image)
        index=next((i for i,(im,_) in enumerate(images) if im==image),None)
        if index is None:
            w,h=image.size
            px=np.empty(w*h*4,np.float32)
            image.pixels.foreach_get(px)
            index=len(images)
            images.append((image,px.reshape(h,w,4)[:,:,:3]))
        layer=m.uv_layers.active.data
        for t in m.loop_triangles:
            triangles.append(np.array(t.vertices)+offset)
            uvs.append([tuple(layer[i].uv) for i in t.loops])
            tiles.append(index)
        offset+=len(m.vertices)
    tris=np.array(triangles);uv=np.array(uvs)
    size=240
    panels=[]
    for arr,center,extent,direction in zip(views,centers,extents,directions):
        eye=np.array(direction)/np.linalg.norm(direction)
        right=np.cross((0,0,1),eye);right/=np.linalg.norm(right)
        up=np.cross(eye,right)
        rel=arr-center
        xy=np.column_stack((rel@right,-rel@up))*size/extent+size/2
        depth=rel@eye
        pix=np.full((size,size,3),[40,45,53],np.uint8)
        xytri=xy[tris]
        lo=xytri.min(axis=1);hi=xytri.max(axis=1)
        visible=np.flatnonzero((hi>=0).all(1)&(lo<size).all(1))
        for i in visible[np.argsort(depth[tris[visible]].mean(1))]:
            a,b,c=xytri[i];ab=b-a;ac=c-a
            det=ab[0]*ac[1]-ab[1]*ac[0]
            if abs(det)<.01:continue
            x0,y0=np.maximum(np.floor(lo[i]).astype(int),0)
            x1,y1=np.minimum(np.ceil(hi[i]).astype(int),size-1)
            yy,xx=np.mgrid[y0:y1+1,x0:x1+1]
            dx=xx+.5-a[0];dy=yy+.5-a[1]
            s=(dx*ac[1]-dy*ac[0])/det
            t=(ab[0]*dy-ab[1]*dx)/det
            hit=(s>=0)&(t>=0)&(s+t<=1)
            if not hit.any():continue
            uv0,uv1,uv2=uv[i]
            tex=(uv0+s[hit,None]*(uv1-uv0)+t[hit,None]*(uv2-uv0))%1
            image=images[tiles[i]][1];h,w,_=image.shape
            color=image[(tex[:,1]*h).astype(int),(tex[:,0]*w).astype(int)]
            p,q,r=arr[tris[i]]
            normal=np.cross(q-p,r-p)
            shade=.76+.24*abs(normal@eye)/max(1e-10,np.linalg.norm(normal))
            rgb=np.clip(color*shade,0,1)
            rgb=np.where(rgb<.00313,12.92*rgb,1.055*rgb**(1/2.4)-.055)
            pix[yy[hit],xx[hit]]=(255*rgb).astype(np.uint8)
        panels.append(pix)
    rgb=np.concatenate(panels,axis=1)
    def chunk(tag,data):
        return struct.pack(">I",len(data))+tag+data+struct.pack(">I",zlib.crc32(tag+data))
    png=b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">2I5B",size*len(panels),size,8,2,0,0,0))
    png+=chunk(b"IDAT",zlib.compress(b"".join(b"\0"+row.tobytes() for row in rgb)))+chunk(b"IEND",b"")
    (folder/filename).write_bytes(png)

def audit(folder,name,records):
    bpy.ops.wm.open_mainfile(filepath=str(folder/(name+"-rig.blend")))
    rig=next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
    meshes=sorted((o for o in bpy.context.scene.objects if o.type=="MESH"),key=lambda o:o.name)
    rest=meshes_at(meshes)
    result={"character":name,"axes":"left +X, forward -Y, up +Z; metres",
            "rig_sha256":hashlib.sha256((folder/(name+"-rig.blend")).read_bytes()).hexdigest(),
            "bounds_m":[rest.min(0).tolist(),rest.max(0).tolist()],
            "bone_count":len(rig.data.bones),"original_glove_lobes":records,
            "mesh_vertices":len(rest),"actions":{},"digit_tests":{}}
    assert len(rig.data.bones)==52 and abs(rest.min(0)[2])<.0002 and abs(rest.max(0)[2]-1)<.0002
    counts={b.name:0 for b in rig.data.bones}
    idx={}
    max_error=0
    max_groups=0
    offset=0
    edge_ids=[]
    for o in meshes:
        assert o.find_armature()==rig and o.data.uv_layers.active
        for v in o.data.vertices:
            used=[g for g in v.groups if g.weight>0]
            max_error=max(max_error,abs(sum(g.weight for g in used)-1))
            max_groups=max(max_groups,len(used))
            for g in used:
                label=o.vertex_groups[g.group].name
                counts[label]+=1
                if g.weight>.5:idx.setdefault(label,[]).append(offset+v.index)
        edge_ids.extend((int(e.vertices[0])+offset,int(e.vertices[1])+offset) for e in o.data.edges)
        offset+=len(o.data.vertices)
    assert max_error<1e-5 and max_groups<=4 and min(counts.values())>0,(max_error,max_groups,counts)
    result.update(max_weight_sum_error=max_error,max_influences=max_groups,positive_vertices_per_bone=counts)
    result["packed_textures"]=[im.name for im in bpy.data.images if im.source=="FILE" and im.packed_file]
    assert result["packed_textures"]
    probe={}
    for side in SIDES:
        for digit in DIGITS:
            label=P+side+"Hand"+digit+"3"
            ids=idx[label]
            tip=np.array(rig.data.bones[label].tail_local)
            probe[side,digit]=ids[np.argmin(np.linalg.norm(rest[ids]-tip,axis=1))]
    assert len(set(probe.values()))==10
    for key,which in probe.items():
        pose(rig,"FingerCurl",key)
        bpy.context.view_layer.update()
        mm=np.linalg.norm(meshes_at(meshes)-rest,axis=1)*1000
        other=max(mm[i] for k,i in probe.items() if k!=key)
        result["digit_tests"]["".join(key)]={"tip_travel_mm":round(float(mm[which]),2),
                                              "max_other_tip_mm":round(float(other),2)}
        assert mm[which]>4 and other<1.2,(key,mm[which],other)
        reset(rig)
    edge_ids=np.array(edge_ids)
    def lengths(arr):
        return np.linalg.norm(arr[edge_ids[:,0]]-arr[edge_ids[:,1]],axis=1)
    restlen=lengths(rest)
    triangles=[]
    spans={}
    offset=0
    for ob in meshes:
        ob.data.calc_loop_triangles()
        triangles.extend(np.array(t.vertices)+offset for t in ob.data.loop_triangles)
        spans[ob.name]=np.arange(offset,offset+len(ob.data.vertices))
        offset+=len(ob.data.vertices)
    triangles=np.array(triangles)
    centers=rest[triangles].mean(1)
    rear=triangles[(centers[:,1]>.025)&(centers[:,2]>.18)&(centers[:,2]<.327)]
    def area(arr,tri):
        a,b,c=arr[tri].transpose(1,0,2)
        return np.linalg.norm(np.cross(b-a,c-a),axis=1)
    rear_area=area(rest,rear)
    socket_pairs=[]
    if name=="Seal":
        trunk=spans["tripo_part_1"]
        for sleeve in ("tripo_part_5","tripo_part_6"):
            ids=spans[sleeve]
            dist=np.linalg.norm(rest[ids,None]-rest[trunk],axis=2)
            keep=(dist.min(1)<.012)&(rest[ids,2]>.697)&(abs(rest[ids,0])<.155)
            socket_pairs.extend(zip(ids[keep],trunk[np.argmin(dist[keep],axis=1)]))
        assert len(socket_pairs)>=12
    measure=surface_sweep(meshes,rest)
    images={}
    for kind in ACTIONS:
        rig.animation_data_create().action=bpy.data.actions["QA_"+kind]
        max_return=0
        peak=1
        trough=1
        max_socket=0
        samples=[]
        for frame in range(1,26):
            bpy.context.scene.frame_set(frame)
            arr=meshes_at(meshes)
            assert np.isfinite(arr).all()
            hi,lo=measure(arr)
            peak=max(peak,hi)
            trough=min(trough,lo)
            move=np.linalg.norm(arr-rest,axis=1)*1000
            if kind in ("KneeFlex","ElbowFlex"):
                label="Foot" if kind=="KneeFlex" else "Hand"
                distal=[float(move[idx[P+side+label]].mean()) for side in SIDES]
                if frame in (7,13,19):assert min(distal)>30,(name,kind,frame,distal)
                samples.append(dict(frame=frame,left_distal_mm=round(distal[0],2),
                                    right_distal_mm=round(distal[1],2),
                                    max_edge_extension_mm=round(float(np.max(lengths(arr)-restlen)*1000),2)))
                if kind=="KneeFlex":
                    thin=area(arr,rear)<.2*rear_area
                    samples[-1]["rear_knee_area_below_20pct_percent"]=round(float(100*rear_area[thin].sum()/rear_area.sum()),3)
            if kind=="ShoulderRaise" and socket_pairs:
                a,b=np.array(socket_pairs).T
                max_socket=max(max_socket,float(np.max(np.linalg.norm(arr[a]-arr[b],axis=1))*1000))
            if frame==7:images[kind+"Half"]=arr
            if frame in (1,25):max_return=max(max_return,float(move.max()))
            if frame==13:
                images[kind]=arr
                r={"max_vertex_travel_mm":round(float(move.max()),2),
                   "max_edge_extension_mm":round(float(np.max(lengths(arr)-restlen)*1000),2)}
                if kind=="HeadNeck":
                    r["head_vertices_mean_mm"]=round(float(move[rest[:,2]>.86].mean()),2)
                    r["below_chest_max_mm"]=round(float(move[rest[:,2]<.65].max()),2)
                    assert r["head_vertices_mean_mm"]>12 and r["below_chest_max_mm"]<.15
                if kind=="ShoulderRaise":
                    r["wrist_rise_mm"]=[round(float((rig.pose.bones[P+s+"Hand"].head.z-rig.data.bones[P+s+"Hand"].head_local.z)*1000),2) for s in SIDES]
                    assert min(r["wrist_rise_mm"])>100
                result["actions"][kind]=r
        assert max_return<.05,(kind,max_return)
        result["actions"][kind]["return_error_mm"]=round(max_return,5)
        result["actions"][kind].update(p99_max_stretch=round(peak,4),p01_min_scale=round(trough,4))
        if max_socket:
            result["actions"][kind].update(socket_pairs=len(socket_pairs),max_socket_distance_mm=round(max_socket,2))
            assert max_socket<18,(name,max_socket)
        if samples:
            assert min(samples[12][key]-samples[6][key] for key in ("left_distal_mm","right_distal_mm"))>20
            result["actions"][kind]["frame_sweep"]=samples
        rig.animation_data.action=None
        reset(rig)
    center=(np.array(rig.data.bones[P+"LeftHand"].head_local)+np.array(rig.data.bones[P+"LeftHandRing3"].tail_local))*.5
    contact_sheet(folder,meshes,[rest,images["ShoulderRaise"],images["HeadNeck"],rest,images["FingerCurl"]],
                  [(0,0,.5),(0,0,.53),(0,0,.839),center,center],
                  [1.08,1.22,.38,.165,.165],[(0,-1,.04),(0,-1,.04),(.35,-1,.08),(.40,-1,.12),(.40,-1,.12)],"pose-qa.png")
    kinds=["ShoulderRaise","ElbowFlex","KneeFlex"]
    panels=[images[kind+suffix] for kind in kinds for suffix in ("Half","")]
    panels.extend((images["KneeFlexHalf"],images["KneeFlex"]))
    contact_sheet(folder,meshes,panels,[(0,0,.75)]*2+[(0,-.02,.62)]*2+[(0,0,.26)]*4,
                  [.63,.63,.84,.84,.64,.64,.55,.55],[(0,-1,.02)]*2+[(.8,-1,.08)]*2+[(1,-.65,.06)]*2+[(.55,1,.2)]*2,"joint-qa.png")
    result["preview_panels"]=["rest","shoulder raise","head and neck turn","left glove rest","left glove curl"]
    result["joint_panels"]=[k+" frame "+str(f) for k in kinds for f in (7,13)]
    result["joint_panels"]+=["posterior knee frame 7","posterior knee frame 13"]
    (folder/"pose-qa.json").write_text(json.dumps(result,indent=2),encoding="utf8")
    print("VERIFIED",name,{k:r["p99_max_stretch"] for k,r in result["actions"].items()},flush=True)

"""Blender wrist surface audit. Run -P wrist-qa.py -- Penguin Cat Monkey Seal."""
import hashlib
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
from rig import ROOT, PREFIX
from rigpose import reset

PROJECT=HERE.parents[3]
STILLS=PROJECT/"Library/HandRigScratch/WristRevision"
SIDES=("Left","Right")
CLIPS={
    "Walk":PROJECT/"Assets/_ThirdParty/Kevin Iglesias/Human Animations/Animations/Male/Movement/Walk/HumanM@Walk01_Forward.fbx",
    "Hang":PROJECT/"Assets/_ThirdParty/Task062/PlayerPresentation/Hanging Idle.fbx",
}

def normalized(v):
    return Vector(v).normalized()

def orientation(axis,normal):
    y=normalized(axis)
    x=y.cross(normal).normalized()
    z=x.cross(y)
    return Matrix((x,y,z)).transposed().to_quaternion()

def samples(path,kind):
    """Retarget the source elbow, wrist and knuckle frames in Blender world space."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path),use_image_search=False)
    rig=next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
    names=("B-upperArm","B-forearm","B-hand","B-indexFinger01","B-pinky01") if kind=="Walk" else (
        "upper_arm","forearm","hand","f_index.01","f_pinky.01")
    lo,hi=rig.animation_data.action.frame_range
    poses=[]
    for time in np.linspace(lo,hi,17):
        bpy.context.scene.frame_set(int(time),subframe=float(time%1))
        pose={}
        for side,sign in zip(SIDES,(1,-1)):
            bones=[rig.pose.bones[n+"."+side[0]] for n in names]
            def positions(rest):
                return [rig.matrix_world@(b.bone.head_local if rest else b.head) for b in bones]
            def palm(points):
                u,e,w,index,pinky=points
                distal=(index+pinky)*.5-w
                return distal,(distal.cross(index-pinky)*sign).normalized()
            points=positions(False)
            distal,pad=palm(points)
            _,rest_pad=palm(positions(True))
            for j,(label,axis) in enumerate(zip(("Arm","ForeArm","Hand"),(points[1]-points[0],points[2]-points[1],distal))):
                pb=bones[j]
                world=rig.matrix_world.to_quaternion()
                delta=world@pb.matrix.to_quaternion()@pb.bone.matrix_local.to_quaternion().inverted()@world.inverted()
                pose[side+label]=orientation(axis,pad if j==2 else delta@rest_pad)
        poses.append(pose)
    return poses

def apply_sample(rig,pose):
    for part in ("Arm","ForeArm","Hand"):
        for side in SIDES:
            b=rig.pose.bones[PREFIX+side+part]
            rest=b.bone.matrix_local.to_quaternion()
            parent=b.parent
            inherited=parent.matrix.to_quaternion()@parent.bone.matrix_local.to_quaternion().inverted()@rest
            # Motion samples describe an anatomical frame. Keep each target
            # bone's own bind roll when transferring that frame to the mesh.
            bones=rig.data.bones
            w=bones[PREFIX+side+"Hand"].head_local
            index=bones[PREFIX+side+"HandIndex1"].head_local
            pinky=bones[PREFIX+side+"HandPinky1"].head_local
            palm=((index+pinky)*.5-w).cross(index-pinky).normalized()*(1 if side=="Left" else -1)
            reference=orientation(b.bone.tail_local-b.bone.head_local,palm)
            b.rotation_quaternion=inherited.inverted()@pose[side+part]@reference.inverted()@rest
        bpy.context.view_layer.update()

def local_surface(rig,side,objects):
    b=rig.data.bones[PREFIX+side+"Hand"]
    axis=normalized(b.tail_local-b.head_local)
    coords=[];faces=[]; selections=[]
    for ob in objects:
        mesh=ob.data;mesh.calc_loop_triangles()
        p=np.array([v.co[:] for v in mesh.vertices])
        rel=p-np.array(b.head_local)
        t=rel@np.array(axis)
        near=(t>-.055)&(t<.047)&(np.linalg.norm(rel-t[:,None]*np.array(axis),axis=1)<.056)
        tris=np.array([tri.vertices[:] for tri in mesh.loop_triangles],dtype=int)
        tris=tris[near[tris].all(axis=1)]
        if not len(tris):continue
        ids,inv=np.unique(tris,return_inverse=True)
        faces.extend((inv.reshape(-1,3)+len(coords)).tolist())
        coords.extend(p[ids]);selections.append((ob,ids))
    coords=np.array(coords)
    keys,inv=np.unique(np.round(coords,6),axis=0,return_inverse=True)
    faces=np.array(faces)
    groups=[set(row) for row in inv[faces]]
    a,b,c=coords[faces].transpose(1,0,2)
    area=np.linalg.norm(np.cross(b-a,c-a),axis=1)
    refs=np.full(len(keys),-1,int)
    refs[inv]=np.arange(len(inv))
    return selections,faces,groups,area,refs[inv]

def measure(surface,rig,side):
    selections,faces,groups,area,shared=surface
    graph=bpy.context.evaluated_depsgraph_get()
    coords=[]
    for ob,ids in selections:
        m=ob.evaluated_get(graph).data
        p=np.empty((len(m.vertices),3),'f')
        m.vertices.foreach_get("co",p.ravel());coords.extend(p[ids])
    coords=np.asarray(coords,dtype=float)
    tree=BVHTree.FromPolygons(coords.tolist(),faces.tolist(),all_triangles=True)
    hits=sum(i<j and groups[i].isdisjoint(groups[j]) for i,j in tree.overlap(tree))
    a,b,c=coords[faces].transpose(1,0,2)
    ratio=np.linalg.norm(np.cross(b-a,c-a),axis=1)/np.maximum(area,1e-12)
    order=np.argsort(ratio);acc=np.cumsum(area[order])
    low,high=ratio[order[np.searchsorted(acc,acc[-1]*np.array([.01,.99]))]]
    gap=np.max(np.linalg.norm(coords-coords[shared],axis=1))*1000
    fore,hand,middle=[rig.pose.bones[PREFIX+side+n].head for n in ("ForeArm","Hand","HandMiddle1")]
    return dict(pairs=int(hits),seam_mm=round(float(gap),5),area_p01=round(low,4),area_p99=round(high,4),
                deflection_deg=round(math.degrees((hand-fore).angle(middle-hand)),3))

def action(rig,label,frame):
    rig.animation_data.action=bpy.data.actions["QA_"+label]
    rig.animation_data.action_slot=rig.animation_data.action.slots[0]
    bpy.context.scene.frame_set(frame)

def apply(rig,mode,i,clips):
    if mode=="Curl":
        action(rig,"FingerCurl",i+1);return
    rig.animation_data.action=None
    reset(rig)
    if mode in clips:
        apply_sample(rig,clips[mode][i]);return
    for side in SIDES:
        b=rig.pose.bones[PREFIX+side+"Hand"]
        if mode in ("Flex","Deviation"):
            # Use geometric rest landmarks, so +/-60 degrees always means
            # palmar/dorsal flexion even when the exported hand roll changes.
            rest=b.bone
            bones=rig.data.bones
            index=bones[PREFIX+side+"HandIndex1"].head_local
            pinky=bones[PREFIX+side+"HandPinky1"].head_local
            longitudinal=(rest.tail_local-rest.head_local).normalized()
            pad=longitudinal.cross(index-pinky).normalized()*(1 if side=="Left" else -1)
            hinge=longitudinal.cross(pad).normalized() if mode=="Flex" else pad
            local=rest.matrix_local.to_quaternion().inverted()@hinge
            angle=-60+5*i if mode=="Flex" else -20+2*i
            b.rotation_quaternion=Quaternion(local,math.radians(angle))
    bpy.context.view_layer.update()

def angle_frame(rig,side):
    f=rig.pose.bones[PREFIX+side+"ForeArm"]
    h=rig.pose.bones[PREFIX+side+"Hand"]
    normal=normalized(h.matrix.to_3x3().col[2])
    axis=normalized(h.tail-h.head)
    radial=normalized(h.matrix.to_3x3().col[0])
    # For the pre-correction evidence use digit landmarks independent of prior bone roll.
    index=rig.pose.bones[PREFIX+side+"HandIndex1"].head
    pinky=rig.pose.bones[PREFIX+side+"HandPinky1"].head
    radial=normalized(index-pinky-axis*(index-pinky).dot(axis))
    normal=normalized(axis.cross(radial))*(1 if side=="Left" else -1)
    return h.head.copy(),normalized(f.tail-f.head),axis,normal,radial

def setup_render():
    scene=bpy.context.scene
    scene.render.engine='CYCLES';scene.cycles.samples=6;scene.cycles.max_bounces=2
    scene.cycles.use_denoising=True
    scene.world=bpy.data.worlds.new("Cuff studio");scene.world.color=(.33,.33,.33)
    cam=bpy.data.objects.new("Inspection",bpy.data.cameras.new("Inspection"))
    scene.collection.objects.link(cam);scene.camera=cam;cam.data.type='ORTHO';cam.data.clip_start=.001
    scene.view_settings.view_transform='Standard';scene.render.film_transparent=True
    scene.render.resolution_x=384;scene.render.resolution_y=344;scene.render.resolution_percentage=100
    lights=[]
    for energy in (2.2,.8):
        light=bpy.data.lights.new("Cuff light","SUN");light.energy=energy;light.angle=.35
        ob=bpy.data.objects.new("Cuff light",light);scene.collection.objects.link(ob);lights.append(ob)
    return cam,lights

def photograph(studio,rig,side,objects,folder,key,view):
    """Crop a copy of the evaluated textured wrist to avoid torso occlusion."""
    import bmesh
    cam,lights=studio
    w,fore,axis,pad,rad=angle_frame(rig,side)
    if view=="palm":eye=pad
    elif view=="back":eye=-pad
    elif view=="thumb":eye=rad
    elif view=="little":eye=-rad
    else:eye=normalized(rad*.88+pad*.46)
    up=normalized(fore+axis)
    right=normalized(up.cross(eye));up=normalized(eye.cross(right))
    target=w+up*.009
    cam.location=target+eye;cam.rotation_euler=Matrix((right,up,eye)).transposed().to_euler()
    cam.data.ortho_scale=.151
    for lamp,aim in zip(lights,(eye+up*.8-right*.65,eye+right)):
        lamp.rotation_euler=(-aim).to_track_quat('-Z','Y').to_euler()
    graph=bpy.context.evaluated_depsgraph_get()
    copies=[]
    for ob in objects:
        pivot=rig.data.bones[PREFIX+side+"Hand"].head_local
        ids=[v.index for v in ob.data.vertices if (v.co-pivot).length<.16 and
             any(ob.vertex_groups[g.group].name.startswith((PREFIX+side+"Hand",PREFIX+side+"ForeArm")) and g.weight>.05 for g in v.groups)]
        if not ids:continue
        m=bpy.data.meshes.new_from_object(ob.evaluated_get(graph))
        bm=bmesh.new();bm.from_mesh(m);keep=set(ids)
        bmesh.ops.delete(bm,geom=[v for v in bm.verts if v.index not in keep],context="VERTS")
        bm.to_mesh(m);bm.free();m.update()
        copy=bpy.data.objects.new("Wrist surface",m);bpy.context.scene.collection.objects.link(copy);copies.append(copy)
    for ob in objects:ob.hide_render=True
    scene=bpy.context.scene;scene.render.filepath=str(folder/f"{side}-{key}.png")
    bpy.ops.render.render(write_still=True)
    for ob in objects:ob.hide_render=False
    for copy in copies:
        m=copy.data;bpy.data.objects.remove(copy,do_unlink=True);bpy.data.meshes.remove(m)

def process(name,clips,render):
    folder=ROOT/name
    scratch=STILLS/name;scratch.mkdir(parents=True,exist_ok=True)
    path=folder/f"{name}-rig.blend"
    old=STILLS/f"{name}-before.blend"
    if render and old.exists():
        bpy.ops.wm.open_mainfile(filepath=str(old))
        rig=next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
        obs=[o for o in bpy.context.scene.objects if o.type=="MESH"]
        studio=setup_render()
        for side in SIDES:photograph(studio,rig,side,obs,scratch,"before","palm")
    bpy.ops.wm.open_mainfile(filepath=str(path))
    rig=next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
    obs=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    surfaces={s:local_surface(rig,s,obs) for s in SIDES}
    result=dict(character=name,rig_sha256=hashlib.sha256(path.read_bytes()).hexdigest(),
                clip_sources={k:str(v.relative_to(PROJECT)) for k,v in CLIPS.items()},tests={})
    if render:
        studio=setup_render()
        for side in SIDES:
            for view in ("palm","back","thumb","little"):
                photograph(studio,rig,side,obs,scratch,view,view)
    for mode,count in (("Curl",25),("Walk",17),("Hang",17),("Flex",25),("Deviation",21)):
        results={s:[] for s in SIDES}
        for i in range(count):
            apply(rig,mode,i,clips)
            for side in SIDES:results[side].append(measure(surfaces[side],rig,side))
        result["tests"][mode]=results
        if mode!="Deviation":
            for side in SIDES:
                peaks=[(mode,max(range(count),key=lambda i:results[side][i]["deflection_deg"]))] if mode in clips else (
                     [("Flex",24),("Extend",0)] if mode=="Flex" else [("Curl",12)])
                for key,i in peaks:
                    apply(rig,mode,i,clips)
                    w,fore,axis,pad,rad=angle_frame(rig,side)
                    eye=normalized(rad*.88+pad*.46)
                    right=normalized(normalized(fore+axis).cross(eye))
                    up=normalized(eye.cross(right))
                    knuckle=rig.pose.bones[PREFIX+side+"HandMiddle1"].head
                    lines=[(-fore).normalized(),(knuckle-w).normalized()]
                    result.setdefault("pictured",{}).setdefault(side,{})[key]=dict(
                        sample=i+1,angle=results[side][i]["deflection_deg"],
                        projected_axes=[[v.dot(right),-v.dot(up)] for v in lines])
                    if render:photograph(studio,rig,side,obs,scratch,key,"oblique")
    for mode,sides in result["tests"].items():
        for side,rows in sides.items():
            if any(r["pairs"] or r["seam_mm"]>.001 for r in rows):
                raise ValueError(f"{name} {side} {mode}: cuff contact or open seam")
    (ROOT/"Review"/f"{name}-wrist-qa.json").write_text(json.dumps(result,indent=2),encoding="utf8")
    for mode,rows in result["tests"].items():
        print("WRIST",name,mode,{s:(max(r["pairs"] for r in rs),max(r["seam_mm"] for r in rs),
              min(r["area_p01"] for r in rs),max(r["area_p99"] for r in rs),
              max(r["deflection_deg"] for r in rs)) for s,rs in rows.items()},flush=True)

if __name__=="__main__":
    args=sys.argv[sys.argv.index("--")+1:]
    clips={k:samples(p,k) for k,p in CLIPS.items()}
    for n in args:
        if n!="--render":process(n,clips,"--render" in args)

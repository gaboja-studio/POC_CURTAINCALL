"""Measure sleeve sections normal to the posed arm centerline in Blender."""
import importlib.util
import sys
from pathlib import Path
import hashlib
import json
import math
import bpy
import numpy as np
from mathutils import Vector,Matrix
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
from rig import ROOT,PREFIX
from rigpose import reset
spec=importlib.util.spec_from_file_location("wristqa",HERE/"wrist-qa.py")
wrist=importlib.util.module_from_spec(spec)
spec.loader.exec_module(wrist)
WORK=HERE.parents[3]/"Library/ElbowReview/Blender"
ANGLES=np.linspace(0,np.pi,24,endpoint=False)
PLANES=np.array([-45,-32,-20,-10,0,10,20,32,45])*.001

def sleeve(rig,side):
    elbow=rig.data.bones[PREFIX+side+"ForeArm"].head_local
    out=[]
    for o in bpy.context.scene.objects:
        if o.type!="MESH":continue
        p=np.array([v.co[:] for v in o.data.vertices])
        groups={g.index for g in o.vertex_groups if g.name in (PREFIX+side+"Arm",PREFIX+side+"ForeArm")}
        select=np.array([sum(g.weight for g in v.groups if g.group in groups)>.42 for v in o.data.vertices])
        select&=np.linalg.norm(p-np.array(elbow),axis=1)<.129
        o.data.calc_loop_triangles()
        tris=np.array([t.vertices[:] for t in o.data.loop_triangles],int)
        tris=tris[select[tris].all(1)]
        if len(tris):out.append((o,tris))
    return out

def edges_of_surface(parts):
    graph=bpy.context.evaluated_depsgraph_get();edges=[]
    for o,tr in parts:
        m=o.evaluated_get(graph).data
        p=np.empty((len(m.vertices),3),'f');m.vertices.foreach_get("co",p.ravel())
        e=np.vstack((tr[:,[0,1]],tr[:,[1,2]],tr[:,[2,0]]))
        edges.append(p[e])
    return np.vstack(edges)

def unit(a):
    return a/np.linalg.norm(a)

def metrics(parts,rig,side):
    shoulder,elbow,hand=[np.array(rig.pose.bones[PREFIX+side+n].head) for n in ("Arm","ForeArm","Hand")]
    upper=unit(elbow-shoulder);fore=unit(hand-elbow)
    flex=math.degrees(math.acos(np.clip(upper@fore,-1,1)))
    a,b=edges_of_surface(parts).transpose(1,0,2)
    widths=[]
    for z in PLANES:
        bias=np.clip(.5+z/.060,0,1)
        normal=unit((1-bias)*upper+bias*fore)
        center=elbow+z*(fore if z>0 else upper)
        t=(a-center)@normal;u=(b-center)@normal
        cut=(t<=0)&(u>0)|(u<=0)&(t>0)
        q=a[cut]+(b[cut]-a[cut])*(t[cut]/(t[cut]-u[cut]))[:,None]-center
        q=q[np.linalg.norm(q,axis=1)<.085]
        if len(q)<3:raise ValueError(("Incomplete sleeve section",side,z,flex,len(q)))
        x=unit(np.cross(normal,[0,1,0] if abs(normal[1])<.95 else [1,0,0]))
        y=np.cross(normal,x)
        axes=np.cos(ANGLES)[:,None]*x+np.sin(ANGLES)[:,None]*y
        widths.append(np.round(np.ptp(q@axes.T,axis=0)*1000,2))
    w=np.array(widths)
    refs=(w[1]+w[-2])*.5
    return dict(angle_deg=round(flex,2),min_diameter_mm=w.min(1).tolist(),
                center_min_ratio=round(float(np.min(w[4]/refs)),4),
                center_min_width_mm=float(w[4].min()),neighbor_width_mm=round(float((w[1].min()+w[-2].min())*.5),2))

def photograph(parts,rig,side,studio,target):
    # Render the complete native arm, including the hand. Restrict only the
    # proximal end, well outside the elbow close-up; weights are not a mask.
    import bmesh
    cam,lights=studio
    scene=bpy.context.scene
    copies=[]
    bones=rig.data.bones
    origin=np.array(bones[PREFIX+side+"ForeArm"].head_local)
    axis=np.array((bones[PREFIX+side+"Hand"].head_local-bones[PREFIX+side+"Arm"].head_local).normalized())
    originals=[o for o in scene.objects if o.type=="MESH" and not o.hide_render]
    for o in originals:
        rest=np.array([v.co[:] for v in o.data.vertices])-origin
        t=rest@axis
        keep=(t>-.112)&(t<.34)&(np.linalg.norm(rest-t[:,None]*axis,axis=1)<.083)
        if not keep.any():continue
        data=bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        bm=bmesh.new();bm.from_mesh(data)
        bmesh.ops.delete(bm,geom=[v for v in bm.verts if not keep[v.index]],context="VERTS")
        bm.to_mesh(data);bm.free();data.update()
        copy=bpy.data.objects.new("Elbow section",data);scene.collection.objects.link(copy);copies.append(copy)
    for o in originals:o.hide_render=True
    shoulder,elbow,hand=[rig.pose.bones[PREFIX+side+n].head.copy() for n in ("Arm","ForeArm","Hand")]
    axis=((elbow-shoulder).normalized()+(hand-elbow).normalized()).normalized()
    for label,eye in (("front",Vector((0,-1,0))),("side",Vector((1 if side=="Left" else -1,0,0))),("oblique",Vector((.75 if side=="Left" else -.75,-1,.22)).normalized())):
        limb=(hand-elbow).normalized()
        if abs(limb.dot(eye))>.86:
            eye=(eye+(elbow-shoulder).normalized()*.85).normalized()
        if abs(axis.dot(eye))>.965:eye=(eye+Vector((0,0,.5))).normalized()
        up=(axis-eye*axis.dot(eye)).normalized()
        right=up.cross(eye).normalized()
        cam.location=elbow+eye;cam.rotation_euler=Matrix((right,up,eye)).transposed().to_euler()
        cam.data.ortho_scale=.158
        for lamp,aim in zip(lights,(eye+up*.7-right*.6,eye+right)):
            lamp.rotation_euler=(-aim).to_track_quat("-Z","Y").to_euler()
        scene.render.filepath=str(target.parent/(target.name+"-"+label+".png"))
        bpy.ops.render.render(write_still=True)
    for o in originals:o.hide_render=False
    for o in copies:
        m=o.data;bpy.data.objects.remove(o,do_unlink=True);bpy.data.meshes.remove(m)


def main(name,before,clips):
    folder=ROOT/name
    path=WORK/f"{name}-before.blend" if before else folder/f"{name}-rig.blend"
    bpy.ops.wm.open_mainfile(filepath=str(path))
    rig=next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
    parts={s:sleeve(rig,s) for s in wrist.SIDES}
    result=dict(name=name,rig_sha256=hashlib.sha256(path.read_bytes()).hexdigest(),section_offsets_mm=(PLANES*1000).tolist())
    studio=wrist.setup_render() if "--render" in sys.argv else None
    for mode,count in (("Rest",1),("Hang",17),("Flex",13)):
        rig.animation_data.action=None
        reset(rig)
        states={s:[] for s in wrist.SIDES}
        for i in range(count):
            if mode=="Hang":wrist.apply_sample(rig,clips[i])
            elif mode=="Flex":wrist.action(rig,"ElbowFlex",i+1)
            else:reset(rig)
            for side in wrist.SIDES:states[side].append(metrics(parts[side],rig,side))
        result[mode]=states
        for side,rows in states.items():
            worst=min(rows,key=lambda r:r["center_min_ratio"])
            print(name,mode,side,worst,flush=True)
            if studio:
                i=rows.index(worst)
                if mode=="Hang":wrist.apply_sample(rig,clips[i])
                elif mode=="Flex":wrist.action(rig,"ElbowFlex",i+1)
                folder=WORK/name
                folder.mkdir(exist_ok=True,parents=True)
                photograph(parts[side],rig,side,studio,folder/(side+"-"+mode))
    return result

if __name__=="__main__":
    args=sys.argv[sys.argv.index("--")+1:]
    clips=wrist.samples(wrist.CLIPS["Hang"],"Hang")
    for name in (n for n in args if not n.startswith("--")):
        before="--before" in args
        data=main(name,before,clips)
        output=WORK/f"{name}-before.json" if before else ROOT/"Review"/f"{name}-elbow-qa.json"
        output.write_text(json.dumps(data,indent=2))

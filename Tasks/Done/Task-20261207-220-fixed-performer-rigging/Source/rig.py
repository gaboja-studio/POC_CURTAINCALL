"""Blender 5.2 background: -P rig.py [-- Cat Penguin ...]. Sources stay untouched."""
from pathlib import Path
import json
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
import numpy as np
from mathutils import Matrix
from righands import prepare_hand, towards_pad, verify_hands
from rigshoulder import fit_shoulder
from rigknee import fit_knee

from rigpose import make_samples, audit

ROOT=Path(__file__).resolve().parents[4]/"Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~"
PREFIX="mixamorig:"
# Shoulder, elbow and wrist joint centers from individual rest-mesh sections.
ARMS={
    "Cat":[(.091,.025,.745),(.163,.023,.639),(.238,.019,.537)],
    "Monkey":[(.102,.024,.749),(.185,.022,.641),(.260,.019,.548)],
    "Penguin":[(.107,.037,.757),(.180,.041,.646),(.253,.038,.549)],
    "Seal":[(.103,.025,.751),(.187,.006,.637),(.280,-.037,.535)]}
NECK={"Cat":(.772,.811),"Monkey":(.782,.818),"Penguin":(.792,.832),"Seal":(.780,.815)}

def smooth(a,b,t):
    u=np.clip((t-a)/(b-a),0.,1.)
    return u*u*(3.-2.*u)

def rig_object(name,chains,records):
    skeleton=bpy.data.armatures.new(name+" Skeleton")
    rig=bpy.data.objects.new(name+" Rig",skeleton)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active=rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    def bone(label,origin,tip,parent=None):
        b=skeleton.edit_bones.new(PREFIX+label)
        b.head=origin
        b.tail=tip
        if parent:b.parent=skeleton.edit_bones[PREFIX+parent]
        return b
    neck,head=NECK[name]
    labels=["Hips","Spine","Spine1","Spine2","Neck","Head"]
    heights=[.443,.506,.586,.669,neck,head,.973]
    for i,label in enumerate(labels):
        bone(label,(0,.019,heights[i]),(0,.019,heights[i+1]),labels[i-1] if i else None)
    for sign,side in [(1,"Left"),(-1,"Right")]:
        joints=[np.array(p)*[sign,1,1] for p in ARMS[name]]
        joints[-1]=np.array(records[side]["wrist_pivot_m"])
        palm=np.mean([chains[sign][d][0] for d in ("Index","Middle","Ring","Pinky")],axis=0)
        pts=[(.022*sign,.020,.728),*joints,palm]
        parent="Spine2"
        # Mecanim retargets these bones as a chain. Aligning either forearm or
        # hand roll to the palm normal twists the sleeve or cuff during Hanging.
        for i,label in enumerate(["Shoulder","Arm","ForeArm","Hand"]):
            bone(side+label,pts[i],pts[i+1],parent)
            parent=side+label
        for digit,points in chains[sign].items():
            parent=side+"Hand"
            for i in range(3):
                label=side+"Hand"+digit+str(i+1)
                joint=bone(label,points[i],points[i+1],parent)
                joint.align_roll(towards_pad(digit,sign))
                parent=label
        pts=[(.065*sign,.020,.447),(.090*sign,.002,.256),(.113*sign,.019,.086),
             (.122*sign,-.054,.032),(.123*sign,-.09,.020)]
        parent="Hips"
        for i,label in enumerate(["UpLeg","Leg","Foot","ToeBase"]):
            bone(side+label,pts[i],pts[i+1],parent)
            parent=side+label
    bpy.ops.object.mode_set(mode="OBJECT")
    rig.show_in_front=True
    skeleton.display_type='OCTAHEDRAL'
    return rig

def sleeve_membership(mesh, points, initial):
    """Relax weights along the garment surface between the cuff and chest anchors."""
    pts,inv=np.unique(np.round(points,6),axis=0,return_inverse=True)
    edges=np.unique(np.sort(inv[np.array([e.vertices[:] for e in mesh.edges])],axis=1),axis=0)
    a,b=np.concatenate((edges,edges[:,::-1])).T
    good=a!=b
    a,b=a[good],b[good]
    scale=1/np.maximum(np.linalg.norm(pts[a]-pts[b],axis=1),.003)
    denom=np.bincount(a,weights=scale,minlength=len(pts))
    w=np.zeros(len(pts));w[inv]=initial
    lateral=abs(pts[:,0]);z=pts[:,2]
    free=(z>.59)&(z<.802)&(lateral>.057)&(lateral<.235)
    # Follow the connected arm below the axilla. Sleeve vertices on the inner
    # elbow are often spatially closer to the chest than to the outer sleeve.
    w[(z<.625)&(z>.59)&(lateral>.116)]=1
    w[(z<.625)&(z>.59)&(lateral<=.116)]=0
    free &= z>=.625
    for _ in range(160):
        mean=np.bincount(a,weights=scale*w[b],minlength=len(w))/np.maximum(denom,1)
        w[free]=.25*w[free]+.75*mean[free]
    return w[inv]

def skin(obj,rig,name,chains):
    points=np.array([tuple(v.co) for v in obj.data.vertices])
    x,y,z=points.T
    lateral=abs(x)
    weights={}
    neck,head=NECK[name]
    leg=1-smooth(.399,.484,z)
    # The arm/body boundary stays in the negative space below the armpit.
    boundary=np.interp(z,[.40,.52,.61,.67,.73,.78],[.205,.178,.142,.116,.092,.098])
    arm=smooth(boundary-.023,boundary+.024,lateral)*(1-smooth(.754,.803,z))*smooth(.38,.412,z)
    if name=="Seal":
        part=int(obj.name.rsplit("_",1)[1])
        if part in (5,6):arm=1-.60*smooth(.676,.783,z)*(1-smooth(.091,.160,lateral))
        elif part in (8,11):arm=np.ones_like(z)
        elif part in (0,2,3,4,7,9,10):arm*=0
    else:arm=sleeve_membership(obj.data,points,arm)
    trunk=1-arm
    leg*=trunk
    trunk-=leg
    spine=[smooth(a,b,z) for a,b in [(.467,.540),(.544,.621),(.620,.707),(neck-.017,neck+.018),(head-.015,head+.014)]]
    if name=="Seal" and part==0:
        # Separate modeled head already overlaps the collar; keep its lower lip attached.
        spine[-2]=np.maximum(spine[-2],.95)
        spine[-1]=np.maximum(spine[-1],.85)
    for label,w in zip(["Hips","Spine","Spine1","Spine2","Neck","Head"],
                       [1-spine[0],spine[0]-spine[1],spine[1]-spine[2],spine[2]-spine[3],spine[3]-spine[4],spine[4]]):
        weights[label]=trunk*np.maximum(w,0)
    shoulder,elbow,wrist=np.array(ARMS[name])
    reflected=np.column_stack([lateral,y,z])
    def along(joint,direction):
        return (reflected-joint)@(direction/np.linalg.norm(direction))
    upper=smooth(-.034,.040,along(shoulder,elbow-shoulder))
    fore=smooth(-.035,.035,along(elbow,wrist-shoulder))
    wrist_blends={}
    for sign,side in [(1,"Left"),(-1,"Right")]:
        hand_bone=rig.data.bones[PREFIX+side+"Hand"]
        axis=np.array((hand_bone.tail_local-hand_bone.head_local).normalized())
        hand=smooth(-.025,.031,(points-np.array(hand_bone.head_local))@axis)
        wrist_blends[side]=hand
        fraction=arm*(sign*x>=0)
        weights[side+"Shoulder"]=fraction*(1-upper)
        weights[side+"Arm"]=fraction*upper*(1-fore)
        weights[side+"ForeArm"]=fraction*upper*fore*(1-hand)
        palm=fraction*upper*fore*hand
        weights[side+"Hand"]=palm
        leg_side=smooth(-.036,.036,sign*x)
        knee=1-smooth(.184,.327,z)
        ankle=1-smooth(.058,.110,z)
        toe=(1-smooth(-.079,-.035,y))*(1-smooth(.052,.083,z))
        for label,w in [("UpLeg",1-knee),("Leg",knee*(1-ankle)),
                        ("Foot",ankle*(1-toe)),("ToeBase",ankle*toe)]:
            weights[side+label]=leg*leg_side*w
    for sign,side in [(1,"Left"),(-1,"Right")]:
        fit_knee(obj.data,points,weights,sign,side)
    if name!="Seal":
        obj.data.calc_loop_triangles()
        tri=np.array([t.vertices[:] for t in obj.data.loop_triangles])
        for sign,side in [(1,"Left"),(-1,"Right")]:
            fit_shoulder(tri,points,weights,side,sign,shoulder)
    # Subdivision interpolates explicitly assigned weights along each digit.
    authored=[v for v in obj.data.vertices if v.groups]
    ids=[v.index for v in authored]
    for w in weights.values():
        w[ids]=0
    for group in obj.vertex_groups:
        weights.setdefault(group.name[len(PREFIX):],np.zeros(len(points)))
    for v in authored:
        for g in v.groups:
            label=obj.vertex_groups[g.group].name[len(PREFIX):]
            if label in ("LeftHand","RightHand"):
                side=label[:-4]
                share=wrist_blends[side][v.index]
                weights[side+"ForeArm"][v.index]+=g.weight*(1-share)
                weights[label][v.index]=g.weight*share
            else:
                weights[label][v.index]=g.weight
    obj.vertex_groups.clear()
    assign_weights(obj,weights)
    obj.parent=rig
    obj.matrix_parent_inverse=Matrix.Identity(4)
    mod=obj.modifiers.new("Humanoid skin","ARMATURE")
    mod.object=rig

def assign_weights(obj,weights):
    names=list(weights)
    values=np.stack(list(weights.values()),axis=1)
    idx=np.argsort(values,axis=1)[:,-4:]
    vals=np.take_along_axis(values,idx,axis=1)
    vals[vals<.0001]=0
    assert np.min(vals.sum(1))>.1
    vals/=vals.sum(1)[:,None]
    groups={j:obj.vertex_groups.new(name=PREFIX+label) for j,label in enumerate(names) if np.any((idx==j)&(vals>0))}
    for v,(js,ws) in enumerate(zip(idx,vals)):
        for j,w in zip(js,ws):
            if w:groups[j].add([v],float(w),'REPLACE')

def seal_contact_fit(meshes,rig):
    lookup={o.name:o for o in meshes}
    objects=[lookup["tripo_part_"+str(i)] for i in (1,5,6)]
    points=[];faces=[];pairs=[]
    total=sum(len(o.data.vertices) for o in objects)
    weights={b.name[len(PREFIX):]:np.zeros(total) for b in rig.data.bones}
    offset=0
    for o in objects:
        pos=np.array([v.co[:] for v in o.data.vertices])
        if points:
            torso=points[0]
            dist=np.linalg.norm(pos[:,None]-torso[None,:],axis=2)
            for i in np.flatnonzero((pos[:,2]>.697)&(abs(pos[:,0])>.064)&(abs(pos[:,0])<.155)):
                for j in np.argsort(dist[i])[:3]:
                    if dist[i,j]<.018:pairs.append((offset+i,j))
        points.append(pos)
        o.data.calc_loop_triangles()
        faces.extend(np.array(t.vertices)+offset for t in o.data.loop_triangles)
        for v in o.data.vertices:
            for g in v.groups:
                weights[o.vertex_groups[g.group].name[len(PREFIX):]][offset+v.index]=g.weight
        offset+=len(pos)
    for sign,side in [(1,"Left"),(-1,"Right")]:
        fit_shoulder(np.array(faces),np.concatenate(points),weights,side,sign,np.array(ARMS["Seal"][0]),np.array(pairs))
    offset=0
    for o,pos in zip(objects,points):
        o.vertex_groups.clear()
        assign_weights(o,{n:v[offset:offset+len(pos)] for n,v in weights.items()})
        offset+=len(pos)

def main(name):
    folder=ROOT/name
    bpy.ops.wm.open_mainfile(filepath=str(folder/(name+"-source.blend")))
    meshes=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    for o in meshes:
        world=o.matrix_world.copy()
        o.parent=None
        o.data.transform(world)
        o.matrix_world=Matrix.Identity(4)
    for o in list(bpy.context.scene.objects):
        if o.type=="EMPTY" and not o.children:bpy.data.objects.remove(o,do_unlink=True)
    chains={}
    records={}
    for sign,side in [(1,"Left"),(-1,"Right")]:
        glove=meshes[0] if name!="Seal" else bpy.data.objects["tripo_part_"+("8" if sign==1 else "11")]
        chains[sign],records[side]=prepare_hand(glove,name,sign,ARMS[name][-1])
    rig=rig_object(name,chains,records)
    for o in meshes:skin(o,rig,name,chains)
    if name=="Seal":seal_contact_fit(meshes,rig)
    make_samples(rig)
    bpy.context.scene.frame_set(1)
    verify_hands(rig,records)
    bpy.context.preferences.filepaths.save_version=0
    bpy.context.preferences.filepaths.file_preview_type='NONE'
    bpy.ops.wm.save_as_mainfile(filepath=str(folder/(name+"-rig.blend")),compress=True)
    audit(folder,name,records)
    qa_path=folder/"pose-qa.json"
    qa=json.loads(qa_path.read_text(encoding="utf8"))
    qa["replacement_hands"]=qa.pop("original_glove_lobes")
    qa_path.write_text(json.dumps(qa,indent=2),encoding="utf8")

if __name__=="__main__":
    for name in (sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else ARMS):
        main(name)

"""Build editable closed limb sections and maintain original surface coordinates."""
import bpy
import json
import sys
import shutil
from pathlib import Path
from mathutils import Vector
HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))
from cutmesh import polygons, split, surfaces
from prepare import SOURCE, NAMES

def rename_materials(objects):
    for mat in {slot.material for o in objects for slot in o.material_slots if slot.material}:
        if not mat.node_tree:continue
        images=[n.image for n in mat.node_tree.nodes if n.type=="TEX_IMAGE" and n.image]
        if len(images)==1:mat.name=Path(bpy.path.abspath(images[0].filepath)).stem

def wound_channels(obj, centers, bounds):
    mesh=obj.data
    bottom,height,_=bounds
    channels=[mesh.uv_layers.new(name=k) for k in ("Accent","Hip","Knee","Shoulder","Elbow")]
    # Re-fetch UV RNA handles after adding layers, which can reallocate their storage.
    channels=list(mesh.uv_layers)[1:]
    distances=[]
    for v in mesh.vertices:
        p=obj.matrix_world @ v.co
        distances.append([(0., (p.z-bottom)/height)]+[
            tuple((p-centers[i][depth]).length*1.73/height for i in pair)
            for pair,depth in [((0,1),0),((0,1),1),((2,3),0),((2,3),1)]])
    for index,layer in enumerate(channels):
        layer.data.foreach_set("uv",[n for loop in mesh.loops for n in distances[loop.vertex_index][index]])
    mesh.uv_layers.active_index=0
    mesh.uv_layers[0].active_render=True

def export_game(name,folder,objects,rig):
    game=SOURCE.parent/"Game"
    textures=game/"Textures"
    textures.mkdir(parents=True,exist_ok=True)
    for jpeg in (folder/"Original").rglob("*.jpg"):
        dst=textures/jpeg.name
        if not dst.exists() or dst.read_bytes()!=jpeg.read_bytes():shutil.copyfile(jpeg,dst)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects+[rig]:
        obj.hide_set(False);obj.select_set(True)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.export_scene.fbx(filepath=str(game/(name+".fbx")),use_selection=True,
        object_types={"ARMATURE","MESH"},add_leaf_bones=False,bake_anim=False,
        use_armature_deform_only=False,apply_unit_scale=True,mesh_smooth_type="FACE",
        path_mode="STRIP",axis_forward="-Z",axis_up="Y")

def fields(i, bounds):
    side = 1 if i % 2 == 0 else -1
    lower, height, midx = bounds
    def local(p):
        return (p.x-midx)*side/height,(p.z-lower)/height
    def field(p, distal):
        x,z=local(p)
        if i<2:
            # Avoid crossing the opposite leg and the fingertips while clipping the thigh.
            return min((.255 if distal else .402)-z, x, .217-x)
        # The lower side of the oblique plane is restricted to the limb's side of the armpit.
        return min((x-.198)*.69+(.630-z)*.72 if distal else (x-.141)*.82+(.708-z)*.57,
                   x-(.097+max(0,.70-z)*.43), z-.345)
    return (lambda p:field(p,False)),(lambda p:field(p,True))

def build(name,mode):
    folder=SOURCE/name
    source=folder/(name+("-rig.blend" if mode=="rig" else "-source.blend"))
    bpy.ops.wm.open_mainfile(filepath=str(source))
    armatures=[o for o in bpy.context.scene.objects if o.type=="ARMATURE"]
    rig=next(iter(armatures),None)
    if rig:rig.data.pose_position='REST'
    mesh_objects=[o for o in bpy.context.scene.objects if o.type=="MESH" and (not rig or any(m.type=="ARMATURE" and m.object==rig for m in o.modifiers))]
    rename_materials(mesh_objects)
    data=polygons(mesh_objects)
    points=[v.p for _,ring in data for v in ring]
    zmin=min(v.z for v in points)
    bounds=(zmin,max(v.z for v in points)-zmin,(max(v.x for v in points)+min(v.x for v in points))*.5)
    for o in mesh_objects:
        o.hide_set(True);o.hide_render=True
    stages=[data];body=data; parts={}; info={};centers=[]
    for i,limb in enumerate(("Leg.L","Leg.R","Arm.L","Arm.R")):
        high,mid=fields(i,bounds)
        cloth = 8 if name=="Penguin" and i<2 else 12 if name=="Seal" and i>=2 else None
        full,body,cap_full,cap_body=split(body,high,name+limb+" proximal",cloth)
        end,upper,cap_end,cap_upper=split(full,mid,name+limb+" distal",cloth)
        centers.append([sum((v.p for _,tri in cap for v in tri),Vector())/(len(cap)*3)
                        for cap in (cap_body,cap_upper)])
        parts.update({f"Upper{i}":upper,f"Lower{i}":end,f"End{i}":cap_body,
                      f"MidEnd{i}":cap_upper,f"Loose{i}":full+cap_full,f"Tip{i}":end+cap_end})
        info[limb]={"rootCapTriangles":len(cap_body),"midCapTriangles":len(cap_upper),
                     "proximalFaces":len(upper),"distalFaces":len(end)}
        stages.append(body+sum((parts[f"End{j}"] for j in range(i+1)),[]))
    parts["Torso"]=body
    # Preserve duplicate proxy surfaces outside the displayed rest mesh.
    for i,stage in enumerate(stages):parts[f"Stage{i}"]=stage
    outputs=[]
    for key,faces in parts.items():
        o=surfaces(key,faces,rig)
        outputs.append(o)
        wound_channels(o,centers,bounds)
        visible=key=="Torso" or key.startswith(("Upper","Lower"))
        o.hide_set(not visible);o.hide_render=not visible
    if rig:rig.data.pose_position='POSE'
    bpy.context.preferences.filepaths.save_version=0
    dest=folder/(name+("-cuts.blend" if mode=="rig" else "-cut-study.blend"))
    bpy.ops.wm.save_as_mainfile(filepath=str(dest))
    if mode=="rig":
        if not rig:raise RuntimeError("Expected weighted armature")
        export_game(name,folder,outputs,rig)
    (folder/(mode+"-cuts.json")).write_text(json.dumps(info,indent=2),encoding="utf8")
    print(name,info)

if __name__=="__main__":
    args=sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    mode=args[0] if args else "study"
    for n in args[1:] or NAMES:build(n,mode)

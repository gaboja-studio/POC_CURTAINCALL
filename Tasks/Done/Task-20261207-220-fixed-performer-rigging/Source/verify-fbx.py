"""Verify the game FBX after a fresh Blender import; compare against the export contract."""
import bpy
import json
import sys
from pathlib import Path
HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))
from prepare import SOURCE,NAMES

def check(name):
    game=SOURCE.parent/"Game"
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(game/(name+".fbx")),use_image_search=True)
    meshes={o.name:o for o in bpy.context.scene.objects if o.type=="MESH"}
    expected={"Torso",*(f"Stage{i}" for i in range(5)),
              *(f"{key}{i}" for key in ("Upper","Lower","End","MidEnd","Loose","Tip") for i in range(4))}
    if set(meshes)!=expected:
        raise ValueError(f"{name}: missing {expected-set(meshes)}, unexpected {set(meshes)-expected}")
    rig=next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
    bone_names={b.name for b in rig.data.bones}
    max_error=0; largest=0; bad=0
    for key,obj in meshes.items():
        assert obj.find_armature()==rig and len(obj.data.uv_layers)==6,(key,"binding/UV")
        for slot in obj.material_slots:
            material=slot.material.name
            assert material=="CutLining" or (game/"Textures"/(material+".jpg")).is_file(),(key,material)
        if key.startswith(("Loose","Tip")):
            assert obj.material_slots[-1].material.name=="CutLining",(key,"last submesh must be exposed surface")
        for v in obj.data.vertices:
            groups=[g for g in v.groups if g.weight>0 and obj.vertex_groups[g.group].name in bone_names]
            total=sum(g.weight for g in groups)
            bad+=not bool(groups)
            max_error=max(max_error,abs(1-total));largest=max(largest,len(groups))
    report={"file":name+".fbx","meshes":len(meshes),"boneCount":len(bone_names),"maxInfluences":largest,
            "unweighted":bad,"maxWeightSumError":max_error,"uvChannels":6}
    print(report)
    assert largest<=4 and not bad and max_error<.0001,report
    (SOURCE/name/"fbx-roundtrip.json").write_text(json.dumps(report,indent=2),encoding="utf8")

if __name__=="__main__":
    for n in NAMES:check(n)

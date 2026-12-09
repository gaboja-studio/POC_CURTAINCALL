"""Contact sheet of intermediate poses using the actual game mesh and source texture."""
import bpy
import sys
from mathutils import Vector,Quaternion
from math import radians
from pathlib import Path
from tempfile import TemporaryDirectory
import numpy as np
HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))
from prepare import SOURCE,NAMES

def capture(name):
    folder=SOURCE/name
    bpy.ops.wm.open_mainfile(filepath=str(folder/(name+"-cuts.blend")),load_ui=False)
    scene=bpy.context.scene; mesh=scene.objects["Stage0"]
    rig=next(o for o in scene.objects if o.type=="ARMATURE")
    actions=sorted((a for a in bpy.data.actions if a.name.startswith("QA_")),key=lambda a:a.name)
    labels=[]; cells=[]
    for o in scene.objects:o.hide_render=True
    for row,action in enumerate(actions):
        rig.animation_data.action=None
        for pb in rig.pose.bones:pb.matrix_basis.identity()
        rig.animation_data.action=action
        if action.slots:rig.animation_data.action_slot=action.slots[0]
        start,end=map(int,action.frame_range)
        for column,t in enumerate((0,.25,.5,.75)):
            frame=round(start+(end-start)*t)
            scene.frame_set(frame)
            deps=bpy.context.evaluated_depsgraph_get()
            evaluated=mesh.evaluated_get(deps)
            snapshot=bpy.data.meshes.new_from_object(evaluated,depsgraph=deps)
            o=bpy.data.objects.new("Pose sample",snapshot);scene.collection.objects.link(o)
            o.hide_render=True
            snapshot.transform(mesh.matrix_world)
            target=Vector((0,0,.57)); zoom=1
            if "Finger" in action.name:
                hand=rig.matrix_world@rig.pose.bones["mixamorig:LeftHand"].head
                tip=rig.matrix_world@rig.pose.bones["mixamorig:LeftHandMiddle3"].tail
                target=hand.lerp(tip,.60);zoom=6.7
            if "Head" in action.name:
                target=Vector((0,0,.845));zoom=2.65
            if "Shoulder" in action.name:target=Vector((0,0,.81));zoom=1.4
            # An oblique viewpoint keeps the glove's finger spread and curled depth visible.
            o.rotation_mode="QUATERNION";o.rotation_quaternion=Quaternion((0,0,1),radians(25))
            o.scale=(zoom,)*3
            o.location=-(o.rotation_quaternion@(zoom*target))
            cells.append((row,column,o))
        labels.append(action.name)
    camdata=bpy.data.cameras.new("Review");camdata.type="ORTHO"
    camdata.ortho_scale=1.24
    camera=bpy.data.objects.new("Review",camdata);scene.collection.objects.link(camera)
    camera.location=(0,-12,0);camera.rotation_euler=(Vector((0,1,0))).to_track_quat("-Z","Y").to_euler()
    scene.camera=camera
    light=bpy.data.lights.new("Soft key","SUN");light.energy=1.7
    sun=bpy.data.objects.new("Soft key",light);scene.collection.objects.link(sun)
    sun.rotation_euler=Vector((.4,.85,-.65)).to_track_quat("-Z","Y").to_euler()
    scene.world=bpy.data.worlds.new("ReviewWorld");scene.world.color=(.52,.52,.52)
    scene.render.engine="CYCLES";scene.cycles.samples=4;scene.cycles.max_bounces=2
    scene.view_settings.view_transform="Standard";scene.render.resolution_percentage=100
    size=320
    scene.render.resolution_x=size;scene.render.resolution_y=size
    canvas=np.zeros((size*len(actions),size*4,4),dtype=np.float32)
    with TemporaryDirectory(dir=folder) as temp:
        for row,column,obj in cells:
            obj.hide_render=False
            scene.render.filepath=str(Path(temp)/"panel.png")
            bpy.ops.render.render(write_still=True)
            img=bpy.data.images.load(scene.render.filepath,check_existing=False)
            pixels=np.empty(size*size*4,dtype=np.float32)
            img.pixels.foreach_get(pixels)
            y=(len(actions)-1-row)*size;x=column*size
            canvas[y:y+size,x:x+size]=pixels.reshape(size,size,4)
            bpy.data.images.remove(img)
            obj.hide_render=True
    sheet=bpy.data.images.new("Motion review",size*4,size*len(actions),float_buffer=True)
    sheet.pixels.foreach_set(canvas.ravel())
    scene.render.filepath=str(SOURCE/"Review"/(name+"-motion.png"))
    sheet.save_render(scene.render.filepath,scene=scene)
    print(name,labels)
if __name__=="__main__":
    names=sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else NAMES
    for n in names:capture(n)

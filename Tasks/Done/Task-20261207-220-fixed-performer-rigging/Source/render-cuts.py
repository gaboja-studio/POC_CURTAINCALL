"""Render the five cumulative damage states from the same camera in one row."""
import bpy
import sys
from pathlib import Path
from mathutils import Vector
HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))
from prepare import SOURCE,NAMES

def render(name,mode):
    folder=SOURCE/name
    source=folder/(name+("-cuts.blend" if mode=="rig" else "-cut-study.blend"))
    bpy.ops.wm.open_mainfile(filepath=str(source),load_ui=False)
    scene=bpy.context.scene
    for o in scene.objects:o.hide_render=True
    rigs=[o for o in scene.objects if o.type=="ARMATURE"]
    for rig in rigs:rig.data.pose_position="REST"
    width=.82
    for i in range(5):
        original=scene.objects[f"Stage{i}"]
        deps=bpy.context.evaluated_depsgraph_get()
        mesh=bpy.data.meshes.new_from_object(original.evaluated_get(deps),depsgraph=deps)
        show=bpy.data.objects.new("ReviewStage"+str(i),mesh)
        scene.collection.objects.link(show)
        show.matrix_world=original.matrix_world.copy()
        show.location.x+=(i-2)*width
    scene.render.engine="CYCLES"
    scene.cycles.samples=4;scene.cycles.max_bounces=2
    scene.world=bpy.data.worlds.new("ReviewWorld")
    scene.world.color=(.34,.34,.34)
    light=bpy.data.lights.new("ReviewSun","SUN");light.energy=2.0
    sun=bpy.data.objects.new("ReviewSun",light);scene.collection.objects.link(sun)
    sun.rotation_euler=Vector((.4,.9,-1)).to_track_quat("-Z","Y").to_euler()
    lens=bpy.data.cameras.new("ReviewCamera");lens.type="ORTHO";lens.ortho_scale=4.18
    cam=bpy.data.objects.new("ReviewCamera",lens);scene.collection.objects.link(cam)
    cam.location=(.2,-4.2,.20);cam.rotation_euler=(Vector((0,0,.5))-cam.location).to_track_quat("-Z","Y").to_euler()
    scene.camera=cam;scene.render.resolution_percentage=100
    scene.render.resolution_x=1500;scene.render.resolution_y=430
    scene.view_settings.view_transform="Standard"
    scene.render.filepath=str(SOURCE/"Review"/(name+"-"+mode+"-stages.png"))
    bpy.ops.render.render(write_still=True)
if __name__=="__main__":
    args=sys.argv[sys.argv.index("--")+1:]
    for n in args[1:] or NAMES: render(n,args[0])

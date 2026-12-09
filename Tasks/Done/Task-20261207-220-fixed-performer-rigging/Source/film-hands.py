"""Render the full Blender finger curl from the final skinned mesh at a fixed camera angle."""
import sys
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
ART = ROOT / "Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~"
FRAMES = ROOT / "Library/PerformerHtmlReview/Hands"


def film(name):
    bpy.ops.wm.open_mainfile(filepath=str(ART / name / f"{name}-cuts.blend"), load_ui=False)
    scene = bpy.context.scene
    body = scene.objects["Stage0"]
    rig = next(o for o in scene.objects if o.type == "ARMATURE")
    for obj in scene.objects:
        obj.hide_render = obj != body and obj != rig
    rig.animation_data.action = None
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    action = bpy.data.actions["QA_FingerCurl"]
    rig.animation_data.action = action
    if action.slots:
        rig.animation_data.action_slot = action.slots[0]
    scene.frame_start, scene.frame_end = map(int, action.frame_range)
    scene.frame_set(scene.frame_start)
    palm = rig.matrix_world @ rig.pose.bones["mixamorig:LeftHand"].head
    tip = rig.matrix_world @ rig.pose.bones["mixamorig:LeftHandMiddle3"].tail
    forward = (tip-palm).normalized()
    spread = rig.matrix_world.to_3x3() @ (rig.pose.bones["mixamorig:LeftHandIndex1"].head -
                                         rig.pose.bones["mixamorig:LeftHandPinky1"].head)
    radial = (spread - forward*spread.dot(forward)).normalized()
    normal = forward.cross(radial).normalized()
    scene.frame_set((scene.frame_start+scene.frame_end)//2)
    curled = rig.matrix_world @ rig.pose.bones["mixamorig:LeftHandMiddle3"].tail
    if (curled-tip).dot(normal)<0:
        normal.negate()
    scene.frame_set(scene.frame_start)
    target = palm.lerp(tip, .53)
    cam = bpy.data.objects.new("Hand camera", bpy.data.cameras.new("Hand camera"))
    scene.collection.objects.link(cam)
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = max(.16, (tip-palm).length * 1.85)
    cam.data.clip_start = .001
    scene.camera = cam
    light = bpy.data.lights.new("Glove light", "SUN")
    light.energy = 1.8
    sun = bpy.data.objects.new("Glove light", light)
    scene.collection.objects.link(sun)
    scene.world = bpy.data.worlds.new("Hand review")
    scene.world.color = (.44,.45,.48)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 4
    scene.cycles.max_bounces = 2
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = 480, 368
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    target_dir = FRAMES / name
    target_dir.mkdir(parents=True, exist_ok=True)
    for view, offset in (("palm", normal), ("side", (.85*radial + .40*forward + .27*normal).normalized())):
        cam.location = target + Vector(offset)
        cam.rotation_euler = (target-cam.location).to_track_quat("-Z","Y").to_euler()
        sun.rotation_euler = (-Vector(offset)+Vector((.20,.05,-.35))).to_track_quat("-Z","Y").to_euler()
        scene.render.filepath = str(target_dir / (view + "-"))
        bpy.ops.render.render(animation=True)


for character in sys.argv[sys.argv.index("--") + 1:]:
    film(character)

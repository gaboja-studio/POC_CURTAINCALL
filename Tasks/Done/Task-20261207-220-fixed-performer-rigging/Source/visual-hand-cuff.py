"""Render native textured cuffs at rest with all originally visible meshes and modifiers intact."""
import json
import runpy
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

audit = runpy.run_path(str(Path(__file__).with_name("visual-hand-audit.py")))


def capture(folder, name):
    bpy.ops.wm.open_mainfile(filepath=str(folder / f"{name}-rig.blend"), load_ui=False)
    scene = bpy.context.scene
    visible = [o for o in scene.objects if o.type == "MESH" and not o.hide_render]
    rig, = [o for o in scene.objects if o.type == "ARMATURE"]
    animation = rig.animation_data_create()
    animation.use_nla = False
    animation.action = None
    for pb in rig.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    animation.action = bpy.data.actions["QA_FingerCurl"]
    animation.action_slot = animation.action.slots[0]
    scene.frame_set(int(animation.action.frame_range[0]))
    qa = json.loads((folder / "pose-qa.json").read_text(encoding="utf-8"))
    _, camera, lamps, _ = audit["scene_setup"]()
    for obj in visible:
        obj.hide_render = False
    for side in ("Left", "Right"):
        spec = qa["replacement_hands"][side]
        normal = Vector(spec["palm_normal"]).normalized()
        radial = Vector(spec["radial_axis"]).normalized()
        wrist, distal, _, _ = audit["axes"](rig, side)
        up = radial.cross(normal).normalized()
        if up.dot(distal) < 0:
            up.negate()
        right = up.cross(normal).normalized()
        camera.rotation_euler = Matrix((right, up, normal)).transposed().to_euler()
        camera.location = wrist + up * 0.012 + normal * 1.5
        camera.data.ortho_scale = 0.12
        for lamp, aim in zip(lamps, [normal + up * 0.7 - right * 0.5, normal + right]):
            lamp.rotation_euler = (-aim).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(folder / (side + "-native-cuff.png"))
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    for path in map(Path, sys.argv[sys.argv.index("--") + 1:]):
        capture(path, next(path.glob("*-rig.blend")).name.removesuffix("-rig.blend"))

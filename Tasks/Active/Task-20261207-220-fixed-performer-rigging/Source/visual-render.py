"""Run with Blender in background mode: --python visual-render.py -- <scratch-directory>."""
import hashlib
import sys
from pathlib import Path

import bpy
from mathutils import Vector

SOURCE = Path(__file__).resolve().parents[4] / "Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~"
VIEWS = {"front": (0, -1, 0), "left": (1, 0, 0), "rear": (0, 1, 0), "right": (-1, 0, 0)}
HAND_X = {"Penguin": 0.292, "Seal": 0.318, "Cat": 0.286, "Monkey": 0.307}


def render_character(name, output):
    folder = SOURCE / name
    bpy.ops.wm.open_mainfile(filepath=str(folder / f"{name}-source.blend"), load_ui=False)
    scene = bpy.context.scene
    meshes = [obj for obj in scene.objects if obj.type == "MESH"]
    points = [obj.matrix_world @ v.co for obj in meshes for v in obj.data.vertices]
    low, high = [Vector([op(p[i] for p in points) for i in range(3)]) for op in (min, max)]
    center = (low + high) / 2
    height = high.z - low.z
    originals = {hashlib.sha256(p.read_bytes()).digest() for p in (folder / "Original").rglob("*.jpg")}
    used = set()
    materials = {slot.material for obj in meshes for slot in obj.material_slots}
    for material in materials:
        nodes = material.node_tree.nodes
        bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
        texture = bsdf.inputs["Base Color"].links[0].from_node
        image = texture.image
        assert texture.type == "TEX_IMAGE" and image.packed_file and min(image.size) > 0
        used.add(hashlib.sha256(image.packed_file.data).digest())
        # Keep the source UVs and albedo. Add soft diffuse relief under studio lighting.
        diffuse = nodes.new("ShaderNodeBsdfDiffuse")
        emission = nodes.new("ShaderNodeEmission")
        emission.inputs["Strength"].default_value = 0.71
        diffuse.inputs["Roughness"].default_value = 0.5
        add = nodes.new("ShaderNodeAddShader")
        links = material.node_tree.links
        links.new(texture.outputs["Color"], diffuse.inputs["Color"])
        links.new(texture.outputs["Color"], emission.inputs["Color"])
        links.new(emission.outputs[0], add.inputs[0])
        links.new(diffuse.outputs[0], add.inputs[1])
        surface = next(n for n in nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output)
        links.new(add.outputs[0], surface.inputs["Surface"])
    if used != originals:
        raise ValueError(f"{name}: packed albedo differs from Original JPG files")
    print(f"Verified {name}: {len(used)} packed original textures", flush=True)

    cam_data = bpy.data.cameras.new("Review")
    cam_data.type = "ORTHO"
    camera = bpy.data.objects.new("Review", cam_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    sun_data = bpy.data.lights.new("Review key", "SUN")
    sun_data.energy = 1.2
    light = bpy.data.objects.new("Review key", sun_data)
    scene.collection.objects.link(light)
    scene.world = None
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 12
    scene.cycles.max_bounces = 1
    scene.cycles.use_denoising = False
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    for view in [*VIEWS, "right-hand", "left-hand"]:
        direction = Vector(VIEWS.get(view, VIEWS["front"]))
        target = center.copy()
        is_hand = view.endswith("-hand")
        if is_hand:
            sign = 1 if view == "left-hand" else -1
            target.x += sign * HAND_X[name] * height
            target.z -= 0.01 * height
        cam_data.ortho_scale = height * (0.19 if is_hand else 1.07)
        camera.location = target + direction * (3 * height)
        camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
        towards_key = direction + Vector((0, 0, 1.1)) + Vector((direction.y, -direction.x, 0)) * 0.5
        light.rotation_euler = (-towards_key).to_track_quat("-Z", "Y").to_euler()
        scene.render.resolution_x = scene.render.resolution_y = 600 if is_hand else 900
        scene.render.filepath = str(output / f"{name}-{view}.png")
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    output = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
    output.mkdir(parents=True, exist_ok=True)
    for name in HAND_X:
        render_character(name, output)

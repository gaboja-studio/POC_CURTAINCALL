"""Run in Blender on Seal-cuts.blend with -- <output directory>."""
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector


OUT = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
OUT.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
body = bpy.data.objects["Stage0"]
for obj in list(scene.objects):
    if obj.type == "MESH" and obj != body:
        bpy.data.objects.remove(obj, do_unlink=True)
body.hide_render = body.hide_viewport = False
body.hide_set(False)
for obj in scene.objects:
    if obj.type == "ARMATURE":
        obj.data.pose_position = "REST"
        obj.hide_set(True)


def fold(x, z, center, level, slope, length, width):
    """A tapered shadow plane and its shallower, light-facing lip."""
    along = (x - center) / length
    taper = np.maximum(0, 1 - abs(along))
    across = (z - level - slope * (x - center)) / (width * (.35 + .65 * taper))
    shadow = np.clip(1 - abs(across), 0, 1)
    lip = np.clip(1 - abs(across - 1.25) * .75, 0, 1)
    return taper * (.23 * lip - .42 * shadow)


def fabric_tone(part, x, y, z):
    # Mirror placement, with a small offset between the two garment panels.
    outer = abs(x)
    offset = .007 if part in (3, 6) else 0
    if part in (2, 3):
        amount = fold(outer,z,.10,.28+offset,-.38,.082,.029)
        amount += fold(outer,z,.13,.238+offset,.53,.051,.017)
        amount += fold(outer,z,.139,.152,.64,.044,.013)
    elif part in (5, 6):
        amount = fold(outer,z,.207,.631+offset,.25,.053,.015)
        amount += fold(outer,z,.225,.609+offset,-.56,.035,.012)
    else:
        amount = fold(outer,z,.083,.578,.61,.044,.014)
    # Ease across the flank so the detail reads from the rear as well.
    return 1 + amount * (.78 + .22 * np.clip(-y * 13, -1, 1))


def dress_texture(slot_index, part):
    mesh = body.data
    uv = mesh.uv_layers["UVMap"].data
    mat = body.material_slots[slot_index].material
    tex = mat.node_tree.nodes.get("Image Texture")
    original = tex.image
    w, h = original.size
    tone = np.ones((h, w), dtype=np.float32)
    for tri in mesh.loop_triangles:
        if tri.material_index != slot_index:
            continue
        a,b,c = np.array([uv[i].uv[:] for i in tri.loops]) * (w,h) - .5
        left, bottom = np.maximum(0, np.ceil(np.minimum(np.minimum(a,b),c))).astype(int)
        right, top = np.minimum((w-1,h-1), np.floor(np.maximum(np.maximum(a,b),c))).astype(int)
        den = (b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
        if right < left or top < bottom or abs(den) < 1.e-6:
            continue
        yy, xx = np.ogrid[bottom:top+1,left:right+1]
        u = ((b[1]-c[1])*(xx-c[0])+(c[0]-b[0])*(yy-c[1]))/den
        v = ((c[1]-a[1])*(xx-c[0])+(a[0]-c[0])*(yy-c[1]))/den
        inside = (u>=0)&(v>=0)&(u+v<=1)
        pts = np.array([mesh.vertices[i].co[:] for i in tri.vertices])
        coords = [u*aa + v*bb + (1-u-v)*cc for aa,bb,cc in pts.T]
        local = tone[bottom:top+1,left:right+1]
        local[inside] = fabric_tone(part,*coords)[inside]
    rgba = np.empty(w*h*4, dtype=np.float32)
    original.pixels.foreach_get(rgba)
    rgba = rgba.reshape(h,w,4)
    rgba[:,:,:3] *= tone[:,:,None]
    image = bpy.data.images.new(f"Seal fabric {part} - fold study", w,h, alpha=False)
    image.pixels.foreach_set(rgba.ravel())
    image.pack()
    tex.image = image


camera = bpy.data.objects.new("Study camera", bpy.data.cameras.new("Study camera"))
scene.collection.objects.link(camera)
scene.camera = camera
camera.data.type = "ORTHO"
camera.data.ortho_scale = 1.12
scene.render.engine = "CYCLES"
scene.cycles.samples = 8
scene.cycles.use_denoising = True
scene.world = bpy.data.worlds.new("Studio grey")
scene.world.use_nodes = True
tree = scene.world.node_tree
bg = next((n for n in tree.nodes if n.type == 'BACKGROUND'), None) or tree.nodes.new('ShaderNodeBackground')
output = next((n for n in tree.nodes if n.type == 'OUTPUT_WORLD'), None) or tree.nodes.new('ShaderNodeOutputWorld')
tree.links.new(bg.outputs[0], output.inputs['Surface'])
bg.inputs[0].default_value = (.24,.26,.29,1)
bg.inputs[1].default_value = .8
key = bpy.data.objects.new("Softbox", bpy.data.lights.new("Softbox","AREA"))
scene.collection.objects.link(key)
key.location = (-2,-3,3.7)
key.rotation_euler = (Vector((0,0,.6))-key.location).to_track_quat("-Z","Y").to_euler()
key.data.energy = 270
key.data.shape = 'DISK'
key.data.size = 2.0
scene.view_settings.view_transform = "AgX"
scene.render.film_transparent = False
scene.render.resolution_x, scene.render.resolution_y = 660,800
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.line_thickness_mode = "ABSOLUTE"
scene.render.line_thickness = 1
style = bpy.context.view_layer.freestyle_settings.linesets
line = style[0] if style else style.new("Outer contour")
for edge in ("silhouette","border","crease","edge_mark","contour","external_contour",
             "material_boundary","suggestive_contour","ridge_valley"):
    setattr(line, "select_"+edge, edge == "external_contour")
if not line.linestyle:
    line.linestyle = bpy.data.linestyles.new("Seal silhouette")
line.linestyle.color = (.018,.014,.022)
line.linestyle.thickness = 2.6


def point_camera(direction):
    direction = Vector(direction).normalized()
    camera.location = Vector((0,0,.50)) + 3*direction
    camera.rotation_euler = (-direction).to_track_quat("-Z","Y").to_euler()


def capture(label):
    for view, direction in (("front",(.12,-1,.035)), ("back",(.58,1,.06))):
        point_camera(direction)
        scene.render.filepath = str(OUT / f"{view}-{label}.png")
        bpy.ops.render.render(write_still=True)


scene.render.use_freestyle = False
capture("before")
body.data.calc_loop_triangles()
for index, slot in enumerate(body.material_slots):
    for part in (1,2,3,5,6):
        if slot.name.endswith(f"part_{part}_basecolor"):
            dress_texture(index, part)
scene.render.use_freestyle = True
capture("after")
point_camera((.12,-1,.035))
scene.render.filepath = "//seal-review.png"
bpy.context.preferences.filepaths.save_version = 0
print("Study mesh triangles:",len(body.data.loop_triangles), flush=True)
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/"Seal-style-study.blend"),compress=True)

"""Export the four approved Blender studies for the existing fixed-performer importer.

Run Blender in background with --python-exit-code 1. Output is staged in
Library/Atelier235. Copy the four matching FBX and PNG files together, then run
the existing FixedPerformerBuilder for the same four catalog prefabs.
"""
import sys
from pathlib import Path
import importlib.util
import bpy
from mathutils import Vector
from collections import defaultdict

ROOT = Path(__file__).resolve().parents[4]
LEGACY = ROOT / "Tasks/Done/Task-20261207-220-fixed-performer-rigging/Source"
sys.dont_write_bytecode = True
sys.path.insert(0, str(LEGACY))
from cutmesh import polygons, split, surfaces
spec = importlib.util.spec_from_file_location("sections", LEGACY / "build-cuts.py")
sections = importlib.util.module_from_spec(spec)
spec.loader.exec_module(sections)
OUT = ROOT / "Library/Atelier235"
OUT.mkdir(parents=True, exist_ok=True)


def sections_for(name, pieces):
    all_faces = []
    groups = defaultdict(list)
    for o in pieces:
        faces = polygons([o])
        all_faces.extend(faces)
        key = int(o.name[:2])
        # Hair, collar and lapels should stay with the trunk even during an amputation.
        if key in (30, 31, 32):
            groups["legs"].extend(faces)
        elif key in (11, 20, 21, 22, 23, 24, 25):
            groups["arms"].extend(faces)
        else:
            groups["core"].extend(faces)
    points = [c.p for _, face in all_faces for c in face]
    bottom = min(v.z for v in points)
    height = max(v.z for v in points) - bottom
    bounds = bottom, height, 0.
    body = list(all_faces)
    parts = dict(Stage0=body)
    centers = []
    for i in range(4):
        key = "legs" if i < 2 else "arms"
        # Both trouser legs meet along the centerline just above the upper cut.
        # Choose the leg by face, not by clipping along that shared centerline.
        side = 1 if i % 2 == 0 else -1
        if i < 2:
            high = lambda p: .3915 - p.z
            mid = lambda p: .2485 - p.z
            selected, other = [], []
            for face in groups[key]:
                (selected if side * sum(v.p.x for v in face[1]) > 0 else other).append(face)
        else:
            high, mid = sections.fields(i, (0., 1., 0.))
            selected, other = groups[key], []
        cloth = 8 if name == "Penguin" and i < 2 else 12 if name == "Seal" and i >= 2 else None
        full, rest, cap_full, cap_body = split(selected, high, name+str(i)+" proximal", cloth)
        end, upper, cap_end, cap_upper = split(full, mid, name+str(i)+" distal", cloth)
        groups[key] = rest + other
        centers.append([sum((v.p for _, tri in cap for v in tri), Vector()) / (len(cap)*3)
                        for cap in (cap_body, cap_upper)])
        parts.update({f"Upper{i}": upper, f"Lower{i}": end, f"End{i}": cap_body,
                      f"MidEnd{i}": cap_upper, f"Loose{i}": full + cap_full, f"Tip{i}": end + cap_end})
        body = groups["core"] + groups["arms"] + groups["legs"]
        parts[f"Stage{i+1}"] = body + sum((parts[f"End{j}"] for j in range(i+1)), [])
    parts["Torso"] = body
    print(name, "triangles", len(all_faces), "bounds", bounds, "cuts",
          [[tuple(round(a, 3) for a in v) for v in c] for c in centers], flush=True)
    return parts, centers, bounds


def layout(objects):
    materials = sorted({obj.data.materials[p.material_index] for obj in objects
                        for p in obj.data.polygons}, key=lambda m: m.name)
    print("materials", len(materials), flush=True)
    assert len(materials) <= 32
    for obj in objects:
        me = obj.data
        # The five-finger gloves are the only dense, smooth surfaces. Keep their
        # UV charts continuous to avoid vertex splits across every finger triangle.
        if obj.name.startswith("24 "):
            m = materials.index(me.materials[0])
            uv = me.uv_layers[0]
            me.uv_layers.active_index = 0
            left = Vector((4*(m % 4) + 1.5, 2*(m // 4) + 1.5))
            low = Vector([min(l.uv[i] for l in uv.data) for i in range(2)])
            high = Vector([max(l.uv[i] for l in uv.data) for i in range(2)])
            center = (low + high)*.5
            scale = .72 / max(.0001, *(high-low))
            for loop in uv.data:
                loop.uv = (left + scale * (loop.uv-center)) / 16
            continue
        while me.uv_layers:
            me.uv_layers.remove(me.uv_layers[0])
        uv = me.uv_layers.new(name="UVMap")
        panel = me.color_attributes["Panel"].data
        for face in me.polygons:
            m = materials.index(me.materials[face.material_index])
            step = max(0, min(7, round((panel[face.loop_start].color[0] - .76) / .045)))
            x, y = 4*(m % 4) + step % 4, 2*(m // 4) + step // 4
            axis = face.normal.orthogonal().normalized()
            axis2 = face.normal.cross(axis)
            offsets = [me.vertices[i].co - face.center for i in face.vertices]
            duv = [Vector((v.dot(axis), v.dot(axis2))) for v in offsets]
            scale = min(7., .355 / max(.0001, *(max(abs(d.x), abs(d.y)) for d in duv)))
            for l, d in zip(face.loop_indices, duv):
                uv.data[l].uv = (Vector((x+.5, y+.5)) + scale*d) / 16
    return materials


def build(name, probe):
    source = sections.SOURCE / name / (name+"-Atelier.blend")
    bpy.ops.wm.open_mainfile(filepath=str(source), load_ui=False, use_scripts=False)
    rig = bpy.data.objects[name+" Rig"]
    rig.data.pose_position = "REST"
    objects = [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.hide_render]
    assert len(rig.data.bones) == 52 and all(o.find_armature() == rig for o in objects)
    print(name, [o.name.split("•")[-1].strip()[:25] for o in objects], flush=True)
    for o in list(bpy.context.scene.objects):
        if o.type == "MESH" and o not in objects:
            bpy.data.objects.remove(o, do_unlink=True)
    bpy.context.view_layer.update()
    materials = layout(objects)
    parts, centers, bounds = sections_for(name, objects)
    if probe:
        return
    stem = "Atelier"+name
    bake(materials, stem)
    for obj in objects:
        obj.hide_set(True)
    outputs = []
    for key, faces in parts.items():
        mesh = surfaces(key, [("CutLining" if m == "CutLining" else stem, v) for m, v in faces], rig)
        sections.wound_channels(mesh, centers, bounds)
        assert mesh.name == key and len(mesh.data.uv_layers) == 6
        assert all(v.groups for v in mesh.data.vertices)
        outputs.append(mesh)
    assert len(outputs) == 30
    bpy.ops.object.select_all(action="DESELECT")
    for obj in outputs + [rig]:
        obj.hide_set(False)
        obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(filepath=str(OUT / (name+".fbx")), use_selection=True,
        object_types={"ARMATURE", "MESH"}, add_leaf_bones=False, bake_anim=False,
        use_armature_deform_only=False, apply_unit_scale=True, mesh_smooth_type="FACE",
        path_mode="STRIP", axis_forward="-Z", axis_up="Y")

def bake(materials, stem):
    """Sample the actual procedural base color in eight facet tones per textile."""
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 1
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 0
    scene.render.bake.use_selected_to_active = False
    colors = bpy.data.images.new(stem, width=2048, height=2048, alpha=False)
    colors.colorspace_settings.name = 'sRGB'
    me = bpy.data.meshes.new("Swatches")
    verts, faces, offsets = [], [], []
    for m in range(len(materials)):
        for step in range(8):
            x, y = 4*(m % 4) + step % 4, 2*(m // 4) + step // 4
            faces.append(tuple(range(len(verts), len(verts)+4)))
            for dx, dy in ((0, 0), (1, 0), (1, 1), (0, 1)):
                verts.append(((x+dx)/7., (y+dy)/7., 0.))
                offsets.append(((x+dx)/16., (y+dy)/16.))
    me.from_pydata(verts, [], faces)
    me.update()
    for mat in materials:
        me.materials.append(mat)
        tree = mat.node_tree
        output = next(n for n in tree.nodes if n.type == "OUTPUT_MATERIAL")
        bs = next(n for n in tree.nodes if n.type == "BSDF_PRINCIPLED")
        emission = tree.nodes.new("ShaderNodeEmission")
        tree.links.new(bs.inputs["Base Color"].links[0].from_socket, emission.inputs[0])
        tree.links.new(emission.outputs[0], output.inputs["Surface"])
        target = tree.nodes.new("ShaderNodeTexImage")
        target.image = colors
        tree.nodes.active = target
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", [v for pair in offsets for v in pair])
    tints = me.color_attributes.new(name="Panel", domain="CORNER", type="FLOAT_COLOR")
    for p in me.polygons:
        p.material_index = p.index // 8
        for l in p.loop_indices:
            tints.data[l].color = (.76 + .045 * (p.index % 8),) * 3 + (1.,)
    obj = bpy.data.objects.new("Swatches", me)
    scene.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.bake(type="EMIT", margin=0)
    colors.filepath_raw = str(OUT / (stem+".png"))
    colors.file_format = 'PNG'
    colors.save()
    bpy.data.objects.remove(obj, do_unlink=True)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    for animal in [a for a in args if a != "probe"] or sections.NAMES:
        build(animal, "probe" in args)

"""Build the lower-poly game models from the last approved skinned cut meshes.

Run in Blender background mode with --python-exit-code 1, optionally followed
by -- and performer names. Source rigs, FBX import GUIDs and cut caps are retained.
"""
import json
import math
import runpy
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.kdtree import KDTree

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE))
from prepare import SOURCE, NAMES

export_game = runpy.run_path(str(HERE / "build-cuts.py"))["export_game"]
PARTS = ["Torso", *(f"Stage{i}" for i in range(5)),
         *(f"{prefix}{i}" for prefix in ("Upper", "Lower", "End", "MidEnd", "Loose", "Tip") for i in range(4))]
# Trousers terminate at different heights in the four costume drawings.
TROUSER = {"Penguin": (.075, .49, 8), "Cat": (.085, .47, 7),
           "Monkey": (.082, .48, 7), "Seal": (.095, .48, 8)}


def coordinates(mesh):
    points = np.empty((len(mesh.vertices), 3), dtype=np.float32)
    mesh.vertices.foreach_get("co", points.ravel())
    return points


def cut_tree(objects):
    coords = {tuple(v.co) for name, obj in objects.items() if name.startswith(("End", "MidEnd"))
              for v in obj.data.vertices}
    tree = KDTree(len(coords))
    for i, point in enumerate(sorted(coords)):
        tree.insert(point, i)
    tree.balance()
    return tree


def fit_trousers(points, name):
    bottom, top, sides = TROUSER[name]
    zmin = float(points[:, 2].min())
    height = float(np.ptp(points[:, 2]))
    mid = float((points[:, 0].min() + points[:, 0].max()) / 2)
    levels = np.linspace(bottom, top, 19)
    centers = {}
    for sign in (-1, 1):
        row = []
        for level in levels:
            section = points[(np.abs((points[:, 2] - zmin) / height - level) < .025) &
                             ((points[:, 0] - mid) * sign > .012 * height) &
                             (np.abs(points[:, 0] - mid) < .204 * height)]
            if len(section) < 4:
                raise ValueError("Missing trouser cross section")
            low, high = np.percentile(section[:, :2], (3, 97), axis=0)
            row.append([*(.5 * (low + high)), *(.5 * (high - low))])
        centers[sign] = np.array(row)

    def shape(point, clearance):
        x, y, z = point
        level = (z - zmin) / height
        if not bottom < level < top or abs(x - mid) > .204 * height:
            return
        sign = 1 if x > mid else -1
        cx, cy, rx, ry = (np.interp(level, levels, column) for column in centers[sign].T)
        angle = math.atan2((y - cy) / ry, (x - cx) / rx)
        half = math.pi / sides
        scale = math.cos(half) / math.cos((angle + half) % (2 * half) - half)
        fade = max(0., min(1., (level - bottom) / .035, (top - level) / .045,
                            (clearance / height - .010) / .022))
        point.x = cx + (x - cx) * (1 + fade * (scale - 1))
        point.y = cy + (y - cy) * (1 + fade * (scale - 1))
    return height, shape


def count(mesh):
    mesh.calc_loop_triangles()
    return len(mesh.loop_triangles)


def simplify(obj, tree, height, shape):
    mesh = obj.data
    before = count(mesh)
    if obj.name.startswith(("End", "MidEnd")):
        return [before, before]
    group_names = [g.name for g in obj.vertex_groups]
    rig = obj.find_armature()
    to_local = obj.matrix_world.inverted() @ rig.matrix_world
    elbows = [to_local @ rig.data.bones[f"mixamorig:{side}ForeArm"].head_local for side in ("Left", "Right")]
    def hand(v):
        return any("Hand" in group_names[g.group] and g.weight > .002 for g in v.groups)

    # Keep UV islands closed on the base color atlas. The other five UV sets are
    # geometric distance fields; the native collapse interpolates all six.
    atlas = mesh.uv_layers[0]
    seen, locked = {}, set()
    for loop in mesh.loops:
        index = loop.vertex_index
        uv = tuple(round(a, 5) for a in atlas.data[loop.index].uv)
        if seen.setdefault(index, uv) != uv:
            locked.add(index)
    mats = {}
    for face in mesh.polygons:
        for i in face.vertices:
            if mats.setdefault(i, face.material_index) != face.material_index:
                locked.add(i)

    bpy.ops.object.select_all(action="DESELECT")
    obj.hide_set(False)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.context.tool_settings.mesh_select_mode = (True, False, False)
    # Capture the exact geometry and weights at the two cut levels and in the gloves.
    frozen = set()
    for v in mesh.vertices:
        distance = tree.find(v.co)[2]
        # A loaded elbow is checked in cross-section while the performer sways
        # on one hand. Keep both sides of the bend and its support loops intact.
        protected = (hand(v) or distance < height * .010 or
                     any((v.co - elbow).length < height * .085 for elbow in elbows))
        if protected:
            frozen.add(tuple(v.co))
        else:
            shape(v.co, distance)
        v.select = not protected and v.index not in locked
    for edge in mesh.edges:
        edge.select = all(mesh.vertices[i].select for i in edge.vertices)
    for face in mesh.polygons:
        face.select = all(mesh.vertices[i].select for i in face.vertices)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.decimate(ratio=.32)
    bpy.ops.object.mode_set(mode="OBJECT")

    # Retain imported custom normals on hands and caps; use the surviving
    # geometric face planes on the costume and mask.
    mesh.update()
    normals = [n.vector.copy() for n in mesh.corner_normals]
    hand_vertices = {v.index for v in mesh.vertices if hand(v)}
    for face in mesh.polygons:
        if mesh.materials[face.material_index].name == "CutLining" or any(i in hand_vertices for i in face.vertices):
            continue
        for loop in face.loop_indices:
            normals[loop] = face.normal
    mesh.normals_split_custom_set(normals)
    missing = frozen.difference(tuple(v.co) for v in mesh.vertices)
    if missing:
        raise ValueError(f"{obj.name}: {len(missing)} protected positions moved")
    for v in mesh.vertices:
        influences = sorted(((g.weight, g.group) for g in v.groups if g.weight > 0), reverse=True)
        total = sum(weight for weight, _ in influences[:4])
        if not influences:
            raise ValueError(f"{obj.name}: unweighted vertex")
        if len(influences) <= 4 and abs(1 - total) < .00001:
            continue
        for weight, group in influences[4:]:
            obj.vertex_groups[group].remove([v.index])
        for weight, group in influences[:4]:
            obj.vertex_groups[group].add([v.index], weight / total, 'REPLACE')
    assert len(mesh.uv_layers) == 6
    return [before, count(mesh)]


def build(name):
    folder = SOURCE / name
    bpy.ops.wm.open_mainfile(filepath=str(folder / f"{name}-cuts.blend"), load_ui=False)
    objects = {part: bpy.context.scene.objects[part] for part in PARTS}
    stage = objects["Stage0"]
    rig = stage.find_armature()
    tree = cut_tree(objects)
    height, shape = fit_trousers(coordinates(stage.data), name)
    visibility = {key: obj.hide_get() for key, obj in objects.items()}
    stats = {key: simplify(obj, tree, height, shape) for key, obj in objects.items()}
    # The original sleeves carry some spine and clavicle weight at the elbow.
    # Those bones pull the sleeve inward when the entire body hangs off one hand.
    # Apply the same correction to every copy, including both faces of a cut.
    for obj in objects.values():
        to_local = obj.matrix_world.inverted() @ rig.matrix_world
        groups = obj.vertex_groups
        for side in ("Left", "Right"):
            arm_names = {f"mixamorig:{side}Arm", f"mixamorig:{side}ForeArm"}
            arm_groups = {g.index for g in groups if g.name in arm_names}
            center = to_local @ rig.data.bones[f"mixamorig:{side}ForeArm"].head_local
            for v in obj.data.vertices:
                distance = (v.co - center).length / height
                if distance >= .085:
                    continue
                ws = [(g.group, g.weight) for g in v.groups if g.weight > 0]
                arm_weight = sum(w for i, w in ws if i in arm_groups)
                if arm_weight < .15 or arm_weight > .99999:
                    continue
                t = min(1., (.085 - distance) / .035)
                retain = 1 - .90 * t * t * (3 - 2 * t)
                adjusted = [(i, w if i in arm_groups else w * retain) for i, w in ws]
                total = sum(w for _, w in adjusted)
                for i, w in adjusted:
                    groups[i].add([v.index], w / total, 'REPLACE')
    for key, obj in objects.items():
        obj.hide_set(visibility[key])
    bpy.context.preferences.filepaths.save_version = 0
    dest = folder / f"{name}-faceted.blend"
    bpy.ops.wm.save_as_mainfile(filepath=str(dest), compress=True)
    export_game(name, folder, list(objects.values()), rig)
    review = SOURCE / "Review" / "Geometry-study"
    review.mkdir(exist_ok=True)
    (review / f"{name}-triangles.json").write_text(json.dumps(stats, indent=2), encoding="utf8")
    print(name, stats["Stage0"], flush=True)


if __name__ == "__main__":
    for character in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else NAMES):
        build(character)

"""Offline hand inspection. Blender -b --disable-autoexec -P visual-hand-audit.py -- <rig.blend> <empty output folder>.
Only evaluated triangles are copied into the inspection scene. Never saves a blend.
"""
import hashlib
import json
import math
import sys
from collections import Counter
from pathlib import Path

import bpy
import bmesh
import numpy as np
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

DIGITS = ("Thumb", "Index", "Middle", "Ring", "Pinky")
SIDES = ("Left", "Right")
PREFIX = "mixamorig:"


def bone_point(rig, side, name, end=False):
    bone = rig.pose.bones[PREFIX + side + "Hand" + name]
    return rig.matrix_world @ (bone.tail if end else bone.head)


def axes(rig, side):
    wrist = bone_point(rig, side, "")
    distal = (bone_point(rig, side, "Middle3", True) - wrist).normalized()
    radial = bone_point(rig, side, "Index1") - bone_point(rig, side, "Pinky1")
    radial = (radial - distal * radial.dot(distal)).normalized()
    palm = distal.cross(radial) * (1 if side == "Left" else -1)
    return wrist, distal, radial, palm.normalized()


def sample(rig, side, objects, frame, selection=None, declared=None):
    if frame is not None:
        bpy.context.scene.frame_set(frame)
    graph = bpy.context.evaluated_depsgraph_get()
    wrist, distal, radial, palm = axes(rig, side) if selection is None else selection["axes"]
    if declared and selection is None:
        palm = Vector(declared["palm_normal"]).normalized()
        radial = Vector(declared["radial_axis"]).normalized()
        orthogonal = radial.cross(palm).normalized()
        distal = orthogonal if orthogonal.dot(distal) >= 0 else -orthogonal
    choice = {} if selection is None else selection["triangles"]
    length = (bone_point(rig, side, "Middle3", True) - wrist).length
    points, faces, labels, smooth = [], [], [], []
    original_edges = []
    for obj in objects:
        ev = obj.evaluated_get(graph)
        mesh = ev.data
        mesh.calc_loop_triangles()
        coords = [ev.matrix_world @ v.co for v in mesh.vertices]
        if selection is None:
            # Keep the wrist cuff plus the entire hand. Omit the arm and body even in the end-on view.
            selected = []
            for tri in mesh.loop_triangles:
                delta = sum((coords[i] - wrist for i in tri.vertices), Vector()) / 3
                if (-0.42 * length < delta.dot(distal) < 1.50 * length
                        and abs(delta.dot(radial)) < 0.95 * length
                        and abs(delta.dot(palm)) < 0.85 * length):
                    selected.append(tri.index)
            choice[obj.name] = selected
        remap = {}
        for index in choice[obj.name]:
            tri = mesh.loop_triangles[index]
            indices = []
            votes = Counter()
            for i in tri.vertices:
                if i not in remap:
                    remap[i] = len(points)
                    points.append(coords[i])
                indices.append(remap[i])
                for group in mesh.vertices[i].groups:
                    label = obj.vertex_groups[group.group].name.removeprefix(PREFIX + side + "Hand")
                    votes[next((digit for digit in DIGITS if label.startswith(digit)), "Palm")] += group.weight
            faces.append(tuple(indices))
            labels.append(votes.most_common(1)[0][0] if votes else "Palm")
            smooth.append(mesh.polygons[tri.polygon_index].use_smooth)
        original_edges.extend((remap[e.vertices[0]], remap[e.vertices[1]]) for e in mesh.edges
                              if e.vertices[0] in remap and e.vertices[1] in remap)
    if not faces:
        raise ValueError(f"No hand triangles for {side} at frame {frame}")
    return (points, faces, labels, smooth, original_edges), {"axes": (wrist, distal, radial, palm), "triangles": choice}


def patch_sweep(rig, side, meshes, first, last, opened, closed, peak=None):
    """Measure only tagged replacement surfaces, across the full saved action."""
    sign = 1 if side == "Left" else -1
    defs = []
    for obj in meshes:
        tag = obj.data.attributes.get("hand_patch")
        if not tag:
            continue
        obj.data.calc_loop_triangles()
        tris = [(tuple(t.vertices), sign * tag.data[t.polygon_index].value) for t in obj.data.loop_triangles
                if sign * tag.data[t.polygon_index].value > 0]
        if tris:
            defs.append((obj, tris))
    if not defs:
        raise ValueError(f"Missing hand_patch on {side}")
    sweep = {}
    tip_gaps = {}
    patch_counts = Counter()
    for frame in range(first, last + 1):
        if peak is None:
            bpy.context.scene.frame_set(frame)
        else:
            for digit in DIGITS:
                angles = peak["thumb" if digit == "Thumb" else "fingers"]
                for j, degrees in enumerate(angles, 1):
                    bone = rig.pose.bones[PREFIX + side + "Hand" + digit + str(j)]
                    bone.rotation_quaternion = Quaternion((1, 0, 0), math.radians(degrees * frame / last))
            bpy.context.view_layer.update()
        graph = bpy.context.evaluated_depsgraph_get()
        points, faces, markers = [], [], []
        for obj, tris in defs:
            ev = obj.evaluated_get(graph)
            coords = np.empty(len(ev.data.vertices)*3, dtype=np.float32)
            ev.data.vertices.foreach_get("co", coords)
            mat = np.array(ev.matrix_world)
            coords = coords.reshape(-1, 3) @ mat[:3,:3].T + mat[:3,3]
            base = len(points)
            points.extend(coords.tolist())
            faces.extend(tuple(base + j for j in ids) for ids, _ in tris)
            markers.extend(tag for _, tag in tris)
        tree = BVHTree.FromPolygons(points, faces, all_triangles=True)
        hits = Counter()
        for a, b in tree.overlap(tree):
            if a >= b or not set(faces[a]).isdisjoint(faces[b]):
                continue
            # Exclude split vertices at a coincident seam.
            if any(sum((x-y)**2 for x,y in zip(points[i],points[j])) <= 1e-12
                   for i in faces[a] for j in faces[b]):
                continue
            pair = tuple(sorted((markers[a],markers[b])))
            hits[str(pair)] += 1
        sweep[frame] = dict(hits)
        if frame in (opened, closed):
            patch_counts = Counter(markers)
            palm_faces = [tri for tri, mark in zip(faces,markers) if mark == 1]
            palm_tree = BVHTree.FromPolygons(points, palm_faces, all_triangles=True)
            tip_gaps[frame] = {digit: round(palm_tree.find_nearest(
                bone_point(rig, side, digit + "3", True))[3]*1000, 2) for digit in DIGITS}
    if set(patch_counts) != set(range(1,7)):
        raise ValueError(f"Incomplete hand_patch markers: {patch_counts}")
    return {"tagged_triangle_counts": dict(patch_counts), "intersection_pairs_by_frame": sweep,
            "bone_tip_to_nearest_palm_surface_mm": tip_gaps}


def geometry(data):
    points, faces, labels, _, _ = data
    # Skip triangle pairs sharing an evaluated geometric vertex, including split UV seams.
    keys = [tuple(round(c, 6) for c in p) for p in points]
    face_keys = [set(keys[i] for i in tri) for tri in faces]
    tree = BVHTree.FromPolygons(points, faces, all_triangles=True)
    pairs = Counter()
    for i, j in tree.overlap(tree):
        if i < j and face_keys[i].isdisjoint(face_keys[j]):
            pairs[" / ".join(sorted((labels[i], labels[j])))] += 1
    edges = Counter()
    for tri in faces:
        for a, b in zip(tri, tri[1:] + tri[:1]):
            edge = tuple(sorted((keys[a], keys[b])))
            edges[edge] += 1
    return {"triangles": len(faces), "welded_positions": len(set(keys)),
            "triangles_by_dominant_weight": dict(Counter(labels)),
            "edges_with_more_than_two_faces": sum(n > 2 for n in edges.values()),
            "open_edges_including_cuff_crop": sum(n == 1 for n in edges.values()),
            "nonadjacent_triangle_contact_candidates": dict(pairs)}


def scene_setup():
    scene = bpy.context.scene
    for obj in scene.objects:
        obj.hide_render = True
    camera = bpy.data.objects.new("QA ortho", bpy.data.cameras.new("QA ortho"))
    scene.collection.objects.link(camera)
    camera.data.type = "ORTHO"
    camera.data.clip_start = 0.0005
    scene.camera = camera
    lamps = []
    for name, energy in [("Key", 2.1), ("Fill", 0.65)]:
        light = bpy.data.lights.new(name, "SUN")
        light.energy = energy
        light.angle = 0.35
        obj = bpy.data.objects.new(name, light)
        scene.collection.objects.link(obj)
        lamps.append(obj)
    scene.world = bpy.data.worlds.new("QA studio")
    scene.world.color = (0.34, 0.34, 0.34)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 10
    scene.cycles.max_bounces = 2
    scene.cycles.use_denoising = True
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 480
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0
    clay = bpy.data.materials.new("Neutral glove study")
    clay.use_nodes = True
    bsdf = next(node for node in clay.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (0.63, 0.55, 0.43, 1)
    bsdf.inputs["Roughness"].default_value = 0.76
    return scene, camera, lamps, clay


def inspection_mesh(data, wrist, distal, length):
    points, faces, _, smooth, _ = data
    mesh = bpy.data.meshes.new("Evaluated hand")
    mesh.from_pydata(points, [], faces)
    mesh.update()
    for poly, is_smooth in zip(mesh.polygons, smooth):
        poly.use_smooth = is_smooth
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.bisect_plane(bm, geom=[*bm.verts, *bm.edges, *bm.faces],
                           plane_co=wrist - distal * (length * 0.13), plane_no=distal,
                           dist=1e-7, clear_inner=True)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return mesh


def visible_edges(data, target, toward, right, up, scale, wrist, distal, length):
    points, faces, _, _, edges = data
    tree = BVHTree.FromPolygons(points, faces, all_triangles=True)
    result = []
    for a, b in edges:
        first, last = points[a], points[b]
        if min((p-wrist).dot(distal) for p in (first, last)) < -0.13 * length:
            continue
        mid = (first + last) * 0.5
        hit, _, _, _ = tree.ray_cast(mid + toward * length * 2, -toward)
        if hit is None or abs((hit - mid).dot(toward)) > length * 0.007:
            continue
        result.append([[round(0.5 + (p-target).dot(right)/scale, 5),
                        round(0.5 - (p-target).dot(up)/scale, 5)] for p in (first, last)])
    return result


def capture(side, poses, basis, output, studio):
    scene, camera, lamps, clay = studio
    wrist, distal, radial, palm = basis
    length = max((p-wrist).dot(distal) for p in poses["open"][0])
    for view, toward, up in [("palm", palm, distal), ("back", -palm, distal),
                            ("thumb", radial, distal), ("little", -radial, distal),
                            ("tips", distal, -palm)]:
        right = up.cross(toward).normalized()
        up = toward.cross(right).normalized()
        rotation = Matrix((right, up, toward)).transposed().to_quaternion()
        for state, data in poses.items():
            mesh = inspection_mesh(data, wrist, distal, length)
            points = [v.co.copy() for v in mesh.vertices]
            # Fit each evaluated silhouette, including the short cuff.
            bounds = [(min(p.dot(axis) for p in points), max(p.dot(axis) for p in points))
                      for axis in (right, up, toward)]
            target = sum((axis * ((lo + hi) / 2) for axis, (lo, hi)
                          in zip((right, up, toward), bounds)), Vector())
            scale = 1.15 * max(hi - lo for lo, hi in bounds[:2])
            camera.data.ortho_scale = scale
            camera.location = target + toward * 1.5
            camera.rotation_euler = rotation.to_euler()
            for lamp, aim in zip(lamps, [toward + up * 0.85 - right * 0.8, toward + right * 1.2]):
                lamp.rotation_euler = (-aim).to_track_quat("-Z", "Y").to_euler()
            hand = bpy.data.objects.new("Inspection copy", mesh)
            scene.collection.objects.link(hand)
            mesh.materials.append(clay)
            file = output / f"{side}-{state}-{view}.png"
            scene.render.filepath = str(file)
            bpy.ops.render.render(write_still=True)
            if view in ("palm", "back"):
                lines = visible_edges(data, target, toward, right, up, scale, wrist, distal, length)
                file.with_suffix(".edges.json").write_text(json.dumps(lines), encoding="utf-8")
            bpy.data.objects.remove(hand, do_unlink=True)
            bpy.data.meshes.remove(mesh)


def run(path, output, qa_path=None):
    output.mkdir(parents=True, exist_ok=False)
    bpy.ops.wm.open_mainfile(filepath=str(path), load_ui=False)
    scene = bpy.context.scene
    rig, = [o for o in scene.objects if o.type == "ARMATURE"]
    meshes = [o for o in scene.objects if o.type == "MESH" and not o.hide_render]
    animation = rig.animation_data_create()
    animation.use_nla = False
    animation.action = None
    for pb in rig.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    action = bpy.data.actions["QA_FingerCurl"]
    animation.action = action
    if action.slots:
        animation.action_slot = action.slots[0]
    first, last = map(int, action.frame_range)
    # Find the actual peak closure from both sets of distal joints.
    distances = {}
    for frame in range(first, last + 1):
        scene.frame_set(frame)
        distances[frame] = sum((bone_point(rig, side, digit + "3", True)
                                - bone_point(rig, side, "")).length for side in SIDES for digit in DIGITS)
    closed = min(distances, key=distances.get)
    opened = first  # QA_FingerCurl begins in its authored open pose.
    if distances[closed] > 0.97 * distances[opened]:
        raise ValueError("Finger curl action did not produce distinct open and closed poses")
    report = {"rig_file": path.name, "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
              "action": action.name, "frames": {"open": opened, "closed": closed}, "hands": {}}
    replacement = {}
    if qa_path:
        qa = json.loads(qa_path.read_text(encoding="utf-8-sig"))
        if report["sha256"] != qa["rig_sha256"]:
            raise ValueError("Rig hash differs from pose-qa.json")
        replacement = qa["replacement_hands"]
        report["qa_sha256"] = hashlib.sha256(qa_path.read_bytes()).hexdigest()
    studio = scene_setup()
    for side in SIDES:
        extended, selected = sample(rig, side, meshes, opened, declared=replacement.get(side))
        flexed, _ = sample(rig, side, meshes, closed, selected)
        poses = {"open": extended, "closed": flexed}
        report["hands"][side] = {state: geometry(data) for state, data in poses.items()}
        if replacement:
            report["hands"][side]["tagged_patch"] = patch_sweep(rig, side, meshes, first, last, opened, closed)
            spec = replacement[side]
            if "power_grip_peak_degrees" in spec:
                expected = spec["power_grip_intersecting_triangle_pairs"]
                if len(expected) != 21 or any(expected):
                    raise ValueError(f"{side}: power-grip qualification incomplete")
                scene.frame_set(opened)
                animation.action = None
                power = patch_sweep(rig, side, meshes, 0, 20, 0, 20, spec["power_grip_peak_degrees"])
                power["degrees"] = spec["power_grip_peak_degrees"]
                report["hands"][side]["power_grip"] = power
                poses["power"], _ = sample(rig, side, meshes, None, selected)
                report["hands"][side]["power"] = geometry(poses["power"])
                for pb in rig.pose.bones:
                    pb.matrix_basis = Matrix.Identity(4)
                animation.action = action
                animation.action_slot = action.slots[0]
                scene.frame_set(opened)
        capture(side, poses, selected["axes"], output, studio)
    (output / "geometry.json").write_text(json.dumps(report, indent=2), encoding="utf-8")


if __name__ == "__main__":
    source, dest, *qa = map(Path, sys.argv[sys.argv.index("--") + 1:])
    run(source.resolve(), dest.resolve(), qa[0] if qa else None)

"""Blender --background -P visual-hand-baseline.py -- <snapshot-dir> <cuts-root> <output-json>."""
import hashlib
import json
import struct
import sys
from pathlib import Path

import bpy
from mathutils import Matrix


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def mesh_fingerprint(obj):
    out = hashlib.sha256()
    def pack(fmt, *values):
        out.update(struct.pack("<" + fmt, *values))
    for row in obj.matrix_world:
        pack("4f", *row)
    for v in obj.data.vertices:
        pack("3f", *v.co)
        for g in sorted(v.groups, key=lambda g: obj.vertex_groups[g.group].name):
            out.update(obj.vertex_groups[g.group].name.encode() + b"\0")
            pack("f", g.weight)
        pack("B", 255)
    for p in obj.data.polygons:
        pack("I", len(p.vertices))
        pack("I" * len(p.vertices), *p.vertices)
    return out.hexdigest()


def inspect(path, names=None):
    bpy.ops.wm.open_mainfile(filepath=str(path), load_ui=False)
    scene = bpy.context.scene
    rig, = [o for o in scene.objects if o.type == "ARMATURE"]
    if names is None:
        names = [o.name for o in scene.objects if o.type == "MESH" and not o.hide_render]
    meshes = {n: mesh_fingerprint(scene.objects[n]) for n in sorted(names)}
    animation = rig.animation_data_create()
    animation.use_nla = False
    animation.action = None
    for pb in rig.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    action = bpy.data.actions["QA_FingerCurl"]
    animation.action = action
    animation.action_slot = action.slots[0]
    poses = hashlib.sha256()
    hands = sorted((x for x in rig.pose.bones if "Hand" in x.name), key=lambda x: x.name)
    for frame in range(int(action.frame_range[0]), int(action.frame_range[1])+1):
        scene.frame_set(frame)
        for bone in hands:
            poses.update(bone.name.encode() + b"\0")
            for row in bone.matrix:
                poses.update(struct.pack("<4f", *row))
    return meshes, poses.hexdigest()


if __name__ == "__main__":
    saved, root, output = map(Path, sys.argv[sys.argv.index("--") + 1:])
    results = {}
    for name in ("Penguin", "Seal", "Cat", "Monkey"):
        old = saved / f"{name}-rig.blend"
        cut = root / name / f"{name}-cuts.blend"
        cut_sha = digest(cut)
        meshes, pose = inspect(old)
        other_meshes, other_pose = inspect(cut, meshes)
        capture = json.loads((saved / "verified-before" / name / "geometry.json").read_text())
        ok = (capture["sha256"] == digest(old) and meshes == other_meshes and pose == other_pose
              and cut_sha == digest(cut))
        results[name] = {"before_rig_sha256": digest(old), "render_input_sha256": capture["sha256"],
                         "old_cuts_sha256": cut_sha, "mesh_fingerprints_rig": meshes,
                         "mesh_fingerprints_cuts": other_meshes, "hand_pose_sequence_rig": pose,
                         "hand_pose_sequence_cuts": other_pose, "match": ok}
        print(name, "MATCH" if ok else "MISMATCH", flush=True)
    output.write_text(json.dumps(results, indent=2), encoding="utf-8")
    if not all(v["match"] for v in results.values()):
        raise ValueError("One or more baselines need investigation")

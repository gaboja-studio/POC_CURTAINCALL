"""Check pairs of distinct finger surfaces through a complete Blender grasp."""
import itertools
import json
import struct
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[4]
ART = ROOT / "Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~"
DIGITS = ("Thumb", "Index", "Middle", "Ring", "Pinky")


def surfaces(mesh, side):
    groups = {}
    for digit in DIGITS:
        prefix = "mixamorig:" + side + "Hand" + digit
        groups[digit] = {g.index for g in mesh.vertex_groups if g.name.startswith(prefix)}
        if len(groups[digit]) != 3:
            raise ValueError(f"Missing {side} {digit} finger bones")
    labels = []
    for v in mesh.data.vertices:
        weights = {g.group: g.weight for g in v.groups}
        label = next((d for d, ids in groups.items() if sum(weights.get(i, 0) for i in ids) >= .70), None)
        labels.append(label)
    mesh.data.calc_loop_triangles()
    tris = {d: [] for d in DIGITS}
    for tri in mesh.data.loop_triangles:
        a,b,c = tri.vertices
        if labels[a] and labels[a] == labels[b] == labels[c]:
            tris[labels[a]].append((a,b,c))
    if any(not faces for faces in tris.values()):
        raise ValueError("No fully weighted surface for one or more digits")
    return tris


def check(name, output):
    folder = ART / name
    bpy.ops.wm.open_mainfile(filepath=str(folder / (name+"-cuts.blend")), load_ui=False)
    scene = bpy.context.scene
    rig = next(o for o in scene.objects if o.type == "ARMATURE")
    arm = rig.animation_data
    arm.action = bpy.data.actions["QA_FingerCurl"]
    if arm.action.slots:
        arm.action_slot = arm.action.slots[0]
    m = scene.objects["Stage0"]
    faces = {s: surfaces(m,s) for s in ("Left","Right")}
    report = {s: {"sampledFrames": 0, "faceCounts": {d:len(v) for d,v in fs.items()},
                  "intersectingFrames": {}} for s,fs in faces.items()}
    for frame in range(int(arm.action.frame_range[0]), int(arm.action.frame_range[1])+1):
        scene.frame_set(frame)
        posed = m.evaluated_get(bpy.context.evaluated_depsgraph_get())
        pts = [v.co.copy() for v in posed.data.vertices]
        for side,fs in faces.items():
            report[side]["sampledFrames"] += 1
            trees = {d: BVHTree.FromPolygons(pts, tris, all_triangles=True) for d,tris in fs.items()}
            for a,b in itertools.combinations(DIGITS,2):
                hits = trees[a].overlap(trees[b])
                if hits:
                    record = report[side]["intersectingFrames"].setdefault(a+"/"+b,[])
                    record.append([frame,len(hits)])
    file = output / (name+"-finger-surfaces.json")
    file.write_text(json.dumps(report, indent=2),encoding="utf8")
    print(name, {s:list(v["intersectingFrames"]) for s,v in report.items()})


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--")+1:]
    if args[0]=="unity":
        src = ROOT / "Library/FiveFingerReview/Unity"
        dst = Path(args[1]).resolve()
        dst.mkdir(parents=True,exist_ok=True)
        states = (src/"states.txt").read_text(encoding="utf-8-sig").splitlines()
        for file in sorted(src.glob("*.bin")):
            with file.open("rb") as stream:
                def count():
                    return struct.unpack("<i",stream.read(4))[0]
                n=count()
                groups={d:np.frombuffer(stream.read(count()*4),dtype="<i4").reshape(-1,3).tolist() for d in DIGITS}
                sample = np.frombuffer(stream.read(),dtype="<f4").reshape(len(states),9,n,3)
            hits={}
            for state,frames in zip(states,sample):
                for i,frame in enumerate(frames):
                    vertices=frame.tolist()
                    trees={d:BVHTree.FromPolygons(vertices,faces,all_triangles=True) for d,faces in groups.items()}
                    for a,b in itertools.combinations(DIGITS,2):
                        result=trees[a].overlap(trees[b])
                        if result:
                            hits.setdefault(state,{}).setdefault(a+"/"+b,[]).append([i,len(result)])
            report={"hand":file.stem,"poses":len(states)*9,"faceCounts":{d:len(fs) for d,fs in groups.items()},"intersections":hits}
            (dst/(file.stem+"-unity-fingers.json")).write_text(json.dumps(report,indent=2),encoding="utf8")
            print(file.stem, list(hits))
        sys.exit(0)
    path = Path(args[0]).resolve()
    path.mkdir(parents=True,exist_ok=True)
    for character in args[1:]:
        check(character,path)

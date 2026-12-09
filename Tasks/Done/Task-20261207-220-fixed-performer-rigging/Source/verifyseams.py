"""Measure closure of both sides of every seam on the rigged, subdivided output."""
import bpy
import json
import sys
from pathlib import Path
import numpy as np
from mathutils import Vector
HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))
from prepare import SOURCE, NAMES

def coords(obj,evaluated=False):
    o=obj.evaluated_get(bpy.context.evaluated_depsgraph_get()) if evaluated else obj
    pts=np.empty(len(o.data.vertices)*3,dtype=np.float32)
    o.data.vertices.foreach_get("co",pts)
    transform=np.asarray(o.matrix_world)
    return pts.reshape(-1,3)@transform[:3,:3].T+transform[:3,3]

def seam(a,b):
    from mathutils.kdtree import KDTree
    pa,pb=coords(a),coords(b)
    tree=KDTree(len(pb))
    for i,p in enumerate(pb):tree.insert(Vector(p),i)
    tree.balance()
    pairs=[]
    for i,p in enumerate(pa):
        _,j,d=tree.find(Vector(p))
        if d<.00006:pairs.append((i,j))
    if len(pairs)<3:raise ValueError(f"No shared cut ring between {a.name} and {b.name}")
    if a.name.startswith(("End","MidEnd")):
        from collections import Counter
        incidence=Counter(tuple(sorted(e)) for f in a.data.polygons for e in f.edge_keys)
        boundary={i for e,n in incidence.items() if n==1 for i in e}
        if not boundary or not boundary.issubset({i for i,j in pairs}):
            raise ValueError(f"Incomplete outer ring coverage from {a.name} to {b.name}")
    return np.array(pairs).T

def assess(name,mode):
    folder=SOURCE/name
    suffix = {"rig": "-cuts.blend", "study": "-cut-study.blend", "faceted": "-faceted.blend"}[mode]
    bpy.ops.wm.open_mainfile(filepath=str(folder/(name+suffix)))
    obj=bpy.context.scene.objects
    sections=[]
    for i in range(4):
        for a,b in ((f"End{i}","Torso"),(f"End{i}",f"Upper{i}"),
                    (f"MidEnd{i}",f"Upper{i}"),(f"MidEnd{i}",f"Lower{i}")):
            sections.append((a,b,seam(obj[a],obj[b])))
    arm=next((o for o in obj if o.type=="ARMATURE"),None)
    actions=list(bpy.data.actions) if arm else []
    if arm and not actions:raise ValueError("Rig must supply a motion sweep")
    peak=0; worst=None; sampled=0
    for action in actions or [None]:
        if action:
            arm.animation_data_create().action=action
            start,end=map(int,action.frame_range)
            frames=list(range(start,end+1))
        else:frames=[1]
        for f in frames:
            bpy.context.scene.frame_set(f)
            cache={k:coords(obj[k],True) for k in {s for a,b,_ in sections for s in (a,b)}}
            for a,b,(ia,ib) in sections:
                delta=float(np.max(np.linalg.norm(cache[a][ia]-cache[b][ib],axis=1)))
                if delta>peak:peak,worst=delta,[action.name if action else "rest",f,a,b]
            sampled+=1
    report={"mode":mode,"samples":sampled,"actions":[a.name for a in actions],
        "ringPairs":{a+" / "+b:len(pair[0]) for a,b,pair in sections},
        "peakGapBlenderUnits":peak,"worst":worst}
    (folder/(mode+"-seam-verification.json")).write_text(json.dumps(report,indent=2),encoding="utf8")
    print(name,sampled,peak,worst)
    if peak>.0005:raise ValueError("Visible seam separation; see verification JSON")
if __name__=="__main__":
    args=sys.argv[sys.argv.index("--")+1:]
    for n in args[1:] or NAMES:assess(n,args[0])

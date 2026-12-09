"""Measure deformation of mapped texels across every sampled pose relative to bind shape."""
import bpy
import json
import sys
from pathlib import Path
import numpy as np
HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))
from prepare import SOURCE,NAMES
from verifyseams import coords

def test(name):
    folder=SOURCE/name
    bpy.ops.wm.open_mainfile(filepath=str(folder/(name+"-cuts.blend")))
    scene=bpy.context.scene
    obj=scene.objects["Stage0"];obj.hide_set(False)
    rig=next(o for o in scene.objects if o.type=="ARMATURE")
    mesh=obj.data;mesh.calc_loop_triangles()
    tri=np.asarray([tuple(t.vertices) for t in mesh.loop_triangles])
    rest=coords(obj); a,b,c=rest[tri[:,0]],rest[tri[:,1]],rest[tri[:,2]]
    norms=lambda x:np.linalg.norm(x,axis=1)
    edge=b-a;ab=norms(edge);ex=edge/np.maximum(ab[:,None],1.e-12)
    cx=np.sum((c-a)*ex,axis=1);cy=norms((c-a)-ex*cx[:,None])
    area=ab*cy/2
    # Near-zero widths amplify floating point noise. Include all resolvable triangles.
    valid=(ab>1.e-6)&(cy>1.e-6)
    tri=tri[valid];cx=cx[valid];cy=cy[valid];ab=ab[valid];area=area[valid]
    def percentile(values,prob=.99):
        order=np.argsort(values);acc=np.cumsum(area[order])
        return float(values[order[np.searchsorted(acc,acc[-1]*prob)]])
    reports={}
    for action in bpy.data.actions:
        if not action.name.startswith("QA_"):continue
        rig.animation_data.action=None
        for pb in rig.pose.bones:pb.matrix_basis.identity()
        rig.animation_data.action=action
        if action.slots:rig.animation_data.action_slot=action.slots[0]
        start,end=map(int,action.frame_range)
        peak=0.;worst=None;compression=1.;max_displacement=0.
        for frame in range(start,end+1):
            scene.frame_set(frame)
            points=coords(obj,True)
            max_displacement=max(max_displacement,float(norms(points-rest).max()))
            p,q,r=(points[tri[:,i]] for i in range(3))
            col1=(q-p)/ab[:,None]; col2=(r-p-col1*cx[:,None])/cy[:,None]
            aa=(col1*col1).sum(1);bb=(col2*col2).sum(1);cross=(col1*col2).sum(1)
            root=np.sqrt((aa-bb)**2+4*cross**2)
            stretch=np.sqrt(np.maximum(0,(aa+bb+root)*.5))
            shrink=np.sqrt(np.maximum(0,(aa+bb-root)*.5))
            p99=percentile(stretch)
            compression=min(compression,percentile(shrink,.01))
            if p99>peak:
                peak=p99;i=int(np.argmax(stretch))
                worst={"frame":frame,"surfaceFractionOver1_5":float(area[stretch>1.5].sum()/area.sum()),
                       "maxStretch":float(stretch[i]),"maxLocation":rest[tri[i]].mean(0).tolist()}
        if max_displacement<.001:raise ValueError(f"{name}/{action.name}: rig was static during sweep")
        reports[action.name]={"frameCount":end-start+1,"p99MaximumLinearStretch":peak,"p01MinimumLinearScale":compression,
            "maxMovement":max_displacement,"worst":worst}
    report={"character":name,"triangleCount":len(valid),"resolved":len(tri),"actions":reports}
    (folder/"deformation.json").write_text(json.dumps(report,indent=2),encoding="utf8")
    print(name,[(k,round(v["p99MaximumLinearStretch"],2),round(v["p01MinimumLinearScale"],2)) for k,v in reports.items()])
if __name__=="__main__":
    for n in NAMES:test(n)

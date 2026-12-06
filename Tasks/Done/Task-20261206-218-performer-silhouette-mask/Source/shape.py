"""Apply continuous rest-space offsets to matching cloth, donor pieces and cut linings."""
from pathlib import Path
import bpy

project=Path.cwd()
models=project/'Assets/_ThirdParty/CharacterArt/ModularPerformers'
out=models/'Source~/Performers-silhouette.blend'
def smooth(lo,hi,x):
    f=max(0,min(1,(x-lo)/(hi-lo)))
    return f*f*(3-2*f)
for body,shoulder,hip,waist in [('Wanderer2',.12,.095,.025),('Wanderer',.135,.115,.038)]:
    count=0
    for obj in list(bpy.data.objects):
        if not obj.name.startswith(body+' ') or obj.type!='MESH':continue
        part=obj.name[len(body)+1:]
        if not part.startswith(('Torso','Upper arm','Forearm','Thigh','Shin','Torn ')):continue
        if obj.data.users>1:obj.data=obj.data.copy()
        for v in obj.data.vertices:
            x,y,z=v.co
            sleeve=smooth(1.02,1.35,z)*(1-smooth(1.472,1.545,z))
            pelvis=smooth(.57,.82,z)*(1-smooth(.94,1.115,z))
            belt=smooth(.95,1.095,z)*(1-smooth(1.12,1.29,z))
            trunk=1-smooth(.187,.255,abs(x))
            v.co.x=x*(1-shoulder*sleeve+trunk*(hip*pelvis-waist*belt))
        obj.data.update();count+=1
    if count<20:raise RuntimeError(f'Missing source pieces for {body}: {count}')
    print(body,count,'fitted meshes',flush=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(out),compress=True)
builder=project/'Tasks/Done/Task-20261206-212-modular-performer-fitting/Source/build-performers.py'
exec(compile(builder.read_text(encoding='utf-8-sig'),str(builder),'exec'),{'__name__':'__main__','__file__':str(builder)})


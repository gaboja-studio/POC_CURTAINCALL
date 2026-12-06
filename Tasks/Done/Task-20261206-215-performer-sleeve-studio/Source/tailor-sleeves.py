"""Set the jagged modular shoulder inside a sewn, lined cap sleeve.
Work on Performers-fitted.blend. Rest attachments are retained for mixed grafts.
"""
from pathlib import Path
from math import pi,sin,cos
import csv
import bpy,bmesh
from mathutils import Vector
from mathutils.kdtree import KDTree

root=Path.cwd()/'Assets/_ThirdParty/CharacterArt/ModularPerformers'
task=Path(__file__).resolve().parents[1]
with (task/'Evidence/swatch.csv').open() as f:
    atlas={(r['body'],r['fabric']):Vector((float(r['u']),float(r['v']))) for r in csv.DictReader(f)}
def ease(v):
    t=min(1,max(0,v))
    return t*t*(3-2*t)

def shell(obj,body,side,head,axis,front,lateral,radius):
    bm=bmesh.new();bm.from_mesh(obj.data)
    deform=bm.verts.layers.deform.verify()
    group=obj.vertex_groups.get('upperarm_'+side.lower())
    collar=obj.vertex_groups.get('clavicle_'+side.lower()) or obj.vertex_groups.new(name='clavicle_'+side.lower())
    spine=obj.vertex_groups.get('spine_03') or obj.vertex_groups.new(name='spine_03')
    uv=bm.loops.layers.uv.active
    count=24
    # A rounded sleeve head, restrained radial gathers, a turned welt and its inside return.
    sections=[(-.070,.12),(-.065,.40),(-.052,.69),(-.034,.87),(-.013,.98),
              (.011,1.025),(.035,1.025),(.060,1.01),(.083,.99),(.104,.958),
              (.121,.927),(.125,.928),(.128,.949),(.132,.951),(.135,.932),
              (.136,.902),(.133,.871),(.116,.846),(.101,.77)]
    loops=[];tex={}
    for i,(length,r) in enumerate(sections):
        ring=[];center=head+axis*(length*.82)
        for j in range(count):
            theta=2*pi*j/count
            gather=1+(.042*cos(7*theta+.4+length*4)+.017*cos(3*theta))*(1-ease((length-.073)/.05))
            hemWave=.0024*cos(3*theta+.15)*ease((length-.035)/.08)
            p=center+axis*hemWave+gather*r*radius*.94*(cos(theta)*lateral+sin(theta)*.99*front)
            v=bm.verts.new(p)
            socket=.89*(1-ease((length+.062)/.141))
            v[deform][group.index]=1-socket
            if socket>0:
                v[deform][collar.index]=socket*.70
                v[deform][spine.index]=socket*.30
            ring.append(v)
            for kind in ['vest','sleeve']:
                tex[v,kind]=atlas[body,kind]+Vector((.012*cos(theta)+.0015*sin(3*theta),.012*(length+.07)/.21-.006+.004*sin(theta)))
            for layer in bm.verts.layers.float.values():
                if layer.name=='Key trim':v[layer]=2.
                elif layer.name.startswith('Stain '):
                    v[layer]=max(0.,length+.035) if layer.name=='Stain Shoulder '+side else 1.2
        loops.append(ring)
    def face(ids,kind):
        f=bm.faces.new(ids);f.material_index=0;f.smooth=True
        for loop in f.loops:loop[uv].uv=tex[loop.vert,kind]
        return f
    new=[]
    for i in range(len(loops)-1):
        for j in range(count):
            k=(j+1)%count
            new.append(face([loops[i][j],loops[i][k],loops[i+1][k],loops[i+1][j]],'sleeve' if i in (12,13) else 'vest'))
    new.append(face(loops[0][::-1],'vest'));new.append(face(loops[-1],'vest'))
    bmesh.ops.recalc_face_normals(bm,faces=new)
    bmesh.ops.triangulate(bm,faces=new)
    bm.to_mesh(obj.data);bm.free();obj.data.update()

for body in ['Starling','Wanderer2','Page','Wanderer']:
    rig=bpy.data.objects[body+' Rig']
    for side,tag,sign in [('L',1,1),('R',5,-1)]:
        name=body+' Upper arm '+side
        obj=bpy.data.objects[name];cap=bpy.data.objects[body+' Torso | lining '+str(tag)]
        bone=rig.data.bones['upperarm_'+side.lower()]
        axis=(bone.tail_local-bone.head_local).normalized()
        front=(Vector((0,1,0))-axis*axis.y).normalized()
        lateral=axis.cross(front).normalized()
        if lateral.x*sign<0:lateral.negate()
        # The sleeves of the four source outfits have different thicknesses and offsets.
        lower=[v.co.copy() for v in obj.data.vertices if 1.18<v.co.z<1.235]
        center=sum(lower,Vector())/len(lower)
        offset=center-bone.head_local
        head=bone.head_local+.76*(offset-axis*offset.dot(axis))
        radius=max(.067,min(.083,max(max(abs((v-center).dot(axis2)) for v in lower) for axis2 in [front,lateral])+.014))
        tree=KDTree(len(cap.data.vertices))
        for v in cap.data.vertices:tree.insert(v.co,v.index)
        tree.balance()
        # Move both copies of each sewn edge, caps and threads through the same field.
        # Tuck the sharp vest lip and the fused triangular underarm under the new facing.
        for piece in bpy.data.objects:
            if piece.type!='MESH' or not piece.name.startswith(body+' '):continue
            suffix=piece.name[len(body)+1:]
            if not(suffix in ('Torso','Upper arm '+side,'Forearm '+side) or ' | lining ' in suffix or suffix.startswith('Torn Shoulder')):continue
            for v in piece.data.vertices:
                p=v.co.copy()
                if p.x*sign<.065 or p.z<1.20 or p.z>1.525:continue
                _,_,distance=tree.find(p)
                proximity=1-ease((distance-.012)/.076)
                influence=proximity*ease((sign*p.x-.065)/.045)*(1-ease((p.z-1.474)/.042))*ease((p.z-1.24)/.05)
                v.co=p.lerp(head+axis*.007,.45*influence)
                if influence>.001:
                    # Bind the inner socket to the same shoulder mixture as the
                    # outer sleeve head. Preserve identical skin on the cut caps.
                    blend=.96*influence
                    weights={piece.vertex_groups[g.group].name:g.weight*(1-blend) for g in v.groups}
                    for joint,weight in [('upperarm_'+side.lower(),.55),('clavicle_'+side.lower(),.35),('spine_03',.10)]:
                        weights[joint]=weights.get(joint,0)+blend*weight
                    kept=sorted(weights.items(),key=lambda e:-e[1])[:4]
                    total=sum(w for _,w in kept)
                    for index in [g.group for g in v.groups]:piece.vertex_groups[index].remove([v.index])
                    for joint,weight in kept:
                        group=piece.vertex_groups.get(joint) or piece.vertex_groups.new(name=joint)
                        group.add([v.index],weight/total,'REPLACE')
            piece.data.update()
        shell(obj,body,side,head,axis,front,lateral,radius)
        print(body,side,'cap radius',radius,flush=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(root/'Source~/Performers-tailored.blend'),compress=True)

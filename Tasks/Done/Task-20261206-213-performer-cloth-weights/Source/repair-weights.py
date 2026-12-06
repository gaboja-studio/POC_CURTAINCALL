"""Repaint the troupe's garment skins on their continuous rest surfaces before splitting/export.
Run with Blender on Performers-review.blend. Original Meshy geometry, UVs and the source
review file are retained. Tops of the boots and wrist cuffs follow their own joint bands.
"""
import bpy
import csv
import heapq
import math
from collections import defaultdict
from pathlib import Path
from mathutils.kdtree import KDTree

ROOT = Path.cwd() / 'Assets/_ThirdParty/CharacterArt/ModularPerformers'
OUT = Path(__file__).resolve().parents[1] / 'Evidence'
BODIES = ('Starling', 'Wanderer2', 'Page', 'Wanderer')
PARTS = ('Torso', 'Upper arm L', 'Upper arm R', 'Forearm L', 'Forearm R',
         'Thigh L', 'Thigh R', 'Shin L', 'Shin R')

def smooth(x, low, high):
    t = min(1., max(0., (x-low)/(high-low)))
    return t*t*(3.-2.*t)

def mix(a, b, t):
    weights = defaultdict(float)
    for group, w in a.items(): weights[group] += (1-t)*w
    for group, w in b.items(): weights[group] += t*w
    return weights

def key(p):
    return tuple(round(c,5) for c in p)

def distances(graph, seeds):
    dist = [math.inf]*len(graph)
    queue = [(0.,i) for i in seeds]
    heapq.heapify(queue)
    for _,i in queue: dist[i]=0.
    while queue:
        d,i=heapq.heappop(queue)
        if d!=dist[i]: continue
        for j,length in graph[i].items():
            nd=d+length
            if nd<dist[j]:
                dist[j]=nd
                heapq.heappush(queue,(nd,j))
    return dist

def fields(body):
    # Weld only for the weight calculation, including both copies of every cut edge.
    positions=[]; ids={}; graph=[]; labels=defaultdict(set)
    for part in PARTS:
        mesh=bpy.data.objects[body+' '+part].data
        local=[]
        for v in mesh.vertices:
            p=key(v.co)
            if p not in ids:
                ids[p]=len(positions); positions.append(p); graph.append({})
            i=ids[p]; local.append(i); labels[i].add(part)
        for e in mesh.edges:
            i,j=[local[v] for v in e.vertices]
            if i!=j: graph[i][j]=graph[j][i]=math.dist(positions[i],positions[j])
    # The arms lie close to the vest in the rest pose. Trace each disconnected sleeve
    # below the armpits so proximity across the air gap cannot bind it to the chest.
    arm=set(); center=set()
    unseen={i for i,p in enumerate(positions) if p[2]<1.235}
    while unseen:
        stack=[unseen.pop()]; component=[]
        while stack:
            i=stack.pop(); component.append(i)
            for j in graph[i]:
                if j in unseen: unseen.remove(j);stack.append(j)
        in_arm=any(any(k.startswith(('Forearm','Upper arm')) for k in labels[i]) for i in component)
        (arm if in_arm else center).update(component)
    for i,(x,y,z) in enumerate(positions):
        if z<1.235:continue
        if abs(x)<.088 or z>1.485: center.add(i)
        elif abs(x)>.179 and z<1.465: arm.add(i)
    da,dc=distances(graph,arm),distances(graph,center)
    weights=[]
    for i,(x,y,z) in enumerate(positions):
        side='l' if x>=0 else 'r'
        shoulder=.0
        if math.isfinite(da[i]):
            shoulder=1. if math.isinf(dc[i]) else smooth(dc[i]/max(da[i]+dc[i],1e-8),0,1)
        elif math.isinf(dc[i]):
            shoulder=smooth(abs(x),.10,.19)*(1-smooth(z,1.43,1.5))
        def leg(side):
            foot=mix({'foot_'+side:1},{'ball_'+side:1},smooth(-y,.035,.12)*(1-smooth(z,.08,.16)))
            shin=mix(foot,{'calf_'+side:1},smooth(z,.11,.235))
            return mix(shin,{'thigh_'+side:1},smooth(z,.415,.615))
        width=.014+.072*smooth(z,.73,.88)
        legs=mix(leg('r'),leg('l'),smooth(x,-width,width))
        core=mix(legs,{'pelvis':1},smooth(z,.733,.947))
        for group,lo,hi in [('spine_01',.932,1.102),('spine_02',1.081,1.246),('spine_03',1.224,1.388),('neck_01',1.475,1.58)]:
            core=mix(core,{group:1},smooth(z,lo,hi))
        sleeve=mix({'hand_'+side:1},{'lowerarm_'+side:1},smooth(z,.915,1.014))
        sleeve=mix(sleeve,{'upperarm_'+side:1},smooth(z,1.099,1.264))
        sleeve=mix(sleeve,{'clavicle_'+side:1},smooth(z,1.375,1.50)*(1-smooth(abs(x),.115,.193)))
        skin=mix(core,sleeve,shoulder)
        keep=sorted(((n,w) for n,w in skin.items() if w>1.e-5),key=lambda a:-a[1])[:4]
        total=sum(w for _,w in keep)
        weights.append({n:w/total for n,w in keep})
    tree=KDTree(len(positions))
    for i,p in enumerate(positions):tree.insert(p,i)
    tree.balance()
    return ids,tree,weights

audit=[]
for body in BODIES:
    # Meshy fused the underside of the puff sleeve to the vest well below the shoulder.
    # Raise that crease locally; apply the same rest-space sculpt to both sides of every cut.
    for obj in bpy.data.objects:
        if obj.type!='MESH' or not obj.name.startswith(body+' '): continue
        suffix=obj.name[len(body)+1:]
        if suffix not in PARTS and ' | lining ' not in suffix and not suffix.startswith('Torn '):continue
        for v in obj.data.vertices:
            x,y,z=v.co
            inner=smooth(abs(x),.07,.103)*(1-smooth(abs(x),.15,.213))
            lift=.096*inner*smooth(z,1.09,1.29)*(1-smooth(z,1.29,1.50))
            # The slanted hip cut ran 21 cm down the inside leg and exposed two
            # needle-like corners when detached. Slide that ring up the inner leg.
            inseam=(1-smooth(abs(x),.025,.112))*smooth(z,.485,.65)*(1-smooth(z,.65,.875))
            v.co.z+=lift+.123*inseam
        obj.data.update()
    lookup,tree,weights=fields(body)
    for obj in bpy.data.objects:
        if not obj.name.startswith(body+' ') or obj.type!='MESH':continue
        suffix=obj.name[len(body)+1:]
        if suffix not in PARTS and ' | lining ' not in suffix and not suffix.startswith('Torn '):continue
        invalid_before=invalid_after=0
        for v in obj.data.vertices:
            bad=lambda n,w: v.co.z > .30 and n.startswith(('ball_','foot_')) and w>.00001
            invalid_before+=any(bad(obj.vertex_groups[g.group].name,g.weight) for g in v.groups)
            idx=lookup.get(key(v.co))
            if idx is not None: skin=weights[idx]
            else:
                # Recessed linings and frayed threads inherit the adjacent painted cloth.
                close=tree.find_n(v.co,4)
                combined=defaultdict(float)
                for _,i,d in close:
                    for n,w in weights[i].items(): combined[n]+=w/(.0001+d)**2
                keep=sorted(combined.items(),key=lambda a:-a[1])[:4]
                total=sum(w for _,w in keep);skin={n:w/total for n,w in keep}
            old=[g.group for g in v.groups]
            for index in old: obj.vertex_groups[index].remove([v.index])
            for n,w in skin.items():
                group=obj.vertex_groups.get(n) or obj.vertex_groups.new(name=n)
                group.add([v.index],w,'REPLACE')
            invalid_after+=any(bad(n,w) for n,w in skin.items())
        audit.append((body,suffix,len(obj.data.vertices),invalid_before,invalid_after))
        assert invalid_after==0
with (OUT/'blender-weights.csv').open('w',newline='') as f:
    writer=csv.writer(f);writer.writerow(('body','piece','vertices','footAbove30cmBefore','footAbove30cmAfter'));writer.writerows(audit)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Source~'/'Performers-weighted.blend'),compress=True)


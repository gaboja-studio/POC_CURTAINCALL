"""Fit the underside of the sleeve to sampled game poses, before building modular rims."""
from collections import defaultdict
from pathlib import Path
import csv
import math
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.kdtree import KDTree

ROOT=Path.cwd()/'Assets/_ThirdParty/CharacterArt/ModularPerformers'
TASK=Path(__file__).resolve().parents[1]
BODIES=['Starling','Wanderer2','Page','Wanderer']
PARTS=['Torso','Upper arm L','Upper arm R','Forearm L','Forearm R']
POSES=['hang','rope','jump','crawl','walk','idle']
FACTORS=np.array([1.0,.48,.11,.13,.08,.09])
with (TASK/'Evidence/Before/matrices.csv').open() as f:
    matrices={(int(r['host']),r['pose'],r['bone']):np.array([float(r['m%d%d'%(a,b)]) for a in range(3) for b in range(4)]).reshape(3,4) for r in csv.DictReader(f)}

def key(p):return tuple(round(t,5) for t in p)

def weights(obj,v):
    return {obj.vertex_groups[g.group].name:g.weight for g in v.groups if g.weight>0}

def simplex(a):
    ordered=np.sort(a,axis=-1)[:,::-1]
    threshold=(ordered.cumsum(1)-1)/np.arange(1,4)
    return np.maximum(a-threshold.max(1)[:,None],0)

def solve(body,h,sgn):
    side='l' if sgn==1 else 'r'
    pos=[]; ids={}; old=[]; edges=set()
    for part in PARTS:
        obj=bpy.data.objects[body+' '+part]
        local={}
        for v in obj.data.vertices:
            x,y,z=v.co
            if not (.022<x*sgn<.30 and 1.07<z<1.57):continue
            k=key(v.co)
            if k not in ids:
                ids[k]=len(old);old.append(weights(obj,v));pos.append(k)
            local[v.index]=ids[k]
        for edge in obj.data.edges:
            a,b=edge.vertices
            if a in local and b in local and local[a]!=local[b]:edges.add(tuple(sorted((local[a],local[b]))))
    p=np.asarray(pos)
    unity=np.column_stack((-p[:,0],p[:,2],-p[:,1],np.ones(len(p))))
    edges=np.array(sorted(edges));u,v=edges.T
    rest=np.linalg.norm(p[u]-p[v],axis=1)
    denom=np.maximum(rest,.010)
    # A convex blend of the torso skin, clavicle and arm keeps all existing axial
    # and elbow influences. Ordinary locomotion and moderate compression also enter the fit.
    groups=[]; base=np.zeros((len(p),3)); transforms=np.zeros((len(POSES),len(p),3,3))
    for i,skin in enumerate(old):
        joint='clavicle_'+side
        core={n:w for n,w in skin.items() if not n.startswith(('upperarm','lowerarm','hand','clavicle'))}
        arm={n:w for n,w in skin.items() if n.startswith(('upperarm','lowerarm','hand'))}
        base[i]=[sum(core.values()),skin.get(joint,0),sum(arm.values())]
        def normalized(d,fallback):
            total=sum(d.values())
            return {n:w/total for n,w in d.items()} if total else {fallback:1.}
        choices=[normalized(core,'spine_03'),{joint:1.},normalized(arm,'upperarm_'+side)]
        groups.append(choices)
        for a,pose in enumerate(POSES):
            for k,choice in enumerate(choices):
                transforms[a,i,k]=sum(w*(matrices[h,pose,n]@unity[i]) for n,w in choice.items())
    base/=base.sum(1)[:,None]
    # Hard constraints preserve the front of the vest, the cuff, and the collar;
    # ease into the solved strip so its boundary remains continuous.
    def ramp(t):return np.clip(t,0,1)
    x=p[:,0]*sgn;z=p[:,2]
    free=ramp((x-.045)/.037)*ramp((.279-x)/.038)*ramp((z-1.114)/.125)*ramp((1.518-z)/.054)
    basis=transforms-transforms[:,:,0:1,:]
    initial=np.einsum('pnkc,nk->pnc',transforms,base)
    rest_edge=unity[u,:3]-unity[v,:3]
    unit_edge=rest_edge/denom[:,None]
    params=base.copy();moment=np.zeros_like(base);variance=moment.copy()
    for step in range(1,351):
        mix=base+free[:,None]*(params-base)
        live=np.einsum('pnkc,nk->pnc',transforms,mix)
        diff=live[:,u]-live[:,v]
        lengths=np.maximum(np.linalg.norm(diff,axis=2),.000001)
        excess=(lengths-rest[None,:])/denom
        # Minimise long stretched facets, balancing the percentile against absolute distance.
        err=np.maximum(excess-.045,0)+.24*np.minimum(excess+.22,0)
        force=err*(1+1.8*np.maximum(err,0))*FACTORS[:,None]/(denom*lengths)
        forces=force[:,:,None]*diff
        # Preserve the direction of each short edge in the local rotating frame.
        # Length alone allows a fold to collapse onto itself at full arm elevation.
        for a in range(2):
            if step%8==1:
                if a==0:targets=[]
                covariance=(diff[a]/denom[:,None])[:,:,None]*unit_edge[:,None,:]
                sums=np.zeros((len(p),3,3))
                np.add.at(sums,u,covariance)
                np.add.at(sums,v,covariance)
                left,_,right=np.linalg.svd(sums)
                left[:,:,-1]*=np.where(np.linalg.det(left@right)<0,-1.,1.)[:,None]
                rotation=left@right
                targets.append(np.einsum('eij,ej->ei',(rotation[u]+rotation[v])*.5,rest_edge))
            forces[a]+=.48*FACTORS[a]*(diff[a]-targets[a])/(denom[:,None]**2)
        gradient=np.zeros_like(live)
        for a in range(len(POSES)):
            for c in range(3):
                g=forces[a,:,c]
                gradient[a,:,c]=np.bincount(u,g,len(p))-np.bincount(v,g,len(p))
        # A small positional cost retains the original shoulder volume and sleeve motion.
        gradient+=FACTORS[:,None,None]*(live-initial)*95
        dw=np.einsum('pnc,pnkc->nk',gradient,basis)
        delta=mix[u]-mix[v]
        for k in range(3):
            g=.18*delta[:,k];dw[:,k]+=np.bincount(u,g,len(p))-np.bincount(v,g,len(p))
        dw=(dw+.06*(mix-base))*free[:,None];dw-=dw.mean(axis=1,keepdims=True)
        moment=.9*moment+.1*dw;variance=.995*variance+.005*dw**2
        rate=.037*(1-.81*step/350)*math.sqrt(1-.995**step)/(1-.9**step)
        params=simplex(params-rate*moment/(np.sqrt(variance)+1e-8))
    result={}
    for i,k in enumerate(pos):
        if free[i]<=0:continue
        merged=defaultdict(float)
        for factor,choice in zip(base[i]+free[i]*(params[i]-base[i]),groups[i]):
            for n,w in choice.items():merged[n]+=w*factor
        keep=sorted(((n,w) for n,w in merged.items() if w>.00001),key=lambda t:-t[1])[:4]
        total=sum(w for _,w in keep);result[k]={n:w/total for n,w in keep}
    return result

def set_skin(obj,v,skin):
    for g in [x.group for x in v.groups]:obj.vertex_groups[g].remove([v.index])
    for n,w in skin.items():
        group=obj.vertex_groups.get(n) or obj.vertex_groups.new(name=n)
        group.add([v.index],w,'REPLACE')

def section(obj,z):
    cut=[]
    for e in obj.data.edges:
        a,b=[obj.data.vertices[i].co for i in e.vertices]
        if (a.z<z)!=(b.z<z):cut.append(a.lerp(b,(z-a.z)/(b.z-a.z)))
    return (max(p.x for p in cut)-min(p.x for p in cut),max(p.y for p in cut)-min(p.y for p in cut))

dims=[]
for h,body in enumerate(BODIES):
    fields=solve(body,h,1)|solve(body,h,-1)
    # Include unchanged surrounding cloth samples when interpolating recessed linings.
    complete={}
    for part in PARTS:
        obj=bpy.data.objects[body+' '+part]
        for v in obj.data.vertices:complete[key(v.co)]=fields.get(key(v.co),weights(obj,v))
    entries=list(complete);tree=KDTree(len(entries))
    for i,k in enumerate(entries):tree.insert(k,i)
    tree.balance()
    for obj in bpy.data.objects:
        if obj.type!='MESH' or not obj.name.startswith(body+' '):continue
        name=obj.name[len(body)+1:]
        if name not in PARTS and ' | lining ' not in name and not name.startswith('Torn '):continue
        for v in obj.data.vertices:
            k=key(v.co);skin=fields.get(k)
            if skin is None and k not in complete and 1.10<k[2]<1.54 and .035<abs(k[0])<.288:
                near=tree.find_n(v.co,4)
                if not any(entries[i] in fields for _,i,d in near):continue
                accum=defaultdict(float)
                for _,i,d in near:
                    for n,w in complete[entries[i]].items():accum[n]+=w/(.0001+d)**2
                keep=sorted(accum.items(),key=lambda x:-x[1])[:4]
                total=sum(w for _,w in keep);skin={n:w/total for n,w in keep}
            if skin is not None:set_skin(obj,v,skin)
    torso=bpy.data.objects[body+' Torso']
    dims.append([body,*section(torso,1.03),*section(torso,1.20)])
    # Fit around the lower head opening, independent of asymmetric ears and hats.
    for mask,pitch,down in [('Bunny',3,.009),('Bear',12,.020),('Monkey',2,.010),('Pup',5,.013)]:
        rot=Matrix.Rotation(math.radians(pitch),3,'X')
        pivot=Vector((0,.005,1.59));shift=Vector((0,0,-down))
        for objname in [body+' Mask '+mask,body+' ponytail '+mask]:
            obj=bpy.data.objects.get(objname)
            if obj is None:continue
            if obj.data.users>1:obj.data=obj.data.copy()
            for v in obj.data.vertices:v.co=pivot+shift+rot@((v.co-pivot)*1.07)
            obj.data.update()
    print(body,'solved samples',len(fields),flush=True)
with (TASK/'Evidence/body-sections.csv').open('w',newline='') as f:
    writer=csv.writer(f);writer.writerow(['body','waistWidthM','waistDepthM','chestWidthM','chestDepthM']);writer.writerows(dims)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Source~/Performers-fitted.blend'),compress=True)

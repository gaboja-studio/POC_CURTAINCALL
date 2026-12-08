"""Reduce collapsed rear trouser facets while retaining the ninety-degree knee action."""
import numpy as np
from rigshoulder import rotate

def fit_knee(mesh,points,weights,sign,side):
    region=(sign*points[:,0]>0)&(points[:,2]>.12)&(points[:,2]<.38)
    if region.sum()<15:return
    mesh.calc_loop_triangles()
    tri=np.array([t.vertices[:] for t in mesh.loop_triangles])
    tri=tri[np.all(region[tri],axis=1)]
    if len(tri)<10:return
    p,inv=np.unique(points[region].round(6),axis=0,return_inverse=True)
    remap=np.zeros(len(points),int);remap[region]=inv
    ids=remap[tri]
    a,b,c=p[ids].transpose(1,0,2)
    norm=lambda v:np.linalg.norm(v,axis=1)
    length=norm(b-a);ex=(b-a)/np.maximum(length[:,None],1.e-9)
    along=((c-a)*ex).sum(1);alt=norm(c-a-along[:,None]*ex)
    valid=(length>.001)&(alt>.0007)
    ids,length,along,alt=ids[valid],length[valid],along[valid],alt[valid]
    if not len(ids):return
    deriv=np.stack((np.stack((-1/length,1/length,np.zeros_like(length)),1),
                    np.stack(((along/length-1)/alt,-along/(length*alt),1/alt),1)),2)
    area=length*alt
    thigh,shin=weights[side+"UpLeg"],weights[side+"Leg"]
    total=(thigh+shin)[region]
    base=np.zeros(len(p))
    base[inv]=np.divide(shin[region],total,out=np.zeros_like(total),where=total>0)
    # Only the posterior cloth may change, with a strict bound on weight adjustment.
    free=np.clip((p[:,1]+.016)/.045,0,1)*np.clip((p[:,2]-.132)/.034,0,1)*np.clip((.366-p[:,2])/.035,0,1)
    free*=np.clip((sign*p[:,0]-.016)/.035,0,1)
    pivot=np.array([.09*sign,.002,.256])
    # Same flexion axis as the persisted QA action: shin direction cross posterior.
    axis=np.array([.170,0,.023*sign]);axis/=norm(axis[None])[0]
    poses=[]
    for deg,factor in [(90,1),(64,.5),(40,.2)]:
        disp=rotate(p,pivot,axis,deg)-p
        d0=np.einsum('tvc,tvd->tcd',p[ids],deriv)
        d1=np.einsum('tvc,tvd->tcd',disp[ids],deriv)
        poses.append((disp,d0,d1,factor))
    param=base.copy();mom=np.zeros_like(base);var=np.zeros_like(base)
    for step in range(1,101):
        w=base+(param-base)*free
        grad=.00015*(w-base)
        for disp,d0,d1,factor in poses:
            q=p+w[:,None]*disp
            F=np.einsum('tvc,tvd->tcd',q[ids],deriv)
            U,s,V=np.linalg.svd(F,full_matrices=False)
            # A natural inner crease is allowed. Focus on slivers and orientation reversal.
            penalty=np.maximum(s-1.16,0)+2.2*np.minimum(s-.70,0)
            stress=np.einsum('tij,tj,tjk->tik',U,penalty,V)
            target=d0+w[ids].mean(1)[:,None,None]*d1
            stress+=.85*(F-target)
            force=np.einsum('tcd,tvd->tvc',stress,deriv)*(area*factor)[:,None,None]
            dw=np.sum(force*disp[ids],axis=2)
            grad+=np.bincount(ids.ravel(),dw.ravel(),len(p))
        grad*=free
        mom=.9*mom+.1*grad;var=.99*var+.01*grad*grad
        rate=.017*(1-.8*step/100)*np.sqrt(1-.99**step)/(1-.9**step)
        param=np.clip(param-rate*mom/(np.sqrt(var)+1e-10),np.maximum(0,base-.22),np.minimum(1,base+.22))
    result=(base+(param-base)*free)[inv]
    thigh[region]=total*(1-result)
    shin[region]=total*result

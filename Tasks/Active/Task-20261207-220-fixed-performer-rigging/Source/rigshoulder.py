"""Fit clavicle/arm/trunk shares to the surface differential in raised-arm poses."""
import numpy as np

def rotate(points,origin,axis,degrees):
    a=np.deg2rad(degrees)
    v=points-origin
    return origin+v*np.cos(a)+np.cross(axis,v)*np.sin(a)+(v@axis)[:,None]*axis*(1-np.cos(a))

def simplex(p):
    ordered=np.sort(p,axis=1)[:,::-1]
    shift=np.max((np.cumsum(ordered,axis=1)-1)/np.arange(1,4),axis=1)
    return np.maximum(p-shift[:,None],0)

def fit_shoulder(tris,points,weights,side,sign,shoulder,contacts=None):
    lateral=sign*points[:,0];height=points[:,2]
    region=(lateral>.015)&(lateral<.28)&(height>.566)&(height<.825)
    if region.sum()<15:return
    tris=tris[np.all(region[tris],axis=1)]
    if len(tris)<12:return
    # Weld coordinates for this solve only. Identical UV seam samples stay coincident.
    unique,inv=np.unique(points[region].round(6),axis=0,return_inverse=True)
    remap=np.zeros(len(points),int)
    remap[region]=inv
    tris=remap[tris]
    links=None
    if contacts is not None:
        links=remap[contacts[np.all(region[contacts],axis=1)]]
    a,b,c=unique[tris].transpose(1,0,2)
    norm=lambda x:np.linalg.norm(x,axis=1)
    ab=norm(b-a)
    unit=(b-a)/np.maximum(ab[:,None],1e-8)
    along=np.sum((c-a)*unit,axis=1)
    alt=norm(c-a-unit*along[:,None])
    valid=(ab>.0015)&(alt>.001)
    if not np.any(valid):return
    tri,ab,along,alt=tris[valid],ab[valid],along[valid],alt[valid]
    deriv=np.stack([np.stack([-1/ab,1/ab,np.zeros(len(ab))],1),
                    np.stack([(along/ab-1)/alt,-along/(ab*alt),1/alt],1)],axis=2)
    area=np.minimum(ab*alt,.001)
    keys=[side+"Shoulder",side+"Arm",side+"ForeArm"]
    clav=weights[keys[0]];arm=weights[keys[1]]+weights[keys[2]]
    base=np.zeros((len(unique),3))
    base[inv]=np.column_stack((1-clav-arm,clav,arm))[region]
    free=np.clip((sign*unique[:,0]-.035)/.034,0,1)*np.clip((.265-sign*unique[:,0])/.028,0,1)
    free*=np.clip((unique[:,2]-.575)/.034,0,1)*np.clip((.804-unique[:,2])/.028,0,1)
    clavpivot=np.array([.022*sign,.020,.728])
    armpivot=shoulder*[sign,1,1]
    poses=[]
    for axis,clav_angle,arm_angle,strength in [((0,-sign,0),18,83,1.0),
                                                ((0,-sign,0),9,42,.35),
                                                ((-1,0,0),10,57,.22)]:
        axis=np.array(axis)
        cp=rotate(unique,clavpivot,axis,clav_angle)
        ap=rotate(rotate(unique,armpivot,axis,arm_angle),clavpivot,axis,clav_angle)
        poses.append((np.stack((unique,cp,ap),axis=1),strength))
    params=base.copy();mom=np.zeros_like(base);var=np.zeros_like(base)
    for step in range(1,126):
        w=base+free[:,None]*(params-base)
        gradient=np.zeros_like(base)
        for positions,strength in poses:
            live=np.einsum('vbc,vb->vc',positions,w)
            F=np.einsum('tvc,tvd->tcd',live[tri],deriv)
            # Thin polar decomposition. Preserve local area and discourage folds at the axilla.
            U,s,V=np.linalg.svd(F,full_matrices=False)
            residual=s-1
            penalty=np.where(residual>0,residual*(1+2*residual),.72*residual)
            stress=np.einsum('tij,tj,tjk->tik',U,penalty,V)
            # A pure singular-value loss also admits inverted, folded facets.
            # Penalize departure from the locally blended tangent frame.
            if links is not None:
                layer_tangent=np.einsum('tvbc,tvd->tbcd',positions[tri],deriv)
                desired=np.einsum('tb,tbcd->tcd',w[tri].mean(1),layer_tangent)
                stress+=.35*(F-desired)
            force=np.einsum('tcd,tvd->tvc',stress,deriv)*(area*strength)[:,None,None]
            g=np.stack([np.bincount(tri.ravel(),weights=force[:,:,k].ravel(),minlength=len(base)) for k in range(3)],axis=1)
            if links is not None and len(links):
                i,j=links.T
                # Nearby sleeve and jacket samples share the same material-space
                # rotation even though Tripo supplied separate mesh objects.
                expected=np.einsum('vbc,vb->vc',positions[i]-positions[j],(w[i]+w[j])*.5)
                mismatch=live[i]-live[j]-expected
                for axis_index in range(3):
                    residual=22*strength*mismatch[:,axis_index]
                    g[:,axis_index]+=np.bincount(i,residual,len(w))-np.bincount(j,residual,len(w))
            g+=strength*.003*(live-np.einsum('vbc,vb->vc',positions,base))
            gradient+=np.einsum('vc,vbc->vb',g,positions-positions[:,0:1])
        gradient*=free[:,None]
        gradient+=.000015*(params-base)
        gradient-=gradient.mean(1,keepdims=True)
        mom=.9*mom+.1*gradient
        var=.99*var+.01*gradient**2
        rate=.033*(1-.86*step/125)*np.sqrt(1-.99**step)/(1-.9**step)
        params=simplex(params-rate*mom/(np.sqrt(var)+1e-10))
    out=(base+free[:,None]*(params-base))[inv]
    original=base[inv]
    for label,v in weights.items():
        group=1 if label==keys[0] else 2 if label in keys[1:] else 0
        # Supply a base bone if an originally empty category receives weight.
        fallback=label==("Spine2",side+"Shoulder",side+"Arm")[group]
        fraction=np.divide(v[region],original[:,group],out=np.full(len(out),float(fallback)),where=original[:,group]>1.e-7)
        v[region]=fraction*out[:,group]

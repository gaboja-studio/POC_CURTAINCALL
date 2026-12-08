"""Bake lower-face wound distances into the mask's existing albedo UV layout."""
from pathlib import Path
import numpy as np
from PIL import Image
size=256
out=Path("Assets/_ThirdParty/CharacterArt/ModularPerformers/Game")
for i,name in enumerate(("Bunny","Bear","Monkey","Pup")):
    b=Path(f"Temp/218-mask{i}.bin").read_bytes()
    n,k=np.frombuffer(b,dtype="<i4",count=2)
    v=np.frombuffer(b,dtype="<f4",count=n*5,offset=8).reshape(-1,5)
    faces=np.frombuffer(b,dtype="<i4",count=k,offset=8+n*20).reshape(-1,3)
    uv=v[:,:2]*size-.5
    h=v[:,4]-v[:,4].min()
    c=np.stack((.20+1.40*h+.78*np.abs(v[:,2]+.135),.20+1.40*h+.78*np.abs(v[:,2]-.135),h/.23),axis=1)
    buffer=np.ones((size,size,3),dtype=float)
    used=np.zeros((size,size),dtype=bool)
    for ix in faces:
        a,d,e=uv[ix]
        x0,y0=np.maximum(0,np.ceil(np.min(uv[ix],0)).astype(int))
        x1,y1=np.minimum(size-1,np.floor(np.max(uv[ix],0)).astype(int))
        if x1<x0 or y1<y0: continue
        py,px=np.mgrid[y0:y1+1,x0:x1+1]
        u=d-a;w=e-a;det=u[0]*w[1]-u[1]*w[0]
        if abs(det)<1e-7: continue
        sx=px-a[0];sy=py-a[1];beta=(sx*w[1]-sy*w[0])/det;gamma=(u[0]*sy-u[1]*sx)/det
        take=(beta>=0)&(gamma>=0)&(beta+gamma<=1)
        vals=c[ix[0]]+beta[...,None]*(c[ix[1]]-c[ix[0]])+gamma[...,None]*(c[ix[2]]-c[ix[0]])
        buffer[py[take],px[take]]=vals[take];used[py[take],px[take]]=True
    # Extend UV islands into the padding before mip generation.
    for _ in range(7):
        prev=used.copy(); data=buffer.copy()
        for axis,shift in ((0,1),(0,-1),(1,1),(1,-1)):
            valid=np.roll(prev,shift,axis)&~used
            buffer[valid]=np.roll(data,shift,axis)[valid];used[valid]=True
    Image.fromarray(np.uint8(np.clip(buffer[::-1],0,1)*255+.5)).save(out/(name+"-stain-zone.png"))


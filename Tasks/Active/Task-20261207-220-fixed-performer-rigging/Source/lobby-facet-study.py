"""Bake eight PNGs from the original Game JPEGs and four Stage0 meshes.

From the project root, run with Python 3, Pillow, NumPy and Blender on PATH:
    python Tasks/Active/Task-20261207-220-fixed-performer-rigging/Source/lobby-facet-study.py
Use --blender PATH to select the executable, or --output DIR for a separate preview.
"""
import argparse
from pathlib import Path
import subprocess
import sys
import tempfile

import numpy as np


ROOT = Path(__file__).resolve().parents[4]
ASSETS = ROOT / "Assets/_ThirdParty/CharacterArt/FixedPerformers"
SOURCE = ASSETS / "Source~"
ORIGINALS = ASSETS / "Game/Textures"
DEST = SOURCE / "Review/Lobby-facet-study/Textures"
ACTORS = ("Cat", "Penguin", "Monkey", "Seal")


def extract(directory, version="cuts"):
    import bpy

    for actor in ACTORS:
        bpy.ops.wm.open_mainfile(filepath=str(SOURCE / actor / f"{actor}-{version}.blend"),
                                 load_ui=False, use_scripts=False)
        obj = bpy.data.objects["Stage0"]
        mesh = obj.data
        mesh.calc_loop_triangles()
        points = np.array([(obj.matrix_world @ v.co)[:] for v in mesh.vertices])
        uv = np.array([loop.uv[:] for loop in mesh.uv_layers["UVMap"].data])
        for index, slot in enumerate(obj.material_slots):
            name = slot.material.name
            if not name.endswith("_basecolor"):
                continue
            original = ORIGINALS / (name + ".jpg")
            if version == "cuts":
                image = slot.material.node_tree.nodes["Image Texture"].image
                source = (image.packed_file.data if image.packed_file else
                          Path(bpy.path.abspath(image.filepath)).read_bytes())
                assert original.read_bytes() == source, f"Stage0 albedo mismatch: {name}"
            triangles = [t for t in mesh.loop_triangles if t.material_index == index]
            faces = np.array([t.vertices[:] for t in triangles])
            loops = np.array([t.loops[:] for t in triangles])
            np.savez(directory / f"{actor}-{name}.npz", points=points,
                     faces=faces, uv=uv[loops])


# Coordinates below are turns around a limb and distance along its length.
# Each polygon is a single painted plane. The knee light and outer return share
# an edge; the rear plane crosses the rear meridian without a texture seam.
KNEE = (
    (1.33, ((-.20,.62),(-.04,.77),(.16,.59),(.055,.37),(-.15,.29))),
    (.70,  ((.16,.59),(.34,.72),(.42,.45),(.24,.22),(.055,.37))),
    (1.19, ((.34,.72),(.55,.67),(.67,.43),(.51,.29),(.42,.45))),
    (.82,  ((-.19,.59),(-.13,.31),(-.01,.11),(-.16,.17),(-.28,.38))),
)
SLEEVE = (
    (1.22, ((-.16,.14),(.03,.07),(.20,.32),(.13,.56),(-.08,.43))),
    (.76,  ((.13,.56),(.29,.35),(.45,.48),(.40,.74),(.23,.86))),
    (1.14, ((.46,.22),(.64,.13),(.75,.43),(.64,.67),(.48,.53))),
)
JACKET = (
    (1.16, ((.03,.74),(.17,.86),(.25,.65),(.19,.34),(.08,.45))),
    (.82,  ((.19,.34),(.25,.65),(.40,.77),(.35,.38),(.27,.18))),
    (1.12, ((.38,.61),(.46,.80),(.55,.67),(.56,.44),(.44,.32))),
)

# Leg center at ankle/knee and upper thigh, knee-height shift, shoulder and
# cuff center (x,z), and jacket hem/shoulder in fractions of standing height.
FIT = {
    "Cat":     (.104,.067,-.015,(.103,.728),(.222,.566),(.646,.782)),
    "Penguin": (.097,.059, .010,(.104,.730),(.239,.556),(.541,.785)),
    "Monkey":  (.102,.063, .000,(.107,.731),(.241,.565),(.546,.764)),
    "Seal":    (.109,.068,-.005,(.115,.737),(.276,.526),(.554,.778)),
}


def planes(turn, length, shapes):
    result = np.ones_like(length)
    for value, corners in shapes:
        # Recenter the cylindrical seam opposite this specific polygon.
        center = np.mean([p[0] for p in corners])
        x = (turn-center+.5) % 1 + center-.5
        inside = np.zeros(len(x), dtype=bool)
        for (a,b),(c,d) in zip(corners, corners[1:]+corners[:1]):
            if d != b:
                inside ^= ((b>length)!=(d>length)) & (x<(c-a)*(length-b)/(d-b)+a)
        result[inside] = value
    return result


def surface_samples(mesh, size, *, with_face_ids=False):
    # Sample at texel centers, keeping all surface owners of overlapped UVs.
    w,h = size
    points = mesh["points"]
    low,high = points.min(axis=0),points.max(axis=0)
    points = (points-[(low[0]+high[0])/2,(low[1]+high[1])/2,low[2]])/(high[2]-low[2])
    uv = mesh["uv"]*[w,-h]+[-.5,h-.5]
    positions, indices, face_ids = [], [], []
    for face_id, (face, (a,b,c)) in enumerate(zip(mesh["faces"],uv)):
        x0,y0 = np.maximum(0,np.ceil(np.minimum(np.minimum(a,b),c))).astype(int)
        x1,y1 = np.minimum([w-1,h-1],np.floor(np.maximum(np.maximum(a,b),c))).astype(int)
        den = (b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
        if x1<x0 or y1<y0 or abs(den)<1e-8:
            continue
        yy,xx=np.ogrid[y0:y1+1,x0:x1+1]
        u=((b[1]-c[1])*(xx-c[0])+(c[0]-b[0])*(yy-c[1]))/den
        v=((c[1]-a[1])*(xx-c[0])+(a[0]-c[0])*(yy-c[1]))/den
        rows,cols=np.nonzero((u>=0)&(v>=0)&(u+v<=1))
        if len(rows):
            pa,pb,pc=points[face]
            positions.append(pc+u[rows,cols,None]*(pa-pc)+v[rows,cols,None]*(pb-pc))
            indices.append((rows+y0)*w+cols+x0)
            if with_face_ids:
                face_ids.append(np.full(len(rows),face_id,dtype=np.int32))
    samples = np.concatenate(indices), np.concatenate(positions)
    return (*samples, np.concatenate(face_ids)) if with_face_ids else samples


def paint(actor, name, positions, rgb):
    x,y,z=positions.T
    outer=np.abs(x)
    r,g,b=rgb.astype(float).T
    ankle,thigh,offset,shoulder,cuff,(hem,top)=FIT[actor]
    zone=np.zeros(len(z),np.uint8)
    gain=np.ones(len(z))
    leg_center=np.interp(z,[.15,.45],[ankle,thigh])
    leg_turn=np.arctan2(outer-leg_center,-(y-.008))/(2*np.pi)
    pants=(outer<.205)&(z>.105)&(z<.495)
    jacket=(outer<.114)&(z>hem)&(z<top)
    dx,dz=np.subtract(cuff,shoulder)
    along=((outer-shoulder[0])*dx+(z-shoulder[1])*dz)/(dx*dx+dz*dz)
    radial=(-(outer-shoulder[0])*dz+(z-shoulder[1])*dx)/np.hypot(dx,dz)
    sleeves=(outer>.105)&(along>-.04)&(along<1.02)&(np.abs(radial)<.059)
    if actor=="Seal":
        part=int(name.split("_part_")[1].split("_")[0])
        navy=(b>g+12)&(g>r+2)&(r<108)
        pants &= (part in (2,3)) & (r<140)&(b>=r-3)
        jacket &= (part==1) & navy
        sleeves = (part in (5,6)) & (along<1.02) & navy
    elif actor=="Cat":
        plum=(r>g+25)&(b>g+20)&(r<160)
        pants &= ((r<120)&(b>=r-5))|plum
        jacket &= plum
        sleeves &= plum
    elif actor=="Penguin":
        blue=(b>r+12)&(g>r+8)&(b<175)
        # Both colors of the original striped trousers take the same plane.
        pants &= (r<145)&(b>=r-4)
        jacket &= blue
        sleeves &= blue
    else:
        pants &= (r<125)&(b>=r-6)
        jacket &= (r>155)&(r>2*g)&(g<103)
        sleeves &= (r<110)&(np.abs(r-g)<25)&(np.abs(g-b)<24)
    zone[jacket]=1
    zone[sleeves]=2
    zone[pants]=3
    jacket_turn=np.arctan2(outer,-(y-.003))/(2*np.pi)
    # Small bilateral offsets avoid a stamped left/right knee pair.
    side_offset=np.where(x<0,.036,-.018)
    for tag,angle,dist,shapes in (
        (3,leg_turn+side_offset,(z-.11+offset)/.385+side_offset*.52,KNEE),
        (2,np.arctan2(radial,-(y-.013))/(2*np.pi)+side_offset,along,SLEEVE),
        (1,jacket_turn,(z-hem)/(top-hem),JACKET),
    ):
        active=zone==tag
        gain[active]=planes(angle[active],dist[active],shapes)
    return zone,gain


def bake(directory, output):
    from PIL import Image

    files=[]
    for geom in sorted(directory.glob("*.npz")):
        actor,name=geom.stem.split("-",1)
        if actor=="Seal" and int(name.split("_part_")[1].split("_")[0]) not in (1,2,3,5,6):
            continue
        with Image.open(ORIGINALS/(name+".jpg")) as image:
            size=image.size
            original=np.asarray(image.convert("RGB")).reshape(-1,3)
        with np.load(geom) as mesh:
            indices,xyz=surface_samples(mesh,size)
        zone,gain=paint(actor,name,xyz,original[indices])
        # Any non-garment owner of a shared texel vetoes a change there.
        protect=np.ones(len(original),bool)
        protect[indices]=False
        protect[indices[zone==0]]=True
        gains=np.ones(len(original))
        gains[indices]=gain
        editable=~protect
        base=original.astype(float)
        if actor=="Seal" and "_part_" in name and name.split("_part_")[1][0] in "56":
            # Remove baked-in narrow navy highlights, keeping the warm cuff,
            # its antialiased edge and non-cloth texels at their source values.
            navy=editable
            median=np.median(original[navy],axis=0)
            base[navy]=median
            print(name,"flat navy RGB",median.astype(int).tolist(),flush=True)
        # Scale hue uniformly. Limit gains on bright, saturated cloth before
        # quantizing so a clipped red channel cannot shift the vest hue.
        gains=np.minimum(gains,255/np.maximum(1,base.max(axis=1)))
        result=original.copy()
        result[editable]=np.rint(base[editable]*gains[editable,None]).astype(np.uint8)
        changed=np.any(result!=original,axis=1)
        assert changed.sum()>1000 and not np.any(changed & protect),name
        for left,right in ((0,1),(1,2),(2,0)):
            assert not np.any((original[:,left]>original[:,right]) &
                              (result[:,left]<result[:,right]) & changed),name
        path=output/(name+".png")
        Image.fromarray(result.reshape(size[1],size[0],3)).save(path)
        with Image.open(path) as saved:
            assert saved.size==size and np.array_equal(np.asarray(saved).reshape(-1,3),result)
        counts=[int(np.count_nonzero((xyz[:,1]*sign>.015)&(gain!=1)&editable[indices]))
                for sign in (-1,1)]
        assert min(counts)>0,(name,counts)
        print(actor,path.name,size,"changed",changed.sum(),"front/back plane samples",counts,flush=True)
        files.append(path)
    assert len(files)==8
    return files


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--blender",default="blender")
    parser.add_argument("--output",type=Path,default=DEST)
    args=parser.parse_args()
    with tempfile.TemporaryDirectory() as temp:
        work=Path(temp)
        subprocess.run([args.blender,"-b","--factory-startup","--disable-autoexec",
                        "--python-exit-code","3","-P",str(Path(__file__).resolve()),
                        "--","--extract",str(work)],check=True)
        ready=work/"ready"
        ready.mkdir()
        files=bake(work,ready)
        args.output.mkdir(parents=True,exist_ok=True)
        for src in files:
            (args.output/src.name).write_bytes(src.read_bytes())


if __name__=="__main__":
    if "--extract" in sys.argv:
        extract(Path(sys.argv[sys.argv.index("--extract")+1]))
    else:
        main()

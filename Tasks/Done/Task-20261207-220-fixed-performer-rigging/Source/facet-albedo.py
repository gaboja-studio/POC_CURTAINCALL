"""Bake broad cloth values from connected faces of the production Stage0 meshes.

Run with Python, NumPy and Pillow: facet-albedo.py --blender PATH [--proof].
Blender stages, reopens and checks all four packed projects before publication.
"""
import argparse
from collections import defaultdict
import hashlib
import json
import os
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
import tempfile

import numpy as np

HERE = Path(__file__).resolve().parent
study = runpy.run_path(str(HERE / "lobby-facet-study.py"))
SOURCE, ORIGINALS = study["SOURCE"], study["ORIGINALS"]
DEST = ORIGINALS / "Faceted"
REVIEW = SOURCE / "Review/Geometry-study"
ACTORS = study["ACTORS"]


def digest(data):
    return hashlib.sha256(data).hexdigest()


def add_array(hasher, array):
    array = np.ascontiguousarray(array)
    hasher.update(str((array.shape, array.dtype.str)).encode())
    hasher.update(array.tobytes())


def surface_id(points, faces, uv):
    hasher = hashlib.sha256()
    for arr in (points, faces, uv):
        add_array(hasher, arr)
    return hasher.hexdigest()


def cloth_planes(points, faces):
    """Group connected, nearly coplanar triangles. No UV-based tessellation."""
    tri = points[faces] / np.ptp(points[:, 2])
    cross = np.cross(tri[:, 1]-tri[:, 0], tri[:, 2]-tri[:, 0])
    area = np.linalg.norm(cross, axis=1)
    normals = cross / np.maximum(area[:, None], 1e-12)
    # Imported UV splits can give the same physical edge different vertex IDs.
    _, weld = np.unique(points.round(6), axis=0, return_inverse=True)
    edges = {}
    neighbours = []
    for f, inds in enumerate(weld[faces]):
        for a, b in zip(inds, (inds[1], inds[2], inds[0])):
            key = (min(a,b), max(a,b))
            other = edges.setdefault(key, f)
            if other != f:
                neighbours.append((float(normals[f] @ normals[other]), f, other))
    parent = np.arange(len(faces))
    vectors = cross.copy()
    weights = area.copy()

    def root(i):
        while i != parent[i]:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    # Merge closest normals first. Constrain the region's total angular spread
    # to keep the distinct front, outer and rear planes of a trouser leg.
    for similarity, a, b in sorted(neighbours, reverse=True):
        if similarity < .89:
            break
        a,b = root(a),root(b)
        if a == b:
            continue
        total = vectors[a]+vectors[b]
        mass = weights[a]+weights[b]
        if np.linalg.norm(total) < .990 * mass:
            continue
        if weights[a] < weights[b]:
            a,b = b,a
        parent[b] = a
        weights[a] = mass
        vectors[a] = total
    groups = np.array([root(i) for i in range(len(faces))])
    n = vectors / np.maximum(np.linalg.norm(vectors, axis=1)[:,None], 1e-12)
    # A soft, lateral studio value pattern, readable around the body. Nearby
    # slopes share one of eight tonal steps. Tiny isolated bevels stay quiet.
    direction = n @ np.array([-.78,-.24,.58])
    bands = np.round(np.clip(direction,-1,1)*3.5) / 3.5
    contrast = np.clip(weights/.00065,.22,1)
    return groups, (bands * contrast)[groups]


def smoothstep(low, high, value):
    t = np.clip((value-low)/(high-low), 0, 1)
    return t*t*(3-2*t)


def palette_family(actor, rgb):
    r,g,b = rgb.astype(np.float32).T
    if actor == "Cat":
        return (r-g > 25) & (b-g > 20)
    if actor == "Penguin":
        return (b-r > 12) & (g-r > 8)
    if actor == "Monkey":
        return r-g > 40
    return np.zeros(len(rgb),bool)


def sample_zones(mesh, size, actor, name, original):
    indices, xyz, face = study["surface_samples"](mesh,size,with_face_ids=True)
    zone, _ = study["paint"](actor,name,xyz,original[indices])
    return indices, zone, face


def pad_gutter(delta, used, steps=4):
    """Extend corrections into empty atlas gutters only; never cross a UV owner."""
    from PIL import ImageFilter, Image
    filled = used.copy()
    for _ in range(steps):
        expanded = np.asarray(Image.fromarray(filled).filter(ImageFilter.MaxFilter(3))) != 0
        edge = expanded & ~filled
        yy,xx = np.nonzero(edge)
        total = np.zeros((len(yy),3),np.float32)
        count = np.zeros(len(yy),np.float32)
        for dx,dy in ((-1,0),(1,0),(0,-1),(0,1),(-1,-1),(1,-1),(-1,1),(1,1)):
            y = np.clip(yy+dy,0,filled.shape[0]-1)
            x = np.clip(xx+dx,0,filled.shape[1]-1)
            weight = filled[y,x].astype(np.float32)
            total += delta[y,x]*weight[:,None]
            count += weight
        delta[yy,xx] = total/np.maximum(count[:,None],1)
        filled = expanded


def bake(atlas, work):
    from PIL import Image
    actor,name = atlas.stem.split("-",1)
    with Image.open(ORIGINALS/(name+".jpg")) as image:
        width,height = image.size
        original = np.asarray(image.convert("RGB")).reshape(-1,3)
    with np.load(atlas) as archive:
        mesh = {k:archive[k] for k in ("points","faces","uv")}
    groups, tone = cloth_planes(mesh["points"], mesh["faces"])
    src = original.astype(np.float32)
    family = palette_family(actor,original)
    ix,zone,face = sample_zones(mesh,(width,height),actor,name,original)
    pigments = {}
    for section in (1,2,3):
        for color in (False,True):
            selected = ix[(zone==section)&(family[ix]==color)]
            if len(selected) >= 16:
                pigments[section,color] = np.median(src[np.unique(selected)],axis=0)

    used = np.zeros(len(src),bool)
    protected = np.zeros(len(src),bool)
    covered = np.zeros(len(src),np.float32)
    delta = np.zeros_like(src)
    groups_used = set()
    # Four stratified samples resolve diagonal UV edges. For overlapping islands
    # average all garment owners of each subsample; any original mark vetoes it.
    for sx,sy in ((-.25,-.25),(.25,-.25),(-.25,.25),(.25,.25)):
        shifted = dict(mesh,uv=mesh["uv"]+[sx/width,sy/height])
        ix,zone,face = sample_zones(shifted,(width,height),actor,name,original)
        used[ix] = True
        counts = np.bincount(ix,minlength=len(src))
        veto = np.zeros(len(src),bool)
        veto[ix[zone==0]] = True
        protected |= veto
        weight = 1 / counts[ix]
        for (section,color), pigment in pigments.items():
            sel = (zone==section)&(family[ix]==color)&~veto[ix]
            pix, tris = ix[sel],face[sel]
            if not len(pix):
                continue
            residue = src[pix]-pigment
            # Pigment distance preserves the ink and AA fringe of original stripes,
            # plackets, trim and emblems. Inside the cloth, remove baked wrinkle detail.
            chroma = np.ptp(residue,axis=1)
            distance = np.max(np.abs(residue),axis=1)
            keep = (1-smoothstep(15,42,chroma))*(1-smoothstep(32,73,distance))
            plane = tone[tris]
            # Dark cloth needs an absolute value interval to remain legible at lobby size.
            amplitude = np.clip(pigment.max()*.23,11,29)
            target = pigment*(1 + (amplitude/max(1,pigment.max()))*plane[:,None])
            target = target + .055*residue
            change = (target-src[pix])*(keep*weight[sel])[:,None]
            np.add.at(delta,pix,change)
            np.add.at(covered,pix,weight[sel]*keep)
            groups_used.update(np.unique(groups[tris[keep>.5]]).tolist())
    delta *= .25
    delta[protected] = 0
    covered[protected] = 0
    pad_gutter(delta.reshape(height,width,3),used.reshape(height,width))
    out = np.rint(src+delta).clip(0,255).astype(np.uint8)
    assert np.array_equal(out[protected],original[protected])
    changed = np.any(out!=original,axis=1)
    assert (changed & used).sum()>1000 and groups_used
    result = work/(name+".png")
    Image.fromarray(out.reshape(height,width,3)).save(result)
    with Image.open(result) as check:
        assert np.array_equal(np.asarray(check).reshape(-1,3),out)
    return {"actor":actor,"material":name,"uv":"UVMap",
            "stage0MaterialTriangles":len(mesh["faces"]),
            "surfaceSha256":surface_id(mesh["points"],mesh["faces"],mesh["uv"]),
            "pngSha256":digest(result.read_bytes()),"size":[width,height],
            "clothPlaneGroups":len(groups_used),"supersamples":4,
            "protectedSampledTexels":int(protected.sum()),"changedProtectedTexels":0,
            "adjustedSurfaceTexels":int((changed & used).sum()),
            "changedGutterTexels":int((changed & ~used).sum())}


def geometry_signature():
    import bpy
    hasher = hashlib.sha256()
    for obj in sorted((o for o in bpy.context.scene.objects if o.type=="MESH"),key=lambda o:o.name):
        mesh = obj.data
        hasher.update(obj.name.encode())
        add_array(hasher,np.array(obj.matrix_world))
        for collection, key, size, dtype in (
            (mesh.vertices,"co",3,np.float32),(mesh.loops,"vertex_index",1,np.int32),
            (mesh.polygons,"loop_total",1,np.int32),(mesh.polygons,"material_index",1,np.int32),
        ):
            values = np.empty(len(collection)*size,dtype=dtype)
            collection.foreach_get(key,values)
            add_array(hasher,values)
        for layer in mesh.uv_layers:
            hasher.update(layer.name.encode())
            values = np.empty(len(layer.data)*2,dtype=np.float32)
            layer.data.foreach_get("uv",values)
            add_array(hasher,values)
        for slot in obj.material_slots:
            hasher.update(slot.name.encode()+b"\0")
    return hasher.hexdigest()


def base_texture(material):
    output = next(n for n in material.node_tree.nodes if n.type=="OUTPUT_MATERIAL" and n.is_active_output)
    bsdf = output.inputs["Surface"].links[0].from_node
    assert bsdf.type=="BSDF_PRINCIPLED",material.name
    tex = bsdf.inputs["Base Color"].links[0].from_node
    assert tex.type=="TEX_IMAGE" and tex.image and tex.projection=="FLAT",material.name
    if tex.inputs["Vector"].is_linked:
        uv = tex.inputs["Vector"].links[0].from_node
        assert uv.type=="UVMAP" and uv.uv_map in ("","UVMap"),material.name
    return tex


def pack(work):
    import bpy
    stats = json.loads((work/"albedo.json").read_text())
    for actor in ACTORS:
        path = SOURCE/actor/(actor+"-faceted.blend")
        bpy.ops.wm.open_mainfile(filepath=str(path),load_ui=False,use_scripts=False)
        geometry = geometry_signature()
        obj = bpy.data.objects["Stage0"]
        mesh = obj.data
        mesh.calc_loop_triangles()
        points = np.array([(obj.matrix_world@v.co)[:] for v in mesh.vertices])
        assert next(u.name for u in mesh.uv_layers if u.active_render)=="UVMap"
        uv = np.array([loop.uv[:] for loop in mesh.uv_layers["UVMap"].data])
        expected = {name for name,s in stats.items() if s["actor"]==actor}
        assigned = set()
        for index,material in enumerate(mesh.materials):
            key = material.name+".png"
            if key not in expected:
                continue
            tris = [t for t in mesh.loop_triangles if t.material_index==index]
            faces = np.array([t.vertices[:] for t in tris])
            loops = np.array([t.loops[:] for t in tris])
            assert surface_id(points,faces,uv[loops])==stats[key]["surfaceSha256"],key
            tex = base_texture(material)
            image = bpy.data.images.load(str(work/key),check_existing=False)
            image.colorspace_settings.name = "sRGB"
            image.pack()
            assert digest(image.packed_file.data)==stats[key]["pngSha256"],key
            relative = "//"+os.path.relpath(DEST/key,path.parent).replace(os.sep,"/")
            image.filepath = relative
            for packed in image.packed_files:
                packed.filepath = relative
            tex.image = image
            tex.interpolation = "Linear"
            assigned.add(key)
        assert assigned==expected and len(expected)==(5 if actor=="Seal" else 1)
        bpy.context.preferences.filepaths.save_version=0
        # Preserve the original blend-relative paths when moving the staged file back.
        staged = work/path.name
        bpy.ops.wm.save_as_mainfile(filepath=str(staged),relative_remap=False,compress=True)
        bpy.ops.wm.open_mainfile(filepath=str(staged),load_ui=False,use_scripts=False)
        assert geometry_signature()==geometry,actor
        for key in expected:
            mat = bpy.data.materials[stats[key]["material"]]
            image = base_texture(mat).image
            assert image.packed_file and digest(image.packed_file.data)==stats[key]["pngSha256"],key
            assert (path.parent/image.filepath.removeprefix("//")).resolve()==(DEST/key).resolve(),key
            objects = [o for o in bpy.context.scene.objects if o.type=="MESH"
                       and any(slot.material==mat for slot in o.material_slots)]
            assert any(o.name=="Stage0" for o in objects)
            stats[key].update(linkedMeshes=len(objects),meshLayoutSha256=geometry,packedVerified=True)
    (work/"albedo.json").write_text(json.dumps(stats,indent=2)+"\n",encoding="utf8")


def render_proof(work):
    """Use the linked packed base colors in emission so lighting cannot supply the facets."""
    import bpy
    from mathutils import Vector
    for actor in ACTORS:
        for version in ("previous","revised"):
            path = (SOURCE/actor if version=="previous" else work)/(actor+"-faceted.blend")
            bpy.ops.wm.open_mainfile(filepath=str(path),load_ui=False,use_scripts=False)
            src = bpy.data.objects["Stage0"]
            for rig in bpy.context.scene.objects:
                if rig.type=="ARMATURE":
                    rig.data.pose_position="REST"
            bpy.context.view_layer.update()
            graph=bpy.context.evaluated_depsgraph_get()
            evaluated=src.evaluated_get(graph)
            model=bpy.data.objects.new("Rest proof",bpy.data.meshes.new_from_object(evaluated,depsgraph=graph))
            model.matrix_world=evaluated.matrix_world.copy()
            scene=bpy.data.scenes.new("Packed base color")
            scene.collection.objects.link(model)
            for material in model.data.materials:
                tex=base_texture(material)
                assert tex.image.packed_file,material.name
                output=next(n for n in material.node_tree.nodes if n.type=="OUTPUT_MATERIAL" and n.is_active_output)
                emission=material.node_tree.nodes.new("ShaderNodeEmission")
                material.node_tree.links.new(tex.outputs["Color"],emission.inputs["Color"])
                material.node_tree.links.new(emission.outputs[0],output.inputs["Surface"])
            lens=bpy.data.cameras.new("Matched camera")
            lens.type="ORTHO"
            lens.ortho_scale=1.085
            cam=bpy.data.objects.new("Camera",lens)
            scene.collection.objects.link(cam)
            scene.camera=cam
            scene.render.engine="CYCLES"
            scene.cycles.device="CPU"
            scene.cycles.samples=6
            scene.cycles.seed=11
            scene.cycles.max_bounces=1
            scene.cycles.use_denoising=False
            scene.render.film_transparent=True
            scene.render.resolution_x,scene.render.resolution_y=348,448
            scene.render.resolution_percentage=100
            scene.render.image_settings.file_format="PNG"
            scene.render.image_settings.color_mode="RGBA"
            scene.view_settings.view_transform="Standard"
            for view,xyz in (("front",(0,-1,0)),("side",(1,0,0)),("back",(0,1,0))):
                direction=Vector(xyz)
                cam.location=Vector((0,0,.505))+direction*3
                cam.rotation_euler=(-direction).to_track_quat("-Z","Y").to_euler()
                bpy.ops.render.render(scene=scene.name)
                bpy.data.images["Render Result"].save_render(
                    str(work/f"{actor}-{version}-{view}.png"),scene=scene)


def proof_sheet(work):
    from PIL import Image, ImageDraw, ImageFont
    names = ("Penguin","Seal","Cat","Monkey")
    sheet=Image.new("RGB",(2160,2050),"#f7f6f1")
    draw=ImageDraw.Draw(sheet)
    def font(size):
        return ImageFont.truetype("segoeui.ttf",size)
    draw.text((32,16),"Costume albedo on the final meshes",font=font(36),fill="#17232a")
    draw.text((32,68),"Stage0 rest pose   /   Packed base color   /   Unlit",font=font(21),fill="#374750")
    for col,view in enumerate(("Front","Side","Back")):
        for j,label in enumerate(("Previous","Revised")):
            x=28+(2*col+j)*351
            draw.text((x,116),f"{view}   /   {label}",font=font(21),fill="#27363c")
    for row,name in enumerate(names):
        top=153+row*472
        draw.text((29,top),name,font=font(21),fill="#26383e")
        for col,view in enumerate(("front","side","back")):
            previous=None
            for j,version in enumerate(("previous","revised")):
                im=Image.open(work/f"{name}-{version}-{view}.png").convert("RGBA")
                a=np.asarray(im)
                if j==0:
                    previous=a
                else:
                    assert np.array_equal(previous[:,:,3],a[:,:,3]),name+" silhouette changed"
                    diff=np.abs(previous[:,:,:3].astype(int)-a[:,:,:3])
                    assert ((diff.max(axis=2)>3)&(a[:,:,3]>240)).sum()>300,(name,view)
                panel=Image.new("RGB",im.size,"#a7a8a5")
                panel.paste(im,mask=im.getchannel("A"))
                sheet.paste(panel,(28+(2*col+j)*351,top+30))
    result=work/"packed-albedo-planes.png"
    sheet.save(result,optimize=True)
    return result


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--blender",required=True)
    parser.add_argument("--proof",action="store_true")
    args=parser.parse_args()
    blender=[args.blender,"-b","--factory-startup","--disable-autoexec","-t","8",
             "--python-exit-code","1","-P",str(Path(__file__).resolve()),"--"]
    with tempfile.TemporaryDirectory(prefix="performer-albedo-") as scratch:
        work=Path(scratch)
        subprocess.run([*blender,"extract",str(work)],check=True)
        stats={}
        targets=sorted(DEST.glob("*.png"))
        assert len(targets)==8
        for target in targets:
            atlas,=work.glob("*-"+target.stem+".npz")
            stats[target.name]=bake(atlas,work)
            print("Baked",target.name,stats[target.name]["adjustedSurfaceTexels"],flush=True)
        (work/"albedo.json").write_text(json.dumps(stats),encoding="utf8")
        subprocess.run([*blender,"pack",str(work)],check=True)
        outputs=targets+[SOURCE/n/(n+"-faceted.blend") for n in ACTORS]+[REVIEW/"albedo.json"]
        if args.proof:
            subprocess.run([*blender,"proof",str(work)],check=True)
            outputs.append(REVIEW/proof_sheet(work).name)
        # All generated assets have passed their checks before any production file changes.
        backup=work/"rollback"
        backup.mkdir()
        written=[]
        try:
            for target in outputs:
                if target.exists():
                    shutil.copy2(target,backup/target.name)
                written.append(target)
                shutil.copyfile(work/target.name,target)
                assert digest(target.read_bytes())==digest((work/target.name).read_bytes())
        except BaseException:
            for target in reversed(written):
                old=backup/target.name
                if old.exists():
                    shutil.copy2(old,target)
                else:
                    target.unlink(missing_ok=True)
            raise
        print("Published and verified",len(targets),"maps and",len(ACTORS),"Blender projects.",flush=True)


if __name__=="__main__":
    if "--" not in sys.argv:
        main()
    else:
        mode,directory=sys.argv[sys.argv.index("--")+1:]
        work=Path(directory)
        if mode=="extract":
            study["extract"](work,version="faceted")
        elif mode=="pack":
            pack(work)
        elif mode=="proof":
            render_proof(work)
        else:
            raise ValueError(mode)

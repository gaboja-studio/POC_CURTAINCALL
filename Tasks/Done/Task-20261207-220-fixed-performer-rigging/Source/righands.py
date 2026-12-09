"""Build a continuous mirrored palm, five webbed outlets and articulated digits."""
from collections import defaultdict
import math

import bmesh
import bpy
import numpy as np
from mathutils import Quaternion, Vector
from mathutils.bvhtree import BVHTree

DIGITS = ("Thumb", "Index", "Middle", "Ring", "Pinky")
# Centre of the actual glove section, measured in the normalized one-metre model.
CUFF = {"Cat": (.246,.017,.526), "Monkey": (.264,.020,.534),
        "Penguin": (.256,.038,.534), "Seal": (.29524,-.050,.52368)}
SCALE = {"Cat": .98, "Monkey": 1.04, "Penguin": 1.0, "Seal": 1.06}
PREFIX = "mixamorig:"


def unit(vector):
    return vector / np.linalg.norm(vector)


def towards_pad(digit, sign):
    # This is the rest-space flexion target used by the existing QA actions.
    return Vector((-.75*sign,-.72,.15) if digit == "Thumb" else (0,-1,0))


def template():
    """Local millimetres: radial (thumb), palmar, distal. Shared web edges."""
    points, weights, faces, regions = [], [], [], []
    chains = {}
    def vertex(p, influences=None):
        points.append(np.array(p, dtype=float))
        weights.append(influences or {"": 1.})
        return len(points)-1
    def face(vertices, region=1):
        faces.append(vertices)
        regions.append(region)

    rows = []
    # Wider knuckles, a convex back and raised thenar/hypothenar pads.
    for row,(dist,width,depth) in enumerate(((6,22,17),(13,22,15),
                (21,24,14),(31,26,13),(42,27,11),(53,27,8))):
        grid = {}
        for ix in range(9):
            r = (ix-4)/4
            for pad in (-1,1):
                arch = math.sqrt(max(.15,1-.82*r*r))
                bulge = (3.6*abs(r)**1.7 + 2.2*max(r,0)) * math.sin(math.pi*row/5)
                # A rounded knuckle line steps back toward the little finger.
                reach = (1.5-5.5*r*r+2*r)*(row/5)**2
                if row == 5 and ix % 2 == 0:
                    reach -= 2.2
                grid[ix,pad] = vertex((r*width, pad*depth*arch +
                    (bulge if pad==1 else 0) + 1.6*r*r, dist+reach))
        for ix in (range(0,9,2) if row==5 else (0,8)):
            mid = (points[grid[ix,1]]+points[grid[ix,-1]])/2
            if row==5 and ix not in (0,8):
                mid[2]-=3
            grid[ix,0]=vertex(mid)
        rows.append(grid)

    def contour(grid):
        return ([grid[i,1] for i in range(9)] + [grid[8,0]] +
                [grid[i,-1] for i in reversed(range(9))]+[grid[0,0]])
    for row,(a,b) in enumerate(zip(rows,rows[1:])):
        old,new=contour(a),contour(b)
        for j in range(len(old)):
            if row in (1,2) and j in (8,9):
                continue  # Side socket, opening into the thenar pad.
            k=(j+1)%len(old)
            face([old[j],old[k],new[k],new[j]])

    def finger(digit, socket, joints, width, thick):
        joints = np.asarray(joints, dtype=float)
        chains[digit] = joints.copy()
        # The hinge sits just beneath the palmar crease. Allow the inner skin
        # to fold around it during a power grip without inverting the pad.
        inset = np.array([-.55,.83,0]) if digit=="Thumb" else np.array([0,1.,0])
        chains[digit][:3] += np.array([2.8,1.9,1.2])[:,None]*inset
        region = 2 + DIGITS.index(digit)
        center = np.mean([points[i] for i in socket],axis=0)
        direction=unit(joints[1]-joints[0])
        # Preserve socket winding and phase when changing to an elliptic section.
        broad = np.array([1.,0.,0.]) if digit!="Thumb" else np.array([0.,0.,1.])
        broad = unit(broad-direction*(broad@direction))
        normal = unit(np.cross(direction,broad))
        radial = np.array([points[i]-center for i in socket])
        angles=np.unwrap(np.arctan2(radial@normal,radial@broad))
        winding=np.sign(angles[-1]-angles[0])
        steps=np.arange(len(socket))*winding*2*math.pi/len(socket)
        phase=np.angle(np.mean(np.exp(1j*(angles-steps))))
        angles=phase+steps
        # The web follows the proximal bones on both banks. The palm remains
        # dominant where adjacent digits share a vertex.
        for vi in socket:
            parent_weight = .38 if digit == "Thumb" else .40
            weights[vi][""] -= parent_weight
            weights[vi][digit+"1"] = parent_weight
        last=socket
        for t, radius in ((.50,.98),(.76,.95),(.90,.97),(1.,1.01),(1.15,.92),
                          (1.63,.82),(1.90,.84),(2.,.87),(2.18,.80),(2.58,.77),
                          (2.83,.72),(2.95,.50)):
            j=int(t)
            p=joints[j]+(joints[j+1]-joints[j])*(t-j)
            tangent=unit(joints[j+1]-joints[j])
            cross=unit(broad-tangent*(broad@tangent))
            depth=unit(np.cross(tangent,cross))
            # Blend only across this digit's joint, never across nearby fingers.
            labels=["",digit+"1",digit+"2",digit+"3"]
            blend=np.clip((t+.32)/.64,0,1) if t<.5 else np.clip((t-j+.46)/.92,0,1)
            if .5<=t<1 or 1.5<=t<2:
                nxt=j+1
                blend=np.clip((t-nxt+.46)/.92,0,1)
                infl={labels[nxt]:1-blend,labels[nxt+1]:blend}
            else:
                infl={labels[j]:1-blend,labels[j+1]:blend}
            ring=[vertex(p+radius*(cross*width*math.cos(a)+depth*thick*math.sin(a)),infl)
                  for a in angles]
            for i in range(len(ring)):
                k=(i+1)%len(ring)
                face([last[i],last[k],ring[k],ring[i]],region)
            last=ring
        tip=vertex(joints[-1],{digit+"3":1.})
        for i in range(len(last)):
            face([last[i],last[(i+1)%len(last)],tip],region)

    g=rows[-1]
    for k,(digit,length,fan,depth) in enumerate((
            ("Pinky",34.,-5.8,4.4),("Ring",43.,-2.4,3.),
            ("Middle",48.,1.,2.),("Index",44.,4.8,2.8))):
        a=2*k
        socket=[g[a,1],g[a+1,1],g[a+2,1],g[a+2,0],
                g[a+2,-1],g[a+1,-1],g[a,-1],g[a,0]]
        base=np.mean([points[i] for i in socket],axis=0)
        base[2]-=1.5
        joints=[base+np.array((fan*t,depth*t*t+1.2*t,length*t))
                for t in (0,.44,.75,1)]
        finger(digit,socket,joints,5.3 if k==0 else 6.0,4.8 if k==0 else 6.1)

    sock=[rows[1][8,1],rows[2][8,1],rows[3][8,1],rows[3][8,0],
          rows[3][8,-1],rows[2][8,-1],rows[1][8,-1],rows[1][8,0]]
    finger("Thumb", sock, [(24,1,22),(39,7,30),(46,11,42),(50,14,54)],7,6.2)
    return points,weights,faces,regions,chains,contour(rows[0])


def atlas_sample(obj, bm, wrist, direction):
    """Choose a representative interior texel patch from the discarded digit skin."""
    uv=bm.loops.layers.uv.active
    image=next(n.image for n in obj.data.materials[0].node_tree.nodes
               if n.type=="TEX_IMAGE" and n.image)
    w,h=image.size
    pixels=np.empty(w*h*4,np.float32)
    image.pixels.foreach_get(pixels)
    pixels=pixels.reshape(h,w,4)
    samples=[]
    for f in bm.faces:
        rel=f.calc_center_median()-wrist
        if not (.063<rel.dot(direction)<.14 and rel.length<.16):
            continue
        tri=np.array([l[uv].uv[:] for l in f.loops][:3])
        center=tri.mean(0)%1
        rgb=pixels[int(center[1]*h),int(center[0]*w),:3]
        samples.append((tri,rgb))
    median=np.median([rgb for _,rgb in samples],axis=0)
    return min(samples,key=lambda s:np.linalg.norm(s[1]-median))[0]


def trim(bm, wrist, direction):
    """Bisect the wrist only; discard all original geometry in the distal volume."""
    near=[v for v in bm.verts if (v.co-wrist).length<.080]
    bmesh.ops.remove_doubles(bm,verts=near,dist=1.e-6)
    faces=[f for f in bm.faces if (f.calc_center_median()-wrist).length<.080]
    geom=set(faces)|{e for f in faces for e in f.edges}|{v for f in faces for v in f.verts}
    cut=bmesh.ops.bisect_plane(bm,geom=list(geom),dist=1.e-7,plane_co=wrist,
                               plane_no=direction)["geom_cut"]
    rim={v for v in cut if isinstance(v,bmesh.types.BMVert)}
    def distal(v):
        rel=v.co-wrist
        axial=rel.dot(direction)
        return axial>1.e-7 and axial<.18 and (rel-axial*direction).length<.105
    removed=[v for v in bm.verts if v not in rim and distal(v)]
    assert removed and len(rim)>=10
    bmesh.ops.delete(bm,geom=removed,context="VERTS")
    edges={e for v in rim for e in v.link_edges if e.is_boundary and e.other_vert(v) in rim}
    loop=[next(iter(rim))]
    while edges:
        matches=[e for e in loop[-1].link_edges if e in edges]
        assert matches,"Disconnected cuff section"
        edge=matches[0]
        edges.remove(edge)
        loop.append(edge.other_vert(loop[-1]))
    assert loop.pop()==loop[0] and set(loop)==rim
    return loop,len(removed)


def seal_wrist(bm, direction, sleeve, wrist):
    """Build from the native sleeve hem so skin and cloth meet vertex for vertex."""
    original_count=len(bm.verts)
    garment=bmesh.new()
    garment.from_mesh(sleeve.data)
    bmesh.ops.remove_doubles(garment,verts=list(garment.verts),dist=1.e-6)
    boundary=[e for e in garment.edges if e.is_boundary and
              all((v.co-wrist).length<.075 for v in e.verts)]
    # Reverse the garment boundary winding for the adjacent skin surface.
    successors={}
    for e in boundary:
        loop=e.link_loops[0]
        successors[loop.link_loop_next.vert]=loop.vert
    hem=[next(iter(successors))]
    while successors[hem[-1]]!=hem[0]:
        hem.append(successors[hem[-1]])
        assert len(hem)<=len(boundary)
    assert len(hem)==len(boundary) and len(hem)>=12
    coords=[v.co.copy() for v in hem]
    garment.free()
    bmesh.ops.delete(bm,geom=list(bm.verts),context="VERTS")
    hem=[bm.verts.new(p) for p in coords]
    center=sum(coords,Vector())/len(coords)
    # Roll the opening inward under the untouched cloth before the narrower
    # skin tube emerges. The outer loop remains coincident with the sleeve.
    inset=[]
    for p in coords:
        offset=p-center
        across=offset-direction*offset.dot(direction)
        inset.append(bm.verts.new(p-.22*across-direction*.0015))
    lining=[]
    for i in range(len(hem)):
        j=(i+1)%len(hem)
        lining.append(bm.faces.new((hem[i],hem[j],inset[j],inset[i])))
    return inset, original_count-len(hem), lining

def refined(points,weights,faces,regions,sign):
    """Subdivide only the new cage, interpolating authored joint weights with it."""
    mesh=bpy.data.meshes.new("Hand cage")
    mesh.from_pydata(points,[],faces)
    mesh.update()
    ob=bpy.data.objects.new("Hand cage",mesh)
    bpy.context.collection.objects.link(ob)
    groups={}
    for i,ws in enumerate(weights):
        for label,w in ws.items():
            if w<=0:continue
            if label not in groups:groups[label]=ob.vertex_groups.new(name="Hand"+label)
            groups[label].add([i],float(w),'REPLACE')
    attr=mesh.attributes.new("hand_patch","INT","FACE")
    attr.data.foreach_set("value",np.array(regions,dtype=np.int32)*sign)
    sub=ob.modifiers.new("Rounded knuckles and webs","SUBSURF")
    sub.levels=1
    ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    data=ev.to_mesh(preserve_all_data_layers=True,depsgraph=bpy.context.evaluated_depsgraph_get())
    coords=[np.array(v.co) for v in data.vertices]
    ws=[{ob.vertex_groups[g.group].name:g.weight for g in v.groups if g.weight>0}
        for v in data.vertices]
    polys=[list(f.vertices) for f in data.polygons]
    regs=[d.value for d in data.attributes["hand_patch"].data]
    ev.to_mesh_clear()
    bpy.data.objects.remove(ob,do_unlink=True)
    bpy.data.meshes.remove(mesh)
    return coords,ws,polys,regs


def prepare_hand(obj, character, sign, wrist):
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    side="Left" if sign==1 else "Right"
    mirror=np.array((sign,1,1))
    direction=unit(np.array((.56,-.12 if character=="Seal" else .0,-.83)))
    # The old wrist is cut perpendicular to the measured forearm in the XZ plane.
    cut_axis=Vector(unit(np.array((.56,0,-.83)))*mirror)
    cut_center=Vector(np.array(wrist)*mirror)+cut_axis*{"Seal":.018,"Penguin":-.006,"Monkey":-.009,"Cat":-.014}[character]
    uv_tri=atlas_sample(obj,bm,cut_center,cut_axis)
    attr=bm.faces.layers.int.get("hand_patch") or bm.faces.layers.int.new("hand_patch")
    deform=bm.verts.layers.deform.verify()
    uv=bm.loops.layers.uv.active
    lining=[]
    if character=="Seal":
        sleeve=bpy.data.objects["tripo_part_"+("5" if sign==1 else "6")]
        rim,removed,lining=seal_wrist(bm,cut_axis,sleeve,cut_center)
    else:
        rim,removed=trim(bm,cut_center,cut_axis)
        # Finish the sleeve at a clean cloth section. A short inner lip leaves
        # the coloured garment faces and their source atlas coordinates intact.
        hem=rim
        hem_center=(np.max([v.co[:] for v in hem],axis=0)+np.min([v.co[:] for v in hem],axis=0))*.5
        inner_radius={"Penguin":.66,"Cat":.77,"Monkey":.75}[character]
        rim=[bm.verts.new(hem_center+inner_radius*(np.array(v.co)-hem_center)-np.array(cut_axis)*.0012) for v in hem]
        for i,v in enumerate(hem):
            j=(i+1)%len(hem)
            outer=bm.edges.get((v,hem[j])).link_faces[0]
            end_uv={loop.vert:loop[uv].uv.copy() for loop in outer.loops}
            f=bm.faces.new((v,hem[j],rim[j],rim[i]))
            f.material_index=outer.material_index
            for loop,source in zip(f.loops,(v,hem[j],hem[j],v)):
                loop[uv].uv=end_uv[source]
            if not bm.edges.get((v,hem[j])).is_contiguous:f.normal_flip()
            lining.append(f)
    radial=unit(np.cross(direction,[0,-1,0])) * -1
    radial=unit(radial*.94+np.cross(direction,radial)*.34)
    pad=np.cross(direction,radial)
    basis=np.column_stack([radial,pad,direction])
    anchor=np.array(CUFF[character])
    scale=SCALE[character]/1000
    def world(p):return (anchor+basis@p*scale)*mirror
    pts,ws,polys,regions,chains,_=template()
    pts,ws,polys,regions=refined(pts,ws,polys,regions,sign)
    # Shape the carpus independently of the thumb socket and finger cage.
    finger_vertices={i for face,region in zip(polys,regions) if abs(region)>1 for i in face}
    for i,p in enumerate(pts):
        if i in finger_vertices:continue
        amount=np.clip((13-p[2])/7,0,1)
        p[:2]*=1-.09*amount
    verts=[bm.verts.new(world(p)) for p in pts]
    for v,w in zip(verts,ws):
        for label,value in w.items():
            group_name=PREFIX+side+label
            g=obj.vertex_groups.get(group_name) or obj.vertex_groups.new(name=group_name)
            v[deform][g.index]=value
    def paint(face,region):
        face[attr]=region
        face.smooth=True
        for loop in face.loops:
            q=basis.T@(np.array(loop.vert.co)*mirror-anchor)/scale
            a=.30+.12*np.clip(q[0]/45,-1,1)
            b=.30+.16*np.clip((q[2]-50)/55,-1,1)
            loop[uv].uv=uv_tri[0]+a*(uv_tri[1]-uv_tri[0])+b*(uv_tri[2]-uv_tri[0])
    for f in lining:
        if character=="Seal":paint(f,sign)
        else:f[attr]=sign
    new_faces=[]
    for indices,region in zip(polys,regions):
        f=bm.faces.new([verts[i] for i in indices])
        paint(f,region)
        new_faces.append(f)
    # Stitch ordered sections of different valence without duplicating the cuff.
    boundary=[v for v in verts if v.is_boundary]
    def center(ring):
        coords=np.array([v.co[:] for v in ring])
        return (coords.min(0)+coords.max(0))*.5
    proximal,distal=center(rim),center(boundary)
    pivot=proximal*.42+distal*.58
    def phase(v,origin):
        q=basis.T@((np.array(v.co)-origin)*mirror)
        return math.atan2(q[1],q[0])%(2*math.pi)
    rings=[sorted(r,key=lambda v:phase(v,c)) for r,c in ((rim,proximal),(boundary,distal))]
    def edge_set(r):
        return {frozenset((a,b)) for a,b in zip(r,r[1:]+r[:1])}
    if edge_set(rings[0])!=edge_set(rim):
        # Scanned cuffs can fold back slightly in polar angle; retain connectivity.
        start=rim.index(rings[0][0])
        r=rim[start:]+rim[:start]
        if phase(r[1],proximal)>phase(r[-1],proximal):r=[r[0]]+list(reversed(r[1:]))
        rings[0]=r
    a,b=rings
    # Intermediate sections follow the actual wrist centerline and the smooth
    # palm boundary. They give the wrist weights enough rings to bend.
    end=b
    for t in (.30,.62):
        ring=[]
        for v in end:
            offset=np.array(v.co)-distal
            ring.append(bm.verts.new(proximal*(1-t)+distal*t+offset*(.98+.02*t)))
        if t==.30:
            b=ring
        else:
            mid=ring
    for old,new in ((b,mid),(mid,end)):
        for i in range(len(old)):
            j=(i+1)%len(old)
            f=bm.faces.new((old[i],old[j],new[j],new[i]))
            paint(f,sign)
            new_faces.append(f)
    i=j=0
    while i<len(a) or j<len(b):
        va,vb=a[i%len(a)],b[j%len(b)]
        an,bn=a[(i+1)%len(a)],b[(j+1)%len(b)]
        if j==len(b) or (i<len(a) and (phase(an,proximal) if i+1<len(a) else 2*math.pi)<=(phase(end[(j+1)%len(b)],distal) if j+1<len(b) else 2*math.pi)):
            f=bm.faces.new((va,an,vb));i+=1
        else:
            f=bm.faces.new((va,bn,vb));j+=1
        paint(f,sign)
        new_faces.append(f)
    assert all(e.is_manifold for f in new_faces for e in f.edges)
    # Orient the new shell consistently with the existing sleeve.
    bmesh.ops.recalc_face_normals(bm,faces=new_faces)
    seam_edge=next(e for e in rim[0].link_edges if e.other_vert(rim[0]) in rim and e.is_manifold)
    if not seam_edge.is_contiguous:
        bmesh.ops.reverse_faces(bm,faces=new_faces)
    assert all(e.is_contiguous for f in new_faces for e in f.edges)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    record=dict(wrist_pivot_m=pivot.tolist(),removed_distal_vertices=removed,wrist_loop_vertices=len(rim),
                new_vertices=len(verts),new_faces=len(new_faces),
                face_marker="hand_patch: signed 1 palm, 2 thumb, 3 index, 4 middle, 5 ring, 6 pinky",
                palm_normal=(pad*mirror).tolist(),radial_axis=(radial*mirror).tolist())
    return {k:np.array([world(p) for p in chain]) for k,chain in chains.items()},record

def verify_hands(rig, records):
    """Intersect evaluated hand triangles, excluding pairs sharing a vertex."""
    scene=bpy.context.scene
    rig.animation_data.action=bpy.data.actions["QA_FingerCurl"]
    if rig.animation_data.action.slots:
        rig.animation_data.action_slot=rig.animation_data.action.slots[0]
    checks=[]
    for obj in scene.objects:
        if obj.type!="MESH" or not obj.data.attributes.get("hand_patch"):continue
        mesh=obj.data
        marker=mesh.attributes["hand_patch"].data
        mesh.calc_loop_triangles()
        for side,sign in (("Left",1),("Right",-1)):
            tagged=[(tuple(t.vertices),sign*marker[t.polygon_index].value)
                    for t in mesh.loop_triangles if sign*marker[t.polygon_index].value>0]
            if not tagged:continue
            tris,regions=zip(*tagged)
            assert set(regions)==set(range(1,7))
            ids=np.unique(np.array(tris))
            local=np.full(len(mesh.vertices),-1,dtype=int)
            local[ids]=np.arange(len(ids))
            tris=local[np.array(tris)].tolist()
            rest=np.array([mesh.vertices[i].co[:] for i in ids])
            finger_bones=[rig.data.bones[PREFIX+side+"Hand"+d+str(j)] for d in DIGITS for j in (1,2,3)]
            axis_error=max(math.degrees(b.matrix_local.to_3x3().col[0].angle((b.tail_local-b.head_local).cross(
                towards_pad(digit,sign)))) for b,digit in zip(finger_bones,[d for d in DIGITS for _ in range(3)]))
            assert axis_error<.1,(side,axis_error)
            record=records[side]
            record["max_curl_axis_error_deg"]=round(axis_error,4)
            record["pivot_chains_mm"]={d:[(np.array(rig.data.bones[PREFIX+side+"Hand"+d+str(j)].head_local)*1000).round(2).tolist()
                for j in (1,2,3)]+[(np.array(rig.data.bones[PREFIX+side+"Hand"+d+"3"].tail_local)*1000).round(2).tolist()] for d in DIGITS}
            pad=np.array(record["palm_normal"])
            radial=np.array(record["radial_axis"])
            palm=rest[np.unique(np.array(tris)[np.array(regions)==1])]
            # A cross-section through the palm excludes wrist and finger webs.
            length_axis=np.cross(radial,pad)*sign
            depth=palm@length_axis
            mid=palm[abs(depth-(depth.min()+depth.max())/2)<.008]
            record["midpalm_thickness_mm"]=round(np.ptp(mid@pad)*1000,2)
            record["midpalm_width_mm"]=round(np.ptp(mid@radial)*1000,2)
            record["curl_intersecting_triangle_pairs"]=[]
            checks.append((obj,side,ids,tris,regions))
    def count_contacts(key):
        for obj,side,ids,tris,regions in checks:
            ev=obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
            coords=np.empty(len(ev.data.vertices)*3,np.float32)
            ev.data.vertices.foreach_get("co",coords)
            tree=BVHTree.FromPolygons(coords.reshape(-1,3)[ids].tolist(),tris,all_triangles=True)
            pairs=[(i,j) for i,j in tree.overlap(tree) if i<j and set(tris[i]).isdisjoint(tris[j])]
            records[side].setdefault(key,[]).append(len(pairs))
            if pairs:
                counts=defaultdict(int)
                for i,j in pairs:counts[tuple(sorted((regions[i],regions[j])))]+=1
                raise ValueError(f"{side} {key} sample {len(records[side][key])}: {dict(counts)}")

    try:
        assert len(checks)==2
        for frame in range(1,26):
            scene.frame_set(frame)
            count_contacts("curl_intersecting_triangle_pairs")
        rig.animation_data.action=None
        # Stronger power-grip sweep in addition to the authored, rest-returning clip.
        for amount in np.linspace(0.,1.,21):
            for side in ("Left","Right"):
                for digit in DIGITS:
                    for j,angle in enumerate((75.,90.,55.),1):
                        b=rig.pose.bones[PREFIX+side+"Hand"+digit+str(j)]
                        a=angle*amount*(.8 if digit=="Thumb" else 1.)
                        b.rotation_quaternion=Quaternion((1,0,0),math.radians(a))
            bpy.context.view_layer.update()
            count_contacts("power_grip_intersecting_triangle_pairs")
        for record in records.values():
            record["power_grip_peak_degrees"]={"fingers":[75,90,55],"thumb":[60,72,44]}
    finally:
        rig.animation_data.action=None
        for b in rig.pose.bones:b.rotation_quaternion=(1,0,0,0)
        scene.frame_set(1)

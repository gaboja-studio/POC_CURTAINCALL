"""Split a weighted bind mesh while interpolating UVs and weights across both cut surfaces."""
from collections import defaultdict
from math import atan2, sin
from dataclasses import dataclass
from mathutils import Vector, geometry

@dataclass
class Corner:
    p: Vector
    uv: Vector
    weights: dict
    normal: Vector

    def between(self, other, amount):
        weights = {k: self.weights.get(k, 0) * (1 - amount) + other.weights.get(k, 0) * amount
                   for k in self.weights.keys() | other.weights.keys()}
        return Corner(self.p.lerp(other.p, amount), self.uv.lerp(other.uv, amount), weights,
                      self.normal.lerp(other.normal,amount).normalized())

def key(p):
    return tuple(round(float(x), 6) for x in p)

def polygons(meshes):
    faces = []
    for obj in meshes:
        mesh = obj.data
        mesh.calc_loop_triangles()
        uv = mesh.uv_layers.active.data
        matrix = obj.matrix_world.copy()
        normal_matrix = matrix.to_3x3().inverted().transposed()
        normals=[(normal_matrix @ n.vector).normalized() for n in mesh.corner_normals]
        coords = [matrix @ v.co for v in mesh.vertices]
        weights = [{obj.vertex_groups[g.group].name:g.weight for g in v.groups if g.weight>0}
                   for v in mesh.vertices]
        for tri in mesh.loop_triangles:
            corners = [Corner(coords[i], uv[l].uv.copy(), weights[i],normals[l]) for i,l in zip(tri.vertices,tri.loops)]
            faces.append((obj.material_slots[tri.material_index].material.name, corners))
    return faces

def layered_cap(ring, cloth):
    """Return a hem, a recessed lining and a closed core sharing one skinned outer edge."""
    points = [v.p for v in ring]
    normal = geometry.normal(points)
    center = sum(points, Vector()) / len(points)
    axis = max((v-center for v in points), key=lambda v:v.length).normalized()
    tangent = normal.cross(axis).normalized()
    radius = sum((p-center).length for p in points) / len(points)
    # A submesh is also used by the transplant system to recover the exposed edge.
    # Store the material regions in UV0 so the three surfaces stay in that submesh.
    def corners(positions, band, indices):
        n = geometry.normal([positions[i] for i in indices])
        result = []
        for i in indices:
            local = (positions[i]-center) / max(radius,.0001)
            uv = Vector((cloth + band + .50 + .16*local.dot(axis), .5 + .30*local.dot(tangent)))
            result.append(Corner(positions[i], uv, ring[i].weights, n))
        return ("CutLining", result)
    levels = [points, [], []]
    for p in points:
        radial = p-center
        angle = atan2(radial.dot(tangent), radial.dot(axis))
        fold = .5 + .5*sin(angle*5 + .8)*sin(angle*3)
        levels[1].append(center + radial*(.925-.020*fold) - normal*radius*(.027+.030*fold))
        levels[2].append(center + radial*(.78-.035*fold) - normal*radius*(.14+.025*fold))
    count = len(ring)
    result = []
    for band in (0,1):
        for i in range(count):
            j = (i+1)%count
            coords = [levels[band][i],levels[band][j],levels[band+1][j],levels[band+1][i]]
            n = geometry.normal(coords)
            for triangle in ((0,1,2),(0,2,3)):
                cs=[]
                for k in triangle:
                    local=(coords[k]-center)/max(radius,.0001)
                    uv=Vector((cloth+band+.5+.16*local.dot(axis),.5+.30*local.dot(tangent)))
                    cs.append(Corner(coords[k],uv,ring[(i,j,j,i)[k]].weights,n))
                result.append(("CutLining",cs))
    for tri in geometry.tessellate_polygon([levels[2]]):
        result.append(corners(levels[2],2,tri))
    return result

def split(faces, field, label, cloth=None):
    inside, outside = [], []
    edges = defaultdict(dict)
    for mat, ring in faces:
        values = [field(v.p) for v in ring]
        if min(values) >= 0:
            inside.append((mat, ring))
            continue
        if max(values) <= 0:
            outside.append((mat, ring))
            continue
        pos, neg, cross = [], [], []
        for j, (v,d) in enumerate(zip(ring, values)):
            prev, pd = ring[j-1], values[j-1]
            if (pd>0 and d<0) or (pd<0 and d>0):
                if tuple(prev.p) < tuple(v.p):
                    point = prev.between(v, pd/(pd-d))
                else:
                    point = v.between(prev, d/(d-pd))
                pos.append(point); neg.append(point); cross.append(point)
            if d >= 0: pos.append(v)
            if d <= 0: neg.append(v)
            if d == 0: cross.append(v)
        if len(pos)>=3: inside.append((mat,pos))
        if len(neg)>=3: outside.append((mat,neg))
        if len(cross)==2:
            a,b=cross
            ka,kb=key(a.p),key(b.p)
            if ka!=kb:
                edges[ka][kb]=a
                edges[kb][ka]=b
    # Tripo UV islands can carry duplicate positions a few micrometres apart.
    # Only join dangling endpoints with a unique nearby partner; preserve real open seams.
    ends=[k for k,neighbours in edges.items() if len(neighbours)==1]
    for k in ends:
        if k not in edges or len(edges[k])!=1: continue
        partners=[v for v in ends if v!=k and v in edges and len(edges[v])==1
                  and (Vector(k)-Vector(v)).length < .00004]
        if len(partners)!=1:continue
        other=partners[0]
        neighbour,c=next(iter(edges[other].items()))
        if neighbour==k or neighbour in edges[k]:continue
        edges[k][neighbour]=next(iter(edges[k].values()))
        edges[neighbour][k]=edges[neighbour].pop(other)
        del edges[other]
    caps=[]
    back=[]
    irregular={k:len(v) for k,v in edges.items() if len(v)!=2}
    if irregular:
        raise ValueError(f"{label}: {len(irregular)} open or branching cut vertices, examples {list(irregular.items())[:6]}")
    while edges:
        start=next(iter(edges)); current=start; last=None; ring=[]
        while True:
            nbrs=edges[current]
            after=next(k for k in nbrs if k!=last)
            ring.append(nbrs[after])
            last,current=current,after
            if current==start:break
        for v in ring: del edges[key(v.p)]
        if len(ring)<3:continue
        # Orient the cap outward from the retained distal segment (toward negative field).
        normal=geometry.normal([v.p for v in ring])
        center=sum((v.p for v in ring),Vector())/len(ring)
        if field(center+normal*.0001)>field(center-normal*.0001):ring.reverse()
        if cloth is not None:
            caps.extend(layered_cap(ring,cloth))
            back.extend(layered_cap(list(reversed(ring)),cloth))
            continue
        for tri in geometry.tessellate_polygon([[v.p for v in ring]]):
            n=geometry.normal([ring[i].p for i in tri])
            cap=[Corner(ring[i].p, Vector((ring[i].p.x,ring[i].p.z))*3,ring[i].weights,n) for i in tri]
            caps.append(("CutLining",cap))
    if not caps or not inside or not outside:
        raise ValueError(f"{label}: could not identify a closed cut")
    if cloth is None:
        back = [(m,[Corner(c.p,c.uv,c.weights,-c.normal) for c in reversed(v)]) for m,v in caps]
    return inside, outside, caps, back

def surfaces(name, faces, rig=None):
    import bpy
    verts, indices, uvs, materials, slots=[],[],[],[],[]
    point_index={}; weights=[];normals=[]
    for mat,ring in faces:
        face=[]
        for v in ring:
            k=key(v.p),tuple(sorted((n, round(w,5)) for n,w in v.weights.items() if w>.00001))
            if k not in point_index:
                point_index[k]=len(verts)
                verts.append(v.p); weights.append(v.weights)
            face.append(point_index[k])
        if len(set(face))<3:continue
        if mat not in materials:materials.append(mat)
        slots.append(materials.index(mat)); indices.append(face); uvs.extend(v.uv for v in ring)
        normals.extend(v.normal for v in ring)
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],indices)
    for m in materials:mesh.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
    mesh.polygons.foreach_set("material_index",slots)
    layer=mesh.uv_layers.new(name="UVMap")
    layer.data.foreach_set("uv",[c for uv in uvs for c in uv])
    mesh.polygons.foreach_set("use_smooth",[True]*len(mesh.polygons))
    mesh.normals_split_custom_set(normals)
    mesh.update()
    o=bpy.data.objects.new(name,mesh); bpy.context.scene.collection.objects.link(o)
    if rig:
        groups={}
        for i,ws in enumerate(weights):
            top=sorted(((n,w) for n,w in ws.items() if w>0),key=lambda v:-v[1])[:4]
            total=sum(w for _,w in top)
            for n,w in top:
                if n not in groups:groups[n]=o.vertex_groups.new(name=n)
                groups[n].add([i],w/total,'REPLACE')
        mod=o.modifiers.new("Skin","ARMATURE");mod.object=rig
        o.parent=rig;o.matrix_parent_inverse=rig.matrix_world.inverted()
    return o

"""Build skinned Unity pieces and recipient-specific sewn rims from the approved Blender source."""
import bpy,bmesh,math,re,sys
from pathlib import Path
from mathutils import Vector
from collections import defaultdict
root=Path.cwd()/'Assets/_ThirdParty/CharacterArt/ModularPerformers'
names=['Starling','Wanderer2','Page','Wanderer']
masks=['Bunny','Bear','Monkey','Pup']
limbs=[('Thigh L','Shin L',3,4),('Thigh R','Shin R',7,8),('Upper arm L','Forearm L',1,2),('Upper arm R','Forearm R',5,6)]
def src(n,k):return bpy.data.objects[n+' '+k]
def shade(k):
 m=bpy.data.materials.get('CC_'+k) or bpy.data.materials.new('CC_'+k)
 return m
# Called on copies of the Blender skin, before combining game renderers.
def pack_channels(mesh):
 if mesh.uv_layers.get('Accent'):return
 if not mesh.uv_layers:mesh.uv_layers.new(name='UVMap')
 uv=mesh.uv_layers.new(name='Accent');key=mesh.attributes.get('Key trim')
 for i,loop in enumerate(mesh.loops):
  v=loop.vertex_index;uv.uv[i].vector=(key.data[v].value if key else 0,mesh.vertices[v].co.z)
 for joint in ('Hip','Knee','Shoulder','Elbow'):
  uv=mesh.uv_layers.new(name='Stain'+joint)
  left=mesh.attributes.get('Stain '+joint+' L');right=mesh.attributes.get('Stain '+joint+' R')
  for i,loop in enumerate(mesh.loops):
   v=loop.vertex_index;uv.uv[i].vector=(left.data[v].value if left else 1.2,right.data[v].value if right else 1.2)


def trim_tail(mesh):
 # The Meshy export includes a piece of the cream neck ruff in the hair-tip cut.
 import numpy as np
 image=mesh.materials[0].node_tree.nodes['Image Texture'].image
 atlas=np.empty(len(image.pixels),dtype=np.float32);image.pixels.foreach_get(atlas)
 atlas=atlas.reshape(image.size[1],image.size[0],4);bm=bmesh.new();bm.from_mesh(mesh)
 uv=bm.loops.layers.uv.active
 def is_hair(face):
  if face.material_index!=0:return False
  st=sum((l[uv].uv for l in face.loops),Vector((0.,0.)))/len(face.loops)
  r,g,b,_=atlas[int(st.y%1*image.size[1]),int(st.x%1*image.size[0])]
  return g < .755*r and b < .55*r
 bmesh.ops.delete(bm,geom=[p for p in bm.faces if not is_hair(p)],context='FACES')
 unseen=set(bm.faces);islands=[]
 while unseen:
  stack=[unseen.pop()];group=[]
  while stack:
   f=stack.pop();group.append(f)
   for e in f.edges:
    for near in e.link_faces:
     if near in unseen:unseen.remove(near);stack.append(near)
  islands.append(group)
 islands.sort(key=lambda group:sum(p.calc_area() for p in group),reverse=True)
 bmesh.ops.delete(bm,geom=[f for g in islands[1:] for f in g],context='FACES')
 color_uv=next(iter(bm.faces)).loops[0][uv].uv.copy()
 closed=bmesh.ops.holes_fill(bm,edges=[e for e in bm.edges if e.is_boundary],sides=0)
 for f in closed['faces']:
  f.material_index=0
  for l in f.loops:l[uv].uv=color_uv
 bmesh.ops.triangulate(bm,faces=list(bm.faces));bm.to_mesh(mesh);bm.free();mesh.update()


def duplicate(o,n):
 v=o.copy();v.data=o.data.copy();v.animation_data_clear();bpy.context.scene.collection.objects.link(v);v.parent=rig;v.name=n;v.hide_viewport=False;v.hide_render=False;v.hide_set(False)
 for mod in v.modifiers:
  if mod.type=='ARMATURE':mod.object=rig
 key='Lining' if 'lining' in o.name or ' Torn ' in o.name else (o.name.split('Mask ')[1] if ' Mask ' in o.name else o.name.split()[0])
 if ' ponytail ' in o.name:trim_tail(v.data)
 pack_channels(v.data)
 for p in v.data.polygons:p.material_index=0
 v.data.materials.clear();v.data.materials.append(shade(key));return v
def cap(n,k,t):return src(n,k+' | lining '+str(t))
def merge(label,objects):
 objs=[duplicate(o,'WorkingPiece') for o in objects]
 bpy.ops.object.select_all(action='DESELECT')
 for o in objs:o.select_set(True)
 bpy.context.view_layer.objects.active=objs[0]
 if len(objs)>1:bpy.ops.object.join()
 objs[0].name=label;return objs[0]
def rim(n,k,tag):
 # Use the matching cap perimeter; weld only for loop traversal, retaining source skin weights.
 cp=cap(n,k,tag);bm=bmesh.new();bm.from_mesh(cp.data)
 edges={e for e in bm.edges if e.is_boundary};loops=[]
 while edges:
  e=edges.pop();first,v=e.verts;ring=[first.index]
  while v.index!=ring[0]:
   ring.append(v.index);nxt=next((t for t in v.link_edges if t in edges),None)
   if nxt is None:break
   edges.remove(nxt);v=nxt.other_vert(v)
  if len(ring)>2:loops.append(ring)
 bm.free();return cp,loops
def points(ob,ring):return [ob.data.vertices[i].co.copy() for i in ring]
def centroid(pts):return sum(pts,Vector())/len(pts)
def bridge(host,donor,near,far,tag):
 a,aa=rim(host,near,tag);b,bb=rim(donor,far,tag);verts=[];faces=[];refs=[]
 def add(ob,ring):
  start=len(verts);verts.extend(points(ob,ring));refs.extend((ob,i) for i in ring);return list(range(start,len(verts)))
 def measure(p):return sum((p[(i+1)%len(p)]-v).length for i,v in enumerate(p))
 def dist(x,y):
  p,q=points(a,x),points(b,y);return (centroid(p)-centroid(q)).length+abs(measure(p)-measure(q))*.3
 def lengths(ii):
  lens=[0.]
  for i,v in enumerate(ii):lens.append(lens[-1]+(verts[v]-verts[ii[(i+1)%len(ii)]]).length)
  return [v/max(lens[-1],1e-9) for v in lens]
 while aa and bb:
  _,ia,ib=min((dist(x,y),i,j) for i,x in enumerate(aa) for j,y in enumerate(bb))
  l=add(a,aa.pop(ia));r=add(b,bb.pop(ib))
  k=min(range(len(r)),key=lambda i:(verts[l[0]]-verts[r[i]]).length);r=r[k:]+r[:k]
  if (verts[l[len(l)//4]]-verts[r[-len(r)//4]]).length<(verts[l[len(l)//4]]-verts[r[len(r)//4]]).length:r=r[:1]+r[:0:-1]
  ll,rr=lengths(l),lengths(r);i=j=0
  while i<len(l) or j<len(r):
   x=l[i%len(l)];y=r[j%len(r)]
   if j==len(r) or (i<len(l) and ll[i+1]<=rr[j+1]):
    faces.append((x,y,l[(i+1)%len(l)]));i+=1
   else:faces.append((x,y,r[(j+1)%len(r)]));j+=1
 for ob,rings in ((a,aa),(b,bb)):
  for ring in rings:
   ii=add(ob,ring)
   for j in range(1,len(ii)-1):faces.append((ii[0],ii[j],ii[j+1]))
 if not faces:raise ValueError((host,donor,tag))
 mesh=bpy.data.meshes.new('Seam');mesh.from_pydata(verts,[],faces);mesh.materials.append(shade('Stitch'))
 o=bpy.data.objects.new('GraftRim',mesh);bpy.context.scene.collection.objects.link(o);o.parent=rig
 for j,(ob,idx) in enumerate(refs):
  for g in ob.data.vertices[idx].groups:
   gn=ob.vertex_groups[g.group].name;vg=o.vertex_groups.get(gn) or o.vertex_groups.new(name=gn);vg.add([j],g.weight,'REPLACE')
 m=o.modifiers.new('Armature','ARMATURE');m.object=rig;return o
for hi,host in enumerate(names):
 rig=bpy.data.objects[host+' Rig'];rig.location=(0,0,0);out=[]
 torso=src(host,'Torso');head=src(host,'Head and hair')
 out+=[merge('Torso',[torso]),merge('HumanHead',[head])]
 for i,mask in enumerate(masks):
  out.append(merge('Mask'+str(i),[src(host,'Mask '+mask)]))
  if host=='Wanderer':out.append(merge('Tail'+str(i),[src(host,'ponytail '+mask)]))
 for stage in range(5):
  pieces=[torso,head]
  for j,(u,l,t,tt) in enumerate(limbs):
   pieces.extend([src(host,u),src(host,l)] if j>=stage else [cap(host,'Torso',t)])
  out.append(merge('Stage'+str(stage),pieces))
 for j,(u,l,t,tt) in enumerate(limbs):
  out.append(merge('Upper'+str(j),[src(host,u)]))
  key=('Hip' if j<2 else 'Shoulder')+' '+u[-1]
  distal=('Knee' if j<2 else 'Elbow')+' '+u[-1]
  out.append(merge('End'+str(j),[cap(host,'Torso',t),src(host,'Torn '+key)]))
  out.append(merge('MidEnd'+str(j),[cap(host,u,tt),src(host,'Torn '+distal)]))
  for di,donor in enumerate(names):
   for depth in range(2):
    seg=[src(donor,u),src(donor,l)] if depth==0 else [src(donor,l)]
    xf=None
    if di!=hi:
     xf=bridge(host,donor,'Torso' if depth==0 else u,u if depth==0 else l,t if depth==0 else tt)
    label=f'{j}_{depth}_{di}';active=merge('Graft'+label,seg)
    if xf:
     bpy.ops.object.select_all(action='DESELECT');active.select_set(True);xf.select_set(True);bpy.context.view_layer.objects.active=active;bpy.ops.object.join()
    out.append(active)
    # Include the upper piece for a distal graft when gameplay drops the entire limb.
    loose=active.copy();loose.data=active.data.copy();bpy.context.scene.collection.objects.link(loose);loose.name='Loose'+label
    extra=[duplicate(cap(host if depth else donor,u,t),'EndLining')]
    if depth:extra.insert(0,duplicate(src(host,u),'HostUpper'))
    bpy.ops.object.select_all(action='DESELECT');loose.select_set(True)
    for ob in extra:ob.select_set(True)
    bpy.context.view_layer.objects.active=loose;bpy.ops.object.join();out.append(loose)
 bpy.ops.object.select_all(action='DESELECT');rig.select_set(True)
 for o in out:o.select_set(True)
 bpy.context.view_layer.objects.active=rig
 bpy.ops.export_scene.fbx(filepath=str(root/'Game'/(host+'.fbx')),use_selection=True,bake_anim=False,add_leaf_bones=False,use_mesh_modifiers=False,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y')
 for o in out:bpy.data.objects.remove(o,do_unlink=True)




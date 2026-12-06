"""Render the raw Meshy FBX and the gameplay FBX at rest under one camera and light rig."""
from pathlib import Path
from zipfile import ZipFile
import csv,hashlib
import bpy
from mathutils import Vector

root=Path.cwd()/'Assets/_ThirdParty/CharacterArt/ModularPerformers'
out=Path(__file__).resolve().parents[1]/'Evidence'
temp=Path.cwd()/'Temp/performer-source-comparison'
temp.mkdir(exist_ok=True)
rows=[]
for hi,name in [(1,'Wanderer2'),(2,'Page')]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc=bpy.context.scene
    archive=next((root/'Source~').glob('*Wanderer* (1).zip' if hi==1 else '*Page*.zip'))
    with ZipFile(archive) as z:
        entry=next(e for e in z.namelist() if e.endswith('.fbx'))
        src=temp/(name+'.fbx');src.write_bytes(z.read(entry))
        albedo=z.read(next(e for e in z.namelist() if e.endswith('_texture.png')))
    rows.append((name,hashlib.sha256(albedo).hexdigest(),hashlib.sha256((root/'Game'/(name+'.png')).read_bytes()).hexdigest()))
    bpy.ops.import_scene.fbx(filepath=str(src),use_image_search=False)
    original=[o for o in sc.objects if o.type=='MESH']
    bpy.ops.import_scene.fbx(filepath=str(root/'Game'/(name+'.fbx')),use_image_search=False)
    names={'Torso','HumanHead'}|{f'Graft{i}_0_{hi}' for i in range(4)}
    game=[o for o in sc.objects if o.name in names]
    assert len(game)==6,[o.name for o in game]
    def floor_center(objects):
        pts=[o.matrix_world@Vector(p) for o in objects for p in o.bound_box]
        return Vector(((min(p.x for p in pts)+max(p.x for p in pts))*.5,0,min(p.z for p in pts)))
    delta=floor_center(game)-floor_center(original)
    for o in original:
        world=o.matrix_world.copy();world.translation+=delta;o.matrix_world=world
    material=bpy.data.materials.new('Source albedo');material.use_nodes=True
    tex=material.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image=bpy.data.images.load(str(root/'Game'/(name+'.png')))
    shader=material.node_tree.nodes.get('Principled BSDF')
    material.node_tree.links.new(tex.outputs['Color'],shader.inputs['Base Color'])
    shader.inputs['Roughness'].default_value=.92
    for o in original+game:
        o.data.materials.clear();o.data.materials.append(material)
        for face in o.data.polygons:face.material_index=0
    # Both FBXs have the same front (-Y) and their feet are at ground level.
    target=Vector((0,.02,.95))
    cam=bpy.data.objects.new('Ortho',bpy.data.cameras.new('Ortho'));sc.collection.objects.link(cam)
    cam.location=(0,-4,.95);cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.type='ORTHO';cam.data.ortho_scale=2.03;sc.camera=cam
    world=bpy.data.worlds.new('Studio');world.use_nodes=True;sc.world=world
    world.node_tree.nodes['Background'].inputs[0].default_value=(.27,.29,.31,1)
    for loc,energy in [((-2,-3,3.2),300),((2,-1,2.1),90)]:
        light=bpy.data.lights.new('Fabric softbox','AREA');light.energy=energy;light.size=2
        o=bpy.data.objects.new('Light',light);sc.collection.objects.link(o);o.location=loc
        o.rotation_euler=(target-o.location).to_track_quat('-Z','Y').to_euler()
    sc.render.engine='CYCLES';sc.cycles.samples=5;sc.cycles.use_denoising=True
    sc.render.resolution_percentage=100;sc.render.resolution_x=360;sc.render.resolution_y=480
    for label,visible in [('raw',original),('game',game)]:
        for o in sc.objects:
            if o.type=='MESH':o.hide_render=o not in visible
        sc.render.filepath=str(out/(label+'-'+name.lower()+'.png'))
        bpy.ops.render.render(write_still=True)
with (out/'albedo-hashes.csv').open('w',newline='') as f:
    writer=csv.writer(f);writer.writerow(['body','meshySha256','gameSha256']);writer.writerows(rows)

"""Prepare self-contained Blender sources and report imported coordinates without touching the input archives."""
import bpy
import hashlib
import json
import sys
import zipfile
from pathlib import Path
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[4]
SOURCE = ROOT / "Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~"
NAMES = {"Penguin": "penguin character 3d model", "Seal": "player_seal_sailor_source",
         "Cat": "cat person 3d model", "Monkey": "monkey character 3d model"}

def prepare(character, archive_name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    folder = SOURCE / character
    raw = folder / "Original"
    raw.mkdir(parents=True, exist_ok=True)
    archive = Path.home() / "Downloads" / (archive_name + ".zip")
    with zipfile.ZipFile(archive) as package:
        for entry in package.infolist():
            path = (raw / entry.filename).resolve()
            if not path.is_relative_to(raw.resolve()) or entry.is_dir():
                continue
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(package.read(entry))
    bpy.ops.import_scene.fbx(filepath=str(next(raw.glob("*.fbx"))), use_image_search=True)
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    points = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
    low, high = [Vector([op(p[i] for p in points) for i in range(3)]) for op in (min,max)]
    images = {}
    for im in bpy.data.images:
        if im.source != "FILE":
            continue
        matches = [f for f in raw.rglob("*.jpg") if f.name.casefold() == Path(bpy.path.abspath(im.filepath)).name.casefold()]
        if len(matches) == 1:
            im.filepath=str(matches[0])
            im.reload()
        if min(im.size) <= 0:
            raise ValueError(f"Missing image {im.filepath}")
        im.pack()
        images[im.name] = list(im.size)
    report = {"source":archive.name,"sha256":hashlib.sha256(archive.read_bytes()).hexdigest(),
              "bounds":[list(low),list(high)],"images":images,"parts":{}}
    for obj in meshes:
        pts=[obj.matrix_world @ v.co for v in obj.data.vertices]
        report["parts"][obj.name]={"faces":len(obj.data.polygons),"uv":len(obj.data.uv_layers),
            "bounds":[[round(op(pt[i] for pt in pts),4) for i in range(3)] for op in (min,max)]}
    bpy.ops.wm.save_as_mainfile(filepath=str(folder / (character + "-source.blend")))
    (folder / "source.json").write_text(json.dumps(report,indent=2),encoding="utf8")
    print(character, list(low),list(high), list(report["parts"]))
if __name__ == "__main__":
    for name, archive in NAMES.items():
        prepare(name,archive)

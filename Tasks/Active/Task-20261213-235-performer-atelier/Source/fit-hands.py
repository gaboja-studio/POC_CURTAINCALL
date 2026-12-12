"""Apply once to the four pre-adjustment Atelier studies in Library/Atelier235/pre-hands.
The committed Blender files already include this fit. Never scale an adjusted rig twice.
"""
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[4]
INPUT = ROOT / "Library/Atelier235/pre-hands"
SOURCE = ROOT / "Assets/_ThirdParty/CharacterArt/FixedPerformers/Source~"
HAND, WRIST = 1.10, 1.08


def fit(name):
    file = name + "-Atelier.blend"
    bpy.ops.wm.open_mainfile(filepath=str(INPUT / file), load_ui=False, use_scripts=False)
    rig = bpy.data.objects[name + " Rig"]
    assert not rig.get("atelier_hand_fit") and rig.matrix_world.is_identity
    bones = rig.data.bones
    anchors = {b.name: b.head_local.copy() for b in bones}
    assert len(anchors) == 52
    edited = set()
    for side, sign in (("Left", 1), ("Right", -1)):
        prefix = "mixamorig:" + side
        pivot = anchors[prefix + "Hand"]
        axis = (pivot - anchors[prefix + "ForeArm"]).normalized()
        assert sign * pivot.x > .15
        for ob in bpy.context.scene.objects:
            if ob.hide_render or ob.type != "MESH" or ob.name[:2] not in ("22", "23", "24"):
                continue
            assert ob.matrix_world.is_identity and not ob.data.shape_keys
            vs = [v for v in ob.data.vertices if sign * v.co.x > 0]
            if not vs:
                continue
            edited.add(ob.name)
            if ob.name.startswith("22"):
                # Keep all five cross-section centers fixed, including the one under the sleeve.
                assert len(vs) == 50 and "Wrist" in ob.name
                vs.sort(key=lambda v: v.co.dot(axis))
                for i in range(0, 50, 10):
                    ring = vs[i:i+10]
                    center = sum((v.co for v in ring), Vector()) / len(ring)
                    assert max(abs((v.co - center).dot(axis)) for v in ring) < .001
                    for v in ring:
                        v.co = center + WRIST * (v.co - center)
            else:
                assert "Glove welt" in ob.name or "stage gloves" in ob.name
                for v in vs:
                    assert (v.co - pivot).length < .14
                    v.co = pivot + HAND * (v.co - pivot)
            ob.data.update()
    assert len(edited) == 5
    active = bpy.context.view_layer.objects.active
    was_hidden, was_selected = rig.hide_get(), rig.select_get()
    rig.hide_set(False)
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    fingers = {}
    for b in rig.data.edit_bones:
        for hand in ("mixamorig:LeftHand", "mixamorig:RightHand"):
            if b.name.startswith(hand) and b.name != hand:
                assert not b.use_connect
                pivot = anchors[hand]
                b.head = pivot + HAND * (b.head - pivot)
                b.tail = pivot + HAND * (b.tail - pivot)
                fingers[b.name] = b.head.copy()
    bpy.ops.object.mode_set(mode="OBJECT")
    assert len(fingers) == 30
    assert all((b.head_local - fingers.get(b.name, anchors[b.name])).length < 1.e-6 for b in bones)
    rig.select_set(was_selected)
    rig.hide_set(was_hidden)
    bpy.context.view_layer.objects.active = active
    rig["atelier_hand_fit"] = [HAND, WRIST]
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / name / file), compress=True, relative_remap=False)
    print(name, "30 digit joints aligned and 22 anchors unchanged")


for character in ("Cat", "Penguin", "Seal", "Monkey"):
    fit(character)

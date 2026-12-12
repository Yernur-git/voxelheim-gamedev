"""Self-test of voxel_kit.py: builds a 2-part rigged voxel model with two actions and exports an FBX.

Run from the repository root (writes only to the given output path, e.g. a temp folder):
    blender -b --factory-startup --python Tools/Blender/voxel_kit_selftest.py -- <out.fbx>
Prints KIT_SELFTEST_OK on success.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import voxel_kit as vk

out = sys.argv[sys.argv.index("--") + 1]
vk.reset_scene()

body = vk.voxel_object("Body", vk.fill({}, (-2, 1), (-1, 0), (0, 7), "cloth_blue"), origin=(0, 0, 0))
head = vk.voxel_object("Head", vk.fill({}, (-2, 1), (-2, 1), (8, 11), "skin_human"), origin=(0, 0, 0))

arm_data = bpy.data.armatures.new("Rig")
rig = bpy.data.objects.new("Rig", arm_data)
bpy.context.scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="EDIT")
hips = arm_data.edit_bones.new("Hips"); hips.head = (0, 0, 0.5); hips.tail = (0, 0, 0.9)
neck = arm_data.edit_bones.new("Head"); neck.head = (0, 0, 1.0); neck.tail = (0, 0, 1.4); neck.parent = hips
bpy.ops.object.mode_set(mode="OBJECT")
vk.parent_to_bone(body, rig, "Hips")
vk.parent_to_bone(head, rig, "Head")

rig.animation_data_create()
for name, angle in (("Idle", 0.0), ("Nod", 0.5)):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    rig.animation_data.action = act
    pb = rig.pose.bones["Head"]
    pb.rotation_mode = "XYZ"
    for frame, a in ((1, 0.0), (12, angle), (24, 0.0)):
        pb.rotation_euler = (a, 0, 0)
        pb.keyframe_insert("rotation_euler", frame=frame)

path = vk.export_fbx(out, animated=True)
print("KIT_SELFTEST_OK", os.path.getsize(path), [a.name for a in bpy.data.actions], len(vk.PALETTE))

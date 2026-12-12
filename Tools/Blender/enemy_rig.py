"""Voxelheim enemies: shared rig and animation helpers (owner: Enemy AI & RPG Progression).

Used by Tools/Blender/enemy_goblin_raider.py and Tools/Blender/enemy_skeleton_guard.py.

Rig layout (same bone names for every humanoid enemy, so code and Animator setups match):

    root            at the feet (origin); death fall and drop
      body          pivot at the hips; torso, idle bob, lean
        head        pivot at the neck
        arm_R       pivot at the right shoulder (character right = -X, the model faces -Y)
          hand_R    pivot at the right fist; weapon
        arm_L       pivot at the left shoulder
          hand_L    pivot at the left fist; shield (if any)
      leg_R         pivot at the right hip
      leg_L         pivot at the left hip

Every bone points straight up (+Z) with roll 0, so a bone's local X axis is the world X axis.
Rotation about X (degrees) used in the clips:
    arms/legs (hanging down): negative = swing forward (-Y), positive = swing backward;
    body/root/head:           negative = lean back,        positive = lean forward.
Pose-bone location is in bone space: location[1] is world up for these bones.

The FBX exporter (voxel_kit.export_fbx with animated=True) exports every action as a take named
"<armature>|<action>"; the Unity importer of the Enemies area renames the clips to the action name.
"""
import math

import bpy

BONE_ORDER = ["root", "body", "head", "arm_R", "hand_R", "arm_L", "hand_L", "leg_R", "leg_L"]
PARENTS = {
    "root": None, "body": "root", "head": "body",
    "arm_R": "body", "hand_R": "arm_R", "arm_L": "body", "hand_L": "arm_L",
    "leg_R": "root", "leg_L": "root",
}


def build_rig(name, pivots, bone_length=0.15):
    """Create an armature object `name` with BONE_ORDER bones; pivots: bone -> (x, y, z) metres."""
    data = bpy.data.armatures.new(name)
    rig = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for bone in BONE_ORDER:
        eb = data.edit_bones.new(bone)
        x, y, z = pivots[bone]
        eb.head = (x, y, z)
        eb.tail = (x, y, z + bone_length)
        eb.roll = 0.0
        if PARENTS[bone]:
            eb.parent = data.edit_bones[PARENTS[bone]]
            eb.use_connect = False
    bpy.ops.object.mode_set(mode="OBJECT")
    for pb in rig.pose.bones:
        pb.rotation_mode = "XYZ"
    rig.animation_data_create()
    return rig


def _reset_pose(rig):
    for pb in rig.pose.bones:
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)


def make_action(rig, name, frame_end, rot_keys, loc_keys=None):
    """One clip. rot_keys: bone -> [(frame, x_degrees)], loc_keys: bone -> [(frame, up_metres)].

    Every bone gets keys on frame 1 and frame_end (rest pose unless given), so no clip leaves a
    pose behind for the next one. Interpolation is Bezier (smooth ease in/out).
    """
    loc_keys = loc_keys or {}
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    rig.animation_data.action = act
    _reset_pose(rig)
    for bone in BONE_ORDER:
        pb = rig.pose.bones[bone]
        rk = dict(rot_keys.get(bone, []))
        rk.setdefault(1, 0.0)
        rk.setdefault(frame_end, rk[max(k for k in rk if k <= frame_end)] if bone in rot_keys else 0.0)
        for frame in sorted(rk):
            pb.rotation_euler = (math.radians(rk[frame]), 0.0, 0.0)
            pb.keyframe_insert("rotation_euler", frame=frame)
        lk = dict(loc_keys.get(bone, []))
        if lk:
            lk.setdefault(1, 0.0)
            lk.setdefault(frame_end, lk[max(lk)])
        else:
            lk = {1: 0.0, frame_end: 0.0}
        for frame in sorted(lk):
            pb.location = (0.0, lk[frame], 0.0)
            pb.keyframe_insert("location", frame=frame)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.location = (0.0, 0.0, 0.0)
    act.use_frame_range = True
    act.frame_start = 1
    act.frame_end = frame_end
    return act


def world_bounds(objects):
    """Axis-aligned world bounds of mesh objects at the current frame: (min, max) tuples."""
    bpy.context.view_layer.update()
    xs, ys, zs = [], [], []
    deps = bpy.context.evaluated_depsgraph_get()
    for o in objects:
        ev = o.evaluated_get(deps)
        for v in ev.data.vertices:
            w = ev.matrix_world @ v.co
            xs.append(w.x)
            ys.append(w.y)
            zs.append(w.z)
    return (min(xs), min(ys), min(zs)), (max(xs), max(ys), max(zs))


def mesh_stats(objects):
    verts = sum(len(o.data.vertices) for o in objects)
    tris = sum(len(p.vertices) - 2 for o in objects for p in o.data.polygons)
    return verts, tris


def report_pose(rig, meshes, weapon, action_name, frame):
    """Print bounds of the whole model and of the weapon at a frame of an action (self-check)."""
    rig.animation_data.action = bpy.data.actions[action_name]
    bpy.context.scene.frame_set(frame)
    lo, hi = world_bounds(meshes)
    wlo, whi = world_bounds([weapon])
    print(f"ENEMY_POSE {action_name}@{frame} model_min={tuple(round(v, 3) for v in lo)} "
          f"model_max={tuple(round(v, 3) for v in hi)} weapon_min={tuple(round(v, 3) for v in wlo)} "
          f"weapon_max={tuple(round(v, 3) for v in whi)}")


def build_enemy(vk, model_name, parts, pivots, clips, weapon_part, fbx_path, blend_path):
    """Build, rig, animate, self-check and export one enemy.

    parts: part name -> (bone, {(x, y, z): palette colour}) in voxel units (origin at the feet).
    clips: action name -> (frame_end, rot_keys, loc_keys).
    """
    vk.reset_scene()
    bpy.context.scene.render.fps = 24
    rig = build_rig("Rig", pivots)
    meshes = {}
    for part, (bone, voxels) in parts.items():
        obj = vk.voxel_object(f"{model_name}_{part}", voxels, origin=(0.0, 0.0, 0.0))
        vk.parent_to_bone(obj, rig, bone)
        meshes[part] = obj

    for clip, (frame_end, rot_keys, loc_keys) in clips.items():
        make_action(rig, clip, frame_end, rot_keys, loc_keys)

    all_meshes = list(meshes.values())
    rig.animation_data.action = None
    _reset_pose(rig)
    bpy.context.scene.frame_set(1)
    lo, hi = world_bounds(all_meshes)
    verts, tris = mesh_stats(all_meshes)
    print(f"ENEMY_MODEL {model_name} parts={len(all_meshes)} verts={verts} tris={tris} "
          f"size=({hi[0] - lo[0]:.3f}, {hi[1] - lo[1]:.3f}, {hi[2] - lo[2]:.3f}) "
          f"min={tuple(round(v, 3) for v in lo)} max={tuple(round(v, 3) for v in hi)} "
          f"materials={sorted({m.name for o in all_meshes for m in o.data.materials})}")
    weapon = meshes[weapon_part]
    for clip, (frame_end, _, _) in clips.items():
        for frame in sorted({1, frame_end // 2, frame_end}):
            report_pose(rig, all_meshes, weapon, clip, frame)

    # Export with the rest pose active and no action assigned to the scene frame.
    rig.animation_data.action = bpy.data.actions[list(clips)[0]]
    bpy.context.scene.frame_set(1)
    path = vk.export_fbx(fbx_path, objects=[rig] + all_meshes, animated=True)
    print(f"ENEMY_EXPORT {path} actions={[a.name for a in bpy.data.actions]}")
    if blend_path:
        vk.save_blend(blend_path)
        print(f"ENEMY_BLEND {blend_path}")
    return rig, meshes

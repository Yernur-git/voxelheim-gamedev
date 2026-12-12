"""Art Direction v2: rigid voxel characters on the game's existing rigs.

The game animates its hero and enemies with rigid voxel parts parented to bones (see
Tools/Blender/player_hero.py and Tools/Blender/enemy_rig.py). The v2 samples keep that contract:

- same armature object names (HeroRig / Rig), same bone names and parents, every bone pointing +Z
  with roll 0, so the clip conventions of the game scripts stay true;
- the clips are rebuilt from the game's own key tables (parsed from player_hero.py and
  enemy_goblin_raider.py, never copied by hand), with the same names, lengths and frame rates.
  Only the bone pivots differ (new proportions), which is why Unity uses the clips of this FBX
  through an AnimatorOverrideController of the game's controller (same states, parameters and
  transitions);
- export through artdir_voxel.export_fbx_rigged (the axis settings of voxel_kit.export_fbx).
"""
import ast
import math
import os

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))

# Game rig layouts (bone -> parent). Pivots come from each model.
HERO_PARENTS = {"Hips": None, "Spine": "Hips", "Head": "Spine", "Arm.L": "Spine", "Arm.R": "Spine",
                "Hand.R": "Arm.R", "Leg.L": "Hips", "Leg.R": "Hips"}
ENEMY_PARENTS = {"root": None, "body": "root", "head": "body", "arm_R": "body", "hand_R": "arm_R",
                 "arm_L": "body", "hand_L": "arm_L", "leg_R": "root", "leg_L": "root"}


# ----------------------------------------------------------------------------- clip tables

def _literal(script, name, extra=None):
    """Evaluate the top-level assignment `name = ...` of a game Blender script without running it."""
    path = os.path.join(HERE, script)
    tree = ast.parse(open(path, encoding="utf-8").read(), path)
    for node in tree.body:
        if isinstance(node, ast.Assign) and any(isinstance(t, ast.Name) and t.id == name for t in node.targets):
            env = {"dict": dict, "__builtins__": {}}
            env.update(extra or {})
            return eval(compile(ast.Expression(node.value), path, "eval"), env)  # noqa: S307 - our own repo file
    raise KeyError(f"{name} not found in {script}")


def hero_clips():
    """(CLIPS, LOOPING, FPS) of Tools/Blender/player_hero.py."""
    clips = _literal("player_hero.py", "CLIPS", {"pose": lambda **bones: bones})
    looping = _literal("player_hero.py", "LOOPING")
    fps = _literal("player_hero.py", "FPS")
    return clips, looping, fps


def goblin_clips():
    """Clip table of Tools/Blender/enemy_goblin_raider.py: name -> (frame_end, rot_keys, loc_keys)."""
    return _literal("enemy_goblin_raider.py", "clips")


# ----------------------------------------------------------------------------- armature

def build_armature(name, parents, pivots, bone_length=0.12):
    """Armature `name`; pivots: bone -> (x, y, z) metres. Bones point +Z, roll 0 (game convention)."""
    data = bpy.data.armatures.new(name)
    rig = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for bone, parent in parents.items():
        eb = data.edit_bones.new(bone)
        x, y, z = pivots[bone]
        eb.head = (x, y, z)
        eb.tail = (x, y, z + bone_length)
        eb.roll = 0.0
        if parent:
            eb.parent = data.edit_bones[parent]
            eb.use_connect = False
    bpy.ops.object.mode_set(mode="OBJECT")
    for pb in rig.pose.bones:
        pb.rotation_mode = "XYZ"
    rig.animation_data_create()
    return rig


def parent_to_bone(obj, rig, bone):
    """Rigid attachment keeping the world placement (same as voxel_kit.parent_to_bone)."""
    bpy.context.view_layer.update()
    world = obj.matrix_world.copy()
    obj.parent = rig
    obj.parent_type = "BONE"
    obj.parent_bone = bone
    bpy.context.view_layer.update()
    obj.matrix_world = world
    return obj


def reset_pose(rig):
    for pb in rig.pose.bones:
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)


# ----------------------------------------------------------------------------- actions

def hero_actions(rig, clips, looping):
    """Same keying as player_hero.build_actions: every bone keyed on every key frame (XYZ euler in
    degrees, `z` = world-up offset in metres = bone-local Y)."""
    made = []
    for clip, (length, keys) in clips.items():
        act = bpy.data.actions.new(clip)
        act.use_fake_user = True
        rig.animation_data.action = act
        for frame, bones in sorted(keys.items()):
            for pb in rig.pose.bones:
                k = bones.get(pb.name, {})
                pb.rotation_euler = (math.radians(k.get("rx", 0.0)), math.radians(k.get("ry", 0.0)),
                                     math.radians(k.get("rz", 0.0)))
                pb.location = (0.0, k.get("z", 0.0), 0.0)
                pb.keyframe_insert("rotation_euler", frame=frame, group=pb.name)
                pb.keyframe_insert("location", frame=frame, group=pb.name)
        act.use_frame_range = True
        act.frame_start = 0
        act.frame_end = length
        if clip in looping:
            act.use_cyclic = True
        made.append(act)
    rig.animation_data.action = None
    reset_pose(rig)
    bpy.context.view_layer.update()
    return made


def enemy_actions(rig, clips):
    """Same keying as enemy_rig.make_action (frames from 1, rotation about X, location = up)."""
    order = list(ENEMY_PARENTS)
    made = []
    for name, (frame_end, rot_keys, loc_keys) in clips.items():
        loc_keys = loc_keys or {}
        act = bpy.data.actions.new(name)
        act.use_fake_user = True
        rig.animation_data.action = act
        reset_pose(rig)
        for bone in order:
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
        made.append(act)
    rig.animation_data.action = None
    reset_pose(rig)
    return made


# ----------------------------------------------------------------------------- posed renders

def pose_at(rig, action_name, frame):
    rig.animation_data.action = bpy.data.actions[action_name]
    bpy.context.scene.frame_set(frame)
    bpy.context.view_layer.update()


def world_bounds(objects):
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    lo = [1e9] * 3
    hi = [-1e9] * 3
    for o in objects:
        ev = o.evaluated_get(deps)
        mw = ev.matrix_world
        for v in ev.data.vertices:
            w = mw @ v.co
            for i in range(3):
                lo[i] = min(lo[i], w[i])
                hi[i] = max(hi[i], w[i])
    return lo, hi

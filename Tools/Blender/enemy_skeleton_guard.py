"""Voxelheim enemy.skeleton_guard: ~1.9 m armoured skeleton of the ruins with an iron half-helm,
breastplate, purple tabard, round-rimmed wooden shield and a broad sword. Original design.
Rigid voxel parts parented to bones; clips Idle, Walk, Attack, Hit, Death.

Run from the worktree root:

    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/enemy_skeleton_guard.py -- ^
        --fbx Assets/_Project/Enemies/Art/Models/enemy_skeleton_guard.fbx ^
        --blend Art/Source/Blender/Enemies/enemy_skeleton_guard.blend

Voxel coordinates: VOXEL = 0.125 m, X = character's left (+) / right (-), -Y = forward, Z = up,
feet at z = 0 and centred on the origin. The model faces -Y in Blender, +Z in Unity.
"""
import argparse
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402
import enemy_rig as er  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
parser = argparse.ArgumentParser(description="Build enemy.skeleton_guard")
parser.add_argument("--fbx", default="Assets/_Project/Enemies/Art/Models/enemy_skeleton_guard.fbx")
parser.add_argument("--blend", default="Art/Source/Blender/Enemies/enemy_skeleton_guard.blend")
args = parser.parse_args(argv)

V = vk.VOXEL
fill = vk.fill


def leg(x0, bone_x):
    v = {}
    fill(v, (x0, x0 + 1), (-1, 0), (0, 1), "iron_dark")        # sabatons
    fill(v, (x0, x0 + 1), (-2, -2), (0, 0), "iron_dark")
    fill(v, (bone_x, bone_x), (-1, 0), (2, 4), "bone")         # shin and thigh bones
    v[(bone_x, -2, 3)] = "iron"                                # knee guard
    return v


def body():
    v = {}
    fill(v, (-2, 1), (-1, 0), (5, 5), "bone")                  # pelvis
    fill(v, (-3, 2), (-1, 0), (6, 9), "bone")                  # rib cage
    for z in (6, 8):                                           # gaps between ribs at the back
        fill(v, (-3, -2), (0, 0), (z, z), "black")
        fill(v, (1, 2), (0, 0), (z, z), "black")
    fill(v, (-3, 2), (-1, -1), (6, 9), "iron")                 # breastplate
    fill(v, (-2, 1), (-2, -2), (7, 9), "iron")
    fill(v, (-1, 0), (-2, -2), (8, 8), "gold")                 # emblem
    fill(v, (-1, 0), (-2, -2), (3, 6), "cloth_purple")         # tabard
    fill(v, (-2, 1), (-1, 0), (10, 10), "iron_dark")           # gorget
    return v


def head():
    v = {}
    fill(v, (-2, 1), (-2, 1), (11, 13), "bone")                # skull
    for x in (-2, 0):                                          # teeth
        v[(x, -2, 11)] = "black"
    fill(v, (-1, 0), (-2, -2), (12, 12), "black")              # nose
    v[(-2, -2, 13)] = "magic_arcane"                           # glowing eyes
    v[(1, -2, 13)] = "magic_arcane"
    fill(v, (-2, 1), (-2, 1), (14, 14), "iron_dark")           # half-helm
    fill(v, (-3, -3), (-1, 1), (12, 14), "iron_dark")          # cheek guards
    fill(v, (2, 2), (-1, 1), (12, 14), "iron_dark")
    fill(v, (-2, 1), (2, 2), (12, 14), "iron_dark")            # neck guard
    return v


def arm(x, pauldron_x):
    v = {}
    fill(v, (x, x), (-1, 0), (7, 8), "bone")
    fill(v, (pauldron_x[0], pauldron_x[1]), (-2, 1), (9, 10), "iron_dark")
    return v


def hand(x):
    return fill({}, (x, x), (-1, 0), (5, 6), "iron_dark")      # gauntlet


def sword():
    v = {}
    v[(-4, -2, 5)] = "wood_dark"                               # grip
    v[(-4, -2, 6)] = "wood_dark"
    v[(-4, 1, 5)] = "gold"                                     # pommel
    v[(-4, 1, 6)] = "gold"
    fill(v, (-4, -4), (-3, -3), (4, 7), "gold")                # cross guard
    fill(v, (-4, -4), (-9, -4), (5, 6), "iron")                # broad blade
    v[(-4, -10, 5)] = "iron"                                   # tip
    fill(v, (-4, -4), (-8, -4), (5, 5), "iron_dark")           # fuller line
    return v


def shield():
    v = {}
    fill(v, (2, 5), (-2, -2), (3, 8), "plank")
    fill(v, (2, 5), (-2, -2), (3, 3), "iron_dark")             # rim
    fill(v, (2, 5), (-2, -2), (8, 8), "iron_dark")
    fill(v, (2, 2), (-2, -2), (3, 8), "iron_dark")
    fill(v, (5, 5), (-2, -2), (3, 8), "iron_dark")
    fill(v, (3, 4), (-3, -3), (5, 6), "gold")                  # boss
    return v


parts = {
    "leg_R": ("leg_R", leg(-2, -2)),
    "leg_L": ("leg_L", leg(0, 1)),
    "body": ("body", body()),
    "head": ("head", head()),
    "arm_R": ("arm_R", arm(-4, (-5, -4))),
    "arm_L": ("arm_L", arm(3, (3, 4))),
    "hand_R": ("hand_R", hand(-4)),
    "hand_L": ("hand_L", hand(3)),
    "sword": ("hand_R", sword()),
    "shield": ("hand_L", shield()),
}

pivots = {
    "root": (0.0, 0.0, 0.0),
    "body": (0.0, 0.0, 5 * V),
    "head": (0.0, 0.0, 11 * V),
    "arm_R": (-3.5 * V, 0.0, 9.5 * V),
    "hand_R": (-3.5 * V, 0.0, 6 * V),
    "arm_L": (3.5 * V, 0.0, 9.5 * V),
    "hand_L": (3.5 * V, 0.0, 6 * V),
    "leg_R": (-1 * V, 0.0, 5 * V),
    "leg_L": (1 * V, 0.0, 5 * V),
}

clips = {
    # 2 s loop: guard stance, shield raised slightly, slow bob.
    "Idle": (48, {
        "arm_L": [(1, -22), (25, -26), (48, -22)],
        "hand_L": [(1, 22), (25, 26), (48, 22)],
        "arm_R": [(1, -10), (25, -14), (48, -10)],
        "head": [(1, 0), (13, -4), (37, 4), (48, 0)],
        "body": [(1, 0), (25, 2), (48, 0)],
    }, {
        "body": [(1, 0.0), (25, -0.015), (48, 0.0)],
    }),
    # 1.25 s loop: heavy, stiff march.
    "Walk": (30, {
        "leg_R": [(1, -24), (16, 24), (30, -24)],
        "leg_L": [(1, 24), (16, -24), (30, 24)],
        "arm_R": [(1, 14), (16, -18), (30, 14)],
        "arm_L": [(1, -26), (16, -18), (30, -26)],
        "hand_L": [(1, 26), (16, 18), (30, 26)],
        "body": [(1, 3), (16, 3), (30, 3)],
        "head": [(1, 0), (8, 3), (16, 0), (23, 3), (30, 0)],
    }, {
        "body": [(1, 0.0), (8, 0.025), (16, 0.0), (23, 0.025), (30, 0.0)],
    }),
    # 1.0 s: slow overhead strike behind the shield, the hit lands around frame 13 (0.54 s).
    "Attack": (24, {
        "arm_R": [(1, -10), (9, -170), (14, -55), (18, -45), (24, -10)],
        "hand_R": [(1, 0), (9, -10), (14, 85), (18, 60), (24, 0)],
        "arm_L": [(1, -22), (9, -35), (14, -10), (24, -22)],
        "hand_L": [(1, 22), (9, 35), (14, 10), (24, 22)],
        "body": [(1, 0), (9, -12), (14, 16), (18, 12), (24, 0)],
        "head": [(1, 0), (9, 6), (14, -8), (24, 0)],
        "leg_R": [(1, 0), (14, -18), (24, 0)],
        "leg_L": [(1, 0), (14, 12), (24, 0)],
    }, {}),
    # 0.5 s: rattles backwards.
    "Hit": (12, {
        "body": [(1, 0), (3, -14), (12, 0)],
        "head": [(1, 0), (3, -18), (7, 6), (12, 0)],
        "arm_R": [(1, -10), (3, 20), (12, -10)],
        "arm_L": [(1, -22), (3, 10), (12, -22)],
        "hand_L": [(1, 22), (3, 0), (12, 22)],
    }, {}),
    # 1.5 s: topples backwards and stays down (last frame is held).
    "Death": (36, {
        "root": [(1, 0), (8, 8), (20, -92), (24, -87), (28, -90), (36, -90)],
        "body": [(1, 0), (8, 12), (20, -4), (36, 0)],
        "head": [(1, 0), (20, -10), (26, 26), (36, 22)],
        "arm_R": [(1, -10), (20, -40), (28, 14), (36, 10)],
        "arm_L": [(1, -22), (20, -30), (28, 12), (36, 8)],
        "hand_L": [(1, 22), (20, 30), (36, 0)],
        "hand_R": [(1, 0), (24, 80), (36, 80)],
        "leg_R": [(1, 0), (20, -12), (36, -8)],
        "leg_L": [(1, 0), (20, 8), (36, 4)],
    }, {
        "root": [(1, 0.0), (14, 0.22), (24, 0.2), (36, 0.2)],
    }),
}

er.build_enemy(vk, "enemy_skeleton_guard", parts, pivots, clips, "sword", args.fbx, args.blend)

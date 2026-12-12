"""Voxelheim enemy.goblin_raider: small (~1.25 m) green raider with a red bandana, leather vest
and a crude rusty cleaver. Original design. Rigid voxel parts parented to bones; clips
Idle, Walk, Attack, Hit, Death.

Run from the worktree root:

    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/enemy_goblin_raider.py -- ^
        --fbx Assets/_Project/Enemies/Art/Models/enemy_goblin_raider.fbx ^
        --blend Art/Source/Blender/Enemies/enemy_goblin_raider.blend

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
parser = argparse.ArgumentParser(description="Build enemy.goblin_raider")
parser.add_argument("--fbx", default="Assets/_Project/Enemies/Art/Models/enemy_goblin_raider.fbx")
parser.add_argument("--blend", default="Art/Source/Blender/Enemies/enemy_goblin_raider.blend")
args = parser.parse_args(argv)

V = vk.VOXEL
fill = vk.fill


def leg(x0):
    v = {}
    fill(v, (x0, x0 + 1), (-1, 0), (0, 0), "leather")          # boots
    fill(v, (x0, x0 + 1), (-2, -2), (0, 0), "leather")         # toes
    fill(v, (x0, x0 + 1), (-1, 0), (1, 1), "skin_goblin")      # shins
    fill(v, (x0, x0 + 1), (-1, 0), (2, 2), "cloth_brown")      # shorts
    return v


def body():
    v = {}
    fill(v, (-2, 1), (-1, 0), (3, 3), "wood_dark")             # belt
    fill(v, (-1, 0), (-1, -1), (3, 3), "gold")                 # buckle
    fill(v, (-2, 1), (-1, 0), (4, 5), "leather")               # vest
    fill(v, (-1, 0), (-1, -1), (5, 5), "skin_goblin")          # open vest collar
    fill(v, (-1, 0), (-2, -2), (2, 3), "cloth_brown")          # loincloth flap
    return v


def head():
    v = {}
    fill(v, (-3, 2), (-2, 1), (6, 8), "skin_goblin")
    fill(v, (-3, 2), (-2, 1), (9, 9), "cloth_red")             # bandana
    fill(v, (-3, 2), (1, 1), (8, 8), "cloth_red")
    fill(v, (-1, 0), (2, 2), (8, 9), "cloth_red")              # bandana knot
    fill(v, (0, 0), (3, 3), (7, 8), "cloth_red")               # knot tail
    v[(-2, -2, 8)] = "flower_yellow"                           # eyes
    v[(1, -2, 8)] = "flower_yellow"
    fill(v, (-1, 0), (-3, -3), (7, 7), "skin_goblin")          # long nose
    v[(-1, -4, 7)] = "skin_goblin"
    fill(v, (-1, 0), (-2, -2), (6, 6), "black")                # mouth
    v[(-2, -2, 6)] = "bone"                                    # fangs
    v[(1, -2, 6)] = "bone"
    for side, sx in ((-1, -4), (1, 3)):                        # long pointed ears
        fill(v, (sx, sx), (-1, 0), (7, 8), "skin_goblin")
        v[(sx + side, 0, 8)] = "skin_goblin"
        v[(sx + side, 0, 9)] = "skin_goblin"
        v[(sx + 2 * side, 0, 9)] = "skin_goblin"
    return v


def arm(x, pauldron_side=0):
    v = {}
    fill(v, (x, x), (-1, 0), (4, 5), "skin_goblin")
    fill(v, (x, x), (-1, 0), (3, 3), "leather")                # wrist wrap
    if pauldron_side:
        fill(v, (x + pauldron_side, x + pauldron_side), (-1, 0), (4, 5), "iron_dark")
        v[(x + 2 * pauldron_side, 0, 5)] = "iron_dark"         # one spike
    return v


def hand(x):
    return fill({}, (x, x), (-1, 0), (2, 2), "skin_goblin")


def cleaver():
    v = {}
    v[(-3, -2, 2)] = "wood_dark"                               # grip in front of the fist
    v[(-3, 1, 2)] = "wood_dark"                                # pommel behind the fist
    fill(v, (-3, -3), (-6, -3), (2, 3), "iron_dark")           # crude blade
    v[(-3, -5, 3)] = "ore_rust"
    v[(-3, -3, 2)] = "ore_rust"
    del v[(-3, -6, 3)]                                         # slanted tip
    return v


parts = {
    "leg_R": ("leg_R", leg(-2)),
    "leg_L": ("leg_L", leg(0)),
    "body": ("body", body()),
    "head": ("head", head()),
    "arm_R": ("arm_R", arm(-3)),
    "arm_L": ("arm_L", arm(2, pauldron_side=1)),
    "hand_R": ("hand_R", hand(-3)),
    "hand_L": ("hand_L", hand(2)),
    "cleaver": ("hand_R", cleaver()),
}

pivots = {
    "root": (0.0, 0.0, 0.0),
    "body": (0.0, 0.0, 3 * V),
    "head": (0.0, 0.0, 6 * V),
    "arm_R": (-2.5 * V, 0.0, 5.5 * V),
    "hand_R": (-2.5 * V, 0.0, 2.5 * V),
    "arm_L": (2.5 * V, 0.0, 5.5 * V),
    "hand_L": (2.5 * V, 0.0, 2.5 * V),
    "leg_R": (-1 * V, 0.0, 3 * V),
    "leg_L": (1 * V, 0.0, 3 * V),
}

clips = {
    # 2 s loop: breathing bob, slight arm sway, head looks around.
    "Idle": (48, {
        "arm_R": [(1, -8), (25, -14), (48, -8)],
        "arm_L": [(1, 4), (25, 8), (48, 4)],
        "head": [(1, 0), (13, 4), (37, -3), (48, 0)],
        "body": [(1, 2), (25, 5), (48, 2)],
    }, {
        "body": [(1, 0.0), (25, 0.02), (48, 0.0)],
    }),
    # 0.75 s loop: quick scurrying steps.
    "Walk": (18, {
        "leg_R": [(1, -32), (10, 32), (18, -32)],
        "leg_L": [(1, 32), (10, -32), (18, 32)],
        "arm_R": [(1, 20), (10, -28), (18, 20)],
        "arm_L": [(1, -28), (10, 22), (18, -28)],
        "body": [(1, 8), (10, 8), (18, 8)],
    }, {
        "body": [(1, 0.0), (5, 0.03), (10, 0.0), (14, 0.03), (18, 0.0)],
    }),
    # 0.75 s: overhead chop, the hit lands around frame 9-10 (0.4 s).
    "Attack": (18, {
        "arm_R": [(1, 0), (6, -165), (10, -60), (14, -45), (18, 0)],
        "hand_R": [(1, 0), (6, -10), (10, 90), (14, 60), (18, 0)],
        "arm_L": [(1, 0), (6, 25), (10, -30), (18, 0)],
        "body": [(1, 0), (6, -12), (10, 18), (14, 12), (18, 0)],
        "head": [(1, 0), (6, 8), (10, -10), (18, 0)],
        "leg_R": [(1, 0), (10, -20), (18, 0)],
        "leg_L": [(1, 0), (10, 15), (18, 0)],
    }, {}),
    # 0.5 s: flinch backwards.
    "Hit": (12, {
        "body": [(1, 0), (3, -18), (12, 0)],
        "head": [(1, 0), (3, -14), (12, 0)],
        "arm_R": [(1, 0), (3, 30), (12, 0)],
        "arm_L": [(1, 0), (3, 30), (12, 0)],
    }, {}),
    # 1.25 s: falls on its back and stays down (last frame is held).
    "Death": (30, {
        "root": [(1, 0), (6, 10), (16, -92), (20, -86), (24, -90), (30, -90)],
        "body": [(1, 0), (6, 15), (16, -5), (30, 0)],
        "head": [(1, 0), (16, -10), (22, 24), (30, 20)],
        "arm_R": [(1, 0), (16, -45), (24, 12), (30, 8)],
        "arm_L": [(1, 0), (16, -35), (24, 15), (30, 10)],
        "hand_R": [(1, 0), (20, 70), (30, 70)],
        "leg_R": [(1, 0), (16, -15), (30, -10)],
        "leg_L": [(1, 0), (16, 10), (30, 5)],
    }, {
        "root": [(1, 0.0), (12, 0.2), (20, 0.18), (30, 0.18)],
    }),
}

er.build_enemy(vk, "enemy_goblin_raider", parts, pivots, clips, "cleaver", args.fbx, args.blend)

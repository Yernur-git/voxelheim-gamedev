"""Voxelheim player hero: one shared rig, three race appearances, eight animation clips.

Run from the repository root:

    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/player_hero.py -- ^
        --fbx Assets/_Project/Player/Art/Models/player_hero.fbx ^
        --blend Art/Source/Blender/Player/player_hero.blend

Layout (Blender, Z up, the hero faces -Y, which becomes +Z in Unity):
- Bones (all point +Z so that local X = world X for every bone): Hips, Spine, Head, Arm.L, Arm.R,
  Hand.R (weapon socket), Leg.L, Leg.R.
- Each race has 7 rigid voxel parts parented to bones, named <race>_<part> (human_head, elf_torso...).
  Unity enables the parts of the selected race only (HeroAppearance).
- Actions: Idle, Run, Jump, Attack, Dodge, Cast, Hit, Death (30 fps), exported as FBX takes.

Rotation sign cheat sheet (local X = world X, local Z = world -Y):
- rx < 0 swings a hanging arm/leg forward; rx > 0 leans the spine/head forward.
- rz > 0 moves a hanging left arm outward (+X); use rz < 0 for the right arm.
"""
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402

V = vk.VOXEL
FPS = 30

# Bone pivots in metres (head positions). Tails point +Z.
BONES = {
    "Hips": (None, (0.0, 0.0, 0.5)),
    "Spine": ("Hips", (0.0, 0.0, 0.625)),
    "Head": ("Spine", (0.0, 0.0, 1.125)),
    "Arm.L": ("Spine", (0.375, 0.0, 1.0625)),
    "Arm.R": ("Spine", (-0.375, 0.0, 1.0625)),
    "Hand.R": ("Arm.R", (-0.375, 0.0, 0.5625)),
    "Leg.L": ("Hips", (0.125, 0.0, 0.5)),
    "Leg.R": ("Hips", (-0.125, 0.0, 0.5)),
}


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = {"--fbx": "Assets/_Project/Player/Art/Models/player_hero.fbx",
            "--blend": "Art/Source/Blender/Player/player_hero.blend"}
    for i in range(0, len(argv) - 1, 2):
        args[argv[i]] = argv[i + 1]
    return args


# ---------------------------------------------------------------- voxel parts

def box(vox, xr, yr, zr, c):
    vk.fill(vox, xr, yr, zr, c)


def legs(left_x, right_x, pants, boots, depth=(-1, 0)):
    """Two legs; left_x/right_x are inclusive x ranges. Boots have a toe in front (y-1)."""
    out = {}
    for name, xr in (("leg_l", left_x), ("leg_r", right_x)):
        v = {}
        box(v, xr, depth, (2, 3), pants)
        box(v, xr, depth, (0, 1), boots)
        box(v, xr, (depth[0] - 1, depth[0] - 1), (0, 0), boots)  # toe
        out[name] = v
    return out


def arm(xr, sleeve, skin, sleeve_from=6, pad=None):
    v = {}
    box(v, xr, (-1, 0), (sleeve_from, 8), sleeve)
    box(v, xr, (-1, 0), (4, sleeve_from - 1), skin)
    if pad:
        box(v, xr, (-1, 0), (8, 8), pad)
    return v


def human_parts():
    skin, hair, tunic = "skin_human", "hair_brown", "cloth_blue"
    p = legs((0, 1), (-2, -1), "cloth_brown", "leather")
    pelvis = {}
    box(pelvis, (-2, 1), (-1, 0), (4, 4), "leather")
    box(pelvis, (-1, 0), (-1, -1), (4, 4), "gold")  # buckle
    torso = {}
    box(torso, (-2, 1), (-1, 0), (5, 8), tunic)
    for x, z in ((1, 8), (0, 7), (-1, 6), (-2, 5)):  # diagonal strap front and back
        torso[(x, -1, z)] = "leather"
        torso[(x, 0, z)] = "leather"
    head = {}
    box(head, (-3, 2), (-3, 2), (9, 13), skin)
    box(head, (-3, 2), (-3, 2), (13, 13), hair)         # top
    box(head, (-3, 2), (2, 2), (10, 13), hair)          # back
    box(head, (-3, -3), (-3, 2), (11, 13), hair)        # sides
    box(head, (2, 2), (-3, 2), (11, 13), hair)
    box(head, (-2, 1), (-3, -3), (13, 13), hair)        # fringe
    head[(-2, -3, 11)] = "eye"
    head[(1, -3, 11)] = "eye"
    box(head, (-1, 0), (-4, -4), (10, 10), skin)        # nose
    p.update({
        "pelvis": pelvis, "torso": torso, "head": head,
        "arm_l": arm((2, 3), tunic, skin),
        "arm_r": arm((-4, -3), tunic, skin),
    })
    return p


def elf_parts():
    skin, hair, tunic = "skin_elf", "hair_blond", "cloth_green"
    p = legs((0, 0), (-1, -1), "cloth_brown", "leather")  # slim legs
    pelvis = {}
    box(pelvis, (-2, 1), (-1, 0), (4, 4), "cloth_brown")
    pelvis[(-1, -1, 4)] = "gold"
    pelvis[(0, -1, 4)] = "gold"
    torso = {}
    box(torso, (-2, 1), (-1, 0), (5, 8), tunic)
    box(torso, (-2, 1), (-1, -1), (8, 8), "gold")       # collar trim
    box(torso, (-1, 0), (-1, -1), (5, 7), "leaves_dark")  # tunic front panel
    head = {}
    box(head, (-3, 2), (-3, 2), (9, 13), skin)
    box(head, (-3, 2), (-3, 2), (13, 13), hair)
    box(head, (-3, 2), (2, 2), (8, 13), hair)           # long hair at the back
    box(head, (-3, -3), (-2, 2), (10, 13), hair)
    box(head, (2, 2), (-2, 2), (10, 13), hair)
    box(head, (-2, 1), (-3, -3), (13, 13), hair)
    # pointed ears, sticking out sideways and up
    for sx, out1, out2 in ((-1, -4, -5), (1, 3, 4)):
        head[(out1, 0, 10)] = skin
        head[(out1, 0, 11)] = skin
        head[(out2, 0, 11)] = skin
        head[(out2, 0, 12)] = skin
    head[(-2, -3, 11)] = "eye"
    head[(1, -3, 11)] = "eye"
    head[(-1, -4, 10)] = skin                            # small nose
    head[(0, -4, 10)] = skin
    p.update({
        "pelvis": pelvis, "torso": torso, "head": head,
        "arm_l": arm((2, 2), tunic, skin, sleeve_from=7),   # thin arms
        "arm_r": arm((-3, -3), tunic, skin, sleeve_from=7),
    })
    return p


def orc_parts():
    skin, hair = "skin_orc", "hair_black"
    p = legs((0, 1), (-2, -1), "stone_dark", "black")
    pelvis = {}
    box(pelvis, (-3, 2), (-1, 0), (4, 4), "leather")
    box(pelvis, (-1, 0), (-1, -1), (4, 4), "iron_dark")
    torso = {}
    box(torso, (-3, 2), (-1, 0), (5, 8), "leather")      # broad chest
    box(torso, (-1, 0), (-1, -1), (5, 7), skin)          # open vest
    for x, z in ((2, 8), (1, 7), (0, 6), (-1, 5)):
        torso[(x, -1, z)] = "cloth_red"
        torso[(x, 0, z)] = "cloth_red"
    head = {}
    box(head, (-3, 2), (-3, 2), (9, 13), skin)
    box(head, (-1, 0), (-1, 0), (14, 14), hair)          # top knot
    box(head, (-2, 1), (-2, 1), (13, 13), hair)
    box(head, (-2, 1), (-4, -4), (9, 9), skin)           # heavy jaw
    head[(-2, -4, 10)] = "bone"                          # tusks
    head[(1, -4, 10)] = "bone"
    box(head, (-2, 1), (-3, -3), (12, 12), hair)         # brow
    head[(-2, -3, 11)] = "eye"
    head[(1, -3, 11)] = "eye"
    p.update({
        "pelvis": pelvis, "torso": torso, "head": head,
        "arm_l": arm((3, 4), skin, skin, sleeve_from=8, pad="iron_dark"),
        "arm_r": arm((-5, -4), skin, skin, sleeve_from=8, pad="iron_dark"),
    })
    return p


PART_BONE = {"head": "Head", "torso": "Spine", "pelvis": "Hips", "arm_l": "Arm.L", "arm_r": "Arm.R",
             "leg_l": "Leg.L", "leg_r": "Leg.R"}


# ---------------------------------------------------------------- rig

def build_rig():
    data = bpy.data.armatures.new("HeroRig")
    rig = bpy.data.objects.new("HeroRig", data)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    edit = {}
    for name, (parent, head) in BONES.items():
        b = data.edit_bones.new(name)
        b.head = head
        b.tail = (head[0], head[1], head[2] + 0.15)
        b.roll = 0.0
        if parent:
            b.parent = edit[parent]
            b.use_connect = False
        edit[name] = b
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


# ---------------------------------------------------------------- animation

def pose(**bones):
    """bones: name -> dict(rx, ry, rz in degrees, z = world-up offset in metres)."""
    return bones


CLIPS = {
    "Idle": (48, {
        0: pose(**{"Arm.L": dict(rz=5), "Arm.R": dict(rz=-5)}),
        24: pose(**{"Arm.L": dict(rz=8, rx=-3), "Arm.R": dict(rz=-8, rx=-3), "Spine": dict(rx=-2),
                    "Head": dict(rx=2), "Hips": dict(z=-0.012)}),
        48: pose(**{"Arm.L": dict(rz=5), "Arm.R": dict(rz=-5)}),
    }),
    "Run": (20, {
        0: pose(**{"Leg.L": dict(rx=38), "Leg.R": dict(rx=-38), "Arm.L": dict(rx=-32, rz=6),
                   "Arm.R": dict(rx=32, rz=-6), "Spine": dict(rx=8)}),
        5: pose(**{"Spine": dict(rx=8), "Arm.L": dict(rz=6), "Arm.R": dict(rz=-6), "Hips": dict(z=0.045)}),
        10: pose(**{"Leg.L": dict(rx=-38), "Leg.R": dict(rx=38), "Arm.L": dict(rx=32, rz=6),
                    "Arm.R": dict(rx=-32, rz=-6), "Spine": dict(rx=8)}),
        15: pose(**{"Spine": dict(rx=8), "Arm.L": dict(rz=6), "Arm.R": dict(rz=-6), "Hips": dict(z=0.045)}),
        20: pose(**{"Leg.L": dict(rx=38), "Leg.R": dict(rx=-38), "Arm.L": dict(rx=-32, rz=6),
                    "Arm.R": dict(rx=32, rz=-6), "Spine": dict(rx=8)}),
    }),
    "Jump": (16, {
        0: pose(**{"Hips": dict(z=-0.06), "Spine": dict(rx=12), "Arm.L": dict(rx=25), "Arm.R": dict(rx=25),
                   "Leg.L": dict(rx=-15), "Leg.R": dict(rx=-15)}),
        5: pose(**{"Arm.L": dict(rx=-150, rz=15), "Arm.R": dict(rx=-150, rz=-15), "Leg.L": dict(rx=-40),
                   "Leg.R": dict(rx=15), "Spine": dict(rx=-4)}),
        16: pose(**{"Arm.L": dict(rx=-140, rz=20), "Arm.R": dict(rx=-140, rz=-20), "Leg.L": dict(rx=-45),
                    "Leg.R": dict(rx=10), "Spine": dict(rx=-4)}),
    }),
    "Attack": (18, {
        0: pose(),
        5: pose(**{"Arm.R": dict(rx=-170, rz=-10), "Arm.L": dict(rx=-20, rz=10), "Spine": dict(rx=-10)}),
        9: pose(**{"Arm.R": dict(rx=-25), "Arm.L": dict(rx=25, rz=10), "Spine": dict(rx=16), "Head": dict(rx=-6),
                   "Leg.L": dict(rx=-20), "Leg.R": dict(rx=15), "Hips": dict(z=-0.04)}),
        13: pose(**{"Arm.R": dict(rx=-15), "Arm.L": dict(rx=15, rz=8), "Spine": dict(rx=10),
                    "Leg.L": dict(rx=-15), "Leg.R": dict(rx=10), "Hips": dict(z=-0.03)}),
        18: pose(),
    }),
    # Low forward dash (a full roll clips the big head into the ground): body leans in, arms swept back.
    "Dodge": (15, {
        0: pose(),
        2: pose(**{"Hips": dict(rx=32, z=-0.12), "Spine": dict(rx=14), "Head": dict(rx=-24),
                   "Leg.L": dict(rx=-82), "Leg.R": dict(rx=14), "Arm.L": dict(rx=70, rz=12), "Arm.R": dict(rx=70, rz=-12)}),
        10: pose(**{"Hips": dict(rx=28, z=-0.1), "Spine": dict(rx=12), "Head": dict(rx=-20),
                    "Leg.L": dict(rx=-70), "Leg.R": dict(rx=10), "Arm.L": dict(rx=60, rz=10), "Arm.R": dict(rx=60, rz=-10)}),
        15: pose(),
    }),
    "Cast": (20, {
        0: pose(),
        6: pose(**{"Arm.L": dict(rx=-95, rz=-12), "Arm.R": dict(rx=-95, rz=12), "Spine": dict(rx=-6),
                   "Head": dict(rx=-4)}),
        12: pose(**{"Arm.L": dict(rx=-88, rz=-6), "Arm.R": dict(rx=-88, rz=6), "Spine": dict(rx=8),
                    "Leg.L": dict(rx=-12), "Leg.R": dict(rx=10)}),
        20: pose(),
    }),
    "Hit": (12, {
        0: pose(),
        3: pose(**{"Spine": dict(rx=-18), "Head": dict(rx=-12), "Arm.L": dict(rz=28, rx=10),
                   "Arm.R": dict(rz=-28, rx=10), "Hips": dict(z=-0.03)}),
        12: pose(),
    }),
    "Death": (30, {
        0: pose(),
        8: pose(**{"Spine": dict(rx=16), "Head": dict(rx=12), "Hips": dict(z=-0.06),
                   "Arm.L": dict(rx=-20, rz=10), "Arm.R": dict(rx=-20, rz=-10)}),
        20: pose(**{"Hips": dict(rx=-90, z=-0.13), "Head": dict(rx=22), "Arm.L": dict(rz=60),
                    "Arm.R": dict(rz=-60), "Leg.L": dict(rz=8), "Leg.R": dict(rz=-8)}),
        30: pose(**{"Hips": dict(rx=-90, z=-0.13), "Head": dict(rx=22), "Arm.L": dict(rz=62),
                    "Arm.R": dict(rz=-62), "Leg.L": dict(rz=8), "Leg.R": dict(rz=-8)}),
    }),
}

LOOPING = {"Idle", "Run"}


def build_actions(rig):
    rig.animation_data_create()
    for pb in rig.pose.bones:
        pb.rotation_mode = "XYZ"
    made = []
    for clip, (length, keys) in CLIPS.items():
        act = bpy.data.actions.new(clip)
        act.use_fake_user = True
        rig.animation_data.action = act
        for frame, bones in sorted(keys.items()):
            for pb in rig.pose.bones:
                k = bones.get(pb.name, {})
                pb.rotation_euler = (math.radians(k.get("rx", 0.0)), math.radians(k.get("ry", 0.0)),
                                     math.radians(k.get("rz", 0.0)))
                # Pose location is in bone space; bone local Y = world Z (bones point up).
                pb.location = (0.0, k.get("z", 0.0), 0.0)
                pb.keyframe_insert("rotation_euler", frame=frame, group=pb.name)
                pb.keyframe_insert("location", frame=frame, group=pb.name)
        act.use_frame_range = True
        act.frame_start = 0
        act.frame_end = length
        if clip in LOOPING:
            act.use_cyclic = True
        made.append(act)
    # Leave the rig in its rest pose with no active action, so the FBX bind pose is the rest pose.
    rig.animation_data.action = None
    for pb in rig.pose.bones:
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.location = (0.0, 0.0, 0.0)
    bpy.context.view_layer.update()
    return made


# ---------------------------------------------------------------- main

def main():
    args = parse_args()
    scene = vk.reset_scene()
    scene.render.fps = FPS
    scene.frame_start = 0
    scene.frame_end = 48

    rig = build_rig()
    report = []
    for race, parts in (("human", human_parts()), ("elf", elf_parts()), ("orc", orc_parts())):
        zmax = 0
        for part, vox in parts.items():
            obj = vk.voxel_object(f"{race}_{part}", vox)
            vk.parent_to_bone(obj, rig, PART_BONE[part])
            zmax = max(zmax, max(z for (_, _, z) in vox))
            report.append((obj.name, len(obj.data.vertices), len(obj.data.polygons) * 2))
        print(f"PLAYER_HERO race={race} height_m={(zmax + 1) * V:.3f}")

    actions = build_actions(rig)
    print("PLAYER_HERO actions=" + ",".join(f"{a.name}[{int(a.frame_range[0])}-{int(a.frame_range[1])}]" for a in actions))
    total_v = sum(r[1] for r in report)
    total_t = sum(r[2] for r in report)
    for name, v, t in report:
        print(f"PLAYER_HERO part={name} verts={v} tris={t}")
    print(f"PLAYER_HERO total_verts={total_v} total_tris={total_t} (per race ~{total_t // 3} tris)")

    fbx = vk.export_fbx(args["--fbx"], animated=True)
    print("PLAYER_HERO fbx=" + fbx)
    vk.save_blend(args["--blend"])
    print("PLAYER_HERO blend=" + os.path.abspath(args["--blend"]))


main()

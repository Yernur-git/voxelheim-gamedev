"""Art Direction v2: hero on the game's hero rig (original design), voxel 1/21 m.

Changes from v1 (artdir_hero.py): head 13% smaller, legs ~20% longer (head + hair ~41% of the
height instead of ~51%), a more adult face (narrow eyes at mid-head, straight brows, nose
bridge, tapered jaw, sideburns, no blush), arms hanging in the rest pose so the game's clips
work, the sword moved out of the model (the game shows the equipped weapon in the Hand.R
socket), shield on the left forearm.

Rig: the game's HeroRig layout (Hips, Spine, Head, Arm.L, Arm.R, Hand.R, Leg.L, Leg.R; bones
point +Z) with pivots fitted to this body, and the game's 8 clips rebuilt from
Tools/Blender/player_hero.py (see artdir_rig.py).

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_hero2.py -- \
      [--fbx Assets/_Project/ArtDirection/Models/Rigged/AD_HeroRig.fbx] \
      [--blend Art/Source/Blender/ArtDirection/AD_HeroRig.blend] [--renders Art/Review/ArtDirection_v2]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import artdir_rig as ar  # noqa: E402
import artdir_voxel as av  # noqa: E402
from artdir_voxel import m_and, m_ellipsoid, m_fn, m_local, m_not, m_or, m_rbox  # noqa: E402

V = 1.0 / 21.0

# palette (sRGB)
SKIN = "EDBE98"
SKIN_SH = "D69E7A"
SKIN_LT = "F6D0AE"
HAIR = "6E3A20"
HAIR_HI = "9A5530"
HAIR_DK = "432212"
EYE_LID = "2A1810"
EYE_WHITE = "EFE9DF"
IRIS = "2D5A86"
IRIS_DK = "1C2C44"
MOUTH = "8A4A3C"
LIP = "C98E72"
TUNIC = "2E5BAA"
TRIM = "E6B23A"
STEEL = "A9B2BC"
STEEL_HI = "D0D8DF"
STEEL_DK = "6F7984"
LEATHER = "7A4826"
LEATHER_DK = "553018"
PANTS = "5C4B3C"
CAPE = "A8282C"
CAPE_DK = "7E1A20"
WOOD = "8A5630"
GOLD = "F0BE3C"

# part labels -> bones of the game's HeroRig
HEAD, TORSO, PELVIS, ARM_L, ARM_R, LEG_L, LEG_R = range(1, 8)
PART_BONE = {HEAD: "Head", TORSO: "Spine", PELVIS: "Hips", ARM_L: "Arm.L", ARM_R: "Arm.R",
             LEG_L: "Leg.L", LEG_R: "Leg.R"}
PART_NAME = {HEAD: "head", TORSO: "torso", PELVIS: "pelvis", ARM_L: "arm_l", ARM_R: "arm_r",
             LEG_L: "leg_l", LEG_R: "leg_r"}

HEAD_C = np.array((0.0, 0.0, 28.4))
HIP_Z = 13.0
SHOULDER = np.array((6.4, 0.0, 20.0))
HAND_R = np.array((-7.8, -1.1, 11.2))

# Bone pivots (voxel units). Same names and parents as the game's HeroRig.
PIVOTS = {
    "Hips": (0.0, 0.0, HIP_Z),
    "Spine": (0.0, 0.0, 15.0),
    "Head": (0.0, 0.0, 22.2),
    "Arm.L": (SHOULDER[0], 0.0, SHOULDER[2]),
    "Arm.R": (-SHOULDER[0], 0.0, SHOULDER[2]),
    "Hand.R": tuple(HAND_R),
    "Leg.L": (2.5, 0.0, HIP_Z),
    "Leg.R": (-2.5, 0.0, HIP_Z),
}

# Death of the game hero lowers the hips by 0.13 m for a 0.5 m hip height; this body has its
# hips at 0.62 m and is thicker, so the lying pose needs a deeper drop to touch the ground.
CLIP_ADJUST = {"Death": {20: {"Hips": {"z": -0.36}}, 30: {"Hips": {"z": -0.36}}}}


def hair_colour(x, y, z):
    t = np.clip((z - 23.0) / 12.0, 0, 1)
    base = av.mix(HAIR_DK, HAIR, t)
    top_streak = ((np.floor(x * 0.5 + y * 0.35) % 3) == 0) & (z > 32)
    back_streak = ((np.floor(x * 0.55 + z * 0.3 + 0.4) % 3) == 0) & (y > 3.8) & (z > 24)
    streak = top_streak | back_streak
    return np.where(streak[..., None], base * 0.4 + av.hex_rgb(HAIR_HI) * 0.6, base)


def build():
    g = av.Grid((-18, -13, 0), (18, 13, 41), V, seed=21)

    # ------------------------------------------------------------------ legs
    for s, part in ((1, LEG_L), (-1, LEG_R)):
        g.part = part
        x = 2.5 * s
        g.capsule((x, 0.3, 13.2), (x, 0.1, 4.0), 2.0, 1.85, PANTS, jitter=0.03)
        g.ellipsoid((x, -1.6, 8.2), (1.4, 1.0, 1.3), STEEL_DK)                       # knee cop
        g.rbox((x, 0.2, 3.9), (2.4, 2.4, 0.7), 0.6, LEATHER, jitter=0.03)            # boot cuff
        g.rbox((x, -0.5, 1.7), (2.2, 3.0, 1.7), 1.0, LEATHER_DK, jitter=0.03)
        g.rbox((x, -0.5, 0.5), (2.3, 3.1, 0.5), 0.3, "3A2414")

    # ------------------------------------------------------------------ pelvis: short skirt, belt, pouch
    g.part = PELVIS
    g.rbox((0, 0.5, 12.8), (5.0, 3.6, 1.3), 1.0, TUNIC, jitter=0.03)
    g.paint(m_and(m_rbox((0, 0.5, 12.8), (5.1, 3.7, 1.4), 1.0), m_fn(lambda x, y, z: z < 12.0)), TRIM)
    g.rbox((0, 0.5, 14.2), (5.1, 3.8, 0.85), 0.6, LEATHER_DK, jitter=0.02)
    g.paint_face([(-1, 13), (0, 13), (-1, 14), (0, 14)], GOLD)
    g.rbox((4.4, -1.8, 13.0), (1.2, 1.2, 1.3), 0.5, LEATHER, jitter=0.03)

    # ------------------------------------------------------------------ torso
    g.part = TORSO
    g.rbox((0, 0.5, 18.2), (4.6, 3.3, 3.4), 1.4, TUNIC, jitter=0.03)
    plate = m_and(m_rbox((0, 0.2, 18.8), (5.0, 3.4, 2.7), 1.5), m_fn(lambda x, y, z: y < 1.2))
    g.add(plate, STEEL, jitter=0.025)
    g.paint(m_and(plate, m_fn(lambda x, y, z: (np.abs(x) < 1.0) & (y < -2.0))), STEEL_HI)
    g.paint(m_and(plate, m_fn(lambda x, y, z: (z < 17.4) & (np.floor(z) % 2 == 0))), STEEL_DK)
    for x in (-4, 3):
        g.paint_face([(x, 20)], GOLD)
    g.cylinder((0, 0.4, 21.5), 3.0, 0.7, STEEL_DK)                                   # gorget

    # cape: shoulders to above the knees, flaring backwards so swinging legs stay inside it
    def cape(x, y, z):
        t = np.clip((21.0 - z) / 11.5, 0, 1)
        half_w = 4.8 + 1.8 * t
        y0 = 3.8 + 1.7 * t + 0.4 * np.sin(x * 0.9)
        notch = (z < 10.6) & ((np.floor(x + 20) % 3) == 0)
        return (np.abs(x) <= half_w) & (y >= y0) & (y <= y0 + 1.2) & (z >= 9.6) & (z <= 21.0) & ~notch

    g.add(m_fn(cape, (-8, 3, 9), (8, 7.5, 21.5)), CAPE, jitter=0.035)
    g.paint(m_fn(lambda x, y, z: (z > 19.0) & (y > 3), (-8, 3, 19), (8, 7.5, 21.5)), CAPE_DK)
    g.rbox((0, 2.6, 21.0), (5.0, 1.5, 0.8), 0.6, CAPE, jitter=0.03)                  # collar fold

    # ------------------------------------------------------------------ arms (hanging, rest pose)
    for s, part in ((1, ARM_L), (-1, ARM_R)):
        g.part = part
        sh = np.array((6.6 * s, 0.4, 20.0))
        el = np.array((7.4 * s, 0.6, 15.6))
        wr = np.array((7.7 * s, -0.8, 12.2))
        g.capsule(sh, el, 1.6, 1.5, TUNIC, jitter=0.03)
        g.capsule(el, wr, 1.7, 1.6, STEEL_DK, jitter=0.02)
        g.paint(av.m_capsule(el + (wr - el) * 0.7, wr, 1.8), GOLD)
        g.rbox((7.8 * s, -1.1, 11.2), (1.4, 1.4, 1.4), 0.6, LEATHER, jitter=0.03)    # glove
        # pauldron on the arm part: its centre sits on the shoulder pivot, so it turns in place
        g.ellipsoid((6.2 * s, 0.4, 20.4), (3.0, 3.6, 2.3), STEEL, jitter=0.02)
        g.ellipsoid((6.7 * s, 0.4, 19.0), (2.7, 3.3, 1.5), STEEL_DK, jitter=0.02)
        g.paint(m_and(m_ellipsoid((6.2 * s, 0.4, 20.4), (3.1, 3.7, 2.4)),
                      m_fn(lambda x, y, z: (z > 19.4) & (z < 20.2))), GOLD)

    # shield on the left forearm, facing out and a little forward
    g.part = ARM_L
    sc = np.array((10.3, -0.6, 13.4))
    srot = (0, 90, -42)
    rad = 6.0
    disc = (rad, rad, 1.0)
    g.add(m_local(sc, srot, lambda lx, ly, lz: (np.sqrt(lx * lx + ly * ly) <= rad) & (np.abs(lz) <= 0.8),
                  (rad, rad, 0.8)), WOOD, jitter=0.04)
    g.paint(m_local(sc, srot, lambda lx, ly, lz: lx > 0, disc), TUNIC, jitter=0.03)
    g.paint(m_local(sc, srot, lambda lx, ly, lz: lx <= 0, disc), CAPE, jitter=0.03)
    g.paint(m_local(sc, srot, lambda lx, ly, lz: np.abs(ly) < 0.8, disc), TRIM)
    g.paint(m_local(sc, srot, lambda lx, ly, lz: np.sqrt(lx * lx + ly * ly) > rad - 0.9, disc), STEEL_DK)
    boss = sc + np.array((math.cos(math.radians(-42)), math.sin(math.radians(-42)), 0)) * 0.9
    g.ellipsoid(boss, (1.5, 1.5, 1.5), GOLD)

    # ------------------------------------------------------------------ head
    g.part = HEAD
    hc = HEAD_C
    g.cylinder((0, 0.3, 22.6), 2.3, 1.0, SKIN)                                        # neck
    g.rbox(hc, (6.0, 5.3, 5.8), 2.0, SKIN, jitter=0.015)
    # adult jaw: taper the lower face
    g.sub(m_fn(lambda x, y, z: (z < 25.6) & (np.abs(x) > 3.6 + (z - 22.6) * 0.75) & (y < 2.5),
               (-7, -7, 22), (7, 3, 26)))

    # hair: cap, top, back, sides with the face window open; all 0.87 of v1 around the head centre
    face_window = m_fn(lambda x, y, z: (y < -2.2) & (z < 31.8) & (np.abs(x) < 5.75))
    cap = m_and(m_rbox(hc, (6.85, 6.0, 6.35), 2.6), m_fn(lambda x, y, z: z > hc[2] + 1.7))
    top = m_ellipsoid((0, 0.9, 31.4), (7.3, 6.9, 5.0))
    back = m_rbox((0, 2.8, 28.2), (6.9, 3.8, 5.2), 2.2)
    sides = m_or(m_rbox((-5.75, -0.9, 28.6), (1.4, 3.8, 3.0), 0.9), m_rbox((5.75, -0.9, 28.6), (1.4, 3.8, 3.0), 0.9))
    hair = m_and(m_or(cap, top, back, sides), m_not(face_window), m_fn(lambda x, y, z: z > 23.9))
    g.add(hair, hair_colour, jitter=0.05)
    # sideburns down to the cheek line
    for s in (-1, 1):
        g.rbox((5.3 * s, -2.9, 27.2), (0.75, 1.7, 2.3), 0.4, HAIR_DK, jitter=0.04)
    # ears
    for s in (-1, 1):
        g.sub(m_rbox((7.4 * s, 0.4, 27.0), (1.1, 1.3, 1.6), 0.4))
        g.rbox((6.5 * s, 0.4, 27.0), (0.9, 1.1, 1.4), 0.4, SKIN)
        g.voxel_set([(7.0 * s, 0.0, 26.8)], SKIN_SH, mode="paint")
    # side-swept fringe: locks from the crown sweep to the hero's right, the forehead stays open
    for x0, dz in ((-3.6, 0.0), (-1.0, 0.4), (1.6, -0.2), (4.2, 0.5)):
        g.capsule((x0, -3.2, 35.0), (x0 - 2.4, -6.0, 31.9 + dz), 1.7, 0.55, hair_colour, jitter=0.05)
    for s in (-1, 1):
        g.capsule((5.7 * s, -3.0, 32.4), (6.1 * s, -4.3, 27.4), 1.3, 0.5, hair_colour, jitter=0.05)
    # crown tufts (fewer and lower than v1)
    for (x0, y0, x1, y1, z1, r) in [(-3.0, 1.0, -4.6, 2.6, 37.4, 1.8), (1.0, 0.5, 0.6, 2.4, 38.2, 1.9),
                                    (4.0, 1.5, 5.4, 3.4, 36.8, 1.6)]:
        g.capsule((x0, y0, 34.6), (x1, y1, z1), r, 0.5, hair_colour, jitter=0.05)
    # nape tips and a short tail
    for i, x in enumerate((-5.2, -3.1, -1.0, 1.1, 3.2, 5.3)):
        g.capsule((x, 5.3, 25.6), (x + (0.4 if i % 2 else -0.4), 6.0, 23.0 + (i % 3) * 0.6), 1.2, 0.45, hair_colour, jitter=0.05)

    # ------------------------------------------------------------------ face (front = -y)
    # eyes at mid-head, 2 x 2: upper lid row, white + iris row (iris towards the nose)
    # eyes 2 x 2: white + iris, upper lid only over the outer half, iris dark on top
    for outer, inner in ((-4, -3), (3, 2)):
        g.paint_face([(outer, 27)], EYE_WHITE)
        g.paint_face([(inner, 27)], IRIS)
        g.paint_face([(outer, 28)], EYE_LID)
        g.paint_face([(inner, 28)], IRIS_DK)
    # straight brows one row above the eyes, outer end raised (calm, determined)
    g.paint_face([(-4, 30), (-3, 30), (-2, 30)], HAIR_DK, protrude=1)
    g.paint_face([(1, 30), (2, 30), (3, 30)], HAIR_DK, protrude=1)
    g.paint_face([(-5, 31), (4, 31)], HAIR_DK, protrude=1)
    # nose: bridge highlight, one-voxel tip, shade underneath
    g.paint_face([(-1, 27), (0, 27)], SKIN_LT)
    g.paint_face([(-1, 26), (0, 26)], SKIN, protrude=1)
    g.paint_face([(-1, 25), (0, 25)], SKIN_SH)
    # cheekbones and jaw shading
    g.paint_face([(-5, 26), (4, 26)], SKIN_SH)
    g.paint_face([(-3, 23), (2, 23)], SKIN_SH)
    # mouth: firm line, corners a touch lighter
    g.paint_face([(-1, 24), (0, 24)], MOUTH)
    g.paint_face([(-2, 24), (1, 24)], LIP)
    return g


def build_model(g):
    rig = ar.build_armature("HeroRig", ar.HERO_PARENTS, {k: tuple(np.array(v) * V) for k, v in PIVOTS.items()})
    labels = set(np.unique(g.lab[g.occ]).tolist())
    if 0 in labels:
        raise RuntimeError("unlabelled voxels in the hero grid")
    parts = []
    for label in sorted(labels):
        obj = av.to_object(av.part_grid(g, label), f"AD_Hero_{PART_NAME[label]}", ao_occ=g.occ)
        ar.parent_to_bone(obj, rig, PART_BONE[label])
        parts.append(obj)
    clips, looping, fps = ar.hero_clips()
    for clip, frames in CLIP_ADJUST.items():
        for frame, bones in frames.items():
            for bone, values in bones.items():
                clips[clip][1][frame].setdefault(bone, {}).update(values)
    bpy.context.scene.render.fps = fps
    ar.hero_actions(rig, clips, looping)
    return rig, parts, clips


def render_poses(rig, parts, out):
    """Posed check renders (three-quarter view) of the clips at telling frames."""
    for o in list(bpy.data.objects):
        if o.type in ("LIGHT", "CAMERA") or o.name.startswith("Cylinder"):
            bpy.data.objects.remove(o)
    sun = av.setup_render(res=(800, 1000))
    bpy.ops.mesh.primitive_cylinder_add(radius=1.6, depth=0.04, location=(0, 0, -0.02), vertices=48)
    ground = bpy.context.active_object
    gm = bpy.data.materials.new("AD_Ground")
    gm.use_nodes = True
    b = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (0.28, 0.40, 0.16, 1)
    ground.data.materials.append(gm)
    loc = (-3.4, -4.6, 1.9)
    cam = av.camera_look("cam_pose", loc, (0, 0, 0.85), lens=55)
    av.key_from(sun, loc)
    for clip, frame in (("Idle", 24), ("Run", 0), ("Attack", 5), ("Attack", 9), ("Dodge", 5), ("Death", 30)):
        ar.pose_at(rig, clip, frame)
        av.render_to(cam, os.path.join(out, f"hero2_pose_{clip.lower()}_{frame}.png"))
    rig.animation_data.action = None
    ar.reset_pose(rig)
    bpy.data.objects.remove(ground)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    g = build()
    rig, parts, clips = build_model(g)
    tris, mats = av.tri_stats(parts)
    lo, hi = ar.world_bounds(parts)
    print(f"AD_HERO2 voxels={g.count()} parts={len(parts)} tris={tris} materials={mats} "
          f"height_m={hi[2]:.3f} head_from_m={HEAD_C[2] * V - 5.8 * V:.3f} clips={list(clips)}")
    if "--fbx" in args:
        av.export_fbx_rigged(args["--fbx"], [rig] + parts)
    if "--renders" in args:
        out = args["--renders"]
        # turnaround on a joined copy (render_views frames one object)
        bpy.ops.object.select_all(action="DESELECT")
        copies = []
        for p in parts:
            c = p.copy()
            c.data = p.data.copy()
            bpy.context.scene.collection.objects.link(c)
            c.parent = None
            c.matrix_world = p.matrix_world.copy()
            copies.append(c)
        for c in copies:
            c.select_set(True)
        bpy.context.view_layer.objects.active = copies[0]
        bpy.ops.object.join()
        joined = bpy.context.view_layer.objects.active
        for p in parts:
            p.hide_render = True
        av.render_views(joined, out, "hero2", face_z=HEAD_C[2] * V, face_dist=2.6)
        joined.hide_render = True
        for p in parts:
            p.hide_render = False
        render_poses(rig, parts, out)
        bpy.data.objects.remove(joined)
    if "--blend" in args:
        os.makedirs(os.path.dirname(os.path.abspath(args["--blend"])), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["--blend"]))


if __name__ == "__main__":
    main()

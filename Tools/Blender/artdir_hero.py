"""Art Direction v1 sample: hero (original design), voxel 1/16 m.

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_hero.py -- \
      [--fbx Assets/_Project/ArtDirection/Models/AD_Hero.fbx] [--blend Art/Source/Blender/ArtDirection/AD_Hero.blend] \
      [--renders Art/Review/ArtDirection_v1]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np  # noqa: E402

import artdir_voxel as av  # noqa: E402
from artdir_voxel import m_and, m_capsule, m_ellipsoid, m_fn, m_local, m_not, m_or, m_rbox, m_box  # noqa: E402

V = 1.0 / 16.0

# palette (sRGB)
SKIN = "F4C49C"
SKIN_SH = "E0A07A"
BLUSH = "F09C88"
HAIR = "7A3A1E"
HAIR_HI = "A5532A"
HAIR_DK = "4E2414"
EYE_LID = "2A1810"
IRIS = "2F86C8"
IRIS_HI = "52A8E6"
PUPIL = "141018"
SPARK = "FFFFFF"
MOUTH = "8A3428"
LIP = "C9705C"
TUNIC = "2E5BAA"
TUNIC_DK = "21437F"
TRIM = "E6B23A"
STEEL = "A9B2BC"
STEEL_HI = "D0D8DF"
STEEL_DK = "77818D"
LEATHER = "7A4826"
LEATHER_DK = "553018"
PANTS = "5C4B3C"
CAPE = "A8282C"
CAPE_DK = "7E1A20"
WOOD = "8A5630"
GOLD = "F0BE3C"


def hair_colour(x, y, z):
    """Hair: darker underneath, highlight streaks on top, slight strand pattern."""
    t = np.clip((z - 17.0) / 12.0, 0, 1)
    base = av.mix(HAIR_DK, HAIR, t)
    top_streak = ((np.floor(x * 0.5 + y * 0.35) % 3) == 0) & (z > 25)
    back_streak = ((np.floor(x * 0.55 + z * 0.08) % 3) == 0) & (y > 4.5) & (z > 18)
    streak = top_streak | back_streak
    hi = av.hex_rgb(HAIR_HI)
    return np.where(streak[..., None], base * 0.4 + hi * 0.6, base)


def build():
    g = av.Grid((-17, -19, 0), (17, 10, 39), V, seed=7)

    # ------------------------------------------------------------------ legs and boots
    for s in (-1, 1):
        x = 2.4 * s
        g.capsule((x, 0.4, 8.0), (x, 0.2, 4.0), 2.05, 1.9, PANTS, jitter=0.03)
        g.rbox((x, -0.4, 1.9), (2.3, 3.1, 1.9), 1.0, LEATHER_DK, jitter=0.03)
        g.rbox((x, 0.3, 4.2), (2.6, 2.6, 0.75), 0.6, LEATHER, jitter=0.03)
        g.rbox((x, -0.4, 0.5), (2.4, 3.2, 0.5), 0.3, "3A2414")

    # ------------------------------------------------------------------ torso
    g.rbox((0, 0.5, 7.4), (5.5, 3.9, 1.7), 1.0, TUNIC, jitter=0.03)  # skirt
    g.paint(m_and(m_rbox((0, 0.5, 7.4), (5.6, 4.0, 1.8), 1.0), m_fn(lambda x, y, z: z < 6.6)), TRIM)
    g.rbox((0, 0.5, 12.6), (5.0, 3.5, 4.0), 1.5, TUNIC, jitter=0.03)
    # breastplate (front and sides only) with a centre ridge and two lower lames
    plate = m_and(m_rbox((0, 0.2, 13.4), (5.4, 3.6, 3.1), 1.6), m_fn(lambda x, y, z: y < 1.2))
    g.add(plate, STEEL, jitter=0.025)
    g.paint(m_and(plate, m_fn(lambda x, y, z: (np.abs(x) < 1.0) & (y < -2.0))), STEEL_HI)
    g.paint(m_and(plate, m_fn(lambda x, y, z: (z < 12.0) & (np.floor(z) % 2 == 0))), STEEL_DK)
    for x in (-4, 3):
        g.paint_face([(x, 15)], GOLD)
    # gorget
    g.cylinder((0, 0.4, 16.4), 3.4, 0.7, STEEL_DK)
    # belt + buckle + pouch
    g.rbox((0, 0.5, 9.5), (5.4, 3.9, 0.9), 0.6, LEATHER_DK, jitter=0.02)
    g.paint_face([(-2, 9), (-1, 9), (0, 9), (1, 9), (-2, 10), (-1, 10), (0, 10), (1, 10)], GOLD)
    g.paint_face([(-1, 9), (0, 9)], "C8952A", protrude=1)
    g.rbox((4.6, -1.8, 8.4), (1.3, 1.3, 1.4), 0.5, LEATHER, jitter=0.03)

    # ------------------------------------------------------------------ cape (back)
    def cape(x, y, z):
        t = np.clip((16.5 - z) / 13.0, 0, 1)
        half_w = 5.2 + 2.2 * t
        y0 = 4.0 + 1.3 * t + 0.45 * np.sin(x * 0.9)
        notch = (z < 4.8) & ((np.floor(x + 20) % 3) == 0)
        return (np.abs(x) <= half_w) & (y >= y0) & (y <= y0 + 1.3) & (z >= 3.2) & (z <= 16.5) & ~notch

    g.add(m_fn(cape, (-8, 3, 3), (8, 7.5, 17)), CAPE, jitter=0.035)
    g.paint(m_fn(lambda x, y, z: (z > 14.2) & (y > 3), (-8, 3, 14), (8, 7.5, 17)), CAPE_DK)
    g.rbox((0, 2.6, 16.2), (5.6, 1.6, 0.9), 0.6, CAPE, jitter=0.03)  # collar fold

    # ------------------------------------------------------------------ pauldrons
    for s in (-1, 1):
        g.ellipsoid((6.4 * s, 0.4, 15.2), (3.3, 3.9, 2.6), STEEL, jitter=0.02)
        g.ellipsoid((6.9 * s, 0.4, 13.7), (3.0, 3.6, 1.7), STEEL_DK, jitter=0.02)
        g.paint(m_and(m_ellipsoid((6.4 * s, 0.4, 15.2), (3.4, 4.0, 2.7)), m_fn(lambda x, y, z: (z > 14.0) & (z < 14.9))), GOLD)

    # ------------------------------------------------------------------ arms
    # right arm (-x) bent, sword resting on the shoulder
    sh_r, el_r, ha_r = np.array((-6.6, 0.4, 13.8)), np.array((-8.6, -2.2, 11.2)), np.array((-9.6, -3.2, 13.6))
    g.capsule(sh_r, el_r, 1.75, 1.6, TUNIC, jitter=0.03)
    g.capsule(el_r, ha_r, 1.85, 1.7, STEEL_DK, jitter=0.02)
    g.paint(m_capsule(el_r + (ha_r - el_r) * 0.7, ha_r, 1.95), GOLD)
    g.rbox(ha_r + (-0.2, -0.3, 0.3), (1.5, 1.5, 1.5), 0.6, LEATHER, jitter=0.03)
    # left arm (+x) holding the shield
    sh_l, el_l, ha_l = np.array((6.4, 0.4, 13.8)), np.array((7.5, 0.4, 10.8)), np.array((7.8, -1.6, 9.0))
    g.capsule(sh_l, el_l, 1.75, 1.6, TUNIC, jitter=0.03)
    g.capsule(el_l, ha_l, 1.85, 1.7, STEEL_DK, jitter=0.02)
    g.paint(m_capsule(el_l + (ha_l - el_l) * 0.7, ha_l, 1.95), GOLD)
    g.rbox(ha_l + (0, -0.4, 0), (1.5, 1.5, 1.5), 0.6, LEATHER, jitter=0.03)

    # ------------------------------------------------------------------ shield (left arm)
    sc = np.array((9.4, -0.9, 10.4))
    srot = (0, 90, -25)
    disc = (5.6, 5.6, 1.0)

    def shield_face(lx, ly, lz):
        return (np.sqrt(lx * lx + ly * ly) <= 5.6) & (np.abs(lz) <= 0.8)

    g.add(m_local(sc, srot, shield_face, (5.6, 5.6, 0.8)), WOOD, jitter=0.04)
    g.paint(m_local(sc, srot, lambda lx, ly, lz: lx > 0, disc), TUNIC, jitter=0.03)
    g.paint(m_local(sc, srot, lambda lx, ly, lz: lx <= 0, disc), CAPE, jitter=0.03)
    g.paint(m_local(sc, srot, lambda lx, ly, lz: np.abs(ly) < 0.8, disc), TRIM)
    g.paint(m_local(sc, srot, lambda lx, ly, lz: np.sqrt(lx * lx + ly * ly) > 4.7, disc), STEEL_DK)
    boss = sc + np.array((math.cos(math.radians(-25)), math.sin(math.radians(-25)), 0)) * 0.9
    g.ellipsoid(boss, (1.6, 1.6, 1.6), GOLD)

    # ------------------------------------------------------------------ head
    g.cylinder((0, 0.3, 16.5), 2.2, 1.2, SKIN)  # neck
    head_c = (0, 0, 22.6)
    g.rbox(head_c, (7.0, 6.0, 6.4), 2.6, SKIN, jitter=0.015)

    # hair: cap over the whole skull + top volume + back + sides, face window open
    face_window = m_fn(lambda x, y, z: (y < -2.5) & (z < 25.6) & (np.abs(x) < 6.6))
    cap = m_and(m_rbox(head_c, (7.9, 6.9, 7.3), 3.0), m_fn(lambda x, y, z: z > 24.6))
    top = m_ellipsoid((0, 1.0, 26.0), (8.4, 7.9, 6.0))
    back = m_rbox((0, 3.2, 22.5), (7.9, 4.4, 6.0), 2.5)
    sides = m_or(m_rbox((-6.6, -1.0, 22.6), (1.6, 4.4, 3.8), 1.0), m_rbox((6.6, -1.0, 22.6), (1.6, 4.4, 3.8), 1.0))
    hair = m_and(m_or(cap, top, back, sides), m_not(face_window), m_fn(lambda x, y, z: z > 17.4))
    g.add(hair, hair_colour, jitter=0.05)
    # ears poke through the hair
    for s in (-1, 1):
        g.sub(m_rbox((8.6 * s, 0.4, 20.6), (1.3, 1.5, 1.8), 0.4))
        g.rbox((7.6 * s, 0.4, 20.6), (1.0, 1.3, 1.6), 0.5, SKIN)
        g.voxel_set([(8.1 * s, 0.0, 20.4)], SKIN_SH, mode="paint")
    # fringe: spiky locks over the forehead
    locks = [(-5.4, -0.9, 0.2), (-3.0, 0.2, 0.8), (-0.6, 0.3, -1.4), (2.0, 0.9, 0.4), (4.6, 0.6, -0.2), (6.0, -0.4, -1.2)]
    for lx, dx, dz in locks:
        g.capsule((lx * 0.85, -4.2, 29.5), (lx + dx * 1.6, -7.0, 25.2 + dz), 1.9, 0.55, hair_colour, jitter=0.05)
    # side locks framing the face
    for s in (-1, 1):
        g.capsule((6.4 * s, -3.6, 26.0), (6.9 * s, -5.6, 18.6), 1.6, 0.6, hair_colour, jitter=0.05)
    # crown tufts
    for (x0, y0, x1, y1, z1, r) in [(-3.5, 1, -5.8, 3.0, 33.4, 2.1), (1.0, 0.5, 0.5, 2.8, 34.6, 2.3),
                                    (4.5, 1.5, 6.4, 4.0, 32.8, 1.9), (-0.5, 4.5, -1.5, 8.6, 30.0, 2.0)]:
        g.capsule((x0, y0, 30.0), (x1, y1, z1), r, 0.5, hair_colour, jitter=0.05)
    # nape: short uneven tips instead of a flat cut (no big locks: they read as a face from behind)
    for i, x in enumerate((-6.2, -3.8, -1.4, 1.0, 3.4, 5.8)):
        g.capsule((x, 6.2, 19.4), (x + (0.5 if i % 2 else -0.5), 6.9, 16.0 + (i % 3) * 0.7), 1.4, 0.5, hair_colour, jitter=0.05)
    # small low ponytail, offset so it does not split the silhouette in the middle
    g.capsule((1.2, 7.4, 20.2), (1.6, 8.6, 15.6), 1.5, 0.7, hair_colour, jitter=0.05)
    g.cylinder((1.3, 7.7, 19.4), 1.4, 0.45, LEATHER)

    # ------------------------------------------------------------------ face (front = -y)
    g.paint_face([(x, 16) for x in range(-5, 5)], SKIN_SH)
    for ex, mirror in ((-4, False), (2, True)):
        outer, inner = (ex, ex + 1) if not mirror else (ex + 1, ex)
        g.paint_face([(outer, 22), (inner, 22)], EYE_LID)
        g.paint_face([(outer, 21)], SPARK)
        g.paint_face([(inner, 21)], PUPIL)
        g.paint_face([(outer, 20)], IRIS)
        g.paint_face([(inner, 20)], PUPIL)
        g.paint_face([(outer, 19)], IRIS_HI)
        g.paint_face([(inner, 19)], IRIS)
    # brows: determined, inner end lower, protruding
    g.paint_face([(-5, 24), (-4, 24)], HAIR_DK, protrude=1)
    g.paint_face([(-3, 23)], HAIR_DK, protrude=1)
    g.paint_face([(4, 24), (3, 24)], HAIR_DK, protrude=1)
    g.paint_face([(2, 23)], HAIR_DK, protrude=1)
    # tiny nose shade, smiling mouth, cheeks
    g.paint_face([(-1, 19), (0, 19)], "EDB590")
    g.paint_face([(-1, 17), (0, 17)], "A64B3E")
    g.paint_face([(-2, 18), (1, 18)], "C8806A")
    g.paint_face([(-5, 18), (4, 18)], BLUSH)

    # ------------------------------------------------------------------ longer legs
    g.stretch_z(5, 2)

    # ------------------------------------------------------------------ sword (after stretch: +2 z)
    hand = ha_r + np.array((-0.2, -0.3, 2.3))
    d = np.array((-0.05, 0.55, 0.83))
    d = d / np.linalg.norm(d)
    R = av.frame(d, (1, 0, 0))
    X = R[:, 0]
    g.capsule(hand - d * 1.9, hand + d * 1.9, 0.75, 0.75, LEATHER_DK)
    g.ellipsoid(hand - d * 2.6, (1.1, 1.1, 1.1), GOLD)
    guard_c = hand + d * 2.4
    g.capsule(guard_c - X * 2.5, guard_c + X * 2.5, 0.85, 0.85, GOLD)
    g.voxel_set([guard_c - X * 2.6 + d, guard_c + X * 2.4 + d], GOLD)
    blade_c = hand + d * 10.0
    g.rbox(blade_c, (1.4, 0.55, 7.0), 0.3, STEEL, rot=R, jitter=0.015)
    g.paint(m_rbox(blade_c, (0.45, 0.9, 6.4), 0.2, rot=R), STEEL_DK)
    g.capsule(hand + d * 16.8, hand + d * 19.2, 1.35, 0.3, STEEL)
    return g


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    g = build()
    obj = av.to_object(g, "AD_Hero")
    tris, mats = av.tri_stats([obj])
    print(f"AD_HERO voxels={g.count()} tris={tris} materials={mats}")
    if "--fbx" in args:
        av.export_fbx(args["--fbx"], [obj])
    if "--renders" in args:
        av.render_views(obj, args["--renders"], "hero", face_z=1.52, face_dist=3.4)
    if "--blend" in args:
        os.makedirs(os.path.dirname(os.path.abspath(args["--blend"])), exist_ok=True)
        import bpy
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["--blend"]))


if __name__ == "__main__":
    main()

"""Art Direction v2: elf and orc looks of the hero, on the SAME rig and part layout as AD_HeroAnim.

The human hero (artdir_hero2.build(), split into 17 rigid parts by artdir_hero_anim) stays exactly as it
is: Unity keeps the meshes of AD_HeroAnim.fbx for it. This script builds the elf and orc bodies with the
same voxel pipeline, splits them with artdir_hero_anim.split() and parents them to the same armature
(same bone names, pivots and parents), so every part object has the same name and the same placement
under its bone as in AD_HeroAnim.fbx. Unity swaps MeshFilter.sharedMesh per part
(Voxelheim.Player.HeroAppearance race looks): animations, weapon socket (Hand.R), cape bones and
equipment display stay shared.

Looks (Docs/STORY_AND_CONTENT.md): elf - pale skin, long pointed ears, long silver-blond hair, green
tunic and cape, lighter armour (silver breastplate only, leather bracers); orc - green skin, lower
tusks, heavy brow and square jaw, black topknot / mohawk on a shaved head, red-brown leather, darker
steel, broader shoulders, chest and limbs. Proportions change only inside the bone pivots
(artdir_hero_anim.PIVOTS) and inside the split volumes (knee/elbow balls, glove box, shield disc,
cape band), so each voxel still lands on the right bone.

The meshes are what Unity uses: the FBX holds the rig in its rest pose and no clips.

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_hero_races.py -- \
      [--races elf,orc] [--fbx-dir Assets/_Project/ArtDirection/Models/Rigged] \
      [--blend-dir Art/Source/Blender/ArtDirection] [--renders <dir outside the repo>]
Outputs: <fbx-dir>/AD_HeroRace_<Race>.fbx, <blend-dir>/AD_HeroRace_<Race>.blend,
<renders>/races_*.png (line-up, gameplay-distance view, faces).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import artdir_hero2 as h2  # noqa: E402
import artdir_hero_anim as ha  # noqa: E402
import artdir_rig as ar  # noqa: E402
import artdir_voxel as av  # noqa: E402
from artdir_voxel import m_and, m_ellipsoid, m_fn, m_local, m_not, m_or, m_rbox  # noqa: E402

V = h2.V
HUMAN_BUILD = h2.build   # the untouched human grid (build_model() patches h2.build while it runs)
HEAD, TORSO, PELVIS, ARM_L, ARM_R, LEG_L, LEG_R = h2.HEAD, h2.TORSO, h2.PELVIS, h2.ARM_L, h2.ARM_R, h2.LEG_L, h2.LEG_R

# Palettes (sRGB). Keys follow artdir_hero2's colour names.
LOOKS = {
    "elf": dict(
        SKIN="F3DFCB", SKIN_SH="DDBEA4", SKIN_LT="FBEEE2",
        HAIR="E2D7A8", HAIR_HI="F8F2D6", HAIR_DK="B4A372",
        EYE_LID="3A3020", EYE_WHITE="F2EFE6", IRIS="3F8F4F", IRIS_DK="245530", MOUTH="A0605A", LIP="D9A796",
        TUNIC="3C7A3A", TUNIC_DK="2C5C2B", TRIM="E2CF86",
        STEEL="CFD7DC", STEEL_HI="F0F4F6", STEEL_DK="98A4AC",
        LEATHER="8F6B43", LEATHER_DK="5F4529", PANTS="56604A",
        CAPE="2F6A35", CAPE_DK="1F4A24", WOOD="C29A64", GOLD="E8D48A", GEM="5FD08A",
    ),
    "orc": dict(
        SKIN="7FA449", SKIN_SH="5E7F33", SKIN_LT="9CBE62",
        HAIR="1E1B1B", HAIR_HI="3B3535", HAIR_DK="0F0D0D",
        EYE_LID="1C1A10", EYE_WHITE="E9DFB4", IRIS="D9A322", IRIS_DK="6A3A0E", MOUTH="3E2A1E", LIP="5F7A30",
        TUNIC="8A452A", TUNIC_DK="66301C", TRIM="B98A4E",
        STEEL="6F777F", STEEL_HI="959CA3", STEEL_DK="474D54",
        LEATHER="6B3B1F", LEATHER_DK="3F2313", PANTS="4A3B2F",
        CAPE="6E2A1C", CAPE_DK="4A1A10", WOOD="5E3A20", GOLD="B98A4E", TUSK="F0E8CC", BONE="E4D8B4",
    ),
}

# Shape parameters. The human values are the ones of artdir_hero2.build().
SHAPES = {
    "elf": dict(torso_half_x=4.4, leg_r=1.9, arm_r=1.5, pauldron=(2.4, 3.0, 1.8), plate_scale=0.8),
    "orc": dict(torso_half_x=5.3, leg_r=2.2, arm_r=1.85, pauldron=(3.5, 4.0, 2.7), plate_scale=1.1),
}


def hair_colour_fn(c):
    def fn(x, y, z):
        t = np.clip((z - 21.0) / 14.0, 0, 1)
        base = av.mix(c["HAIR_DK"], c["HAIR"], t)
        streak = ((np.floor(x * 0.6 + z * 0.15) % 3) == 0)
        return np.where(streak[..., None], base * 0.45 + av.hex_rgb(c["HAIR_HI"]) * 0.55, base)
    return fn


# ----------------------------------------------------------------------------- body (shared layout)

def body(g, c, s):
    """Legs, pelvis, torso, cape, arms and shield: artdir_hero2.build() with race colours and widths.
    Shapes that the part split reads (shield disc and boss, cape band, glove box) keep their volumes."""
    orc = s is SHAPES["orc"]
    elf = s is SHAPES["elf"]
    # ------------------------------------------------------------------ legs
    for sg, part in ((1, LEG_L), (-1, LEG_R)):
        g.part = part
        x = 2.5 * sg
        r = s["leg_r"]
        g.capsule((x, 0.3, 13.2), (x, 0.1, 4.0), r, r - 0.15, c["PANTS"], jitter=0.03)
        g.ellipsoid((x, -1.6, 8.2), (1.4, 1.0, 1.3), c["LEATHER"] if elf else c["STEEL_DK"])   # knee cop
        cuff = 2.6 if orc else 2.4
        g.rbox((x, 0.2, 3.9), (cuff, cuff, 0.7), 0.6, c["LEATHER"], jitter=0.03)
        if elf:  # tall soft boot: shaft up the shin
            g.capsule((x, 0.2, 7.0), (x, 0.2, 4.2), r + 0.25, r + 0.2, c["LEATHER_DK"], jitter=0.03)
            g.rbox((x, 0.2, 7.3), (r + 0.4, r + 0.4, 0.45), 0.3, c["TRIM"])
        g.rbox((x, -0.5, 1.7), (2.2 if not orc else 2.45, 3.0, 1.7), 1.0, c["LEATHER_DK"], jitter=0.03)
        g.rbox((x, -0.5, 0.5), (2.3 if not orc else 2.55, 3.1, 0.5), 0.3, "3A2414")

    # ------------------------------------------------------------------ pelvis
    g.part = PELVIS
    hx = 5.0 if not orc else 5.6
    g.rbox((0, 0.5, 12.8), (hx, 3.6, 1.3), 1.0, c["TUNIC"], jitter=0.03)
    g.paint(m_and(m_rbox((0, 0.5, 12.8), (hx + 0.1, 3.7, 1.4), 1.0), m_fn(lambda x, y, z: z < 12.0)), c["TRIM"])
    if orc:  # leather straps hanging over the skirt
        for x0 in (-3.6, -1.2, 1.2, 3.6):
            g.rbox((x0, -3.1, 12.2), (0.9, 0.5, 1.9), 0.3, c["LEATHER"], jitter=0.03)
    g.rbox((0, 0.5, 14.2), (hx + 0.1, 3.8, 0.85), 0.6, c["LEATHER_DK"], jitter=0.02)
    g.paint_face([(-1, 13), (0, 13), (-1, 14), (0, 14)], c["GOLD"])
    if orc:
        g.paint_face([(-2, 13), (1, 13), (-2, 14), (1, 14)], c["STEEL_DK"], protrude=1)
    g.rbox((4.4 if not orc else 5.0, -1.8, 13.0), (1.2, 1.2, 1.3), 0.5, c["LEATHER"], jitter=0.03)

    # ------------------------------------------------------------------ torso (y stays < 4.15: cape band)
    g.part = TORSO
    tx = s["torso_half_x"]
    g.rbox((0, 0.5 if not orc else 0.3, 18.2), (tx, 3.3 if not orc else 3.5, 3.4), 1.4, c["TUNIC"], jitter=0.03)
    if elf:
        # light silver breastplate on the upper chest only, leaf trim down the tunic
        plate = m_and(m_rbox((0, 0.2, 19.4), (3.6, 3.3, 1.9), 1.3), m_fn(lambda x, y, z: y < 0.6))
        g.add(plate, c["STEEL"], jitter=0.02)
        g.paint(m_and(plate, m_fn(lambda x, y, z: (np.abs(x) < 0.9) & (y < -2.0))), c["STEEL_HI"])
        g.paint(m_and(plate, m_fn(lambda x, y, z: z < 18.0)), c["TRIM"])
        g.paint_face([(-1, 16), (0, 16), (-1, 15), (0, 15)], c["TRIM"])
        g.paint_face([(-1, 20), (0, 20)], c["GEM"], protrude=1)
        g.cylinder((0, 0.4, 21.5), 2.7, 0.6, c["TUNIC_DK"])                                  # high collar
    else:
        # orc: broad dark-steel chest plate over red-brown leather, riveted, leather harness strap
        plate = m_and(m_rbox((0, 0.0, 18.8), (tx + 0.4, 3.6, 2.9), 1.5), m_fn(lambda x, y, z: y < 1.0))
        g.add(plate, c["STEEL"], jitter=0.025)
        g.paint(m_and(plate, m_fn(lambda x, y, z: (z < 17.4) & (np.floor(z) % 2 == 0))), c["STEEL_DK"])
        g.paint(m_and(plate, m_fn(lambda x, y, z: (np.abs(x - z * 0.55 + 9.6) < 0.9) & (y < 0.0))), c["LEATHER"])
        for x in (-4, -2, 1, 3):
            g.paint_face([(x, 20)], c["STEEL_HI"], protrude=1)
        g.cylinder((0, 0.4, 21.5), 3.3, 0.8, c["STEEL_DK"])                                  # gorget

    # cape (same band as the human: the split turns y > 4.15 into the cape bones)
    def cape(x, y, z):
        t = np.clip((21.0 - z) / 11.5, 0, 1)
        half_w = 4.8 + 1.8 * t
        y0 = 3.8 + 1.7 * t + 0.4 * np.sin(x * 0.9)
        notch = (z < 10.6) & ((np.floor(x + 20) % 3) == 0)
        return (np.abs(x) <= half_w) & (y >= y0) & (y <= y0 + 1.2) & (z >= 9.6) & (z <= 21.0) & ~notch

    g.add(m_fn(cape, (-8, 3, 9), (8, 7.5, 21.5)), c["CAPE"], jitter=0.035)
    g.paint(m_fn(lambda x, y, z: (z > 19.0) & (y > 3), (-8, 3, 19), (8, 7.5, 21.5)), c["CAPE_DK"])
    if elf:  # leaf-cut hem
        g.paint(m_fn(lambda x, y, z: (z < 11.4) & (y > 3), (-8, 3, 9), (8, 7.5, 12)), c["TRIM"])
    else:    # fur mantle on the shoulders
        g.paint(m_fn(lambda x, y, z: (z < 11.4) & (y > 3), (-8, 3, 9), (8, 7.5, 12)), c["CAPE_DK"])
    g.rbox((0, 2.6, 21.0), (5.0 if not orc else 5.6, 1.5, 0.8), 0.6, c["CAPE"] if not orc else "5A4636", jitter=0.03)

    # ------------------------------------------------------------------ arms (hanging, rest pose)
    for sg, part in ((1, ARM_L), (-1, ARM_R)):
        g.part = part
        sh = np.array((6.6 * sg, 0.4, 20.0))
        el = np.array((7.4 * sg, 0.6, 15.6))
        wr = np.array((7.7 * sg, -0.8, 12.2))
        ra = s["arm_r"]
        if orc:
            g.capsule(sh, el, ra, ra - 0.1, c["SKIN"], jitter=0.03)                           # bare upper arm
            g.paint(av.m_capsule(sh + (el - sh) * 0.55, sh + (el - sh) * 0.7, ra + 0.1), c["LEATHER"])
        else:
            g.capsule(sh, el, ra, ra - 0.1, c["TUNIC"], jitter=0.03)
        g.capsule(el, wr, ra + 0.1, ra, c["LEATHER"] if elf else c["STEEL_DK"], jitter=0.02)    # bracer
        g.paint(av.m_capsule(el + (wr - el) * 0.7, wr, ra + 0.2), c["GOLD"] if not orc else c["LEATHER_DK"])
        g.rbox((7.8 * sg, -1.1, 11.2), (1.4, 1.4, 1.4), 0.6, c["LEATHER"] if not orc else c["SKIN"], jitter=0.03)
        px, py, pz = s["pauldron"]
        g.ellipsoid((6.2 * sg, 0.4, 20.4 if not orc else 20.7), (px, py, pz), c["STEEL"], jitter=0.02)
        g.ellipsoid((6.7 * sg, 0.4, 19.0), (px - 0.3, py - 0.3, pz * 0.65), c["STEEL_DK"], jitter=0.02)
        g.paint(m_and(m_ellipsoid((6.2 * sg, 0.4, 20.4), (px + 0.1, py + 0.1, pz + 0.1)),
                      m_fn(lambda x, y, z: (z > 19.4) & (z < 20.2))), c["GOLD"])
        if orc:  # bone spikes on the pauldrons
            for dy in (-1.6, 1.4):
                g.capsule((6.8 * sg, 0.4 + dy, 22.4), (7.9 * sg, 0.6 + dy, 24.6), 0.9, 0.35, c["BONE"])

    # shield on the left forearm (same disc and boss volumes as the human: the split relies on them)
    g.part = ARM_L
    sc = np.array((10.3, -0.6, 13.4))
    srot = (0, 90, -42)
    rad = 6.0
    disc = (rad, rad, 1.0)
    g.add(m_local(sc, srot, lambda lx, ly, lz: (np.sqrt(lx * lx + ly * ly) <= rad) & (np.abs(lz) <= 0.8),
                  (rad, rad, 0.8)), c["WOOD"], jitter=0.04)
    if elf:
        g.paint(m_local(sc, srot, lambda lx, ly, lz: np.abs(lx) + np.abs(ly) * 0.55 < 3.6, disc), c["TUNIC"], jitter=0.03)
        g.paint(m_local(sc, srot, lambda lx, ly, lz: np.abs(ly) < 0.6, disc), c["TRIM"])
        g.paint(m_local(sc, srot, lambda lx, ly, lz: np.sqrt(lx * lx + ly * ly) > rad - 0.9, disc), c["STEEL"])
    else:
        g.paint(m_local(sc, srot, lambda lx, ly, lz: (np.floor(ly + 10) % 3) == 0, disc), "4A2C16", jitter=0.03)
        g.paint(m_local(sc, srot, lambda lx, ly, lz: (np.abs(lx - ly) < 0.7) | (np.abs(lx + ly) < 0.7), disc), c["CAPE"])
        g.paint(m_local(sc, srot, lambda lx, ly, lz: np.sqrt(lx * lx + ly * ly) > rad - 1.0, disc), c["STEEL_DK"])
    boss = sc + np.array((math.cos(math.radians(-42)), math.sin(math.radians(-42)), 0)) * 0.9
    g.ellipsoid(boss, (1.5, 1.5, 1.5), c["GOLD"] if elf else c["STEEL"])


# ----------------------------------------------------------------------------- heads

def head_base(g, c, square_jaw=False):
    hc = h2.HEAD_C
    g.cylinder((0, 0.3, 22.6), 2.3 if not square_jaw else 2.9, 1.0, c["SKIN"])                  # neck
    g.rbox(hc, (6.0, 5.3, 5.8), 2.0 if not square_jaw else 1.4, c["SKIN"], jitter=0.015)
    if not square_jaw:
        g.sub(m_fn(lambda x, y, z: (z < 25.6) & (np.abs(x) > 3.6 + (z - 22.6) * 0.75) & (y < 2.5),
                   (-7, -7, 22), (7, 3, 26)))


def eyes(g, c, rows=(27, 28)):
    for outer, inner in ((-4, -3), (3, 2)):
        g.paint_face([(outer, rows[0])], c["EYE_WHITE"])
        g.paint_face([(inner, rows[0])], c["IRIS"])
        g.paint_face([(outer, rows[1])], c["EYE_LID"])
        g.paint_face([(inner, rows[1])], c["IRIS_DK"])


def elf_head(g, c):
    g.part = HEAD
    hc = h2.HEAD_C
    head_base(g, c)
    hair = hair_colour_fn(c)
    # long straight hair, parted in the middle: cap, crown, a back curtain down to the shoulder blades
    face_window = m_fn(lambda x, y, z: (y < -2.2) & (z < 32.2) & (np.abs(x) < 5.6))
    cap = m_and(m_rbox(hc, (6.8, 6.0, 6.3), 2.6), m_fn(lambda x, y, z: z > hc[2] + 1.9))
    top = m_ellipsoid((0, 0.8, 31.6), (7.1, 6.8, 4.6))
    back = m_or(m_rbox((0, 3.3, 28.6), (6.7, 3.0, 4.6), 2.0), m_rbox((0, 4.9, 22.6), (6.3, 1.3, 3.2), 1.0))
    sides = m_or(m_rbox((-5.8, -0.4, 27.2), (1.3, 4.2, 4.6), 0.8), m_rbox((5.8, -0.4, 27.2), (1.3, 4.2, 4.6), 0.8))
    g.add(m_and(m_or(cap, top, back, sides), m_not(face_window), m_fn(lambda x, y, z: z > 19.8)), hair, jitter=0.04)
    # tapering tail of the back curtain, tips in steps
    for i, x in enumerate((-5.0, -3.0, -1.0, 1.0, 3.0, 5.0)):
        g.capsule((x, 5.2, 21.5), (x * 0.9, 5.8, 19.3 - (i % 2) * 0.8), 1.3, 0.6, hair, jitter=0.04)
    # front locks falling past the cheeks (in front of the ears)
    for sg in (-1, 1):
        g.capsule((5.6 * sg, -3.4, 31.6), (5.9 * sg, -3.9, 23.6), 1.2, 0.7, hair, jitter=0.04)
    # middle parting and a fine silver circlet with a green gem
    g.paint(m_fn(lambda x, y, z: (np.abs(x) < 0.6) & (z > 33.5) & (y < 2.0), (-1, -8, 33), (1, 3, 38)), c["HAIR_DK"])
    g.add(m_and(m_rbox(hc + np.array((0, -0.3, 2.6)), (6.4, 5.7, 0.45), 0.4),
                m_fn(lambda x, y, z: y < -2.6)), c["STEEL_HI"])
    g.voxel_set([(-0.5, -6.0, 31.1), (0.5, -6.0, 31.1)], c["GEM"])
    # long pointed ears sweeping back and up, through the hair
    for sg in (-1, 1):
        g.capsule((6.0 * sg, 0.2, 26.8), (11.4 * sg, 2.4, 31.8), 1.25, 0.35, c["SKIN"])
        g.capsule((6.6 * sg, 0.0, 27.0), (9.6 * sg, 1.4, 29.8), 0.55, 0.3, c["SKIN_SH"], mode="paint")
    # face: green eyes, thin raised brows, fine nose, small mouth
    eyes(g, c)
    g.paint_face([(-4, 30), (-3, 30), (2, 30), (3, 30)], c["HAIR_DK"])
    g.paint_face([(-1, 27), (0, 27)], c["SKIN_LT"])
    g.paint_face([(-1, 26), (0, 26)], c["SKIN"], protrude=1)
    g.paint_face([(-1, 25), (0, 25)], c["SKIN_SH"])
    g.paint_face([(-5, 26), (4, 26)], c["SKIN_SH"])
    g.paint_face([(-1, 24), (0, 24)], c["MOUTH"])


def orc_head(g, c):
    g.part = HEAD
    hc = h2.HEAD_C
    head_base(g, c, square_jaw=True)
    # wide lower jaw pushed forward (underbite) and heavy cheekbones
    g.rbox((0, -1.2, 23.9), (5.6, 4.6, 1.7), 1.0, c["SKIN"], jitter=0.015)
    g.rbox((0, -0.2, 31.6), (5.8, 5.0, 2.4), 2.0, c["SKIN_SH"], mode="paint")              # shaved scalp shade
    # heavy brow ridge across the whole face
    g.rbox((0, -5.7, 29.9), (5.6, 0.8, 0.9), 0.4, c["SKIN_SH"], jitter=0.02)
    # black mohawk running into a topknot tied with leather
    hair = hair_colour_fn(c)
    g.add(m_fn(lambda x, y, z: (np.abs(x) < 1.6) & ((y - 0.6) ** 2 / 6.6 ** 2 + (z - 29.0) ** 2 / 9.4 ** 2 <= 1.0) & (z > 32.0),
               (-2, -8, 31), (2, 8, 39)), hair, jitter=0.05)
    g.capsule((0, 1.8, 36.8), (0, 3.0, 39.2), 2.0, 1.3, hair, jitter=0.05)                    # topknot
    g.cylinder((0, 1.9, 37.2), 2.0, 0.7, c["LEATHER"])                                         # tie
    g.capsule((0, 3.4, 38.8), (0, 6.4, 33.4), 1.2, 0.5, hair, jitter=0.05)                    # tail
    # short pointed ears
    for sg in (-1, 1):
        g.capsule((6.0 * sg, 0.4, 27.2), (8.4 * sg, 1.6, 29.2), 1.2, 0.45, c["SKIN"])
        g.voxel_set([(6.6 * sg, 0.0, 27.4)], c["SKIN_SH"], mode="paint")
    # eyes under the brow, amber; no white above
    eyes(g, c)
    g.paint_face([(-4, 29), (-3, 29), (-2, 29), (1, 29), (2, 29), (3, 29)], c["HAIR_DK"])
    # broad flat nose
    g.paint_face([(-2, 26), (-1, 26), (0, 26), (1, 26)], c["SKIN_SH"], protrude=1)
    g.paint_face([(-1, 27), (0, 27)], c["SKIN_LT"])
    # mouth line and lower tusks pointing up past the upper lip
    g.paint_face([(-3, 24), (-2, 24), (-1, 24), (0, 24), (1, 24), (2, 24)], c["MOUTH"])
    for sg in (-1, 1):
        x0 = 2 if sg > 0 else -3
        g.box((x0, -7, 23), (x0, -7, 25), c["TUSK"])                                             # 1 x 1 x 3 voxels (inclusive)
    # war paint: a dark stripe under each eye
    g.paint_face([(-5, 26), (-4, 26), (3, 26), (4, 26)], c["SKIN_SH"])


def build_race(race):
    if race == "human":
        return HUMAN_BUILD()
    c, s = LOOKS[race], SHAPES[race]
    g = av.Grid((-18, -13, 0), (18, 13, 41), V, seed=21)
    body(g, c, s)
    (elf_head if race == "elf" else orc_head)(g, c)
    return g


# ----------------------------------------------------------------------------- model + export

def build_model(race):
    """artdir_hero_anim.build_model() with this race's grid: same split, rig, part names and placement."""
    original = h2.build
    h2.build = lambda: build_race(race)
    try:
        rig, parts, _skel, g = ha.build_model()
    finally:
        h2.build = original
    suffix = race.capitalize()
    rig.name = "HeroRig"
    rig.data.name = "HeroRig"
    return rig, parts, g, suffix


def export_rest(path, rig, parts):
    """Rig + parts at rest, no takes (Unity reads only the meshes)."""
    path = os.path.abspath(path)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in [rig] + parts:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE", "MESH", "EMPTY"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=False,
        mesh_smooth_type="FACE", colors_type="SRGB", use_mesh_modifiers=True,
        add_leaf_bones=False, primary_bone_axis="Y", secondary_bone_axis="X",
        bake_anim=False, path_mode="AUTO")
    return path


# ----------------------------------------------------------------------------- review renders

def joined_copy(parts, name, offset):
    copies = []
    for p in parts:
        cp = p.copy()
        cp.data = p.data.copy()
        bpy.context.scene.collection.objects.link(cp)
        cp.parent = None
        cp.matrix_world = p.matrix_world.copy()
        copies.append(cp)
    bpy.ops.object.select_all(action="DESELECT")
    for cp in copies:
        cp.select_set(True)
    bpy.context.view_layer.objects.active = copies[0]
    bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    obj.location = offset
    return obj


def render_lineup(models, out):
    """models: list of (race, joined object at the origin). Line-up, gameplay-camera view and faces."""
    for o in list(bpy.data.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o)
    sun = av.setup_render(res=(1500, 1000), samples=32)
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    ground = bpy.context.active_object
    gm = bpy.data.materials.new("AD_Ground")
    gm.use_nodes = True
    b = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (0.26, 0.42, 0.14, 1)
    b.inputs["Roughness"].default_value = 1.0
    ground.data.materials.append(gm)
    spacing = 1.45
    scale = {"human": 1.0, "elf": 1.03, "orc": 1.06}   # same as the Unity race looks
    for i, (race, obj) in enumerate(models):
        obj.location = ((i - (len(models) - 1) / 2) * spacing, 0, 0)    # human, elf, orc from the left (front view)
        obj.scale = (scale[race],) * 3
    views = {
        "front": ((0, -7.4, 1.3), (0, 0, 0.95), 50),
        "threequarter": ((-4.6, -5.6, 1.9), (0, 0, 0.9), 50),
        "back": ((0, 7.4, 1.3), (0, 0, 0.95), 50),
        # gameplay camera behind the heroes: ArtPlayableBuilder distance 6.3 m, pivot 1.85 m, pitch 22 deg, FOV 60
        "gameplay": ((0, 6.3 * math.cos(math.radians(22)), 1.85 + 6.3 * math.sin(math.radians(22))), (0, 0, 1.85 - 0.9), 30),
        "gameplay_front": ((0, -6.3 * math.cos(math.radians(22)), 1.85 + 6.3 * math.sin(math.radians(22))), (0, 0, 1.85 - 0.9), 30),
    }
    for name, (loc, target, lens) in views.items():
        cam = av.camera_look(f"cam_{name}", loc, target, lens=lens)
        if name.startswith("gameplay"):
            cam.data.sensor_fit = "VERTICAL"
            cam.data.angle = math.radians(60)
        av.key_from(sun, loc)
        av.render_to(cam, os.path.join(out, f"races_{name}.png"))
    bpy.context.scene.render.resolution_x, bpy.context.scene.render.resolution_y = 900, 900
    for race, obj in models:
        x = obj.location.x
        head_z = h2.HEAD_C[2] * V * scale[race]
        cam = av.camera_look(f"cam_face_{race}", (x + 0.9, -2.7, head_z + 0.25), (x, 0, head_z), lens=80)
        av.key_from(sun, (x + 0.9, -2.7, head_z))
        av.render_to(cam, os.path.join(out, f"races_face_{race}.png"))
        cam = av.camera_look(f"cam_side_{race}", (x - 3.0, -0.4, 1.1), (x, 0, 0.9), lens=60)
        av.key_from(sun, (x - 3.0, -0.4, 1.1))
        av.render_to(cam, os.path.join(out, f"races_side_{race}.png"))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    races = args.get("--races", "elf,orc").split(",")
    fbx_dir, blend_dir, renders = args.get("--fbx-dir"), args.get("--blend-dir"), args.get("--renders")
    for race in races:
        av.reset()
        rig, parts, g, suffix = build_model(race)
        tris, mats = av.tri_stats(parts)
        lo, hi = ar.world_bounds(parts)
        names = sorted(p.name for p in parts)
        print(f"AD_HERO_RACE race={race} voxels={g.count()} parts={len(parts)} tris={tris} materials={mats} "
              f"height_m={hi[2]:.3f} width_m={hi[0] - lo[0]:.3f} names={names}")
        if fbx_dir:
            print("AD_HERO_RACE fbx", export_rest(os.path.join(fbx_dir, f"AD_HeroRace_{suffix}.fbx"), rig, parts))
        if blend_dir:
            path = os.path.abspath(os.path.join(blend_dir, f"AD_HeroRace_{suffix}.blend"))
            os.makedirs(os.path.dirname(path), exist_ok=True)
            bpy.ops.wm.save_as_mainfile(filepath=path)
            print("AD_HERO_RACE blend", path)
    if renders:
        av.reset()
        models = []
        for race in ["human"] + races:
            rig, parts, _g, _suffix = build_model(race)
            models.append((race, joined_copy(parts, f"lineup_{race}", (0, 0, 0))))
            for o in parts + [rig]:
                data = o.data
                bpy.data.objects.remove(o)
                if isinstance(data, bpy.types.Mesh):
                    bpy.data.meshes.remove(data)
                else:
                    bpy.data.armatures.remove(data)
        render_lineup(models, renders)


if __name__ == "__main__":
    main()

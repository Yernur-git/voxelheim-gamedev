"""Art Direction v1 sample: goblin raider (original design), voxel 1/16 m.

Silhouette keys: very long horizontal ears, hunched back with a fur mantle, hooked nose,
underbite with tusks, top-knot, long arms, raised spiked club.

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_goblin.py -- \
      [--fbx Assets/_Project/ArtDirection/Models/AD_Goblin.fbx] [--blend Art/Source/Blender/ArtDirection/AD_Goblin.blend] \
      [--renders Art/Review/ArtDirection_v1]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np  # noqa: E402

import artdir_voxel as av  # noqa: E402
from artdir_voxel import m_and, m_ellipsoid, m_fn, m_local, m_rbox  # noqa: E402

V = 1.0 / 16.0

GOB = "74A038"
GOB_DK = "4E7324"
GOB_LT = "9DC24F"
EAR_IN = "C98A6E"
EYE_Y = "F7D43A"
PUPIL = "A81E16"
MOUTH = "3A1A16"
BONE = "EDE2C2"
BONE_DK = "BFB08A"
HAIR = "26262E"
LEATHER = "6E4A2A"
LEATHER_DK = "4A3018"
CLOTH = "8E3B2A"
FUR = "8C7A62"
FUR_DK = "5E5040"
ROPE = "B99D66"
IRON = "6F6E6C"
IRON_RUST = "8E5A34"
WOOD = "946038"
CLAW = "3A3328"


def skin(x, y, z):
    """Goblin skin: lighter on top, darker underneath, a few blotches."""
    t = np.clip((z - 2.0) / 20.0, 0, 1)
    base = av.mix(GOB_DK, GOB, 0.35 + 0.65 * t)
    blotch = (np.sin(x * 1.7 + z * 0.9) * np.sin(y * 1.3 - z * 1.1)) > 0.82
    return np.where(blotch[..., None], av.hex_rgb(GOB_DK), base)


def build():
    g = av.Grid((-19, -13, 0), (19, 11, 34), V, seed=11)

    # ------------------------------------------------------------------ feet and legs
    for s in (-1, 1):
        g.rbox((2.9 * s, -1.0, 1.0), (1.9, 2.9, 1.0), 0.8, skin, jitter=0.04)
        for tx in (-1.0, 0.4, 1.6):
            g.voxel_set([(2.9 * s + tx * s, -4.0, 0.4)], CLAW)
        g.capsule((2.7 * s, 0.6, 6.0), (3.0 * s, -0.2, 1.8), 1.55, 1.45, skin, jitter=0.04)
        # leg wraps
        g.paint(m_and(m_fn(lambda x, y, z: (z > 2.2) & (z < 4.6) & (np.floor(z * 2) % 2 == 0)),
                      m_rbox((3.0 * s, 0.2, 3.4), (2.0, 2.0, 1.6), 0.5)), LEATHER)

    # ------------------------------------------------------------------ hips: shorts + flap
    g.rbox((0, 0.6, 6.4), (4.1, 3.1, 1.4), 1.0, LEATHER_DK, jitter=0.04)
    g.box((-2, -3, 2), (1, -3, 6), CLOTH, jitter=0.05)
    g.voxel_set([(-2, -3, 2), (1, -3, 2)], None, mode="sub")
    g.box((-1, 4, 3), (0, 4, 6), CLOTH, jitter=0.05)

    # ------------------------------------------------------------------ hunched torso
    g.ellipsoid((0, 1.0, 9.8), (4.4, 3.7, 3.8), skin, jitter=0.04)
    g.ellipsoid((0, 2.4, 11.2), (4.2, 3.4, 3.2), skin, jitter=0.04)  # hump
    vest = m_and(m_ellipsoid((0, 1.4, 10.4), (4.7, 4.2, 4.0)), m_fn(lambda x, y, z: ~((y < -1.0) & (np.abs(x) < 2.2) & (z < 11.5))))
    g.paint(vest, LEATHER, jitter=0.05)
    g.add(m_and(m_ellipsoid((0, 1.4, 10.4), (4.8, 4.3, 4.1)), m_fn(lambda x, y, z: (z > 8) & (z < 12.5) & ~((y < -1.0) & (np.abs(x) < 2.2)))), LEATHER, jitter=0.05)
    g.paint(m_fn(lambda x, y, z: (np.abs(x) > 2.0) & (np.abs(x) < 2.8) & (y < -1.0), (-4, -6, 8), (4, 0, 12.5)), LEATHER_DK)
    # rope belt with a small skull
    g.add(m_and(m_ellipsoid((0, 0.8, 7.8), (4.7, 3.9, 6.0)), m_fn(lambda x, y, z: (z > 7.2) & (z < 8.4))), ROPE, jitter=0.06)
    g.rbox((-0.5, -3.9, 7.8), (0.9, 0.5, 0.8), 0.3, BONE)
    g.voxel_set([(-1.0, -4.4, 8.0), (0.0, -4.4, 8.0)], LEATHER_DK, mode="paint")
    # satchel on the back
    g.rbox((1.6, 5.4, 9.4), (2.0, 1.2, 1.8), 0.6, LEATHER, jitter=0.05)
    g.paint(m_fn(lambda x, y, z: (z > 10.4), (-1, 4, 8), (4, 7, 12)), LEATHER_DK)

    # ------------------------------------------------------------------ fur mantle
    mantle = m_and(m_ellipsoid((0, 1.4, 12.6), (6.0, 5.2, 2.2)), m_fn(lambda x, y, z: ~((np.abs(x) < 2.6) & (y < -1.5))))
    g.add(mantle, lambda x, y, z: av.mix(FUR_DK, FUR, np.clip((z - 11.0) / 3.0, 0, 1)), jitter=0.12)
    for i, a in enumerate(np.linspace(0, 2 * math.pi, 16, endpoint=False)):
        px, py = 5.6 * math.cos(a), 1.4 + 4.8 * math.sin(a)
        if py < -1.0 and abs(px) < 3:
            continue
        g.capsule((px, py, 11.6), (px * 1.05, py * 1.05 + 0.2, 10.0 - (i % 3) * 0.6), 0.9, 0.4, FUR_DK, jitter=0.1)

    # spiked pauldron on the left shoulder (+x)
    g.ellipsoid((5.4, 1.0, 13.0), (2.6, 3.0, 1.9), IRON, jitter=0.05)
    g.paint(m_ellipsoid((5.4, 1.0, 13.0), (2.7, 3.1, 2.0)), lambda x, y, z: np.where(((np.floor(x) + np.floor(y)) % 4 == 0)[..., None], av.hex_rgb(IRON_RUST), av.hex_rgb(IRON)))
    for a, b in (((5.6, 0.0, 14.4), (7.6, -0.4, 17.2)), ((6.6, 2.4, 14.0), (8.8, 3.2, 16.0))):
        g.capsule(a, b, 0.9, 0.2, BONE)

    # ------------------------------------------------------------------ arms
    # right arm (-x) raises the club
    sh_r, el_r, ha_r = np.array((-4.8, 1.0, 11.8)), np.array((-7.4, -0.2, 9.4)), np.array((-7.8, -2.6, 11.6))
    g.capsule(sh_r, el_r, 1.35, 1.2, skin, jitter=0.04)
    g.capsule(el_r, ha_r, 1.3, 1.25, skin, jitter=0.04)
    g.paint(av.m_capsule(el_r + (ha_r - el_r) * 0.3, el_r + (ha_r - el_r) * 0.8, 1.45), LEATHER)
    g.rbox(ha_r + (0, -0.3, 0), (1.5, 1.5, 1.5), 0.7, skin, jitter=0.04)
    # left arm (+x) hangs long, clawed hand
    sh_l, el_l, ha_l = np.array((4.8, 1.0, 11.8)), np.array((6.8, 0.6, 8.2)), np.array((7.4, -1.4, 5.2))
    g.capsule(sh_l, el_l, 1.35, 1.2, skin, jitter=0.04)
    g.capsule(el_l, ha_l, 1.3, 1.25, skin, jitter=0.04)
    g.paint(av.m_capsule(el_l + (ha_l - el_l) * 0.3, el_l + (ha_l - el_l) * 0.8, 1.45), LEATHER)
    g.rbox(ha_l, (1.6, 1.6, 1.5), 0.7, skin, jitter=0.04)
    for fx in (-0.9, 0.3, 1.4):
        g.capsule(ha_l + (fx, -1.0, -1.0), ha_l + (fx, -2.0, -2.6), 0.55, 0.3, CLAW)

    # ------------------------------------------------------------------ spiked club
    d = np.array((-0.5, 0.15, 0.86))
    d /= np.linalg.norm(d)
    hand = ha_r + (0, -0.3, 0)
    g.capsule(hand - d * 2.0, hand + d * 12.5, 0.95, 2.7, WOOD, jitter=0.06)
    for t in (2.6, 8.6):
        rr = 0.95 + (2.7 - 0.95) * (t + 2) / 14.5
        g.add(av.m_capsule(hand + d * (t - 0.5), hand + d * (t + 0.5), rr + 0.4), IRON)
    R = av.frame(d, (1, 0, 0))
    for i, (t, a) in enumerate([(7, 0), (8.5, 100), (10, 200), (11.5, 300), (9.5, 30), (11, 140), (12.4, 250)]):
        ang = math.radians(a)
        out = R[:, 0] * math.cos(ang) + R[:, 1] * math.sin(ang)
        rad = 0.95 + (2.7 - 0.95) * (t + 2) / 14.5
        base = hand + d * t + out * (rad - 0.3)
        g.capsule(base, base + out * 2.8, 0.7, 0.2, "D4D8DC")
    g.ellipsoid(hand + d * 12.8, (2.2, 2.2, 1.4), WOOD, jitter=0.06)

    # ------------------------------------------------------------------ head
    head_c = np.array((0, -0.9, 17.2))
    g.rbox(head_c, (6.2, 5.2, 4.8), 2.6, skin, jitter=0.03)
    g.rbox((0, -1.6, 13.4), (5.0, 4.4, 1.9), 1.4, skin, jitter=0.03)  # wide underbite jaw
    # ears: long, flat, pointing out and slightly up, drooping tips
    for s in (-1, 1):
        root = np.array((5.4 * s, -0.2, 18.0))
        tip_dir = np.array((s * 1.0, 0.2, 0.36))
        L = 11.0
        R = av.frame(tip_dir, (0, 0, 1))

        def ear(lx, ly, lz, L=L):
            t = np.clip(lz / L, 0, 1)
            half_h = 3.2 * (1 - t) ** 0.8 + 0.3
            droop = -1.2 * t * t
            return (lz >= 0) & (lz <= L) & (np.abs(lx - droop) <= half_h) & (np.abs(ly) <= 0.7 + 0.4 * (1 - t))

        g.add(m_local(root + tip_dir / np.linalg.norm(tip_dir) * L / 2, R, lambda lx, ly, lz: ear(lx, ly, lz + L / 2),
                      (3.0, 1.2, L / 2 + 0.5)), skin, jitter=0.04)
        # inner ear on the front face
        g.paint(m_local(root + tip_dir / np.linalg.norm(tip_dir) * L / 2, R,
                        lambda lx, ly, lz: (ly < -0.2) & (np.abs(lx + 1.2 * ((lz + L / 2) / L) ** 2) < 1.6 * (1 - (lz + L / 2) / L) + 0.1) & (lz + L / 2 > 1.0),
                        (3.0, 1.2, L / 2 + 0.5)), EAR_IN)
    # notch in the right ear, iron ring in the left ear
    g.sub(m_rbox((-10.2, 0.6, 20.6), (0.6, 1.5, 0.8), 0.1))
    g.cylinder((9.6, 1.2, 18.6), 1.3, 0.5, IRON, rot=(90, 0, 0))
    g.cylinder((9.6, 1.2, 18.6), 0.6, 0.8, None, mode="sub", rot=(90, 0, 0))

    # hooked nose
    g.capsule((0, -5.6, 18.4), (0, -8.2, 16.2), 1.6, 1.0, skin, jitter=0.03)
    g.capsule((0, -8.2, 16.2), (0, -7.6, 14.8), 1.0, 0.6, GOB_DK)
    g.voxel_set([(-1, -7, 16), (0, -7, 16)], GOB_DK, mode="paint")

    # ------------------------------------------------------------------ face (front = -y)
    # angry eyes: yellow, red slit pupils, brow ridge slanting down to the centre
    for xs in ((-5, -4, -3), (4, 3, 2)):
        outer, mid, inner = xs
        g.paint_face([(outer, 18), (mid, 18), (inner, 18), (outer, 19), (mid, 19)], EYE_Y)
        g.paint_face([(mid, 18)], PUPIL)
        g.paint_face([(mid, 19)], "D0A12A")
        g.paint_face([(outer, 20), (mid, 20)], GOB_DK, protrude=1)
        g.paint_face([(inner, 19)], GOB_DK, protrude=1)
    # mouth: wide grin across the jaw, tusks pushing up from the lower lip
    g.paint_face([(x, 14) for x in range(-4, 4)], MOUTH)
    g.paint_face([(x, 15) for x in (-3, -2, 1, 2)], MOUTH)
    g.paint_face([(-1, 15), (0, 15)], BONE)  # small upper teeth
    for tx in (-4, 3):
        g.paint_face([(tx, 14)], BONE, protrude=1)
        g.voxel_set([(tx, int(np.floor(-1.6 - 4.4 - 1)), 15)], BONE)
    # cheek wrinkles
    g.paint_face([(-6, 16), (5, 16)], GOB_DK)

    # top-knot + wild strands
    g.capsule((0, 0.6, 21.4), (-0.6, 2.8, 26.4), 2.0, 0.7, HAIR, jitter=0.08)
    g.cylinder((-0.2, 1.2, 22.8), 1.6, 0.5, BONE)
    for a, b in (((-3.0, 2.5, 21.0), (-5.0, 5.0, 23.0)), ((3.0, 2.5, 21.0), (4.6, 5.2, 22.6)), ((0, 3.6, 20.6), (0.5, 6.4, 21.0))):
        g.capsule(a, b, 1.0, 0.4, HAIR, jitter=0.08)
    # scars and warts on the back of the head
    g.paint_face([(-2, 18), (-1, 17), (0, 16)], GOB_DK, direction=(0, 1, 0))
    g.paint_face([(3, 19), (-4, 15)], GOB_LT, direction=(0, 1, 0), protrude=1)
    # longer legs and torso so the body reads under the big head
    g.stretch_z(9, 2)
    g.stretch_z(3, 1)
    return g


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    g = build()
    obj = av.to_object(g, "AD_Goblin")
    tris, mats = av.tri_stats([obj])
    print(f"AD_GOBLIN voxels={g.count()} tris={tris} materials={mats}")
    if "--fbx" in args:
        av.export_fbx(args["--fbx"], [obj])
    if "--renders" in args:
        av.render_views(obj, args["--renders"], "goblin", face_z=1.25, face_dist=3.6)
    if "--blend" in args:
        import bpy
        os.makedirs(os.path.dirname(os.path.abspath(args["--blend"])), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["--blend"]))


if __name__ == "__main__":
    main()

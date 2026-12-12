"""Art Direction v2: goblin raider on the game's enemy rig (original design), voxel 1/21 m.

Built from v1 (artdir_goblin.py) with the same voxel counts on a smaller voxel (1.40 m tall instead
of 1.84 m, close to the game's 1.25 m goblin capsule), both arms hanging in the rest pose and the
spiked club held forward in the right fist, so the game's goblin clips (Idle, Walk, Attack, Hit,
Death from Tools/Blender/enemy_goblin_raider.py) drive it unchanged.

Rig: the game's enemy layout (root, body, head, arm_R, hand_R, arm_L, hand_L, leg_R, leg_L; bones
point +Z) with pivots fitted to this body (artdir_rig.py).

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_goblin2.py -- \
      [--fbx Assets/_Project/ArtDirection/Models/Rigged/AD_GoblinRig.fbx] \
      [--blend Art/Source/Blender/ArtDirection/AD_GoblinRig.blend] [--renders Art/Review/ArtDirection_v2]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import artdir_rig as ar  # noqa: E402
import artdir_voxel as av  # noqa: E402
from artdir_voxel import m_and, m_ellipsoid, m_fn, m_local, m_rbox  # noqa: E402

V = 1.0 / 21.0

GOB = "74A038"
GOB_DK = "4E7324"
GOB_LT = "9DC24F"
EAR_IN = "C98A6E"
EYE_Y = "F7D43A"
PUPIL = "A81E16"
MOUTH = "3A1A16"
BONE = "EDE2C2"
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

HEAD, BODY, ARM_R, HAND_R, ARM_L, HAND_L, LEG_R, LEG_L = range(1, 9)
PART_BONE = {HEAD: "head", BODY: "body", ARM_R: "arm_R", HAND_R: "hand_R", ARM_L: "arm_L",
             HAND_L: "hand_L", LEG_R: "leg_R", LEG_L: "leg_L"}

# The model is built in v1 voxel coordinates and then lengthened like v1:
# stretch_z(9, 2) then stretch_z(3, 1). zf() maps a modelling z to the final z.
def zf(z):
    return z + (2 if z > 9.5 else 0) + (1 if z > 3.5 else 0)


SH = (4.8, 1.0, 11.8)        # shoulders (modelling coordinates, +x = goblin's left)
HAND = (7.4, -1.6, 5.4)      # fists
PIVOTS = {
    "root": (0.0, 0.0, 0.0),
    "body": (0.0, 0.6, zf(6.6)),
    "head": (0.0, -0.4, zf(13.0)),
    "arm_R": (-SH[0], SH[1], zf(SH[2])),
    "hand_R": (-HAND[0], HAND[1], zf(HAND[2])),
    "arm_L": (SH[0], SH[1], zf(SH[2])),
    "hand_L": (HAND[0], HAND[1], zf(HAND[2])),
    "leg_R": (-2.8, 0.4, zf(6.6)),
    "leg_L": (2.8, 0.4, zf(6.6)),
}


def skin(x, y, z):
    t = np.clip((z - 2.0) / 20.0, 0, 1)
    base = av.mix(GOB_DK, GOB, 0.35 + 0.65 * t)
    blotch = (np.sin(x * 1.7 + z * 0.9) * np.sin(y * 1.3 - z * 1.1)) > 0.82
    return np.where(blotch[..., None], av.hex_rgb(GOB_DK), base)


def build():
    g = av.Grid((-19, -17, 0), (19, 11, 34), V, seed=11)

    # ------------------------------------------------------------------ feet and legs
    for s, part in ((1, LEG_L), (-1, LEG_R)):
        g.part = part
        g.rbox((2.9 * s, -1.0, 1.0), (1.9, 2.9, 1.0), 0.8, skin, jitter=0.04)
        for tx in (-1.0, 0.4, 1.6):
            g.voxel_set([(2.9 * s + tx * s, -4.0, 0.4)], CLAW)
        g.capsule((2.7 * s, 0.6, 6.4), (3.0 * s, -0.2, 1.8), 1.55, 1.45, skin, jitter=0.04)
        g.paint(m_and(m_fn(lambda x, y, z: (z > 2.2) & (z < 4.6) & (np.floor(z * 2) % 2 == 0)),
                      m_rbox((3.0 * s, 0.2, 3.4), (2.0, 2.0, 1.6), 0.5)), LEATHER)

    # ------------------------------------------------------------------ body: shorts, flap, torso, mantle
    g.part = BODY
    g.rbox((0, 0.6, 6.4), (4.1, 3.1, 1.4), 1.0, LEATHER_DK, jitter=0.04)
    g.box((-2, -3, 3), (1, -3, 6), CLOTH, jitter=0.05)
    g.voxel_set([(-2, -3, 3), (1, -3, 3)], None, mode="sub")
    g.box((-1, 4, 3), (0, 4, 6), CLOTH, jitter=0.05)
    g.ellipsoid((0, 1.0, 9.8), (4.4, 3.7, 3.8), skin, jitter=0.04)
    g.ellipsoid((0, 2.4, 11.2), (4.2, 3.4, 3.2), skin, jitter=0.04)                    # hump
    vest = m_and(m_ellipsoid((0, 1.4, 10.4), (4.7, 4.2, 4.0)),
                 m_fn(lambda x, y, z: ~((y < -1.0) & (np.abs(x) < 2.2) & (z < 11.5))))
    g.paint(vest, LEATHER, jitter=0.05)
    g.add(m_and(m_ellipsoid((0, 1.4, 10.4), (4.8, 4.3, 4.1)),
                m_fn(lambda x, y, z: (z > 8) & (z < 12.5) & ~((y < -1.0) & (np.abs(x) < 2.2)))), LEATHER, jitter=0.05)
    g.paint(m_fn(lambda x, y, z: (np.abs(x) > 2.0) & (np.abs(x) < 2.8) & (y < -1.0), (-4, -6, 8), (4, 0, 12.5)), LEATHER_DK)
    g.add(m_and(m_ellipsoid((0, 0.8, 7.8), (4.7, 3.9, 6.0)), m_fn(lambda x, y, z: (z > 7.2) & (z < 8.4))), ROPE, jitter=0.06)
    g.rbox((-0.5, -3.9, 7.8), (0.9, 0.5, 0.8), 0.3, BONE)
    g.voxel_set([(-1.0, -4.4, 8.0), (0.0, -4.4, 8.0)], LEATHER_DK, mode="paint")
    g.rbox((1.6, 5.4, 9.4), (2.0, 1.2, 1.8), 0.6, LEATHER, jitter=0.05)
    g.paint(m_fn(lambda x, y, z: (z > 10.4), (-1, 4, 8), (4, 7, 12)), LEATHER_DK)
    mantle = m_and(m_ellipsoid((0, 1.4, 12.6), (6.0, 5.2, 2.2)), m_fn(lambda x, y, z: ~((np.abs(x) < 2.6) & (y < -1.5))))
    g.add(mantle, lambda x, y, z: av.mix(FUR_DK, FUR, np.clip((z - 11.0) / 3.0, 0, 1)), jitter=0.12)
    for i, a in enumerate(np.linspace(0, 2 * math.pi, 16, endpoint=False)):
        px, py = 5.6 * math.cos(a), 1.4 + 4.8 * math.sin(a)
        if py < -1.0 and abs(px) < 3:
            continue
        g.capsule((px, py, 11.6), (px * 1.05, py * 1.05 + 0.2, 10.0 - (i % 3) * 0.6), 0.9, 0.4, FUR_DK, jitter=0.1)

    # ------------------------------------------------------------------ arms hanging (rest pose)
    for s, arm, hand in ((1, ARM_L, HAND_L), (-1, ARM_R, HAND_R)):
        g.part = arm
        sh = np.array((SH[0] * s, SH[1], SH[2]))
        el = np.array((6.8 * s, 0.6, 8.6))
        wr = np.array((7.3 * s, -1.0, 6.4))
        g.capsule(sh, el, 1.35, 1.2, skin, jitter=0.04)
        g.capsule(el, wr, 1.3, 1.25, skin, jitter=0.04)
        g.paint(av.m_capsule(el + (wr - el) * 0.3, el + (wr - el) * 0.8, 1.45), LEATHER)
        g.part = hand
        hc = np.array((HAND[0] * s, HAND[1], HAND[2]))
        g.rbox(hc, (1.6, 1.6, 1.5), 0.7, skin, jitter=0.04)
        if s > 0:
            for fx in (-0.9, 0.3, 1.4):
                g.capsule(hc + (fx, -1.0, -1.0), hc + (fx, -2.0, -2.6), 0.55, 0.3, CLAW)

    # spiked pauldron on the left shoulder: on the arm, centred near its pivot
    g.part = ARM_L
    g.ellipsoid((5.4, 1.0, 13.0), (2.6, 3.0, 1.9), IRON, jitter=0.05)
    g.paint(m_ellipsoid((5.4, 1.0, 13.0), (2.7, 3.1, 2.0)),
            lambda x, y, z: np.where(((np.floor(x) + np.floor(y)) % 4 == 0)[..., None], av.hex_rgb(IRON_RUST), av.hex_rgb(IRON)))
    for a, b in (((5.6, 0.0, 14.4), (7.6, -0.4, 17.2)), ((6.6, 2.4, 14.0), (8.8, 3.2, 16.0))):
        g.capsule(a, b, 0.9, 0.2, BONE)

    # ------------------------------------------------------------------ spiked club in the right fist, held forward and up
    g.part = HAND_R
    d = np.array((0.0, -0.86, 0.5))
    d /= np.linalg.norm(d)
    hand = np.array((-HAND[0], HAND[1] - 0.2, HAND[2]))
    g.capsule(hand - d * 2.0, hand + d * 11.5, 0.95, 2.5, WOOD, jitter=0.06)
    for t in (2.4, 7.8):
        rr = 0.95 + (2.5 - 0.95) * (t + 2) / 13.5
        g.add(av.m_capsule(hand + d * (t - 0.5), hand + d * (t + 0.5), rr + 0.4), IRON)
    R = av.frame(d, (1, 0, 0))
    for t, a in [(6.4, 0), (7.8, 100), (9.2, 200), (10.6, 300), (8.6, 30), (10.0, 140), (11.4, 250)]:
        ang = math.radians(a)
        out = R[:, 0] * math.cos(ang) + R[:, 1] * math.sin(ang)
        rad = 0.95 + (2.5 - 0.95) * (t + 2) / 13.5
        base = hand + d * t + out * (rad - 0.3)
        g.capsule(base, base + out * 2.6, 0.7, 0.2, "D4D8DC")
    g.ellipsoid(hand + d * 11.8, (2.1, 2.1, 1.3), WOOD, jitter=0.06)

    # ------------------------------------------------------------------ head
    g.part = HEAD
    head_c = np.array((0, -0.9, 17.2))
    g.rbox((0, -0.4, 13.6), (2.0, 2.0, 1.2), 0.8, skin)                                   # neck
    g.rbox(head_c, (6.2, 5.2, 4.8), 2.6, skin, jitter=0.03)
    g.rbox((0, -1.6, 13.4), (5.0, 4.4, 1.9), 1.4, skin, jitter=0.03)                      # underbite jaw
    for s in (-1, 1):
        root = np.array((5.4 * s, -0.2, 18.0))
        tip_dir = np.array((s * 1.0, 0.2, 0.36))
        L = 11.0
        Rr = av.frame(tip_dir, (0, 0, 1))

        def ear(lx, ly, lz, L=L):
            t = np.clip(lz / L, 0, 1)
            half_h = 3.2 * (1 - t) ** 0.8 + 0.3
            droop = -1.2 * t * t
            return (lz >= 0) & (lz <= L) & (np.abs(lx - droop) <= half_h) & (np.abs(ly) <= 0.7 + 0.4 * (1 - t))

        c = root + tip_dir / np.linalg.norm(tip_dir) * L / 2
        g.add(m_local(c, Rr, lambda lx, ly, lz: ear(lx, ly, lz + L / 2), (3.0, 1.2, L / 2 + 0.5)), skin, jitter=0.04)
        g.paint(m_local(c, Rr, lambda lx, ly, lz: (ly < -0.2) & (np.abs(lx + 1.2 * ((lz + L / 2) / L) ** 2) < 1.6 * (1 - (lz + L / 2) / L) + 0.1) & (lz + L / 2 > 1.0),
                        (3.0, 1.2, L / 2 + 0.5)), EAR_IN)
    g.sub(m_rbox((-10.2, 0.6, 20.6), (0.6, 1.5, 0.8), 0.1))
    g.cylinder((9.6, 1.2, 18.6), 1.3, 0.5, IRON, rot=(90, 0, 0))
    g.cylinder((9.6, 1.2, 18.6), 0.6, 0.8, None, mode="sub", rot=(90, 0, 0))
    g.capsule((0, -5.6, 18.4), (0, -8.2, 16.2), 1.6, 1.0, skin, jitter=0.03)                 # hooked nose
    g.capsule((0, -8.2, 16.2), (0, -7.6, 14.8), 1.0, 0.6, GOB_DK)
    g.voxel_set([(-1, -7, 16), (0, -7, 16)], GOB_DK, mode="paint")
    for xs in ((-5, -4, -3), (4, 3, 2)):
        outer, mid, inner = xs
        g.paint_face([(outer, 18), (mid, 18), (inner, 18), (outer, 19), (mid, 19)], EYE_Y)
        g.paint_face([(mid, 18)], PUPIL)
        g.paint_face([(mid, 19)], "D0A12A")
        g.paint_face([(outer, 20), (mid, 20)], GOB_DK, protrude=1)
        g.paint_face([(inner, 19)], GOB_DK, protrude=1)
    g.paint_face([(x, 14) for x in range(-4, 4)], MOUTH)
    g.paint_face([(x, 15) for x in (-3, -2, 1, 2)], MOUTH)
    g.paint_face([(-1, 15), (0, 15)], BONE)
    for tx in (-4, 3):
        g.paint_face([(tx, 14)], BONE, protrude=1)
        g.voxel_set([(tx, int(np.floor(-1.6 - 4.4 - 1)), 15)], BONE)
    g.paint_face([(-6, 16), (5, 16)], GOB_DK)
    g.capsule((0, 0.6, 21.4), (-0.6, 2.8, 26.4), 2.0, 0.7, HAIR, jitter=0.08)                # top-knot
    g.cylinder((-0.2, 1.2, 22.8), 1.6, 0.5, BONE)
    g.paint_face([(-2, 18), (-1, 17), (0, 16)], GOB_DK, direction=(0, 1, 0))
    g.paint_face([(3, 19), (-4, 15)], GOB_LT, direction=(0, 1, 0), protrude=1)

    g.stretch_z(9, 2)
    g.stretch_z(3, 1)
    return g


def build_model(g):
    rig = ar.build_armature("Rig", ar.ENEMY_PARENTS, {k: tuple(np.array(v) * V) for k, v in PIVOTS.items()})
    labels = set(np.unique(g.lab[g.occ]).tolist())
    if 0 in labels:
        raise RuntimeError("unlabelled voxels in the goblin grid")
    parts = []
    for label in sorted(labels):
        obj = av.to_object(av.part_grid(g, label), f"AD_Goblin_{PART_BONE[label]}", ao_occ=g.occ)
        ar.parent_to_bone(obj, rig, PART_BONE[label])
        parts.append(obj)
    clips = ar.goblin_clips()
    bpy.context.scene.render.fps = 24
    ar.enemy_actions(rig, clips)
    return rig, parts, clips


def render_poses(rig, out):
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
    loc = (-3.2, -4.2, 1.6)
    cam = av.camera_look("cam_pose", loc, (0, 0, 0.65), lens=55)
    av.key_from(sun, loc)
    for clip, frame in (("Idle", 25), ("Walk", 1), ("Attack", 6), ("Attack", 10), ("Hit", 3), ("Death", 30)):
        ar.pose_at(rig, clip, frame)
        av.render_to(cam, os.path.join(out, f"goblin2_pose_{clip.lower()}_{frame}.png"))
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
    print(f"AD_GOBLIN2 voxels={g.count()} parts={len(parts)} tris={tris} materials={mats} "
          f"size=({hi[0] - lo[0]:.2f}, {hi[1] - lo[1]:.2f}, {hi[2]:.2f}) clips={list(clips)}")
    if "--fbx" in args:
        av.export_fbx_rigged(args["--fbx"], [rig] + parts)
    if "--renders" in args:
        out = args["--renders"]
        copies = []
        bpy.ops.object.select_all(action="DESELECT")
        for p in parts:
            c = p.copy()
            c.data = p.data.copy()
            bpy.context.scene.collection.objects.link(c)
            c.parent = None
            c.matrix_world = p.matrix_world.copy()
            copies.append(c)
            c.select_set(True)
        bpy.context.view_layer.objects.active = copies[0]
        bpy.ops.object.join()
        joined = bpy.context.view_layer.objects.active
        for p in parts:
            p.hide_render = True
        av.render_views(joined, out, "goblin2", face_z=zf(17.2) * V, face_dist=2.6)
        bpy.data.objects.remove(joined)
        for p in parts:
            p.hide_render = False
        render_poses(rig, out)
    if "--blend" in args:
        os.makedirs(os.path.dirname(os.path.abspath(args["--blend"])), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["--blend"]))


if __name__ == "__main__":
    main()

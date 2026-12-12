"""Art Direction v2: hero weapons in the sample style (voxel 1/21 m), for the game's Hand.R socket.

Same contract as Tools/Blender/player_weapons.py: pivot = centre of the grip, the weapon points
along +Z in Blender (+Y in Unity), the edge / axe blade faces +X in Blender. One FBX per weapon.

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_weapons.py -- \
      [--out Assets/_Project/ArtDirection/Models/Weapons] [--renders Art/Review/ArtDirection_v2]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import artdir_voxel as av  # noqa: E402
from artdir_voxel import m_fn  # noqa: E402

V = 1.0 / 21.0
STEEL = "B4BCC6"
STEEL_HI = "DCE3EA"
STEEL_DK = "77818D"
GOLD = "F0BE3C"
LEATHER = "6A3E20"
LEATHER_DK = "4A2A14"
WOOD = "8A5630"
WOOD_DK = "5E3A1E"
ORB = "8E7CF0"
ORB_HI = "C9BEFF"


def sword():
    g = av.Grid((-6, -3, -5), (6, 3, 22), V, seed=31)
    g.capsule((0, 0, -2.0), (0, 0, 1.4), 0.9, 0.9, lambda x, y, z: np.where(((np.floor(z) % 2) == 0)[..., None], av.hex_rgb(LEATHER), av.hex_rgb(LEATHER_DK)))
    g.ellipsoid((0, 0, -3.2), (1.3, 1.3, 1.2), GOLD)                                    # pommel
    g.rbox((0, 0, 2.2), (3.6, 0.9, 0.7), 0.4, GOLD)                                      # guard
    g.voxel_set([(-4.0, 0.0, 3.0), (3.0, 0.0, 3.0)], GOLD)                               # guard tips up
    blade = lambda x, y, z: (np.abs(y) <= 0.55) & (z >= 2.9) & (z <= 19.0) & (np.abs(x) <= 1.6 - np.clip(z - 15.0, 0, 4.0) * 0.38)
    g.add(m_fn(blade, (-2, -1, 2), (2, 1, 20)), STEEL, jitter=0.015)
    g.paint(m_fn(lambda x, y, z: (np.abs(x) < 0.6) & (z > 3.5) & (z < 15.5), (-2, -1, 2), (2, 1, 20)), STEEL_DK)    # fuller
    g.paint(m_fn(lambda x, y, z: (x > 1.0) & (z > 2.9), (-2, -1, 2), (2, 1, 20)), STEEL_HI)            # edge glint
    return g


def axe():
    g = av.Grid((-5, -3, -6), (9, 3, 18), V, seed=32)
    g.capsule((0, 0, -4.5), (0, 0, 15.0), 0.85, 0.85, lambda x, y, z: av.mix(WOOD_DK, WOOD, np.clip((z + 4) / 18, 0, 1)), jitter=0.04)
    for z0 in (-3.5, 0.5):
        g.cylinder((0, 0, z0), 1.15, 0.6, LEATHER)
    head = lambda x, y, z: (np.abs(y) <= 0.6) & (x >= 0.5) & (x <= 6.8 - 0.25 * np.abs(z - 12.0) ** 1.4) & (np.abs(z - 12.0) <= 4.2)
    g.add(m_fn(head, (0, -1, 7), (8, 1, 17)), STEEL, jitter=0.015)
    g.paint(m_fn(lambda x, y, z: x > 5.0 - 0.25 * np.abs(z - 12.0) ** 1.4, (0, -1, 7), (8, 1, 17)), STEEL_HI)
    g.paint(m_fn(lambda x, y, z: x < 2.0, (0, -1, 7), (8, 1, 17)), STEEL_DK)
    g.capsule((-0.5, 0, 12.0), (-3.6, 0, 11.4), 0.8, 0.25, STEEL_DK)                    # back spike
    g.cylinder((0, 0, 12.0), 1.2, 1.6, STEEL_DK)
    return g


def staff():
    g = av.Grid((-4, -4, -11), (4, 4, 24), V, seed=33)
    g.capsule((0, 0, -10.0), (0, 0, 17.0), 0.8, 0.8, lambda x, y, z: av.mix(WOOD_DK, WOOD, np.clip((z + 10) / 27, 0, 1)), jitter=0.05)
    for z0 in (-1.0, 1.5):
        g.cylinder((0, 0, z0), 1.1, 0.5, LEATHER)
    for a in range(4):                                                                     # gold claws
        ang = math.radians(45 + 90 * a)
        g.capsule((0.8 * math.cos(ang), 0.8 * math.sin(ang), 16.6), (2.8 * math.cos(ang), 2.8 * math.sin(ang), 21.8), 0.75, 0.4, GOLD)
    g.ellipsoid((0, 0, 20.0), (2.4, 2.4, 2.4), lambda x, y, z: np.where(((x < -0.2) & (z > 19.8))[..., None], av.hex_rgb(ORB_HI), av.hex_rgb(ORB)))
    return g


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    out = args.get("--out", "Assets/_Project/ArtDirection/Models/Weapons")
    av.reset()
    objs = []
    for name, grid in (("AD_Sword", sword()), ("AD_Axe", axe()), ("AD_Staff", staff())):
        obj = av.to_object(grid, name)
        tris, _ = av.tri_stats([obj])
        print(f"AD_WEAPON {name} tris={tris} length_m={(grid.hi[2] - grid.lo[2]) * V:.2f}")
        av.export_fbx(os.path.join(out, name + ".fbx"), [obj])
        objs.append(obj)
    if "--renders" in args:
        for i, o in enumerate(objs):
            o.location.x = (i - 1) * 0.5
        sun = av.setup_render(res=(900, 900))
        cam = av.camera_look("cam_w", (0.6, -2.6, 0.6), (0, 0, 0.35), lens=50)
        av.key_from(sun, (0.6, -2.6, 0.6))
        av.render_to(cam, os.path.join(args["--renders"], "weapons2.png"))


if __name__ == "__main__":
    main()

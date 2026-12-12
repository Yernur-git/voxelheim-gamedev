"""Voxelheim World — trees, bushes, rocks and gatherable resource nodes.

Run from the repository root:
    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/world_nature.py

Exports Assets/_Project/World/Art/Models/world_<name>.fbx, saves Art/Source/Blender/World/world_nature.blend.
Trees/rocks use 0.25 m voxels, resource nodes 0.125 m voxels (pivot bottom centre, front = Unity +Z).
Resource nodes:  ResWoodTree -> ResWoodStump (depleted),  ResStone / ResIronOre -> ResRubble (depleted).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402
import world_common as wc  # noqa: E402
from world_common import box  # noqa: E402

B = 0.25


def blob(v, cx, cy, cz, rx, ry, rz, colour_fn, seed):
    for x in range(int(cx - rx) - 1, int(cx + rx) + 2):
        for y in range(int(cy - ry) - 1, int(cy + ry) + 2):
            for z in range(int(cz - rz) - 1, int(cz + rz) + 2):
                d = ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 + ((z + 0.5 - cz) / rz) ** 2
                if d <= 1.0 - 0.25 * wc.hash01(x, y, z, seed):
                    v[(x, y, z)] = colour_fn(x, y, z)
    return v


def leaves(seed):
    return lambda x, y, z: "leaves_dark" if wc.hash01(x, y, z, seed) < 0.3 or z < 12 else "leaves"


def oak():
    v = {}
    box(v, 0, 1, 0, 1, 0, 10, "wood")
    box(v, -1, 2, 0, 1, 0, 0, "wood_dark")              # roots
    box(v, 0, 1, -1, 2, 0, 0, "wood_dark")
    blob(v, 1.0, 1.0, 13.0, 5.5, 5.5, 4.5, leaves(1), 1)
    blob(v, 3.0, 0.0, 11.0, 3.0, 3.0, 2.5, leaves(2), 2)
    return wc.model("TreeOak", v, size=B)


def pine():
    v = {}
    box(v, 0, 1, 0, 1, 0, 6, "wood_dark")
    for layer, (z0, r) in enumerate(((4, 5), (8, 4), (12, 3), (15, 2), (18, 1))):
        for x in range(-r, r + 2):
            for y in range(-r, r + 2):
                if (x - 0.5) ** 2 + (y - 0.5) ** 2 <= (r + 0.5) ** 2:
                    box(v, x, x, y, y, z0, z0 + 2, "leaves_dark" if wc.hash01(x, y, layer) < 0.75 else "leaves")
    box(v, 0, 1, 0, 1, 21, 21, "leaves_dark")
    return wc.model("TreePine", v, size=B)


def bush():
    v = {}
    blob(v, 0.0, 0.0, 2.0, 3.5, 2.8, 2.4, leaves(5), 5)
    for (x, y, z) in list(v):
        if z < 0:
            v.pop((x, y, z))
        elif wc.hash01(x, y, z, 6) < 0.05 and z >= 2:
            v[(x, y, z)] = "flower_red"
    return wc.model("Bush", v, size=B)


def rock(name, rx, ry, rz, seed):
    v = {}
    blob(v, 0.0, 0.0, rz * 0.6, rx, ry, rz, lambda x, y, z: "stone" if wc.hash01(x, y, z, seed) > 0.3 else "stone_dark", seed)
    for k in [k for k in v if k[2] < 0]:
        v.pop(k)
    return wc.model(name, v, size=B)


# ---------------------------------------------------------------- resource nodes (0.125 m voxels)
def res_wood_tree():
    """Young birch-like tree with a chopping notch and a few logs at its foot (clearly 'gatherable')."""
    v = {}
    box(v, -1, 1, -1, 1, 0, 22, "wood")
    for z in (5, 11, 17):
        box(v, -1, 1, -1, -1, z, z, "wood_dark")                 # bark rings
    box(v, -1, 1, -2, -2, 3, 4, "plank")                         # fresh notch (front)
    blob(v, 0.0, 0.0, 26.0, 8.0, 8.0, 7.0, leaves(9), 9)
    for i, (x, y) in enumerate(((4, -4), (4, -6), (6, -5))):    # log pile in front
        box(v, x, x + 5, y, y + 1, 0 if i < 2 else 2, 1 if i < 2 else 3, "wood")
        box(v, x, x, y, y + 1, 0 if i < 2 else 2, 1 if i < 2 else 3, "plank")
    return wc.model("ResWoodTree", v)


def res_wood_stump():
    v = {}
    box(v, -1, 1, -1, 1, 0, 2, "wood")
    box(v, -1, 1, -1, 1, 3, 3, "plank")
    box(v, -2, 2, -1, 1, 0, 0, "wood_dark")
    return wc.model("ResWoodStump", v)


def ore_rock(name, base, spot, spot2, seed):
    v = {}
    blob(v, 0.0, 0.0, 4.0, 8.0, 7.0, 7.0, lambda x, y, z: base if wc.hash01(x, y, z, seed) > 0.2 else "stone_dark", seed)
    for k in [k for k in v if k[2] < 0]:
        v.pop(k)
    # surface spots: voxels with an empty neighbour above or in front get ore colour
    for (x, y, z) in list(v):
        exposed = (x, y, z + 1) not in v or (x, y - 1, z) not in v or (x + 1, y, z) not in v
        if exposed and wc.hash01(x, y, z, seed + 1) < 0.22:
            v[(x, y, z)] = spot if wc.hash01(x, y, z, seed + 2) < 0.7 else spot2
    return wc.model(name, v)


def rubble():
    v = {}
    for i, (x, y, s) in enumerate(((-3, -2, 2), (2, 0, 2), (-1, 3, 1), (3, -4, 1))):
        box(v, x, x + s, y, y + s, 0, s - 1 if s > 1 else 0, "stone" if i % 2 else "stone_dark")
    return wc.model("ResRubble", v)


def main():
    vk.reset_scene()
    objs = [
        oak(), pine(), bush(),
        rock("RockSmall", 2.5, 2.0, 2.0, 21), rock("RockLarge", 5.0, 4.0, 4.0, 22),
        res_wood_tree(), res_wood_stump(),
        ore_rock("ResStone", "stone", "white", "stone", 31),
        ore_rock("ResIronOre", "stone_dark", "ore_rust", "iron", 41),
        rubble(),
    ]
    for o in objs:
        path = os.path.join(wc.WORLD_MODELS, "world_" + o.name.lower() + ".fbx")
        vk.export_fbx(path, [o])
        wc.report(o, path)
    for i, o in enumerate(objs):
        o.location.x = i * 6.0
    wc.finish("world_nature.blend")


main()

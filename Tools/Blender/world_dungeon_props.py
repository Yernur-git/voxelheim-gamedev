"""Voxelheim Dungeons — decoration props for the deeper ruins floors.

Run from the repository root:
    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/world_dungeon_props.py -- [--render <folder outside the repo>]

0.125 m voxels, pivot at the bottom centre, front = Unity +Z (Blender -Y). Exports
Assets/_Project/Dungeons/Art/Models/world_<name>.fbx and saves Art/Source/Blender/World/world_dungeon_props.blend:
    DngBones    pile of bones with skulls, a rusty sword and a dented helm (floor decoration)
    DngThrone   broken stone throne of the Old Kings on a dais, glowing arcane runes (guardian vault), ~3 m
    DngBrazier  stone brazier with purple magic fire (emissive magic_arcane)
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402
import world_common as wc  # noqa: E402
import world_preview as wp  # noqa: E402
from world_common import box, clear  # noqa: E402


def fixed(name, v, size=vk.VOXEL):
    """Pivot at voxel corner (0, 0, min z): models below are laid out around x = 0, y = 0."""
    obj = vk.voxel_object(name, v, size=size, origin=(0.0, 0.0, min(k[2] for k in v)))
    return wc.optimize(obj)


def long_bone(v, x, y, z, axis, length):
    """Bone along +x or +y with knobbly ends."""
    dx, dy = (1, 0) if axis == "x" else (0, 1)
    for i in range(length):
        v[(x + dx * i, y + dy * i, z)] = "bone"
    for i in (0, length - 1):                                 # knobs: one voxel to the side
        v[(x + dx * i + dy, y + dy * i + dx, z)] = "bone"


def skull(v, x, y, z, facing="front"):
    """3 x 3 x 3 skull; facing 'front' looks to Blender -Y (Unity +Z), 'side' looks to -X."""
    box(v, x, x + 2, y, y + 2, z, z + 2, "bone")
    if facing == "front":
        v[(x, y, z + 1)] = "black"
        v[(x + 2, y, z + 1)] = "black"
        v[(x + 1, y, z)] = "black"                            # nose / jaw gap
    else:
        v[(x, y, z + 1)] = "black"
        v[(x, y + 2, z + 1)] = "black"
        v[(x, y + 1, z)] = "black"


def bones():
    v = {}
    # low mound of mixed bones
    for x in range(-5, 5):
        for y in range(-4, 4):
            r = math.hypot((x + 0.5) / 5.0, (y + 0.5) / 4.0)
            if r < 0.95 and wc.hash01(x, y, 21) < 0.85:
                v[(x, y, 0)] = "bone" if wc.hash01(x, y, 22) > 0.25 else "stone_dark"
            if r < 0.55:
                v[(x, y, 1)] = "bone"
    long_bone(v, -6, -2, 1, "x", 6)
    long_bone(v, -1, -5, 1, "y", 6)
    long_bone(v, 1, 1, 2, "x", 5)
    long_bone(v, -4, 0, 2, "y", 4)
    # ribs: small arcs
    for i in range(3):
        box(v, 2, 4, -3 + i * 2, -3 + i * 2, 1, 1, "bone")
        v[(2, -3 + i * 2, 2)] = "bone"
        v[(4, -3 + i * 2, 2)] = "bone"
    skull(v, -2, -2, 2, "front")                              # skull on top of the pile
    skull(v, -7, 2, 0, "side")                                # a skull rolled aside
    # rusty sword lying across, dented helm beside the pile
    box(v, -3, 5, -6, -6, 0, 0, "ore_rust")
    box(v, -4, -4, -7, -5, 0, 0, "iron_dark")
    box(v, -6, -5, -6, -6, 0, 0, "wood_dark")
    box(v, 5, 7, 2, 4, 0, 1, "iron_dark")
    box(v, 6, 6, 3, 3, 2, 2, "iron_dark")
    v[(5, 2, 1)] = "black"                                    # dent / eye slit
    return fixed("DngBones", v)


def throne():
    """Dais 2.5 x 2.5 m, seat facing Unity +Z, back ~3 m high with the top right corner broken off."""
    v = {}
    for x in range(-10, 10):                                  # dais
        for y in range(-10, 10):
            for z in (0, 1):
                v[(x, y, z)] = "dungeon_stone" if wc.hash01(x, y, z, 31) > 0.2 else "stone_dark"
    box(v, -6, 5, -12, -11, 0, 0, "stone_dark")               # front step
    for x in range(-10, 10):                                  # moss at the dais edge
        if wc.hash01(x, 32) < 0.35:
            v[(x, -10, 1)] = "dungeon_moss"
    # seat block and armrests
    for x in range(-6, 6):
        for y in range(-4, 6):
            for z in range(2, 7):
                v[(x, y, z)] = "dungeon_stone" if wc.hash01(x, y, z, 33) > 0.15 else "stone_dark"
    box(v, -6, 5, -5, -5, 6, 6, "stone_dark")                 # seat lip
    for x0 in (-8, 6):
        box(v, x0, x0 + 1, -4, 7, 2, 9, "stone_dark")
        box(v, x0, x0 + 1, -5, -4, 10, 10, "dungeon_stone")   # armrest caps
        box(v, x0, x0 + 1, -5, -5, 9, 9, "gold")              # tarnished gold claws
    # tall backrest with side pillars
    for x in range(-6, 6):
        for y in range(4, 8):
            for z in range(7, 22):
                v[(x, y, z)] = "dungeon_stone" if wc.hash01(x, y, z, 34) > 0.18 else "stone_dark"
    for x0 in (-8, 6):
        box(v, x0, x0 + 1, 4, 7, 2, 23, "stone_dark")
    box(v, -9, -6, 3, 8, 22, 23, "dungeon_stone")             # pillar caps
    box(v, 5, 8, 3, 8, 22, 23, "dungeon_stone")
    box(v, -4, 3, 4, 7, 22, 23, "dungeon_stone")              # crown of the back
    box(v, -2, 1, 5, 6, 24, 24, "dungeon_stone")
    # broken top right corner (Blender +X), the chunk lies on the dais
    for x in range(0, 10):
        for y in range(2, 10):
            for z in range(10, 26):
                if z > 30 - x * 1.6 - wc.hash01(x, y, 35) * 3:
                    v.pop((x, y, z), None)
    box(v, 6, 9, -9, -7, 2, 3, "dungeon_stone")
    box(v, 7, 8, -9, -8, 4, 4, "stone_dark")
    # glowing runes carved into the front of the backrest (surface voxels at y = 4)
    for x, z in ((-1, 9), (-1, 10), (-1, 11), (-1, 12), (-1, 13), (0, 13), (0, 11), (-2, 15), (0, 15),
                 (-1, 16), (-1, 17), (-1, 18), (-2, 17), (0, 17), (-4, 12), (-4, 13), (-3, 13), (2, 12), (2, 10)):
        v[(x, 4, z)] = "magic_arcane"
    for x, z in ((-1, 5), (0, 5)):                            # rune on the seat front
        v[(x, -5, z)] = "magic_arcane"
    # cracks
    for x, z in ((-5, 14), (-4, 15), (-4, 16), (-3, 17), (-3, 18), (3, 8), (4, 9), (4, 10)):
        v[(x, 4, z)] = "black"
    return fixed("DngThrone", v)


def brazier():
    v = {}
    box(v, -4, 3, -4, 3, 0, 1, "dungeon_stone")               # plinth
    box(v, -4, 3, -4, 3, 1, 1, "stone_dark")
    box(v, -2, 1, -2, 1, 2, 6, "dungeon_stone")               # column
    box(v, -2, 1, -2, 1, 4, 4, "stone_dark")
    for x, y in ((-1, -2), (0, -2), (-1, 1), (0, 1), (-2, -1), (-2, 0), (1, -1), (1, 0)):
        v[(x, y, 4)] = "magic_arcane"                         # glowing runes in the dark band
    box(v, -3, 2, -3, 2, 7, 7, "stone_dark")                  # bowl
    box(v, -4, 3, -4, 3, 8, 9, "dungeon_stone")
    box(v, -3, 2, -3, 2, 9, 9, "cloth_purple")                # embers
    for x, y in ((-4, -4), (3, -4), (-4, 3), (3, 3)):
        v[(x, y, 10)] = "stone_dark"                          # rim spikes
    # purple magic flame, slightly flickering
    flame = {10: 2.7, 11: 2.2, 12: 1.7, 13: 1.2, 14: 0.8}
    for z, r in flame.items():
        for x in range(-3, 3):
            for y in range(-3, 3):
                if math.hypot(x + 0.5, y + 0.5) <= r + 0.35 * wc.hash01(x, y, z, 41):
                    v[(x, y, z)] = "magic_arcane"
    for x, y, z in ((-1, -1, 14), (0, 0, 14), (-1, -1, 15), (0, 0, 15), (0, 0, 16)):
        v[(x, y, z)] = "magic_arcane"
    v[(-1, -1, 16)] = "white"                                 # hot tip
    return fixed("DngBrazier", v)


def main():
    vk.reset_scene()
    objs = [bones(), throne(), brazier()]
    for o in objs:
        path = os.path.join(wc.DUNGEON_MODELS, "world_" + o.name.lower() + ".fbx")
        vk.export_fbx(path, [o])
        wc.report(o, path)
        print("WORLD_MATERIALS", o.name, ",".join(m.name for m in o.data.materials))
    for i, o in enumerate(objs):
        o.location.x = i * 4.0
    wc.finish("world_dungeon_props.blend")

    out = wp.render_dir_from_argv()
    if out:
        for o in objs:
            o.location.x = 0.0
        wp.render_models(objs, out)


main()

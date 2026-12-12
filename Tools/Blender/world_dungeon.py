"""Voxelheim Dungeons — modular kit for the ruins floors (floor 1 for now).

Run from the repository root:
    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/world_dungeon.py

Exports Assets/_Project/Dungeons/Art/Models/world_dng_<name>.fbx and saves
Art/Source/Blender/World/world_dungeon.blend.

Grid: 4 m modules, 0.25 m voxels (torch 0.125 m). Pivot bottom centre, front = Unity +Z.
    DngFloor      4 x 4 m tile, 0.25 m thick (top surface at y = 0.25)
    DngWall       4 m long (Unity X) x 4 m high x 0.5 m thick, worn bricks and moss
    DngPillar     1 x 1 m x 4.5 m
    DngGateFrame  5 m wide frame with a 3.5 m x 3.5 m opening
    DngGate       iron portcullis 3.5 x 3.5 m (lowered = closed; the floor script lifts it)
    DngStairs     4 x 4 m stair well going down (exit / next floor marker); pivot at floor level
    DngTorch      wall torch, flame uses the torch_fire colour (emissive in Unity)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402
import world_common as wc  # noqa: E402
from world_common import box, clear  # noqa: E402

B = 0.25


def brick(x, y, z, seed):
    r = wc.hash01(x // 2 + (z % 2), y, z, seed)
    if r < 0.18:
        return "stone_dark"
    if r < 0.24:
        return "dungeon_moss"
    return "dungeon_stone"


def floor_tile():
    v = {}
    for x in range(16):
        for y in range(16):
            slab = wc.hash01(x // 4, y // 4, 3)
            c = "dungeon_stone" if slab > 0.35 else "stone_dark"
            if x % 4 == 0 or y % 4 == 0:
                c = "stone_dark"
            if wc.hash01(x, y, 4) < 0.04:
                c = "dungeon_moss"
            v[(x, y, 0)] = c
    return wc.model("DngFloor", v, size=B)


def wall():
    v = {}
    for x in range(16):
        for y in range(2):
            for z in range(16):
                c = brick(x, y, z, 5)
                if z < 2 and wc.hash01(x, y, z, 6) < 0.5:
                    c = "dungeon_moss"
                v[(x, y, z)] = c
    for x in range(16):                     # broken top edge
        if wc.hash01(x, 8) < 0.35:
            v.pop((x, 0, 15), None)
            v.pop((x, 1, 15), None)
    return wc.model("DngWall", v, size=B)


def pillar():
    v = {}
    box(v, -2, 1, -2, 1, 0, 1, "stone_dark")
    for z in range(2, 16):
        for x in range(-1, 1):
            for y in range(-1, 1):
                v[(x, y, z)] = brick(x, y, z, 7)
    box(v, -2, 1, -2, 1, 16, 17, "stone_dark")
    return wc.model("DngPillar", v, size=B)


def gate_frame():
    v = {}
    for x in range(20):
        for y in range(3):
            for z in range(18):
                v[(x, y, z)] = brick(x, y, z, 9)
    clear(v, 3, 16, 0, 2, 0, 13)            # 3.5 m x 3.5 m opening
    box(v, 3, 16, 0, 2, 14, 14, "stone_dark")
    box(v, 8, 11, -1, -1, 15, 16, "dungeon_moss")
    return wc.model("DngGateFrame", v, size=B)


def gate():
    v = {}
    for x in range(14):
        for z in range(14):
            if x % 3 == 1 or z % 4 == 1:
                v[(x, 0, z)] = "iron_dark"
    for x in range(14):                     # spikes at the bottom
        if x % 3 == 1:
            v[(x, 0, 0)] = "iron"
    box(v, 0, 13, 0, 0, 13, 13, "iron_dark")
    return wc.model("DngGate", v, size=B)


def stairs():
    v = {}
    box(v, 0, 15, 0, 15, 0, 0, "stone_dark")
    clear(v, 3, 12, 3, 12, 0, 0)
    for step in range(5):                   # steps going down towards -Y (front)
        box(v, 3, 12, 12 - step * 2, 12 - step * 2 - 1, -step, -step, "dungeon_stone")
    box(v, 3, 12, 3, 2, -5, -5, "black")
    for x in (2, 13):                       # low side walls
        box(v, x, x, 2, 13, 1, 3, "stone_dark")
    return wc.model("DngStairs", v, size=B, origin_z=0)  # pivot at floor level, pit goes below


def torch():
    v = {}
    box(v, -1, 0, 1, 1, 0, 5, "iron_dark")  # wall plate
    box(v, -1, 0, 0, 0, 2, 2, "iron_dark")  # bracket
    box(v, -1, 0, -1, -1, 2, 6, "wood")     # stick
    box(v, -1, 0, -1, -1, 7, 7, "iron_dark")
    box(v, -1, 0, -2, -1, 8, 9, "torch_fire")
    box(v, -1, -1, -1, -1, 10, 10, "flower_yellow")
    return wc.model("DngTorch", v)


def main():
    vk.reset_scene()
    objs = [floor_tile(), wall(), pillar(), gate_frame(), gate(), stairs(), torch()]
    for o in objs:
        path = os.path.join(wc.DUNGEON_MODELS, "world_" + o.name.lower() + ".fbx")
        vk.export_fbx(path, [o])
        wc.report(o, path)
    for i, o in enumerate(objs):
        o.location.x = i * 6.0
    wc.finish("world_dungeon.blend")


main()

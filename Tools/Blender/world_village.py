"""Voxelheim World — village buildings, props and the ruins entrance.

Run from the repository root:
    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/world_village.py

Exports one FBX per object to Assets/_Project/World/Art/Models/world_<name>.fbx and saves
Art/Source/Blender/World/world_village.blend.

All models face Unity +Z (Blender -Y) with the pivot at the bottom centre.
Houses and the ruins arch use 0.25 m voxels; small props use 0.125 m voxels.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402
import world_common as wc  # noqa: E402
from world_common import box, clear  # noqa: E402

B = 0.25  # building voxel


def house(name, w, d, wall_h, roof, two_rows=False, chimney=True, seed=1):
    """Timber-frame house. x = width, y = depth (front at y = 0 -> Unity +Z), z = up."""
    v = {}
    box(v, -1, w, -1, d, 0, 0, "stone")                      # foundation with a lip
    box(v, 0, w - 1, 0, d - 1, 1, wall_h, "wall_white")      # solid wall volume (no hidden faces)
    # timber frame: corner posts, top and middle beams
    for x in (0, w - 1):
        for y in (0, d - 1):
            box(v, x, x, y, y, 1, wall_h, "wood_dark")
    beams = [wall_h] + ([wall_h // 2] if two_rows else [])
    for z in beams:
        box(v, 0, w - 1, 0, 0, z, z, "wood_dark")
        box(v, 0, w - 1, d - 1, d - 1, z, z, "wood_dark")
        box(v, 0, 0, 0, d - 1, z, z, "wood_dark")
        box(v, w - 1, w - 1, 0, d - 1, z, z, "wood_dark")
    # front posts beside the door and diagonal-ish braces
    door_x0 = w // 2 - 2
    for x in (door_x0 - 1, door_x0 + 4):
        box(v, x, x, 0, 0, 1, wall_h, "wood_dark")
    # door (recessed one voxel)
    clear(v, door_x0, door_x0 + 3, 0, 0, 1, 6)
    box(v, door_x0, door_x0 + 3, 1, 1, 1, 6, "plank")
    box(v, door_x0 + 3, door_x0 + 3, 1, 1, 3, 3, "iron_dark")  # handle
    # windows: glass with wooden sill on front, back and sides
    rows = [4] + ([wall_h // 2 + 3] if two_rows else [])
    for wz in rows:
        for wx in (2, w - 5):
            if abs(wx - door_x0) < 4 and wz < 7:
                continue
            box(v, wx, wx + 2, 0, 0, wz, wz + 2, "water")
            box(v, wx, wx + 2, -1, -1, wz - 1, wz - 1, "wood")
            box(v, wx, wx + 2, d - 1, d - 1, wz, wz + 2, "water")
            box(v, wx, wx + 2, d, d, wz - 1, wz - 1, "wood")
        for wy in (d // 2 - 1,):
            box(v, 0, 0, wy, wy + 2, wz, wz + 2, "water")
            box(v, w - 1, w - 1, wy, wy + 2, wz, wz + 2, "water")
    # gable roof, ridge along x, overhang of one voxel
    k = 0
    while True:
        z = wall_h + 1 + k
        y_front, y_back = k - 1, d - k
        if y_front > y_back:
            break
        box(v, -1, w, y_front, y_front, z, z, roof)
        box(v, -1, w, y_back, y_back, z, z, roof)
        if y_front + 1 <= y_back - 1:
            box(v, 0, w - 1, y_front + 1, y_back - 1, z, z, "wall_white")
            box(v, 0, 0, y_front + 1, y_back - 1, z, z, "wall_white")
        k += 1
    top = wall_h + k
    box(v, -1, w, (d - 1) // 2, d // 2, top, top, "wood_dark")  # ridge beam
    if chimney:
        cx = w - 4 if seed % 2 else 2
        box(v, cx, cx + 1, d // 2 + 1, d // 2 + 2, wall_h + 1, top + 3, "stone")
        box(v, cx, cx + 1, d // 2 + 1, d // 2 + 2, top + 3, top + 3, "stone_dark")
    # flower box under a front window
    box(v, 2, 4, -1, -1, 3, 3, "wood")
    box(v, 2, 4, -1, -1, 4, 4, "flower_red" if seed % 2 else "flower_yellow")
    return wc.model(name, v, size=B)


def well():
    v = {}
    for x in range(-6, 6):
        for y in range(-6, 6):
            r = ((x + 0.5) ** 2 + (y + 0.5) ** 2) ** 0.5
            if r <= 6.0:
                if r >= 4.0:
                    box(v, x, x, y, y, 0, 5, "stone" if (x + y) % 3 else "stone_dark")
                else:
                    box(v, x, x, y, y, 0, 3, "water")
    for x in (-6, 5):
        box(v, x, x, -1, 0, 6, 15, "wood_dark")
    box(v, -6, 5, -1, 0, 15, 15, "wood_dark")                 # crossbar
    for k in range(4):                                       # small red roof
        box(v, -7, 6, -4 + k, -4 + k, 16 + k, 16 + k, "roof_red")
        box(v, -7, 6, 3 - k, 3 - k, 16 + k, 16 + k, "roof_red")
    box(v, -1, 0, -1, 0, 9, 11, "wood")                       # bucket
    box(v, -1, 0, -1, 0, 12, 14, "iron_dark")                 # rope
    return wc.model("Well", v)


def fence():
    """2 m segment along Unity X, posts at both ends."""
    v = {}
    for x in (-8, 6):
        box(v, x, x + 1, -1, 0, 0, 8, "wood_dark")
    for z in (3, 6):
        box(v, -8, 7, 0, 0, z, z, "plank")
    return wc.model("Fence", v)


def market_stall():
    """Blacksmith stall, 3 m wide counter, striped canopy, anvil on the right."""
    v = {}
    box(v, -12, 11, -2, 5, 0, 7, "plank")                     # counter
    box(v, -12, 11, -3, -3, 7, 7, "wood")                     # counter lip
    for x in (-12, 11):
        for y in (-3, 10):
            box(v, x, x, y, y, 0, 18, "wood_dark")           # posts
    for i, y in enumerate(range(-5, 12)):
        z = 19 + (y + 5) // 4
        for x in range(-13, 13):
            box(v, x, x, y, y, z, z, "cloth_red" if (x // 3) % 2 == 0 else "white")
    box(v, -12, 11, 10, 10, 1, 12, "plank")                   # back wall
    # wares on the counter: sword, axe head, potion-like bottles
    box(v, -9, -9, 0, 0, 8, 8, "wood_dark")
    box(v, -8, -2, 0, 0, 8, 8, "iron")
    box(v, 0, 0, 1, 1, 8, 8, "wood")
    box(v, 1, 3, 1, 2, 8, 9, "iron_dark")
    box(v, 6, 6, 0, 0, 8, 9, "magic_heal")
    box(v, 8, 8, 0, 0, 8, 9, "cloth_blue")
    # anvil beside the stall
    box(v, 15, 19, 0, 3, 0, 3, "stone_dark")
    box(v, 14, 21, 0, 3, 4, 5, "iron_dark")
    box(v, 21, 22, 1, 2, 5, 5, "iron_dark")
    return wc.model("MarketStall", v)


def ruins_arch():
    """Ruined stone arch over the stairs into the ruins (6 m wide, ~5 m tall)."""
    v = {}
    w, d = 24, 6
    for x in range(w):
        for y in range(d):
            col_h = 20 if x < 6 or x >= w - 6 else 0
            for z in range(col_h):
                c = "dungeon_stone" if wc.hash01(x, y, z) > 0.25 else "stone_dark"
                if z < 3 and wc.hash01(x, y, z, 9) < 0.4:
                    c = "dungeon_moss"
                v[(x, y, z)] = c
    # lintel with a broken top
    for x in range(w):
        top = 23 if x < 15 else 21 - (x - 15) // 3
        for y in range(d):
            for z in range(15, max(16, top)):
                if 6 <= x < w - 6 and z < 15:
                    continue
                v[(x, y, z)] = "dungeon_stone" if wc.hash01(x, y, z, 2) > 0.2 else "stone"
    clear(v, 6, w - 7, 0, d - 1, 0, 14)  # opening 3 m x 3.75 m
    for x in range(6, w - 6):            # stairs going down: dark steps and a black void
        box(v, x, x, d - 1, d - 1, 0, 14, "black")
    for x in range(w):                   # moss on top
        if wc.hash01(x, 77) < 0.5:
            v[(x, 2, 23 if x < 15 else 21 - (x - 15) // 3)] = "dungeon_moss"
    # fallen blocks
    box(v, -4, -2, -3, -1, 0, 1, "dungeon_stone")
    box(v, w + 1, w + 3, 1, 3, 0, 2, "stone_dark")
    return wc.model("RuinsArch", v, size=B)


def barricade():
    """Wooden barricade that closes the ruins opening (3 m x 3.75 m) until the first quest is done."""
    v = {}
    for x in (-6, 5):
        box(v, x, x, 0, 0, 0, 14, "wood_dark")
    for z in (3, 7, 11):
        box(v, -6, 5, -1, -1, z, z + 1, "plank")
    for i in range(12):                  # diagonal plank
        box(v, -6 + i, -6 + i, -2, -2, 1 + i, 2 + i, "wood")
    return wc.model("RuinsBarricade", v, size=B)


def main():
    vk.reset_scene()
    objs = [
        house("House_A", 24, 20, 11, "roof_red", seed=1),
        house("House_B", 20, 18, 10, "roof_blue", chimney=False, seed=2),
        house("House_C", 28, 22, 18, "roof_red", two_rows=True, seed=3),
        well(), fence(), market_stall(), ruins_arch(), barricade(),
    ]
    for i, o in enumerate(objs):
        o.location.x = i * 10.0  # spread in the .blend only; FBX exports reset nothing else
    for o in objs:
        loc = o.location.copy()
        o.location = (0, 0, 0)
        path = os.path.join(wc.WORLD_MODELS, "world_" + o.name.lower() + ".fbx")
        vk.export_fbx(path, [o])
        wc.report(o, path)
        o.location = loc
    wc.finish("world_village.blend")


main()

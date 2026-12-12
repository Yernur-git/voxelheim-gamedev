"""Voxelheim World — faction camp and story props.

Run from the repository root:
    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/world_camps.py -- [--render <folder outside the repo>]

0.125 m voxels, pivot at the bottom centre, front = Unity +Z (Blender -Y). Exports
Assets/_Project/World/Art/Models/world_<name>.fbx and saves Art/Source/Blender/World/world_camps.blend:
    Banner_Iron   Iron Order standard: steel pole, blue banner with a steel sword, ~3 m
    Banner_Wild   Wildborn totem: wooden pole, ragged green banner, antlers and feathers, ~3 m
    Tent          small canvas A-frame tent, 3 x 3 m, entrance at the front
    Campfire      stone ring with logs, flame in the emissive torch_fire colour
    Crates        stack of supply crates and a barrel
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


def banner_iron():
    v = {}
    box(v, -2, 1, -2, 1, 0, 1, "stone_dark")                 # stone foot
    box(v, -1, 0, -1, 0, 2, 21, "iron_dark")                 # steel pole
    box(v, -2, 1, -2, 1, 2, 2, "iron")                       # collar
    box(v, -7, 6, -2, -2, 20, 20, "iron_dark")               # crossbar
    box(v, -7, -7, -2, -2, 19, 19, "gold")                   # crossbar end caps
    box(v, 6, 6, -2, -2, 19, 19, "gold")
    box(v, -2, 1, -1, 0, 22, 22, "gold")                     # finial: gold ring, steel spear tip
    box(v, -1, 0, -1, 0, 23, 23, "iron")
    # banner: blue field, steel border, swallowtail bottom, steel sword with a gold hilt
    box(v, -6, 5, -2, -2, 6, 19, "cloth_blue")
    clear(v, -1, 0, -2, -2, 6, 8)
    clear(v, -2, 1, -2, -2, 6, 6)
    box(v, -6, -6, -2, -2, 6, 19, "iron")
    box(v, 5, 5, -2, -2, 6, 19, "iron")
    box(v, -6, 5, -2, -2, 19, 19, "iron")
    box(v, -1, 0, -2, -2, 10, 15, "iron")                    # blade
    box(v, -1, -1, -2, -2, 9, 9, "iron")                     # tip
    box(v, -3, 2, -2, -2, 15, 15, "gold")                    # crossguard
    box(v, -1, 0, -2, -2, 16, 16, "wood_dark")               # grip
    box(v, -1, 0, -2, -2, 17, 17, "gold")                    # pommel
    return fixed("Banner_Iron", v)


def banner_wild():
    v = {}
    box(v, -1, 0, -1, 0, 0, 19, "wood_dark")                 # rough wooden pole
    box(v, -2, 1, -2, 1, 0, 0, "wood_dark")                  # root flare
    for z in (3, 13):
        box(v, -2, 1, -2, 1, z, z, "leather")                # lashings
    box(v, -7, 6, -2, -2, 17, 17, "wood")                    # crossbar branch
    box(v, -8, -8, -2, -2, 18, 18, "wood")
    box(v, 7, 7, -2, -2, 16, 16, "wood")
    # ragged green banner with a pale antler rune
    for x in range(-5, 5):
        bottom = 4 if x in (-5, -2, 1, 4) else (6 if x in (-4, -1, 2) else 7)
        box(v, x, x, -2, -2, bottom, 16, "cloth_green")
    box(v, -5, 4, -2, -2, 16, 16, "leaves_dark")             # hem under the branch
    box(v, -1, 0, -2, -2, 8, 12, "bone")                     # rune: stem and antler branches
    for i in range(3):
        v[(-2 - i, -2, 11 + i)] = "bone"
        v[(1 + i, -2, 11 + i)] = "bone"
    v[(-3, -2, 10)] = "bone"
    v[(2, -2, 10)] = "bone"
    # stag skull and antlers on top
    box(v, -1, 0, -2, 0, 19, 21, "bone")
    box(v, -1, -1, -3, -3, 20, 20, "black")                  # eye sockets
    box(v, 0, 0, -3, -3, 20, 20, "black")
    box(v, -1, 0, -3, -3, 19, 19, "bone")                    # snout
    for side in (-1, 1):
        def ax(x):
            return x if side > 0 else -1 - x
        beam = ((1, 21), (2, 21), (2, 22), (3, 22), (4, 22), (4, 23), (5, 23), (5, 24), (6, 24), (6, 25), (6, 26))
        tines = ((2, 23), (2, 24), (4, 24), (4, 25), (7, 24))
        for x, z in beam + tines:
            v[(ax(x), -1, z)] = "bone"
    # hanging feathers on leather cords at the branch ends
    for x in (-7, 6):
        box(v, x, x, -2, -2, 14, 16, "leather")
        box(v, x, x, -2, -2, 11, 13, "white")
        box(v, x, x, -2, -2, 10, 10, "cloth_brown")
    box(v, -6, -6, -2, -2, 12, 13, "white")                  # second feather on the left
    box(v, -6, -6, -2, -2, 11, 11, "cloth_brown")
    return fixed("Banner_Wild", v)


def tent():
    """A-frame along Unity Z, 3 x 3 m footprint (canvas 2.5 m deep plus poles/pegs)."""
    v = {}
    for x in range(-12, 12):
        dx = int(abs(x + 0.5) - 0.5)                         # 0 at the centre .. 11 at the edge
        top = 12 - dx
        box(v, x, x, -10, 9, 0, top, "wall_white")
    for x in range(-12, 12):                                 # darker hem along the ground
        if abs(x + 0.5) > 9:
            box(v, x, x, -10, 9, 0, 0, "sand")
    for y in range(-10, 10, 5):                              # seams across the roof
        for x in range(-12, 12):
            dx = int(abs(x + 0.5) - 0.5)
            v[(x, y, 12 - dx)] = "sand"
    # entrance: dark recessed triangle at the front with the flaps tied back
    for x in range(-5, 5):
        dx = int(abs(x + 0.5) - 0.5)
        for z in range(0, 9 - dx):
            v.pop((x, -10, z), None)
            v.pop((x, -9, z), None)
            v[(x, -8, z)] = "black"
    for x in (-6, 5):
        box(v, x, x, -11, -11, 0, 4, "wall_white")           # tied-back flaps
        v[(x, -11, 2)] = "leather"
    box(v, -1, 0, -12, 10, 13, 13, "wood_dark")              # ridge pole
    box(v, -1, 0, -11, -11, 0, 12, "wood_dark")              # front and back poles
    box(v, -1, 0, 10, 10, 0, 12, "wood_dark")
    clear(v, -1, 0, -11, -11, 0, 0)                          # keep the doorway free at the bottom
    for x in (-13, 12):                                      # pegs at the corners
        for y in (-10, 9):
            box(v, x, x, y, y, 0, 1, "wood")
    return fixed("Tent", v)


def campfire():
    v = {}
    for x in range(-6, 6):
        for y in range(-6, 6):
            r = math.hypot(x + 0.5, y + 0.5)
            if 3.7 <= r <= 5.6:
                if wc.hash01(x, y, 11) < 0.08:
                    continue
                c = "stone" if wc.hash01(x, y, 12) > 0.35 else "stone_dark"
                v[(x, y, 0)] = c
                if wc.hash01(x // 2, y // 2, 13) > 0.4:
                    v[(x, y, 1)] = c
            elif r < 3.7:
                v[(x, y, 0)] = "black"                       # ash bed
    # four logs leaning into the centre (tipi), ends poking out of the flame
    for (x0, y0), c in (((-3, -3), "wood"), ((2, 2), "wood"), ((-3, 2), "wood_dark"), ((2, -3), "wood_dark")):
        for t in range(4):
            x = x0 + (t if x0 < 0 else -t)
            y = y0 + (t if y0 < 0 else -t)
            v[(x, y, 1 + t // 2)] = c
    box(v, -4, 3, -1, -1, 1, 1, "wood_dark")                 # a log lying across
    # flame: emissive torch_fire with yellow tips
    flame = {1: 2.6, 2: 2.2, 3: 1.7, 4: 1.3, 5: 0.9, 6: 0.6}
    for z, r in flame.items():
        for x in range(-3, 3):
            for y in range(-3, 3):
                d = math.hypot(x + 0.5, y + 0.5)
                if d <= r + 0.25 * wc.hash01(x, y, z, 14):
                    v[(x, y, z)] = "torch_fire"
    v[(0, -1, 6)] = "torch_fire"
    v[(0, -1, 7)] = "flower_yellow"
    v[(-1, 0, 6)] = "flower_yellow"
    v[(0, 0, 5)] = "flower_yellow"
    v[(-1, -1, 5)] = "flower_yellow"
    return fixed("Campfire", v)


def crate(v, x0, y0, z0, n, edge="wood_dark"):
    """Crate n^3 voxels, planks with dark edges."""
    box(v, x0, x0 + n - 1, y0, y0 + n - 1, z0, z0 + n - 1, "plank")
    for x in range(x0, x0 + n):
        for y in range(y0, y0 + n):
            for z in range(z0, z0 + n):
                on = (x in (x0, x0 + n - 1)) + (y in (y0, y0 + n - 1)) + (z in (z0, z0 + n - 1))
                if on >= 2:
                    v[(x, y, z)] = edge
    mid = z0 + n // 2
    box(v, x0 + 1, x0 + n - 2, y0, y0, mid, mid, "wood")     # middle slat on the front


def crates():
    v = {}
    crate(v, -9, -3, 0, 6)
    crate(v, -3, -2, 0, 5)
    crate(v, -7, -2, 6, 5)
    crate(v, -2, -1, 5, 4)
    # barrel with iron hoops
    cx, cy = 5.0, 0.0
    for z in range(0, 8):
        r = 2.9 if 1 <= z <= 6 else 2.5
        for x in range(1, 9):
            for y in range(-4, 4):
                if math.hypot(x + 0.5 - cx, y + 0.5 - cy) <= r:
                    c = "iron_dark" if z in (1, 6) else "wood"
                    if z == 7:
                        c = "wood_dark"
                    v[(x, y, z)] = c
    box(v, 4, 5, -1, 0, 8, 8, "wood_dark")                   # bung / lid handle
    # a small sack leaning on the front crate
    box(v, -6, -4, -5, -4, 0, 2, "sand")
    box(v, -5, -5, -5, -4, 3, 3, "leather")
    return wc.model("Crates", v)


def main():
    vk.reset_scene()
    objs = [banner_iron(), banner_wild(), tent(), campfire(), crates()]
    for o in objs:
        path = os.path.join(wc.WORLD_MODELS, "world_" + o.name.lower() + ".fbx")
        vk.export_fbx(path, [o])
        wc.report(o, path)
        print("WORLD_MATERIALS", o.name, ",".join(m.name for m in o.data.materials))
    for i, o in enumerate(objs):
        o.location.x = i * 4.0
    wc.finish("world_camps.blend")

    out = wp.render_dir_from_argv()
    if out:
        for o in objs:
            o.location.x = 0.0
        wp.render_models(objs, out)


main()

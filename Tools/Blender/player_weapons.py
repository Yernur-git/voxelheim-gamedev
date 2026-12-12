"""Voxelheim player weapons: item.sword, item.axe, item.staff (static voxel props).

Run from the repository root:

    "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup ^
        --python Tools/Blender/player_weapons.py -- ^
        --out Assets/_Project/Player/Art/Models/Weapons --blend Art/Source/Blender/Player/player_weapons.blend

Each weapon is exported to its own FBX (player_sword.fbx, player_axe.fbx, player_staff.fbx).
Pivot = centre of the grip. The weapon points along +Z in Blender (+Y in Unity); the axe blade and
the sword edge face +X in Blender. WeaponVisualLibrary (Unity) maps item IDs to these models and
the runtime attaches them to the Hand.R socket of the hero rig.
"""
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = {"--out": "Assets/_Project/Player/Art/Models/Weapons",
            "--blend": "Art/Source/Blender/Player/player_weapons.blend"}
    for i in range(0, len(argv) - 1, 2):
        args[argv[i]] = argv[i + 1]
    return args


def sword():
    v = {}
    v[(0, 0, -2)] = "gold"                         # pommel
    vk.fill(v, (0, 0), (0, 0), (-1, 0), "leather")  # grip
    vk.fill(v, (-1, 1), (0, 0), (1, 1), "iron_dark")  # guard
    vk.fill(v, (0, 0), (0, 0), (2, 6), "iron")     # blade
    v[(0, 0, 7)] = "white"                         # tip highlight
    return v


def axe():
    v = {}
    vk.fill(v, (0, 0), (0, 0), (-2, 5), "wood")    # handle
    v[(0, 0, -3)] = "iron_dark"
    vk.fill(v, (1, 2), (0, 0), (3, 5), "iron_dark")  # head
    vk.fill(v, (3, 3), (0, 0), (2, 6), "iron")     # edge
    v[(-1, 0, 4)] = "iron_dark"                    # back spike
    return v


def staff():
    v = {}
    vk.fill(v, (0, 0), (0, 0), (-4, 7), "wood_dark")  # shaft
    vk.fill(v, (-1, 1), (-1, 1), (8, 8), "gold")      # crown
    vk.fill(v, (-1, 1), (-1, 1), (9, 10), "magic_arcane")
    for x in (-1, 1):
        for y in (-1, 1):
            for z in (9, 10):
                del v[(x, y, z)]                      # rounded orb
    v[(0, 0, 11)] = "magic_arcane"
    for x, y in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        v[(x, y, 9)] = "gold"                         # claws
    return v


def main():
    args = parse_args()
    vk.reset_scene()
    out = args["--out"]
    for name, vox in (("sword", sword()), ("axe", axe()), ("staff", staff())):
        # origin (0.5, 0.5, 0) = centre of the grip column at the boundary between voxels z=-1 and z=0
        obj = vk.voxel_object(name, vox, origin=(0.5, 0.5, 0.0))
        zs = [z for (_, _, z) in vox]
        print(f"PLAYER_WEAPON {name} length_m={(max(zs) - min(zs) + 1) * vk.VOXEL:.3f} "
              f"verts={len(obj.data.vertices)} tris={len(obj.data.polygons) * 2}")
        path = vk.export_fbx(os.path.join(out, f"player_{name}.fbx"), objects=[obj], animated=False)
        print("PLAYER_WEAPON fbx=" + path)
    for i, o in enumerate(bpy.context.scene.objects):
        o.location.x = i * 0.6                        # spread them out in the source file
    vk.save_blend(args["--blend"])


main()

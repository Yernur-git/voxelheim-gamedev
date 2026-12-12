"""Voxelheim World — static village NPCs: the elder (quest giver) and the blacksmith (vendor).

Run from the repository root:
    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/world_npcs.py

0.125 m voxels, ~1.85 m tall, big head, pivot at the feet, facing Unity +Z (Blender -Y).
No rig: NPCs are static meshes with a code-driven idle bob/turn (the hero rig belongs to Player & Combat).
Exports Assets/_Project/World/Art/Models/world_npcelder.fbx and world_npcblacksmith.fbx.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402
import world_common as wc  # noqa: E402
from world_common import box  # noqa: E402


def face(v, z_eyes, skin, brow):
    box(v, -3, 2, -3, 2, z_eyes - 3, z_eyes + 2, skin)           # head 6 x 6 x 6
    box(v, -2, -2, -3, -3, z_eyes, z_eyes, "eye")
    box(v, 1, 1, -3, -3, z_eyes, z_eyes, "eye")
    box(v, -2, -2, -3, -3, z_eyes + 1, z_eyes + 1, brow)
    box(v, 1, 1, -3, -3, z_eyes + 1, z_eyes + 1, brow)
    box(v, -1, 0, -4, -4, z_eyes - 1, z_eyes - 1, skin)          # nose


def elder():
    v = {}
    box(v, -3, -1, -2, 1, 0, 0, "leather")                       # shoes
    box(v, 0, 2, -2, 1, 0, 0, "leather")
    box(v, -4, 3, -2, 2, 1, 3, "cloth_purple")                   # robe hem (wider)
    box(v, -3, 2, -2, 1, 4, 9, "cloth_purple")                   # robe
    box(v, -3, 2, -3, -3, 1, 8, "cloth_blue")                    # front panel
    box(v, -3, 2, -3, 2, 6, 6, "leather")                        # belt
    box(v, -1, 0, -4, -4, 6, 6, "gold")                          # buckle
    box(v, -5, -4, -2, 1, 5, 9, "cloth_purple")                  # sleeves
    box(v, 3, 4, -2, 1, 5, 9, "cloth_purple")
    box(v, -5, -4, -2, -1, 4, 4, "skin_human")                   # hands
    box(v, 3, 4, -2, -1, 4, 4, "skin_human")
    face(v, 12, "skin_human", "white")
    box(v, -3, 2, -3, 2, 15, 15, "white")                        # white hair / cap
    box(v, -3, 2, 2, 2, 10, 15, "white")                         # hair at the back
    box(v, -3, -3, -2, 2, 12, 15, "white")
    box(v, 2, 2, -2, 2, 12, 15, "white")
    box(v, -2, 1, -4, -4, 7, 10, "white")                        # long beard
    box(v, -1, 0, -4, -4, 5, 6, "white")
    box(v, -2, 1, -4, -4, 10, 10, "white")                       # moustache
    box(v, 6, 6, -2, -2, 0, 17, "wood")                          # staff
    box(v, 5, 7, -3, -1, 17, 18, "wood_dark")
    box(v, 6, 6, -2, -2, 19, 19, "magic_arcane")
    box(v, 5, 5, -2, -2, 5, 5, "skin_human")                     # hand on staff
    return wc.model("NpcElder", v)


def blacksmith():
    v = {}
    box(v, -3, -1, -2, 1, 0, 1, "black")                         # boots
    box(v, 0, 2, -2, 1, 0, 1, "black")
    box(v, -3, -1, -2, 1, 2, 5, "cloth_brown")                   # legs
    box(v, 0, 2, -2, 1, 2, 5, "cloth_brown")
    box(v, -4, 3, -2, 2, 6, 10, "white")                         # broad torso, shirt
    box(v, -3, 2, -3, -3, 3, 10, "leather")                      # apron
    box(v, -4, 3, -2, 2, 6, 6, "leather")                        # apron strap / belt
    box(v, -1, 0, -4, -4, 6, 6, "iron")
    box(v, -6, -5, -2, 1, 6, 10, "skin_human")                   # bare strong arms
    box(v, 4, 5, -2, 1, 6, 10, "skin_human")
    box(v, -6, -5, -2, 0, 5, 5, "skin_human")
    box(v, 4, 5, -2, 0, 5, 5, "skin_human")
    box(v, 4, 5, -3, -3, 3, 9, "wood")                           # hammer handle in the right hand
    box(v, 3, 6, -4, -3, 9, 10, "iron_dark")                     # hammer head
    face(v, 13, "skin_human", "hair_black")
    box(v, -3, 2, -3, 2, 16, 16, "hair_black")                   # short hair
    box(v, -3, 2, 2, 2, 12, 16, "hair_black")
    box(v, -2, 1, -4, -4, 10, 11, "hair_black")                  # short beard
    box(v, -3, 2, -3, -3, 15, 15, "cloth_red")                   # headband
    return wc.model("NpcBlacksmith", v)


def main():
    vk.reset_scene()
    objs = [elder(), blacksmith()]
    for o in objs:
        path = os.path.join(wc.WORLD_MODELS, "world_" + o.name.lower() + ".fbx")
        vk.export_fbx(path, [o])
        wc.report(o, path)
    objs[1].location.x = 1.5
    wc.finish("world_npcs.blend")


main()

"""Voxelheim World — faction / ruins NPCs: Captain Aldric, Sylva the Huntress, Scout Tamsin.

Run from the repository root:
    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/world_faction_npcs.py -- [--render <folder outside the repo>]

Same style as world_npcs.py (elder, blacksmith): 0.125 m voxels, big 6 x 6 x 6 head, static mesh
(no rig, the game bobs them with NpcIdle), pivot at the feet centre, facing Unity +Z (Blender -Y).
The body (x -3..2, y -2..1 voxels) is centred on the pivot even where props stick out.

Exports Assets/_Project/World/Art/Models/world_npccaptain.fbx, world_npcranger.fbx,
world_npcscout.fbx and saves Art/Source/Blender/World/world_faction_npcs.blend.
Character's right hand = Blender -X (Unity +X).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402
import world_common as wc  # noqa: E402
import world_preview as wp  # noqa: E402
from world_common import box  # noqa: E402


def face(v, z_eyes, skin, brow):
    """Same head as world_npcs.face: 6 x 6 x 6, eyes on the front (y = -3), nose at y = -4."""
    box(v, -3, 2, -3, 2, z_eyes - 3, z_eyes + 2, skin)
    box(v, -2, -2, -3, -3, z_eyes, z_eyes, "eye")
    box(v, 1, 1, -3, -3, z_eyes, z_eyes, "eye")
    box(v, -2, -2, -3, -3, z_eyes + 1, z_eyes + 1, brow)
    box(v, 1, 1, -3, -3, z_eyes + 1, z_eyes + 1, brow)
    box(v, -1, 0, -4, -4, z_eyes - 1, z_eyes - 1, skin)


def line(v, a, b, colour, overwrite=True):
    """Voxel line from a to b (voxel coordinates, inclusive)."""
    n = int(max(abs(b[i] - a[i]) for i in range(3)) * 2) + 1
    for k in range(n + 1):
        t = k / n
        p = tuple(int(math.floor(a[i] + (b[i] - a[i]) * t + 0.5)) for i in range(3))
        if overwrite or p not in v:
            v[p] = colour


def npc_model(name, v):
    """Pivot at the feet centre: voxel corner (0, 0, 0) is the body centre on the ground."""
    obj = vk.voxel_object(name, v, origin=(0.0, 0.0, 0.0))
    return wc.optimize(obj)


def captain():
    """Captain Aldric, Iron Order: steel plate, blue tabard with a gold cross, short beard,
    open steel helm with a blue crest, sword at the left hip, kite shield on the back."""
    v = {}
    box(v, -3, -1, -3, 1, 0, 0, "iron")                          # sabatons (toe one voxel forward)
    box(v, 0, 2, -3, 1, 0, 0, "iron")
    box(v, -3, -1, -2, 1, 1, 1, "iron")
    box(v, 0, 2, -2, 1, 1, 1, "iron")
    box(v, -3, -1, -2, 1, 2, 4, "iron_dark")                     # greaves
    box(v, 0, 2, -2, 1, 2, 4, "iron_dark")
    box(v, -3, 2, -2, 1, 5, 8, "iron")                           # breastplate
    box(v, -3, 2, -2, 1, 5, 5, "leather")                        # belt
    box(v, -3, 2, -3, -3, 5, 8, "cloth_blue")                    # tabard front
    box(v, -2, 1, -3, -3, 2, 4, "cloth_blue")                    # tabard flap between the legs
    box(v, -3, 2, 2, 2, 5, 8, "cloth_blue")                      # tabard back
    box(v, -2, 1, 2, 2, 2, 4, "cloth_blue")
    box(v, -1, 0, -3, -3, 3, 8, "gold")                          # gold cross emblem
    box(v, -2, 1, -3, -3, 7, 7, "gold")
    box(v, -3, -3, -3, -3, 5, 5, "leather")                      # belt shows at the tabard sides
    box(v, 2, 2, -3, -3, 5, 5, "leather")
    box(v, -5, -4, -2, 1, 4, 7, "iron_dark")                     # arms (mail and plate)
    box(v, 3, 4, -2, 1, 4, 7, "iron_dark")
    box(v, -5, -4, -2, 0, 3, 3, "iron")                          # gauntlets
    box(v, 3, 4, -2, 0, 3, 3, "iron")
    box(v, -6, -3, -3, 2, 8, 9, "iron")                          # broad pauldrons
    box(v, 2, 5, -3, 2, 8, 9, "iron")
    box(v, -6, -4, -3, 2, 8, 8, "iron_dark")                     # pauldron rims
    box(v, 3, 5, -3, 2, 8, 8, "iron_dark")
    box(v, -6, -6, -3, -3, 9, 9, "gold")                         # gold rivets
    box(v, 5, 5, -3, -3, 9, 9, "gold")
    # sword in its scabbard at the left hip (Blender +X), behind the arm
    box(v, 3, 3, 2, 2, 0, 0, "iron")                             # chape
    box(v, 3, 3, 2, 2, 1, 3, "leather")                          # scabbard
    box(v, 3, 4, 2, 2, 4, 4, "gold")                             # crossguard
    box(v, 3, 3, 2, 2, 5, 6, "wood_dark")                        # grip
    box(v, 3, 3, 2, 2, 7, 7, "gold")                             # pommel
    # kite shield on the back: blue field, steel rim, gold cross
    for z in range(2, 10):
        half = 3 if z >= 5 else (2 if z >= 3 else 1)
        box(v, -half, half - 1, 3, 3, z, z, "cloth_blue")
        v[(-half, 3, z)] = "iron"
        v[(half - 1, 3, z)] = "iron"
    box(v, -3, 2, 3, 3, 9, 9, "iron")
    box(v, -1, 0, 4, 4, 3, 8, "gold")
    box(v, -2, 1, 4, 4, 6, 6, "gold")
    # head: face, short brown beard, open steel helm (face opening) with a blue crest
    face(v, 12, "skin_human", "hair_brown")
    box(v, -2, 1, -4, -4, 9, 9, "hair_brown")                    # short beard
    box(v, -2, -2, -4, -4, 10, 10, "hair_brown")
    box(v, 1, 1, -4, -4, 10, 10, "hair_brown")
    box(v, -3, -3, -3, -3, 9, 10, "hair_brown")                  # sideburns
    box(v, 2, 2, -3, -3, 9, 10, "hair_brown")
    box(v, -3, 2, -3, 2, 15, 15, "iron")                         # helm cap
    box(v, -3, -3, -2, 2, 10, 14, "iron")                        # helm sides and back
    box(v, 2, 2, -2, 2, 10, 14, "iron")
    box(v, -3, 2, 2, 2, 10, 14, "iron")
    box(v, -3, -3, -3, -3, 11, 14, "iron")                       # cheek guards
    box(v, 2, 2, -3, -3, 11, 14, "iron")
    box(v, -3, 2, -3, -3, 14, 14, "iron_dark")                   # brow band
    box(v, -3, 2, -3, -3, 15, 15, "iron_dark")
    box(v, -1, 0, -2, 2, 16, 16, "cloth_blue")                   # crest
    box(v, -1, 0, 3, 3, 12, 16, "cloth_blue")                    # crest tail
    return npc_model("NpcCaptain", v)


def ranger():
    """Sylva the Huntress, Wildborn: green hooded cloak, leather, bow slung across the back,
    quiver with red-tipped fletchings over the right shoulder."""
    v = {}
    box(v, -3, -1, -3, 1, 0, 0, "wood_dark")                     # boots
    box(v, 0, 2, -3, 1, 0, 0, "wood_dark")
    box(v, -3, -1, -2, 1, 1, 2, "wood_dark")
    box(v, 0, 2, -2, 1, 1, 2, "wood_dark")
    box(v, -3, -1, -2, 1, 3, 4, "cloth_brown")                   # trousers
    box(v, 0, 2, -2, 1, 3, 4, "cloth_brown")
    box(v, -3, 2, -2, 1, 5, 8, "leather")                        # leather jerkin
    box(v, -2, 1, -3, -3, 3, 4, "leather")                       # jerkin skirt (front)
    box(v, -3, 2, -2, 1, 5, 5, "wood_dark")                      # belt
    box(v, -1, -1, -3, -3, 5, 5, "iron")                         # buckle
    box(v, -3, -3, -3, -3, 6, 8, "cloth_green")                  # cloak edges framing the chest
    box(v, 2, 2, -3, -3, 6, 8, "cloth_green")
    box(v, 1, 1, -4, -4, 3, 5, "leather")                        # knife at the left hip
    box(v, 1, 1, -4, -4, 6, 6, "iron_dark")
    box(v, -5, -4, -2, 1, 5, 8, "cloth_green")                   # cloak over the arms
    box(v, 3, 4, -2, 1, 5, 8, "cloth_green")
    box(v, -5, -4, -2, 0, 4, 4, "leather")                       # bracers
    box(v, 3, 4, -2, 0, 4, 4, "leather")
    box(v, -5, -4, -2, -1, 3, 3, "skin_elf")                     # hands
    box(v, 3, 4, -2, -1, 3, 3, "skin_elf")
    # long cloak at the back with a ragged hem
    box(v, -4, 3, 2, 3, 1, 8, "cloth_green")
    for x in range(-4, 4):
        cut = int(wc.hash01(x, 41) * 3)
        for z in range(1, 1 + cut):
            v.pop((x, 2, z), None)
            v.pop((x, 3, z), None)
    # head and hood
    face(v, 12, "skin_elf", "hair_blond")
    box(v, -3, 2, -3, -3, 14, 14, "hair_blond")                  # fringe under the hood
    box(v, -3, -3, -3, -3, 11, 13, "hair_blond")
    box(v, 2, 2, -3, -3, 11, 13, "hair_blond")
    box(v, -4, 3, -4, 3, 15, 15, "cloth_green")                  # hood top
    box(v, -4, -4, -3, 3, 9, 14, "cloth_green")                  # hood sides and back
    box(v, 3, 3, -3, 3, 9, 14, "cloth_green")
    box(v, -3, 2, 3, 3, 9, 14, "cloth_green")
    box(v, -4, 3, -4, -4, 15, 15, "leaves_dark")                 # hood brim
    box(v, -4, -4, -4, -4, 11, 14, "leaves_dark")
    box(v, 3, 3, -4, -4, 11, 14, "leaves_dark")
    box(v, -2, 1, 1, 4, 16, 16, "cloth_green")                   # pointed hood tip falling back
    box(v, -1, 0, 4, 5, 13, 16, "cloth_green")
    # bow slung diagonally across the back: limbs bend away from the body, string close to it
    a, b = (5.0, 5.0, 1.0), (-6.0, 5.0, 15.0)
    steps = 80
    for k in range(steps + 1):
        t = k / steps
        bulge = math.sin(math.pi * t) * 2.4
        p = (a[0] + (b[0] - a[0]) * t, a[1] + bulge, a[2] + (b[2] - a[2]) * t)
        v[tuple(int(math.floor(c + 0.5)) for c in p)] = "leather" if 0.44 <= t <= 0.56 else "wood"
    line(v, (5, 5, 1), (-6, 5, 15), "white", overwrite=False)    # string
    # quiver over the right shoulder (Blender -X), fletchings above the shoulder
    line(v, (1, 4, 4), (-4, 4, 12), "leather")
    line(v, (2, 4, 4), (-3, 4, 12), "leather")
    for i, (x, y) in enumerate(((-5, 4), (-4, 4), (-3, 4), (-4, 5))):
        v[(x, y, 13 + (i % 2))] = "white"
        v[(x, y, 14 + (i % 2))] = "flower_red"
    return npc_model("NpcRanger", v)


def scout():
    """Scout Tamsin: light travel clothes, short grey cloak, red scarf, ginger hair, raised lantern
    in the left hand, spyglass at the belt, bedroll on her back."""
    v = {}
    box(v, -3, -1, -3, 1, 0, 0, "wood_dark")                     # tall boots
    box(v, 0, 2, -3, 1, 0, 0, "wood_dark")
    box(v, -3, -1, -2, 1, 1, 2, "wood_dark")
    box(v, 0, 2, -2, 1, 1, 2, "wood_dark")
    box(v, -3, -1, -2, 1, 3, 3, "dirt")                          # trousers
    box(v, 0, 2, -2, 1, 3, 3, "dirt")
    box(v, -3, 2, -2, 1, 4, 8, "sand")                           # light tunic
    box(v, -3, 2, -3, -3, 4, 7, "leather")                       # open leather vest
    box(v, -1, 0, -3, -3, 5, 7, "sand")
    box(v, -3, 2, -3, 1, 4, 4, "leather")                        # belt
    box(v, -1, 0, -3, -3, 4, 4, "iron")
    # spyglass at the right hip (Blender -X)
    box(v, -4, -4, -2, 1, 2, 2, "gold")
    box(v, -4, -4, -3, -3, 2, 2, "iron_dark")
    box(v, -4, -4, 2, 2, 2, 2, "iron_dark")
    box(v, -4, -4, -1, -1, 3, 3, "leather")                      # strap to the belt
    # arms: right arm down, left arm forward holding a lantern
    box(v, -5, -4, -2, 1, 5, 8, "stone")                         # grey cloak over the right arm
    box(v, -5, -4, -2, -1, 4, 4, "skin_human")
    box(v, 3, 4, -2, 1, 6, 8, "stone")                           # left shoulder
    box(v, 3, 4, -4, -1, 6, 6, "sand")                           # forearm forward
    box(v, 3, 4, -5, -5, 6, 6, "skin_human")                     # hand
    box(v, 3, 4, -6, -6, 5, 5, "iron_dark")                      # lantern hook
    box(v, 3, 4, -7, -6, 4, 4, "iron_dark")                      # lantern cap
    box(v, 3, 4, -7, -6, 2, 3, "torch_fire")                     # glowing glass
    box(v, 3, 4, -7, -6, 1, 1, "iron_dark")                      # lantern base
    # short grey cloak at the back and a bedroll on top of a small pack
    box(v, -4, 3, 2, 2, 3, 8, "stone")
    for x in range(-4, 4):
        if wc.hash01(x, 52) < 0.4:
            v.pop((x, 2, 3), None)
    box(v, -2, 1, 3, 4, 3, 6, "leather")                         # pack
    box(v, -2, 1, 5, 5, 4, 5, "cloth_brown")                     # pack pocket
    box(v, -5, 4, 3, 4, 7, 8, "wall_white")                      # bedroll
    box(v, -3, -3, 3, 4, 7, 8, "leather")                        # straps
    box(v, 2, 2, 3, 4, 7, 8, "leather")
    # red scarf around the neck, one end flying back
    box(v, -4, 3, -4, 3, 8, 8, "cloth_red")
    box(v, -3, 2, -4, 2, 9, 9, "cloth_red")
    box(v, 1, 2, -5, -5, 5, 8, "cloth_red")                      # front end
    box(v, -3, -2, 4, 4, 8, 9, "cloth_red")                      # back end
    box(v, -4, -3, 5, 6, 8, 8, "cloth_red")
    # head, ginger hair with a short ponytail
    face(v, 12, "skin_human", "ore_rust")
    box(v, -3, 2, -3, 2, 15, 15, "ore_rust")
    box(v, -3, 2, 2, 2, 11, 15, "ore_rust")
    box(v, -3, -3, -2, 2, 12, 15, "ore_rust")
    box(v, 2, 2, -2, 2, 12, 15, "ore_rust")
    box(v, -3, 0, -3, -3, 14, 14, "ore_rust")                    # side-swept fringe
    box(v, -1, 0, 3, 3, 11, 14, "ore_rust")                      # ponytail
    box(v, -1, 0, 4, 4, 9, 12, "ore_rust")
    box(v, -1, 0, 3, 3, 13, 13, "cloth_red")                     # hair tie
    return npc_model("NpcScout", v)


def import_existing(name):
    """Import an existing NPC FBX for the comparison lineup (render only)."""
    path = os.path.join(wc.WORLD_MODELS, name)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before and o.type == "MESH"]
    return new[0] if new else None


def main():
    vk.reset_scene()
    objs = [captain(), ranger(), scout()]
    for o in objs:
        path = os.path.join(wc.WORLD_MODELS, "world_" + o.name.lower() + ".fbx")
        vk.export_fbx(path, [o])
        wc.report(o, path)
        print("WORLD_MATERIALS", o.name, ",".join(m.name for m in o.data.materials))
    for i, o in enumerate(objs):
        o.location.x = i * 1.5
    wc.finish("world_faction_npcs.blend")

    out = wp.render_dir_from_argv()
    if out:
        for o in objs:
            o.location.x = 0.0
        wp.render_models(objs, out)
        elder = import_existing("world_npcelder.fbx")
        smith = import_existing("world_npcblacksmith.fbx")
        lineup = [o for o in (elder, smith) if o] + objs
        wp.render_lineup(lineup, os.path.join(out, "world_npcs_lineup_10m.png"))
        wp.render_lineup(lineup, os.path.join(out, "world_npcs_lineup_close.png"), distance=6.0, eye_height=1.4)


import bpy  # noqa: E402  (after voxel_kit so the module order matches the other world scripts)

main()

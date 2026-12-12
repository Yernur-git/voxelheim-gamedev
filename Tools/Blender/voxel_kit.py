"""Voxelheim shared voxel kit for headless Blender scripts.

Import it from any Tools/Blender/<area>_*.py script:

    import os, sys
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import voxel_kit as vk

Run scripts from the repository root:

    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/<area>_<asset>.py -- <args>

Shared conventions (whole team):
- 1 Blender unit = 1 metre = 1 Unity unit. Z up in Blender; FBX export converts to Unity Y up.
- Characters and props use VOXEL = 0.125 m; buildings and terrain may use 0.25-1.0 m voxels.
  A human is about 14-15 character voxels (~1.8 m) tall, with a slightly large head.
- Pivot at the bottom centre of a model (feet of a character).
- Colours come only from PALETTE (one material per colour, named VX_<name>) so every
  system shares one look: bright, flat, saturated medieval voxel fantasy.
- Hidden faces between voxels are removed; flat shading; no textures.
- Designs are original. Do not recreate characters, creatures, items or art of existing games.
"""
import os

import bpy

VOXEL = 0.125

# sRGB hex colours. Add new colours here (shared file) instead of inventing local ones.
PALETTE = {
    # nature
    "grass": "5FB83A", "grass_dark": "3E8A2C", "dirt": "8A5A33", "sand": "E3C88A",
    "stone": "8E8E99", "stone_dark": "5F5F6B", "water": "3FA7E0", "snow": "F2F5F7",
    "leaves": "4CAF3F", "leaves_dark": "2F7D32", "flower_red": "E2483D", "flower_yellow": "F5D547",
    "wood": "9A6332", "wood_dark": "6B4224", "plank": "C08A4E", "ore_rust": "B5652B",
    # buildings
    "roof_red": "C0432F", "roof_blue": "3B6FB6", "wall_white": "EDE3CF", "dungeon_stone": "4B4F5C",
    "dungeon_moss": "4E6B3A", "torch_fire": "FF9A1F",
    # characters
    "skin_human": "F0C29A", "skin_elf": "F5D7B8", "skin_orc": "6FA34A", "skin_goblin": "8CBF3F",
    "hair_brown": "5A3A22", "hair_blond": "E8C766", "hair_black": "2B2622", "eye": "1E1E24",
    "white": "F4F4F0", "black": "26262B", "bone": "E8DFC6",
    "cloth_red": "C8382E", "cloth_blue": "2F6FC0", "cloth_green": "3C8F45", "cloth_brown": "7A4E2A",
    "cloth_purple": "7A4FB0", "leather": "8B5A2B",
    # metal and magic
    "iron": "B9C0C9", "iron_dark": "707884", "gold": "F2C230",
    "magic_fire": "FF7A1A", "magic_heal": "6BE38C", "magic_arcane": "8E7CF0",
}

# Face directions: neighbour offset and 4 corners (counter-clockwise seen from outside).
_FACES = [
    ((1, 0, 0), [(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)]),
    ((-1, 0, 0), [(0, 1, 0), (0, 0, 0), (0, 0, 1), (0, 1, 1)]),
    ((0, 1, 0), [(1, 1, 0), (0, 1, 0), (0, 1, 1), (1, 1, 1)]),
    ((0, -1, 0), [(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)]),
    ((0, 0, 1), [(0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)]),
    ((0, 0, -1), [(0, 1, 0), (1, 1, 0), (1, 0, 0), (0, 0, 0)]),
]
_UV = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]


def _srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def color(name):
    """Linear RGBA of a palette colour."""
    h = PALETTE[name]
    return tuple(_srgb_to_linear(int(h[i:i + 2], 16) / 255.0) for i in (0, 2, 4)) + (1.0,)


def reset_scene():
    """Empty factory scene in metres."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    return scene


def material(name):
    """Get or create the shared material VX_<name> for a palette colour."""
    mat_name = "VX_" + name
    mat = bpy.data.materials.get(mat_name)
    if mat is None:
        mat = bpy.data.materials.new(mat_name)
        mat.use_nodes = True
        bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = color(name)
        bsdf.inputs["Roughness"].default_value = 0.9
        mat.diffuse_color = color(name)
    return mat


def fill(voxels, x_range, y_range, z_range, colour):
    """Fill an inclusive box of voxel coordinates with a palette colour."""
    for x in range(x_range[0], x_range[1] + 1):
        for y in range(y_range[0], y_range[1] + 1):
            for z in range(z_range[0], z_range[1] + 1):
                voxels[(x, y, z)] = colour
    return voxels


def voxel_object(name, voxels, size=VOXEL, origin=(0.0, 0.0, 0.0), location=(0.0, 0.0, 0.0), collection=None):
    """Build one mesh object from {(x, y, z): palette_name} (voxel units, Z up).

    `origin` is the voxel-space point that becomes the object origin, e.g. (0, 0, 0) puts the
    corner of voxel (0,0,0) at the origin; use (cx + 0.5, cy + 0.5, 0) to centre on a column.
    Hidden faces are removed, shading is flat, one material slot per used colour.
    """
    for c in set(voxels.values()):
        if c not in PALETTE:
            raise KeyError(f"Colour '{c}' is not in voxel_kit.PALETTE")

    colours = sorted(set(voxels.values()))
    slot = {c: i for i, c in enumerate(colours)}
    verts, faces, face_mat = [], [], []
    for (x, y, z), c in sorted(voxels.items()):
        for (dx, dy, dz), corners in _FACES:
            if (x + dx, y + dy, z + dz) in voxels:
                continue
            base = len(verts)
            for cx, cy, cz in corners:
                verts.append(((x + cx - origin[0]) * size, (y + cy - origin[1]) * size, (z + cz - origin[2]) * size))
            faces.append((base, base + 1, base + 2, base + 3))
            face_mat.append(slot[c])

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        for corner, loop_index in enumerate(poly.loop_indices):
            uv_layer.data[loop_index].uv = _UV[corner]
    for poly, m in zip(mesh.polygons, face_mat):
        poly.material_index = m
        poly.use_smooth = False
    for c in colours:
        mesh.materials.append(material(c))

    obj = bpy.data.objects.new(name, mesh)
    obj.location = location
    (collection or bpy.context.scene.collection).objects.link(obj)
    return obj


def parent_to_bone(obj, armature_obj, bone_name):
    """Rigidly attach a mesh to a bone, keeping its current world placement (rigid voxel parts)."""
    bpy.context.view_layer.update()
    world = obj.matrix_world.copy()
    obj.parent = armature_obj
    obj.parent_type = "BONE"
    obj.parent_bone = bone_name
    bpy.context.view_layer.update()
    obj.matrix_world = world
    return obj


def save_blend(path):
    path = os.path.abspath(path)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=path)


def export_fbx(path, objects=None, animated=False):
    """Export to FBX with Unity-friendly settings (scale 1, Y up, no -90 deg rotation).

    Export BEFORE save_blend(): an unsaved scene keeps local absolute paths out of the FBX.
    With animated=True every action is exported as its own take (Unity animation clip named
    after the action), so create one action per clip: Idle, Run, Attack, ...
    """
    path = os.path.abspath(path)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    targets = objects if objects is not None else list(bpy.context.scene.objects)
    for o in targets:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={"ARMATURE", "MESH", "EMPTY"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=not animated,  # baking space transform breaks armature animation
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        bake_anim=animated,
        bake_anim_use_all_actions=animated,
        bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True,
        path_mode="AUTO",
    )
    return path

"""Voxelheim — build a small test voxel model (a tree) and export it to FBX for Unity.

Run headless (no UI), from the repository root:

    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/create_voxel_test_asset.py -- ^
        --fbx Assets/_Project/Art/Models/Voxel/VoxelTree.fbx ^
        --blend Art/Source/Blender/VoxelTree.blend

Conventions (shared by the whole team):
- 1 voxel = 1 Blender unit = 1 metre in Unity.
- Pivot at the bottom centre of the model.
- Only faces between a voxel and empty space are generated (no hidden inner faces).
- Flat shading: every face has its own 4 vertices.
- One material per voxel type; colours live on the Principled BSDF base colour.
"""
import argparse
import os
import sys

import bpy

# ---------------------------------------------------------------- arguments
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
parser = argparse.ArgumentParser(description="Create the Voxelheim test voxel tree")
parser.add_argument("--fbx", required=True, help="Output FBX path")
parser.add_argument("--blend", default=None, help="Optional output .blend source path")
args = parser.parse_args(argv)

# ---------------------------------------------------------------- voxel data
WOOD, LEAVES = 1, 2
MATERIALS = {  # type -> (material name, linear RGBA base colour)
    WOOD: ("M_Voxel_Wood", (0.30, 0.16, 0.06, 1.0)),
    LEAVES: ("M_Voxel_Leaves", (0.10, 0.45, 0.08, 1.0)),
}

voxels = {}  # (x, y, z) in Blender space (Z up) -> type
for z in range(0, 5):                      # trunk, 5 voxels high
    voxels[(0, 0, z)] = WOOD
for z in range(3, 6):                      # leaf crown 5x5 with cut corners
    for x in range(-2, 3):
        for y in range(-2, 3):
            if abs(x) == 2 and abs(y) == 2:
                continue
            voxels.setdefault((x, y, z), LEAVES)
for x in range(-1, 2):                     # top 3x3 cap + tip
    for y in range(-1, 2):
        voxels[(x, y, 6)] = LEAVES
voxels[(0, 0, 7)] = LEAVES

# ---------------------------------------------------------------- mesh build
# For each face direction: neighbour offset and the 4 corner offsets (CCW seen from outside).
FACES = [
    ((1, 0, 0), [(1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)]),
    ((-1, 0, 0), [(0, 1, 0), (0, 0, 0), (0, 0, 1), (0, 1, 1)]),
    ((0, 1, 0), [(1, 1, 0), (0, 1, 0), (0, 1, 1), (1, 1, 1)]),
    ((0, -1, 0), [(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)]),
    ((0, 0, 1), [(0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)]),
    ((0, 0, -1), [(0, 1, 0), (1, 1, 0), (1, 0, 0), (0, 0, 0)]),
]
UV = [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]
PIVOT = (-0.5, -0.5, 0.0)  # puts the trunk centre at the origin, bottom at z = 0

verts, faces, face_mat = [], [], []
mat_slot = {t: i for i, t in enumerate(sorted(MATERIALS))}
for (x, y, z), vtype in sorted(voxels.items()):
    for (dx, dy, dz), corners in FACES:
        if (x + dx, y + dy, z + dz) in voxels:
            continue  # hidden face between two solid voxels
        base = len(verts)
        for cx, cy, cz in corners:
            verts.append((x + cx + PIVOT[0], y + cy + PIVOT[1], z + cz + PIVOT[2]))
        faces.append((base, base + 1, base + 2, base + 3))
        face_mat.append(mat_slot[vtype])

# ---------------------------------------------------------------- scene
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = "METRIC"
scene.unit_settings.scale_length = 1.0

mesh = bpy.data.meshes.new("VoxelTree")
mesh.from_pydata(verts, [], faces)
mesh.update()

uv_layer = mesh.uv_layers.new(name="UVMap")
for poly in mesh.polygons:
    for corner, loop_index in enumerate(poly.loop_indices):
        uv_layer.data[loop_index].uv = UV[corner]
for poly, m in zip(mesh.polygons, face_mat):
    poly.material_index = m
    poly.use_smooth = False

for vtype in sorted(MATERIALS):
    name, colour = MATERIALS[vtype]
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = colour
    bsdf.inputs["Roughness"].default_value = 0.9
    mat.diffuse_color = colour  # viewport colour
    mesh.materials.append(mat)

obj = bpy.data.objects.new("VoxelTree", mesh)
scene.collection.objects.link(obj)
bpy.context.view_layer.objects.active = obj
obj.select_set(True)

# ---------------------------------------------------------------- export / save
# Export the FBX BEFORE saving the .blend: the FBX exporter records the path of
# the currently open .blend file, and an unsaved file keeps the developer's
# local absolute path out of the committed FBX.
os.makedirs(os.path.dirname(os.path.abspath(args.fbx)), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=os.path.abspath(args.fbx),
    use_selection=True,
    object_types={"MESH"},
    apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_ALL",  # Unity gets scale 1, no 100x factor
    axis_forward="-Z",
    axis_up="Y",
    bake_space_transform=True,            # no -90 degree X rotation in Unity
    mesh_smooth_type="FACE",
    use_mesh_modifiers=True,
    add_leaf_bones=False,
    bake_anim=False,
    path_mode="AUTO",
)

if args.blend:
    os.makedirs(os.path.dirname(os.path.abspath(args.blend)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args.blend))

xs = [v[0] for v in verts]; ys = [v[1] for v in verts]; zs = [v[2] for v in verts]
print(f"VOXEL_EXPORT_OK voxels={len(voxels)} faces={len(faces)} verts={len(verts)} "
      f"materials={len(mesh.materials)} size_xyz=({max(xs)-min(xs):.1f}, {max(ys)-min(ys):.1f}, {max(zs)-min(zs):.1f}) "
      f"fbx={os.path.abspath(args.fbx)}")

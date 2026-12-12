"""World & Quests helpers shared by Tools/Blender/world_*.py (owner: World & Quests).

Builds on the shared voxel_kit (read-only). Adds:
- argument parsing for the repo-root output folders,
- `optimize()` that merges coplanar faces of one colour (fewer triangles, same look),
- `export_each()` that writes one FBX per object and reports vertex/triangle counts,
- a small voxel "brush" API for props.

Coordinate reminder (FBX export of voxel_kit): Unity = (-bx, bz, -by). So a model that should face
Unity +Z must face Blender -Y. Pivot at the bottom centre.
"""
import math
import os
import sys

import bmesh
import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
WORLD_MODELS = os.path.join(REPO, "Assets", "_Project", "World", "Art", "Models")
DUNGEON_MODELS = os.path.join(REPO, "Assets", "_Project", "Dungeons", "Art", "Models")
BLEND_DIR = os.path.join(REPO, "Art", "Source", "Blender", "World")


def optimize(obj):
    """Weld vertices, merge coplanar faces of the same material, triangulate. Flat shading kept."""
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(0.5), use_dissolve_boundaries=False,
                             verts=bm.verts, edges=bm.edges, delimit={"MATERIAL"})
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    for f in bm.faces:
        f.smooth = False
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return obj


def stats(obj):
    mesh = obj.data
    tris = sum(len(p.vertices) - 2 for p in mesh.polygons)
    return len(mesh.vertices), tris


def dims(obj):
    xs = [v.co.x for v in obj.data.vertices]
    ys = [v.co.y for v in obj.data.vertices]
    zs = [v.co.z for v in obj.data.vertices]
    return (max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs))


def report(obj, path):
    v, t = stats(obj)
    d = dims(obj)
    print(f"WORLD_ASSET {os.path.relpath(path, REPO)} object={obj.name} verts={v} tris={t} "
          f"size_m=({d[0]:.2f} x {d[1]:.2f} x {d[2]:.2f})")


def export_each(objects, folder, prefix="world_"):
    """One FBX per object: <folder>/<prefix><object name lowercase>.fbx."""
    for obj in objects:
        path = os.path.join(folder, prefix + obj.name.lower() + ".fbx")
        vk.export_fbx(path, [obj])
        report(obj, path)


def model(name, voxels, size=vk.VOXEL, center=True, location=(0.0, 0.0, 0.0), do_optimize=True, origin_z=None):
    """voxel_kit object with pivot at the bottom centre of its voxel bounds (or at origin_z), then optimized."""
    xs = [k[0] for k in voxels]
    ys = [k[1] for k in voxels]
    zs = [k[2] for k in voxels]
    origin = ((min(xs) + max(xs) + 1) / 2.0, (min(ys) + max(ys) + 1) / 2.0, min(zs) if origin_z is None else origin_z) if center else (0, 0, 0)
    obj = vk.voxel_object(name, voxels, size=size, origin=origin, location=location)
    if do_optimize:
        optimize(obj)
    return obj


def box(v, x0, x1, y0, y1, z0, z1, colour):
    """Inclusive box fill (wrapper of voxel_kit.fill that accepts reversed ranges)."""
    return vk.fill(v, (min(x0, x1), max(x0, x1)), (min(y0, y1), max(y0, y1)), (min(z0, z1), max(z0, z1)), colour)


def clear(v, x0, x1, y0, y1, z0, z1):
    for x in range(min(x0, x1), max(x0, x1) + 1):
        for y in range(min(y0, y1), max(y0, y1) + 1):
            for z in range(min(z0, z1), max(z0, z1) + 1):
                v.pop((x, y, z), None)
    return v


def hash01(*args):
    """Deterministic pseudo-random 0..1 from integers (no random module state)."""
    h = 2166136261
    for a in args:
        h = ((h ^ (int(a) & 0xFFFFFFFF)) * 16777619) & 0xFFFFFFFF
    h ^= h >> 13
    h = (h * 1274126177) & 0xFFFFFFFF
    return (h & 0xFFFFFF) / float(0xFFFFFF)


def finish(blend_name):
    """Save the .blend source (always after the FBX exports)."""
    vk.save_blend(os.path.join(BLEND_DIR, blend_name))
    print("WORLD_BLEND", os.path.relpath(os.path.join(BLEND_DIR, blend_name), REPO))

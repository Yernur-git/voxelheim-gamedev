"""World & Quests preview renders for Tools/Blender/world_*.py (renders go OUTSIDE the repo).

Used by world_faction_npcs.py, world_camps.py and world_dungeon_props.py when they get
`-- --render <folder>`. Call render_models() AFTER the FBX exports and the .blend save: it adds
lights, cameras, a ground plane and preview-only emission to the scene, none of which must be saved.

Each model is shown three times in one PNG (front three-quarter, side, back three-quarter) with an
orthographic camera. render_lineup() shows several models from a perspective camera at a distance
(readability check, e.g. NPCs at 10 m with a 60 degree vertical field of view).
"""
import math
import os
import sys

import bpy
from mathutils import Vector


def render_dir_from_argv():
    """Return the folder after `--render` in the arguments after `--`, or None."""
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "--render" in argv:
        i = argv.index("--render")
        if i + 1 < len(argv):
            return os.path.abspath(argv[i + 1])
    return None


def _lin(hex_colour):
    out = []
    for i in (0, 2, 4):
        c = int(hex_colour[i:i + 2], 16) / 255.0
        out.append(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4)
    return (*out, 1.0)


def setup(res=(1600, 900)):
    sc = bpy.context.scene
    try:
        sc.render.engine = "BLENDER_EEVEE"
    except TypeError:
        sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    try:
        sc.eevee.taa_render_samples = 32
    except AttributeError:
        pass
    try:
        sc.view_settings.view_transform = "Standard"
    except TypeError:
        pass

    world = bpy.data.worlds.new("Preview_World")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = _lin("A8C8E8")
    bg.inputs["Strength"].default_value = 0.9

    sun_data = bpy.data.lights.new("Preview_Sun", "SUN")
    sun_data.energy = 3.5
    sun_data.angle = math.radians(5.0)
    sun = bpy.data.objects.new("Preview_Sun", sun_data)
    sun.rotation_euler = (math.radians(45), 0.0, math.radians(-35))
    sc.collection.objects.link(sun)

    # ground plane (preview only, not a palette material)
    mesh = bpy.data.meshes.new("Preview_Ground")
    s = 200.0
    mesh.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
    mat = bpy.data.materials.new("Preview_GroundMat")
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = _lin("7A8A6A")
    bsdf.inputs["Roughness"].default_value = 1.0
    mesh.materials.append(mat)
    ground = bpy.data.objects.new("Preview_Ground", mesh)
    sc.collection.objects.link(ground)

    # emissive palette colours glow like in Unity (torch_fire x2.5, magic_* x1.2)
    for m in bpy.data.materials:
        if m.name == "VX_torch_fire" or m.name.startswith("VX_magic_"):
            bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
            bsdf.inputs["Emission Color"].default_value = bsdf.inputs["Base Color"].default_value
            bsdf.inputs["Emission Strength"].default_value = 2.5 if m.name == "VX_torch_fire" else 1.5
    return ground


def _camera(name, ortho=True):
    data = bpy.data.cameras.new(name)
    data.type = "ORTHO" if ortho else "PERSP"
    data.clip_end = 500.0
    cam = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(cam)
    return cam


def _aim(cam, location, target):
    cam.location = location
    cam.rotation_euler = (Vector(target) - Vector(location)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.view_layer.update()


def _render(cam, path):
    sc = bpy.context.scene
    sc.camera = cam
    os.makedirs(os.path.dirname(path), exist_ok=True)
    sc.render.filepath = path
    sc.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)
    print("WORLD_RENDER", path)


def _bbox_world(objs):
    pts = []
    for o in objs:
        pts += [o.matrix_world @ Vector(c) for c in o.bound_box]
    return pts


def render_models(objects, folder, yaws=(-30.0, 90.0, 150.0), elevation=22.0):
    """One PNG per object: <folder>/<prefix><name>.png, three linked copies turned by `yaws` (degrees)."""
    ground = setup()
    sc = bpy.context.scene
    for o in objects:
        o.hide_render = True
    for obj in objects:
        d = max(obj.dimensions.x, obj.dimensions.y, 0.5)
        copies = []
        for i, yaw in enumerate(yaws):
            c = obj.copy()  # linked mesh data
            sc.collection.objects.link(c)
            c.hide_render = False
            c.location = (i * d * 1.45, 0.0, 0.0)
            c.rotation_euler = (0.0, 0.0, math.radians(yaw))
            copies.append(c)
        bpy.context.view_layer.update()
        cam = _camera("Preview_Cam_" + obj.name)
        pts = _bbox_world(copies)
        centre = sum(pts, Vector()) / len(pts)
        el = math.radians(elevation)
        direction = Vector((0.0, -math.cos(el), math.sin(el)))  # camera looks at Unity +Z face (Blender -Y)
        _aim(cam, centre + direction * 60.0, centre)
        inv = cam.matrix_world.inverted()
        local = [inv @ p for p in pts]
        xs = [p.x for p in local]
        ys = [p.y for p in local]
        w, h = max(xs) - min(xs), max(ys) - min(ys)
        shift = cam.matrix_world.to_3x3() @ Vector(((max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2, 0))
        cam.location = cam.location + shift
        aspect = sc.render.resolution_x / sc.render.resolution_y
        cam.data.ortho_scale = max(w, h * aspect) * 1.12
        _render(cam, os.path.join(folder, "world_" + obj.name.lower() + ".png"))
        for c in copies:
            bpy.data.objects.remove(c)
    for o in objects:
        o.hide_render = False
    return ground


def render_lineup(objects, path, distance=10.0, spacing=2.2, fov_y=60.0, eye_height=1.7):
    """Models in a row facing the camera, perspective camera `distance` metres away (readability check)."""
    sc = bpy.context.scene
    n = len(objects)
    saved = [(o.location.copy(), o.rotation_euler.copy(), o.hide_render) for o in objects]
    for i, o in enumerate(objects):
        o.location = ((i - (n - 1) / 2.0) * spacing, 0.0, 0.0)  # keep rotation (imported FBX carry axis fixes)
        o.hide_render = False
    cam = _camera("Preview_Lineup", ortho=False)
    cam.data.sensor_fit = "VERTICAL"
    cam.data.angle_y = math.radians(fov_y)
    _aim(cam, (0.0, -distance, eye_height), (0.0, 0.0, 1.0))
    _render(cam, path)
    for o, (loc, rot, hid) in zip(objects, saved):
        o.location, o.rotation_euler, o.hide_render = loc, rot, hid

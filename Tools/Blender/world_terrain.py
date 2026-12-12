"""Voxelheim World — first-area terrain (60 x 60 m) as voxel chunks + smooth walk collider.

Run from the repository root:
    "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe" -b --factory-startup ^
        --python Tools/Blender/world_terrain.py

Output:
    Assets/_Project/World/Art/Models/world_terrain.fbx
        Terrain_Chunk_00/10/01/11  visual voxel ground, 0.5 m voxels, 2 x 2 chunks of 30 x 30 m
        Terrain_Water              pond surface
        Terrain_Collider           smooth 1 m height grid (MeshCollider + NavMesh source only, never rendered)
    Art/Source/Blender/World/world_terrain.blend

Layout (Unity coordinates, metres; x = east, z = north, ground ~2 m):
    village plateau x 17..43, z 6..36 (flat 2 m), plaza at (30, 24)
    dirt path south edge (30, 0) -> plaza -> north ruins plateau (30, 52), branch west to forest (12, 42)
    pond centre (48, 15) r 5, ruins plateau x 22..38, z 49..59 at 3 m
    hills: NW (7, 50), NE (53, 49), SW (5, 8), E (56, 30)
Adjacent columns differ by at most one voxel, so the collider stays walkable (< 30 deg).
"""
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import voxel_kit as vk  # noqa: E402
import world_common as wc  # noqa: E402

S = 0.5            # voxel size (m)
SIZE = 60.0        # area size (m)
N = int(SIZE / S)  # columns per side (120)
WATER_LEVEL = 1.4

PATH = [(30.0, -1.0), (30.0, 20.0), (30.0, 36.0), (29.0, 44.0), (30.0, 53.0)]
PATH_WEST = [(30.0, 30.0), (22.0, 33.0), (12.0, 42.0)]
POND = (48.0, 15.0, 5.0)
PLAZA = (30.0, 24.0, 3.6)


def smoothstep(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3.0 - 2.0 * t)


def hill(x, z, cx, cz, r, h):
    d = math.hypot(x - cx, z - cz)
    return h * smoothstep(1.0 - d / r)


def rect_weight(x, z, x0, x1, z0, z1, fade):
    dx = max(x0 - x, 0.0, x - x1)
    dz = max(z0 - z, 0.0, z - z1)
    return 1.0 - smoothstep(math.hypot(dx, dz) / fade)


def seg_dist(px, pz, ax, az, bx, bz):
    vx, vz = bx - ax, bz - az
    t = max(0.0, min(1.0, ((px - ax) * vx + (pz - az) * vz) / (vx * vx + vz * vz)))
    return math.hypot(px - (ax + t * vx), pz - (az + t * vz))


def path_dist(x, z):
    d = 1e9
    for line in (PATH, PATH_WEST):
        for a, b in zip(line, line[1:]):
            d = min(d, seg_dist(x, z, a[0], a[1], b[0], b[1]))
    return d


def height_m(x, z):
    h = 2.0 + 0.3 * math.sin(x * 0.21 + 1.3) + 0.3 * math.cos(z * 0.17 + 0.4)
    h += hill(x, z, 7, 50, 14, 2.6) + hill(x, z, 53, 49, 12, 3.0)
    h += hill(x, z, 5, 8, 9, 1.5) + hill(x, z, 57, 30, 7, 1.0)
    w = rect_weight(x, z, 17, 43, 6, 36, 4.0)
    h = h * (1 - w) + 2.0 * w
    w = rect_weight(x, z, 22, 38, 49, 59, 4.0)
    h = h * (1 - w) + 3.0 * w
    d = math.hypot(x - POND[0], z - POND[1])
    if d < POND[2] + 1.5:
        w = smoothstep((POND[2] + 1.5 - d) / 1.5)
        h = h * (1 - w) + 1.0 * w
    return h


def build_heights():
    hv = [[int(round(height_m((i + 0.5) * S, (j + 0.5) * S) / S)) for j in range(N)] for i in range(N)]
    changed = True
    while changed:  # at most one voxel step between neighbours
        changed = False
        for i in range(N):
            for j in range(N):
                m = hv[i][j]
                for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    a, b = i + di, j + dj
                    if 0 <= a < N and 0 <= b < N and hv[a][b] + 1 < m:
                        m = hv[a][b] + 1
                if m != hv[i][j]:
                    hv[i][j] = m
                    changed = True
    return hv


def top_colour(i, j, h):
    x, z = (i + 0.5) * S, (j + 0.5) * S
    pd = math.hypot(x - POND[0], z - POND[1])
    if pd < POND[2] + 1.3:
        return "sand"
    if path_dist(x, z) < 1.1 or math.hypot(x - PLAZA[0], z - PLAZA[1]) < PLAZA[2]:
        return "dirt"
    if 24 <= x <= 36 and 49 <= z <= 59 and wc.hash01(i // 2, j // 2, 7) < 0.55:
        return "stone" if wc.hash01(i, j, 3) < 0.7 else "stone_dark"
    r = wc.hash01(i, j, 11)
    if r < 0.010 and path_dist(x, z) > 2.5:
        return "flower_red" if r < 0.005 else "flower_yellow"
    return "grass_dark" if wc.hash01(i // 4, j // 4, 5) < 0.3 else "grass"


def to_blender(p):
    return (-p[0], -p[2], p[1])


class MeshBuilder:
    def __init__(self):
        self.verts, self.faces, self.mats = [], [], []
        self.colours = []

    def quad(self, corners, normal, colour):
        b = [to_blender(c) for c in corners]
        n = to_blender(normal)
        e1 = [b[1][k] - b[0][k] for k in range(3)]
        e2 = [b[2][k] - b[0][k] for k in range(3)]
        cr = (e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0])
        if cr[0] * n[0] + cr[1] * n[1] + cr[2] * n[2] < 0:
            b.reverse()
        base = len(self.verts)
        self.verts.extend(b)
        self.faces.append((base, base + 1, base + 2, base + 3))
        if colour not in self.colours:
            self.colours.append(colour)
        self.mats.append(self.colours.index(colour))

    def build(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        mesh.update()
        for c in self.colours:
            mesh.materials.append(vk.material(c))
        for poly, m in zip(mesh.polygons, self.mats):
            poly.material_index = m
            poly.use_smooth = False
        uv = mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            for k, li in enumerate(poly.loop_indices):
                uv.data[li].uv = ((0, 0), (1, 0), (1, 1), (0, 1))[k % 4]
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def build_chunk(name, hv, cols, i0, j0, count):
    mb = MeshBuilder()
    for i in range(i0, i0 + count):
        for j in range(j0, j0 + count):
            h = hv[i][j]
            c = cols[i][j]
            x0, x1, z0, z1 = i * S, (i + 1) * S, j * S, (j + 1) * S
            y = h * S
            mb.quad([(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], (0, 1, 0), c)
            side_top = "grass" if c.startswith("flower") else c
            for di, dj, n in ((1, 0, (1, 0, 0)), (-1, 0, (-1, 0, 0)), (0, 1, (0, 0, 1)), (0, -1, (0, 0, -1))):
                a, b = i + di, j + dj
                hn = hv[a][b] if 0 <= a < N and 0 <= b < N else -2  # map border: skirt below ground
                if hn >= h:
                    continue
                if di == 1:
                    e = [(x1, z0), (x1, z1)]
                elif di == -1:
                    e = [(x0, z1), (x0, z0)]
                elif dj == 1:
                    e = [(x1, z1), (x0, z1)]
                else:
                    e = [(x0, z0), (x1, z0)]
                ya, yb = (h - 1) * S, h * S
                mb.quad([(e[0][0], ya, e[0][1]), (e[1][0], ya, e[1][1]), (e[1][0], yb, e[1][1]), (e[0][0], yb, e[0][1])], n, side_top)
                if h - 1 > hn:
                    ya2 = hn * S
                    mb.quad([(e[0][0], ya2, e[0][1]), (e[1][0], ya2, e[1][1]), (e[1][0], ya, e[1][1]), (e[0][0], ya, e[0][1])], n, "dirt")
    obj = mb.build(name)
    wc.optimize(obj)
    return obj


def build_water(hv):
    mb = MeshBuilder()
    for i in range(N):
        for j in range(N):
            x, z = (i + 0.5) * S, (j + 0.5) * S
            if math.hypot(x - POND[0], z - POND[1]) < POND[2] + 1.0 and hv[i][j] * S < WATER_LEVEL:
                x0, x1, z0, z1 = i * S, (i + 1) * S, j * S, (j + 1) * S
                mb.quad([(x0, WATER_LEVEL, z0), (x1, WATER_LEVEL, z0), (x1, WATER_LEVEL, z1), (x0, WATER_LEVEL, z1)], (0, 1, 0), "water")
    obj = mb.build("Terrain_Water")
    wc.optimize(obj)
    return obj


def build_collider(hv):
    """Smooth height grid at 1 m spacing; vertex height = mean of the voxel columns touching it."""
    m = int(SIZE)
    def corner_h(a, b):
        hs = []
        for i in (2 * a - 1, 2 * a):
            for j in (2 * b - 1, 2 * b):
                if 0 <= i < N and 0 <= j < N:
                    hs.append(hv[i][j] * S)
        return sum(hs) / len(hs)
    heights = [[corner_h(a, b) for b in range(m + 1)] for a in range(m + 1)]
    mb = MeshBuilder()
    for a in range(m):
        for b in range(m):
            p = [(a, heights[a][b], b), (a + 1, heights[a + 1][b], b), (a + 1, heights[a + 1][b + 1], b + 1), (a, heights[a][b + 1], b + 1)]
            mb.quad(p, (0, 1, 0), "grass")
    obj = mb.build("Terrain_Collider")
    return obj


def main():
    vk.reset_scene()
    hv = build_heights()
    cols = [[top_colour(i, j, hv[i][j]) for j in range(N)] for i in range(N)]
    half = N // 2
    objs = []
    for ci in range(2):
        for cj in range(2):
            objs.append(build_chunk(f"Terrain_Chunk_{ci}{cj}", hv, cols, ci * half, cj * half, half))
    objs.append(build_water(hv))
    objs.append(build_collider(hv))
    path = os.path.join(wc.WORLD_MODELS, "world_terrain.fbx")
    vk.export_fbx(path, objs)
    total = 0
    for o in objs:
        wc.report(o, path)
        if o.name != "Terrain_Collider":
            total += wc.stats(o)[1]
    flat = [hv[i][j] * S for i in range(N) for j in range(N)]
    print(f"WORLD_TERRAIN visual_tris={total} height_min={min(flat):.2f} height_max={max(flat):.2f}")
    wc.finish("world_terrain.blend")


main()

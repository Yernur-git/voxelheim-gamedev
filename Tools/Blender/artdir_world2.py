"""Art Direction v2 world: a 64 x 64 m playable valley with distant hills and mountains.

Changes from v1 (artdir_world.py):
- natural, saturated palette (deep and warm greens, earthy soil, grey stone) instead of acid green;
- natural relief: gentle single steps in meadows, mixed 2-3 voxel terraces and rocky cliff faces
  on the hills, grass lip, soil then stone strata on cliffs, a rim of hills closing the valley;
- five tree species x 2 variants (oak, lime, pine, birch, autumn maple), bushes, boulders,
  a village with two buildings (timber house, thatched cottage), well, fences, a goblin camp;
- depth: a ring of distant hills with forest belts (1 m voxels) and a mountain range (8 m voxels);
- geometry budget: tree canopies on 0.25 m voxels with clustered colour (greedy merge), solid
  building interiors (no hidden inner walls), row-based roof/plaster tones, LOD1 meshes (2x
  coarser voxels) for trees and buildings, grass and flowers merged into 16 m detail chunks.

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_world2.py -- \
      [--fbx Assets/_Project/ArtDirection/Models/AD_World2.fbx] [--blend Art/Source/Blender/ArtDirection/AD_World2.blend] \
      [--renders Art/Review/ArtDirection_v2]
The FBX gets a sibling AD_World2.points.json (spawn points, Blender coordinates) for the Unity builder.
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import artdir_voxel as av  # noqa: E402
from artdir_voxel import m_fn  # noqa: E402
from artdir_world import catmull, dist_to_polyline, fbm, gauss, smoothstep  # noqa: E402

TV = 0.25     # terrain voxel
PV = 0.125    # small props, trunks, buildings
CV = 0.25     # tree canopies
SIZE = 64.0
N = int(SIZE / TV)
HALF = SIZE / 2
CHUNK = 64                # columns per terrain / detail chunk (16 m)
WATER_LEVEL = 5           # water surface at 5 * TV = 1.25 m
PLATEAU = 9               # village terrain top voxel (surface at 2.5 m)
HOUSE_A = (8.0, 6.5)      # timber house, door faces -y
HOUSE_B = (-6.0, 12.5)    # thatched cottage
WELL = (1.2, 8.4)
CAMP = (14.0, -13.0)
POND = (-14.0, -9.0, 7.0, 5.0)

ROADS = [
    ([(-3.0, -34.0), (-6.5, -25.0), (-2.0, -17.0), (3.0, -10.0), (1.0, -3.5), (4.5, 1.2), (8.0, 3.0)], 1.35),
    ([(1.0, -3.5), (-3.0, 3.0), (-6.0, 9.4)], 0.95),
    ([(3.0, -10.0), (8.5, -12.0), (12.5, -12.6)], 0.9),
]

# ----------------------------------------------------------------------------- palette
GRASS = ["4B853C", "548E44", "447A37", "5C964A", "679D52"]
GRASS_DRY = "8E9F55"
GRASS_SHADE = "3D7334"
GRASS_LIP = "42763A"
SOIL = ["86603C", "735234", "936C44"]
STONE = ["85817A", "75716B", "938F86"]
ROAD = ["A6845A", "987650", "B08F62"]
GRAVEL = "8E897F"
SAND = "D4C08A"
POND_BED = ["8C8A60", "6F7E58", "56705A"]
WATER_TOP = "4E9CC8"
WATER_DEEP = "2C6494"

OAK = ["2E5E26", "3C722D", "4F8836", "73A44C", "26501F"]
LIME = ["3C7430", "4B8737", "5F9B40", "86B758", "30622A"]
PINE = ["213F31", "2A4F3A", "355F44", "537F57", "1B3529"]
BIRCH = ["6F9A3E", "82AA46", "98BA52", "B8CC6A", "5E8836"]
MAPLE = ["8E3F22", "B4582A", "D27A32", "EDA544", "7A3420"]
BARK = "6E4A2E"
BARK_DK = "4F3420"


# ----------------------------------------------------------------------------- helpers

def cell(x, y, z, s, seed):
    """Deterministic value in [0, 1) per s-sized cell (clustered colour variation)."""
    i, j, k = np.floor(x / s), np.floor(y / s), np.floor(z / s)
    h = np.sin(i * 12.9898 + j * 78.233 + k * 37.719 + seed * 4.1) * 43758.5453
    return h - np.floor(h)


def merge_arrays(parts):
    vs, ts, cs = [], [], []
    off = 0
    for v, t, c in parts:
        if len(t) == 0:
            continue
        vs.append(v)
        ts.append(t + off)
        cs.append(c)
        off += len(v)
    if not vs:
        return np.zeros((0, 3), np.float32), np.zeros((0, 3), np.int32), np.zeros((0, 4), np.float32)
    return np.concatenate(vs), np.concatenate(ts), np.concatenate(cs)


def grids_arrays(grids):
    return merge_arrays([av.build_arrays(g) for g in grids])


def smooth2d(a, k):
    ker = np.ones(2 * k + 1, np.float32) / (2 * k + 1)
    p = np.pad(a, k, mode="edge")
    p = np.apply_along_axis(lambda r: np.convolve(r, ker, mode="valid"), 0, p)
    p = np.apply_along_axis(lambda r: np.convolve(r, ker, mode="valid"), 1, p)
    return p


# ----------------------------------------------------------------------------- terrain

def road_distance(X, Y):
    best = np.full(X.shape, 1e9, np.float32)
    rel = np.full(X.shape, 1e9, np.float32)
    for pts, hw in ROADS:
        d, _ = dist_to_polyline(X, Y, catmull(pts))
        best = np.minimum(best, d)
        rel = np.minimum(rel, d / hw)
    return best, rel


def terrain_levels():
    c = (np.arange(N, dtype=np.float32) + 0.5) * TV - HALF
    X, Y = np.meshgrid(c, c, indexing="ij")
    h = 1.9 + 0.7 * (fbm(X, Y, 16.0, 3) - 0.5) + 0.3 * (fbm(X, Y, 6.0, 8) - 0.5)
    h += 6.5 * gauss(X - 19, Y - 18, 10.0) + 2.0 * gauss(X - 11, Y - 25, 5.0)          # NE hill
    h += 4.8 * gauss(X + 20, Y - 19, 8.5) + 1.5 * gauss(X + 10, Y - 26, 5.0)           # NW hill
    h += 3.6 * np.exp(-((X - 25) / 6.0) ** 2 - ((Y + 2) / 13.0) ** 2)                  # east ridge
    h += 2.6 * gauss(X + 23, Y + 21, 7.0) + 1.6 * gauss(X - 22, Y + 24, 6.0)           # SW mound, SE knoll
    rd, rel = road_distance(X, Y)
    edge = np.maximum(np.abs(X), np.abs(Y))
    rim = smoothstep(24.0, 31.5, edge) * (2.6 + 3.2 * fbm(X, Y, 9.0, 61))
    gap = 1 - (1 - smoothstep(3.0, 9.0, rd)) * (Y < -18)                              # road leaves south
    h += rim * gap
    h += 1.1 * (fbm(X, Y, 4.0, 9) - 0.5) * smoothstep(3.0, 5.5, h)                    # rough hills

    # pond
    px, py, prx, pry = POND
    wob = 1.0 + 0.2 * (fbm(X, Y, 3.0, 21) - 0.5) * 2
    pr = np.sqrt(((X - px) / prx) ** 2 + ((Y - py) / pry) ** 2) / wob
    bed = 0.45 + 0.75 * np.clip(pr, 0, 1) ** 2
    h = np.where(pr < 1.0, np.minimum(h, bed), h)
    shore = (pr >= 1.0) & (pr < 1.3)
    h = np.where(shore, np.minimum(h, 1.32 + 0.3 * (pr - 1.0)), h)

    # village plateau and camp clearing
    rx = np.maximum(np.abs(X - 1.0) - 12.0, 0)
    ry = np.maximum(np.abs(Y - 9.6) - 6.8, 0)
    w = 1 - smoothstep(0.0, 2.6, np.sqrt(rx * rx + ry * ry))
    h = h * (1 - w) + (PLATEAU + 0.5) * TV * w
    wc = 1 - smoothstep(4.0, 7.5, np.hypot(X - CAMP[0], Y - CAMP[1]))
    h = h * (1 - wc) + 1.9 * wc

    # roads: locally smoothed heights so the way stays walkable (single steps)
    rw = 1 - smoothstep(1.0, 2.6, rel)
    hs = smooth2d(h, 10)
    h = h * (1 - rw) + np.maximum(hs, 1.45) * rw

    T0 = h / TV
    k = np.where(fbm(X, Y, 7.0, 44) > 0.52, 3, 2)
    ledge = (fbm(X, Y, 2.5, 45) > 0.68).astype(np.int32)
    terr = (np.floor(T0 / k) * k).astype(np.int32) + ledge
    hill = (h > 3.3) & (rw < 0.05) & (w < 0.05)
    T = np.where(hill, np.maximum(terr, np.floor(T0).astype(np.int32) - 2), np.floor(T0).astype(np.int32))
    T = np.where(w > 0.97, PLATEAU, T)
    T = np.maximum(T, 1)
    masks = {"road": rel < 1.0 + 0.25 * (fbm(X, Y, 1.5, 5) - 0.5) * 2, "road_rel": rel, "road_d": rd,
             "pond": pr < 1.0, "shore": shore | ((pr < 1.0) & (T >= WATER_LEVEL)), "plateau": w > 0.97,
             "camp": wc > 0.6}
    return X, Y, T, masks


def terrain_grid(X, Y, T, masks, trees):
    H = int(T.max()) + 2
    g = av.Grid((0, 0, 0), (N, N, H), TV)
    z = np.arange(H)[None, None, :]
    g.occ = z <= T[:, :, None]
    depth = T[:, :, None] - z
    rgb = np.zeros((N, N, H, 3), np.float32)
    band = ((z + (fbm(X, Y, 6.0, 12)[:, :, None] * 4).astype(int)) // 2) % 3
    soil = np.stack([av.hex_rgb(c) for c in SOIL])[band]
    stone = np.stack([av.hex_rgb(c) for c in STONE])[((z + (fbm(X, Y, 5.0, 13)[:, :, None] * 5).astype(int)) // 2) % 3]
    rgb[:] = soil
    # cliffs: stone below the first soil layers where a column stands above its neighbours
    nb_min = T.copy()
    for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        nb_min = np.minimum(nb_min, np.roll(np.roll(T, di, 0), dj, 1))
    cliff = (T - nb_min) >= 2
    stony = (depth >= 3) | (cliff[:, :, None] & (depth >= 2))
    rgb = np.where(stony[..., None], stone, rgb)

    rng = np.random.default_rng(4)
    tone = np.clip((fbm(X, Y, 7.0, 7) * 1.3 - 0.15) * len(GRASS), 0, len(GRASS) - 1).astype(int)
    top = np.stack([av.hex_rgb(c) for c in GRASS])[tone]
    meadow_n = cell(X, Y, 0, 0.5, 3)
    top = np.where((meadow_n > 0.86)[..., None], top * 1.06, top)
    top = np.where((meadow_n < 0.12)[..., None], top * 0.93, top)
    dry = (T * TV > 4.2) & (fbm(X, Y, 3.0, 71) > 0.55)
    top[dry] = av.hex_rgb(GRASS_DRY)
    for (_, tx, ty) in trees:
        sh = np.hypot(X - tx, Y - ty) < 2.0
        top[sh] = top[sh] * 0.6 + av.hex_rgb(GRASS_SHADE) * 0.4
    road = masks["road"]
    pt = rng.integers(0, len(ROAD), size=(N, N))
    for i, col in enumerate(ROAD):
        top[road & (pt == i)] = av.hex_rgb(col)
    top[road & (rng.random((N, N)) < 0.06)] = av.hex_rgb(GRAVEL)
    shoulder = ~road & (masks["road_rel"] < 1.45) & (rng.random((N, N)) < 0.45)
    top[shoulder] = top[shoulder] * 0.5 + av.hex_rgb(ROAD[1]) * 0.5
    camp = masks["camp"] & (rng.random((N, N)) < 0.55)
    top[camp] = top[camp] * 0.45 + av.hex_rgb("8F7A4E") * 0.55
    top[masks["shore"] & ~road] = av.hex_rgb(SAND)
    bed = masks["pond"] & (T < WATER_LEVEL)
    dpt = np.clip(WATER_LEVEL - 1 - T, 0, 2)
    for i, col in enumerate(POND_BED):
        top[bed & (dpt == i)] = av.hex_rgb(col)
    ii, jj = np.meshgrid(np.arange(N), np.arange(N), indexing="ij")
    rgb[ii, jj, T] = top
    grass_top = ~road & ~masks["shore"] & ~bed
    lip = np.clip(T - 1, 0, None)
    rgb[ii[grass_top], jj[grass_top], lip[grass_top]] = av.hex_rgb(GRASS_LIP)
    g.rgb = rgb
    av.quantize_colours(g, 4)
    return g, grass_top & (T >= WATER_LEVEL)


def water_grid(T, masks):
    g = av.Grid((0, 0, 0), (N, N, WATER_LEVEL), TV)
    z = np.arange(WATER_LEVEL)[None, None, :]
    g.occ = (z > T[:, :, None]) & masks["pond"][:, :, None]
    depth = (WATER_LEVEL - 1 - T).clip(0, 3) / 3.0
    col = av.mix(WATER_TOP, WATER_DEEP, depth)
    g.rgb = np.broadcast_to(col[:, :, None, :], (N, N, WATER_LEVEL, 3)).astype(np.float32).copy()
    return g


# Points the player camera can be at (valley corners and centre, ground to panorama height).
VIEW_POINTS = np.array([(x, y, z) for x in (-32.0, 0.0, 32.0) for y in (-32.0, 0.0, 32.0) for z in (1.0, 24.0)], np.float32)


def valley_visible(verts, tris):
    """Keep triangles that face at least one possible camera point: the far rings never show their back."""
    a, b, c = verts[tris[:, 0]], verts[tris[:, 1]], verts[tris[:, 2]]
    n = np.cross(b - a, c - a)
    cen = (a + b + c) / 3.0
    see = np.einsum("tk,pk->tp", n, VIEW_POINTS) - np.einsum("tk,tk->t", n, cen)[:, None]
    return (see > 0).any(axis=1)


def chunk_mesh(full, lo, hi, name, origin, collection, cull_view=False):
    """Mesh one chunk of a big grid, culling faces against the neighbouring chunks too."""
    a0, a1 = max(lo[0] - 1, 0), min(hi[0] + 1, full.shape[0])
    b0, b1 = max(lo[1] - 1, 0), min(hi[1] + 1, full.shape[1])
    ext = av.Grid((a0 + int(full.lo[0]), b0 + int(full.lo[1]), int(full.lo[2])),
                  (a1 + int(full.lo[0]), b1 + int(full.lo[1]), int(full.hi[2])), full.voxel)
    ext.occ = full.occ[a0:a1, b0:b1].copy()
    if not ext.occ[lo[0] - a0:hi[0] - a0, lo[1] - b0:hi[1] - b0].any():
        return None
    ext.rgb = full.rgb[a0:a1, b0:b1].copy()
    verts, tris, cols = av.build_arrays(ext)
    cen = verts[tris].mean(axis=1) / full.voxel
    l0, l1 = lo[0] + full.lo[0], hi[0] + full.lo[0]
    m0, m1 = lo[1] + full.lo[1], hi[1] + full.lo[1]
    keep = (cen[:, 0] >= l0) & (cen[:, 0] <= l1) & (cen[:, 1] >= m0) & (cen[:, 1] <= m1)
    if cull_view:
        keep &= valley_visible(verts, tris)
    tris = tris[keep]
    cols = cols.reshape(-1, 3, 4)[keep].reshape(-1, 4)
    if len(tris) == 0:
        return None
    used = np.unique(tris)
    remap = -np.ones(len(verts), np.int64)
    remap[used] = np.arange(len(used))
    return av.mesh_object(name, verts[used] - np.array(origin, np.float32), remap[tris], cols, None, collection)


def chunked(full, name, size, origin, collection, cull_view=False):
    objs = []
    for ci in range(0, full.shape[0], size):
        for cj in range(0, full.shape[1], size):
            o = chunk_mesh(full, (ci, cj), (min(ci + size, full.shape[0]), min(cj + size, full.shape[1])),
                           f"{name}_{ci // size}_{cj // size}", origin, collection, cull_view)
            if o is not None:
                objs.append(o)
    return objs


# ----------------------------------------------------------------------------- distant rings

def ring_grid(voxel, extent, inner, height_fn, colour_fn, seed):
    n = int(2 * extent / voxel)
    c = (np.arange(n, dtype=np.float32) + 0.5) * voxel - extent
    X, Y = np.meshgrid(c, c, indexing="ij")
    hm = height_fn(X, Y)
    T = np.maximum(np.floor(hm / voxel).astype(np.int32), 0)
    keep = np.maximum(np.abs(X), np.abs(Y)) > inner
    H = int(T.max()) + 2
    lo = int(round(-extent / voxel))
    g = av.Grid((lo, lo, 0), (lo + n, lo + n, H), voxel, seed=seed)
    z = np.arange(H)[None, None, :]
    g.occ = (z <= T[:, :, None]) & keep[:, :, None]
    g.rgb = colour_fn(X, Y, T, z, hm).astype(np.float32)
    av.quantize_colours(g, 6)
    return g


def near_ring():
    """Hills around the valley, 2 m voxels, out to 160 m, with forest belts and the road valley."""
    def height(X, Y):
        r = (np.abs(X) ** 4 + np.abs(Y) ** 4) ** 0.25
        h = 3.0 + 2.5 * smoothstep(34, 60, r) + 10.0 * smoothstep(45, 120, r) * fbm(X, Y, 45.0, 5) + 7.0 * fbm(X, Y, 18.0, 6) * smoothstep(40, 70, r)
        h -= 4.0 * np.exp(-((X + 4) / 9.0) ** 2) * smoothstep(-30, -45, Y)               # road valley to the south
        forest = (fbm(X, Y, 22.0, 9) > 0.47) & (r > 44)
        crown = 2.6 + 1.6 * cell(X, Y, 0, 2.0, 11) + 1.2 * fbm(X, Y, 9.0, 14)
        return np.where(forest, h + crown, h)

    def colour(X, Y, T, z, hm):
        r = (np.abs(X) ** 4 + np.abs(Y) ** 4) ** 0.25
        forest = ((fbm(X, Y, 22.0, 9) > 0.47) & (r > 44))[:, :, None]
        g_idx = (cell(X, Y, 0, 10.0, 12) * 3).astype(int)
        grass = np.stack([av.hex_rgb(c) for c in ("4F8840", "467C3A", "5A9149")])[g_idx]
        f_idx = (cell(X, Y, 0, 8.0, 13) * 3).astype(int)
        trees = np.stack([av.hex_rgb(c) for c in ("2F5A2A", "3A6830", "284E26")])[f_idx]
        depth = T[:, :, None] - z
        base = np.where(forest[..., None], trees[:, :, None, :], grass[:, :, None, :])
        side = np.where(forest[..., None], (trees * 0.8)[:, :, None, :], av.hex_rgb("7A6A50"))
        rock = av.hex_rgb("7E7B74")
        out = np.where((depth == 0)[..., None], base, side)
        out = np.where(((depth >= 2) & ~forest)[..., None], rock, out)
        return np.broadcast_to(out, T.shape + (z.shape[2], 3))
    return ring_grid(2.0, 160.0, 33.0, height, colour, 5)


def mountains():
    """Mountain range, 12 m voxels, 160-1000 m, snow above ~110 m."""
    def height(X, Y):
        r = np.hypot(X, Y)
        ridge = 1 - np.abs(fbm(X, Y, 300.0, 71) * 2 - 1)
        return (14 + 150 * ridge ** 2.2 * smoothstep(160, 520, r) + 26 * fbm(X, Y, 80.0, 72) * smoothstep(150, 260, r))

    def colour(X, Y, T, z, hm):
        zz = np.broadcast_to(z * 12.0, T.shape + (z.shape[2],))
        out = np.empty(zz.shape + (3,), np.float32)
        out[:] = av.hex_rgb("7D7F88")
        out[zz < 40] = av.hex_rgb("4A6A44")
        out[(zz >= 40) & (zz < 70)] = av.hex_rgb("6E7466")
        alt = cell(X, Y, 0, 48.0, 3)[:, :, None]
        out[(zz >= 70) & (np.broadcast_to(alt, zz.shape) > 0.5)] = av.hex_rgb("8A8B93")
        out[zz >= 112] = av.hex_rgb("EEF1F4")
        return out
    return ring_grid(12.0, 1008.0, 160.0, height, colour, 6)


# ----------------------------------------------------------------------------- trees

def leaf_colour(p, zmin, zmax, seed):
    def f(x, y, z):
        t = np.clip((z - zmin) / max(zmax - zmin, 1e-3), 0, 1)
        band = np.floor(t * 4.0) / 3.0
        base = av.mix(p[0], p[2], np.clip(band, 0, 1) ** 0.9)
        n = cell(x, y, z, 2.0, seed)
        hi = av.mix(p[2], p[3], 0.55)
        base = np.where(((n > 0.74) & (t > 0.35))[..., None], hi, base)
        base = np.where((n < 0.16)[..., None], av.hex_rgb(p[4]), base)
        return base
    return f


def bark(dark=BARK_DK, light=BARK):
    return lambda x, y, z: np.where(((np.floor(x * 0.7 + z * 0.25)) % 3 == 0)[..., None], av.hex_rgb(dark), av.hex_rgb(light))


def ragged(g, share, seed):
    occ = g.occ.copy()
    inner = np.zeros_like(occ)
    inner[1:-1, 1:-1, 1:-1] = (occ[2:, 1:-1, 1:-1] & occ[:-2, 1:-1, 1:-1] & occ[1:-1, 2:, 1:-1]
                               & occ[1:-1, :-2, 1:-1] & occ[1:-1, 1:-1, 2:] & occ[1:-1, 1:-1, :-2])
    shell = occ & ~inner
    i, j, k = np.meshgrid(*(np.arange(s) for s in occ.shape), indexing="ij")
    drop = shell & (cell(i.astype(np.float32), j.astype(np.float32), k.astype(np.float32), 1.0, seed) < share)
    g.occ[drop] = False


def trunk_grid(seed, height, r0, r1, lean=0.3, flares=5, branches=()):
    """Trunk in metres -> PV voxels."""
    rng = np.random.default_rng(seed)
    s = 1.0 / PV
    R = int(3.2 * s)
    g = av.Grid((-R, -R, 0), (R, R, int((height + 1.6) * s)), PV, seed=seed)
    top = np.array((rng.uniform(-lean, lean), rng.uniform(-lean, lean), height)) * s
    g.capsule((0, 0, 0), top, r0 * s, r1 * s, bark(), jitter=0.0)
    for a in np.linspace(0, 2 * math.pi, flares, endpoint=False) + rng.uniform(0, 1):
        g.capsule((0, 0, 0.35 * s), (0.7 * s * math.cos(a), 0.7 * s * math.sin(a), 0.03 * s), r0 * 0.55 * s, r0 * 0.25 * s, BARK_DK)
    for b in branches:
        end = np.array(b) * s
        g.capsule(top - (0, 0, 0.5 * s), top + (end - top) * 0.55, r1 * 0.7 * s, r1 * 0.35 * s, BARK)
    return g, top / s


def canopy_grid(blobs, palette, seed, rag=0.1, squash=0.85, bumps=5):
    """Blobs: list of (centre m, radius m). Canopy on CV voxels."""
    rng = np.random.default_rng(seed + 100)
    s = 1.0 / CV
    pts = np.array([b[0] for b in blobs]) * s
    rmax = max(b[1] for b in blobs) * s
    lo = np.floor(pts.min(axis=0) - rmax * 1.5).astype(int)
    hi = np.ceil(pts.max(axis=0) + rmax * 1.5).astype(int)
    g = av.Grid(tuple(lo), tuple(hi), CV, seed=seed)
    zmin = pts[:, 2].min() - rmax
    zmax = pts[:, 2].max() + rmax
    col = leaf_colour(palette, zmin, zmax, seed)
    for c, r in blobs:
        c = np.array(c) * s
        r = r * s
        g.ellipsoid(c, (r, r, r * squash), col)
        for _ in range(bumps):
            v = rng.normal(size=3)
            v /= np.linalg.norm(v)
            v[2] = abs(v[2]) * 0.8
            g.ellipsoid(c + v * r * 0.82, (r * 0.4, r * 0.4, r * 0.36), col)
    ragged(g, rag, seed)
    return g


def tree(kind, seed):
    rng = np.random.default_rng(seed)
    if kind == "Oak":
        h = rng.uniform(2.6, 3.1)
        tg, top = trunk_grid(seed, h, 0.42, 0.3, branches=[(1.6, 0.4, h + 0.9), (-1.4, 0.8, h + 0.7), (0.2, -1.5, h + 1.0)])
        blobs = [(top + (0, 0, 1.6), 2.2)]
        for i in range(5):
            a = 2 * math.pi * i / 5 + rng.uniform(-0.3, 0.3)
            blobs.append((top + (2.0 * math.cos(a), 2.0 * math.sin(a), rng.uniform(0.4, 1.4)), rng.uniform(1.5, 1.9)))
        cg = canopy_grid(blobs, OAK, seed)
    elif kind == "Lime":
        h = rng.uniform(2.2, 2.6)
        tg, top = trunk_grid(seed, h, 0.34, 0.24)
        blobs = [(top + (0, 0, 2.0), 2.4), (top + (1.3, 0.4, 1.2), 1.5), (top + (-1.1, -0.8, 1.4), 1.5)]
        cg = canopy_grid(blobs, LIME, seed, squash=0.95)
    elif kind == "Pine":
        h = rng.uniform(6.0, 7.2)
        tg, top = trunk_grid(seed, h * 0.75, 0.32, 0.16, lean=0.08, flares=4)
        s = 1.0 / CV
        g = av.Grid((-14, -14, int(1.3 * s)), (14, 14, int((h + 1.4) * s)), CV, seed=seed)
        col = leaf_colour(PINE, 1.3 * s, (h + 1.2) * s, seed)
        tiers = 4
        for t in range(tiers):
            zb = (1.4 + t * (h - 1.6) / tiers) * s
            ht = (h - 1.2) / tiers * 1.7 * s
            rb = (2.6 - t * 0.45) * s
            jag = rng.uniform(0, 2 * math.pi)

            def cone(x, y, z, zb=zb, ht=ht, rb=rb, jag=jag):
                tt = np.clip((z - zb) / ht, 0, 1)
                ang = np.arctan2(y, x)
                rr = rb * (1 - tt) * (0.86 + 0.14 * np.sin(ang * 7 + jag)) + 0.6
                return (z >= zb) & (z <= zb + ht) & (np.hypot(x, y) <= rr)
            g.add(m_fn(cone, (-14, -14, zb - 1), (14, 14, zb + ht + 1)), col)
        g.capsule((0, 0, (h - 0.2) * s), (0, 0, (h + 1.2) * s), 1.0, 0.5, col)
        ragged(g, 0.06, seed)
        cg = g
    elif kind == "Birch":
        h = rng.uniform(4.0, 4.8)
        tg, top = trunk_grid(seed, h, 0.2, 0.14, lean=0.45, flares=0)
        tg.paint(m_fn(lambda x, y, z: z > 2.5),
                 lambda x, y, z: np.where(((cell(x, y, z, 1.0, 5) < 0.18) & (z > 4))[..., None], av.hex_rgb("2A2622"), av.hex_rgb("E8E4DA")))
        tg.paint(m_fn(lambda x, y, z: z <= 2.5), "6F665C")
        blobs = [(top + (0, 0, 0.6), 1.3), (top + (0.8, 0.3, -0.5), 1.0), (top + (-0.7, -0.4, -0.2), 1.0), (top + (0.1, 0.6, -1.3), 0.9)]
        cg = canopy_grid(blobs, BIRCH, seed, rag=0.2, bumps=3)
    else:  # Maple (autumn)
        h = rng.uniform(2.4, 2.8)
        tg, top = trunk_grid(seed, h, 0.36, 0.26, branches=[(1.3, 0.2, h + 0.8), (-1.2, 0.6, h + 0.9)])
        blobs = [(top + (0, 0, 1.7), 2.1), (top + (1.4, 0.3, 1.0), 1.5), (top + (-1.3, -0.4, 1.1), 1.5), (top + (0.2, 1.3, 0.9), 1.3)]
        cg = canopy_grid(blobs, MAPLE, seed)
    av.quantize_colours(tg, 6)
    av.quantize_colours(cg, 6)
    return [tg, cg]


# ----------------------------------------------------------------------------- small props

def bush(seed, berries=False):
    rng = np.random.default_rng(seed)
    g = av.Grid((-12, -12, 0), (12, 12, 13), PV, seed=seed)
    col = leaf_colour(LIME, 0, 10, seed)
    for _ in range(4):
        c = (rng.uniform(-4, 4), rng.uniform(-4, 4), rng.uniform(4, 6))
        r = rng.uniform(4.2, 6.0)
        g.ellipsoid(c, (r, r, r * 0.8), col)
    if berries:
        g.paint(m_fn(lambda x, y, z: cell(x, y, z, 1.0, seed) > 0.93), "C2343A")
    ragged(g, 0.12, seed)
    av.quantize_colours(g, 6)
    return g


def rock(seed, scale=1.0, voxel=PV):
    rng = np.random.default_rng(seed)
    s = scale
    R = int(9 * s) + 2
    g = av.Grid((-R, -R, -1), (R, R, int(10 * s) + 2), voxel, seed=seed)
    for _ in range(3):
        c = (rng.uniform(-3, 3) * s, rng.uniform(-3, 3) * s, rng.uniform(1, 3) * s)
        g.rbox(c, (rng.uniform(3, 5) * s, rng.uniform(2.5, 4) * s, rng.uniform(2, 3.5) * s), 1.5 * s,
               lambda x, y, z: np.where((cell(x, y, z, 2.0, seed) > 0.5)[..., None], av.hex_rgb("807C74"), av.hex_rgb("948F86")),
               rot=(0, 0, rng.uniform(0, 90)))
    g.paint(m_fn(lambda x, y, z: (z > 5.0 * s) & (cell(x, y, z, 1.5, seed + 1) > 0.35)), "5E8A3A")
    av.quantize_colours(g, 6)
    return g


def tuft(seed):
    rng = np.random.default_rng(seed)
    g = av.Grid((-3, -3, 0), (3, 3, 6), PV, seed=seed)
    tones = ["47843A", "549244", "63A04F"]
    for _ in range(5):
        x, y = rng.integers(-2, 2, size=2)
        hgt = int(rng.integers(2, 5))
        c = tones[int(rng.integers(0, 3))]
        for z in range(hgt):
            g.voxel_set([(x, y, z)], c)
    return g


def flower(seed, petal, centre="EBC63E"):
    rng = np.random.default_rng(seed)
    g = av.Grid((-3, -3, 0), (3, 3, 7), PV, seed=seed)
    for _ in range(2):
        x, y = rng.integers(-2, 2, size=2)
        g.voxel_set([(x, y, 0), (x, y, 1)], "47843A")
    sx, sy = rng.integers(-1, 1, size=2)
    h = int(rng.integers(3, 5))
    for z in range(h):
        g.voxel_set([(sx, sy, z)], "437E36")
    g.voxel_set([(sx + 1, sy, h), (sx - 1, sy, h), (sx, sy + 1, h), (sx, sy - 1, h)], petal)
    g.voxel_set([(sx, sy, h)], centre)
    return g


def fence():
    g = av.Grid((-9, -2, 0), (9, 2, 11), PV, seed=41)
    for x in (-8, 0, 7):
        g.box((x, -1, 0), (x + 1, 0, 9), "6E4A2C")
        g.voxel_set([(x, -1, 10), (x + 1, 0, 10)], "5A3B22")
    g.box((-8, 0, 3), (8, 0, 3), "8A6038")
    g.box((-8, 0, 7), (8, 0, 7), "8A6038")
    return g


def well():
    g = av.Grid((-10, -10, -1), (10, 10, 30), PV, seed=42)
    g.cylinder((0, 0, 3), 7.5, 3.5, lambda x, y, z: np.where((cell(x, y, z, 2.0, 2) > 0.5)[..., None], av.hex_rgb("8C877E"), av.hex_rgb("A09A90")))
    g.cylinder((0, 0, 4), 5.5, 4, None, mode="sub")
    g.cylinder((0, 0, 3.5), 5.5, 0.5, "2E5A7A")
    for x in (-6, 5):
        g.box((x, -1, 7), (x + 1, 0, 22), "6E4A2C")
    g.box((-6, -1, 18), (6, 0, 18), "5A3B22")
    for i in range(9):
        g.box((-8, -7 + i, 21 + min(i, 8 - i)), (8, -7 + i, 21 + min(i, 8 - i)), "A8442E" if i % 2 else "923A28")
    g.box((-1, -1, 12), (0, 0, 14), "7A5232")
    return g


def campfire():
    g = av.Grid((-10, -10, 0), (10, 10, 8), PV, seed=43)
    for a in np.linspace(0, 2 * math.pi, 9, endpoint=False):
        g.rbox((5.5 * math.cos(a), 5.5 * math.sin(a), 1.0), (1.3, 1.3, 1.0), 0.5, "86827A")
    g.capsule((-3, -1, 1), (3, 1, 1.5), 0.9, 0.9, "5A3B22")
    g.capsule((-1, 3, 1), (1, -3, 1.6), 0.9, 0.9, "6E4A2C")
    g.ellipsoid((0, 0, 3.0), (1.8, 1.8, 2.6), lambda x, y, z: np.where((z > 3.4)[..., None], av.hex_rgb("FFD25A"), av.hex_rgb("FF8A24")))
    return g


def tent():
    g = av.Grid((-16, -14, 0), (16, 14, 22), PV, seed=44)
    hide = lambda x, y, z: np.where((cell(x, y, z, 3.0, 9) > 0.6)[..., None], av.hex_rgb("A58660"), av.hex_rgb("8A6A4A"))
    g.add(m_fn(lambda x, y, z: (np.abs(y) <= 12) & (z <= 18 - np.abs(x) * 1.15) & (z >= 0) & (np.abs(x) <= 15), (-16, -13, 0), (16, 13, 20)), hide)
    g.sub(m_fn(lambda x, y, z: (y < -9) & (np.abs(x) < 3.5) & (z < 11), (-4, -14, 0), (4, -8, 12)))
    g.add(m_fn(lambda x, y, z: (y < -8.5) & (y > -9.5) & (np.abs(x) < 3.5) & (z < 11), (-4, -10, 0), (4, -8, 12)), "2A2018")
    for y in (-13, 12):
        g.box((-1, y, 17), (0, y + 1, 21), "6E4A2C")
    g.voxel_set([(-1, -14, 20), (0, -14, 21)], "EDE2C2")
    return g


def log():
    g = av.Grid((-14, -4, 0), (14, 4, 7), PV, seed=45)
    g.capsule((-12, 0, 3), (12, 0, 3), 2.8, 2.6, bark(), jitter=0.0)
    g.paint(m_fn(lambda x, y, z: (z > 4.6) & (cell(x, y, z, 1.5, 4) > 0.4)), "5E8A3A")
    g.cylinder((12.5, 0, 3), 2.0, 0.6, "B08A5A", rot=(0, 90, 0))
    return g


# ----------------------------------------------------------------------------- buildings

def building(kind):
    """kind A: two storeys, timber frame, red tile roof. kind B: one storey, thatched cottage.
    Origin: footprint centre at floor level. Interiors are solid (no hidden inner faces)."""
    a = kind == "A"
    W, D = (24, 20) if a else (18, 15)
    g = av.Grid((-30, -30, -2), (30, 28, 86 if a else 64), PV, seed=5 if a else 6)
    F0, F1 = 0, 5
    G0, G1 = 6, 25 if a else 23
    J = 2 if a else 0
    U0, U1 = 26, 43
    EAVE = 44 if a else 24
    PLASTER = ["EDE2C8", "E6DAC0", "F1E8D2"] if a else ["E9DCC0", "DDD0B2", "E4D6B8"]
    TIMBER = "5A3A22"
    TIMBER_LT = "7A5230"

    def plaster(x, y, z):
        k = ((np.floor(x / 4) + np.floor(y / 4) + np.floor(z / 3) * 2) % 3).astype(int)
        return np.stack([av.hex_rgb(c) for c in PLASTER])[k]

    def stones(x, y, z):
        row = np.floor(z / 2.5)
        bx = np.floor((x + y + row * 2) / 4.0)
        k = ((bx * 7 + row * 3) % 3).astype(int)
        cols = np.stack([av.hex_rgb(c) for c in ("958F84", "847E74", "A8A296")])
        return np.where(((z % 2.5) < 0.6)[..., None], av.hex_rgb("6E695F"), cols[k])

    g.box((-W - 1, -D - 1, F0 - 2), (W, D, F1), stones)
    g.box((-W, -D, G0), (W - 1, D - 1, G1), plaster)
    if a:
        g.box((-W, -D - J, U0), (W - 1, D - 1 + J, U1), plaster)
        for x in range(-W + 1, W - 1, 4):
            g.box((x, -D - J, U0 - 1), (x + 1, -D + 1, U0 - 1), TIMBER)
            g.box((x, D - 2, U0 - 1), (x + 1, D - 1 + J, U0 - 1), TIMBER)

    def frame(y_face, z0, z1, posts):
        g.box((-W, y_face, z0), (W - 1, y_face, z0 + 1), TIMBER, mode="paint")
        g.box((-W, y_face, z1 - 1), (W - 1, y_face, z1), TIMBER, mode="paint")
        for px in posts:
            g.box((px, y_face, z0), (px + 1, y_face, z1), TIMBER, mode="paint")

    posts = [-W, -W + 10, -3, 2, W - 12, W - 2]
    frame(-D, G0, G1, posts)
    frame(D - 1, G0, G1, posts)
    for xf in (-W, W - 1):
        g.box((xf, -D, G0), (xf, D - 1, G0 + 1), TIMBER, mode="paint")
        g.box((xf, -D, G1 - 1), (xf, D - 1, G1), TIMBER, mode="paint")
        for py in (-D, -1, D - 2):
            g.box((xf, py, G0), (xf, py + 1, G1), TIMBER, mode="paint")
    if a:
        up = [-W, -W + 12, -1, W - 14, W - 2]
        frame(-D - J, U0, U1, up)
        frame(D - 1 + J, U0, U1, up)
        for xf in (-W, W - 1):
            g.box((xf, -D - J, U1 - 1), (xf, D - 1 + J, U1), TIMBER, mode="paint")
            g.box((xf, -D - J, U0), (xf, D - 1 + J, U0 + 1), TIMBER, mode="paint")
            for py in (-D - J, -D + 10, D - 11, D - 2 + J):
                g.box((xf, py, U0), (xf, py + 1, U1), TIMBER, mode="paint")

        def brace(x0, x1, z0, z1, y, flip=False):
            n = max(abs(x1 - x0), 1)
            for i in range(n + 1):
                x = x0 + i if not flip else x1 - i
                z = z0 + round(i * (z1 - z0) / n)
                g.box((x, y, z), (x, y, z + 1), TIMBER, mode="paint")
        brace(-W + 13, -4, U0 + 1, U1 - 1, -D - J)
        brace(3, W - 15, U0 + 1, U1 - 1, -D - J, flip=True)
        for y in (-D - J, D - 1 + J):
            brace(-W + 1, -W + 11, U0 + 1, U1 - 1, y, flip=True)
            brace(W - 13, W - 3, U0 + 1, U1 - 1, y)

    # door (front, arched, recessed), frame, steps
    dtop = 21 if a else 19
    g.box((-3, -D - 1, G0), (2, -D + 1, dtop), None, mode="sub")
    g.box((-2, -D - 1, dtop + 1), (1, -D + 1, dtop + 1), None, mode="sub")
    door = lambda x, y, z: np.where(((np.floor(x) % 2) == 0)[..., None], av.hex_rgb("744624"), av.hex_rgb("8A582E"))
    g.box((-3, -D + 1, G0), (2, -D + 1, dtop), door)
    g.box((-2, -D + 1, dtop + 1), (1, -D + 1, dtop + 1), door)
    for z in (9, dtop - 3):
        g.box((-3, -D, z), (1, -D, z), "3A3A3E")
    g.voxel_set([(1.5, -D + 0.5, 14)], "D9B040")
    g.box((-4, -D - 1, G0), (-4, -D, dtop + 1), TIMBER_LT)
    g.box((3, -D - 1, G0), (3, -D, dtop + 1), TIMBER_LT)
    g.box((-4, -D - 1, dtop + 2), (3, -D, dtop + 3), TIMBER_LT)
    g.box((-5, -D - 4, F0 - 2), (4, -D - 2, F1 - 2), stones)
    g.box((-5, -D - 2, F0 - 2), (4, -D - 1, F1), stones)

    def window(cx, y_face, z0, w=6, h=8, outward=-1, shutters=True, box=True, shutter_col="3E6A86"):
        x0, x1 = cx - w // 2, cx + w // 2 - 1
        g.box((x0, y_face, z0), (x1, y_face - outward, z0 + h - 1), None, mode="sub")
        glass = lambda x, y, z: np.where(((z - z0) > h - 3)[..., None] & ((x - x0) < 2)[..., None], av.hex_rgb("9CC3DE"), av.hex_rgb("35597A"))
        g.box((x0, y_face - outward, z0), (x1, y_face - outward, z0 + h - 1), glass)
        g.box((cx - 1 + (w % 2), y_face - outward, z0), (cx - 1 + (w % 2), y_face - outward, z0 + h - 1), TIMBER)
        g.box((x0, y_face - outward, z0 + h // 2), (x1, y_face - outward, z0 + h // 2), TIMBER)
        yf = y_face + outward
        g.box((x0 - 1, yf, z0 - 1), (x1 + 1, yf, z0 - 1), TIMBER_LT)
        g.box((x0 - 1, yf, z0 + h), (x1 + 1, yf, z0 + h), TIMBER_LT)
        g.box((x0 - 1, yf, z0), (x0 - 1, yf, z0 + h - 1), TIMBER_LT)
        g.box((x1 + 1, yf, z0), (x1 + 1, yf, z0 + h - 1), TIMBER_LT)
        if shutters:
            g.box((x0 - 4, yf, z0), (x0 - 2, yf, z0 + h - 1), shutter_col)
            g.box((x1 + 2, yf, z0), (x1 + 4, yf, z0 + h - 1), shutter_col)
        if box:
            g.box((x0 - 1, yf + outward, z0 - 3), (x1 + 1, yf + outward * 2, z0 - 2), "8A5A32")
            rng = np.random.default_rng(abs(int(cx * 7 + z0)))
            for x in range(x0 - 1, x1 + 2):
                if rng.random() < 0.8:
                    c = ["D64B3A", "EBC63E", "EEEAE0", "C86A9A"][rng.integers(0, 4)]
                    g.voxel_set([(x, yf + outward * 2 + (rng.integers(0, 2) * -outward), z0 - 1)], c)

    if a:
        window(-14, -D, 12)
        window(14, -D, 12)
        window(-14, -D - J, 31, box=False)
        window(12, -D - J, 31, box=False)
        window(0, -D - J, 32, w=4, h=7, shutters=False, box=False)
        window(-12, D - 1, 12, outward=1, box=False)
        window(8, D - 1 + J, 31, outward=1, box=False)
    else:
        window(-11, -D, 11, shutter_col="6A7E3A")
        window(10, -D, 11, shutter_col="6A7E3A")
        window(0, D - 1, 11, outward=1, box=False, shutter_col="6A7E3A")

    # roof: gable along x; solid attic under it (no inner faces)
    over = 4
    yl = D + J + over
    slope = 1.05 if a else 1.2
    thick = 2.6 if a else 3.4

    def roof(x, y, z):
        zr = EAVE + (yl - np.abs(y)) * slope
        return (np.abs(x) <= W + 3) & (np.abs(y) <= yl) & (z <= zr) & (z > zr - thick)

    if a:
        ROOF = ["AE4A30", "9C4029", "BA5636"]

        def roof_col(x, y, z):
            row = np.floor((yl - np.abs(y)) / 2.0)
            k = ((row * 2 + (cell(x, row, 0, 6.0, 3) > 0.8)) % 3).astype(int)
            out = np.stack([av.hex_rgb(c) for c in ROOF])[k]
            return np.where((np.abs(x) > W + 1.5)[..., None], av.hex_rgb("7A2E20"), out)
    else:
        THATCH = ["C6A256", "B48F48", "D2B066"]

        def roof_col(x, y, z):
            row = np.floor((yl - np.abs(y)) / 2.5)
            k = ((row + (cell(x, row, 0, 5.0, 4) > 0.7)) % 3).astype(int)
            out = np.stack([av.hex_rgb(c) for c in THATCH])[k]
            return np.where((np.abs(x) > W + 1.5)[..., None], av.hex_rgb("9A7A3C"), out)

    top_z = int(EAVE + yl * slope + 3)
    g.add(m_fn(roof, (-W - 4, -yl - 1, EAVE - 4), (W + 4, yl + 1, top_z)), roof_col)

    def attic(x, y, z):
        zr = EAVE + (yl - np.abs(y)) * slope - thick
        return (np.abs(x) <= W - 1) & (np.abs(y) <= D + J - 1) & (z >= EAVE - 1) & (z <= zr + 0.5)
    g.fill(m_fn(attic, (-W, -D - J, EAVE - 2), (W, D + J, top_z)), plaster)

    def gable(x, y, z):
        zr = EAVE + (D + J - np.abs(y)) * slope
        return (np.abs(y) <= D + J - 1) & (z >= EAVE - 1) & (z <= zr - 1) & (((x >= -W) & (x < -W + 2)) | ((x >= W - 2) & (x < W)))
    g.add(m_fn(gable, (-W - 1, -D - J, EAVE - 2), (W + 1, D + J, top_z)), plaster)
    for xf in (-W, W - 1):
        g.box((xf, -1, EAVE - 1), (xf, 0, int(EAVE + (D + J) * slope)), TIMBER, mode="paint")
        g.box((xf, -D - J + 1, EAVE - 1), (xf, D + J - 2, EAVE), TIMBER, mode="paint")
    g.box((-W - 3, -1, int(EAVE + yl * slope)), (W + 2, 0, int(EAVE + yl * slope) + 2), "6E2A1E" if a else "8E6E36")
    # chimney
    cx0 = 12 if a else -12
    g.box((cx0, 4, F0), (cx0 + 5, 9, top_z - 2), stones)
    g.box((cx0 - 1, 3, top_z - 4), (cx0 + 6, 10, top_z - 3), "7A746A")
    # lantern and barrels / woodpile
    g.box((5, -D - 2, 17), (5, -D - 1, 17), "3A3A3E")
    g.box((5, -D - 3, 14), (6, -D - 2, 16), "FFC560")
    g.box((5, -D - 3, 13), (6, -D - 2, 13), "3A3A3E")
    if a:
        for (bx, by) in ((W + 3, -D + 3), (W + 3, -D + 8)):
            g.cylinder((bx, by, 3.5), 2.6, 3.5, lambda x, y, z: np.where(((np.abs(z - 3.5) > 2.2) | (np.abs(z - 3.5) < 0.6))[..., None], av.hex_rgb("4A4A4E"), av.hex_rgb("8E5A30")))
    else:
        g.box((W + 1, -D + 2, F0), (W + 4, D - 3, 7), lambda x, y, z: np.where(((np.floor(y) + np.floor(z)) % 2 == 0)[..., None], av.hex_rgb("B08A5A"), av.hex_rgb("7A5232")))
    return g


# ----------------------------------------------------------------------------- placement

def surface_z(T, x, y, r=0.0):
    i = int(np.clip((x + HALF) / TV, 0, N - 1))
    j = int(np.clip((y + HALF) / TV, 0, N - 1))
    k = int(r / TV)
    return (T[max(i - k, 0):i + k + 1, max(j - k, 0):j + k + 1].min() + 1) * TV


def plan_trees(X, Y, T, masks):
    rng = np.random.default_rng(7)
    zones = [  # (centre x, y, radius, tries, spacing, species weights)
        ((-20, 20), 11, 60, 3.4, {"Pine": 0.6, "Oak": 0.4}),
        ((19, 18), 10, 40, 4.0, {"Oak": 0.5, "Lime": 0.3, "Pine": 0.2}),
        ((25, -2), 9, 40, 3.6, {"Maple": 0.55, "Birch": 0.45}),
        ((-14, -9), 9.5, 24, 3.2, {"Birch": 0.8, "Lime": 0.2}),
        ((-22, -20), 8, 20, 3.8, {"Oak": 0.5, "Maple": 0.5}),
        ((20, -24), 8, 16, 3.8, {"Pine": 0.5, "Lime": 0.5}),
        ((0, 0), 30, 70, 4.5, {"Pine": 0.35, "Oak": 0.25, "Lime": 0.2, "Maple": 0.1, "Birch": 0.1}),
    ]
    placed = [("Lime", -1.0, 15.5), ("Maple", 13.5, 12.5), ("Oak", -11.0, -19.5), ("Birch", 2.0, -24.0)]
    house_boxes = [(HOUSE_A[0], HOUSE_A[1], 4.4, 4.0), (HOUSE_B[0], HOUSE_B[1], 3.6, 3.4), (WELL[0], WELL[1], 1.6, 1.6),
                   (CAMP[0], CAMP[1], 4.5, 4.5)]
    for (cx, cy), rad, tries, spacing, weights in zones:
        names = list(weights)
        probs = np.array([weights[n] for n in names])
        probs = probs / probs.sum()
        for _ in range(tries):
            a = rng.uniform(0, 2 * math.pi)
            r = rad * math.sqrt(rng.uniform(0, 1))
            x, y = cx + r * math.cos(a), cy + r * math.sin(a)
            if abs(x) > 30.5 or abs(y) > 30.5:
                continue
            if rad > 20 and max(abs(x), abs(y)) < 24:
                continue          # the generic zone only fills the rim
            i, j = int((x + HALF) / TV), int((y + HALF) / TV)
            if masks["road_rel"][i, j] < 2.2 or masks["pond"][i, j] or masks["shore"][i, j]:
                continue
            if any(abs(x - bx) < bw and abs(y - by) < bh for bx, by, bw, bh in house_boxes):
                continue
            nb = T[max(i - 3, 0):i + 4, max(j - 3, 0):j + 4]
            if nb.max() - nb.min() > 3:
                continue
            if any(math.hypot(x - px, y - py) < spacing for _, px, py in placed):
                continue
            placed.append((names[int(rng.choice(len(names), p=probs))], x, y))
    return placed


def build_scene(collection):
    X, Y, T, masks = terrain_levels()
    trees = plan_trees(X, Y, T, masks)
    tg, grass_ok = terrain_grid(X, Y, T, masks, trees)
    origin = (HALF, HALF, 0.0)
    terrain = chunked(tg, "AD_Terrain", CHUNK, origin, collection)
    wg = water_grid(T, masks)
    water = av.to_object(wg, "AD_Water", material=av.water_material(), collection=collection, origin=origin)
    water.location.z = -0.1
    stats = {"terrain": av.tri_stats(terrain)[0], "water": av.tri_stats([water])[0]}

    # ---------------------------------------------------------------- LOD assets (instances)
    assets = {}

    def lod_asset(name, grids, f=2, keep=2):
        lod0 = grids_arrays(grids)
        lod1 = grids_arrays([av.downsample(g, f, keep) for g in grids])
        m0 = av.mesh_object(name + "_LOD0", *lod0, None, collection).data
        m1 = av.mesh_object(name + "_LOD1", *lod1, None, collection).data
        assets[name] = (m0, m1)
        stats[name] = (len(lod0[1]), len(lod1[1]))

    for kind in ("Oak", "Lime", "Pine", "Birch", "Maple"):
        for v, seed in (("A", 11), ("B", 23)):
            lod_asset(f"AD_Tree{kind}_{v}", tree(kind, seed + len(kind)))
    lod_asset("AD_HouseA", [building("A")], keep=4)
    lod_asset("AD_HouseB", [building("B")], keep=4)
    lod_asset("AD_Boulder", [rock(51, 2.2, CV)], keep=3)
    for o in list(collection.objects):            # the LOD source objects are templates only
        if o.name.endswith("_LOD0") or o.name.endswith("_LOD1"):
            bpy.data.objects.remove(o)

    singles = {"AD_Bush": bush(61), "AD_BushBerry": bush(62, True), "AD_Rock": rock(63), "AD_RockB": rock(64, 0.7),
               "AD_Fence": fence(), "AD_Well": well(), "AD_Campfire": campfire(), "AD_Tent": tent(), "AD_Log": log()}
    single_mesh = {}
    lib = bpy.data.collections.new("AD_PropLibrary")
    bpy.context.scene.collection.children.link(lib)
    for name, g in singles.items():
        o = av.to_object(g, name, collection=lib)
        single_mesh[name] = o.data
        stats[name] = av.tri_stats([o])[0]

    rng = np.random.default_rng(42)
    placed = []

    def place(name, x, y, rot=None, z=None, r=0.0):
        z = surface_z(T, x, y, r) if z is None else z
        rot = int(rng.integers(0, 4)) * 90 if rot is None else rot
        placed.append((name, float(x), float(y), float(z), float(rot)))

    place("AD_HouseA", HOUSE_A[0], HOUSE_A[1], rot=0, z=(PLATEAU + 1) * TV)
    place("AD_HouseB", HOUSE_B[0], HOUSE_B[1], rot=0, z=(PLATEAU + 1) * TV)
    place("AD_Well", WELL[0], WELL[1], rot=0, z=(PLATEAU + 1) * TV)
    for x in (-10.0, -8.0, 11.0, 13.0):
        place("AD_Fence", x, 2.4, rot=0, z=(PLATEAU + 1) * TV)
    place("AD_Fence", -12.2, 6.0, rot=90, z=(PLATEAU + 1) * TV)
    place("AD_Fence", -12.2, 8.0, rot=90, z=(PLATEAU + 1) * TV)
    place("AD_Campfire", CAMP[0], CAMP[1], rot=0)
    place("AD_Tent", CAMP[0] + 3.2, CAMP[1] + 2.6, rot=180)
    place("AD_Log", CAMP[0] - 2.2, CAMP[1] + 1.0, rot=90)
    place("AD_Log", CAMP[0] + 1.0, CAMP[1] - 2.4, rot=0)
    for name, x, y in trees:
        place(f"AD_Tree{name}_{'A' if rng.random() < 0.5 else 'B'}", x, y, rot=int(rng.integers(0, 4)) * 90, r=0.4)
    for x, y in [(19.5, 13.0), (14.0, 22.0), (-18.0, 13.5), (23.0, 8.0), (-25.0, -6.0), (9.0, -22.0), (-9.5, 24.0)]:
        place("AD_Boulder", x, y, r=0.8)
    bush_spots = [(-9.5, -2.0), (3.2, 15.8), (15.5, 2.5), (-2.5, -12.0), (10.5, -18.0), (-17.5, 2.0), (6.0, -4.0),
                  (-11.0, 16.5), (16.0, 9.0), (-4.5, 5.0), (12.5, -6.5), (-20.5, -14.0), (20.0, -10.0), (-8.0, -27.5)]
    for k, (x, y) in enumerate(bush_spots):
        place("AD_BushBerry" if k % 4 == 0 else "AD_Bush", x, y)
    for x, y in [(-11.0, -15.5), (6.5, -15.0), (-16.5, 6.5), (17.0, -3.0), (2.5, -27.0), (-26.0, 10.0), (24.0, 22.0),
                 (-6.0, 0.5), (10.0, 0.0), (-1.0, 22.5)]:
        place("AD_Rock" if rng.random() < 0.5 else "AD_RockB", x, y)

    # ---------------------------------------------------------------- grass + flowers merged into detail chunks
    details = {"tA": tuft(71), "tB": tuft(72), "tC": tuft(73),
               "fR": flower(81, "D64B3A"), "fY": flower(82, "EBC63E", "C8862A"), "fW": flower(83, "EEEAE0"),
               "fB": flower(84, "6F86D6"), "fP": flower(85, "9A6CC8")}
    darr = {k: av.build_arrays(g) for k, g in details.items()}
    meadow = fbm(X, Y, 5.0, 77)
    buckets = {}
    tree_xy = np.array([(x, y) for _, x, y in trees])
    count = 0
    for _ in range(5200):
        i, j = rng.integers(0, N, size=2)
        if not grass_ok[i, j] or masks["road_rel"][i, j] < 1.35 or masks["plateau"][i, j] and rng.random() < 0.6:
            continue
        x, y = float(X[i, j]), float(Y[i, j])
        if any(abs(x - bx) < bw and abs(y - by) < bh for bx, by, bw, bh in
               [(HOUSE_A[0], HOUSE_A[1], 3.9, 3.6), (HOUSE_B[0], HOUSE_B[1], 3.0, 2.9), (WELL[0], WELL[1], 1.2, 1.2)]):
            continue
        nb = T[max(i - 1, 0):i + 2, max(j - 1, 0):j + 2]
        if nb.min() < T[i, j] and rng.random() < 0.75:
            continue
        m = meadow[i, j]
        r = rng.random()
        if m > 0.56 and r < 0.34:
            key = ["fR", "fY", "fW", "fB", "fP"][int(rng.integers(0, 5 if m > 0.62 else 2))]
        elif r < 0.14 + 0.22 * m + (0.12 if np.min(np.hypot(tree_xy[:, 0] - x, tree_xy[:, 1] - y)) < 3.0 else 0):
            key = ["tA", "tB", "tC"][int(rng.integers(0, 3))]
        else:
            continue
        v, t, c = darr[key]
        rot = int(rng.integers(0, 4))
        cs, sn = [(1, 0), (0, 1), (-1, 0), (0, -1)][rot]
        vv = v.copy()
        vv[:, 0], vv[:, 1] = v[:, 0] * cs - v[:, 1] * sn, v[:, 0] * sn + v[:, 1] * cs
        vv += np.array((x + rng.uniform(-0.1, 0.1), y + rng.uniform(-0.1, 0.1), (T[i, j] + 1) * TV), np.float32)
        ck = (min(i // CHUNK, N // CHUNK - 1), min(j // CHUNK, N // CHUNK - 1))
        buckets.setdefault(ck, []).append((vv, t, c))
        count += 1
    detail_objs = []
    for (ci, cj), parts in sorted(buckets.items()):
        v, t, c = merge_arrays(parts)
        detail_objs.append(av.mesh_object(f"AD_Detail_{ci}_{cj}", v, t, c, None, collection))
    stats["detail_items"] = count
    stats["detail_tris"] = av.tri_stats(detail_objs)[0]

    # ---------------------------------------------------------------- distant rings
    ring = chunked(near_ring(), "AD_FarHills", 40, (0, 0, 0), collection, cull_view=True)
    mount = chunked(mountains(), "AD_Mountains", 42, (0, 0, 0), collection, cull_view=True)
    stats["far_hills"] = av.tri_stats(ring)[0]
    stats["mountains"] = av.tri_stats(mount)[0]

    # ---------------------------------------------------------------- instances
    objs = []
    for k, (name, x, y, z, rot) in enumerate(placed):
        if name in assets:
            root = bpy.data.objects.new(f"{name}_{k:03d}", None)
            collection.objects.link(root)
            root.location = (x, y, z)
            root.rotation_euler = (0, 0, math.radians(rot))
            for li, mesh in enumerate(assets[name]):
                child = bpy.data.objects.new(f"{name}_{k:03d}_LOD{li}", mesh)
                collection.objects.link(child)
                child.parent = root
            objs.append(root)
            objs.extend(root.children)
        else:
            o = bpy.data.objects.new(f"{name}_{k:03d}", single_mesh[name])
            collection.objects.link(o)
            o.location = (x, y, z)
            o.rotation_euler = (0, 0, math.radians(rot))
            objs.append(o)
    counts = {}
    for name, *_ in placed:
        counts[name] = counts.get(name, 0) + 1
    points = {
        "hero_spawn": [-5.6, -23.0, surface_z(T, -5.6, -23.0)], "hero_yaw_target": [-2.0, -17.0],
        "goblin_spawns": [[CAMP[0] + dx, CAMP[1] + dy, surface_z(T, CAMP[0] + dx, CAMP[1] + dy)]
                          for dx, dy in ((-3.0, -2.5), (2.5, -3.5), (-1.0, 3.5), (4.0, 0.5))],
        "camp": [CAMP[0], CAMP[1], surface_z(T, CAMP[0], CAMP[1])],
        "house_a": [HOUSE_A[0], HOUSE_A[1], (PLATEAU + 1) * TV],
        "bounds": HALF - 0.6,
    }
    return terrain + [water] + detail_objs + ring + mount + objs, stats, counts, points


def render_world(out):
    sun = av.setup_render(res=(1600, 900), samples=24, sun_strength=4.0)
    av.key_from(sun, (-40, -45, 0), yaw=-25, pitch=46)
    bpy.context.scene.world.node_tree.nodes  # noqa: B018
    for o in bpy.context.scene.objects:          # Blender shows every LOD at once; Unity's LODGroup picks one
        if o.name.endswith("_LOD1"):
            o.hide_render = True
    shots = {
        "world2_panorama_blender": ((-27, -36, 21), (3, 3, 1), 22),
        "world2_village_blender": ((3.0, -3.2, 4.0), (6.5, 6.5, 3.2), 26),
        "world2_game_blender": ((-6.2, -29.0, 4.6), (-4.6, -17.0, 2.2), 26),
    }
    for name, (loc, tgt, lens) in shots.items():
        cam = av.camera_look("cam_" + name, loc, tgt, lens=lens)
        cam.data.clip_end = 3000
        av.render_to(cam, os.path.join(out, name + ".png"))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    col = bpy.data.collections.new("AD_World2")
    bpy.context.scene.collection.children.link(col)
    objs, stats, counts, points = build_scene(col)
    print("AD_WORLD2_STATS " + json.dumps({"tris": stats, "instances": counts}))
    if "--fbx" in args:
        av.export_fbx(args["--fbx"], objs)
        with open(os.path.splitext(args["--fbx"])[0] + ".points.json", "w", encoding="utf-8") as f:
            json.dump(points, f, indent=1)
    if "--renders" in args:
        lib = bpy.data.collections.get("AD_PropLibrary")
        if lib:
            lib.hide_render = True
        render_world(args["--renders"])
    if "--blend" in args:
        os.makedirs(os.path.dirname(os.path.abspath(args["--blend"])), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["--blend"]))


if __name__ == "__main__":
    main()

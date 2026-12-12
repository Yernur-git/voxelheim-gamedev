"""Art Direction v1 sample: a 40 x 40 m world diorama.

Terrain: 0.25 m voxels, terraced hills, a winding dirt road, a pond with a sandy shore.
Props: 0.125 m voxels - round voxel trees, bushes, grass tufts, flowers, rocks, a medieval
timber-frame house. Props are shared meshes placed as instances (Unity: one mesh per variant).

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_world.py -- \
      [--fbx Assets/_Project/ArtDirection/Models/AD_World.fbx] [--blend Art/Source/Blender/ArtDirection/AD_World.blend] \
      [--renders Art/Review/ArtDirection_v1]
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import artdir_voxel as av  # noqa: E402
from artdir_voxel import m_and, m_ellipsoid, m_fn, m_rbox  # noqa: E402

TV = 0.25    # terrain voxel
PV = 0.125   # prop voxel
SIZE = 40.0  # diorama size, metres
N = int(SIZE / TV)
HALF = SIZE / 2
WATER_LEVEL = 4          # water surface at WATER_LEVEL * TV metres
HOUSE_C = (5.0, 7.6)     # house centre (x, y), metres; door faces -y
HOUSE_LEVEL = 9          # terrain top voxel index under the house

# ----------------------------------------------------------------------------- palette
GRASS = ["7CC646", "6CB83F", "8BD04C", "5FAA3A"]
GRASS_SIDE = "5DA238"
DIRT = ["B27440", "9C6236", "C08048"]
STONE = ["8C857A", "7A746A"]
PATH = ["D6B27A", "C9A36C", "DDBC86"]
PEBBLE = "A9A399"
SAND = "E8D49C"
POND_BED = ["9A9466", "7F8A62", "5F7A5E"]
WATER_TOP = "49A8E0"
WATER_DEEP = "2C6FAE"


# ----------------------------------------------------------------------------- noise

def value_noise(x, y, scale, seed):
    rng = np.random.default_rng(seed)
    lat = rng.random((64, 64)).astype(np.float32)
    gx, gy = x / scale, y / scale
    x0, y0 = np.floor(gx).astype(int), np.floor(gy).astype(int)
    fx, fy = gx - x0, gy - y0
    fx = fx * fx * (3 - 2 * fx)
    fy = fy * fy * (3 - 2 * fy)

    def L(i, j):
        return lat[i % 64, j % 64]

    a = L(x0, y0) * (1 - fx) + L(x0 + 1, y0) * fx
    b = L(x0, y0 + 1) * (1 - fx) + L(x0 + 1, y0 + 1) * fx
    return a * (1 - fy) + b * fy


def fbm(x, y, scale, seed, octaves=4):
    out = np.zeros_like(x, dtype=np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        out += amp * value_noise(x + 100 * o, y - 50 * o, scale / (2 ** o), seed + o)
        tot += amp
        amp *= 0.5
    return out / tot


def gauss(dx, dy, r):
    return np.exp(-(dx * dx + dy * dy) / (r * r))


def smoothstep(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ----------------------------------------------------------------------------- road

ROAD_PTS = [(-7.5, -21.0), (-4.0, -14.5), (-6.0, -8.0), (-3.5, -2.5), (1.5, -0.5), (4.6, 1.4), (5.0, 4.2)]
ROAD_HALF_W = 1.25


def catmull(pts, samples=24):
    p = [pts[0]] + pts + [pts[-1]]
    out = []
    for i in range(1, len(p) - 2):
        p0, p1, p2, p3 = (np.array(v, np.float64) for v in p[i - 1:i + 3])
        for t in np.linspace(0, 1, samples, endpoint=False):
            t2, t3 = t * t, t * t * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(np.array(pts[-1], np.float64))
    return np.array(out)


def dist_to_polyline(X, Y, poly):
    best = np.full(X.shape, 1e9, np.float32)
    best_t = np.zeros(X.shape, np.float32)
    acc = 0.0
    total = np.sum(np.linalg.norm(np.diff(poly, axis=0), axis=1))
    for a, b in zip(poly[:-1], poly[1:]):
        ab = b - a
        L2 = ab @ ab
        t = np.clip(((X - a[0]) * ab[0] + (Y - a[1]) * ab[1]) / L2, 0, 1)
        dx = X - (a[0] + t * ab[0])
        dy = Y - (a[1] + t * ab[1])
        d = np.sqrt(dx * dx + dy * dy)
        m = d < best
        best[m] = d[m]
        best_t[m] = ((acc + t * math.sqrt(L2)) / total)[m]
        acc += math.sqrt(L2)
    return best, best_t


# ----------------------------------------------------------------------------- terrain

def terrain_levels():
    c = (np.arange(N, dtype=np.float32) + 0.5) * TV - HALF
    X, Y = np.meshgrid(c, c, indexing="ij")
    n1 = fbm(X, Y, 9.0, 3)
    h = 1.05 + 0.5 * (n1 - 0.5)
    h += 5.6 * gauss(X - 11, Y - 13, 8.5) + 1.2 * gauss(X - 15, Y - 4, 4.5)    # big hill NE
    h += 3.8 * gauss(X + 13, Y - 11, 6.5) + 1.6 * gauss(X + 6, Y - 16, 4.0)    # hill NW
    h += 2.2 * gauss(X - 14, Y + 13, 5.0)                                      # mound SE
    h += 0.9 * (fbm(X, Y, 5.0, 9) - 0.5) * smoothstep(1.5, 3.5, h)             # rough hills

    # pond (SW), irregular outline
    wob = 1.0 + 0.18 * (fbm(X, Y, 3.0, 21) - 0.5) * 2
    pr = np.sqrt(((X + 9.5) / 6.2) ** 2 + ((Y + 7.5) / 4.6) ** 2) / wob
    bed = 0.35 + 0.65 * np.clip(pr, 0, 1) ** 2
    h = np.where(pr < 1.0, np.minimum(h, bed), h)
    shore = (pr >= 1.0) & (pr < 1.32)
    h = np.where(shore, np.minimum(h, 1.02 + 0.2 * (pr - 1.0)), h)

    # house plateau
    hx, hy = HOUSE_C
    rx = np.maximum(np.abs(X - hx) - 3.9, 0)
    ry = np.maximum(np.abs(Y - (hy - 0.6)) - 3.6, 0)
    w = 1 - smoothstep(0.0, 2.2, np.sqrt(rx * rx + ry * ry))
    h = h * (1 - w) + (HOUSE_LEVEL + 0.5) * TV * w

    # road: follow a smoothed height profile along the curve
    poly = catmull(ROAD_PTS)
    d, t = dist_to_polyline(X, Y, poly)
    # sample terrain along the road and smooth it
    idx = np.clip(((poly + HALF) / TV).astype(int), 0, N - 1)
    prof = h[idx[:, 0], idx[:, 1]].astype(np.float64)
    k = 9
    prof = np.convolve(np.pad(prof, k, mode="edge"), np.ones(2 * k + 1) / (2 * k + 1), mode="same")[k:-k]
    prof = np.maximum(prof, 1.08)
    road_h = np.interp(t, np.linspace(0, 1, len(prof)), prof)
    rw = 1 - smoothstep(ROAD_HALF_W, ROAD_HALF_W + 1.6, d)
    h = h * (1 - rw) + road_h * rw

    T = np.floor(h / TV).astype(np.int32)
    # terraces: double steps on hills, occasional single-step ledges
    ledge = (fbm(X, Y, 4.0, 33) > 0.62).astype(np.int32)
    hill = T > 7
    T = np.where(hill, (T // 2) * 2 + ledge * (T % 2), T)
    T = np.where(w > 0.97, HOUSE_LEVEL, T)
    T = np.maximum(T, 1)
    masks = {"road": d < ROAD_HALF_W + 0.15 * (fbm(X, Y, 1.5, 5) - 0.5) * 4, "road_d": d,
             "pond": pr < 1.0, "shore": shore | ((pr < 1.0) & (T >= WATER_LEVEL)), "plateau": w > 0.97}
    return X, Y, T, masks


def terrain_grid(X, Y, T, masks):
    H = int(T.max()) + 2
    g = av.Grid((0, 0, 0), (N, N, H), TV)
    z = np.arange(H)[None, None, :]
    g.occ = z <= T[:, :, None]
    rng = np.random.default_rng(4)
    rgb = np.zeros((N, N, H, 3), np.float32)
    # strata
    band = ((z + (fbm(X, Y, 6.0, 12)[:, :, None] * 3).astype(int)) // 3) % 3
    for i, col in enumerate(DIRT):
        rgb[np.broadcast_to(band == i, (N, N, H))] = av.hex_rgb(col)
    deep = np.broadcast_to(z < 2, (N, N, H))
    rgb[deep] = av.hex_rgb(STONE[0])
    # top voxel colour
    tone = np.clip((fbm(X, Y, 6.0, 7) * 1.25 - 0.1) * len(GRASS), 0, len(GRASS) - 1).astype(int)
    top = av.hex_rgb(GRASS[0])[None, None, :].repeat(N, 0).repeat(N, 1)
    for i, col in enumerate(GRASS):
        top[tone == i] = av.hex_rgb(col)
    road = masks["road"]
    pt = rng.integers(0, len(PATH), size=(N, N))
    for i, col in enumerate(PATH):
        top[road & (pt == i)] = av.hex_rgb(col)
    top[road & (rng.random((N, N)) < 0.05)] = av.hex_rgb(PEBBLE)
    top[masks["shore"] & ~road] = av.hex_rgb(SAND)
    bed = masks["pond"] & (T < WATER_LEVEL)
    depth = np.clip(WATER_LEVEL - 1 - T, 0, 2)
    for i, col in enumerate(POND_BED):
        top[bed & (depth == i)] = av.hex_rgb(col)
    ii, jj = np.meshgrid(np.arange(N), np.arange(N), indexing="ij")
    rgb[ii, jj, T] = top
    # grass lip: the voxel under a grass top stays green on cliff faces (1 voxel)
    grass_top = ~road & ~masks["shore"] & ~bed
    lip = np.clip(T - 1, 0, None)
    rgb[ii[grass_top], jj[grass_top], lip[grass_top]] = av.hex_rgb(GRASS_SIDE)
    g.rgb = rgb
    return g, grass_top & (T >= WATER_LEVEL)


def water_grid(T, masks):
    g = av.Grid((0, 0, 0), (N, N, WATER_LEVEL), TV)
    z = np.arange(WATER_LEVEL)[None, None, :]
    g.occ = (z > T[:, :, None]) & masks["pond"][:, :, None]
    depth = (WATER_LEVEL - 1 - T).clip(0, 3) / 3.0
    col = av.mix(WATER_TOP, WATER_DEEP, depth)
    g.rgb = np.broadcast_to(col[:, :, None, :], (N, N, WATER_LEVEL, 3)).astype(np.float32).copy()
    return g


def chunked_objects(g, name, size, material, collection, origin):
    objs = []
    n = g.shape[0] // size
    for ci in range(n):
        for cj in range(n):
            sub = av.Grid((ci * size, cj * size, 0), ((ci + 1) * size, (cj + 1) * size, g.shape[2]), g.voxel)
            sub.occ = g.occ[ci * size:(ci + 1) * size, cj * size:(cj + 1) * size].copy()
            sub.rgb = g.rgb[ci * size:(ci + 1) * size, cj * size:(cj + 1) * size].copy()
            if not sub.occ.any():
                continue
            # neighbours outside the chunk would hide faces; keep chunk borders closed only at the diorama edge
            o = to_object_with_neighbours(g, sub, f"{name}_{ci}_{cj}", material, collection, origin)
            objs.append(o)
    return objs


def to_object_with_neighbours(full, sub, name, material, collection, origin):
    """Mesh a chunk, culling faces against the neighbouring chunks too."""
    lo, hi = sub.lo, sub.hi
    a0 = max(lo[0] - 1, 0)
    a1 = min(hi[0] + 1, full.shape[0])
    b0 = max(lo[1] - 1, 0)
    b1 = min(hi[1] + 1, full.shape[1])
    ext = av.Grid((a0, b0, 0), (a1, b1, full.shape[2]), full.voxel)
    ext.occ = full.occ[a0:a1, b0:b1].copy()
    ext.rgb = full.rgb[a0:a1, b0:b1].copy()
    verts, tris, cols = av.build_arrays(ext)
    # keep only triangles whose centroid lies inside this chunk
    cen = verts[tris].mean(axis=1) / full.voxel
    keep = (cen[:, 0] >= lo[0]) & (cen[:, 0] <= hi[0]) & (cen[:, 1] >= lo[1]) & (cen[:, 1] <= hi[1])
    tris = tris[keep]
    cols = cols.reshape(-1, 3, 4)[keep].reshape(-1, 4)
    used = np.unique(tris)
    remap = -np.ones(len(verts), np.int64)
    remap[used] = np.arange(len(used))
    verts = verts[used] - np.array(origin, np.float32)
    tris = remap[tris]
    return av.mesh_object(name, verts, tris, cols, material, collection)


# ----------------------------------------------------------------------------- props

LEAF = ["4FA83A", "3E9334", "62BC44", "2F7A2C", "79CC4E"]
BARK = "7A5232"
BARK_DK = "5A3B22"


def tree(seed, height=26, blobs=6, spread=12.0, radius=(11, 15), palette=LEAF, trunk=(3.6, 2.4)):
    rng = np.random.default_rng(seed)
    R = int(spread + radius[1] * 1.3 + 4)
    g = av.Grid((-R, -R, 0), (R, R, int(height + radius[1] * 2.6 + 10)), PV, seed=seed)
    g.jitter_levels = 2
    # trunk with root flare and slight lean
    lean = rng.uniform(-2, 2, size=2)
    top = np.array((lean[0], lean[1], height))
    g.capsule((0, 0, 0), top, trunk[0], trunk[1], lambda x, y, z: np.where(((np.floor(x * 0.7 + z * 0.2)) % 3 == 0)[..., None], av.hex_rgb(BARK_DK), av.hex_rgb(BARK)), jitter=0.05)
    for a in np.linspace(0, 2 * math.pi, 5, endpoint=False) + rng.uniform(0, 1):
        g.capsule((0, 0, 3.0), (6.0 * math.cos(a), 6.0 * math.sin(a), 0.2), 2.4, 1.0, BARK_DK, jitter=0.05)
    # canopy blobs around the crown
    centres = [top + np.array((0, 0, radius[1] * 0.6))]
    for i in range(blobs - 1):
        a = 2 * math.pi * i / (blobs - 1) + rng.uniform(-0.3, 0.3)
        r = spread * rng.uniform(0.6, 1.0)
        centres.append(top + np.array((r * math.cos(a), r * math.sin(a), rng.uniform(-1, 6))))
    for c in centres[1:]:
        g.capsule(top - (0, 0, 4), c - (0, 0, 3), 1.6, 1.0, BARK, jitter=0.05)
    zmin = min(c[2] for c in centres) - radius[1]
    zmax = max(c[2] for c in centres) + radius[1]

    def leaf_col(x, y, z):
        t = np.clip((z - zmin) / (zmax - zmin), 0, 1)
        base = av.mix(palette[3], palette[0], t ** 0.8)
        hi = av.mix(palette[0], palette[4], 0.6)
        spark = (np.sin(x * 1.9 + y * 0.7) * np.sin(y * 1.5 - z * 0.9) > 0.55) & (t > 0.45)
        return np.where(spark[..., None], hi, base)

    for c in centres:
        r = rng.uniform(*radius)
        g.ellipsoid(c, (r, r, r * 0.85), leaf_col, jitter=0.06)
        for _ in range(5):  # leafy bumps
            v = rng.normal(size=3)
            v /= np.linalg.norm(v)
            v[2] = abs(v[2])
            g.ellipsoid(c + v * r * 0.85, (r * 0.38,) * 3, leaf_col, jitter=0.06)
    # ragged surface: remove a share of outer canopy voxels
    occ = g.occ.copy()
    inner = np.zeros_like(occ)
    inner[1:-1, 1:-1, 1:-1] = (occ[2:, 1:-1, 1:-1] & occ[:-2, 1:-1, 1:-1] & occ[1:-1, 2:, 1:-1]
                               & occ[1:-1, :-2, 1:-1] & occ[1:-1, 1:-1, 2:] & occ[1:-1, 1:-1, :-2])
    shell = occ & ~inner
    leafish = g.rgb[..., 1] > g.rgb[..., 0] * 1.15
    drop = shell & leafish & (rng.random(occ.shape) < 0.28)
    g.occ[drop] = False
    return g


def bush(seed):
    rng = np.random.default_rng(seed)
    g = av.Grid((-12, -12, 0), (12, 12, 14), PV, seed=seed)
    for i in range(4):
        c = (rng.uniform(-4, 4), rng.uniform(-4, 4), rng.uniform(4, 6))
        r = rng.uniform(4.5, 6.5)
        g.ellipsoid(c, (r, r, r * 0.8), lambda x, y, z: av.mix(LEAF[3], LEAF[2], np.clip(z / 11.0, 0, 1)), jitter=0.07)
    return g


def tuft(seed, tall=False):
    rng = np.random.default_rng(seed)
    g = av.Grid((-3, -3, 0), (3, 3, 7), PV, seed=seed)
    for _ in range(7 if tall else 5):
        x, y = rng.integers(-2, 2, size=2)
        hgt = int(rng.integers(3, 6) if tall else rng.integers(2, 4))
        for z in range(hgt):
            t = z / max(hgt - 1, 1)
            g.voxel_set([(x, y, z)], av.mix("4E9A32", "8FCB4E", t))
    return g


def flower(seed, petal, centre="F6D64A"):
    rng = np.random.default_rng(seed)
    g = av.Grid((-3, -3, 0), (3, 3, 7), PV, seed=seed)
    for _ in range(3):
        x, y = rng.integers(-2, 2, size=2)
        g.voxel_set([(x, y, 0), (x, y, 1)], "5AA638")
    sx, sy = rng.integers(-1, 1, size=2)
    h = int(rng.integers(3, 5))
    for z in range(h):
        g.voxel_set([(sx, sy, z)], "4C9A30")
    g.voxel_set([(sx + 1, sy, h), (sx - 1, sy, h), (sx, sy + 1, h), (sx, sy - 1, h)], petal)
    g.voxel_set([(sx, sy, h), (sx, sy, h + 1)], centre)
    g.voxel_set([(sx, sy, h + 1)], petal)
    return g


def rock(seed):
    rng = np.random.default_rng(seed)
    g = av.Grid((-9, -9, 0), (9, 9, 10), PV, seed=seed)
    for _ in range(3):
        c = (rng.uniform(-3, 3), rng.uniform(-3, 3), rng.uniform(1, 3))
        g.rbox(c, (rng.uniform(3, 5), rng.uniform(2.5, 4), rng.uniform(2, 3.5)), 1.5,
               lambda x, y, z: av.mix("6F6A62", "A39D92", np.clip(z / 7.0, 0, 1)), jitter=0.05,
               rot=(0, 0, rng.uniform(0, 90)))
    g.paint(m_fn(lambda x, y, z: z > 5.0), "6FA040", jitter=0.08)
    return g


# ----------------------------------------------------------------------------- house

PLASTER = "EFE4CB"
TIMBER = "5C3B22"
TIMBER_LT = "7A5230"
FOUND = ["9C968A", "868075", "B0AA9C"]
ROOF = ["B4492F", "9C3C28", "C25836"]
GLASS = "35597A"
GLASS_HI = "9CC3DE"
SHUTTER = "3E7090"


def house():
    """Footprint 6 x 5 m (48 x 40 voxels), door at front (-y). Origin: footprint centre, floor."""
    g = av.Grid((-30, -30, -2), (30, 28, 84), PV, seed=5)
    g.jitter_levels = 1
    W, D = 24, 20                 # half width / half depth in voxels
    F0, F1 = 0, 5                 # foundation
    G0, G1 = 6, 25                # ground floor
    J = 2                         # jetty overhang
    U0, U1 = 26, 43               # upper floor
    EAVE = 44

    def stones(x, y, z):
        row = np.floor(z / 2.5)
        bx = np.floor((x + y + row * 2) / 4.0)
        k = ((bx * 7 + row * 3) % 3).astype(int)
        cols = np.stack([av.hex_rgb(c) for c in FOUND])
        out = cols[k]
        mortar = ((z % 2.5) < 0.6)
        return np.where(mortar[..., None], av.hex_rgb("6E695F"), out)

    # foundation and plinth
    g.box((-W - 1, -D - 1, F0 - 2), (W, D, F1), stones, jitter=0.03)
    # ground floor walls (plaster), hollow
    g.box((-W, -D, G0), (W - 1, D - 1, G1), PLASTER, jitter=0.025)
    g.box((-W + 2, -D + 2, G0), (W - 3, D - 3, G1), None, mode="sub")
    # upper floor jettied front/back
    g.box((-W, -D - J, U0), (W - 1, D - 1 + J, U1), PLASTER, jitter=0.025)
    g.box((-W + 2, -D - J + 2, U0), (W - 3, D - 3 + J, U1), None, mode="sub")
    # joist ends under the jetty
    for x in range(-W + 1, W - 1, 4):
        g.box((x, -D - J, U0 - 1), (x + 1, -D + 1, U0 - 1), TIMBER)
        g.box((x, D - 2, U0 - 1), (x + 1, D - 1 + J, U0 - 1), TIMBER)

    def frame_paint(y_face, inward, z0, z1, posts):
        """Timber frame on a face y = y_face (1 voxel deep), posts at x positions."""
        yl, yh = (y_face, y_face) if inward > 0 else (y_face, y_face)
        g.box((-W, yl, z0), (W - 1, yh, z0 + 1), TIMBER, mode="paint")
        g.box((-W, yl, z1 - 1), (W - 1, yh, z1), TIMBER, mode="paint")
        for px in posts:
            g.box((px, yl, z0), (px + 1, yh, z1), TIMBER, mode="paint")

    posts = [-W, -W + 12, -3, 2, W - 14, W - 2]
    frame_paint(-D, 1, G0, G1, posts)
    frame_paint(D - 1, -1, G0, G1, posts)
    frame_paint(-D - J, 1, U0, U1, [-W, -W + 12, -1, W - 14, W - 2])
    frame_paint(D - 1 + J, -1, U0, U1, [-W, -W + 12, -1, W - 14, W - 2])
    # side faces: corner posts + rails
    for x_face in (-W, W - 1):
        g.box((x_face, -D, G0), (x_face, D - 1, G0 + 1), TIMBER, mode="paint")
        g.box((x_face, -D, G1 - 1), (x_face, D - 1, G1), TIMBER, mode="paint")
        g.box((x_face, -D - J, U1 - 1), (x_face, D - 1 + J, U1), TIMBER, mode="paint")
        g.box((x_face, -D - J, U0), (x_face, D - 1 + J, U0 + 1), TIMBER, mode="paint")
        for py in (-D, -1, D - 2):
            g.box((x_face, py, G0), (x_face, py + 1, G1), TIMBER, mode="paint")
        for py in (-D - J, -D + 10, D - 11, D - 2 + J):
            g.box((x_face, py, U0), (x_face, py + 1, U1), TIMBER, mode="paint")

    # diagonal braces in plain panels (front ground floor outer panels and upper floor)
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

    # door (front, arched, recessed)
    g.box((-3, -D - 1, G0), (2, -D + 1, 21), None, mode="sub")
    g.box((-2, -D - 1, 22), (1, -D + 1, 22), None, mode="sub")
    door_col = lambda x, y, z: np.where(((np.floor(x) % 2) == 0)[..., None], av.hex_rgb("7A4A26"), av.hex_rgb("8E5A30"))
    g.box((-3, -D + 1, G0), (2, -D + 1, 21), door_col, jitter=0.03)
    g.box((-2, -D + 1, 22), (1, -D + 1, 22), door_col)
    for z in (9, 18):
        g.box((-3, -D + 0, z), (1, -D + 0, z), "3A3A3E")
    g.voxel_set([(1.5, -D + 0.5, 14)], "D9B040")
    # door frame + lintel
    g.box((-4, -D - 1, G0), (-4, -D, 22), TIMBER_LT)
    g.box((3, -D - 1, G0), (3, -D, 22), TIMBER_LT)
    g.box((-4, -D - 1, 23), (3, -D, 24), TIMBER_LT)
    # stone steps
    g.box((-5, -D - 4, F0 - 2), (4, -D - 2, F1 - 2), stones)
    g.box((-5, -D - 2, F0 - 2), (4, -D - 1, F1), stones)

    def window(cx, y_face, z0, w=6, h=8, outward=-1, shutters=True, box=True):
        x0, x1 = cx - w // 2, cx + w // 2 - 1
        # recess
        g.box((x0, y_face, z0), (x1, y_face - outward, z0 + h - 1), None, mode="sub")
        glass = lambda x, y, z: np.where(((z - z0) > h - 3)[..., None] & ((x - x0) < 2)[..., None], av.hex_rgb(GLASS_HI), av.hex_rgb(GLASS))
        g.box((x0, y_face - outward, z0), (x1, y_face - outward, z0 + h - 1), glass)
        # mullions
        g.box((cx - 1 + (w % 2), y_face - outward, z0), (cx - 1 + (w % 2), y_face - outward, z0 + h - 1), TIMBER)
        g.box((x0, y_face - outward, z0 + h // 2), (x1, y_face - outward, z0 + h // 2), TIMBER)
        # frame
        yf = y_face + outward
        g.box((x0 - 1, yf, z0 - 1), (x1 + 1, yf, z0 - 1), TIMBER_LT)
        g.box((x0 - 1, yf, z0 + h), (x1 + 1, yf, z0 + h), TIMBER_LT)
        g.box((x0 - 1, yf, z0), (x0 - 1, yf, z0 + h - 1), TIMBER_LT)
        g.box((x1 + 1, yf, z0), (x1 + 1, yf, z0 + h - 1), TIMBER_LT)
        if shutters:
            sh = lambda x, y, z: np.where(((np.floor(z) % 3) == 0)[..., None], av.hex_rgb("2F5A76"), av.hex_rgb(SHUTTER))
            g.box((x0 - 4, yf, z0), (x0 - 2, yf, z0 + h - 1), sh)
            g.box((x1 + 2, yf, z0), (x1 + 4, yf, z0 + h - 1), sh)
        if box:
            g.box((x0 - 1, yf + outward, z0 - 3), (x1 + 1, yf + outward * 2, z0 - 2), "8A5A32")
            rng = np.random.default_rng(abs(int(cx * 7 + z0)))
            for x in range(x0 - 1, x1 + 2):
                if rng.random() < 0.8:
                    c = ["E2483D", "F5D547", "F2F2F2", "E86AA8"][rng.integers(0, 4)]
                    g.voxel_set([(x, yf + outward * 2 + (rng.integers(0, 2) * -outward), z0 - 1)], c)
                    g.voxel_set([(x, yf + outward * 2 + (rng.integers(0, 2) * -outward), z0 - 1 - 0)], c)
                g.voxel_set([(x, yf + outward * 2, z0 - 1)], "4C9A30") if rng.random() < 0.3 else None

    window(-14, -D, 12, w=6, h=8)
    window(14, -D, 12, w=6, h=8)
    window(-14, -D - J, 31, w=6, h=8, box=False)
    window(12, -D - J, 31, w=6, h=8, box=False)
    window(0, -D - J, 32, w=4, h=7, shutters=False, box=False)
    window(-12, D - 1, 12, w=6, h=8, outward=1, box=False)
    window(8, D - 1 + J, 31, w=6, h=8, outward=1, box=False)

    # gable roof, ridge along x
    over = 4
    yl = D + J + over

    def roof(x, y, z):
        zr = EAVE + (yl - np.abs(y)) * 1.05
        return (np.abs(x) <= W + 3) & (np.abs(y) <= yl) & (z <= zr) & (z > zr - 2.6)

    def roof_col(x, y, z):
        row = np.floor((yl - np.abs(y)) / 2.0)
        sh = np.floor((x + row * 2) / 3.0)
        k = ((sh * 5 + row * 3) % 3).astype(int)
        cols = np.stack([av.hex_rgb(c) for c in ROOF])
        out = cols[k]
        edge = (np.abs(x) > W + 1.5)
        return np.where(edge[..., None], av.hex_rgb("7E2E20"), out)

    g.add(m_fn(roof, (-W - 4, -yl - 1, EAVE - 3), (W + 4, yl + 1, 84)), roof_col)
    # gable walls (plaster triangles) with timber king post and X brace
    def gable(x, y, z):
        zr = EAVE + (D + J - np.abs(y)) * 1.05
        return (np.abs(y) <= D + J - 1) & (z >= EAVE - 1) & (z <= zr - 1) & (((x >= -W) & (x < -W + 2)) | ((x >= W - 2) & (x < W)))

    g.add(m_fn(gable, (-W - 1, -D - J, EAVE - 2), (W + 1, D + J, 84)), PLASTER, jitter=0.025)
    for xf in (-W, W - 1):
        g.box((xf, -1, EAVE - 1), (xf, 0, EAVE + D + J), TIMBER, mode="paint")
        g.box((xf, -D - J + 1, EAVE - 1), (xf, D + J - 2, EAVE), TIMBER, mode="paint")
        for i in range(0, 16):
            g.voxel_set([(xf, -i - 2, EAVE + 1 + i), (xf, i + 1, EAVE + 1 + i)], TIMBER, mode="paint")
    g.box((-W - 3, -1, EAVE + yl + 0), (W + 2, 0, EAVE + yl + 2), "6E2A1E")  # ridge cap
    # chimney
    g.box((12, 4, F0), (17, 9, 82), stones, jitter=0.03)
    g.box((11, 3, 80), (18, 10, 81), "7A746A")
    # lantern by the door
    g.box((5, -D - 2, 17), (5, -D - 1, 17), "3A3A3E")
    g.box((5, -D - 3, 14), (6, -D - 2, 16), "FFC560")
    g.box((5, -D - 3, 13), (6, -D - 2, 13), "3A3A3E")
    g.box((5, -D - 3, 17), (6, -D - 2, 17), "3A3A3E")
    # barrels beside the house
    for (bx, by) in ((W + 3, -D + 3), (W + 3, -D + 8)):
        g.cylinder((bx, by, 3.5), 2.6, 3.5, lambda x, y, z: np.where(((np.abs(z - 3.5) > 2.2) | (np.abs(z - 3.5) < 0.6))[..., None], av.hex_rgb("4A4A4E"), av.hex_rgb("8E5A30")), jitter=0.04)
    return g


def stage():
    """Round grass plinth (r = 2.5 m, top at z = 0) for character turnarounds in Unity."""
    g = av.Grid((-21, -21, -6), (21, 21, 0), PV, seed=13)
    g.jitter_levels = 1
    g.cylinder((0, 0, -3), 20, 3, lambda x, y, z: np.where((z > -1)[..., None], av.hex_rgb(GRASS[1]), av.hex_rgb(DIRT[0])), jitter=0.04)
    return g


# ----------------------------------------------------------------------------- scene

def surface_z(T, x, y):
    i = int(np.clip((x + HALF) / TV, 0, N - 1))
    j = int(np.clip((y + HALF) / TV, 0, N - 1))
    return (T[i, j] + 1) * TV


def build_scene(collection):
    X, Y, T, masks = terrain_levels()
    tg, grass_ok = terrain_grid(X, Y, T, masks)
    origin = (HALF / TV * TV, HALF / TV * TV, 0.0)  # grid (0,0) corner -> world (-20,-20)
    mat = av.vertex_material()
    terrain = chunked_objects(tg, "AD_Terrain", 40, mat, collection, origin)
    wg = water_grid(T, masks)
    water = av.to_object(wg, "AD_Water", material=av.water_material(), collection=collection, origin=origin)
    water.location.z = -0.1
    stats = {"terrain": av.tri_stats(terrain)[0], "water": av.tri_stats([water])[0]}

    # prop meshes (variants)
    lib = bpy.data.collections.new("AD_PropLibrary")
    bpy.context.scene.collection.children.link(lib)
    lib.hide_render = True
    variants = {
        "AD_TreeOak": tree(1, height=20, blobs=6, spread=13, radius=(14, 18), trunk=(4.2, 2.8)),
        "AD_TreeRound": tree(2, height=16, blobs=4, spread=9, radius=(12, 15), trunk=(3.6, 2.4)),
        "AD_TreeTall": tree(3, height=30, blobs=5, spread=9, radius=(10, 13), trunk=(3.4, 2.2),
                            palette=["5BB43E", "4A9E36", "6FC64A", "34803A", "8AD45A"]),
        "AD_Bush": bush(4),
        "AD_TuftA": tuft(5), "AD_TuftB": tuft(6, tall=True), "AD_TuftC": tuft(7),
        "AD_FlowerRed": flower(8, "E2483D"), "AD_FlowerYellow": flower(9, "F5D547", "E89A2C"),
        "AD_FlowerWhite": flower(10, "F4F4EE"), "AD_FlowerBlue": flower(11, "6A8CE8"),
        "AD_Rock": rock(12),
        "AD_House": house(),
    }
    meshes = {}
    for name, grid in variants.items():
        o = av.to_object(grid, name, collection=lib)
        meshes[name] = o.data
        stats[name] = av.tri_stats([o])[0]

    rng = np.random.default_rng(42)
    placements = []

    def place(name, x, y, rot=None, z=None):
        z = surface_z(T, x, y) if z is None else z
        rot = rng.integers(0, 4) * 90 if rot is None else rot
        placements.append({"asset": name, "pos": [round(float(x), 3), round(float(y), 3), round(float(z), 3)], "rotZ": float(rot)})

    # house on the plateau
    place("AD_House", HOUSE_C[0], HOUSE_C[1], rot=0, z=(HOUSE_LEVEL + 1) * TV)
    # trees: framing groups
    trees = [("AD_TreeOak", -13.5, 12.0), ("AD_TreeRound", -8.0, 15.5), ("AD_TreeTall", -16.0, 4.5),
             ("AD_TreeOak", 14.0, 15.5), ("AD_TreeRound", 16.5, 7.5), ("AD_TreeTall", 9.5, 16.5),
             ("AD_TreeRound", -2.5, 9.5), ("AD_TreeOak", 14.5, -9.0), ("AD_TreeTall", 17.0, -16.0),
             ("AD_TreeRound", -15.5, -16.5), ("AD_TreeOak", 3.2, -17.6), ("AD_TreeRound", 6.5, -6.0),
             ("AD_TreeTall", -3.5, -7.0)]
    for name, x, y in trees:
        place(name, x, y)
    for x, y in [(-10.5, 6.5), (0.5, 5.0), (10.0, 3.0), (-1.0, -11.0), (12.0, -14.5), (-17.5, -9.5), (8.5, 12.5)]:
        place("AD_Bush", x, y)
    for x, y in [(-14.5, -3.5), (-5.0, -3.2), (9.0, -1.5), (3.0, -17.5), (17.5, 1.0), (-12.0, 17.5)]:
        place("AD_Rock", x, y)
    # scatter grass and flowers on grass tops, away from road, house and trees
    meadow = fbm(X, Y, 5.0, 77)
    flowers = ["AD_FlowerRed", "AD_FlowerYellow", "AD_FlowerWhite", "AD_FlowerBlue"]
    tree_xy = np.array([(x, y) for _, x, y in trees])
    hx, hy = HOUSE_C
    for _ in range(4200):
        i, j = rng.integers(0, N, size=2)
        if not grass_ok[i, j] or masks["road_d"][i, j] < ROAD_HALF_W + 0.4:
            continue
        x, y = X[i, j], Y[i, j]
        if abs(x - hx) < 4.2 and abs(y - hy) < 3.6:
            continue
        if np.min(np.hypot(tree_xy[:, 0] - x, tree_xy[:, 1] - y)) < 1.0:
            continue
        # skip cells right at a cliff edge
        nb = T[max(i - 1, 0):i + 2, max(j - 1, 0):j + 2]
        if nb.min() < T[i, j]:
            if rng.random() < 0.7:
                continue
        m = meadow[i, j]
        r = rng.random()
        jx, jy = rng.uniform(-0.1, 0.1, size=2)
        if m > 0.55 and r < 0.30:
            place(flowers[int(rng.integers(0, 4 if m > 0.62 else 2))], x + jx, y + jy)
        elif r < 0.16 + 0.25 * m:
            place(["AD_TuftA", "AD_TuftB", "AD_TuftC"][int(rng.integers(0, 3))], x + jx, y + jy)

    props = []
    for k, p in enumerate(placements):
        o = bpy.data.objects.new(f"{p['asset']}_{k:04d}", meshes[p["asset"]])
        o.location = p["pos"]
        o.rotation_euler = (0, 0, math.radians(p["rotZ"]))
        collection.objects.link(o)
        props.append(o)
    counts = {}
    for p in placements:
        counts[p["asset"]] = counts.get(p["asset"], 0) + 1
    total = stats["terrain"] + stats["water"] + sum(stats[a] * c for a, c in counts.items())
    return terrain, water, props, stats, counts, total, T


def render_world(out, T):
    sun = av.setup_render(res=(1600, 900), samples=32, sun_strength=4.0)
    sc = bpy.context.scene
    sc.view_settings.exposure = 0.1
    from mathutils import Vector
    av.key_from(sun, (-30, -30, 0), yaw=-25, pitch=48)
    shots = {
        "world_panorama": ((-31, -38, 24), (1.5, 1.5, 1.5), 34),
        "world_village": ((-6.0, -10.0, 4.6), (5.0, 7.0, 3.2), 30),
        "world_pond": ((-1.5, -17.5, 3.2), (-9.0, -6.0, 1.0), 28),
    }
    for name, (loc, tgt, lens) in shots.items():
        cam = av.camera_look("cam_" + name, loc, tgt, lens=lens)
        av.render_to(cam, os.path.join(out, name + ".png"))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    col = bpy.data.collections.new("AD_World")
    bpy.context.scene.collection.children.link(col)
    terrain, water, props, stats, counts, total, T = build_scene(col)
    print("AD_WORLD_STATS " + json.dumps({"tris": stats, "instances": counts, "scene_tris": total}))
    if "--fbx" in args:
        av.export_fbx(args["--fbx"], terrain + [water] + props)
        st = av.to_object(stage(), "AD_Stage")
        av.export_fbx(os.path.join(os.path.dirname(args["--fbx"]), "AD_Stage.fbx"), [st])
        bpy.data.objects.remove(st)
    if "--renders" in args:
        render_world(args["--renders"], T)
    if "--blend" in args:
        os.makedirs(os.path.dirname(os.path.abspath(args["--blend"])), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["--blend"]))


if __name__ == "__main__":
    main()

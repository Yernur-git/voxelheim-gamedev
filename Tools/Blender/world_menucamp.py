"""Main menu camp: the evening forest camp behind the main menu and the race selection (World/MenuCamp).

Built with the Art Direction v2 voxel pipeline (artdir_voxel: per-voxel colour, baked corner AO, greedy
meshing) and the v2 prop generators of artdir_world2 (trees, bushes, rocks, grass, flowers, tent), so the camp
matches the game world. New props: seat logs, fire ring with coals, lanterns, bedrolls, sack, backpack,
firewood pile, stump, crates, mushrooms, lavender; a ground patch, hills with forest belts, a mountain range,
the Hollow Ruins tower and the lights of Oakhollow on the horizon.

One material for everything (vertex colour). Vertex alpha 0 marks emissive voxels (coals, lantern glass,
windows): the camp shader (World/MenuCamp/Shaders/MC_CampVoxel) makes them glow.

Layout (Unity coordinates, metres): the fire at the origin, the camera to the south (-Z) looking north (+Z).
Heroes sit at HERO_RADIUS from the fire at the angles of HEROES (degrees from +Z towards +X), facing the fire.
Each hero's log lies LOG_BACK behind the hero's feet, its top at SEAT_TOP (MENU_SEAT_CONTACT of
artdir_hero_menu_anim.py). The Unity builder (MenuCampBuilder) uses the same numbers (MenuCampLayout).

Objects in the FBX (pivots at the origin unless said otherwise):
  MC_Ground      ground patch (0.25 m voxels) with the dirt circle
  MC_Camp        fire ring, logs, gear, lantern frames + glass, tent, crates
  MC_Nature      trees, bushes, rocks, grass tufts, flowers
  MC_Backdrop    hills (1.5 m voxels), mountains (8 m), the ruins tower, village lights
  MC_HangingLantern  pivot at the hook (swings in Unity)

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/world_menucamp.py -- \
      [--fbx Assets/_Project/World/MenuCamp/Models/world_menucamp.fbx] \
      [--blend Art/Source/Blender/World/world_menucamp.blend] [--render Logs/polish/menucamp_blender.png]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import artdir_voxel as av  # noqa: E402
import artdir_world2 as w2  # noqa: E402
from artdir_voxel import m_fn  # noqa: E402
from artdir_world import fbm, smoothstep  # noqa: E402

V16 = 1.0 / 16.0          # near props
PV = w2.PV                # 0.125: v2 small props, trunks
TV = 0.25                 # ground

# ----------------------------------------------------------------------------- layout (Unity metres)
HERO_RADIUS = 1.3
HEROES = {"human": -60.0, "elf": 0.0, "orc": 60.0}
LOG_BACK = 0.30
SEAT_TOP = 0.277
LOG_R = 0.21
FIRE_RING_R = 0.55
POLE = (-2.5, 0.0, 0.3)
HOOK = (-2.16, 1.56, 0.3)   # tip of the crook pole (MenuCampLayout.HangingLanternHook)

# local palette (sRGB hex)
BARK_A, BARK_B, BARK_DK = "6A4528", "7C5331", "4A2F1B"
WOOD_END, WOOD_RING = "C79B62", "A57A47"
MOSS = ["4E7A34", "5E8C3C", "6E9A44"]
STONE_A, STONE_B, STONE_C = "8A867E", "77736C", "9C978D"
ASH, CHAR, CHAR_DK = "4A4440", "2E2420", "1C1512"
EMBER, EMBER_HI, EMBER_LO = "FF8A2A", "FFD36A", "D2401C"
IRON, IRON_DK = "3D3A38", "2A2826"
GLASS = "FFD27A"
CLOTH = {"red": ("A8302C", "7E1E1E"), "green": ("3E6E3A", "2A4E28"), "blue": ("2F5A8C", "21406A"),
         "tan": ("B79A6A", "927A50"), "brown": ("7A5232", "5A3A22")}
LEATHER, LEATHER_DK, ROPE = "7A4826", "553018", "C2A26E"
LAVENDER = ["8C64C8", "7A52B4", "A07AD8"]
DUSK_TREE = ["2C4A2E", "33573A", "264027"]


def U(x, y, z):
    """Unity position -> Blender (Unity = (-bx, bz, -by))."""
    return (-x, -z, y)


def yaw_b(yaw_unity):
    """Unity yaw (degrees, +Z towards +X) -> Blender Z rotation (radians)."""
    return math.radians(-yaw_unity)


def hero_pos(angle):
    a = math.radians(angle)
    return (math.sin(a) * HERO_RADIUS, 0.0, math.cos(a) * HERO_RADIUS)


def cellf(x, y, z, s, seed):
    return w2.cell(x, y, z, s, seed)


# ----------------------------------------------------------------------------- object helpers

def grid_arrays(g, glow=False):
    verts, tris, cols = av.build_arrays(g)
    if glow:
        cols = cols.copy()
        cols[:, 3] = 0.0
    return verts, tris, cols


def cull_faces(v, t, c, drop):
    """Drop triangles whose (Blender) normal satisfies drop(n) -- faces the menu camera never sees."""
    if len(t) == 0:
        return v, t, c
    p = v[t]
    n = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    keep = ~drop(n)
    t = t[keep]
    c = c.reshape(-1, 3, 4)[keep].reshape(-1, 4)
    used, inv = np.unique(t.ravel(), return_inverse=True)
    return v[used], inv.reshape(-1, 3).astype(np.int32), c


DOWN = lambda n: n[:, 2] < -0.5                       # noqa: E731  (undersides)
AWAY = lambda n: (n[:, 2] < -0.5) | (n[:, 1] < -0.5)  # noqa: E731  (undersides and faces looking north, away from the camera)


def obj_from(parts, name, origin=(0.0, 0.0, 0.0), cull=None):
    """parts: [(grid, glow)] -> one mesh object."""
    arrays = [grid_arrays(g, glow) for g, glow in parts]
    v, t, c = w2.merge_arrays(arrays)
    if cull is not None:
        v, t, c = cull_faces(v, t, c, cull)
    v = v - np.array(origin, np.float32)
    return av.mesh_object(name, v, t, c)


def place(obj, pos, yaw=0.0, scale=1.0, tilt=(0.0, 0.0)):
    obj.location = U(*pos)
    obj.rotation_euler = (math.radians(tilt[0]), math.radians(tilt[1]), yaw_b(yaw))
    obj.scale = (scale, scale, scale)
    return obj


def instance(src, pos, yaw=0.0, scale=1.0, tilt=(0.0, 0.0)):
    o = src.copy()
    bpy.context.scene.collection.objects.link(o)
    return place(o, pos, yaw, scale, tilt)


def join(objs, name):
    objs = [o for o in objs if o is not None]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.data = o.data.copy() if o.data.users > 1 else o.data
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.make_single_user(object=True, obdata=True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.join()
    out = bpy.context.view_layer.objects.active
    out.name = name
    out.data.name = name
    return out


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


# ----------------------------------------------------------------------------- props

def seat_log(seed, length=1.5, r=LOG_R):
    s = 1.0 / V16
    L, R = length * s / 2, r * s
    rng = np.random.default_rng(seed)
    g = av.Grid((-int(L) - 3, -int(R) - 4, -int(R) - 3), (int(L) + 4, int(R) + 4, int(R) + 6), V16, seed=seed)

    def bark(x, y, z):
        ang = np.arctan2(z, y)
        streak = np.floor(ang * 5.0 + np.floor(x / 5.0) * 0.7) % 3
        base = np.where((streak == 0)[..., None], av.hex_rgb(BARK_DK), av.hex_rgb(BARK_A))
        return np.where((cellf(x, y, z, 3.0, seed) > 0.7)[..., None], av.hex_rgb(BARK_B), base)
    wob = lambda x: R * (1.0 + 0.06 * np.sin(x * 0.37 + seed))  # noqa: E731
    g.add(m_fn(lambda x, y, z: (np.abs(x) <= L) & (y * y + z * z <= wob(x) ** 2), (-L - 1, -R - 2, -R - 2), (L + 1, R + 2, R + 2)), bark)
    # cut ends: rings
    g.paint(m_fn(lambda x, y, z: np.abs(x) > L - 1.0),
            lambda x, y, z: np.where(((np.floor(np.sqrt(y * y + z * z) * 0.9) % 2) == 0)[..., None], av.hex_rgb(WOOD_END), av.hex_rgb(WOOD_RING)))
    g.paint(m_fn(lambda x, y, z: (np.abs(x) > L - 1.0) & (y * y + z * z > (R - 0.9) ** 2)), BARK_DK)
    # moss on the top, away from where the hero sits (the middle)
    g.paint(m_fn(lambda x, y, z: (z > R * 0.55) & (np.abs(x) > L * 0.45) & (cellf(x, y, z, 2.0, seed + 3) > 0.45)),
            lambda x, y, z: np.stack([av.hex_rgb(c) for c in MOSS])[(cellf(x, y, z, 1.0, seed + 4) * 3).astype(int)])
    # a stub branch
    bx = rng.uniform(-L * 0.7, -L * 0.3)
    g.capsule((bx, -R * 0.4, R * 0.6), (bx - 2.5, -R - 2.5, R + 3.0), 1.2, 0.8, BARK_A)
    return g


def fire_ring(seed=7):
    s = 1.0 / V16
    R = int(0.85 * s)
    g = av.Grid((-R, -R, -1), (R, R, 7), V16, seed=seed)
    glow = av.Grid((-R, -R, -1), (R, R, 7), V16, seed=seed)
    rng = np.random.default_rng(seed)
    n = 11
    for i in range(n):
        a = 2 * math.pi * i / n + rng.uniform(-0.1, 0.1)
        rr = FIRE_RING_R * s
        c = (rr * math.cos(a), rr * math.sin(a), 1.4)
        half = (rng.uniform(1.6, 2.2), rng.uniform(1.3, 1.8), rng.uniform(1.2, 1.9))
        tone = (STONE_A, STONE_B, STONE_C)[i % 3]
        g.rbox(c, half, 0.8, lambda x, y, z, t=tone: np.where((cellf(x, y, z, 1.5, i) > 0.65)[..., None], av.hex_rgb(STONE_B), av.hex_rgb(t)),
               rot=(0, 0, math.degrees(a) + rng.uniform(-15, 15)))
    # ash bed
    g.add(m_fn(lambda x, y, z: (x * x + y * y <= (FIRE_RING_R * s - 1.5) ** 2) & (z >= 0) & (z < 1)), lambda x, y, z: np.where(
        (cellf(x, y, z, 1.0, 9) > 0.6)[..., None], av.hex_rgb(CHAR), av.hex_rgb(ASH)))
    # charred logs crossed, their tips glowing
    for a in (20, 80, 140, 200, 260, 320):
        ar = math.radians(a)
        p0 = (5.5 * math.cos(ar), 5.5 * math.sin(ar), 1.2)
        p1 = (0.8 * math.cos(ar + 0.3), 0.8 * math.sin(ar + 0.3), 3.2)
        g.capsule(p0, p1, 0.95, 0.75, lambda x, y, z: np.where((cellf(x, y, z, 1.0, 5) > 0.5)[..., None], av.hex_rgb(CHAR), av.hex_rgb(CHAR_DK)))
        glow.capsule((p1[0] * 1.2, p1[1] * 1.2, p1[2] - 0.2), p1, 0.85, 0.7,
                     lambda x, y, z: np.where((cellf(x, y, z, 1.0, 6) > 0.5)[..., None], av.hex_rgb(EMBER), av.hex_rgb(EMBER_LO)))
    # coals in the middle
    glow.add(m_fn(lambda x, y, z: (x * x + y * y <= 3.3 ** 2) & (z >= 1) & (z < 2) & (cellf(x, y, z, 1.0, 11) > 0.25)),
             lambda x, y, z: np.stack([av.hex_rgb(c) for c in (EMBER, EMBER_HI, EMBER_LO)])[(cellf(x, y, z, 1.0, 12) * 3).astype(int)])
    glow.occ &= ~g.occ
    return g, glow


def lantern(seed=3):
    """Iron lantern 0.2 x 0.2 x 0.34 m, pivot at the base centre; glass separate (glow)."""
    g = av.Grid((-3, -3, 0), (4, 4, 8), V16, seed=seed)
    gl = av.Grid((-3, -3, 0), (4, 4, 8), V16, seed=seed)
    g.box((-2, -2, 0), (2, 2, 0), IRON)
    for x in (-2, 2):
        for y in (-2, 2):
            g.box((x, y, 1), (x, y, 4), IRON_DK)
    g.box((-2, -2, 5), (2, 2, 5), IRON)
    g.box((-1, -1, 6), (1, 1, 6), IRON)
    g.voxel_set([(0, 0, 7)], IRON_DK)
    gl.box((-1, -1, 1), (1, 1, 4), GLASS)
    gl.voxel_set([(0, 0, 2), (0, 0, 3)], "FFF0B0")
    return g, gl


def bedroll(seed, colour="red", length=0.62, r=0.12):
    s = 1.0 / V16
    L, R = length * s / 2, r * s
    c0, c1 = CLOTH[colour]
    g = av.Grid((-int(L) - 2, -int(R) - 2, 0), (int(L) + 3, int(R) + 3, int(2 * R) + 3), V16, seed=seed)
    spiral = lambda x, y, z: np.where(((np.floor(np.hypot(y, z - R) * 0.9 + np.arctan2(z - R, y) * 0.5) % 2) == 0)[..., None],  # noqa: E731
                                      av.hex_rgb(c0), av.hex_rgb(c1))
    g.add(m_fn(lambda x, y, z: (np.abs(x) <= L) & (y * y + (z - R) ** 2 <= R * R), (-L, -R, 0), (L, R, 2 * R)), spiral)
    g.paint(m_fn(lambda x, y, z: np.abs(x) < L - 1), c0)
    for sx in (-L * 0.55, L * 0.55):
        g.add(m_fn(lambda x, y, z, sx=sx: (np.abs(x - sx) < 0.8) & (y * y + (z - R) ** 2 <= (R + 0.6) ** 2), (sx - 1, -R - 1, -1), (sx + 1, R + 1, 2 * R + 1)), LEATHER_DK)
    return g


def blanket(seed, colour="green", w=0.75, l=1.2):
    s = 1.0 / V16
    c0, c1 = CLOTH[colour]
    W, Lh = int(w * s / 2), int(l * s / 2)
    g = av.Grid((-Lh - 1, -W - 1, 0), (Lh + 2, W + 2, 2), V16, seed=seed)
    g.add(m_fn(lambda x, y, z: (np.abs(x) <= Lh) & (np.abs(y) <= W) & (z < 1), (-Lh, -W, 0), (Lh, W, 1)),
          lambda x, y, z: np.where((((np.floor(x / 3) + np.floor(y / 3)) % 2) == 0)[..., None], av.hex_rgb(c0), av.hex_rgb(c1)))
    g.paint(m_fn(lambda x, y, z: (np.abs(x) > Lh - 1.5) | (np.abs(y) > W - 1.5)), "D9C08A")
    return g


def sack(seed):
    g = av.Grid((-5, -5, 0), (6, 6, 10), V16, seed=seed)
    col = lambda x, y, z: np.where((cellf(x, y, z, 1.5, seed) > 0.6)[..., None], av.hex_rgb("A3855A"), av.hex_rgb("B8996A"))  # noqa: E731
    g.ellipsoid((0, 0, 3.6), (3.8, 3.4, 3.7), col)
    g.ellipsoid((0, 0, 6.6), (1.6, 1.6, 1.4), col)
    g.box((-1, -1, 7), (1, 1, 7), ROPE)
    g.ellipsoid((0.4, 0.2, 8.4), (1.3, 1.1, 1.1), col)
    g.sub(m_fn(lambda x, y, z: z < 0.5))
    return g


def backpack(seed):
    g = av.Grid((-5, -4, 0), (6, 5, 13), V16, seed=seed)
    g.rbox((0, 0, 4.5), (3.6, 2.4, 4.5), 1.0, LEATHER)
    g.rbox((0, -1.6, 6.5), (3.4, 1.4, 2.4), 0.8, LEATHER_DK)
    g.box((-1, -3, 4), (1, -3, 5), "D4A64A")
    g.add(m_fn(lambda x, y, z: (np.abs(x) <= 4) & ((y - 0.5) ** 2 + (z - 10.2) ** 2 <= 2.0 ** 2), (-4, -2, 8), (4, 3, 13)),
          lambda x, y, z: np.where(((np.floor(np.hypot(y - 0.5, z - 10.2)) % 2) == 0)[..., None], av.hex_rgb(CLOTH["blue"][0]), av.hex_rgb(CLOTH["blue"][1])))
    return g


def firewood(seed):
    s = 1.0 / V16
    g = av.Grid((-9, -7, 0), (10, 8, 10), V16, seed=seed)
    rows = [(-1, 4, 1.4), (0, 3, 3.9), (1, 2, 6.4)]
    for row, count, z in rows:
        for i in range(count):
            y = (i - (count - 1) / 2) * 2.6
            g.add(m_fn(lambda X, Y, Z, y=y, z=z: (np.abs(X) <= 8) & ((Y - y) ** 2 + (Z - z) ** 2 <= 1.35 ** 2), (-8, y - 2, z - 2), (8, y + 2, z + 2)),
                  lambda X, Y, Z, y=y, z=z: np.where((np.abs(X) > 7)[..., None],
                                                   np.where(((np.hypot(Y - y, Z - z)) < 0.8)[..., None], av.hex_rgb(WOOD_RING), av.hex_rgb(WOOD_END)),
                                                   np.where((cellf(X, Y, Z, 2.0, seed) > 0.5)[..., None], av.hex_rgb(BARK_A), av.hex_rgb(BARK_DK))))
    return g


def stump(seed, r=0.24, h=0.34):
    s = 1.0 / V16
    R, H = r * s, int(h * s)
    g = av.Grid((-int(R) - 3, -int(R) - 3, 0), (int(R) + 4, int(R) + 4, H + 1), V16, seed=seed)
    g.add(m_fn(lambda x, y, z: (x * x + y * y <= (R * (1 + 0.25 * np.clip(1 - z / 3, 0, 1))) ** 2) & (z <= H), (-R - 2, -R - 2, 0), (R + 2, R + 2, H)),
          lambda x, y, z: np.where((np.floor(np.arctan2(y, x) * 4) % 2 == 0)[..., None], av.hex_rgb(BARK_A), av.hex_rgb(BARK_DK)))
    g.paint(m_fn(lambda x, y, z: z > H - 1),
            lambda x, y, z: np.where(((np.floor(np.hypot(x, y)) % 2) == 0)[..., None], av.hex_rgb(WOOD_END), av.hex_rgb(WOOD_RING)))
    return g


def crate(seed, size=0.5):
    n = int(size / V16)
    h = n // 2
    g = av.Grid((-h - 1, -h - 1, 0), (h + 2, h + 2, n + 1), V16, seed=seed)
    g.box((-h, -h, 0), (h, h, n - 1), lambda x, y, z: np.where(((np.floor(z / 2.0)) % 2 == 0)[..., None], av.hex_rgb("B08050"), av.hex_rgb("9C6E42")))
    edge = m_fn(lambda x, y, z: ((np.abs(x) > h - 1).astype(int) + (np.abs(y) > h - 1).astype(int) + ((z < 1) | (z > n - 2)).astype(int)) >= 2)
    g.paint(edge, "6A4528")
    return g


def pot(seed):
    g = av.Grid((-4, -4, 0), (5, 5, 6), V16, seed=seed)
    g.ellipsoid((0, 0, 2.4), (2.8, 2.8, 2.4), IRON)
    g.sub(m_fn(lambda x, y, z: (x * x + y * y < 4.0) & (z > 3.2)))
    g.box((-3, 0, 4), (3, 0, 4), IRON_DK)
    return g


def mug(seed):
    g = av.Grid((-2, -2, 0), (3, 3, 4), V16, seed=seed)
    g.box((-1, -1, 0), (1, 1, 2), "8A5A32")
    g.voxel_set([(2, 0, 1)], "6A4024")
    g.voxel_set([(0, 0, 2)], "E8E0C8", mode="add")
    return g


def crook_pole(seed):
    """A forked stick driven into the ground with a short arm; the hanging lantern hangs from its tip
    (HOOK, Unity camp-local, same as MenuCampLayout.HangingLanternHook)."""
    g = av.Grid((-8, -3, 0), (3, 3, 30), V16, seed=seed)
    col = lambda x, y, z: np.where((cellf(x, y, z, 2.0, seed) > 0.55)[..., None], av.hex_rgb(BARK_B), av.hex_rgb(BARK_A))  # noqa: E731
    g.box((-1, -1, 0), (0, 0, 27), col)
    g.box((-6, -1, 26), (-1, 0, 27), col)
    g.box((0, -1, 27), (1, 0, 28), col)
    g.voxel_set([(-6, -1, 25), (-6, 0, 25)], IRON_DK)
    return g


def mushrooms(seed):
    g = av.Grid((-4, -4, 0), (5, 5, 5), V16, seed=seed)
    rng = np.random.default_rng(seed)
    for _ in range(3):
        x, y = rng.integers(-2, 3, size=2)
        hgt = int(rng.integers(1, 3))
        g.box((x, y, 0), (x, y, hgt), "EDE3CF")
        g.box((x - 1, y - 1, hgt + 1), (x + 1, y + 1, hgt + 1), "C8382E")
        g.voxel_set([(x, y, hgt + 2)], "C8382E")
        g.voxel_set([(x - 1, y, hgt + 1)], "F4F4F0", mode="paint")
    return g


def lavender(seed):
    rng = np.random.default_rng(seed)
    g = av.Grid((-4, -4, 0), (5, 5, 10), PV / 2, seed=seed)
    for _ in range(6):
        x, y = rng.integers(-3, 4, size=2)
        h = int(rng.integers(4, 8))
        g.box((x, y, 0), (x, y, h - 3), "4C7A3A")
        g.box((x, y, h - 2), (x, y, h), LAVENDER[int(rng.integers(0, 3))])
        if rng.random() < 0.5:
            g.voxel_set([(x + 1, y, h - 1)], LAVENDER[int(rng.integers(0, 3))])
    for _ in range(4):
        x, y = rng.integers(-3, 4, size=2)
        g.voxel_set([(x, y, 0), (x, y, 1)], "57893F")
    return g


def daisy(seed):
    rng = np.random.default_rng(seed)
    g = av.Grid((-3, -3, 0), (4, 4, 7), PV / 2, seed=seed)
    for _ in range(2):
        x, y = rng.integers(-2, 2, size=2)
        h = int(rng.integers(3, 6))
        g.box((x, y, 0), (x, y, h - 1), "4C7A3A")
        g.voxel_set([(x + 1, y, h), (x - 1, y, h), (x, y + 1, h), (x, y - 1, h)], "F4F2EA")
        g.voxel_set([(x, y, h)], "F2C230")
    return g


# ----------------------------------------------------------------------------- ground

def ground_field(ux, uz):
    """Surface height (Unity y, metres) of the camp plateau: flat clearing, low rises on the sides, and an edge
    behind the camp that falls into the valley (so the camera sees the vista over the heroes)."""
    ux = np.asarray(ux, np.float32)
    uz = np.asarray(uz, np.float32)
    r = np.hypot(ux, uz)
    edge = uz - (7.5 + 2.0 * fbm(ux, uz, 6.0, 2) + 0.04 * ux * ux)
    drop = -8.0 * smoothstep(0.0, 13.0, edge) - 0.6 * smoothstep(0.0, 2.0, edge)
    sides = smoothstep(6.5, 15.0, np.abs(ux)) * (1.4 + 1.2 * fbm(ux, uz, 7.0, 4)) * (1.0 - smoothstep(4.0, 14.0, uz))
    bumps = smoothstep(4.5, 8.0, r) * 0.3 * fbm(ux, uz, 3.0, 5)
    return drop + sides + bumps


GROUND_X = (-17.0, 17.0)
GROUND_Z = (-9.0, 27.0)


def ground():
    nx = int((GROUND_X[1] - GROUND_X[0]) / TV)
    nz = int((GROUND_Z[1] - GROUND_Z[0]) / TV)
    ux = GROUND_X[0] + (np.arange(nx, dtype=np.float32) + 0.5) * TV
    uz = GROUND_Z[0] + (np.arange(nz, dtype=np.float32) + 0.5) * TV
    UX, UZ = np.meshgrid(ux, uz, indexing="ij")            # grid axis 0 = Blender x = -ux, axis 1 = Blender y = -uz
    UX, UZ = UX[::-1, :], UZ[:, ::-1]
    h = ground_field(UX, UZ)
    T = np.floor(h / TV).astype(np.int32)
    zmin = int(T.min()) - 2
    H = int(T.max()) + 2
    lo_x = int(round(-GROUND_X[1] / TV))
    lo_y = int(round(-GROUND_Z[1] / TV))
    g = av.Grid((lo_x, lo_y, zmin), (lo_x + nx, lo_y + nz, H), TV, seed=21)
    z = np.arange(zmin, H)[None, None, :]
    g.occ = (z <= (T[:, :, None] - 1)) & (z >= (T[:, :, None] - 3))
    r = np.hypot(UX, UZ)
    dirt = (r < 1.35) | ((np.abs(UX - 0.15 * UZ) < 0.5 + 0.25 * fbm(UX, UZ, 2.0, 8)) & (UZ < -0.8) & (UZ > -8.5))
    worn = (r < 2.3) & ~dirt & (fbm(UX, UZ, 1.5, 9) > 0.45)
    gi = (w2.cell(UX, UZ, 0, 1.5, 12) * 5).astype(int)
    grass = np.stack([av.hex_rgb(x) for x in w2.GRASS])[gi]
    dark = np.stack([av.hex_rgb(x) for x in ("3E6E34", "355F2E", "467A3A")])[(w2.cell(UX, UZ, 0, 2.0, 13) * 3).astype(int)]
    grass = np.where((fbm(UX, UZ, 5.0, 14) > 0.55)[..., None], dark, grass)
    soil = np.stack([av.hex_rgb(x) for x in ("7A5636", "6A4A2E", "86603C")])[(w2.cell(UX, UZ, 0, 1.0, 15) * 3).astype(int)]
    top = np.where(dirt[..., None], soil, grass)
    top = np.where(worn[..., None], (grass * 0.55 + soil * 0.45), top)
    depth = (T[:, :, None] - 1) - z
    side = np.where((w2.cell(UX, UZ, 0, 1.0, 16) > 0.5)[..., None], av.hex_rgb("4E5A3E"), av.hex_rgb("626458"))
    out = np.where((depth == 0)[..., None], top[:, :, None, :], side[:, :, None, :])
    out = np.where(((depth > 0) & (depth < 2))[..., None], (top * 0.6 + side * 0.4)[:, :, None, :], out)
    g.rgb = np.broadcast_to(out, g.occ.shape + (3,)).astype(np.float32)
    av.quantize_colours(g, 6)
    return g


def ground_height_fn():
    """Surface height (Unity y) at Unity (x, z) for prop placement: the top of the voxel column."""
    return lambda ux, uz: np.floor(ground_field(ux, uz) / TV) * TV


# ----------------------------------------------------------------------------- backdrop

def front_ring(voxel, extent, inner, height_fn, colour_fn, seed, half_angle=72.0):
    """Like artdir_world2.ring_grid, but only the wedge the menu camera can see (Unity +Z, +-half_angle)."""
    n = int(2 * extent / voxel)
    c = (np.arange(n, dtype=np.float32) + 0.5) * voxel - extent
    BX, BY = np.meshgrid(c, c, indexing="ij")
    ux, uz = -BX, -BY
    hm = height_fn(ux, uz)
    zmin = int(np.floor(hm.min() / voxel)) - 1
    T = np.floor(hm / voxel).astype(np.int32)
    ang = np.degrees(np.arctan2(ux, uz + 12.0))
    keep = (np.hypot(ux, uz) > inner) & (np.abs(ang) < half_angle)
    H = int(T.max()) + 2
    lo = int(round(-extent / voxel))
    g = av.Grid((lo, lo, zmin), (lo + n, lo + n, H), voxel, seed=seed)
    z = np.arange(zmin, H)[None, None, :]
    g.occ = (z <= T[:, :, None]) & (z >= T[:, :, None] - 4) & keep[:, :, None]
    g.rgb = colour_fn(ux, uz, T, z, hm).astype(np.float32)
    av.quantize_colours(g, 6)
    return g


def hills_height(ux, uz):
    r = np.hypot(ux, uz)
    base = -9.0 + 6.0 * smoothstep(35, 90, r) + 9.0 * smoothstep(60, 150, r) * fbm(ux, uz, 40.0, 31)
    base += 3.0 * fbm(ux, uz, 14.0, 32)
    base += 12.0 * np.exp(-(((ux + 38) / 15.0) ** 2 + ((uz - 92) / 13.0) ** 2))      # the Hollow Ruins hill
    base += 4.0 * np.exp(-(((ux - 30) / 14.0) ** 2 + ((uz - 70) / 10.0) ** 2))       # Oakhollow's rise
    base += 6.0 * smoothstep(20, 40, np.abs(ux)) * smoothstep(60, 20, uz)            # valley sides near the camp
    return base


def hills_forest(ux, uz):
    r = np.hypot(ux, uz)
    return (fbm(ux, uz, 16.0, 33) > 0.43) & (r > 26)


def hills():
    def height(ux, uz):
        crown = 3.0 + 2.0 * w2.cell(ux, uz, 0, 4.0, 34) + 1.4 * fbm(ux, uz, 6.0, 35)
        return np.where(hills_forest(ux, uz), hills_height(ux, uz) + crown, hills_height(ux, uz))

    def colour(ux, uz, T, z, hm):
        forest = hills_forest(ux, uz)[:, :, None]
        g_idx = (w2.cell(ux, uz, 0, 8.0, 36) * 3).astype(int)
        grass = np.stack([av.hex_rgb(c) for c in ("4A7C3C", "426F36", "538645")])[g_idx]
        trees = np.stack([av.hex_rgb(c) for c in DUSK_TREE])[(w2.cell(ux, uz, 0, 4.0, 37) * 3).astype(int)]
        autumn = (w2.cell(ux, uz, 0, 4.0, 38) > 0.86)[..., None]
        trees = np.where(autumn, av.hex_rgb("9A5A2A"), trees)
        depth = T[:, :, None] - z
        base = np.where(forest[..., None], trees[:, :, None, :], grass[:, :, None, :])
        side = np.where(forest[..., None], (trees * 0.75)[:, :, None, :], av.hex_rgb("4C5A42"))
        out = np.where((depth == 0)[..., None], base, side)
        out = np.where(((depth >= 2) & ~forest)[..., None], av.hex_rgb("5E6260"), out)
        return np.broadcast_to(out, T.shape + (z.shape[2], 3))
    return front_ring(2.0, 170.0, 22.0, height, colour, 30)


def mountains():
    def height(ux, uz):
        r = np.hypot(ux, uz)
        ridge = 1 - np.abs(fbm(ux, uz, 260.0, 41) * 2 - 1)
        return 4 + 75 * ridge ** 2.0 * smoothstep(180, 460, r) + 14 * fbm(ux, uz, 70.0, 42) * smoothstep(160, 260, r)

    def colour(ux, uz, T, z, hm):
        zz = np.broadcast_to(z * 8.0, T.shape + (z.shape[2],))
        out = np.empty(zz.shape + (3,), np.float32)
        out[:] = av.hex_rgb("6E7080")
        out[zz < 20] = av.hex_rgb("3E5A40")
        out[(zz >= 20) & (zz < 40)] = av.hex_rgb("5E6658")
        alt = w2.cell(ux, uz, 0, 32.0, 43)[:, :, None]
        out[(zz >= 40) & (np.broadcast_to(alt, zz.shape) > 0.5)] = av.hex_rgb("7C7D88")
        out[zz >= 56] = av.hex_rgb("E8ECF2")
        return out
    return front_ring(8.0, 640.0, 160.0, height, colour, 40, half_angle=60.0)


def ruins_tower(hill_h):
    """The Hollow Ruins: a broken watch tower with a faint violet glow (0.5 m voxels)."""
    v = 0.5
    g = av.Grid((-8, -8, 0), (9, 9, 34), v, seed=51)
    gl = av.Grid((-8, -8, 0), (9, 9, 34), v, seed=51)
    stone = lambda x, y, z: np.where((w2.cell(x, y, z, 1.0, 52) > 0.55)[..., None], av.hex_rgb("6A6672"), av.hex_rgb("5A5664"))  # noqa: E731
    g.cylinder((0, 0, 0), 4.6, 26, stone)
    g.cylinder((0, 0, 1), 3.2, 30, None, mode="sub")
    g.sub(m_fn(lambda x, y, z: (z > 22 + 5 * np.sin(np.arctan2(y, x) * 2 + 0.4))))
    g.cylinder((7.0, 2, 0), 2.2, 12, stone)
    g.sub(m_fn(lambda x, y, z: (z > 8 + 3 * np.sin(x)) & (np.hypot(x - 7, y - 2) < 3)))
    # windows and the glow of the cracked seal
    for zc in (8, 15):
        gl.box((-1, -5, zc), (0, -4, zc + 2), "B49CFF")
    gl.box((-1, -1, 21), (1, 1, 22), "C8B0FF")
    gl.occ &= ~g.occ | gl.occ
    return g, gl


def village_lights():
    """Tiny houses with warm windows on the far right rise (0.5 m voxels)."""
    v = 0.5
    g = av.Grid((-16, -12, 0), (16, 12, 14), v, seed=61)
    gl = av.Grid((-16, -12, 0), (16, 12, 14), v, seed=61)
    rng = np.random.default_rng(61)
    for i in range(7):
        x, y = rng.uniform(-13, 13), rng.uniform(-9, 9)
        w, d, h = rng.integers(3, 5), rng.integers(3, 4), rng.integers(3, 5)
        g.box((x - w, y - d, 0), (x + w, y + d, h), "8E7A62")
        for k in range(int(w) + 1):
            g.box((x - w - 1 + k * 0.5, y - d - 1, h + 1 + k), (x + w + 1 - k * 0.5, y + d + 1, h + 1 + k), "7A3A2A")
        gl.box((x - 1, y - d - 1, 1), (x, y - d - 1, 2), "FFC86A")
        if rng.random() < 0.6:
            gl.box((x + 2, y - d - 1, 2), (x + 2, y - d - 1, 2), "FFB050")
    return g, gl


# ----------------------------------------------------------------------------- build

def build():
    av.reset()
    gh = ground_height_fn()
    objs_camp, objs_nature = [], []

    # ground
    gg = ground()
    ground_obj = obj_from([(gg, False)], "MC_Ground", cull=DOWN)

    # fire ring
    ring, ring_glow = fire_ring()
    objs_camp.append(place(obj_from([(ring, False), (ring_glow, True)], "fire_ring"), (0, 0, 0)))

    # seat logs behind each hero
    for i, (race, ang) in enumerate(HEROES.items()):
        hx, _, hz = hero_pos(ang)
        a = math.radians(ang)
        out = np.array((math.sin(a), math.cos(a)))
        lx, lz = hx + out[0] * LOG_BACK, hz + out[1] * LOG_BACK
        log = obj_from([(seat_log(100 + i), False)], f"log_{race}")
        # log axis along Blender x = Unity -x; yaw so it lies tangential (perpendicular to the radial direction)
        objs_camp.append(place(log, (lx, SEAT_TOP - LOG_R, lz), yaw=ang + 90 + (8 if race == "orc" else -6 if race == "human" else 3)))

    # gear
    l_g, l_gl = lantern()
    lan = obj_from([(l_g, False), (l_gl, True)], "lantern")
    objs_camp.append(instance(lan, (2.15, 0.0, -0.15), yaw=20))
    objs_camp.append(place(obj_from([(crook_pole(31), False)], "crook"), POLE, yaw=0))
    objs_camp.append(place(obj_from([(crate(5), False)], "crate_a"), (3.9, 0.0, 2.4), yaw=28))
    objs_camp.append(place(obj_from([(crate(6, 0.4), False)], "crate_b"), (3.75, 0.5, 2.35), yaw=12))
    objs_camp.append(instance(lan, (3.75, 0.9, 2.35), yaw=-30))
    objs_camp.append(place(obj_from([(bedroll(11, "red"), False)], "bedroll_h"), (-2.05, 0.0, 1.25), yaw=-30))
    objs_camp.append(place(obj_from([(blanket(12, "green"), False)], "blanket_e"), (0.85, 0.0, 2.55), yaw=-12))
    objs_camp.append(place(obj_from([(bedroll(13, "tan"), False)], "bedroll_e"), (1.15, 0.05, 2.75), yaw=-10))
    objs_camp.append(place(obj_from([(bedroll(14, "blue", 0.55), False)], "bedroll_o"), (2.35, 0.0, 1.55), yaw=55))
    objs_camp.append(place(obj_from([(sack(15), False)], "sack"), (2.25, 0.0, 0.55), yaw=10))
    objs_camp.append(place(obj_from([(backpack(16), False)], "backpack"), (-2.05, 0.0, 0.2), yaw=60))
    objs_camp.append(place(obj_from([(firewood(17), False)], "firewood"), (-2.7, 0.0, 2.6), yaw=-35))
    objs_camp.append(place(obj_from([(stump(18), False)], "stump"), (2.0, 0.0, -0.85), yaw=0))
    objs_camp.append(place(obj_from([(pot(19), False)], "pot"), (0.62, 0.0, -0.62), yaw=30))
    objs_camp.append(place(obj_from([(mug(20), False)], "mug_a"), (-0.95, 0.0, 0.1), yaw=10))
    objs_camp.append(place(obj_from([(mug(21), False)], "mug_b"), (1.55, 0.0, 0.25), yaw=-20))
    objs_camp.append(place(obj_from([(mushrooms(22), False)], "mush_a"), (-1.75, 0.0, 1.6), yaw=0))
    objs_camp.append(place(obj_from([(mushrooms(23), False)], "mush_b"), (0.9, 0.0, 1.95), yaw=40))
    tent = obj_from([(w2.tent(), False)], "tent")
    objs_camp.append(place(tent, (3.6, 0.0, 4.4), yaw=-140))

    # hanging lantern (own object, pivot at the hook): 0.5 m of rope above the lantern
    hl_g, hl_gl = lantern(4)
    rope = av.Grid((-1, -1, 0), (2, 2, 9), V16, seed=4)
    rope.box((0, 0, 0), (0, 0, 8), ROPE)
    v1, t1, c1 = grid_arrays(hl_g)
    v2, t2, c2 = grid_arrays(hl_gl, True)
    v3, t3, c3 = grid_arrays(rope)
    v3 = v3 + np.array((0, 0, 7 * V16), np.float32)
    v, t, cc = w2.merge_arrays([(v1, t1, c1), (v2, t2, c2), (v3, t3, c3)])
    top = 16 * V16
    hanging = av.mesh_object("MC_HangingLantern", v - np.array((0, 0, top), np.float32), t, cc)
    hanging.location = (0, 0, 0)

    # nature: trees frame the shot on the left and right; the middle stays open to the valley
    def tree(kind, seed, pos, yaw=0.0, scale=1.0, lod=False):
        tg, cg = w2.tree(kind, seed)
        if lod:
            tg, cg = av.downsample(tg, 2, keep=2), av.downsample(cg, 2, keep=3)
        o = obj_from([(tg, False), (cg, False)], f"tree_{kind}_{seed}")
        y = float(gh(pos[0], pos[2]))
        return place(o, (pos[0], y - 0.05, pos[2]), yaw, scale)

    objs_nature += [
        tree("Oak", 201, (-4.9, 0, 1.4), yaw=200, scale=1.2),
        tree("Pine", 202, (5.4, 0, 4.6), yaw=10, scale=1.05),
        tree("Pine", 203, (7.4, 0, 2.2), yaw=80, scale=1.15),
        tree("Maple", 204, (-7.0, 0, 5.6), yaw=30),
        tree("Birch", 205, (-5.2, 0, 7.4), yaw=0, lod=True),
        tree("Pine", 206, (8.6, 0, 6.8), yaw=40, scale=1.2, lod=True),
        tree("Oak", 207, (-9.6, 0, 2.6), yaw=90, lod=True),
        tree("Lime", 209, (10.2, 0, -0.6), yaw=0, lod=True),
        tree("Pine", 212, (-11.0, 0, 7.0), yaw=0, scale=1.2, lod=True),
        tree("Maple", 213, (6.6, 0, 8.8), yaw=0, lod=True),
    ]
    bush_src = [obj_from([(w2.bush(s, s % 3 == 0), False)], f"bush_{s}") for s in (301, 302, 303)]
    for k, (x, z, yaw, sc) in enumerate([(-3.6, 3.4, 0, 0.8), (-5.4, 3.4, 40, 1.0), (4.6, 2.2, 10, 0.85), (6.0, 0.2, 70, 1.0),
                                         (-6.6, 0.0, 20, 1.0), (2.4, 6.6, 0, 0.7), (-2.4, 6.4, 30, 0.7), (-8.0, 4.6, 50, 1.0)]):
        objs_nature.append(instance(bush_src[k % 3], (x, float(gh(x, z)), z), yaw, sc))
    rock_src = [obj_from([(w2.rock(s, sc), False)], f"rock_{s}") for s, sc in ((401, 1.0), (402, 0.7), (403, 0.5), (404, 1.6))]
    for k, (x, z, yaw, src) in enumerate([(-2.8, -2.5, 20, 1), (-2.2, -3.1, 70, 2), (3.0, -2.4, 10, 1), (3.5, -1.7, 50, 2),
                                          (-3.8, 0.4, 0, 0), (4.3, 0.9, 30, 0), (-5.6, 5.0, 0, 3), (5.9, 4.0, 20, 3), (1.2, 5.6, 0, 2),
                                          (-1.6, 5.9, 40, 2)]):
        objs_nature.append(instance(rock_src[src], (x, float(gh(x, z)), z), yaw))

    # grass, flowers, lavender (merged detail)
    rng = np.random.default_rng(77)
    tuft_src = [obj_from([(w2.tuft(500 + s), False)], f"tuft_{s}") for s in range(6)]
    daisy_src = [obj_from([(daisy(600 + s), False)], f"daisy_{s}") for s in range(3)]
    lav_src = [obj_from([(lavender(700 + s), False)], f"lav_{s}") for s in range(4)]
    flower_src = [obj_from([(w2.flower(800 + s, p), False)], f"flower_{s}") for s, p in enumerate(("E2483D", "F5D547", "8E7CF0", "EDE3CF"))]
    keep_out = [(hero_pos(a)[0], hero_pos(a)[2], 0.45) for a in HEROES.values()]
    for a in HEROES.values():
        hx, _, hz = hero_pos(a)
        ar = math.radians(a)
        keep_out.append((hx + math.sin(ar) * LOG_BACK, hz + math.cos(ar) * LOG_BACK, 0.55))

    def free(x, z, r_fire=1.5):
        if math.hypot(x, z) < r_fire or float(gh(x, z)) < -0.3:
            return False
        for kx, kz, kr in keep_out:
            if math.hypot(x - kx, z - kz) < kr:
                return False
        return True

    count = 0
    while count < 260:
        x, z = rng.uniform(-9, 9), rng.uniform(-4.0, 8.5)
        if not free(x, z, 2.5):
            continue
        objs_nature.append(instance(tuft_src[int(rng.integers(0, 6))], (x, float(gh(x, z)), z), rng.uniform(0, 360), rng.uniform(0.45, 0.7)))
        count += 1
    # foreground flower beds (lower corners of the title shot), and scattered flowers
    for cx, cz, n_l, n_d in ((-3.0, -2.6, 9, 6), (3.3, -2.7, 8, 6), (-4.4, -0.8, 5, 3), (4.7, -0.6, 5, 3), (-1.5, -3.6, 2, 5), (1.4, -3.7, 2, 5)):
        for _ in range(n_l):
            x, z = cx + rng.normal(0, 0.5), cz + rng.normal(0, 0.35)
            if free(x, z):
                objs_nature.append(instance(lav_src[int(rng.integers(0, 4))], (x, float(gh(x, z)), z), rng.uniform(0, 360), rng.uniform(0.6, 0.85)))
        for _ in range(n_d):
            x, z = cx + rng.normal(0, 0.6), cz + rng.normal(0, 0.45)
            if free(x, z):
                objs_nature.append(instance(daisy_src[int(rng.integers(0, 3))], (x, float(gh(x, z)), z), rng.uniform(0, 360), 0.7))
    count = 0
    while count < 50:
        x, z = rng.uniform(-8, 8), rng.uniform(-3, 7.5)
        if not free(x, z, 2.2):
            continue
        objs_nature.append(instance(flower_src[int(rng.integers(0, 4))], (x, float(gh(x, z)), z), rng.uniform(0, 360), 0.6))
        count += 1

    for src in tuft_src + daisy_src + lav_src + flower_src + bush_src + rock_src + [lan]:
        if src.name in bpy.context.scene.collection.objects:
            bpy.context.scene.collection.objects.unlink(src)

    camp = join(objs_camp, "MC_Camp")
    nature = join(objs_nature, "MC_Nature")

    # backdrop
    hg = hills()
    mg = mountains()
    hill_h = 0.0
    tower, tower_glow = ruins_tower(hill_h)
    vil, vil_glow = village_lights()
    bd = [obj_from([(hg, False)], "hills", cull=AWAY), obj_from([(mg, False)], "mountains", cull=AWAY)]
    tw = obj_from([(tower, False), (tower_glow, True)], "ruins")
    place(tw, (-38.0, float(hills_height(-38.0, 92.0)) - 1.0, 92.0), yaw=20)
    vl = obj_from([(vil, False), (vil_glow, True)], "village")
    place(vl, (30.0, float(hills_height(30.0, 70.0)) + 0.5, 70.0), yaw=-15)
    backdrop = join(bd + [tw, vl], "MC_Backdrop")
    return [ground_obj, camp, nature, backdrop, hanging]


def render_preview(path):
    sun = av.setup_render(res=(1280, 720), samples=16, sky="#6A5A8A", sun_strength=1.6, sun_rot=(78, 0, 160),
                          ambient=0.35, ambient_colour="#8A7AA8")
    cam = av.camera_look("cam", U(0.0, 1.9, -6.4), U(0.6, 0.8, 1.2), lens=32)
    bpy.data.cameras[cam.data.name].clip_end = 900
    pl = bpy.data.lights.new("fire", "POINT")
    pl.energy = 300
    pl.color = (1.0, 0.6, 0.3)
    lo = bpy.data.objects.new("fire", pl)
    lo.location = U(0, 0.6, 0)
    bpy.context.scene.collection.objects.link(lo)
    av.render_to(cam, path)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    objs = build()
    for o in objs:
        print(f"MENUCAMP_OBJECT {o.name} tris={tris(o)} verts={len(o.data.vertices)}")
    print(f"MENUCAMP_TOTAL tris={sum(tris(o) for o in objs)}")
    if "--fbx" in args:
        print("MENUCAMP_FBX", av.export_fbx(args["--fbx"], objs))
    if "--render" in args:
        render_preview(os.path.abspath(args["--render"]))
    if "--blend" in args:
        path = os.path.abspath(args["--blend"])
        os.makedirs(os.path.dirname(path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=path)
        print("MENUCAMP_BLEND", path)


if __name__ == "__main__":
    main()

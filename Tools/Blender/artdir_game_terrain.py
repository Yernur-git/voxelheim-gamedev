"""Art Direction v2 look for the main game's first area (Game.unity), on the game's own map.

The relief is the game's: the same 0.5 m height columns as world_terrain.py (so the walk collider, the NavMesh,
quests, NPCs, resource nodes and spawn points stay where they are). Only the visual ground is rebuilt in the
v2 style (artdir_world2.py): 0.25 m voxels, natural palette, grass lip, soil strata, stone cliffs, baked
corner AO, roads/plaza in packed earth, a sandy shore and pond bed, merged grass tufts and flowers, plus the v2
distant hills and mountains around the 60 x 60 m area.

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_game_terrain.py -- \
      --fbx Assets/_Project/ArtDirection/Models/AD_GameTerrain.fbx [--blend Art/Source/Blender/ArtDirection/AD_GameTerrain.blend]
Objects (Unity coordinates = game coordinates, origin at the map corner like world_terrain.fbx):
  AD_GTerrain_i_j    ground chunks (16 m)          AD_GWater        pond surface (1.4 m)
  AD_GDetail_i_j     grass and flowers (16 m)      AD_FarHills_*, AD_Mountains_*  around the map centre (30, 30)
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402

import artdir_voxel as av  # noqa: E402
import artdir_world2 as w2  # noqa: E402
from artdir_world import fbm  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))


def game_terrain_module():
    """world_terrain.py without its trailing main() call (it would rebuild the game FBX)."""
    src = open(os.path.join(HERE, "world_terrain.py"), encoding="utf-8").read()
    body, tail = src.rsplit("\nmain()", 1)
    ns = {"__file__": os.path.join(HERE, "world_terrain.py"), "__name__": "world_terrain_lib"}
    exec(compile(body, "world_terrain.py", "exec"), ns)
    return ns


TV = 0.25
SIZE = 60.0
NA = int(SIZE / TV)        # 240 AD columns per side
CHUNK = 64                 # 16 m
WATER_Y = 1.4

# game objects the grass must not grow through (x, z, half-x, half-z), from WorldBuild.BuildOverworld
KEEP_CLEAR = [(23.5, 13.5, 4.5, 4.5), (22.5, 23.0, 4.5, 4.5), (37.0, 14.0, 4.5, 4.5), (30.0, 24.0, 2.0, 2.0),
              (36.5, 27.0, 2.8, 2.8), (27.4, 27.2, 1.2, 1.2), (37.1, 27.0, 1.2, 1.2), (30.0, 55.5, 4.0, 2.0)]


def build():
    wt = game_terrain_module()
    hv = np.array(wt["build_heights"](), np.int32)              # [i][j] game columns, x = i * 0.5, z = j * 0.5
    n = hv.shape[0]
    cols = [[wt["top_colour"](i, j, hv[i][j]) for j in range(n)] for i in range(n)]

    # unity-space AD columns (u along x, v along z)
    u = np.arange(NA)
    gi = np.minimum(u // 2, n - 1)
    Hgame = hv[gi][:, gi]                                       # (NA, NA) game height per AD column
    Tu = 2 * Hgame - 1                                          # top voxel index: (T + 1) * 0.25 = h * 0.5
    kind = np.empty((NA, NA), object)
    for a in range(NA):
        for b in range(NA):
            kind[a, b] = cols[a // 2][b // 2]
    ux = (u + 0.5) * TV
    UX, UZ = np.meshgrid(ux, ux, indexing="ij")

    # blender grid: X_b = -x, Y_b = -z  -> flip both axes
    T = Tu[::-1, ::-1].copy()
    K = kind[::-1, ::-1]
    X = -UX[::-1, ::-1]
    Y = -UZ[::-1, ::-1]
    H = int(T.max()) + 2
    g = av.Grid((-NA, -NA, 0), (0, 0, H), TV)
    z = np.arange(H)[None, None, :]
    g.occ = z <= T[:, :, None]
    depth = T[:, :, None] - z

    band = ((z + (fbm(X, Y, 6.0, 12)[:, :, None] * 4).astype(int)) // 2) % 3
    soil = np.stack([av.hex_rgb(c) for c in w2.SOIL])[band]
    stone = np.stack([av.hex_rgb(c) for c in w2.STONE])[((z + (fbm(X, Y, 5.0, 13)[:, :, None] * 5).astype(int)) // 2) % 3]
    rgb = np.array(soil, np.float32)
    nb_min = T.copy()
    for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        nb_min = np.minimum(nb_min, np.roll(np.roll(T, di, 0), dj, 1))
    cliff = (T - nb_min) >= 3
    stony = (depth >= 4) | (cliff[:, :, None] & (depth >= 2))
    rgb = np.where(stony[..., None], stone, rgb)

    rng = np.random.default_rng(7)
    tone = np.clip((fbm(X, Y, 7.0, 7) * 1.3 - 0.15) * len(w2.GRASS), 0, len(w2.GRASS) - 1).astype(int)
    top = np.stack([av.hex_rgb(c) for c in w2.GRASS])[tone].astype(np.float32)
    meadow_n = w2.cell(X, Y, 0, 0.5, 3)
    top = np.where((meadow_n > 0.86)[..., None], top * 1.06, top)
    top = np.where((meadow_n < 0.12)[..., None], top * 0.93, top)
    dark = np.vectorize(lambda k: k == "grass_dark")(K)
    top[dark] = top[dark] * 0.88 + av.hex_rgb(w2.GRASS_SHADE) * 0.12
    dry = (T * TV > 4.0) & (fbm(X, Y, 3.0, 71) > 0.55)
    top[dry] = av.hex_rgb(w2.GRASS_DRY)

    road = np.vectorize(lambda k: k == "dirt")(K)
    sand = np.vectorize(lambda k: k == "sand")(K)
    stone_top = np.vectorize(lambda k: k.startswith("stone"))(K)
    flowers = np.vectorize(lambda k: k.startswith("flower"))(K)
    pt = rng.integers(0, len(w2.ROAD), size=T.shape)
    for i, col in enumerate(w2.ROAD):
        top[road & (pt == i)] = av.hex_rgb(col)
    top[road & (rng.random(T.shape) < 0.06)] = av.hex_rgb(w2.GRAVEL)
    road_near = road.copy()
    for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1), (2, 0), (-2, 0), (0, 2), (0, -2)):
        road_near |= np.roll(np.roll(road, di, 0), dj, 1)
    shoulder = ~road & road_near & (rng.random(T.shape) < 0.45)
    top[shoulder] = top[shoulder] * 0.5 + av.hex_rgb(w2.ROAD[1]) * 0.5
    st = rng.integers(0, len(w2.STONE), size=T.shape)
    for i, col in enumerate(w2.STONE):
        top[stone_top & (st == i)] = av.hex_rgb(col)
    surface = (T + 1) * TV
    bed = sand & (surface < WATER_Y)
    top[sand & ~bed] = av.hex_rgb(w2.SAND)
    dpt = np.clip(((WATER_Y - surface) / TV).astype(int), 0, 2)
    for i, col in enumerate(w2.POND_BED):
        top[bed & (dpt == i)] = av.hex_rgb(col)

    ii, jj = np.meshgrid(np.arange(NA), np.arange(NA), indexing="ij")
    Tc = np.clip(T, 0, H - 1)
    rgb[ii, jj, Tc] = top
    grass_top = ~road & ~sand & ~stone_top
    lip = np.clip(T - 1, 0, None)
    rgb[ii[grass_top], jj[grass_top], lip[grass_top]] = av.hex_rgb(w2.GRASS_LIP)
    g.rgb = rgb
    av.quantize_colours(g, 4)

    col = bpy.data.collections.new("AD_GameTerrain")
    bpy.context.scene.collection.children.link(col)
    objs = w2.chunked(g, "AD_GTerrain", CHUNK, (0.0, 0.0, 0.0), col)

    # pond surface: one voxel layer, moved so its top is at the game's water level
    wmask = bed | (sand & (surface < WATER_Y + 0.01))
    wg = av.Grid((-NA, -NA, 0), (0, 0, 1), TV)
    wg.occ = wmask[:, :, None].copy()
    wrgb = np.zeros(wg.occ.shape + (3,), np.float32)
    wrgb[:] = av.hex_rgb(w2.WATER_TOP)
    wrgb[(dpt >= 2)[:, :, None].repeat(1, 2)] = av.hex_rgb(w2.WATER_DEEP)
    wg.rgb = wrgb
    water = av.to_object(wg, "AD_GWater", material=av.water_material(), collection=col)
    water.location.z = WATER_Y - TV
    objs.append(water)

    # grass tufts and flowers, merged into 16 m chunks
    details = {"tA": w2.tuft(71), "tB": w2.tuft(72), "tC": w2.tuft(73),
               "fR": w2.flower(81, "D64B3A"), "fY": w2.flower(82, "EBC63E", "C8862A"), "fW": w2.flower(83, "EEEAE0"),
               "fB": w2.flower(84, "6F86D6"), "fP": w2.flower(85, "9A6CC8")}
    darr = {k: av.build_arrays(gd) for k, gd in details.items()}
    meadow = fbm(X, Y, 5.0, 77)
    clear = np.zeros(T.shape, bool)
    for cx, cz, hx, hz in KEEP_CLEAR:
        clear |= (np.abs(-X - cx) < hx) & (np.abs(-Y - cz) < hz)
    ok = grass_top & ~clear & ~shoulder & (surface > WATER_Y + 0.2)
    buckets = {}
    count = 0
    for _ in range(6200):
        i, j = (int(v) for v in rng.integers(0, NA, size=2))
        if not ok[i, j]:
            continue
        nb = T[max(i - 1, 0):i + 2, max(j - 1, 0):j + 2]
        if nb.min() < T[i, j] and rng.random() < 0.75:
            continue
        x, y = float(X[i, j]), float(Y[i, j])
        m = meadow[i, j]
        r = rng.random()
        if flowers[i, j] or (m > 0.58 and r < 0.3):
            key = ["fR", "fY", "fW", "fB", "fP"][int(rng.integers(0, 5 if m > 0.62 else 2))]
        elif r < 0.16 + 0.22 * m:
            key = ["tA", "tB", "tC"][int(rng.integers(0, 3))]
        else:
            continue
        v, t, c = darr[key]
        rot = int(rng.integers(0, 4))
        cs, sn = [(1, 0), (0, 1), (-1, 0), (0, -1)][rot]
        vv = v.copy()
        vv[:, 0], vv[:, 1] = v[:, 0] * cs - v[:, 1] * sn, v[:, 0] * sn + v[:, 1] * cs
        vv += np.array((x + rng.uniform(-0.1, 0.1), y + rng.uniform(-0.1, 0.1), (T[i, j] + 1) * TV), np.float32)
        ck = (min(i // CHUNK, NA // CHUNK), min(j // CHUNK, NA // CHUNK))
        buckets.setdefault(ck, []).append((vv, t, c))
        count += 1
    for (ci, cj), parts in sorted(buckets.items()):
        v, t, c = w2.merge_arrays(parts)
        objs.append(av.mesh_object(f"AD_GDetail_{ci}_{cj}", v, t, c, None, col))

    # distant hills and mountains around the map centre (unity (30, 30) = blender (-30, -30))
    centre = (30.0, 30.0, 0.0)
    ring = w2.chunked(w2.near_ring(), "AD_FarHills", 40, centre, col, cull_view=False)
    mount = w2.chunked(w2.mountains(), "AD_Mountains", 42, centre, col, cull_view=False)
    objs += ring + mount
    stats = {"terrain": av.tri_stats([o for o in objs if o.name.startswith("AD_GTerrain")])[0],
             "details": count, "detail_tris": av.tri_stats([o for o in objs if o.name.startswith("AD_GDetail")])[0],
             "hills": av.tri_stats(ring)[0], "mountains": av.tri_stats(mount)[0],
             "height_min": float(surface.min()), "height_max": float(surface.max())}
    return objs, stats


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    objs, stats = build()
    print("AD_GAME_TERRAIN " + json.dumps(stats))
    if "--fbx" in args:
        av.export_fbx(args["--fbx"], objs)
    if "--blend" in args:
        os.makedirs(os.path.dirname(os.path.abspath(args["--blend"])), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["--blend"]))


if __name__ == "__main__":
    main()

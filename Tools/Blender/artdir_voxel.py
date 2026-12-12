"""Art Direction v1 voxel toolkit (preview samples only, not used by game assets yet).

Differences from the shared voxel_kit.py:
- Dense numpy grids with per-voxel sRGB colour, so shapes can be painted with jitter,
  gradients and streaks instead of one flat colour per material.
- Small voxels (characters 1/16 m) and SDF-like primitives (ellipsoid, rounded box,
  tapered capsule, disc) to build round, complex silhouettes.
- Per-corner ambient occlusion baked into the vertex colour (classic voxel AO), triangle
  diagonal chosen against AO anisotropy, greedy merge of flat same-colour faces.
- One shared material per model (vertex colour), so a whole character is 1 draw call.

Coordinates: grids are addressed in voxel units with an integer offset, so shapes can be
written around a centre line. Voxel (i, j, k) covers [i, i+1] x [j, j+1] x [k, k+1].
Z up, characters face -Y (Blender front view), pivot at the feet.
"""
import math
import os

import bpy
import numpy as np


# ----------------------------------------------------------------------------- colour

def hex_rgb(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], dtype=np.float32)


def mix(a, b, t):
    """Blend two hex colours; t may be a scalar or an array (result gets a trailing RGB axis)."""
    t = np.asarray(t, np.float32)[..., None]
    return hex_rgb(a) * (1 - t) + hex_rgb(b) * t


# ----------------------------------------------------------------------------- grid

class Grid:
    def __init__(self, lo, hi, voxel, seed=1):
        """lo/hi: inclusive-exclusive integer bounds in voxel coordinates."""
        self.lo = np.array(lo, dtype=np.int32)
        self.hi = np.array(hi, dtype=np.int32)
        self.shape = tuple(int(v) for v in (self.hi - self.lo))
        self.voxel = voxel
        self.occ = np.zeros(self.shape, dtype=bool)
        self.rgb = np.zeros(self.shape + (3,), dtype=np.float32)
        self.rng = np.random.default_rng(seed)
        self.jitter_levels = None  # e.g. 2 -> jitter snapped to 5 tones, lets greedy meshing merge more
        # Rigid-part labels (v2): every voxel added while `part` is set gets that label, so a
        # character can be split into bone parts after modelling (see part_grid).
        self.lab = np.zeros(self.shape, dtype=np.int16)
        self.part = 0

    # -- region helpers --------------------------------------------------------------
    def _region(self, bmin, bmax):
        """Slices and voxel-centre coordinate arrays for a float bbox (clamped)."""
        a = np.maximum(np.floor(np.array(bmin)).astype(np.int32), self.lo)
        b = np.minimum(np.ceil(np.array(bmax)).astype(np.int32) + 1, self.hi)
        if np.any(b <= a):
            return None
        sl = tuple(slice(int(a[i] - self.lo[i]), int(b[i] - self.lo[i])) for i in range(3))
        x = np.arange(a[0], b[0], dtype=np.float32)[:, None, None] + 0.5
        y = np.arange(a[1], b[1], dtype=np.float32)[None, :, None] + 0.5
        z = np.arange(a[2], b[2], dtype=np.float32)[None, None, :] + 0.5
        return sl, x, y, z

    def _colour(self, colour, shape, jitter, x=None, y=None, z=None):
        """colour: hex string, rgb array, or callable(x, y, z) -> (..., 3)."""
        if callable(colour):
            x, y, z = np.broadcast_arrays(x, y, z)
            c = colour(x, y, z)
            c = np.broadcast_to(c, shape + (3,)).astype(np.float32)
        else:
            base = hex_rgb(colour) if isinstance(colour, str) else np.asarray(colour, np.float32)
            c = np.broadcast_to(base, shape + (3,)).astype(np.float32)
        if jitter:
            n = self.rng.uniform(-jitter, jitter, size=shape + (1,)).astype(np.float32)
            if self.jitter_levels:
                n = np.round(n / jitter * self.jitter_levels) / self.jitter_levels * jitter
            c = c * (1.0 + n)
        return c

    def apply(self, mask_fn, bmin, bmax, colour=None, mode="add", jitter=0.0):
        """mask_fn(x, y, z) -> bool array. mode: add | sub | paint | fill (add only into empty)."""
        r = self._region(bmin, bmax)
        if r is None:
            return
        sl, x, y, z = r
        m = mask_fn(x, y, z)
        m = np.broadcast_to(m, tuple(s.stop - s.start for s in sl))
        occ = self.occ[sl]
        if mode == "sub":
            occ[m] = False
            return
        if mode == "paint":
            m = m & occ
        elif mode == "fill":
            m = m & ~occ
        if not m.any():
            return
        col = self._colour(colour, m.shape, jitter, x, y, z)
        self.rgb[sl][m] = col[m]
        if mode in ("add", "fill"):
            occ[m] = True
            self.lab[sl][m] = self.part

    # -- mask API --------------------------------------------------------------------
    def add(self, m, colour, jitter=0.0):
        self.apply(m[0], m[1], m[2], colour, "add", jitter)

    def sub(self, m):
        self.apply(m[0], m[1], m[2], None, "sub")

    def paint(self, m, colour, jitter=0.0):
        self.apply(m[0], m[1], m[2], colour, "paint", jitter)

    def fill(self, m, colour, jitter=0.0):
        self.apply(m[0], m[1], m[2], colour, "fill", jitter)

    # -- convenience wrappers -----------------------------------------------------------
    def ellipsoid(self, c, r, colour=None, mode="add", jitter=0.0, rot=None):
        m = m_ellipsoid(c, r, rot)
        self.apply(m[0], m[1], m[2], colour, mode, jitter)

    def rbox(self, c, half, radius, colour=None, mode="add", jitter=0.0, rot=None):
        m = m_rbox(c, half, radius, rot)
        self.apply(m[0], m[1], m[2], colour, mode, jitter)

    def box(self, lo, hi, colour=None, mode="add", jitter=0.0):
        m = m_box(lo, hi)
        self.apply(m[0], m[1], m[2], colour, mode, jitter)

    def capsule(self, a, b, r0, r1=None, colour=None, mode="add", jitter=0.0):
        m = m_capsule(a, b, r0, r1)
        self.apply(m[0], m[1], m[2], colour, mode, jitter)

    def cylinder(self, c, r, h, colour=None, mode="add", jitter=0.0, rot=None):
        m = m_cylinder(c, r, h, rot)
        self.apply(m[0], m[1], m[2], colour, mode, jitter)

    def voxel_set(self, pts, colour, mode="add"):
        for p in pts:
            i, j, k = (int(math.floor(p[n])) - int(self.lo[n]) for n in range(3))
            if 0 <= i < self.shape[0] and 0 <= j < self.shape[1] and 0 <= k < self.shape[2]:
                if mode == "paint" and not self.occ[i, j, k]:
                    continue
                self.occ[i, j, k] = mode != "sub"
                if mode != "sub":
                    self.rgb[i, j, k] = hex_rgb(colour) if isinstance(colour, str) else colour
                if mode == "add":
                    self.lab[i, j, k] = self.part

    def surface(self, x, z, direction=(0, -1, 0)):
        """First occupied voxel index along a ray entering from outside at (x, ?, z) for
        direction -Y facing (front: scans +y from min). Returns grid-local index or None."""
        return _first_hit(self, x, z, direction)

    def paint_face(self, cells, colour, direction=(0, -1, 0), depth=1, protrude=0):
        """Paint the outermost voxels seen from `direction` (front = (0,-1,0)).
        cells: list of (u, v) in the face plane: for front/back u=x, v=z; for sides u=y, v=z;
        for top/bottom u=x, v=y. protrude>0 adds voxels in front of the surface."""
        col = hex_rgb(colour) if isinstance(colour, str) else np.asarray(colour, np.float32)
        for u, v in cells:
            hit = _first_hit(self, u, v, direction)
            if hit is None:
                continue
            d = np.array(direction, np.int32)
            for k in range(depth):
                q = tuple(np.array(hit) - d * k)
                if all(0 <= q[n] < self.shape[n] for n in range(3)) and self.occ[q]:
                    self.rgb[q] = col
            for k in range(1, protrude + 1):
                q = tuple(np.array(hit) + d * k)
                if all(0 <= q[n] < self.shape[n] for n in range(3)):
                    self.occ[q] = True
                    self.rgb[q] = col
                    self.lab[q] = self.lab[hit]

    def stretch_z(self, at, n):
        """Duplicate voxel layer `at` (voxel z) n times, pushing everything above it up.
        Used to lengthen legs/torso after modelling. Grid must have n free layers on top."""
        k = int(at - self.lo[2])
        occ = np.concatenate([self.occ[:, :, :k + 1]] + [self.occ[:, :, k:k + 1]] * n + [self.occ[:, :, k + 1:]], axis=2)
        rgb = np.concatenate([self.rgb[:, :, :k + 1]] + [self.rgb[:, :, k:k + 1]] * n + [self.rgb[:, :, k + 1:]], axis=2)
        lab = np.concatenate([self.lab[:, :, :k + 1]] + [self.lab[:, :, k:k + 1]] * n + [self.lab[:, :, k + 1:]], axis=2)
        self.occ = occ[:, :, :self.shape[2]].copy()
        self.rgb = rgb[:, :, :self.shape[2]].copy()
        self.lab = lab[:, :, :self.shape[2]].copy()

    def count(self):
        return int(self.occ.sum())


def _first_hit(g, u, v, direction):
    d = tuple(int(s) for s in direction)
    axis = [i for i in range(3) if d[i] != 0][0]
    others = [i for i in range(3) if i != axis]
    idx = [0, 0, 0]
    idx[others[0]] = int(math.floor(u)) - int(g.lo[others[0]])
    idx[others[1]] = int(math.floor(v)) - int(g.lo[others[1]])
    if not (0 <= idx[others[0]] < g.shape[others[0]] and 0 <= idx[others[1]] < g.shape[others[1]]):
        return None
    n = g.shape[axis]
    # direction is the way the face looks; the viewer comes from that side.
    rng = range(n) if d[axis] < 0 else range(n - 1, -1, -1)
    for k in rng:
        idx[axis] = k
        if g.occ[tuple(idx)]:
            return tuple(idx)
    return None


def _rot(rot):
    """rot: None or (rx, ry, rz) degrees, XYZ order. Returns matrix R (local->world)."""
    if rot is None or (not isinstance(rot, np.ndarray) and not rot):
        return np.eye(3, dtype=np.float32)
    if isinstance(rot, np.ndarray) and rot.shape == (3, 3):
        return rot.astype(np.float32)
    rx, ry, rz = (math.radians(a) for a in rot)
    X = np.array([[1, 0, 0], [0, math.cos(rx), -math.sin(rx)], [0, math.sin(rx), math.cos(rx)]])
    Y = np.array([[math.cos(ry), 0, math.sin(ry)], [0, 1, 0], [-math.sin(ry), 0, math.cos(ry)]])
    Z = np.array([[math.cos(rz), -math.sin(rz), 0], [math.sin(rz), math.cos(rz), 0], [0, 0, 1]])
    return (Z @ Y @ X).astype(np.float32)


def frame(direction, width_hint=(0, 0, 1)):
    """Rotation matrix whose local Z points along `direction` and local X towards width_hint."""
    zf = np.array(direction, np.float64)
    zf /= np.linalg.norm(zf)
    xf = np.array(width_hint, np.float64)
    xf = xf - (xf @ zf) * zf
    xf /= np.linalg.norm(xf)
    yf = np.cross(zf, xf)
    return np.stack([xf, yf, zf], axis=1).astype(np.float32)


def _local(x, y, z, c, R):
    dx, dy, dz = x - c[0], y - c[1], z - c[2]
    # p_local = R^T (p - c)
    return (R[0, 0] * dx + R[1, 0] * dy + R[2, 0] * dz,
            R[0, 1] * dx + R[1, 1] * dy + R[2, 1] * dz,
            R[0, 2] * dx + R[1, 2] * dy + R[2, 2] * dz)


# ----------------------------------------------------------------------------- masks
# A mask is (fn(x, y, z) -> bool array, bmin, bmax) in voxel coordinates.
INF = 1e6


def m_ellipsoid(c, r, rot=None):
    c = np.array(c, np.float32)
    r = np.array(r, np.float32)
    R = _rot(rot)
    ext = np.abs(R) @ r if rot is not None else r

    def f(x, y, z):
        p = _local(x, y, z, c, R)
        return (p[0] / r[0]) ** 2 + (p[1] / r[1]) ** 2 + (p[2] / r[2]) ** 2 <= 1.0

    return f, c - ext - 1, c + ext + 1


def m_rbox(c, half, radius, rot=None):
    c = np.array(c, np.float32)
    h = np.array(half, np.float32)
    R = _rot(rot)
    ext = np.abs(R) @ h if rot is not None else h

    def f(x, y, z):
        p = _local(x, y, z, c, R)
        q = [np.abs(p[i]) - h[i] + radius for i in range(3)]
        outside = np.sqrt(sum(np.maximum(qi, 0) ** 2 for qi in q))
        inside = np.minimum(np.maximum(np.maximum(q[0], q[1]), q[2]), 0)
        return outside + inside - radius <= 0

    return f, c - ext - 1, c + ext + 1


def m_box(lo, hi):
    """Integer inclusive voxel box."""
    lo = np.array(lo, np.float32)
    hi = np.array(hi, np.float32)

    def f(x, y, z):
        return ((x >= lo[0]) & (x <= hi[0] + 1) & (y >= lo[1]) & (y <= hi[1] + 1)
                & (z >= lo[2]) & (z <= hi[2] + 1))

    return f, lo, hi + 1


def m_capsule(a, b, r0, r1=None):
    a = np.array(a, np.float32)
    b = np.array(b, np.float32)
    r1 = r0 if r1 is None else r1
    ab = b - a
    L2 = float(ab @ ab) or 1e-6
    rmax = max(r0, r1)

    def f(x, y, z):
        px, py, pz = x - a[0], y - a[1], z - a[2]
        t = np.clip((px * ab[0] + py * ab[1] + pz * ab[2]) / L2, 0.0, 1.0)
        dx, dy, dz = px - t * ab[0], py - t * ab[1], pz - t * ab[2]
        rr = r0 + (r1 - r0) * t
        return dx * dx + dy * dy + dz * dz <= rr * rr

    return f, np.minimum(a, b) - rmax - 1, np.maximum(a, b) + rmax + 1


def m_cylinder(c, r, h, rot=None):
    """Cylinder along local Z: radius r, half height h."""
    c = np.array(c, np.float32)
    R = _rot(rot)
    half = np.array([r, r, h], np.float32)
    ext = np.abs(R) @ half if rot is not None else half

    def f(x, y, z):
        p = _local(x, y, z, c, R)
        return (p[0] ** 2 + p[1] ** 2 <= r * r) & (np.abs(p[2]) <= h)

    return f, c - ext - 1, c + ext + 1


def m_fn(fn, bmin=(-INF,) * 3, bmax=(INF,) * 3):
    return fn, np.array(bmin, np.float32), np.array(bmax, np.float32)


def m_and(*ms):
    def f(x, y, z):
        out = ms[0][0](x, y, z)
        for m in ms[1:]:
            out = out & m[0](x, y, z)
        return out
    return f, np.max([m[1] for m in ms], axis=0), np.min([m[2] for m in ms], axis=0)


def m_or(*ms):
    def f(x, y, z):
        out = ms[0][0](x, y, z)
        for m in ms[1:]:
            out = out | m[0](x, y, z)
        return out
    return f, np.min([m[1] for m in ms], axis=0), np.max([m[2] for m in ms], axis=0)


def m_not(m):
    return (lambda x, y, z: ~m[0](x, y, z)), np.full(3, -INF, np.float32), np.full(3, INF, np.float32)


def m_local(c, rot, fn, ext):
    """Mask defined in a rotated local frame: fn(lx, ly, lz) -> bool; ext = local half extents."""
    c = np.array(c, np.float32)
    R = _rot(rot)
    e = np.abs(R) @ np.array(ext, np.float32)

    def f(x, y, z):
        p = _local(x, y, z, c, R)
        return fn(p[0], p[1], p[2])

    return f, c - e - 1, c + e + 1


# ----------------------------------------------------------------------------- mesher

AO_CURVE = np.array([0.50, 0.68, 0.85, 1.0], dtype=np.float32)

# axis -> (u axis, v axis) so that u x v = +axis
_UV_AXES = {0: (1, 2), 1: (2, 0), 2: (0, 1)}


def build_arrays(g, greedy=True, ao_curve=AO_CURVE, ao_occ=None):
    """Return (verts float32 (N,3) metres, tris int32 (M,3), corner colours float32 (M*3, 4) sRGB).

    ao_occ: optional occupancy (same shape) used for the ambient occlusion only; faces are still
    culled against g.occ. Rigid character parts use the whole body here, so a part keeps the
    creases of the assembled model but stays a closed shell when its bone rotates."""
    occ = g.occ
    P = np.pad(occ, 1)
    PA = np.pad(ao_occ, 1) if ao_occ is not None else P
    S = np.array(occ.shape)
    rgb = np.clip(g.rgb, 0, 255)
    verts_out, tris_out, cols_out = [], [], []
    nverts = 0

    for axis in range(3):
        ua, va = _UV_AXES[axis]
        for sign in (1, -1):
            d = np.zeros(3, np.int32)
            d[axis] = sign
            nb = P[1 + d[0]:1 + d[0] + S[0], 1 + d[1]:1 + d[1] + S[1], 1 + d[2]:1 + d[2] + S[2]]
            face = occ & ~nb
            if not face.any():
                continue
            # AO for 4 corners (cu, cv) in {0,1}
            ao = np.zeros(occ.shape + (4,), np.int8)
            for ci, (cu, cv) in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
                su = np.zeros(3, np.int32)
                sv = np.zeros(3, np.int32)
                su[ua] = 1 if cu else -1
                sv[va] = 1 if cv else -1

                def sh(off):
                    o = d + off
                    return PA[1 + o[0]:1 + o[0] + S[0], 1 + o[1]:1 + o[1] + S[1], 1 + o[2]:1 + o[2] + S[2]]

                s1 = sh(su)
                s2 = sh(sv)
                cc = sh(su + sv)
                a = 3 - (s1.astype(np.int8) + s2.astype(np.int8) + cc.astype(np.int8))
                a[s1 & s2] = 0
                ao[..., ci] = a

            # iterate slices along axis
            plane_off = 1 if sign > 0 else 0
            for layer in range(S[axis]):
                fl = np.take(face, layer, axis=axis)
                if not fl.any():
                    continue
                aol = np.take(ao, layer, axis=axis)
                cl = np.take(rgb, layer, axis=axis)
                # 2D arrays indexed by the two remaining axes in increasing order
                rem = [i for i in range(3) if i != axis]
                # map (ua, va) to positions in rem
                iu = rem.index(ua)
                iv = rem.index(va)
                if iu != 0:
                    fl = fl.T
                    aol = aol.transpose(1, 0, 2)
                    cl = cl.transpose(1, 0, 2)
                # now index [u, v]
                ci8 = np.round(cl).astype(np.int64)
                key = (ci8[..., 0] << 16) | (ci8[..., 1] << 8) | ci8[..., 2]
                aok = (aol[..., 0].astype(np.int64) | (aol[..., 1].astype(np.int64) << 2)
                       | (aol[..., 2].astype(np.int64) << 4) | (aol[..., 3].astype(np.int64) << 6))
                uniform = (aol[..., 0] == aol[..., 1]) & (aol[..., 1] == aol[..., 2]) & (aol[..., 2] == aol[..., 3])
                key = (key << 9) | (aok << 1) | 1
                key = np.where(fl, key, 0)
                mergeable = fl & uniform if greedy else np.zeros_like(fl)
                used = np.zeros_like(fl)
                us, vs = np.nonzero(fl)
                nu, nv = fl.shape
                for u0, v0 in zip(us.tolist(), vs.tolist()):
                    if used[u0, v0]:
                        continue
                    k = key[u0, v0]
                    w = 1
                    h = 1
                    if mergeable[u0, v0]:
                        while v0 + w < nv and key[u0, v0 + w] == k and not used[u0, v0 + w] and mergeable[u0, v0 + w]:
                            w += 1
                        while u0 + h < nu:
                            row = key[u0 + h, v0:v0 + w]
                            if np.all(row == k) and not used[u0 + h, v0:v0 + w].any() and mergeable[u0 + h, v0:v0 + w].all():
                                h += 1
                            else:
                                break
                    used[u0:u0 + h, v0:v0 + w] = True
                    a4 = aol[u0, v0]
                    colr = cl[u0, v0]
                    # corners in (u, v): (0,0) (1,0) (1,1) (0,1) scaled by (h, w)
                    base = np.zeros(3, np.float32)
                    base[axis] = layer + plane_off
                    corners = []
                    for cu, cv in ((0, 0), (1, 0), (1, 1), (0, 1)):
                        p = base.copy()
                        p[ua] = u0 + cu * h
                        p[va] = v0 + cv * w
                        corners.append(p)
                    if sign < 0:
                        corners = corners[::-1]
                        a4 = a4[::-1]
                    vc = [np.append(colr * ao_curve[a] / 255.0, 1.0) for a in a4]
                    i0 = nverts
                    verts_out.extend(corners)
                    nverts += 4
                    # flip diagonal to avoid AO anisotropy
                    if int(a4[0]) + int(a4[2]) >= int(a4[1]) + int(a4[3]):
                        t = ((0, 1, 2), (0, 2, 3))
                    else:
                        t = ((0, 1, 3), (1, 2, 3))
                    for tri in t:
                        tris_out.append((i0 + tri[0], i0 + tri[1], i0 + tri[2]))
                        cols_out.extend(vc[j] for j in tri)

    verts = (np.array(verts_out, np.float32) + g.lo.astype(np.float32)) * g.voxel
    return verts, np.array(tris_out, np.int32), np.array(cols_out, np.float32)


def to_object(g, name, material=None, collection=None, greedy=True, origin=(0.0, 0.0, 0.0), ao_occ=None):
    verts, tris, cols = build_arrays(g, greedy=greedy, ao_occ=ao_occ)
    verts = verts - np.array(origin, np.float32)
    return mesh_object(name, verts, tris, cols, material, collection)


# ----------------------------------------------------------------------------- v2: parts, LOD

def part_grid(g, label):
    """Copy of g holding only the voxels labelled `label` (rigid part of a character)."""
    p = Grid(tuple(g.lo), tuple(g.hi), g.voxel)
    p.occ = g.occ & (g.lab == label)
    p.rgb = g.rgb
    p.lab = g.lab
    return p


def downsample(g, f=2, keep=2):
    """LOD grid with f-times bigger voxels. A coarse voxel is solid when at least `keep` of its
    f^3 fine voxels are; its colour is the mean of those fine voxels (surface tones dominate
    because hollow canopies and walls have few interior voxels)."""
    lo = np.floor_divide(g.lo, f)
    hi = -np.floor_divide(-g.hi, f)
    pad_lo = g.lo - lo * f
    shape_f = (hi - lo) * f
    occ = np.zeros(tuple(shape_f), bool)
    rgb = np.zeros(tuple(shape_f) + (3,), np.float32)
    sl = tuple(slice(int(pad_lo[i]), int(pad_lo[i] + g.shape[i])) for i in range(3))
    occ[sl] = g.occ
    rgb[sl] = g.rgb * g.occ[..., None]
    s = tuple(int(v) for v in (hi - lo))
    cnt = occ.reshape(s[0], f, s[1], f, s[2], f).sum(axis=(1, 3, 5))
    col = rgb.reshape(s[0], f, s[1], f, s[2], f, 3).sum(axis=(1, 3, 5))
    out = Grid(tuple(int(v) for v in lo), tuple(int(v) for v in hi), g.voxel * f)
    out.occ = cnt >= keep
    out.rgb = col / np.maximum(cnt, 1)[..., None]
    return out


def quantize_colours(g, step=6):
    """Snap colours to a coarser grid so neighbouring faces share a key and greedy meshing merges
    them (geometry optimisation; step 6 of 255 is not visible under AO and lighting)."""
    g.rgb = np.round(g.rgb / step) * step
    return g


def mesh_object(name, verts, tris, cols, material=None, collection=None):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts.tolist(), [], tris.tolist())
    mesh.update()
    attr = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    attr.data.foreach_set("color_srgb", np.clip(cols, 0, 1).ravel())
    mesh.color_attributes.active_color = attr
    mesh.color_attributes.render_color_index = 0
    try:
        mesh.shade_flat()
    except AttributeError:
        for p in mesh.polygons:
            p.use_smooth = False
    mesh.materials.append(material or vertex_material())
    obj = bpy.data.objects.new(name, mesh)
    (collection or bpy.context.scene.collection).objects.link(obj)
    return obj


# ----------------------------------------------------------------------------- materials

def vertex_material(name="AD_Voxel"):
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    vc = nt.nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Col"
    nt.links.new(vc.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.85
    return mat


def water_material(name="AD_Water"):
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    vc = nt.nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Col"
    nt.links.new(vc.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.08
    bsdf.inputs["Alpha"].default_value = 0.72
    try:
        mat.surface_render_method = "BLENDED"
    except AttributeError:
        mat.blend_method = "BLEND"
    return mat


# ----------------------------------------------------------------------------- stats

def tri_stats(objects):
    tris = 0
    mats = set()
    for o in objects:
        if o.type != "MESH":
            continue
        tris += sum(len(p.vertices) - 2 for p in o.data.polygons)
        for m in o.data.materials:
            if m:
                mats.add(m.name)
    return tris, sorted(mats)


# ----------------------------------------------------------------------------- render

def setup_render(res=(1200, 1200), samples=48, sky="#9CC6F0", sun_strength=4.2, sun_rot=(50, 0, 32),
                 ambient=0.55, ambient_colour="#C9CCC8"):
    sc = bpy.context.scene
    try:
        sc.render.engine = "BLENDER_EEVEE"
    except TypeError:
        sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    try:
        sc.eevee.taa_render_samples = samples
    except AttributeError:
        pass
    for attr, val in (("use_shadows", True), ("use_raytracing", False)):
        if hasattr(sc.eevee, attr):
            setattr(sc.eevee, attr, val)
    try:
        sc.view_settings.view_transform = "Khronos PBR Neutral"
    except TypeError:
        sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    sc.view_settings.exposure = 0.0

    world = bpy.data.worlds.new("AD_World")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    c = hex_rgb(sky) / 255.0
    lin = [((v + 0.055) / 1.055) ** 2.4 if v > 0.04045 else v / 12.92 for v in c]
    ac = hex_rgb(ambient_colour) / 255.0
    alin = [((v + 0.055) / 1.055) ** 2.4 if v > 0.04045 else v / 12.92 for v in ac]
    bg.inputs["Color"].default_value = (*alin, 1.0)
    bg.inputs["Strength"].default_value = ambient
    # keep the visible background bright while lighting with a weaker, warmer ambient
    try:
        nt = world.node_tree
        lp = nt.nodes.new("ShaderNodeLightPath")
        bg2 = nt.nodes.new("ShaderNodeBackground")
        bg2.inputs["Color"].default_value = (*lin, 1.0)
        bg2.inputs["Strength"].default_value = 1.0
        mixn = nt.nodes.new("ShaderNodeMixShader")
        out = nt.nodes.get("World Output")
        nt.links.new(lp.outputs["Is Camera Ray"], mixn.inputs[0])
        nt.links.new(bg.outputs[0], mixn.inputs[1])
        nt.links.new(bg2.outputs[0], mixn.inputs[2])
        nt.links.new(mixn.outputs[0], out.inputs["Surface"])
    except Exception as e:  # noqa: BLE001
        print("world mix failed", e)

    sun_data = bpy.data.lights.new("AD_Sun", "SUN")
    sun_data.energy = sun_strength
    sun_data.color = (1.0, 0.93, 0.82)
    sun_data.angle = math.radians(4.0)
    sun = bpy.data.objects.new("AD_Sun", sun_data)
    sun.rotation_euler = tuple(math.radians(a) for a in sun_rot)
    sc.collection.objects.link(sun)
    return sun


def camera_look(name, location, target, lens=70, ortho_scale=None):
    cam_data = bpy.data.cameras.new(name)
    if ortho_scale:
        cam_data.type = "ORTHO"
        cam_data.ortho_scale = ortho_scale
    else:
        cam_data.lens = lens
    cam_data.clip_end = 500
    cam = bpy.data.objects.new(name, cam_data)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = location
    from mathutils import Vector
    direction = Vector(target) - Vector(location)
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    return cam


def render_to(cam, path):
    sc = bpy.context.scene
    sc.camera = cam
    path = os.path.abspath(path)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    sc.render.filepath = path
    sc.render.image_settings.file_format = "PNG"
    bpy.ops.render.render(write_still=True)
    return path


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"
    return sc


def export_fbx(path, objects):
    path = os.path.abspath(path)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "EMPTY"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        mesh_smooth_type="FACE", colors_type="SRGB", add_leaf_bones=False,
        bake_anim=False, path_mode="AUTO")
    return path


def export_fbx_rigged(path, objects):
    """Armature + bone-parented meshes + every action as a take (Unity clip per action).
    Same axis settings as Tools/Blender/voxel_kit.export_fbx(animated=True), the export the game's
    hero and enemy rigs use, plus sRGB vertex colours."""
    path = os.path.abspath(path)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE", "MESH", "EMPTY"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=False,
        mesh_smooth_type="FACE", colors_type="SRGB", use_mesh_modifiers=True,
        add_leaf_bones=False, primary_bone_axis="Y", secondary_bone_axis="X",
        bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True, path_mode="AUTO")
    return path


def key_from(sun, cam_loc, yaw=40.0, pitch=48.0):
    """Aim the sun like a key light: from the camera side, rotated left and raised."""
    from mathutils import Euler, Vector
    v = Vector((cam_loc[0], cam_loc[1], 0.0)).normalized()
    v.rotate(Euler((0, 0, math.radians(-yaw))))
    p = math.radians(pitch)
    light_dir = Vector((v.x * math.cos(p), v.y * math.cos(p), math.sin(p)))
    sun.rotation_euler = (-light_dir).to_track_quat("-Z", "Y").to_euler()


def render_views(obj, out, prefix, height=None, face_z=None, face_dist=3.6):
    import bpy
    sun = setup_render(res=(1000, 1200))
    # ground disc
    bpy.ops.mesh.primitive_cylinder_add(radius=1.6, depth=0.04, location=(0, 0, -0.02), vertices=48)
    ground = bpy.context.active_object
    gm = bpy.data.materials.new("AD_Ground")
    gm.use_nodes = True
    b = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (0.26, 0.48, 0.12, 1)
    b.inputs["Roughness"].default_value = 1.0
    ground.data.materials.append(gm)
    from mathutils import Vector
    bb = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    h = height or max(v.z for v in bb)
    cz = h * 0.5
    dist = 3.0 * h + 0.6
    views = {"front": (0, -dist, cz + 0.4), "side": (-dist, 0, cz + 0.4), "back": (0, dist, cz + 0.4),
             "threequarter": (-dist * 0.62, -dist * 0.78, cz + 1.2)}
    for name, loc in views.items():
        cam = camera_look(f"cam_{name}", loc, (0, 0, cz), lens=62)
        key_from(sun, loc)
        render_to(cam, os.path.join(out, f"{prefix}_{name}.png"))
    # face close-up
    head_z = face_z or h * 0.73
    cam = camera_look("cam_face", (0.8, -face_dist, head_z + 0.2), (0, 0, head_z), lens=95)
    key_from(sun, (0.9, -face_dist, head_z))
    render_to(cam, os.path.join(out, f"{prefix}_face.png"))

"""Animation & Combat Polish: authoring kit for the rigid voxel characters (hero and goblin).

Why a kit instead of a few key poses per clip (the game scripts key 3-5 poses, every bone on the
same frames, Bezier auto handles): that is what made the motion read as wooden - every body part
starts and stops together, eases in and out of every key, and the rigid legs slide because nothing
ties the feet to the ground. This kit bakes every clip frame by frame at 60 fps from:

- eased key tracks (`keyed`): per segment easing (snap, back = overshoot, in/out ...) so an attack
  can creep into its wind-up, whip through the strike in 2-3 frames and settle with follow-through;
- overlap (`Pose.lagged`): child bones reach a pose a few frames after their parent (drag);
- procedural locomotion (`gait`): stance feet are pinned to the ground and move back exactly at the
  clip's speed, the swing foot arcs forward; 2-bone leg IK (thigh, shin) with heel-strike / toe-off
  roll of the foot; pelvis bob, tilt and twist, counter-rotating shoulders, arm swing with elbows,
  head stabilisation;
- a ground solver (`ground_contact`) that lifts or lowers the hips so the lowest voxel of the
  posed model touches the floor (rolls, kneeling, death).

Conventions (same as the game rigs): every bone points +Z with roll 0, rotation XYZ euler in
degrees, so in bone space x = world x (character's left), y = up, z = forward (world -Y).
rx > 0 swings a hanging limb backwards / leans a vertical bone forwards; rz > 0 moves a hanging
limb towards +x; ry > 0 turns a vertical bone towards +x (its left). Bone locations are metres in
the same axes (lx left, ly up, lz forward).
"""
import math

import bpy
import numpy as np

FPS = 60
CH = ("rx", "ry", "rz", "lx", "ly", "lz")
# columns: bone x, y, z axes in world (Blender) coordinates for a +Z bone with roll 0
M_REST = np.array([[1.0, 0.0, 0.0], [0.0, 0.0, -1.0], [0.0, 1.0, 0.0]])


def sec(t):
    """Seconds -> frame index at FPS."""
    return int(round(t * FPS))


# ----------------------------------------------------------------------------- easing

def ease(kind, u):
    u = np.clip(u, 0.0, 1.0)
    if kind == "linear":
        return u
    if kind == "in":          # slow start (creeping wind-up)
        return u * u
    if kind == "in3":
        return u * u * u
    if kind == "out":         # fast start, soft landing
        return 1 - (1 - u) ** 2
    if kind == "snap":        # whip: most of the travel in the first third
        return 1 - (1 - u) ** 4
    if kind == "inout":
        return u * u * (3 - 2 * u)
    if kind == "back":        # overshoot then settle
        s = 1.9
        v = u - 1
        return 1 + (s + 1) * v ** 3 + s * v ** 2
    if kind == "hold":
        return np.where(u < 1.0, 0.0, 1.0)
    raise ValueError(kind)


def keyed(n, keys):
    """n frames (0..n-1); keys: [(frame, value, ease_into_this_key)] sorted by frame."""
    out = np.empty(n)
    f = np.arange(n, dtype=float)
    keys = sorted(keys, key=lambda k: k[0])
    out[:] = keys[0][1]
    for (f0, v0, _), (f1, v1, e) in zip(keys, keys[1:]):
        m = (f >= f0) & (f <= f1)
        u = (f[m] - f0) / max(f1 - f0, 1e-6)
        out[m] = v0 + (v1 - v0) * ease(e, u)
    out[f > keys[-1][0]] = keys[-1][1]
    return out


def loop_spline(n, keys):
    """Periodic Catmull-Rom through (frame, value) keys over a loop of n frames (frame n == frame 0)."""
    keys = sorted(keys)
    fr = np.array([k[0] for k in keys], float)
    va = np.array([k[1] for k in keys], float)
    m = len(keys)
    out = np.empty(n)
    for i in range(n):
        t = float(i)
        j = np.searchsorted(fr, t, side="right") - 1
        j = j % m
        f0 = fr[j]
        f1 = fr[(j + 1) % m] + (n if j + 1 >= m else 0)
        if t < f0:
            t += n
        u = (t - f0) / (f1 - f0)
        p0, p1, p2, p3 = va[(j - 1) % m], va[j], va[(j + 1) % m], va[(j + 2) % m]
        out[i] = 0.5 * ((2 * p1) + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u
                        + (-p0 + 3 * p1 - 3 * p2 + p3) * u ** 3)
    return out


def wave(n, cycles=1.0, phase=0.0):
    """sin over a loop of n frames: phase in cycles (0..1)."""
    return np.sin(2 * math.pi * (np.arange(n) / n * cycles + phase))


# ----------------------------------------------------------------------------- poses and clips

class Clip:
    """Baked clip: data[bone] = (n, 6) array of rx, ry, rz (deg), lx, ly, lz (m)."""

    def __init__(self, name, n, bones, loop=False):
        self.name = name
        self.n = n
        self.loop = loop
        self.data = {b: np.zeros((n, 6)) for b in bones}

    def ch(self, bone, channel):
        return self.data[bone][:, CH.index(channel)]

    def set(self, bone, channel, values):
        self.data[bone][:, CH.index(channel)] = values

    def add(self, bone, channel, values):
        self.data[bone][:, CH.index(channel)] += values

    def frame(self, i):
        return {b: d[i] for b, d in self.data.items()}


class Pose(dict):
    """bone -> {channel: value}. Missing values are 0 (rest)."""

    def get_value(self, bone, channel):
        return self.get(bone, {}).get(channel, 0.0)


def merge(*poses):
    out = Pose()
    for p in poses:
        for b, chs in p.items():
            out.setdefault(b, {}).update(chs)
    return out


def from_poses(clip, keys, lag=None, bones=None, skip=()):
    """keys: [(frame, Pose, ease_into)]; lag: bone -> frames the bone trails its keys by (drag:
    inner keys only, the first and last keys stay put). Writes every channel used by any pose."""
    lag = lag or {}
    used = set()
    for _, p, _ in keys:
        for b, chs in p.items():
            for c in chs:
                used.add((b, c))
    for b in bones or clip.data:
        for c in CH:
            if (b, c) not in used or (b, c) in skip:
                continue
            d = lag.get(b, 0)
            seq = []
            for i, (f, p, e) in enumerate(keys):
                ff = f if i in (0, len(keys) - 1) else min(f + d, keys[-1][0] - 1)
                seq.append((ff, p.get_value(b, c), e))
            # keep frames increasing after lagging
            for i in range(1, len(seq)):
                if seq[i][0] <= seq[i - 1][0]:
                    seq[i] = (seq[i - 1][0] + 1, seq[i][1], seq[i][2])
            clip.set(b, c, keyed(clip.n, seq))


# ----------------------------------------------------------------------------- kinematics

def rot(rx, ry, rz):
    """Blender XYZ euler (degrees) -> matrix (Rz @ Ry @ Rx)."""
    x, y, z = math.radians(rx), math.radians(ry), math.radians(rz)
    cx, sx, cy, sy, cz, sz = math.cos(x), math.sin(x), math.cos(y), math.sin(y), math.cos(z), math.sin(z)
    Rx = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    Ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    Rz = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    return Rz @ Ry @ Rx


class Skeleton:
    def __init__(self, parents, heads):
        """parents: bone -> parent (None for the root), insertion ordered parents first.
        heads: bone -> world rest position (metres)."""
        self.parents = parents
        self.heads = {b: np.array(h, float) for b, h in heads.items()}
        self.offset = {}
        for b, p in parents.items():
            self.offset[b] = M_REST.T @ (self.heads[b] - (self.heads[p] if p else np.zeros(3)))
        self.root = next(b for b, p in parents.items() if p is None)
        self.points = {}   # bone -> (k, 3) bone-space points of its mesh (ground solver)

    def fk(self, frame):
        """frame: bone -> 6 values. Returns bone -> (P world position, Q world rotation)."""
        out = {}
        for b, p in self.parents.items():
            v = frame.get(b, np.zeros(6))
            R = rot(v[0], v[1], v[2])
            loc = np.array(v[3:6])
            if p is None:
                out[b] = (self.heads[b] + M_REST @ loc, M_REST @ R)
            else:
                Pp, Qp = out[p]
                out[b] = (Pp + Qp @ (self.offset[b] + loc), Qp @ R)
        return out

    def capture_points(self, objects_by_bone, stride=1):
        """Store each part's mesh vertices in its bone space (from the rest pose)."""
        for bone, objs in objects_by_bone.items():
            pts = []
            for o in objs:
                mw = np.array(o.matrix_world)
                co = np.empty(len(o.data.vertices) * 3)
                o.data.vertices.foreach_get("co", co)
                co = co.reshape(-1, 3)[::stride]
                w = (mw[:3, :3] @ co.T).T + mw[:3, 3]
                pts.append(w)
            if pts:
                w = np.concatenate(pts)
                self.points[bone] = (M_REST.T @ (w - self.heads[bone]).T).T

    def lowest(self, frame, bones=None):
        """Lowest world z of the posed mesh points."""
        pose = self.fk(frame)
        z = 1e9
        for b, pts in self.points.items():
            if bones and b not in bones:
                continue
            P, Q = pose[b]
            z = min(z, float(np.min((Q @ pts.T)[2] + P[2])))
        return z


def solve_leg(skel, frame, hip_bone, leg, shin, foot, ankle_target, foot_pitch, knee_out=0.0):
    """Two-bone IK: writes leg/shin rx (and leg rz for side placement, plus a little knee-out ry)
    and the foot rx so the foot has world pitch `foot_pitch` (deg, > 0 toes down).
    Returns how far (m) the ankle misses the target (0 when reachable)."""
    pose = skel.fk(frame)
    Ph, Qh = pose[hip_bone]
    P_leg = Ph + Qh @ skel.offset[leg]
    d = Qh.T @ (np.asarray(ankle_target) - P_leg)       # hips bone space: x lateral, y up, z forward
    L1 = np.linalg.norm(skel.offset[shin])
    L2 = np.linalg.norm(skel.offset[foot])
    X, Y, Z = d
    gamma = math.atan2(X, -Y)
    Ys = -math.hypot(X, Y)
    r = math.hypot(Ys, Z)
    miss = max(0.0, r - (L1 + L2) * 0.9995)
    r = min(r, (L1 + L2) * 0.9995)
    r = max(r, abs(L1 - L2) + 1e-4)
    phi = math.atan2(-Z, -Ys)
    k = math.pi - math.acos(np.clip((L1 * L1 + L2 * L2 - r * r) / (2 * L1 * L2), -1, 1))
    beta = math.acos(np.clip((L1 * L1 + r * r - L2 * L2) / (2 * L1 * r), -1, 1))
    a = phi - beta
    frame[leg][0] = math.degrees(a)
    frame[leg][1] = knee_out
    frame[leg][2] = math.degrees(gamma)
    frame[shin][0] = math.degrees(k)
    frame[shin][1] = 0.0
    frame[shin][2] = 0.0
    # toe-down pitch accumulates along the chain (all rotations about the lateral axis)
    total = hips_world_pitch(Qh) + math.degrees(a + k)
    frame[foot][0] = foot_pitch - total
    return miss


def hips_world_pitch(Q):
    """Forward pitch (deg, > 0 leaning forward) of a bone frame: angle of its y axis from up,
    measured in the forward direction."""
    y = Q[:, 1]
    fwd = -y[1]          # world -Y is forward
    return math.degrees(math.atan2(fwd, y[2]))


def ground_contact(skel, clip, frames, floor=0.0, blend=None):
    """Move the root up/down (bone-space ly) so the lowest posed point sits on `floor` for the
    given frames. blend: optional per-frame weights (1 = fully grounded)."""
    root = skel.root
    for k, i in enumerate(frames):
        fr = clip.frame(i)
        low = skel.lowest(fr)
        w = 1.0 if blend is None else blend[k]
        clip.data[root][i, 4] += (floor - low) * w


# ----------------------------------------------------------------------------- gait

def gait(skel, clip, p):
    """Procedural locomotion cycle written into `clip` (loop of clip.n frames).

    p: dict with speed (m/s), duty (stance fraction), lift (m), width (m), bob (m, + = up at the
    cycle's high point), runner (True: lowest at mid-stance, False: highest), hip_drop (m),
    lean (deg spine), hip_tilt (deg), pelvis_twist (deg), roll (deg), arm (fwd, back deg),
    elbow (min, max deg), arm_out (deg), heel (strike pitch deg, < 0 toes up), toe (toe-off pitch),
    names: dict of bone names. Returns the worst ankle miss (m) - foot slide where IK can't reach.
    """
    n = clip.n
    names = p["names"]
    hips, spine, head = names["hips"], names["spine"], names["head"]
    T = n / FPS
    v = p["speed"]
    duty = p["duty"]
    stance_t = duty * T
    travel = v * stance_t
    ankle_h = skel.heads[names["foot_l"]][2]
    toe_len, heel_len = p["toe_len"], p["heel_len"]
    worst = 0.0
    t = np.arange(n) / n                       # cycle phase 0..1, left foot touches down at 0

    # pelvis motion: two bobs per cycle
    if p["runner"]:
        bob = -p["bob"] * np.cos(2 * math.pi * 2 * (t - duty / 2))     # low at mid-stance
    else:
        bob = p["bob"] * np.cos(2 * math.pi * 2 * (t - duty / 2))      # high at mid-stance
    clip.set(hips, "ly", bob - p["hip_drop"])
    left_fwd = np.cos(2 * math.pi * t)          # +1 when the left foot is forward (touchdown)
    clip.set(hips, "ry", -p["pelvis_twist"] * left_fwd)                 # left hip forward = pelvis turns right
    # pelvis drops on the swing-leg side: left stance (t in 0..duty) -> right side down
    side = np.cos(2 * math.pi * (t - duty / 2))
    clip.set(hips, "rz", -p["roll"] * side)
    clip.set(hips, "rx", np.full(n, p["hip_tilt"]) + p.get("tilt_wobble", 1.5) * np.cos(2 * math.pi * 2 * (t - duty / 2)))
    clip.set(spine, "rx", np.full(n, p["lean"]) - p.get("tilt_wobble", 1.5) * 0.7 * np.cos(2 * math.pi * 2 * (t - duty / 2 - 0.06)))
    clip.set(spine, "ry", 1.9 * p["pelvis_twist"] * np.cos(2 * math.pi * (t - 0.03)))   # shoulders counter
    clip.set(spine, "rz", 0.6 * p["roll"] * np.cos(2 * math.pi * (t - duty / 2 - 0.05)))
    clip.set(head, "rx", -(p["lean"] + p["hip_tilt"]) * 0.75 + 0.8 * np.cos(2 * math.pi * 2 * (t - duty / 2 - 0.12)))
    clip.set(head, "ry", -0.85 * (clip.ch(hips, "ry") + clip.ch(spine, "ry")))
    clip.set(head, "rz", -0.7 * (clip.ch(hips, "rz") + clip.ch(spine, "rz")))

    # arms: opposite to the legs, a little behind them (drag); elbows bend more when forward
    for s, arm, fore, phase in ((1, names["arm_l"], names["fore_l"], 0.5), (-1, names["arm_r"], names["fore_r"], 0.0)):
        swing = np.cos(2 * math.pi * (t - phase - p.get("arm_lag", 0.04)))   # +1 = arm forward
        fwd, back = p["arm"]
        a = np.where(swing > 0, -fwd * swing, -back * swing)
        clip.set(arm, "rx", a)
        clip.set(arm, "rz", s * p["arm_out"] + s * 2.0 * np.cos(2 * math.pi * 2 * t))
        e0, e1 = p["elbow"]
        clip.set(fore, "rx", -(e0 + (e1 - e0) * (0.5 + 0.5 * np.cos(2 * math.pi * (t - phase - p.get("arm_lag", 0.04) - 0.06)))))
        clip.set(arm, "ry", -s * 6.0 * swing)

    # feet
    for foot_side, (leg, shin, foot, x0, phase) in enumerate((
            (names["leg_l"], names["shin_l"], names["foot_l"], p["width"], 0.0),
            (names["leg_r"], names["shin_r"], names["foot_r"], -p["width"], 0.5))):
        for i in range(n):
            u = (t[i] - phase) % 1.0
            fr = clip.frame(i)
            if u < duty:
                q = u / duty
                # forward position of the ground contact: touchdown ahead, lift-off behind
                s_contact = travel * (0.5 - q) + p.get("fwd_bias", 0.0)
                pitch = keyed_scalar(q, [(0, p["heel"]), (0.18, 0), (0.62, 0), (1, p["toe"])])
                ank_s, ank_z = roll_foot(s_contact, pitch, ankle_h, toe_len, heel_len)
            else:
                q = (u - duty) / (1 - duty)
                s0 = travel * -0.5 + p.get("fwd_bias", 0.0)
                s1 = travel * 0.5 + p.get("fwd_bias", 0.0)
                a0 = roll_foot(s0, p["toe"], ankle_h, toe_len, heel_len)
                a1 = roll_foot(s1, p["heel"], ankle_h, toe_len, heel_len)
                ank_s = a0[0] + (a1[0] - a0[0]) * (q * q * (3 - 2 * q) if not p["runner"] else ease("inout", q) * 0.85 + q * 0.15)
                peak = p.get("lift_peak", 0.5)
                lift = math.sin(math.pi * min(1.0, q / (2 * peak)) if q < peak else math.pi * (0.5 + 0.5 * (q - peak) / (1 - peak)))
                ank_z = a0[1] + (a1[1] - a0[1]) * q + p["lift"] * max(lift, 0.0)
                pitch = keyed_scalar(q, [(0, p["toe"]), (0.35, p["toe"] * 0.6 + 10), (0.8, -4), (1, p["heel"])])
            target = np.array([x0, -ank_s, ank_z])     # world: -y is forward
            miss = solve_leg(skel, fr, hips, leg, shin, foot, target, pitch)
            worst = max(worst, miss)
            clip.data[leg][i] = fr[leg]
            clip.data[shin][i] = fr[shin]
            clip.data[foot][i] = fr[foot]
    return worst


def keyed_scalar(q, keys):
    for (a, va), (b, vb) in zip(keys, keys[1:]):
        if a <= q <= b:
            u = (q - a) / (b - a)
            u = u * u * (3 - 2 * u)
            return va + (vb - va) * u
    return keys[-1][1]


def roll_foot(s_contact, pitch, ankle_h, toe_len, heel_len):
    """Ankle (forward, up) for a foot touching the ground at forward position `s_contact`
    (the flat foot's ankle position) with world pitch `pitch` (deg, > 0 heel up = rolling over the
    toe, < 0 toes up = rolling on the heel)."""
    a = math.radians(pitch)
    if pitch >= 0:   # pivot on the toe tip
        px, pz = s_contact + toe_len, 0.0
        vx, vz = -toe_len, ankle_h
    else:            # pivot on the heel
        px, pz = s_contact - heel_len, 0.0
        vx, vz = heel_len, ankle_h
    # rotate (vx, vz) by the pitch: heel up = clockwise in the (forward, up) plane
    c, s = math.cos(a), math.sin(a)
    rx_, rz_ = vx * c + vz * s, -vx * s + vz * c
    return px + rx_, pz + rz_


def stand_feet(skel, clip, names, width, frames=None, fwd=(0.0, 0.0), pitch=(0.0, 0.0), lift=(0.0, 0.0)):
    """Plant both feet (ankles at rest height, `width` m apart sideways) for the given frames."""
    ankle_h = skel.heads[names["foot_l"]][2]
    worst = 0.0
    for i in frames if frames is not None else range(clip.n):
        fr = clip.frame(i)
        for k, (leg, shin, foot, x) in enumerate(((names["leg_l"], names["shin_l"], names["foot_l"], width),
                                                  (names["leg_r"], names["shin_r"], names["foot_r"], -width))):
            f = fwd[k][i] if hasattr(fwd[k], "__len__") else fwd[k]
            pt = pitch[k][i] if hasattr(pitch[k], "__len__") else pitch[k]
            lf = lift[k][i] if hasattr(lift[k], "__len__") else lift[k]
            worst = max(worst, solve_leg(skel, fr, names["hips"], leg, shin, foot, np.array([x, -f, ankle_h + lf]), pt))
            clip.data[leg][i] = fr[leg]
            clip.data[shin][i] = fr[shin]
            clip.data[foot][i] = fr[foot]
    return worst


# ----------------------------------------------------------------------------- Blender output

def _fcurves(action, rig):
    if hasattr(action, "fcurves") and action.fcurves is not None:
        try:
            return list(action.fcurves)
        except Exception:  # noqa: BLE001 - layered action API
            pass
    out = []
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                out.extend(bag.fcurves)
    return out


def write_action(rig, clip):
    """Bake the clip into a Blender action: one key per frame on every bone (linear)."""
    act = bpy.data.actions.new(clip.name)
    act.use_fake_user = True
    rig.animation_data.action = act
    for i in range(clip.n):
        for pb in rig.pose.bones:
            d = clip.data.get(pb.name)
            v = d[i] if d is not None else np.zeros(6)
            pb.rotation_euler = (math.radians(v[0]), math.radians(v[1]), math.radians(v[2]))
            pb.location = (float(v[3]), float(v[4]), float(v[5]))
            pb.keyframe_insert("rotation_euler", frame=i, group=pb.name)
            pb.keyframe_insert("location", frame=i, group=pb.name)
    for fc in _fcurves(act, rig):
        for kp in fc.keyframe_points:
            kp.interpolation = "LINEAR"
    act.use_frame_range = True
    act.frame_start = 0
    act.frame_end = clip.n - 1
    if clip.loop:
        act.use_cyclic = True
    rig.animation_data.action = None
    return act


def apply_frame(rig, frame):
    for pb in rig.pose.bones:
        v = frame.get(pb.name, np.zeros(6))
        pb.rotation_euler = (math.radians(v[0]), math.radians(v[1]), math.radians(v[2]))
        pb.location = (float(v[3]), float(v[4]), float(v[5]))
    bpy.context.view_layer.update()

"""Main menu camp: seated and standing clips for the hero rig (human, elf and orc share it).

The three heroes of the main menu sit on logs around a campfire (World/MenuCamp, MenuCamp.unity). This script
bakes their clips on the SAME rig as the game hero (artdir_hero_anim.build_model(): bone names, pivots and
parents of AD_HeroAnim.fbx), so the clips drive the game's AD_HeroAnim model and both race looks
(AD_HeroRace_Elf/Orc swap meshes only). The game's controller and clips are not touched: these clips live in
their own FBX (rig only, no meshes) and their own animator controller (ArtDirection/Animation/Menu/).

Layout of a seated hero (metres, character space: x left, -y forward in Blender):
  feet planted at the origin (ankles FEET_FWD forward, FEET_W apart), pelvis SEAT_BACK behind the origin
  (the log is behind the feet). So the origin is where the hero stands after Stand_Up, and the camp
  turns the hero around its feet.
  The seat contact height (lowest pelvis/thigh voxel while seated) is printed as MENU_SEAT_CONTACT and must
  match MenuCampLayout.SeatTop in Unity (the log top).

Clips (60 fps, baked frame by frame with artdir_anim):
  Sit_Idle_A  6 s loop  hands on the knees, breathing, small weight shifts
  Sit_Idle_B  6 s loop  leaning to the fire, forearms on the knees, warming and rubbing the hands
  Sit_Idle_C  6 s loop  leaning back on one hand, the other on the knee, a foot stretched out
  Sit_Talk    4 s       open-palm gestures in beats, nods (starts and ends in Sit_Idle_A)
  Sit_Talk_B  3.5 s     both hands explain, counting on the fingers (starts and ends in Sit_Idle_A)
  Sit_Laugh   3 s       leans back laughing, shoulders bounce, slaps the knee
  Sit_LookAround 4 s    looks left, right and up at the sky
  Stand_Up    1.2 s     hands push on the knees, the pelvis rises over the feet
  Sit_Down    1.2 s     the reverse move (same path, own easing)
  Stand_Idle  4 s loop  relaxed standing idle facing the camera (no weapon)
  Stand_Greet_A / B / C 1.8-2 s: salute (fist to chest), hand-on-heart bow, double arm flex
Arms reach the knees, chest and log with a two-bone arm IK; feet stay planted with artdir_anim's leg IK.

Run from the repository root:
  blender -b --factory-startup --python Tools/Blender/artdir_hero_menu_anim.py -- \
      --fbx Assets/_Project/ArtDirection/Animation/Menu/AD_HeroMenuAnim.fbx \
      [--blend Art/Source/Blender/ArtDirection/AD_HeroMenuAnim.blend] \
      [--previews Logs/polish/blender_menu_anim] [--only Sit_Talk,Stand_Up] [--race human|elf|orc]
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import artdir_anim as an  # noqa: E402
import artdir_hero_anim as ha  # noqa: E402
import artdir_voxel as av  # noqa: E402

P = an.Pose
BONES = ha.BONES
NAMES = ha.NAMES
FPS = an.FPS

# ----------------------------------------------------------------------------- layout (metres)
SEAT_BACK = -0.27        # pelvis behind the feet (Hips lz)
HIP_SEAT_Z = 0.405       # hip pivot height while seated (thighs about level)
FEET_FWD = 0.03          # ankles in front of the origin while seated
FEET_W = 0.155           # ankle half-distance while seated (knees a little apart)
STAND_FEET = ((0.13, 0.045), (-0.12, -0.015))   # (x, fwd) of the left / right ankle when standing

LOOPING = ("Sit_Idle_A", "Sit_Idle_B", "Sit_Idle_C", "Stand_Idle")

skel = None
REST_HIP_Z = None


def new(name, n, loop=False):
    return an.Clip(name, n, BONES, loop)


def t01(n):
    return np.arange(n) / n


def const(c, bone, ch, v):
    c.set(bone, ch, np.full(c.n, float(v)))


def k(n, keys):
    """Eased key track: keys [(frame, value, ease)]."""
    return an.keyed(n, keys)


def smooth_noise(n, seed, cycles=(1, 2, 3), amp=1.0):
    """Loopable smooth noise (sum of a few sines with random phases), mean 0."""
    rng = np.random.default_rng(seed)
    t = t01(n)
    out = np.zeros(n)
    for i, cyc in enumerate(cycles):
        out += np.sin(2 * math.pi * (cyc * t + rng.uniform(0, 1))) / (i + 1)
    return out * amp / 1.6


# ----------------------------------------------------------------------------- IK helpers

def euler_xyz(M):
    """Rotation matrix (Rz @ Ry @ Rx) -> (rx, ry, rz) degrees."""
    ry = math.asin(max(-1.0, min(1.0, -M[2, 0])))
    rx = math.atan2(M[2, 1], M[2, 2])
    rz = math.atan2(M[1, 0], M[0, 0])
    return math.degrees(rx), math.degrees(ry), math.degrees(rz)


def arc(a, b):
    """Shortest rotation taking unit vector a to unit vector b."""
    a = a / np.linalg.norm(a)
    b = b / np.linalg.norm(b)
    v = np.cross(a, b)
    c = float(np.dot(a, b))
    if c < -0.9999:
        axis = np.cross(a, (1.0, 0.0, 0.0))
        if np.linalg.norm(axis) < 1e-6:
            axis = np.cross(a, (0.0, 1.0, 0.0))
        axis /= np.linalg.norm(axis)
        K = np.array([[0, -axis[2], axis[1]], [axis[2], 0, -axis[0]], [-axis[1], axis[0], 0]])
        return np.eye(3) + 2 * K @ K
    K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + K + K @ K * (1.0 / (1.0 + c))


def solve_arm(frame, side, target, pole):
    """Two-bone IK for Arm.<side> / Forearm.<side>: the wrist (Hand pivot) goes to `target` (world, metres),
    the elbow bends towards `pole` (world direction). Writes rx, ry, rz of both bones into `frame`."""
    arm, fore, hand = f"Arm.{side}", f"Forearm.{side}", f"Hand.{side}"
    pose = skel.fk(frame)
    Ps, Qs = pose["Spine"]
    S = Ps + Qs @ skel.offset[arm]
    L1 = float(np.linalg.norm(skel.offset[fore]))
    L2 = float(np.linalg.norm(skel.offset[hand]))
    d = np.asarray(target, float) - S
    r = float(np.linalg.norm(d))
    dn = d / max(r, 1e-6)
    r = min(max(r, abs(L1 - L2) + 1e-3), (L1 + L2) * 0.999)
    pl = np.asarray(pole, float)
    pl = pl - np.dot(pl, dn) * dn
    pl /= max(np.linalg.norm(pl), 1e-6)
    ca = (L1 * L1 + r * r - L2 * L2) / (2 * L1 * r)
    sa = math.sqrt(max(0.0, 1 - ca * ca))
    E = S + L1 * (ca * dn + sa * pl)
    W = S + dn * r
    # The elbow is a hinge about the arm's x axis (rx < 0 bends the forearm towards the arm's +z). Align the upper
    # arm's (segment, bend side) frame with the solved (shoulder->elbow, forearm side) frame, so the forearm needs
    # only a bend and keeps its twist (the shield and the gloves stay square).
    o1 = skel.offset[fore] / L1
    u = Qs.T @ ((E - S) / L1)
    f = Qs.T @ ((W - E) / L2)
    bend = f - np.dot(f, u) * u
    if np.linalg.norm(bend) < 1e-4:
        bend = Qs.T @ pl
        bend = bend - np.dot(bend, u) * u
    bend /= np.linalg.norm(bend)
    z_rest = np.array((0.0, 0.0, 1.0)) - np.dot((0.0, 0.0, 1.0), o1) * o1
    z_rest /= np.linalg.norm(z_rest)
    A = np.column_stack((o1, z_rest, np.cross(o1, z_rest)))
    B = np.column_stack((u, bend, np.cross(u, bend)))
    frame[arm][0:3] = euler_xyz(B @ A.T)
    Qa = Qs @ an.rot(*frame[arm][0:3])
    R_fore = arc(skel.offset[hand] / L2, Qa.T @ ((W - E) / L2))
    frame[fore][0:3] = euler_xyz(R_fore)


def bone_world(frame, bone, local=(0.0, 0.0, 0.0)):
    """World position of a point given in a bone's space (metres)."""
    P_, Q_ = skel.fk(frame)[bone]
    return P_ + Q_ @ np.asarray(local, float)


def body_point(frame, bone, world_offset):
    """A bone's pivot plus a world-space offset expressed in the hips' yaw frame (x left, y back, z up)."""
    P_, _ = skel.fk(frame)[bone]
    _, Qh = skel.fk(frame)["Hips"]
    fwd = Qh @ np.array((0.0, 0.0, 1.0))          # hips forward (world)
    fwd[2] = 0.0
    fwd /= max(np.linalg.norm(fwd), 1e-6)
    left = np.array((-fwd[1], fwd[0], 0.0))       # 90 deg CCW of forward seen from above = character left (+x at rest)
    left = np.array((1.0, 0.0, 0.0)) if fwd[1] < -0.999 else left
    ox, oy, oz = world_offset
    return P_ + left * ox - fwd * oy + np.array((0.0, 0.0, oz))


# ----------------------------------------------------------------------------- arms: FK/IK blend

class ArmPlan:
    """Per arm and frame: an IK target function (or None) and a weight. The FK rotations already in the clip
    are blended with the IK solution by the weight."""

    def __init__(self, n):
        self.n = n
        self.targets = {"L": [None] * n, "R": [None] * n}
        self.weight = {"L": np.zeros(n), "R": np.zeros(n)}
        self.pole = {"L": (1.0, 0.6, -0.4), "R": (-1.0, 0.6, -0.4)}

    def set(self, side, fn, weight):
        for i in range(self.n):
            self.targets[side][i] = fn
        self.weight[side] = np.broadcast_to(np.asarray(weight, float), (self.n,)).copy()


def apply_arms(c, plan):
    for side in ("L", "R"):
        arm, fore = f"Arm.{side}", f"Forearm.{side}"
        for i in range(c.n):
            w = float(plan.weight[side][i])
            fn = plan.targets[side][i]
            if w <= 1e-4 or fn is None:
                continue
            fr = c.frame(i)
            fk_arm = fr[arm][0:3].copy()
            fk_fore = fr[fore][0:3].copy()
            tgt = fn(fr, i)
            solve_arm(fr, side, tgt, plan.pole[side])
            c.data[arm][i, 0:3] = fk_arm * (1 - w) + fr[arm][0:3] * w
            c.data[fore][i, 0:3] = fk_fore * (1 - w) + fr[fore][0:3] * w


def on_knee(side, up=0.07, out=0.035, fwd=0.0, along=0.78):
    """Wrist resting on top of the thigh, `along` of the way from the hip to the knee."""
    s = 1 if side == "L" else -1

    def fn(fr, i):
        hip = bone_world(fr, f"Leg.{side}")
        knee = bone_world(fr, f"Shin.{side}")
        base = hip + (knee - hip) * along
        return base + (body_point(fr, "Hips", (s * out, -fwd, up)) - body_point(fr, "Hips", (0, 0, 0)))
    return fn


# ----------------------------------------------------------------------------- seated base

def seated_feet(c, fwd_l=FEET_FWD, fwd_r=FEET_FWD, width=FEET_W, lift_l=0.0, lift_r=0.0, pitch_l=0.0, pitch_r=0.0):
    return feet_xy(c, (width, fwd_l, lift_l, pitch_l), (-width, fwd_r, lift_r, pitch_r))


def feet_xy(c, left, right, frames=None):
    """Plant the ankles: left/right = (x, fwd, lift, pitch); each may be a per-frame array."""
    ankle_h = skel.heads["Foot.L"][2]
    worst = 0.0
    for i in frames if frames is not None else range(c.n):
        fr = c.frame(i)
        for (leg, shin, foot), spec in ((("Leg.L", "Shin.L", "Foot.L"), left), (("Leg.R", "Shin.R", "Foot.R"), right)):
            x, f, lift, pitch = (v[i] if hasattr(v, "__len__") else v for v in spec)
            worst = max(worst, an.solve_leg(skel, fr, "Hips", leg, shin, foot, np.array([x, -f, ankle_h + lift]), pitch))
            c.data[leg][i] = fr[leg]
            c.data[shin][i] = fr[shin]
            c.data[foot][i] = fr[foot]
    return worst


def seat_ly():
    return HIP_SEAT_Z - REST_HIP_Z


def seated(c, spine_rx=12.0, hips_rx=-4.0, head_rx=-4.0):
    """Base seated channels (constant), to which clips add motion."""
    const(c, "Hips", "lz", SEAT_BACK)
    const(c, "Hips", "ly", seat_ly())
    const(c, "Hips", "rx", hips_rx)
    const(c, "Spine", "rx", spine_rx)
    const(c, "Head", "rx", head_rx)
    # relaxed FK arms (used where IK weight < 1)
    const(c, "Arm.L", "rx", -24)
    const(c, "Arm.L", "rz", 10)
    const(c, "Forearm.L", "rx", -40)
    const(c, "Arm.R", "rx", -24)
    const(c, "Arm.R", "rz", -10)
    const(c, "Forearm.R", "rx", -40)
    const(c, "Hand.R", "rx", 10)
    const(c, "Cape1", "rx", 6)
    const(c, "Cape2", "rx", 10)


def breathe(c, amp=1.0, cycles=2, phase=0.0):
    t = t01(c.n)
    b = np.sin(2 * math.pi * (cycles * t + phase))
    c.add("Spine", "rx", -1.3 * amp * b)
    c.add("Head", "rx", 0.8 * amp * np.sin(2 * math.pi * (cycles * t + phase - 0.12)))
    c.add("Hips", "ly", 0.003 * amp * b)
    for s, arm in ((1, "Arm.L"), (-1, "Arm.R")):
        c.add(arm, "rz", s * 1.2 * amp * np.sin(2 * math.pi * (cycles * t + phase - 0.15)))
    return b


# ----------------------------------------------------------------------------- seated idles

def sit_idle_a():
    n = 360
    c = new("Sit_Idle_A", n, True)
    seated(c)
    breathe(c, 1.0, 3)
    c.add("Hips", "rz", 1.4 * an.wave(n, 1, 0.1))
    c.add("Spine", "rz", -1.1 * an.wave(n, 1, 0.16))
    c.add("Spine", "ry", 3.0 * an.wave(n, 1, 0.4))
    c.add("Head", "ry", an.loop_spline(n, [(0, 0), (70, 0), (110, 14), (170, 12), (205, -10), (280, -12), (320, 0)]))
    c.add("Head", "rx", an.loop_spline(n, [(0, 0), (110, -3), (170, 2), (205, 4), (280, -2), (320, 0)]))
    c.add("Head", "rz", 2.0 * an.wave(n, 1, 0.3))
    seated_feet(c, fwd_l=FEET_FWD + 0.01 * an.wave(n, 1, 0.2), fwd_r=FEET_FWD)
    plan = ArmPlan(n)
    plan.set("L", on_knee("L"), 1.0)
    plan.set("R", on_knee("R", fwd=0.01), 1.0)
    # fingers tap: the right hand lifts a little twice
    lift = k(n, [(0, 0, "linear"), (150, 0, "linear"), (162, 0.035, "out"), (174, 0, "in"), (186, 0.03, "out"), (198, 0, "in"), (359, 0, "linear")])
    plan.targets["R"] = [(lambda fr, i, f=on_knee("R", fwd=0.01): f(fr, i) + np.array((0, 0, lift[i]))) for _ in range(n)]
    apply_arms(c, plan)
    return c


def sit_idle_b():
    n = 360
    c = new("Sit_Idle_B", n, True)
    seated(c, spine_rx=30, hips_rx=2, head_rx=-22)
    breathe(c, 1.2, 3, 0.2)
    c.add("Spine", "ry", 2.0 * an.wave(n, 1, 0.0))
    c.add("Head", "ry", an.loop_spline(n, [(0, 0), (90, 4), (180, -6), (260, 2)]))
    c.add("Head", "rx", an.loop_spline(n, [(0, 0), (60, -4), (200, 2), (300, -2)]))
    seated_feet(c, fwd_l=FEET_FWD + 0.05, fwd_r=FEET_FWD + 0.03)
    # hands held to the fire in front of the knees, rubbed now and then
    rub = k(n, [(0, 0, "linear"), (60, 0, "linear"), (80, 1, "inout"), (150, 1, "linear"), (170, 0, "inout"),
                (250, 0, "linear"), (262, 1, "inout"), (300, 1, "linear"), (318, 0, "inout"), (359, 0, "linear")])
    osc = np.sin(2 * math.pi * np.arange(n) / 18.0)

    def hand(side):
        s = 1 if side == "L" else -1

        def fn(fr, i):
            mid = 0.5 * (bone_world(fr, "Shin.L") + bone_world(fr, "Shin.R"))
            base = body_point(fr, "Hips", (0, 0, 0))
            fwd = mid - base
            fwd[2] = 0
            fwd /= np.linalg.norm(fwd)
            p = mid + fwd * 0.17 + np.array((0, 0, 0.12))
            left = np.array((-fwd[1], fwd[0], 0.0))
            return p + left * s * (0.05 + 0.02 * rub[i] * osc[i] * s) + np.array((0, 0, 0.01 * rub[i] * osc[i]))
        return fn
    plan = ArmPlan(n)
    plan.pole = {"L": (1.0, 0.2, -1.0), "R": (-1.0, 0.2, -1.0)}
    plan.set("L", hand("L"), 1.0)
    plan.set("R", hand("R"), 1.0)
    apply_arms(c, plan)
    const(c, "Hand.L", "rx", -30)
    const(c, "Hand.R", "rx", -30)
    return c


def sit_idle_c():
    n = 360
    c = new("Sit_Idle_C", n, True)
    seated(c, spine_rx=-4, hips_rx=-10, head_rx=-8)
    breathe(c, 0.9, 3, 0.45)
    c.add("Spine", "rz", 3.0)
    c.add("Spine", "ry", 6.0 + 2.0 * an.wave(n, 1, 0.3))
    c.add("Head", "rz", -3.0 + 2.0 * an.wave(n, 1, 0.6))
    c.add("Head", "ry", an.loop_spline(n, [(0, -6), (100, -6), (150, 8), (230, 10), (280, -2)]))
    c.add("Head", "rx", an.loop_spline(n, [(0, 0), (100, 0), (150, -10), (230, -12), (290, 0)]))
    # the left leg stretched towards the fire, the right foot back
    seated_feet(c, fwd_l=FEET_FWD + 0.17, fwd_r=FEET_FWD - 0.02, width=FEET_W + 0.01, pitch_l=-12)
    plan = ArmPlan(n)
    # right hand propped on the log behind and beside the pelvis
    plan.pole["R"] = (-0.6, -1.0, 0.4)

    def behind(fr, i):
        p = body_point(fr, "Hips", (-0.24, 0.2, 0.0))
        p[2] = HIP_SEAT_Z - 0.03
        return p
    plan.set("R", behind, 1.0)
    plan.set("L", on_knee("L", up=0.06, out=0.02), 1.0)
    apply_arms(c, plan)
    const(c, "Hand.R", "rx", -40)
    return c


# ----------------------------------------------------------------------------- seated actions

def from_idle_a(c, keys_fn):
    """Clip starting and ending in the Sit_Idle_A pose (frame 0); keys_fn adds the action on top."""
    seated(c)
    breathe(c, 1.0, max(1, round(c.n / 120)))


def sit_talk():
    n = 240
    c = new("Sit_Talk", n)
    from_idle_a(c, None)
    # body turns a little and leans into the words, nods on the beats
    c.add("Spine", "ry", k(n, [(0, 0, "linear"), (30, 8, "inout"), (120, 4, "inout"), (180, 10, "inout"), (225, 0, "inout"), (239, 0, "linear")]))
    c.add("Spine", "rx", k(n, [(0, 0, "linear"), (30, 4, "inout"), (110, 6, "inout"), (150, 1, "inout"), (200, 5, "inout"), (239, 0, "inout")]))
    beats = [40, 72, 104, 140, 176]
    nod = np.zeros(n)
    for b in beats:
        nod += k(n, [(0, 0, "linear"), (b - 6, 0, "linear"), (b, 7, "out"), (b + 14, 0, "inout"), (n - 1, 0, "linear")])
    c.add("Head", "rx", nod - k(n, [(0, 0, "linear"), (30, 4, "inout"), (200, 4, "linear"), (239, 0, "inout")]))
    c.add("Head", "ry", k(n, [(0, 0, "linear"), (40, 10, "inout"), (120, -6, "inout"), (170, 12, "inout"), (239, 0, "inout")]))
    c.add("Head", "rz", k(n, [(0, 0, "linear"), (60, 4, "inout"), (130, -3, "inout"), (239, 0, "inout")]))
    seated_feet(c)
    # right arm: open palm forward-left, beats move it, a wide sweep in the middle
    g1 = P({"Arm.R": {"rx": -62, "rz": -26, "ry": 10}, "Forearm.R": {"rx": -64}, "Hand.R": {"rx": -30, "ry": 20}})
    g2 = P({"Arm.R": {"rx": -50, "rz": -44, "ry": 18}, "Forearm.R": {"rx": -48}, "Hand.R": {"rx": -20, "ry": 34}})
    g3 = P({"Arm.R": {"rx": -70, "rz": -18, "ry": 4}, "Forearm.R": {"rx": -80}, "Hand.R": {"rx": -36, "ry": 12}})
    rest = P({"Arm.R": {"rx": -24, "rz": -10}, "Forearm.R": {"rx": -40}, "Hand.R": {"rx": 10}})
    keys = [(0, rest, "linear"), (26, g1, "out"), (44, an.merge(g1, P({"Forearm.R": {"rx": -72}})), "inout"),
            (72, g3, "inout"), (90, g2, "inout"), (120, g2, "linear"), (140, g1, "inout"), (176, g3, "inout"),
            (205, g1, "inout"), (239, rest, "inout")]
    an.from_poses(c, keys, lag={"Forearm.R": 2, "Hand.R": 3}, bones=["Arm.R", "Forearm.R", "Hand.R"])
    # left hand leaves the knee for the middle phrase (both hands open)
    l_open = P({"Arm.L": {"rx": -54, "rz": 30, "ry": -12}, "Forearm.L": {"rx": -58}, "Hand.L": {"rx": -24, "ry": -24}})
    l_rest = P({"Arm.L": {"rx": -24, "rz": 10}, "Forearm.L": {"rx": -40}, "Hand.L": {"rx": 0}})
    an.from_poses(c, [(0, l_rest, "linear"), (96, l_rest, "linear"), (116, l_open, "out"), (150, l_open, "inout"),
                      (175, l_rest, "inout"), (239, l_rest, "linear")], lag={"Forearm.L": 2}, bones=["Arm.L", "Forearm.L", "Hand.L"])
    plan = ArmPlan(n)
    plan.set("R", on_knee("R", fwd=0.01), k(n, [(0, 1, "linear"), (22, 0, "inout"), (212, 0, "linear"), (239, 1, "inout")]))
    plan.set("L", on_knee("L"), k(n, [(0, 1, "linear"), (96, 1, "linear"), (114, 0, "inout"), (160, 0, "linear"), (180, 1, "inout"), (239, 1, "linear")]))
    apply_arms(c, plan)
    return c


def sit_talk_b():
    n = 210
    c = new("Sit_Talk_B", n)
    from_idle_a(c, None)
    c.add("Spine", "rx", k(n, [(0, 0, "linear"), (25, 8, "inout"), (180, 8, "linear"), (209, 0, "inout")]))
    c.add("Spine", "ry", k(n, [(0, 0, "linear"), (40, -6, "inout"), (110, 6, "inout"), (170, -4, "inout"), (209, 0, "inout")]))
    nod = np.zeros(n)
    for b in (50, 92, 134):
        nod += k(n, [(0, 0, "linear"), (b - 5, 0, "linear"), (b, 6, "out"), (b + 12, 0, "inout"), (n - 1, 0, "linear")])
    c.add("Head", "rx", nod - 5 * k(n, [(0, 0, "linear"), (25, 1, "inout"), (180, 1, "linear"), (209, 0, "inout")]))
    c.add("Head", "ry", k(n, [(0, 0, "linear"), (40, -8, "inout"), (110, 8, "inout"), (170, -4, "inout"), (209, 0, "inout")]))
    seated_feet(c)
    # both hands come up in front of the chest and count: three small chops
    up_l = P({"Arm.L": {"rx": -58, "rz": 16, "ry": -14}, "Forearm.L": {"rx": -78}, "Hand.L": {"rx": -20}})
    up_r = P({"Arm.R": {"rx": -60, "rz": -16, "ry": 14}, "Forearm.R": {"rx": -76}, "Hand.R": {"rx": -20}})
    up = an.merge(up_l, up_r)
    rest = P({"Arm.L": {"rx": -24, "rz": 10}, "Forearm.L": {"rx": -40}, "Hand.L": {"rx": 0},
              "Arm.R": {"rx": -24, "rz": -10}, "Forearm.R": {"rx": -40}, "Hand.R": {"rx": 10}})
    keys = [(0, rest, "linear"), (28, up, "out")]
    for b in (50, 92, 134):
        chop = an.merge(up, P({"Forearm.L": {"rx": -62}, "Forearm.R": {"rx": -60}, "Hand.L": {"rx": 6}, "Hand.R": {"rx": 6}}))
        keys += [(b - 6, up, "inout"), (b, chop, "snap"), (b + 12, up, "inout")]
    keys += [(178, up, "linear"), (209, rest, "inout")]
    an.from_poses(c, keys, lag={"Forearm.L": 1, "Forearm.R": 2, "Hand.L": 2, "Hand.R": 2},
                  bones=["Arm.L", "Forearm.L", "Hand.L", "Arm.R", "Forearm.R", "Hand.R"])
    plan = ArmPlan(n)
    w = k(n, [(0, 1, "linear"), (24, 0, "inout"), (182, 0, "linear"), (209, 1, "inout")])
    plan.set("L", on_knee("L"), w)
    plan.set("R", on_knee("R", fwd=0.01), w)
    apply_arms(c, plan)
    return c


def sit_laugh():
    n = 180
    c = new("Sit_Laugh", n)
    from_idle_a(c, None)
    env = k(n, [(0, 0, "linear"), (14, 1, "out"), (110, 1, "linear"), (150, 0.2, "inout"), (179, 0, "inout")])
    t = np.arange(n) / FPS
    shake = np.sin(2 * math.pi * 4.2 * t) * env
    back = k(n, [(0, 0, "linear"), (16, 1, "out"), (80, 0.8, "inout"), (110, -0.6, "inout"), (125, -0.6, "linear"), (165, 0, "inout"), (179, 0, "linear")])
    c.add("Spine", "rx", -16 * back + 2.5 * shake)
    c.add("Hips", "rx", -4 * np.clip(back, 0, 1))
    c.add("Head", "rx", -18 * back + 3.0 * np.sin(2 * math.pi * 4.2 * t + 0.6) * env)
    c.add("Head", "rz", 5 * k(n, [(0, 0, "linear"), (30, 1, "inout"), (90, -0.5, "inout"), (150, 0, "inout")]))
    c.add("Hips", "ly", 0.006 * np.abs(shake))
    for s, arm in ((1, "Arm.L"), (-1, "Arm.R")):
        c.add(arm, "rz", s * 3.0 * shake)
    seated_feet(c, lift_r=k(n, [(0, 0, "linear"), (96, 0, "linear"), (106, 0.05, "out"), (116, 0, "in"), (179, 0, "linear")]))
    # left hand on the belly, right hand slaps the knee at ~110
    plan = ArmPlan(n)

    def belly(fr, i):
        return body_point(fr, "Spine", (0.03, -0.13, 0.04))
    plan.pole["L"] = (1.0, 0.4, -0.6)
    plan.set("L", belly, k(n, [(0, 0, "linear"), (20, 1, "inout"), (140, 1, "linear"), (175, 0, "inout")]))
    plan.targets["L"] = [(lambda fr, i: belly(fr, i) if plan.weight["L"][i] > 0.0 else None)] * n
    # blend the left knee back in when the belly weight drops: knee target where belly weight is low
    knee_l = on_knee("L")
    plan.targets["L"] = [(lambda fr, i, wl=plan.weight["L"]: knee_l(fr, i) * (1 - wl[i]) + belly(fr, i) * wl[i])] * n
    plan.weight["L"] = np.ones(n)
    raise_r = k(n, [(0, 0, "linear"), (70, 0, "linear"), (96, 0.16, "inout"), (108, 0.0, "in3"), (130, 0, "linear"), (179, 0, "linear")])
    kr = on_knee("R", fwd=0.01)
    plan.set("R", kr, 1.0)
    plan.targets["R"] = [(lambda fr, i: kr(fr, i) + np.array((0, 0, raise_r[i])))] * n
    apply_arms(c, plan)
    return c


def sit_look_around():
    n = 240
    c = new("Sit_LookAround", n)
    from_idle_a(c, None)
    yaw = k(n, [(0, 0, "linear"), (24, 0, "linear"), (54, 46, "inout"), (96, 42, "linear"), (132, -44, "inout"),
                (166, -40, "linear"), (190, 0, "inout"), (239, 0, "linear")])
    pitch = k(n, [(0, 0, "linear"), (54, -6, "inout"), (132, -4, "inout"), (170, -4, "linear"), (196, -26, "inout"),
                  (222, -24, "linear"), (239, 0, "inout")])
    c.add("Head", "ry", 0.68 * yaw)
    c.add("Spine", "ry", 0.32 * yaw)
    c.add("Head", "rx", 0.8 * pitch)
    c.add("Spine", "rx", 0.25 * pitch)
    c.add("Head", "rz", -0.06 * yaw)
    seated_feet(c)
    plan = ArmPlan(n)
    plan.set("L", on_knee("L"), 1.0)
    plan.set("R", on_knee("R", fwd=0.01), 1.0)
    apply_arms(c, plan)
    return c


# ----------------------------------------------------------------------------- standing

def stand_base(c, breath=True):
    const(c, "Hips", "ly", -0.014)
    const(c, "Hips", "rx", 2.0)
    const(c, "Spine", "rx", -1.0)
    const(c, "Head", "rx", -2.0)
    const(c, "Arm.L", "rx", -4)
    const(c, "Arm.L", "rz", 8)
    const(c, "Forearm.L", "rx", -14)
    const(c, "Arm.R", "rx", -4)
    const(c, "Arm.R", "rz", -8)
    const(c, "Forearm.R", "rx", -16)
    const(c, "Hand.R", "rx", 4)
    if breath:
        breathe(c, 1.0, 2)


def stand_feet(c):
    (xl, fl), (xr, fr_) = STAND_FEET
    return feet_xy(c, (xl, fl, 0.0, 0.0), (xr, fr_, 0.0, 0.0))


def stand_idle():
    n = 240
    c = new("Stand_Idle", n, True)
    stand_base(c)
    t = t01(n)
    sway = np.sin(2 * math.pi * t)
    c.add("Hips", "lx", 0.012 * sway)
    c.add("Hips", "rz", -1.5 * sway)
    c.add("Spine", "rz", 1.1 * np.sin(2 * math.pi * (t - 0.06)))
    c.add("Spine", "ry", 2.0 * np.sin(2 * math.pi * (t + 0.1)))
    c.add("Head", "ry", an.loop_spline(n, [(0, 0), (60, 6), (120, 0), (180, -5)]))
    c.add("Head", "rz", 1.4 * sway)
    for s, arm, fore in ((1, "Arm.L", "Forearm.L"), (-1, "Arm.R", "Forearm.R")):
        c.add(arm, "rx", 1.5 * np.sin(2 * math.pi * (t + 0.2 * s)))
        c.add(fore, "rx", -2.0 * np.sin(2 * math.pi * (2 * t - 0.2)))
    stand_feet(c)
    return c


def stand_progress_pose(c, p, i, lean_peak):
    """Writes the body (no legs, no arms) for stand-up progress p (0 seated .. 1 standing) at frame i."""
    s = an.ease("inout", p)
    hump = math.sin(math.pi * min(1.0, p * 1.15)) * lean_peak      # forward lean peaks early
    c.data["Hips"][i, 5] = SEAT_BACK * (1 - an.ease("inout", min(1.0, p * 1.25)))
    c.data["Hips"][i, 4] = seat_ly() * (1 - an.ease("in", max(0.0, (p - 0.12) / 0.88))) + -0.014 * s
    c.data["Hips"][i, 0] = -4 * (1 - s) + 2 * s + 0.6 * hump
    c.data["Spine"][i, 0] = 12 * (1 - s) - 1 * s + hump
    c.data["Head"][i, 0] = -4 * (1 - s) - 2 * s - 0.55 * hump


def stand_transition(name, up):
    n = 72
    c = new(name, n)
    plan = ArmPlan(n)
    progress = []
    for i in range(n):
        u = i / (n - 1)
        p = an.ease("inout", u) if up else 1 - an.ease("inout", u)
        progress.append(p)
        stand_progress_pose(c, p, i, 34)
    progress = np.array(progress)
    # arms: hands push on the knees until the pelvis is up, then hang (FK stand pose)
    seat_arm = {"Arm.L": (-24, 0, 10), "Forearm.L": (-40, 0, 0), "Arm.R": (-24, 0, -10), "Forearm.R": (-40, 0, 0)}
    stand_arm = {"Arm.L": (-4, 0, 8), "Forearm.L": (-14, 0, 0), "Arm.R": (-4, 0, -8), "Forearm.R": (-16, 0, 0)}
    for b in seat_arm:
        for j in range(3):
            c.data[b][:, j] = np.array([seat_arm[b][j] * (1 - an.ease("inout", p)) + stand_arm[b][j] * an.ease("inout", p) for p in progress])
    c.set("Hand.R", "rx", 10 * (1 - progress) + 4 * progress)
    c.set("Cape1", "rx", 6 * (1 - progress))
    c.set("Cape2", "rx", 10 * (1 - progress) + 6 * np.sin(math.pi * progress))
    # feet: seated placement -> standing placement, a small weight step at the end
    (xl, fl), (xr, fr_) = STAND_FEET
    m = np.clip((progress - 0.7) / 0.3, 0, 1)
    m = m * m * (3 - 2 * m)
    lift_r = 0.035 * np.sin(math.pi * m)
    feet_xy(c, (FEET_W + (xl - FEET_W) * m, FEET_FWD + (fl - FEET_FWD) * m, 0.0, 0.0),
            (-FEET_W + (xr + FEET_W) * m, FEET_FWD + (fr_ - FEET_FWD) * m, lift_r, 0.0))
    w = np.clip(1.0 - (progress - 0.35) / 0.3, 0, 1)
    w = w * w * (3 - 2 * w)
    plan.set("L", on_knee("L"), w)
    plan.set("R", on_knee("R", fwd=0.01), w)
    apply_arms(c, plan)
    return c


def greet_a():
    """Salute: right fist to the chest, a short nod."""
    n = 110
    c = new("Stand_Greet_A", n)
    stand_base(c, breath=False)
    stand_feet(c)
    c.add("Spine", "rx", k(n, [(0, 0, "linear"), (20, -3, "out"), (40, 6, "inout"), (70, 6, "linear"), (109, 0, "inout")]))
    c.add("Head", "rx", k(n, [(0, 0, "linear"), (20, -4, "out"), (42, 14, "inout"), (66, 12, "linear"), (90, -2, "inout"), (109, 0, "inout")]))
    plan = ArmPlan(n)
    plan.pole["R"] = (-1.0, 0.3, -0.8)

    def chest(fr, i):
        return body_point(fr, "Spine", (0.06, -0.16, 0.2))
    plan.set("R", chest, k(n, [(0, 0, "linear"), (16, 1, "snap"), (80, 1, "linear"), (106, 0, "inout")]))
    apply_arms(c, plan)
    c.add("Hand.R", "rx", k(n, [(0, 0, "linear"), (16, -50, "out"), (80, -50, "linear"), (106, 0, "inout")]))
    return c


def greet_b():
    """Bow with the left hand on the heart, the right arm opens to the side."""
    n = 120
    c = new("Stand_Greet_B", n)
    stand_base(c, breath=False)
    stand_feet(c)
    bow = k(n, [(0, 0, "linear"), (30, 1, "inout"), (66, 1, "linear"), (112, 0, "inout"), (119, 0, "linear")])
    c.add("Spine", "rx", 20 * bow)
    c.add("Hips", "rx", 6 * bow)
    c.add("Head", "rx", 10 * bow)
    plan = ArmPlan(n)
    plan.pole["L"] = (1.0, 0.3, -0.8)

    def heart(fr, i):
        return body_point(fr, "Spine", (0.05, -0.16, 0.22))
    plan.set("L", heart, k(n, [(0, 0, "linear"), (22, 1, "inout"), (90, 1, "linear"), (116, 0, "inout")]))
    open_r = P({"Arm.R": {"rx": -34, "rz": -46, "ry": 10}, "Forearm.R": {"rx": -10}, "Hand.R": {"rx": -10}})
    rest = P({"Arm.R": {"rx": -4, "rz": -8}, "Forearm.R": {"rx": -16}, "Hand.R": {"rx": 4}})
    an.from_poses(c, [(0, rest, "linear"), (34, open_r, "out"), (70, open_r, "linear"), (110, rest, "inout"), (119, rest, "linear")],
                  lag={"Forearm.R": 2, "Hand.R": 3}, bones=["Arm.R", "Forearm.R", "Hand.R"])
    apply_arms(c, plan)
    return c


def greet_c():
    """Double arm flex with a roar."""
    n = 120
    c = new("Stand_Greet_C", n)
    stand_base(c, breath=False)
    # arms out to the sides and twisted (ry +-90) so the elbow hinge bends the forearms up: a biceps flex
    flex = P({"Arm.L": {"rx": 0, "rz": 100, "ry": 60}, "Forearm.L": {"rx": -90}, "Arm.R": {"rx": 0, "rz": -100, "ry": -60},
              "Forearm.R": {"rx": -90}, "Spine": {"rx": -8}, "Head": {"rx": -14}, "Hips": {"ly": -0.03}})
    pump = an.merge(flex, P({"Arm.L": {"rx": 0, "rz": 108, "ry": 60}, "Arm.R": {"rx": 0, "rz": -108, "ry": -60},
                             "Forearm.L": {"rx": -104}, "Forearm.R": {"rx": -104}, "Spine": {"rx": -12}, "Head": {"rx": -20}, "Hips": {"ly": -0.045}}))
    rest = P({"Arm.L": {"rx": -4, "rz": 8}, "Forearm.L": {"rx": -14}, "Arm.R": {"rx": -4, "rz": -8}, "Forearm.R": {"rx": -16},
              "Spine": {"rx": -1}, "Head": {"rx": -2}, "Hips": {"ly": -0.014}})
    an.from_poses(c, [(0, rest, "linear"), (20, flex, "out"), (34, pump, "snap"), (46, flex, "inout"), (58, pump, "snap"),
                      (78, flex, "inout"), (112, rest, "inout"), (119, rest, "linear")], lag={"Forearm.L": 2, "Forearm.R": 2, "Head": 2},
                  bones=["Arm.L", "Forearm.L", "Arm.R", "Forearm.R", "Spine", "Head", "Hips"])
    stand_feet(c)
    return c


def all_clips():
    clips = [sit_idle_a(), sit_idle_b(), sit_idle_c(), sit_talk(), sit_talk_b(), sit_laugh(), sit_look_around(),
             stand_transition("Stand_Up", True), stand_transition("Sit_Down", False), stand_idle(),
             greet_a(), greet_b(), greet_c()]
    for c in clips:
        c.loop = c.name in LOOPING
    return clips


# ----------------------------------------------------------------------------- previews

def seat_contact(clip, frame=0):
    """Lowest pelvis/thigh point while seated (the log top)."""
    return skel.lowest(clip.frame(frame), bones=("Hips", "Leg.L", "Leg.R"))


def previews(rig, clips, out, only=None):
    os.makedirs(out, exist_ok=True)
    sun = av.setup_render(res=(360, 420), samples=8)
    bpy.ops.mesh.primitive_plane_add(size=8, location=(0, 0, 0))
    ground = bpy.context.active_object
    gm = bpy.data.materials.new("Ground")
    gm.use_nodes = True
    next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.25, 0.36, 0.15, 1)
    ground.data.materials.append(gm)
    top = seat_contact(clips[0])
    bpy.ops.mesh.primitive_cylinder_add(radius=top / 2, depth=1.4, location=(0, -SEAT_BACK, top / 2), rotation=(0, math.radians(90), 0))
    log = bpy.context.active_object
    lm = bpy.data.materials.new("Log")
    lm.use_nodes = True
    next(n for n in lm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.3, 0.17, 0.08, 1)
    log.data.materials.append(lm)
    cams = {"front": av.camera_look("cam_front", (-1.0, -3.4, 1.2), (0, 0.0, 0.55), lens=50),
            "side": av.camera_look("cam_side", (-3.3, -1.2, 1.1), (0, 0.0, 0.55), lens=50)}
    av.key_from(sun, (-1.6, -3.4, 1.3))
    for c in clips:
        if only and c.name not in only:
            continue
        rig.animation_data.action = bpy.data.actions[c.name]
        frames = np.linspace(0, c.n - 1, 6).round().astype(int)
        for view in cams:
            for j, f in enumerate(frames):
                bpy.context.scene.frame_set(int(f))
                av.render_to(cams[view], os.path.join(out, f"{c.name}_{view}_{j}_{f:03d}.png"))
    rig.animation_data.action = None


def main():
    global skel, REST_HIP_Z
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    race = args.get("--race", "human")
    if race == "human":
        rig, parts, skel, _g = ha.build_model()
    else:
        import artdir_hero_races as hr
        original = ha.h2.build
        ha.h2.build = lambda: hr.build_race(race)
        try:
            rig, parts, skel, _g = ha.build_model()
        finally:
            ha.h2.build = original
    rig.name = "HeroRig"
    rig.data.name = "HeroRig"
    REST_HIP_Z = float(skel.heads["Hips"][2])
    bpy.context.scene.render.fps = FPS
    clips = all_clips()
    for c in clips:
        an.write_action(rig, c)
    an.apply_frame(rig, {})
    contact = seat_contact(clips[0])
    print(f"MENU_SEAT_CONTACT {contact:.4f} seat_back={SEAT_BACK} hip_seat_z={HIP_SEAT_Z} feet_fwd={FEET_FWD}")
    for c in clips:
        print(f"MENU_CLIP {c.name} frames={c.n} seconds={c.n / FPS:.2f} loop={c.loop}")
    if "--fbx" in args:
        print("MENU_FBX", av.export_fbx_rigged(args["--fbx"], [rig]))
    if "--previews" in args:
        only = set(args["--only"].split(",")) if "--only" in args else None
        previews(rig, clips, args["--previews"], only)
    if "--blend" in args:
        path = os.path.abspath(args["--blend"])
        os.makedirs(os.path.dirname(path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=path)
        print("MENU_BLEND", path)


if __name__ == "__main__":
    main()

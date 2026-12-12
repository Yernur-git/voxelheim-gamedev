"""Animation & Combat Polish - goblin raider: new clips with their own character.

Model: Art Direction v2 goblin (artdir_goblin2.build(), unchanged look). The ears become bones
(ear_L, ear_R, children of head) so they can flop with the motion; every other bone of the game's
enemy rig keeps its name and parent (root, body, head, arm_R, hand_R, arm_L, hand_L, leg_R, leg_L).

Character: a hunched, twitchy scavenger - it never stands still or straight. Idle is a crouch with
quick breaths, darting looks and the club tapping its palm; Walk is a sneaking shuffle with the
shoulders rolling; Run is a forward-leaning scamper with the club held high; Attack hops back,
hangs at the top and slams with the whole body (impact at 0.38 s = EnemyDefinition.attackHitDelay);
Hit is an additive whip-back with flailing arms and ears; Death spins, drops on its back and kicks.
The rigid legs keep the feet on the ground: during stance the leg angle follows asin(x / leg length)
and the body bobs to the leg's height, so the clip's speed (1.6 / 4.2 m/s = patrol / chase speed)
matches the ground.

Run: blender -b --factory-startup --python Tools/Blender/artdir_goblin_anim.py -- \
       --fbx Assets/_Project/ArtDirection/Models/Rigged/AD_GoblinAnim.fbx [--previews dir] [--only A,B]
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import artdir_anim as an  # noqa: E402
import artdir_goblin2 as g2  # noqa: E402
import artdir_rig as ar  # noqa: E402
import artdir_voxel as av  # noqa: E402

V = g2.V
EAR_L, EAR_R = 9, 10
PART_BONE = dict(g2.PART_BONE)
PART_BONE.update({EAR_L: "ear_L", EAR_R: "ear_R"})
PARENTS = {"root": None, "body": "root", "head": "body", "ear_L": "head", "ear_R": "head",
           "arm_R": "body", "hand_R": "arm_R", "arm_L": "body", "hand_L": "arm_L", "leg_R": "root", "leg_L": "root"}
PIVOTS = dict(g2.PIVOTS)
PIVOTS.update({"ear_L": (5.8, -0.2, 21.0), "ear_R": (-5.8, -0.2, 21.0)})
BONES = list(PARENTS)
HIP = PIVOTS["leg_L"][2] * V          # hip pivot height (m)
LEG = HIP                              # rigid leg: hip to sole
CLUB_LEN = 13 * V
LOOPING = ("Idle", "Walk", "Run")
P = an.Pose
skel = None


def build_model():
    g = g2.build()
    for s, lab in ((1, EAR_L), (-1, EAR_R)):
        idx = np.argwhere(g.occ & (g.lab == g2.HEAD))
        c = idx + g.lo + 0.5
        m = (c[:, 0] * s > 6.7) & (c[:, 2] > 17.5)
        g.lab[tuple(idx[m].T)] = lab
    rig = ar.build_armature("Rig", PARENTS, {k: tuple(np.array(v) * V) for k, v in PIVOTS.items()})
    parts, by_bone = [], {}
    for label in sorted(set(np.unique(g.lab[g.occ]).tolist())):
        obj = av.to_object(av.part_grid(g, label), f"AD_Goblin_{PART_BONE[label]}", ao_occ=g.occ)
        ar.parent_to_bone(obj, rig, PART_BONE[label])
        parts.append(obj)
        by_bone.setdefault(PART_BONE[label], []).append(obj)
    sk = an.Skeleton(PARENTS, {k: np.array(v) * V for k, v in PIVOTS.items()})
    sk.capture_points(by_bone)
    return rig, parts, sk


def new(name, n):
    return an.Clip(name, n, BONES, name in LOOPING)


def hunch():
    """The goblin's base posture: bent forward, head up, arms hanging long, club ready."""
    return P({"body": {"rx": 16}, "head": {"rx": -14}, "root": {"ly": -0.015},
              "arm_R": {"rx": -10, "rz": -10}, "hand_R": {"rx": 8}, "arm_L": {"rx": 4, "rz": 12}, "hand_L": {"rx": -10},
              "ear_L": {"rz": -6}, "ear_R": {"rz": 6}})


def fill(c, pose):
    for b, chs in pose.items():
        for ch, v in chs.items():
            c.add(b, ch, np.full(c.n, float(v)))


def plant_legs(c, width=0.135, fwd=(0.0, 0.0)):
    """Rigid legs: aim each leg at its foot spot; the root is lowered by the stance shortening."""
    for i in range(c.n):
        drop = 0.0
        for leg, x, f in (("leg_L", width, fwd[0]), ("leg_R", -width, fwd[1])):
            fi = f[i] if hasattr(f, "__len__") else f
            pitch = c.data["root"][i, 0]
            a = math.degrees(math.asin(np.clip(fi / LEG, -0.9, 0.9)))
            c.data[leg][i, 0] = -a - pitch
            drop = min(drop, LEG * math.cos(math.radians(a)) - LEG)
        c.data["root"][i, 4] += drop


def ear_follow(c, amount=1.0, lag=3):
    """Ears trail the head: they flop against its motion a few frames later."""
    hx = np.roll(c.ch("head", "rx") + c.ch("body", "rx"), lag)
    hz = np.roll(c.ch("head", "rz") + c.ch("body", "rz"), lag)
    up = np.roll(c.ch("root", "ly"), lag)
    if not c.loop:
        hx[:lag] = hx[lag]
        hz[:lag] = hz[lag]
        up[:lag] = up[lag]
    d_up = np.gradient(up) * an.FPS
    for ear, s in (("ear_L", 1), ("ear_R", -1)):
        c.add(ear, "rx", amount * 0.35 * (hx - hx.mean()))
        c.add(ear, "rz", amount * (s * 0.5 * (hz - hz.mean()) - s * 22.0 * np.clip(d_up, -0.6, 0.6)))


# ----------------------------------------------------------------------------- clips

def idle():
    n = 180
    c = new("Idle", n)
    t = np.arange(n) / n
    fill(c, hunch())
    breath = np.sin(2 * math.pi * 5 * t)                       # quick, shallow breaths
    c.add("body", "rx", 2.0 * breath)
    c.add("root", "ly", 0.006 * breath)
    c.add("arm_R", "rx", -2.5 * np.sin(2 * math.pi * 5 * t - 0.5))
    c.add("arm_L", "rx", -2.5 * np.sin(2 * math.pi * 5 * t - 0.5))
    # darting looks: snap to a spot, hold, snap again
    look = an.keyed(n, [(0, 0, "snap"), (24, 0, "linear"), (28, 24, "snap"), (62, 24, "linear"), (66, -18, "snap"),
                        (98, -18, "linear"), (102, 6, "snap"), (140, 6, "linear"), (148, 0, "inout"), (179, 0, "linear")])
    tilt = an.keyed(n, [(0, 0, "snap"), (28, 10, "snap"), (66, -8, "snap"), (102, 14, "snap"), (148, 0, "inout"), (179, 0, "linear")])
    c.add("head", "ry", look)
    c.add("head", "rz", tilt)
    c.add("body", "ry", 0.3 * look)
    # club taps the open left palm twice
    tap = an.keyed(n, [(0, 0, "linear"), (110, 0, "linear"), (118, -26, "out"), (122, 4, "snap"), (130, -26, "out"),
                       (134, 4, "snap"), (150, 0, "inout"), (179, 0, "linear")])
    c.add("arm_R", "rx", tap)
    c.add("hand_R", "rx", -0.4 * tap)
    c.add("arm_L", "rx", an.keyed(n, [(0, 0, "linear"), (104, 0, "linear"), (114, -34, "inout"), (150, -34, "linear"),
                                      (164, 0, "inout"), (179, 0, "linear")]))
    c.add("arm_L", "rz", an.keyed(n, [(0, 0, "linear"), (104, 0, "linear"), (114, -18, "inout"), (150, -18, "linear"),
                                      (164, 0, "inout"), (179, 0, "linear")]))
    # weight shifts foot to foot with a little hop at the end of the loop
    sway = np.sin(2 * math.pi * 2 * t)
    c.add("root", "lx", 0.012 * sway)
    c.add("root", "rz", -2.5 * sway)
    c.add("body", "rz", 3.5 * sway)
    plant_legs(c)
    ear_follow(c, 1.0, 4)
    c.add("ear_L", "rx", an.keyed(n, [(0, 0, "linear"), (40, 0, "linear"), (44, -24, "snap"), (52, 6, "out"), (60, 0, "inout"), (179, 0, "linear")]))
    return c


def gait(name, speed, n, duty, lift, lean, roll, bounce, arms, club):
    c = new(name, n)
    t = np.arange(n) / n
    fill(c, hunch())
    c.add("body", "rx", lean)
    c.add("head", "rx", -lean * 0.8)
    stance_t = duty * n / an.FPS
    travel = speed * stance_t
    slide = 0.0
    for leg, phase, x in (("leg_L", 0.0, 0.13), ("leg_R", 0.5, -0.13)):
        for i in range(n):
            u = (t[i] - phase) % 1.0
            if u < duty:
                s = travel * (0.5 - u / duty)
                slide = max(slide, max(0.0, abs(s) - LEG * 0.9))
            else:
                q = (u - duty) / (1 - duty)
                s = travel * (-0.5 + an.ease("inout", np.array(q)).item())
            c.data[leg][i, 0] = -math.degrees(math.asin(np.clip(s / LEG, -0.9, 0.9)))
    # body height: stance legs shorten the hips; flight adds a hop
    for i in range(n):
        h = []
        for leg, phase in (("leg_L", 0.0), ("leg_R", 0.5)):
            u = (t[i] - phase) % 1.0
            if u < duty:
                h.append(LEG * math.cos(math.radians(c.data[leg][i, 0])) - LEG)
        flight = not h
        c.data["root"][i, 4] += (max(h) if h else 0.0)
        if flight or bounce > 0:
            c.data["root"][i, 4] += bounce * max(0.0, math.sin(2 * math.pi * 2 * (t[i] - duty / 2 + 0.25)))
        # swing foot lift: bend the rigid leg a bit more back so the sole clears the ground
    for leg, phase in (("leg_L", 0.0), ("leg_R", 0.5)):
        u = (t - phase) % 1.0
        sw = np.where(u >= duty, np.sin(np.pi * np.clip((u - duty) / (1 - duty), 0, 1)), 0.0)
        c.add(leg, "rx", -lift * sw)          # knee-less: the leg swings forward and up
    c.add("root", "rz", roll * np.cos(2 * math.pi * (t - duty / 2)))
    c.add("body", "rz", -1.6 * roll * np.cos(2 * math.pi * (t - duty / 2 - 0.05)))
    c.add("body", "ry", -roll * 0.8 * np.cos(2 * math.pi * t))
    c.add("head", "rz", 1.2 * roll * np.cos(2 * math.pi * (t - duty / 2 - 0.1)))
    c.add("head", "rx", 3 * np.cos(2 * math.pi * 2 * (t - 0.1)))
    for arm, s, ph in (("arm_L", 1, 0.5), ("arm_R", -1, 0.0)):
        sw = np.cos(2 * math.pi * (t - ph - 0.06))
        c.add(arm, "rx", -arms * sw)
        c.add(arm, "rz", s * 4 * np.cos(2 * math.pi * 2 * t))
    c.add("arm_R", "rx", club)
    c.add("hand_R", "rx", -club * 0.4)
    ear_follow(c, 1.2, 3)
    print(f"GOBLIN_GAIT {name} speed={speed} cycle_s={n / an.FPS:.3f} travel={travel:.2f} slide_m={slide:.3f}")
    return c


def attack():
    """Impact at frame 23 (0.383 s): EnemyDefinition.attackHitDelay = 0.38."""
    n = 54
    c = new("Attack", n)
    base = hunch()
    crouch = an.merge(base, P({"root": {"ly": -0.06, "lz": 0.02}, "body": {"rx": 30, "ry": 10}, "head": {"rx": -20},
                               "arm_R": {"rx": 20, "rz": -24}, "hand_R": {"rx": 10}, "arm_L": {"rx": 10, "rz": 30}}))
    rear = P({"root": {"ly": 0.05, "lz": -0.08, "rx": -6}, "body": {"rx": -18, "ry": -14, "rz": 6}, "head": {"rx": -10, "rz": -8},
              "arm_R": {"rx": -186, "rz": -10, "ry": 10}, "hand_R": {"rx": -40}, "arm_L": {"rx": -120, "rz": 40}, "hand_L": {"rx": -30},
              "ear_L": {"rz": -26, "rx": 10}, "ear_R": {"rz": 26, "rx": 10}})
    hang = an.merge(rear, P({"root": {"ly": 0.065, "lz": -0.09, "rx": -8}, "body": {"rx": -22, "ry": -16, "rz": 7},
                             "arm_R": {"rx": -194, "rz": -10, "ry": 10}, "hand_R": {"rx": -48}}))
    smash = P({"root": {"ly": -0.08, "lz": 0.12, "rx": 8}, "body": {"rx": 48, "ry": 10, "rz": -4}, "head": {"rx": -34, "rz": 4},
               "arm_R": {"rx": -70, "rz": -8, "ry": -4}, "hand_R": {"rx": 42}, "arm_L": {"rx": 30, "rz": 36}, "hand_L": {"rx": 10},
               "ear_L": {"rz": 18, "rx": -14}, "ear_R": {"rz": -18, "rx": -14}})
    bounce = an.merge(smash, P({"root": {"ly": -0.06, "lz": 0.11, "rx": 6}, "body": {"rx": 40}, "arm_R": {"rx": -60}, "hand_R": {"rx": 26}}))
    cackle = an.merge(base, P({"body": {"rx": 6, "ry": -8}, "head": {"rx": -24, "rz": 12}, "arm_R": {"rx": -30, "rz": -18}, "hand_R": {"rx": 10}}))
    keys = [(0, base, "linear"), (6, crouch, "out"), (15, rear, "out"), (21, hang, "in"), (23, smash, "snap"),
            (28, bounce, "out"), (36, smash, "inout"), (44, cackle, "inout"), (53, base, "inout")]
    an.from_poses(c, keys, lag={"arm_R": 1, "hand_R": 2, "arm_L": 2, "head": 2, "ear_L": 3, "ear_R": 3})
    # head shake while it cackles
    c.add("head", "ry", an.keyed(n, [(0, 0, "linear"), (36, 0, "linear"), (39, 14, "snap"), (42, -12, "snap"), (45, 10, "snap"),
                                     (48, -6, "snap"), (53, 0, "inout")]))
    plant_legs(c, 0.14, (an.keyed(n, [(0, 0.02, "linear"), (15, -0.05, "out"), (23, 0.15, "snap"), (53, 0.02, "inout")]),
                         an.keyed(n, [(0, -0.02, "linear"), (15, -0.09, "out"), (23, -0.05, "snap"), (53, -0.02, "inout")])))
    ear_follow(c, 0.8, 3)
    # club tip at the impact frame
    pose = skel.fk(c.frame(23))
    Ph, Qh = pose["hand_R"]
    tip = Ph + Qh @ (np.array([0, 0.5, 0.86]) * CLUB_LEN)
    speeds = []
    for i in range(1, n):
        a = skel.fk(c.frame(i - 1))["hand_R"]
        b = skel.fk(c.frame(i))["hand_R"]
        speeds.append(np.linalg.norm((b[0] + b[1] @ (np.array([0, 0.5, 0.86]) * CLUB_LEN)) - (a[0] + a[1] @ (np.array([0, 0.5, 0.86]) * CLUB_LEN))) * an.FPS)
    print(f"GOBLIN_ATTACK impact=23 ({23 / an.FPS:.3f}s) club_tip_at_impact={tip.round(2).tolist()} fastest_frame={int(np.argmax(speeds)) + 1}")
    return c


def hit():
    """Additive (layer): frame 0 is rest."""
    n = 26
    c = new("Hit", n)
    whip = P({"root": {"lz": -0.06, "ly": 0.01, "rx": -10}, "body": {"rx": -30, "ry": 16, "rz": 8}, "head": {"rx": -30, "rz": -16, "ry": -10},
              "arm_R": {"rx": -50, "rz": -40}, "arm_L": {"rx": -60, "rz": 50}, "hand_L": {"rx": -30},
              "ear_L": {"rz": -30, "rx": 20}, "ear_R": {"rz": 30, "rx": 20}})
    wobble = P({"body": {"rx": 8, "ry": -6}, "head": {"rx": 10, "rz": 8}, "ear_L": {"rz": 14}, "ear_R": {"rz": -14},
                "arm_R": {"rx": 8}, "arm_L": {"rx": 10}})
    an.from_poses(c, [(0, P(), "linear"), (3, whip, "snap"), (12, wobble, "inout"), (25, P(), "inout")],
                  lag={"head": 1, "arm_R": 1, "arm_L": 2, "ear_L": 3, "ear_R": 3})
    return c


def death():
    n = 75
    c = new("Death", n)
    base = hunch()
    reel = an.merge(base, P({"root": {"lz": -0.08, "rx": -14, "ry": 30}, "body": {"rx": -26, "ry": 20}, "head": {"rx": -34, "rz": 20},
                             "arm_R": {"rx": -120, "rz": -50}, "arm_L": {"rx": -100, "rz": 60}, "ear_L": {"rz": -30}, "ear_R": {"rz": 30}}))
    spin = an.merge(reel, P({"root": {"ry": 120, "rx": -24, "lz": -0.14}, "body": {"rx": -20}, "head": {"rx": -20}}))
    down = P({"root": {"ry": 150, "rx": -88, "lz": -0.34, "ly": 0.0}, "body": {"rx": -6}, "head": {"rx": 16, "ry": 30},
              "arm_R": {"rx": -150, "rz": -70}, "arm_L": {"rx": -140, "rz": 80}, "leg_L": {"rx": -60}, "leg_R": {"rx": -20},
              "ear_L": {"rz": 10}, "ear_R": {"rz": -10}})
    kick = an.merge(down, P({"leg_L": {"rx": -100}, "leg_R": {"rx": -70}, "arm_R": {"rx": -170}}))
    still = an.merge(down, P({"leg_L": {"rx": -48}, "leg_R": {"rx": -12}, "arm_R": {"rx": -160, "rz": -76}, "head": {"rx": 22, "ry": 40}}))
    an.from_poses(c, [(0, base, "linear"), (8, reel, "snap"), (20, spin, "inout"), (32, down, "in"), (40, kick, "out"),
                      (48, down, "inout"), (54, kick, "out"), (64, still, "inout"), (74, still, "linear")],
                  lag={"head": 2, "arm_R": 2, "arm_L": 3, "ear_L": 4, "ear_R": 4})
    frames = list(range(20, n))
    w = [min(1.0, (i - 19) / 8.0) for i in frames]
    an.ground_contact(skel, c, frames, blend=w)
    return c


def all_clips():
    return [idle(),
            gait("Walk", speed=1.6, n=28, duty=0.56, lift=14, lean=8, roll=6, bounce=0.008, arms=18, club=-6),
            gait("Run", speed=4.2, n=20, duty=0.34, lift=22, lean=26, roll=4, bounce=0.035, arms=34, club=-60),
            attack(), hit(), death()]


def previews(rig, clips, out, only=None):
    os.makedirs(out, exist_ok=True)
    sun = av.setup_render(res=(300, 340), samples=8)
    bpy.ops.mesh.primitive_plane_add(size=8, location=(0, 0, 0))
    cams = {"side": av.camera_look("cam_side", (-3.6, -1.0, 1.0), (0, -0.1, 0.55), lens=50),
            "front": av.camera_look("cam_front", (-2.2, -3.0, 1.3), (0, 0, 0.6), lens=50)}
    av.key_from(sun, (-3.4, -4.6, 1.9))
    for c in clips:
        if only and c.name not in only:
            continue
        rig.animation_data.action = bpy.data.actions[c.name]
        for view in ("side", "front"):
            for j, f in enumerate(np.linspace(0, c.n - 1, 8).round().astype(int)):
                bpy.context.scene.frame_set(int(f))
                av.render_to(cams[view], os.path.join(out, f"G{c.name}_{view}_{j}_{f:03d}.png"))
    rig.animation_data.action = None


def main():
    global skel
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    rig, parts, skel = build_model()
    bpy.context.scene.render.fps = an.FPS
    clips = all_clips()
    for c in clips:
        an.write_action(rig, c)
    an.apply_frame(rig, {})
    print(f"AD_GOBLIN_ANIM bones={len(BONES)} parts={len(parts)} clips={[c.name for c in clips]}")
    if "--fbx" in args:
        av.export_fbx_rigged(args["--fbx"], [rig] + parts)
    if "--previews" in args:
        previews(rig, clips, args["--previews"], set(args["--only"].split(",")) if "--only" in args else None)


if __name__ == "__main__":
    main()

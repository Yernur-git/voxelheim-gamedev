"""Animation & Combat Polish - hero: extended rig and the new clip set.

The model is the Art Direction v2 hero (artdir_hero2.build(), unchanged look). Its rigid parts are
split further so the body can bend like a person instead of a hinged doll:
  legs -> thigh (Leg.*), shin (Shin.*), boot (Foot.*); arms -> upper arm (Arm.*), forearm with the
  shield (Forearm.*), glove (Hand.*); cape -> Cape1 (collar) and Cape2 (hem, swung at runtime).
Joints split along a ball around the pivot (the child part keeps a rounded cap), so knees and elbows
bend without opening gaps. Bone names of the game rig are kept (Hips, Spine, Head, Arm.L/R, Hand.R,
Leg.L/R): the weapon socket still lives under Hand.R and every game script that looks bones up by
name keeps working.

Clips (60 fps, baked, see artdir_anim): Idle, Walk, Run, Sprint, Air_Rise, Air_Apex, Air_Fall, Land,
Dodge, Hit (additive layer), Death, Sword_A/B/C (C = combo finisher), Axe_A/B, Staff_A/B (old melee staff, unused
since the final polish), Staff_Cast_A/B (staff magic: bolt / wave), Cast_Fireball, Cast_Heal.
Impact frames match the hit windows in Unity (ArtDirection/Data/AD_MeleeTiming.asset) and the
spell release delays (Spell_Fireball 0.25 s, Spell_Heal 0.3 s).

Run: blender -b --factory-startup --python Tools/Blender/artdir_hero_anim.py -- \
       --fbx Assets/_Project/ArtDirection/Models/Rigged/AD_HeroAnim.fbx \
       [--previews Art/Review/AnimationPolish/blender] [--only Sword_A,Run] [--blend path]
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import artdir_anim as an  # noqa: E402
import artdir_hero2 as h2  # noqa: E402
import artdir_rig as ar  # noqa: E402
import artdir_voxel as av  # noqa: E402
import artdir_weapons as aw  # noqa: E402

V = h2.V
SHIN_L, SHIN_R, FOOT_L, FOOT_R, FORE_L, FORE_R, HAND_L, HAND_R, CAPE1, CAPE2 = range(8, 18)

PART_BONE = dict(h2.PART_BONE)
PART_BONE.update({SHIN_L: "Shin.L", SHIN_R: "Shin.R", FOOT_L: "Foot.L", FOOT_R: "Foot.R",
                  FORE_L: "Forearm.L", FORE_R: "Forearm.R", HAND_L: "Hand.L", HAND_R: "Hand.R",
                  CAPE1: "Cape1", CAPE2: "Cape2"})
PART_NAME = dict(h2.PART_NAME)
PART_NAME.update({SHIN_L: "shin_l", SHIN_R: "shin_r", FOOT_L: "foot_l", FOOT_R: "foot_r",
                  FORE_L: "forearm_l", FORE_R: "forearm_r", HAND_L: "hand_l", HAND_R: "hand_r",
                  CAPE1: "cape_top", CAPE2: "cape_hem"})

PARENTS = {
    "Hips": None, "Spine": "Hips", "Head": "Spine",
    "Arm.L": "Spine", "Forearm.L": "Arm.L", "Hand.L": "Forearm.L",
    "Arm.R": "Spine", "Forearm.R": "Arm.R", "Hand.R": "Forearm.R",
    "Leg.L": "Hips", "Shin.L": "Leg.L", "Foot.L": "Shin.L",
    "Leg.R": "Hips", "Shin.R": "Leg.R", "Foot.R": "Shin.R",
    "Cape1": "Spine", "Cape2": "Cape1",
}
KNEE_Z, ANKLE_Z, ELBOW = 8.4, 3.8, (7.4, 0.6, 15.6)
PIVOTS = {
    "Hips": (0.0, 0.0, h2.HIP_Z), "Spine": (0.0, 0.0, 15.0), "Head": (0.0, 0.0, 22.2),
    "Arm.L": (6.4, 0.0, 20.0), "Forearm.L": ELBOW, "Hand.L": (7.8, -1.1, 11.2),
    "Arm.R": (-6.4, 0.0, 20.0), "Forearm.R": (-ELBOW[0], ELBOW[1], ELBOW[2]), "Hand.R": tuple(h2.HAND_R),
    "Leg.L": (2.5, 0.0, h2.HIP_Z), "Shin.L": (2.5, 0.0, KNEE_Z), "Foot.L": (2.5, 0.0, ANKLE_Z),
    "Leg.R": (-2.5, 0.0, h2.HIP_Z), "Shin.R": (-2.5, 0.0, KNEE_Z), "Foot.R": (-2.5, 0.0, ANKLE_Z),
    "Cape1": (0.0, 4.4, 20.6), "Cape2": (0.0, 5.2, 15.0),
}
NAMES = {"hips": "Hips", "spine": "Spine", "head": "Head", "arm_l": "Arm.L", "arm_r": "Arm.R",
         "fore_l": "Forearm.L", "fore_r": "Forearm.R", "leg_l": "Leg.L", "leg_r": "Leg.R",
         "shin_l": "Shin.L", "shin_r": "Shin.R", "foot_l": "Foot.L", "foot_r": "Foot.R"}
BONES = list(PARENTS)
TOE_LEN, HEEL_LEN = 3.5 * V, 2.5 * V
WEAPON_LEN = {"sword": 19 * aw.V, "axe": 17 * aw.V, "staff": 23 * aw.V}
LOOPING = ("Idle", "Walk", "Run", "Sprint", "Air_Rise", "Air_Apex", "Air_Fall")


# ----------------------------------------------------------------------------- model split

def relabel(g, src, dst, fn):
    idx = np.argwhere(g.occ & (g.lab == src))
    if len(idx) == 0:
        return 0
    c = idx + g.lo + 0.5
    m = np.asarray(fn(c[:, 0], c[:, 1], c[:, 2]), bool)
    sel = idx[m]
    g.lab[tuple(sel.T)] = dst
    return int(m.sum())


def ball(c, r):
    return lambda x, y, z: (x - c[0]) ** 2 + (y - c[1]) ** 2 + (z - c[2]) ** 2 <= r * r


def split(g):
    for s, leg, shin, foot in ((1, h2.LEG_L, SHIN_L, FOOT_L), (-1, h2.LEG_R, SHIN_R, FOOT_R)):
        x = 2.5 * s
        relabel(g, leg, shin, lambda X, Y, Z: (Z < KNEE_Z) | ball((x, 0.0, KNEE_Z), 2.05)(X, Y, Z)
                | ((X - x) ** 2 / 1.6 ** 2 + (Y + 1.6) ** 2 / 1.2 ** 2 + (Z - 8.2) ** 2 / 1.5 ** 2 <= 1))   # knee cop
        relabel(g, shin, foot, lambda X, Y, Z: (Z < ANKLE_Z) | ball((x, 0.0, ANKLE_Z), 1.7)(X, Y, Z))
    shield = av.m_local(np.array((10.3, -0.6, 13.4)), (0, 90, -42),
                        lambda lx, ly, lz: (np.sqrt(lx * lx + ly * ly) <= 6.0) & (np.abs(lz) <= 0.8), (6.0, 6.0, 0.8))[0]
    boss = ball((10.3 + 0.9 * math.cos(math.radians(-42)), -0.6 + 0.9 * math.sin(math.radians(-42)), 13.4), 1.6)
    for s, arm, fore, hand in ((1, h2.ARM_L, FORE_L, HAND_L), (-1, h2.ARM_R, FORE_R, HAND_R)):
        el = (ELBOW[0] * s, ELBOW[1], ELBOW[2])
        relabel(g, arm, fore, lambda X, Y, Z: (Z < el[2] - 0.2) | ball(el, 1.75)(X, Y, Z))
        if s > 0:
            relabel(g, arm, fore, lambda X, Y, Z: shield(X, Y, Z) | boss(X, Y, Z))
        glove = lambda X, Y, Z, s=s: (np.abs(X - 7.8 * s) <= 1.5) & (np.abs(Y + 1.1) <= 1.5) & (np.abs(Z - 11.2) <= 1.5)
        relabel(g, fore, hand, glove if s < 0 else (lambda X, Y, Z: glove(X, Y, Z) & ~(shield(X, Y, Z) | boss(X, Y, Z))))
    relabel(g, h2.TORSO, CAPE1, lambda X, Y, Z: (Y > 4.15) & (Z < 20.2))
    relabel(g, CAPE1, CAPE2, lambda X, Y, Z: Z < 15.0)


def build_model():
    g = h2.build()
    split(g)
    rig = ar.build_armature("HeroRig", PARENTS, {k: tuple(np.array(v) * V) for k, v in PIVOTS.items()})
    labels = sorted(set(np.unique(g.lab[g.occ]).tolist()))
    parts, by_bone = [], {}
    for label in labels:
        obj = av.to_object(av.part_grid(g, label), f"AD_Hero_{PART_NAME[label]}", ao_occ=g.occ)
        ar.parent_to_bone(obj, rig, PART_BONE[label])
        parts.append(obj)
        by_bone.setdefault(PART_BONE[label], []).append(obj)
    skel = an.Skeleton(PARENTS, {k: np.array(v) * V for k, v in PIVOTS.items()})
    skel.capture_points(by_bone)
    return rig, parts, skel, g


# ----------------------------------------------------------------------------- poses

P = an.Pose


def arms_ready(weapon="sword"):
    """Relaxed arms: elbows a little bent, the weapon held low and forward."""
    hand = {"sword": 52, "axe": 62, "staff": 18}[weapon]
    return P({"Arm.L": {"rx": -4, "rz": 9, "ry": -6}, "Forearm.L": {"rx": -16},
              "Arm.R": {"rx": -6, "rz": -8, "ry": 6}, "Forearm.R": {"rx": -24}, "Hand.R": {"rx": hand}})


def new(name, n, loop=False):
    return an.Clip(name, n, BONES, loop)


def feet(clip, width=0.125, frames=None, fwd=(0.0, 0.0), pitch=(0.0, 0.0), lift=(0.0, 0.0)):
    return an.stand_feet(clip_skel, clip, NAMES, width, frames, fwd, pitch, lift)


clip_skel = None


# ----------------------------------------------------------------------------- locomotion

def idle():
    n = 240
    c = new("Idle", n, loop=True)
    t = np.arange(n) / n
    breath = np.sin(2 * math.pi * (2 * t))                 # 2 breaths in 4 s
    sway = np.sin(2 * math.pi * t)                         # weight shift once per loop
    c.set("Hips", "ly", -0.014 + 0.003 * breath)
    c.set("Hips", "lx", 0.012 * sway)
    c.set("Hips", "rz", -1.6 * sway)
    c.set("Hips", "rx", 2.0 + 0.4 * breath)
    c.set("Spine", "rx", -0.6 - 1.4 * breath)
    c.set("Spine", "rz", 1.2 * np.sin(2 * math.pi * (t - 0.06)))
    c.set("Spine", "ry", 2.5 * np.sin(2 * math.pi * (t + 0.1)))
    look = an.keyed(n, [(0, 0, "inout"), (50, 0, "inout"), (78, 11, "inout"), (112, 11, "inout"),
                        (140, -7, "inout"), (176, -7, "inout"), (210, 0, "inout"), (239, 0, "inout")])
    nod = an.keyed(n, [(0, 0, "inout"), (78, -3, "inout"), (112, -3, "inout"), (140, 2, "inout"), (210, 0, "inout")])
    c.set("Head", "ry", look)
    c.set("Head", "rx", -1.0 + nod + 1.0 * np.sin(2 * math.pi * (2 * t - 0.12)))
    c.set("Head", "rz", 1.4 * sway)
    ready = arms_ready()
    for b, chs in ready.items():
        for ch, v in chs.items():
            c.set(b, ch, np.full(n, float(v)))
    for s, arm, fore in ((1, "Arm.L", "Forearm.L"), (-1, "Arm.R", "Forearm.R")):
        c.add(arm, "rz", s * 1.6 * np.sin(2 * math.pi * (2 * t - 0.15)))
        c.add(arm, "rx", 1.5 * np.sin(2 * math.pi * (t + 0.2 * s)))
        c.add(fore, "rx", -2.0 * np.sin(2 * math.pi * (2 * t - 0.2)))
        c.set(arm, "ly", 0.004 * (0.5 + 0.5 * breath))
    c.add("Hand.R", "rx", 3.0 * np.sin(2 * math.pi * (t - 0.3)))
    feet(c, 0.13, fwd=(0.035, -0.02), pitch=(0.0, 0.0))
    return c


GAIT = {
    # speed m/s, frames per cycle, stance fraction ...
    "Walk": dict(speed=1.25, n=40, duty=0.62, lift=0.055, width=0.115, bob=0.012, runner=False, hip_drop=0.03,
                 lean=4, hip_tilt=3, pelvis_twist=6, roll=3, arm=(20, 16), elbow=(14, 30), arm_out=8,
                 heel=-14, toe=26, lift_peak=0.45, arm_lag=0.05, tilt_wobble=1.0),
    "Run": dict(speed=4.5, n=30, duty=0.30, lift=0.15, width=0.095, bob=0.024, runner=True, hip_drop=0.06,
                lean=11, hip_tilt=7, pelvis_twist=10, roll=4, arm=(44, 30), elbow=(62, 92), arm_out=12,
                heel=-4, toe=34, lift_peak=0.38, arm_lag=0.06, tilt_wobble=2.0, fwd_bias=0.03),
    "Sprint": dict(speed=7.0, n=24, duty=0.26, lift=0.2, width=0.085, bob=0.03, runner=True, hip_drop=0.075,
                   lean=19, hip_tilt=10, pelvis_twist=12, roll=4, arm=(58, 42), elbow=(72, 100), arm_out=13,
                   heel=-2, toe=40, lift_peak=0.36, arm_lag=0.06, tilt_wobble=2.4, fwd_bias=0.05),
}


def locomotion(name):
    p = dict(GAIT[name])
    n = p.pop("n")
    c = new(name, n, loop=True)
    p.update(names=NAMES, toe_len=TOE_LEN, heel_len=HEEL_LEN)
    slide = an.gait(clip_skel, c, p)
    t = np.arange(n) / n
    # the blade trails: its world pitch stays near a target whatever the elbow does
    target = {"Walk": 34, "Run": 42, "Sprint": 56}[name]
    hold_pitch(c, target + 7 * np.cos(2 * math.pi * (t - 0.12)))
    c.add("Arm.L", "rz", 4.0)          # shield clears the thigh
    print(f"GAIT {name} speed={p['speed']} cycle_s={n / an.FPS:.3f} stride_m={p['speed'] * n / an.FPS:.2f} worst_ankle_miss_m={slide:.4f}")
    return c


def hold_pitch(c, target):
    """Hand.R rx so that the weapon's world pitch (deg, > 0 pointing down) follows `target`."""
    chain = c.ch("Hips", "rx") + c.ch("Spine", "rx") + c.ch("Arm.R", "rx") + c.ch("Forearm.R", "rx")
    c.set("Hand.R", "rx", target - chain)


def air(name, pose, n=40):
    c = new(name, n, loop=True)
    keys = [(0, pose, "inout"), (n // 2, an.merge(pose, wobble(pose)), "inout"), (n - 1, pose, "inout")]
    an.from_poses(c, keys)
    return c


def wobble(pose):
    out = P()
    for b, chs in pose.items():
        out[b] = {ch: v * 1.06 if ch.startswith("r") else v for ch, v in chs.items()}
    return out


AIR_RISE = P({"Hips": {"rx": -4, "ly": 0.02}, "Spine": {"rx": -6}, "Head": {"rx": -6},
              "Leg.L": {"rx": -62}, "Shin.L": {"rx": 88}, "Foot.L": {"rx": 22},
              "Leg.R": {"rx": 18}, "Shin.R": {"rx": 52}, "Foot.R": {"rx": 30},
              "Arm.L": {"rx": -118, "rz": 28}, "Forearm.L": {"rx": -36},
              "Arm.R": {"rx": -96, "rz": -32}, "Forearm.R": {"rx": -50}, "Hand.R": {"rx": 30}})
AIR_APEX = P({"Hips": {"rx": 4, "ly": 0.04}, "Spine": {"rx": 4}, "Head": {"rx": -2},
              "Leg.L": {"rx": -52}, "Shin.L": {"rx": 96}, "Foot.L": {"rx": 26},
              "Leg.R": {"rx": -24}, "Shin.R": {"rx": 84}, "Foot.R": {"rx": 24},
              "Arm.L": {"rx": -62, "rz": 58}, "Forearm.L": {"rx": -30},
              "Arm.R": {"rx": -56, "rz": -56}, "Forearm.R": {"rx": -40}, "Hand.R": {"rx": 40}})
AIR_FALL = P({"Hips": {"rx": 6, "ly": 0.0}, "Spine": {"rx": 8}, "Head": {"rx": -10},
              "Leg.L": {"rx": -26}, "Shin.L": {"rx": 34}, "Foot.L": {"rx": -6},
              "Leg.R": {"rx": 8}, "Shin.R": {"rx": 26}, "Foot.R": {"rx": 4},
              "Arm.L": {"rx": -104, "rz": 46}, "Forearm.L": {"rx": -22},
              "Arm.R": {"rx": -98, "rz": -46}, "Forearm.R": {"rx": -26}, "Hand.R": {"rx": 26}})


def land():
    n = 21
    c = new("Land", n)
    ready = arms_ready()
    squash = P({"Hips": {"ly": -0.11, "rx": 10}, "Spine": {"rx": 18}, "Head": {"rx": -12},
                "Arm.L": {"rx": -30, "rz": 30}, "Forearm.L": {"rx": -34}, "Arm.R": {"rx": -26, "rz": -30},
                "Forearm.R": {"rx": -36}, "Hand.R": {"rx": 40}})
    rebound = P({"Hips": {"ly": -0.035, "rx": 4}, "Spine": {"rx": 5}, "Head": {"rx": -3},
                 "Arm.L": {"rx": -8, "rz": 14}, "Forearm.L": {"rx": -20}, "Arm.R": {"rx": -8, "rz": -12},
                 "Forearm.R": {"rx": -26}, "Hand.R": {"rx": 50}})
    end = an.merge(P({"Hips": {"ly": -0.014, "rx": 2}}), ready)
    an.from_poses(c, [(0, an.merge(AIR_FALL, P({"Hips": {"ly": -0.02}})), "linear"), (3, squash, "out"),
                      (10, rebound, "inout"), (20, end, "inout")], lag={"Arm.L": 1, "Arm.R": 1, "Head": 1})
    feet(c, 0.13, fwd=(0.06, -0.03))
    return c


def dodge():
    """Forward roll, 0.45 s (DodgeSettings.duration): tuck, one full turn, come up running."""
    n = 27
    c = new("Dodge", n)
    tuck = P({"Spine": {"rx": 58}, "Head": {"rx": 34}, "Leg.L": {"rx": -118}, "Shin.L": {"rx": 140}, "Foot.L": {"rx": 20},
              "Leg.R": {"rx": -104}, "Shin.R": {"rx": 138}, "Foot.R": {"rx": 24},
              "Arm.L": {"rx": -58, "rz": 12}, "Forearm.L": {"rx": -110}, "Arm.R": {"rx": -64, "rz": -14},
              "Forearm.R": {"rx": -100}, "Hand.R": {"rx": 96}})
    dive = P({"Hips": {"rx": 26}, "Spine": {"rx": 34}, "Head": {"rx": 10}, "Leg.L": {"rx": -40}, "Shin.L": {"rx": 60},
              "Leg.R": {"rx": 30}, "Shin.R": {"rx": 40}, "Foot.R": {"rx": 20},
              "Arm.L": {"rx": -70, "rz": 18}, "Forearm.L": {"rx": -50}, "Arm.R": {"rx": -70, "rz": -18},
              "Forearm.R": {"rx": -60}, "Hand.R": {"rx": 70}})
    up = P({"Hips": {"rx": 22}, "Spine": {"rx": 22}, "Head": {"rx": -14}, "Leg.L": {"rx": -64}, "Shin.L": {"rx": 104},
            "Foot.L": {"rx": -18}, "Leg.R": {"rx": 22}, "Shin.R": {"rx": 74}, "Foot.R": {"rx": 30},
            "Arm.L": {"rx": -40, "rz": 30}, "Forearm.L": {"rx": -50}, "Arm.R": {"rx": -24, "rz": -30},
            "Forearm.R": {"rx": -60}, "Hand.R": {"rx": 70}})
    run0 = an.merge(arms_ready(), P({"Hips": {"rx": 7}, "Spine": {"rx": 10}, "Head": {"rx": -10}}))
    an.from_poses(c, [(0, run0, "linear"), (4, dive, "out"), (8, tuck, "inout"), (17, tuck, "linear"),
                      (21, up, "out"), (26, run0, "inout")], lag={"Head": 1, "Arm.L": 1, "Arm.R": 1})
    # the turn itself: hips rotate a full revolution about the lateral axis (forward roll)
    spin = an.keyed(n, [(0, 0, "linear"), (4, 26, "out"), (8, 120, "in"), (17, 330, "linear"), (21, 360 + 22, "out"),
                        (26, 360 + 7, "inout")])
    c.set("Hips", "rx", spin)
    # keep the body on the floor: hips height follows the lowest voxel while rolling
    frames = list(range(3, 24))
    w = [min(1.0, (i - 2) / 3.0, (24 - i) / 3.0) for i in frames]
    an.ground_contact(clip_skel, c, frames, floor=0.0, blend=w)
    return c


def hit():
    """Additive flinch (layer in Unity): frame 0 is the rest pose."""
    n = 22
    c = new("Hit", n)
    recoil = P({"Hips": {"ly": -0.03, "lz": -0.03, "ry": 6}, "Spine": {"rx": -16, "ry": -8, "rz": 5}, "Head": {"rx": -18, "rz": -6},
                "Arm.L": {"rz": 18, "rx": 10}, "Forearm.L": {"rx": -18}, "Arm.R": {"rz": -20, "rx": 14}, "Forearm.R": {"rx": -10}})
    back = P({"Spine": {"rx": 3}, "Head": {"rx": 4}})
    an.from_poses(c, [(0, P(), "linear"), (3, recoil, "snap"), (11, back, "inout"), (21, P(), "inout")],
                  lag={"Head": 1, "Arm.L": 2, "Arm.R": 2})
    return c


def death():
    n = 84
    c = new("Death", n)
    ready = arms_ready()
    stagger = P({"Hips": {"rx": -6, "ly": -0.02, "lz": -0.06}, "Spine": {"rx": -18, "ry": 10}, "Head": {"rx": -26, "rz": 8},
                 "Arm.L": {"rx": 16, "rz": 36}, "Forearm.L": {"rx": -24}, "Arm.R": {"rx": 22, "rz": -40}, "Forearm.R": {"rx": -16},
                 "Hand.R": {"rx": 70}})
    knees = P({"Hips": {"rx": 12, "ly": -0.3, "lz": 0.02}, "Spine": {"rx": 24, "ry": -6}, "Head": {"rx": 22},
               "Leg.L": {"rx": -84}, "Shin.L": {"rx": 160}, "Foot.L": {"rx": 60}, "Leg.R": {"rx": -70}, "Shin.R": {"rx": 154},
               "Foot.R": {"rx": 70}, "Arm.L": {"rx": -14, "rz": 14}, "Forearm.L": {"rx": -30}, "Arm.R": {"rx": -10, "rz": -18},
               "Forearm.R": {"rx": -28}, "Hand.R": {"rx": 90}})
    fall = P({"Hips": {"rx": 84, "ry": 14, "ly": -0.42, "lz": 0.32}, "Spine": {"rx": 6, "ry": 8}, "Head": {"rx": -24, "ry": 30},
              "Leg.L": {"rx": -6}, "Shin.L": {"rx": 22}, "Foot.L": {"rx": 40}, "Leg.R": {"rx": -22, "rz": -8}, "Shin.R": {"rx": 52},
              "Foot.R": {"rx": 40}, "Arm.L": {"rx": -150, "rz": 30}, "Forearm.L": {"rx": -24}, "Arm.R": {"rx": -60, "rz": -60},
              "Forearm.R": {"rx": -40}, "Hand.R": {"rx": 40}})
    settle = an.merge(fall, P({"Hips": {"rx": 88, "ry": 14, "ly": -0.44, "lz": 0.34}, "Head": {"rx": -18, "ry": 34}}))
    an.from_poses(c, [(0, ready, "linear"), (10, stagger, "snap"), (26, knees, "in"), (34, knees, "linear"),
                      (48, fall, "in"), (54, an.merge(fall, P({"Hips": {"rx": 80}})), "out"), (64, settle, "inout"),
                      (83, settle, "linear")], lag={"Head": 2, "Arm.L": 3, "Arm.R": 2})
    frames = list(range(22, n))
    w = [min(1.0, (i - 21) / 8.0) for i in frames]
    an.ground_contact(clip_skel, c, frames, blend=w)
    return c


# ----------------------------------------------------------------------------- attacks

def stance(front=0.11, back=-0.09, width=0.15):
    return dict(width=width, fwd=(front, back))


def attack(name, n, keys, lag, step, impact, weapon):
    c = new(name, n)
    an.from_poses(c, keys, lag=lag)
    fwd_l = an.keyed(n, step[0])
    fwd_r = an.keyed(n, step[1])
    lift_l = an.keyed(n, step[2]) if len(step) > 2 else 0.0
    lift_r = an.keyed(n, step[3]) if len(step) > 3 else 0.0
    feet(c, 0.13, fwd=(fwd_l, fwd_r), lift=(lift_l, lift_r))
    report_tip(c, weapon, impact)
    return c


def report_tip(c, weapon, impact):
    """Frame where the weapon tip moves fastest (should be the impact frame)."""
    L = WEAPON_LEN[weapon]
    tips = []
    for i in range(c.n):
        pose = clip_skel.fk(c.frame(i))
        Ph, Qh = pose["Hand.R"]
        tips.append(Ph + Qh @ np.array([0.0, 0.0, L]))
    tips = np.array(tips)
    sp = np.linalg.norm(np.diff(tips, axis=0), axis=1) * an.FPS
    fastest = int(np.argmax(sp)) + 1
    ahead = [i for i in range(1, c.n) if -tips[i][1] > 0.45]
    front = min(ahead, key=lambda i: abs(tips[i][0]) + 0.02 * abs(i - impact)) if ahead else -1
    print(f"ATTACK {c.name} length_s={c.n / an.FPS:.3f} impact_frame={impact} ({impact / an.FPS:.3f}s) "
          f"fastest_tip_frame={fastest} front_cross_frame={front} tip_speed_max={sp.max():.1f}m/s "
          f"tip_at_impact={tips[impact].round(2).tolist()}")


def sword_a():
    ready = arms_ready("sword")
    wind = P({"Hips": {"ry": -14, "lz": -0.03, "ly": -0.03, "rx": 2}, "Spine": {"ry": -38, "rx": -6, "rz": -4},
              "Head": {"ry": 28, "rx": -4},
              "Arm.R": {"rx": -128, "rz": -42, "ry": 20}, "Forearm.R": {"rx": -58}, "Hand.R": {"rx": -12, "ry": -10},
              "Arm.L": {"rx": -54, "rz": 22}, "Forearm.L": {"rx": -48}})
    strike = P({"Hips": {"ry": 14, "lz": 0.06, "ly": -0.06, "rx": 6}, "Spine": {"ry": 30, "rx": 16, "rz": 6},
                "Head": {"ry": -18, "rx": -10},
                "Arm.R": {"rx": -62, "rz": 18, "ry": -10}, "Forearm.R": {"rx": -12}, "Hand.R": {"rx": 22, "ry": 8},
                "Arm.L": {"rx": 16, "rz": 26}, "Forearm.L": {"rx": -30}})
    follow = P({"Hips": {"ry": 20, "lz": 0.07, "ly": -0.07, "rx": 7}, "Spine": {"ry": 42, "rx": 20, "rz": 8},
                "Head": {"ry": -24, "rx": -10},
                "Arm.R": {"rx": -34, "rz": 42, "ry": -16}, "Forearm.R": {"rx": -18}, "Hand.R": {"rx": 46, "ry": 10},
                "Arm.L": {"rx": 26, "rz": 30}, "Forearm.L": {"rx": -36}})
    keys = [(0, ready, "linear"), (7, wind, "out"), (10, strike, "snap"), (16, follow, "out"), (30, ready, "inout")]
    step = ([(0, 0.035, "linear"), (7, 0.0, "out"), (10, 0.16, "snap"), (30, 0.035, "inout")],
            [(0, -0.02, "linear"), (7, -0.05, "out"), (10, -0.1, "snap"), (30, -0.02, "inout")])
    return attack("Sword_A", 30, keys, {"Arm.R": 1, "Forearm.R": 1, "Hand.R": 2, "Head": 1, "Arm.L": 1}, step, 10, "sword")


def sword_b():
    ready = arms_ready("sword")
    wind = P({"Hips": {"ry": 16, "lz": -0.02, "ly": -0.04, "rx": 3}, "Spine": {"ry": 34, "rx": 10, "rz": 4},
              "Head": {"ry": -22, "rx": -6},
              "Arm.R": {"rx": -48, "rz": 44, "ry": -24}, "Forearm.R": {"rx": -72}, "Hand.R": {"rx": 70, "ry": 30},
              "Arm.L": {"rx": -14, "rz": 34}, "Forearm.L": {"rx": -50}})
    strike = P({"Hips": {"ry": -14, "lz": 0.05, "ly": -0.05, "rx": 4}, "Spine": {"ry": -30, "rx": 2, "rz": -6},
                "Head": {"ry": 16, "rx": -8},
                "Arm.R": {"rx": -104, "rz": -46, "ry": 18}, "Forearm.R": {"rx": -10}, "Hand.R": {"rx": -6, "ry": -14},
                "Arm.L": {"rx": -46, "rz": 18}, "Forearm.L": {"rx": -40}})
    follow = P({"Hips": {"ry": -20, "lz": 0.05, "ly": -0.04, "rx": 2}, "Spine": {"ry": -40, "rx": -4, "rz": -8},
                "Head": {"ry": 22, "rx": -6},
                "Arm.R": {"rx": -132, "rz": -60, "ry": 22}, "Forearm.R": {"rx": -20}, "Hand.R": {"rx": -24, "ry": -16},
                "Arm.L": {"rx": -50, "rz": 14}, "Forearm.L": {"rx": -44}})
    keys = [(0, ready, "linear"), (7, wind, "out"), (10, strike, "snap"), (16, follow, "out"), (30, ready, "inout")]
    step = ([(0, 0.035, "linear"), (7, 0.02, "out"), (10, 0.15, "snap"), (30, 0.035, "inout")],
            [(0, -0.02, "linear"), (7, -0.06, "out"), (10, -0.09, "snap"), (30, -0.02, "inout")])
    return attack("Sword_B", 30, keys, {"Arm.R": 1, "Forearm.R": 1, "Hand.R": 2, "Head": 1, "Arm.L": 1}, step, 10, "sword")


def axe_a():
    """Overhead chop: long wind-up with a creep at the top, a heavy fall, the body drops with it."""
    ready = arms_ready("axe")
    lift = P({"Hips": {"lz": -0.05, "ly": 0.0, "rx": -4}, "Spine": {"rx": -16, "ry": -10}, "Head": {"rx": -12, "ry": 6},
              "Arm.R": {"rx": -160, "rz": -14, "ry": 10}, "Forearm.R": {"rx": -66}, "Hand.R": {"rx": -36},
              "Arm.L": {"rx": -132, "rz": 26}, "Forearm.L": {"rx": -60}})
    top = an.merge(lift, P({"Hips": {"lz": -0.06, "ly": 0.012, "rx": -6}, "Spine": {"rx": -20, "ry": -12},
                            "Arm.R": {"rx": -168, "rz": -14, "ry": 10}, "Forearm.R": {"rx": -74}, "Hand.R": {"rx": -44}}))
    chop = P({"Hips": {"lz": 0.08, "ly": -0.12, "rx": 12}, "Spine": {"rx": 30, "ry": 6}, "Head": {"rx": -18},
              "Arm.R": {"rx": -96, "rz": -6, "ry": 0}, "Forearm.R": {"rx": -8}, "Hand.R": {"rx": 84},
              "Arm.L": {"rx": 24, "rz": 30}, "Forearm.L": {"rx": -28}})
    follow = P({"Hips": {"lz": 0.09, "ly": -0.14, "rx": 14}, "Spine": {"rx": 38, "ry": 8}, "Head": {"rx": -20},
                "Arm.R": {"rx": -66, "rz": -4}, "Forearm.R": {"rx": -10}, "Hand.R": {"rx": 74},
                "Arm.L": {"rx": 32, "rz": 32}, "Forearm.L": {"rx": -30}})
    keys = [(0, ready, "linear"), (13, lift, "out"), (17, top, "in"), (19, chop, "snap"), (28, follow, "out"),
            (48, ready, "inout")]
    step = ([(0, 0.035, "linear"), (13, -0.02, "out"), (17, -0.03, "in"), (19, 0.18, "snap"), (48, 0.035, "inout")],
            [(0, -0.02, "linear"), (13, -0.04, "out"), (19, -0.12, "snap"), (48, -0.02, "inout")])
    return attack("Axe_A", 48, keys, {"Arm.R": 1, "Forearm.R": 2, "Hand.R": 2, "Head": 2, "Arm.L": 1, "Spine": 0}, step, 19, "axe")


def axe_b():
    """Horizontal cleave: the whole body coils to the right and unwinds."""
    ready = arms_ready("axe")
    coil = P({"Hips": {"ry": -26, "lz": -0.03, "ly": -0.05, "rx": 4}, "Spine": {"ry": -58, "rx": 4, "rz": -8}, "Head": {"ry": 44, "rx": -6},
              "Arm.R": {"rx": -82, "rz": -82, "ry": 30}, "Forearm.R": {"rx": -54}, "Hand.R": {"rx": 4, "ry": -26},
              "Arm.L": {"rx": -64, "rz": 4}, "Forearm.L": {"rx": -60}})
    coil2 = an.merge(coil, P({"Spine": {"ry": -64, "rx": 4, "rz": -9}, "Hips": {"ry": -28, "lz": -0.035, "ly": -0.055, "rx": 4}}))
    sweep = P({"Hips": {"ry": 20, "lz": 0.06, "ly": -0.08, "rx": 6}, "Spine": {"ry": 44, "rx": 10, "rz": 6}, "Head": {"ry": -20, "rx": -8},
               "Arm.R": {"rx": -84, "rz": 30, "ry": -20}, "Forearm.R": {"rx": -6}, "Hand.R": {"rx": 8, "ry": 18},
               "Arm.L": {"rx": 12, "rz": 40}, "Forearm.L": {"rx": -24}})
    follow = P({"Hips": {"ry": 28, "lz": 0.07, "ly": -0.09, "rx": 6}, "Spine": {"ry": 66, "rx": 14, "rz": 8}, "Head": {"ry": -30, "rx": -8},
                "Arm.R": {"rx": -66, "rz": 62, "ry": -30}, "Forearm.R": {"rx": -24}, "Hand.R": {"rx": 30, "ry": 24},
                "Arm.L": {"rx": 26, "rz": 44}, "Forearm.L": {"rx": -26}})
    keys = [(0, ready, "linear"), (13, coil, "out"), (16, coil2, "in"), (18, sweep, "snap"), (28, follow, "out"), (48, ready, "inout")]
    step = ([(0, 0.035, "linear"), (13, 0.0, "out"), (18, 0.17, "snap"), (48, 0.035, "inout")],
            [(0, -0.02, "linear"), (13, -0.06, "out"), (18, -0.1, "snap"), (48, -0.02, "inout")])
    return attack("Axe_B", 48, keys, {"Arm.R": 1, "Forearm.R": 2, "Hand.R": 2, "Head": 2, "Arm.L": 1}, step, 18, "axe")


def staff_a():
    """Two-handed lunge thrust with the staff end."""
    ready = arms_ready("staff")
    draw = P({"Hips": {"ry": -18, "lz": -0.04, "ly": -0.05, "rx": 2}, "Spine": {"ry": -26, "rx": -2}, "Head": {"ry": 20, "rx": -4},
              "Arm.R": {"rx": 22, "rz": -16, "ry": 10}, "Forearm.R": {"rx": -104}, "Hand.R": {"rx": 84, "ry": 6},
              "Arm.L": {"rx": -70, "rz": -14}, "Forearm.L": {"rx": -40}})
    thrust = P({"Hips": {"ry": 10, "lz": 0.09, "ly": -0.08, "rx": 8}, "Spine": {"ry": 14, "rx": 14}, "Head": {"ry": -8, "rx": -14},
                "Arm.R": {"rx": -78, "rz": 6, "ry": -4}, "Forearm.R": {"rx": -8}, "Hand.R": {"rx": 70, "ry": -4},
                "Arm.L": {"rx": -36, "rz": 8}, "Forearm.L": {"rx": -20}})
    over = an.merge(thrust, P({"Hips": {"ry": 12, "lz": 0.1, "ly": -0.085, "rx": 9}, "Spine": {"ry": 16, "rx": 16},
                               "Arm.R": {"rx": -82, "rz": 8, "ry": -4}, "Forearm.R": {"rx": -4}}))
    keys = [(0, ready, "linear"), (7, draw, "out"), (10, thrust, "snap"), (15, over, "out"), (36, ready, "inout")]
    step = ([(0, 0.035, "linear"), (7, 0.0, "out"), (10, 0.2, "snap"), (36, 0.035, "inout")],
            [(0, -0.02, "linear"), (7, -0.05, "out"), (10, -0.12, "snap"), (36, -0.02, "inout")])
    return attack("Staff_A", 36, keys, {"Arm.R": 1, "Forearm.R": 1, "Hand.R": 1, "Head": 1, "Arm.L": 1}, step, 11, "staff")


def staff_b():
    """Rising sweep: the staff comes round low to high, like a quarterstaff swing."""
    ready = arms_ready("staff")
    wind = P({"Hips": {"ry": 18, "lz": -0.02, "ly": -0.06, "rx": 4}, "Spine": {"ry": 40, "rx": 8, "rz": 6}, "Head": {"ry": -26, "rx": -4},
              "Arm.R": {"rx": -40, "rz": 48, "ry": -20}, "Forearm.R": {"rx": -64}, "Hand.R": {"rx": 90, "ry": 40},
              "Arm.L": {"rx": -10, "rz": 30}, "Forearm.L": {"rx": -56}})
    sweep = P({"Hips": {"ry": -16, "lz": 0.06, "ly": -0.05, "rx": 4}, "Spine": {"ry": -34, "rx": 2, "rz": -6}, "Head": {"ry": 18, "rx": -8},
               "Arm.R": {"rx": -96, "rz": -40, "ry": 20}, "Forearm.R": {"rx": -12}, "Hand.R": {"rx": 26, "ry": -20},
               "Arm.L": {"rx": -48, "rz": 12}, "Forearm.L": {"rx": -36}})
    follow = P({"Hips": {"ry": -22, "lz": 0.06, "ly": -0.04, "rx": 2}, "Spine": {"ry": -48, "rx": -6, "rz": -8}, "Head": {"ry": 24, "rx": -8},
                "Arm.R": {"rx": -138, "rz": -52, "ry": 24}, "Forearm.R": {"rx": -24}, "Hand.R": {"rx": 0, "ry": -26},
                "Arm.L": {"rx": -60, "rz": 10}, "Forearm.L": {"rx": -40}})
    keys = [(0, ready, "linear"), (8, wind, "out"), (12, sweep, "snap"), (19, follow, "out"), (36, ready, "inout")]
    step = ([(0, 0.035, "linear"), (8, 0.02, "out"), (12, 0.15, "snap"), (36, 0.035, "inout")],
            [(0, -0.02, "linear"), (8, -0.06, "out"), (12, -0.1, "snap"), (36, -0.02, "inout")])
    return attack("Staff_B", 36, keys, {"Arm.R": 1, "Forearm.R": 1, "Hand.R": 2, "Head": 1, "Arm.L": 1}, step, 12, "staff")


def sword_c():
    """Combo finisher (third hit): a lunging overhead cut. The blade rises behind the head while the shield arm
    swings back for balance, then the body drives forward and the sword falls straight down (impact frame 10, the
    sword hit window opens at 0.15 s like A and B)."""
    ready = arms_ready("sword")
    rise = P({"Hips": {"lz": -0.04, "ly": -0.03, "rx": -5, "ry": -8}, "Spine": {"rx": -20, "ry": -10, "rz": -3},
              "Head": {"rx": -12, "ry": 6},
              "Arm.R": {"rx": -164, "rz": -14, "ry": 10}, "Forearm.R": {"rx": -72}, "Hand.R": {"rx": -36},
              "Arm.L": {"rx": 24, "rz": 34}, "Forearm.L": {"rx": -40}})
    top = an.merge(rise, P({"Hips": {"lz": -0.03, "ly": 0.02, "rx": -7, "ry": -8}, "Spine": {"rx": -24, "ry": -10, "rz": -3},
                            "Arm.R": {"rx": -172, "rz": -14, "ry": 10}, "Forearm.R": {"rx": -80}, "Hand.R": {"rx": -46}}))
    chop = P({"Hips": {"lz": 0.15, "ly": -0.11, "rx": 13, "ry": 5}, "Spine": {"rx": 34, "ry": 6, "rz": 2}, "Head": {"rx": -20},
              "Arm.R": {"rx": -94, "rz": -4, "ry": 0}, "Forearm.R": {"rx": -6}, "Hand.R": {"rx": 80},
              "Arm.L": {"rx": 30, "rz": 40}, "Forearm.L": {"rx": -30}})
    follow = P({"Hips": {"lz": 0.16, "ly": -0.12, "rx": 12, "ry": 6}, "Spine": {"rx": 30, "ry": 8, "rz": 2}, "Head": {"rx": -24},
                "Arm.R": {"rx": -66, "rz": -2}, "Forearm.R": {"rx": -10}, "Hand.R": {"rx": 64},
                "Arm.L": {"rx": 36, "rz": 42}, "Forearm.L": {"rx": -32}})
    keys = [(0, ready, "linear"), (6, rise, "out"), (8, top, "in"), (10, chop, "snap"), (17, follow, "out"), (36, ready, "inout")]
    step = ([(0, 0.035, "linear"), (6, -0.01, "out"), (10, 0.25, "snap"), (36, 0.035, "inout")],
            [(0, -0.02, "linear"), (6, -0.05, "out"), (10, -0.08, "snap"), (36, -0.02, "inout")])
    return attack("Sword_C", 36, keys, {"Arm.R": 1, "Forearm.R": 2, "Hand.R": 2, "Head": 1, "Arm.L": 2}, step, 10, "sword")


def staff_cast_a():
    """Staff magic, bolt: the staff is drawn back past the shoulder while the body coils, then thrust out to point
    at the targets; the bolt leaves the staff head at frame 9 (0.15 s) and lands when the staff hit window opens."""
    ready = arms_ready("staff")
    gather = P({"Hips": {"ry": 14, "lz": -0.03, "ly": -0.03, "rx": 2}, "Spine": {"ry": 24, "rx": -6, "rz": 3},
                "Head": {"ry": -20, "rx": -4},
                "Arm.R": {"rx": -46, "rz": -26, "ry": 12}, "Forearm.R": {"rx": -104}, "Hand.R": {"rx": 6, "ry": 4},
                "Arm.L": {"rx": -34, "rz": 6}, "Forearm.L": {"rx": -70}})
    charge = an.merge(gather, P({"Spine": {"ry": 28, "rx": -8, "rz": 3}, "Arm.R": {"rx": -50, "rz": -28, "ry": 12}}))
    point = P({"Hips": {"ry": -6, "lz": 0.07, "ly": -0.05, "rx": 6}, "Spine": {"ry": -10, "rx": 10, "rz": -2},
               "Head": {"ry": 6, "rx": -10},
               "Arm.R": {"rx": -96, "rz": 2, "ry": -4}, "Forearm.R": {"rx": -4}, "Hand.R": {"rx": 70, "ry": -2},
               "Arm.L": {"rx": 22, "rz": 26}, "Forearm.L": {"rx": -34}})
    hold = an.merge(point, P({"Hips": {"ry": -7, "lz": 0.08, "ly": -0.055, "rx": 7},
                              "Arm.R": {"rx": -99, "rz": 2, "ry": -4}, "Hand.R": {"rx": 72, "ry": -2}}))
    keys = [(0, ready, "linear"), (5, gather, "out"), (7, charge, "in"), (9, point, "snap"), (18, hold, "out"), (40, ready, "inout")]
    step = ([(0, 0.035, "linear"), (5, 0.0, "out"), (9, 0.17, "snap"), (40, 0.035, "inout")],
            [(0, -0.02, "linear"), (5, -0.05, "out"), (9, -0.1, "snap"), (40, -0.02, "inout")])
    return attack("Staff_Cast_A", 40, keys, {"Arm.R": 1, "Forearm.R": 1, "Hand.R": 1, "Head": 1, "Arm.L": 2}, step, 9, "staff")


def staff_cast_b():
    """Staff magic, wave: the staff swings high over the head and comes down to point forward, the body dips with it;
    the wave leaves the staff head at frame 10 (0.167 s) and lands when the staff hit window opens."""
    ready = arms_ready("staff")
    lift = P({"Hips": {"lz": -0.04, "ly": -0.02, "rx": -5}, "Spine": {"rx": -18, "ry": -6}, "Head": {"rx": -14, "ry": 4},
              "Arm.R": {"rx": -162, "rz": -12, "ry": 8}, "Forearm.R": {"rx": -24}, "Hand.R": {"rx": -10},
              "Arm.L": {"rx": -120, "rz": 30}, "Forearm.L": {"rx": -40}})
    top = an.merge(lift, P({"Hips": {"lz": -0.045, "ly": 0.0, "rx": -7}, "Spine": {"rx": -22, "ry": -6},
                            "Arm.R": {"rx": -170, "rz": -12, "ry": 8}, "Forearm.R": {"rx": -28}, "Hand.R": {"rx": -16}}))
    slam = P({"Hips": {"lz": 0.08, "ly": -0.09, "rx": 11}, "Spine": {"rx": 22, "ry": 2}, "Head": {"rx": -16},
              "Arm.R": {"rx": -100, "rz": -2, "ry": 0}, "Forearm.R": {"rx": -4}, "Hand.R": {"rx": 62},
              "Arm.L": {"rx": 18, "rz": 34}, "Forearm.L": {"rx": -30}})
    follow = an.merge(slam, P({"Hips": {"lz": 0.09, "ly": -0.1, "rx": 12}, "Spine": {"rx": 24, "ry": 2},
                               "Arm.R": {"rx": -96, "rz": -2}, "Hand.R": {"rx": 64}}))
    keys = [(0, ready, "linear"), (6, lift, "out"), (8, top, "in"), (10, slam, "snap"), (18, follow, "out"), (40, ready, "inout")]
    step = ([(0, 0.035, "linear"), (6, 0.0, "out"), (10, 0.15, "snap"), (40, 0.035, "inout")],
            [(0, -0.02, "linear"), (6, -0.04, "out"), (10, -0.1, "snap"), (40, -0.02, "inout")])
    return attack("Staff_Cast_B", 40, keys, {"Arm.R": 1, "Forearm.R": 2, "Hand.R": 2, "Head": 1, "Arm.L": 2}, step, 10, "staff")


def cast_fireball():
    """Release at 0.25 s (frame 15): coil, the left palm pushes the fire out, a short recoil."""
    n = 36
    c = new("Cast_Fireball", n)
    ready = arms_ready()
    coil = P({"Hips": {"ry": 16, "lz": -0.03, "ly": -0.04}, "Spine": {"ry": 34, "rx": -8, "rz": 4}, "Head": {"ry": -26, "rx": -4},
              "Arm.L": {"rx": 30, "rz": 10, "ry": 10}, "Forearm.L": {"rx": -108}, "Hand.L": {"rx": -30},
              "Arm.R": {"rx": -44, "rz": -30}, "Forearm.R": {"rx": -50}, "Hand.R": {"rx": 40}})
    charge = an.merge(coil, P({"Spine": {"ry": 40, "rx": -10, "rz": 5}, "Arm.L": {"rx": 36, "rz": 12, "ry": 10}}))
    push = P({"Hips": {"ry": -12, "lz": 0.07, "ly": -0.07, "rx": 6}, "Spine": {"ry": -22, "rx": 12, "rz": -4}, "Head": {"ry": 16, "rx": -10},
              "Arm.L": {"rx": -86, "rz": -14, "ry": -6}, "Forearm.L": {"rx": -4}, "Hand.L": {"rx": -64},
              "Arm.R": {"rx": 26, "rz": -26}, "Forearm.R": {"rx": -40}, "Hand.R": {"rx": 60}})
    recoil = an.merge(push, P({"Hips": {"ry": -8, "lz": 0.03, "ly": -0.05, "rx": 3}, "Spine": {"ry": -16, "rx": 2},
                               "Arm.L": {"rx": -70, "rz": -8, "ry": -4}, "Forearm.L": {"rx": -24}, "Hand.L": {"rx": -40}}))
    an.from_poses(c, [(0, ready, "linear"), (9, coil, "out"), (13, charge, "in"), (15, push, "snap"), (21, recoil, "out"),
                      (35, ready, "inout")], lag={"Head": 1, "Arm.R": 1, "Hand.L": 1})
    feet(c, 0.14, fwd=(an.keyed(n, [(0, 0.035, "linear"), (9, -0.01, "out"), (15, 0.17, "snap"), (35, 0.035, "inout")]),
                      an.keyed(n, [(0, -0.02, "linear"), (9, -0.06, "out"), (15, -0.1, "snap"), (35, -0.02, "inout")])))
    return c


def cast_heal():
    """Release at 0.3 s (frame 18): gather at the chest, rise and open to the sky, settle."""
    n = 45
    c = new("Cast_Heal", n)
    ready = arms_ready()
    gather = P({"Hips": {"ly": -0.05, "rx": 4}, "Spine": {"rx": 14}, "Head": {"rx": 16},
                "Arm.L": {"rx": -40, "rz": -12, "ry": 16}, "Forearm.L": {"rx": -96}, "Hand.L": {"rx": -10},
                "Arm.R": {"rx": -36, "rz": 12, "ry": -16}, "Forearm.R": {"rx": -98}, "Hand.R": {"rx": 70}})
    rise = an.merge(gather, P({"Hips": {"ly": -0.02, "rx": 1}, "Spine": {"rx": 4}, "Head": {"rx": 2},
                               "Arm.L": {"rx": -66, "rz": -8}, "Arm.R": {"rx": -62, "rz": 8}}))
    open_ = P({"Hips": {"ly": 0.02, "rx": -3}, "Spine": {"rx": -14}, "Head": {"rx": -20},
               "Arm.L": {"rx": -146, "rz": 46}, "Forearm.L": {"rx": -18}, "Hand.L": {"rx": -20},
               "Arm.R": {"rx": -142, "rz": -46}, "Forearm.R": {"rx": -22}, "Hand.R": {"rx": 20}})
    hold = an.merge(open_, P({"Hips": {"ly": 0.026}, "Arm.L": {"rx": -150, "rz": 50}, "Arm.R": {"rx": -146, "rz": -50}}))
    an.from_poses(c, [(0, ready, "linear"), (10, gather, "inout"), (16, rise, "in"), (19, open_, "snap"), (30, hold, "inout"),
                      (44, ready, "inout")], lag={"Head": 1, "Forearm.L": 1, "Forearm.R": 1})
    lift = an.keyed(n, [(0, 0.0, "linear"), (16, 0.0, "linear"), (19, 0.0, "snap"), (44, 0.0, "linear")])
    feet(c, 0.13, fwd=(0.03, -0.02), pitch=(an.keyed(n, [(0, 0, "linear"), (16, 0, "linear"), (19, 18, "snap"), (30, 18, "inout"), (44, 0, "inout")]),
                                           an.keyed(n, [(0, 0, "linear"), (16, 0, "linear"), (19, 18, "snap"), (30, 18, "inout"), (44, 0, "inout")])),
         lift=(lift, lift))
    return c


def all_clips():
    clips = [idle(), locomotion("Walk"), locomotion("Run"), locomotion("Sprint"),
             air("Air_Rise", AIR_RISE), air("Air_Apex", AIR_APEX), air("Air_Fall", AIR_FALL), land(), dodge(), hit(), death(),
             sword_a(), sword_b(), sword_c(), axe_a(), axe_b(), staff_a(), staff_b(), staff_cast_a(), staff_cast_b(),
             cast_fireball(), cast_heal()]
    for c in clips:
        c.loop = c.name in LOOPING
    return clips


# ----------------------------------------------------------------------------- previews

def weapon_object(kind, rig):
    g = {"sword": aw.sword, "axe": aw.axe, "staff": aw.staff}[kind]()
    obj = av.to_object(g, f"preview_{kind}")
    # weapon (+Z blade, +X edge) -> Hand.R bone space (z forward, -y edge) at the rest pose
    W = np.array([[0.0, 1.0, 0.0], [-1.0, 0.0, 0.0], [0.0, 0.0, 1.0]])
    m = np.eye(4)
    m[:3, :3] = an.M_REST @ W
    m[:3, 3] = np.array(PIVOTS["Hand.R"]) * V
    from mathutils import Matrix
    obj.matrix_world = Matrix(m.tolist())
    ar.parent_to_bone(obj, rig, "Hand.R")
    return obj


def previews(rig, clips, out, only=None):
    os.makedirs(out, exist_ok=True)
    for o in list(bpy.data.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o)
    sun = av.setup_render(res=(300, 380), samples=8)
    bpy.ops.mesh.primitive_plane_add(size=8, location=(0, 0, 0))
    ground = bpy.context.active_object
    gm = bpy.data.materials.new("AD_Ground")
    gm.use_nodes = True
    b = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (0.28, 0.40, 0.16, 1)
    ground.data.materials.append(gm)
    weapons = {k: weapon_object(k, rig) for k in ("sword", "axe", "staff")}
    cams = {"side": av.camera_look("cam_side", (-4.4, -1.2, 1.3), (0, -0.1, 0.8), lens=50),
            "front": av.camera_look("cam_front", (-2.6, -3.6, 1.6), (0, 0, 0.85), lens=50)}
    av.key_from(sun, (-3.4, -4.6, 1.9))
    for c in clips:
        if only and c.name not in only:
            continue
        kind = "axe" if c.name.startswith("Axe") else "staff" if c.name.startswith("Staff") else "sword"
        for k, o in weapons.items():
            o.hide_render = k != kind
        rig.animation_data.action = bpy.data.actions[c.name]
        frames = np.linspace(0, c.n - 1, 8).round().astype(int)
        for view in ("side", "front"):
            for j, f in enumerate(frames):
                bpy.context.scene.frame_set(int(f))
                av.render_to(cams[view], os.path.join(out, f"{c.name}_{view}_{j}_{f:03d}.png"))
    rig.animation_data.action = None


def main():
    global clip_skel
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(zip(argv[::2], argv[1::2]))
    av.reset()
    rig, parts, skel, g = build_model()
    clip_skel = skel
    bpy.context.scene.render.fps = an.FPS
    clips = all_clips()
    for c in clips:
        an.write_action(rig, c)
    an.apply_frame(rig, {})
    counts = {PART_BONE[l]: int(((g.lab == l) & g.occ).sum()) for l in sorted(set(np.unique(g.lab[g.occ]).tolist()))}
    print(f"AD_HERO_ANIM bones={len(BONES)} parts={len(parts)} voxels_per_bone={counts} clips={[c.name for c in clips]}")
    if "--fbx" in args:
        av.export_fbx_rigged(args["--fbx"], [rig] + parts)
    if "--previews" in args:
        only = set(args["--only"].split(",")) if "--only" in args else None
        previews(rig, clips, args["--previews"], only)
    if "--blend" in args:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["--blend"]))


if __name__ == "__main__":
    main()

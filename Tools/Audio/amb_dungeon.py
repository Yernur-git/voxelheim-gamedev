"""Dungeon ambience: echoing water drips, a slow distant rumble, air moaning through the corridors and the odd
crumble of stone, in a long cave reverb. 45 s seamless stereo loop.

Run: python Tools/Audio/amb_dungeon.py Assets/_Project/Audio/Ambience [report_dir]
"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from amb_common import drip, noise_bed, periodic_lfo, place, poisson_times  # noqa: E402
from audio_kit import SR, bp, hp, lp, make_ir, master, noise, publish, reverb, rng, wrap_loop  # noqa: E402

SECONDS = 45.0


def crumble(seed):
    r = rng(seed)
    dur = r.uniform(0.6, 1.4)
    n = int(dur * SR)
    out = np.zeros(n)
    for k in range(int(r.integers(15, 40))):
        at = int(r.uniform(0, 0.8) * n)
        m = int(r.uniform(0.003, 0.02) * SR)
        g = bp(noise(m, seed * 50 + k), 300, 3000, 1) * np.exp(-np.arange(m) / (m * 0.3))
        out[at:at + m] += g[:len(out[at:at + m])] * r.uniform(0.2, 1.0) * (1 - at / n)
    return lp(out, 2500, 2)


def build():
    n_loop = int(SECONDS * SR)
    n = n_loop + int(6 * SR)
    swell = periodic_lfo(n_loop, n, seed=3, periods=(1, 2, 3), base=0.6, depth=0.4)
    rumble = noise_bed(SECONDS, 70, 35, 140, gust=swell, order=2) * 0.3
    moan_env = periodic_lfo(n_loop, n, seed=4, periods=(2, 3, 4), base=0.35, depth=0.35) ** 2
    moan = noise_bed(SECONDS, 80, 240, 420, gust=moan_env, order=3) * 0.18
    hiss = noise_bed(SECONDS, 90, 3000, 9000) * 0.006

    events = np.zeros((n, 2))
    r = rng(13)
    for i, t in enumerate(poisson_times(SECONDS, 0.55, seed=17, min_gap=0.5)):
        place(events, drip(900 + i) * r.uniform(0.15, 0.4), t, pan=float(r.uniform(-0.9, 0.9)))
        if r.uniform() < 0.3:  # a second drop from the same spot
            place(events, drip(950 + i) * r.uniform(0.1, 0.2), t + r.uniform(0.25, 0.6), pan=float(r.uniform(-0.9, 0.9)))
    for i, t in enumerate((9.0, 27.5, 39.0)):
        place(events, crumble(40 + i) * 0.35, t, pan=float(r.uniform(-0.6, 0.6)))
    events = reverb(events, make_ir(3.8, predelay=0.05, damping=0.55, seed=29), wet=0.55, dry=0.7)
    events = wrap_loop(events, n_loop)

    mix = rumble + moan + hiss + events
    return master(mix, target_lufs=-24.0, ceiling_db=-3.0, circular=True, hp_hz=22)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Ambience"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Amb_Dungeon_Depths.ogg"), loop=True, report_dir=report)

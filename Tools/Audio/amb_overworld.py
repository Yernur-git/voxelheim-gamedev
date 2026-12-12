"""Overworld ambience: wind in gusts with rustling leaves and varied original bird calls (40 s seamless stereo loop).

Run: python Tools/Audio/amb_overworld.py Assets/_Project/Audio/Ambience [report_dir]
"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from amb_common import bird_call, distance, noise_bed, periodic_lfo, place, poisson_times  # noqa: E402
from audio_kit import SR, make_ir, master, publish, reverb, rng, wrap_loop  # noqa: E402

SECONDS = 40.0


def build():
    n_loop = int(SECONDS * SR)
    n = n_loop + int(4 * SR)
    gust = periodic_lfo(n_loop, n, seed=1, periods=(2, 3, 5, 8), base=0.55, depth=0.45)
    wind = noise_bed(SECONDS, 10, 70, 700, gust=gust) * 0.5
    whistle = noise_bed(SECONDS, 20, 520, 900, gust=gust ** 2.5, order=3) * 0.12
    leaves = noise_bed(SECONDS, 30, 2200, 8000, gust=np.clip(gust - 0.35, 0, None) ** 1.5 * 1.6) * 0.1

    birds = np.zeros((n, 2))
    r = rng(5)
    kinds = ["tweet", "warble", "whistle", "tweet", "whistle", "cuckoo"]
    for i, t in enumerate(poisson_times(SECONDS, 0.45, seed=7, min_gap=0.6)):
        kind = kinds[int(r.integers(0, len(kinds)))]
        far = r.uniform(0.2, 0.9) if kind != "cuckoo" else 0.85
        call = distance(bird_call(kind, 100 + i), far) * r.uniform(0.25, 0.5)
        place(birds, call, t, pan=float(r.uniform(-0.8, 0.8)))
    birds = reverb(birds, make_ir(0.9, predelay=0.012, damping=0.3, seed=21, early=False), wet=0.25)
    birds = wrap_loop(birds, n_loop)

    mix = wind + whistle + leaves + birds * 0.9
    return master(mix, target_lufs=-22.0, ceiling_db=-3.0, circular=True)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Ambience"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Amb_Overworld_Wind_Birds.ogg"), loop=True, report_dir=report)

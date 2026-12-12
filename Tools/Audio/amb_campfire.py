"""Campfire loop (SoundCueIds.CampfireLoop): a soft roar, hiss, many small crackles, bigger pops and the occasional
settling log. Mono (played positionally at the fire), 24 s seamless loop.

Run: python Tools/Audio/amb_campfire.py Assets/_Project/Audio/Ambience [report_dir]
"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from amb_common import crackle, noise_bed, periodic_lfo, place, poisson_times  # noqa: E402
from audio_kit import SR, lp, master, membrane, noise, publish, rng, wrap_loop  # noqa: E402

SECONDS = 24.0


def build():
    n_loop = int(SECONDS * SR)
    n = n_loop + int(3 * SR)
    flicker = periodic_lfo(n_loop, n, seed=6, periods=(3, 5, 7, 11, 13, 17), base=0.6, depth=0.4)
    roar = noise_bed(SECONDS, 100, 90, 650, gust=flicker, stereo=False) * 0.35
    hiss = noise_bed(SECONDS, 110, 2500, 7000, gust=flicker ** 2, stereo=False) * 0.025

    ev = np.zeros(n)
    r = rng(19)
    for i, t in enumerate(poisson_times(SECONDS, 14.0, seed=23)):
        amp = float(np.exp(r.normal(-1.6, 0.7)))
        place(ev, crackle(2000 + i), t, gain=min(amp, 1.0) * 0.5)
    for i, t in enumerate(poisson_times(SECONDS, 0.7, seed=29, min_gap=0.4)):
        place(ev, crackle(5000 + i, big=True), t, gain=float(r.uniform(0.3, 0.7)))
    for i, t in enumerate((6.5, 17.0)):
        log = membrane(90, 0.5, 0.5, 60 + i, decay=0.08, sweep=0.2, noise_amt=0.8, noise_lo=150, noise_hi=1500)
        place(ev, lp(log, 1500, 2) * 0.5, t)
        for k, tt in enumerate(poisson_times(1.2, 25, seed=70 + i)):
            place(ev, crackle(7000 + i * 100 + k), t + 0.05 + tt, gain=0.4)
    ev = wrap_loop(ev, n_loop)

    mix = roar + hiss + ev
    return master(mix, target_lufs=-20.0, ceiling_db=-3.0, circular=True)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Ambience"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Amb_Campfire_Loop.ogg"), loop=True, report_dir=report)

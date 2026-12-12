"""Village ambience: light breeze, a few birds, the blacksmith's distant anvil, wood chopping and a soft murmur of
villagers (synthesised babble, no words). 40 s seamless stereo loop.

Run: python Tools/Audio/amb_village.py Assets/_Project/Audio/Ambience [report_dir]
"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from amb_common import bird_call, distance, noise_bed, periodic_lfo, place, poisson_times  # noqa: E402
from audio_kit import (SR, bell, bp, hp, lp, make_ir, master, membrane, noise, publish, resonator, reverb, rng,  # noqa: E402
                       wrap_loop)

SECONDS = 40.0


def anvil(seed):
    r = rng(seed)
    f = r.uniform(1150, 1350)
    x = bell(f, 1.2, 0.8, seed=seed, decay=0.35) + 0.5 * bell(f * 2.31, 1.2, 0.4, seed=seed + 1, decay=0.2)
    n = len(x)
    x[:int(0.004 * SR)] += hp(noise(int(0.004 * SR), seed), 2000) * 0.5
    return x


def chop(seed):
    x = membrane(140, 0.35, 0.9, seed, decay=0.05, sweep=0.2, noise_amt=0.9, noise_lo=300, noise_hi=4000, noise_decay=0.025)
    return resonator(x, 380, 4) * 0.7 + x * 0.3


def murmur(seconds, seed):
    """Unintelligible crowd murmur: formant-filtered noise with syllable-rate envelopes from several 'voices'."""
    n = int(seconds * SR)
    out = np.zeros((n, 2))
    r = rng(seed)
    for v in range(5):
        src = noise(n, seed + v)
        f1, f2 = r.uniform(400, 700), r.uniform(1100, 1900)
        voiced = resonator(src, f1, 5) + 0.6 * resonator(src, f2, 7)
        syl = np.zeros(n)
        t = r.uniform(0, 1.0)
        while t < seconds:
            phrase = r.uniform(0.8, 2.2)
            end = min(seconds, t + phrase)
            k = t
            while k < end:
                d = r.uniform(0.12, 0.25)
                a, b = int(k * SR), int(min(k + d, end) * SR)
                if b > a:
                    syl[a:b] += np.sin(np.linspace(0, np.pi, b - a)) * r.uniform(0.5, 1.0)
                k += d
            t = end + r.uniform(0.6, 2.5)
        x = lp(voiced * syl, 2500, 2)
        x /= max(np.std(x), 1e-9)
        pan = r.uniform(-0.7, 0.7)
        out[:, 0] += x * (1 - pan) * 0.5
        out[:, 1] += x * (1 + pan) * 0.5
    return out


def build():
    n_loop = int(SECONDS * SR)
    n = n_loop + int(4 * SR)
    gust = periodic_lfo(n_loop, n, seed=2, periods=(2, 3, 5), base=0.5, depth=0.35)
    wind = noise_bed(SECONDS, 40, 70, 600, gust=gust) * 0.3
    leaves = noise_bed(SECONDS, 41, 2500, 8000, gust=np.clip(gust - 0.4, 0, None) * 2.0) * 0.05

    events = np.zeros((n, 2))
    r = rng(9)
    for i, t in enumerate(poisson_times(SECONDS - 1, 0.22, seed=11, min_gap=1.2)):
        kind = ["tweet", "whistle", "warble"][int(r.integers(0, 3))]
        place(events, distance(bird_call(kind, 300 + i), float(r.uniform(0.3, 0.8))) * 0.35, t, float(r.uniform(-0.8, 0.8)))
    # The smith: groups of 3-4 strikes (strong, light, light...) roughly every 7 s, left of centre, distant.
    t = 1.5
    g = 0
    while t < SECONDS - 2:
        for k in range(int(r.integers(3, 5))):
            hit = distance(anvil(500 + g * 10 + k), 0.55) * (0.5 if k == 0 else 0.3)
            place(events, hit, t + k * 0.42, pan=-0.45)
        t += r.uniform(6.0, 8.5)
        g += 1
    # Wood chopping on the right, now and then.
    t = 4.0
    while t < SECONDS - 2:
        for k in range(int(r.integers(2, 4))):
            place(events, distance(chop(700 + int(t * 10) + k), 0.5) * 0.45, t + k * 1.1, pan=0.55)
        t += r.uniform(11, 15)
    events = reverb(events, make_ir(1.1, predelay=0.015, damping=0.4, seed=23, early=True), wet=0.3)
    events = wrap_loop(events, n_loop)

    crowd = murmur(SECONDS + 3.0, 60)
    from audio_kit import crossfade_loop
    crowd = crossfade_loop(crowd, n_loop, int(3.0 * SR)) * 0.05

    mix = wind + leaves + events + crowd
    return master(mix, target_lufs=-23.0, ceiling_db=-3.0, circular=True)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Ambience"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Amb_Village_Life.ogg"), loop=True, report_dir=report)

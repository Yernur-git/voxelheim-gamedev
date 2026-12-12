"""Shared building blocks of the Voxelheim ambience loops (wind, birds, drips, crackle...). Original synthesis."""
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_kit import SR, bp, crossfade_loop, hp, lp, noise, resonator, rng  # noqa: E402

XFADE = 3.0


def periodic_lfo(n_loop, n_total, seed, periods=(2, 3, 5, 7), depth=0.5, base=0.5):
    """Sum of sines with an integer number of cycles per loop: identical at the loop start and end."""
    r = rng(seed)
    t = np.arange(n_total) / n_loop
    x = np.zeros(n_total)
    for p in periods:
        x += r.uniform(0.4, 1.0) * np.sin(2 * np.pi * p * t + r.uniform(0, 2 * np.pi))
    x /= max(np.max(np.abs(x)), 1e-9)
    return np.clip(base + depth * x, 0, None)


def noise_bed(seconds, seed, lo, hi, gust=None, order=2, stereo=True):
    """Band-limited noise of seconds + XFADE, optionally shaped by an envelope, crossfaded into a seamless loop."""
    n_loop = int(seconds * SR)
    n = n_loop + int(XFADE * SR)
    chans = []
    for ch in range(2 if stereo else 1):
        x = bp(noise(n, seed + ch * 101), lo, hi, order)
        x /= max(np.std(x), 1e-9)
        if gust is not None:
            x *= gust[:n]
        chans.append(x)
    y = np.stack(chans, axis=1) if stereo else chans[0]
    return crossfade_loop(y, n_loop, int(XFADE * SR))


def chirp(f0, f1, dur, seed, curve=1.0, harmonics=(1.0, 0.15)):
    n = int(dur * SR)
    u = np.linspace(0, 1, n)
    f = f0 + (f1 - f0) * u ** curve
    ph = 2 * np.pi * np.cumsum(f) / SR
    x = sum(a * np.sin((k + 1) * ph) for k, a in enumerate(harmonics))
    e = np.sin(np.pi * u) ** 1.5
    return x * e


def bird_call(kind, seed):
    """A short original bird phrase (synthesised: sweeps, warbles, whistles)."""
    r = rng(seed)
    parts = []
    if kind == "tweet":
        base = r.uniform(3200, 4800)
        for i in range(int(r.integers(3, 6))):
            parts.append(chirp(base * 0.8, base * r.uniform(1.05, 1.25), r.uniform(0.04, 0.07), seed + i))
            parts.append(np.zeros(int(r.uniform(0.04, 0.09) * SR)))
    elif kind == "warble":
        n = int(r.uniform(0.25, 0.45) * SR)
        t = np.arange(n) / SR
        fc = r.uniform(2600, 3800)
        fm = r.uniform(18, 35)
        ph = 2 * np.pi * np.cumsum(fc + fc * 0.12 * np.sin(2 * np.pi * fm * t)) / SR
        parts.append(np.sin(ph) * np.sin(np.pi * t / t[-1]) ** 1.2)
    elif kind == "whistle":
        notes = r.uniform(1700, 2700, int(r.integers(2, 4)))
        for i, f in enumerate(notes):
            parts.append(chirp(f, f * r.uniform(0.92, 1.12), r.uniform(0.12, 0.22), seed + i, curve=2.0,
                               harmonics=(1.0, 0.08, 0.03)))
            parts.append(np.zeros(int(r.uniform(0.03, 0.07) * SR)))
    elif kind == "cuckoo":
        f = r.uniform(620, 720)
        parts.append(chirp(f, f * 0.98, 0.22, seed, harmonics=(1.0, 0.2, 0.05)))
        parts.append(np.zeros(int(0.1 * SR)))
        parts.append(chirp(f * 0.84, f * 0.82, 0.32, seed + 1, harmonics=(1.0, 0.2, 0.05)))
    x = np.concatenate(parts)
    return x


def drip(seed):
    """Water drop: a short resonant 'plink' with a quick downward pitch glide."""
    r = rng(seed)
    dur = 0.25
    n = int(dur * SR)
    t = np.arange(n) / SR
    f0 = r.uniform(900, 1900)
    f = f0 * (1 + 0.9 * np.exp(-t / 0.012))
    ph = 2 * np.pi * np.cumsum(f) / SR
    x = np.sin(ph) * np.exp(-t / r.uniform(0.03, 0.07))
    x[:int(0.002 * SR)] += hp(noise(int(0.002 * SR), seed), 3000) * 0.3
    return x * np.minimum(t / 0.001, 1)


def crackle(seed, big=False):
    """One fire crackle: a tiny burst of filtered noise (bigger pops get a resonant wooden body)."""
    r = rng(seed)
    dur = r.uniform(0.004, 0.012) if not big else r.uniform(0.02, 0.05)
    n = max(8, int(dur * SR))
    t = np.arange(n) / SR
    x = hp(noise(n, seed), r.uniform(1200, 3500) if not big else 600, 2) * np.exp(-t / (dur * 0.35))
    if big:
        x = x + 0.6 * resonator(x, r.uniform(700, 1400), 6)
    return x


def pan_stereo(x, pan):
    p = (pan + 1) * math.pi / 4
    return np.stack([x * math.cos(p), x * math.sin(p)], axis=1)


def place(buf, x, at, pan=0.0, gain=1.0):
    i = int(at * SR)
    y = pan_stereo(x, pan) if buf.ndim == 2 else x
    end = min(len(buf), i + len(y))
    buf[i:end] += y[:end - i] * gain


def poisson_times(seconds, rate, seed, min_gap=0.0):
    r = rng(seed)
    out = []
    t = r.exponential(1 / rate)
    while t < seconds:
        out.append(t)
        t += max(min_gap, r.exponential(1 / rate))
    return out


def distance(x, amount):
    """Further away = darker and quieter."""
    return lp(x, 9000 - 6500 * amount, 1) * (1 - 0.6 * amount)


__all__ = ["XFADE", "periodic_lfo", "noise_bed", "bird_call", "drip", "crackle", "place", "poisson_times", "distance",
           "chirp", "pan_stereo"]

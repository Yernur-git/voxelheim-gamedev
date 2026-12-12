"""Voxelheim audio kit: procedural instruments, sequencing, reverb, mastering and analysis (numpy + scipy only).

Shared by Tools/Audio/music_*.py, amb_*.py and sfx_*.py. Everything is synthesised from oscillators and seeded
noise: no samples, recordings or third-party sound libraries, so the output is original work of the project.

Conventions: sample rate SR, mono signals are 1-D float64 arrays, stereo signals are (n, 2) arrays, amplitudes in
-1..1. Deterministic: every random source takes an explicit seed.
"""
import math
import os
import shutil
import subprocess
import wave

import numpy as np
from scipy import signal

SR = 44100

# ----------------------------------------------------------------------------------------------------------- pitch

_NOTE = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def midi(name):
    """'A4' -> 69, 'C#3', 'Bb2', 'F#5'."""
    letter = name[0].upper()
    rest = name[1:]
    acc = 0
    while rest and rest[0] in "#b":
        acc += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return 12 * (int(rest) + 1) + _NOTE[letter] + acc


def hz(note):
    if isinstance(note, (int, float)) and not isinstance(note, bool):
        return 440.0 * 2 ** ((note - 69) / 12.0) if note < 200 else float(note)
    return 440.0 * 2 ** ((midi(note) - 69) / 12.0)


CHORDS = {
    "": (0, 4, 7), "m": (0, 3, 7), "7": (0, 4, 7, 10), "m7": (0, 3, 7, 10), "maj7": (0, 4, 7, 11),
    "sus4": (0, 5, 7), "sus2": (0, 2, 7), "dim": (0, 3, 6), "5": (0, 7), "add9": (0, 4, 7, 14), "m9": (0, 3, 7, 14),
}


def chord(symbol):
    """'Em' -> (root pitch class, intervals); 'D/F#' -> bass F#. Returns (root_pc, intervals, bass_pc)."""
    bass = None
    if "/" in symbol:
        symbol, b = symbol.split("/")
        bass = _NOTE[b[0]] + (1 if "#" in b else -1 if "b" in b[1:] else 0)
    root = _NOTE[symbol[0]]
    q = symbol[1:]
    if q[:1] in ("#", "b"):
        root += 1 if q[0] == "#" else -1
        q = q[1:]
    return root % 12, CHORDS[q], (bass if bass is not None else root) % 12


def chord_notes(symbol, low, high):
    """Every MIDI note of the chord between low and high (inclusive)."""
    root, iv, _ = chord(symbol)
    pcs = {(root + i) % 12 for i in iv}
    return [m for m in range(low, high + 1) if m % 12 in pcs]


def voicing(symbol, center, count=4):
    """`count` chord tones closest around `center` (MIDI)."""
    notes = chord_notes(symbol, center - 12, center + 12)
    notes.sort(key=lambda m: abs(m - center))
    return sorted(notes[:count])


def bass_note(symbol, low=36):
    _, _, b = chord(symbol)
    m = low + ((b - low) % 12)
    return m


# ----------------------------------------------------------------------------------------------------- utilities


def t_axis(dur):
    return np.arange(int(round(dur * SR))) / SR


def rng(seed):
    return np.random.default_rng(seed)


def noise(n, seed):
    return rng(seed).standard_normal(n)


def db(x):
    return 20 * np.log10(np.maximum(x, 1e-12))


def undb(d):
    return 10 ** (d / 20.0)


def _sos(kind, f, order=2):
    nyq = SR / 2
    if kind in ("bandpass", "bandstop"):
        lo, hi = f
        lo = max(lo, 5.0)
        hi = min(hi, nyq * 0.95)
        return signal.butter(order, [lo / nyq, hi / nyq], btype=kind, output="sos")
    f = min(max(f, 5.0), nyq * 0.95)
    return signal.butter(order, f / nyq, btype=kind, output="sos")


def lp(x, f, order=2):
    return signal.sosfilt(_sos("lowpass", f, order), x, axis=0)


def hp(x, f, order=2):
    return signal.sosfilt(_sos("highpass", f, order), x, axis=0)


def bp(x, lo, hi, order=2):
    return signal.sosfilt(_sos("bandpass", (lo, hi), order), x, axis=0)


def lp_zero(x, f, order=2):
    return signal.sosfiltfilt(_sos("lowpass", f, order), x, axis=0)


def resonator(x, f, q):
    """Two-pole resonant band-pass with zeros at DC and Nyquist: peak gain ~1 at any frequency."""
    w = 2 * np.pi * f / SR
    r = math.exp(-w / (2 * q))
    g = (1 - r * r) / 2
    b = [g, 0, -g]
    a = [1, -2 * r * math.cos(w), r * r]
    return signal.lfilter(b, a, x, axis=0)


def tv_lowpass(x, cutoff):
    """One-pole low-pass with a time-varying cutoff (array). Chunked so it stays fast."""
    cutoff = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    y = np.empty_like(x)
    state = 0.0
    step = 256
    for s in range(0, len(x), step):
        c = float(np.mean(cutoff[s:s + step]))
        a = 1.0 - math.exp(-2 * math.pi * max(c, 10.0) / SR)
        seg, zf = signal.lfilter([a], [1, -(1 - a)], x[s:s + step], zi=[state * (1 - a)])
        y[s:s + step] = seg
        state = seg[-1] if len(seg) else state
    return y


def env_ar(n, attack, release, curve=1.0):
    """Attack then exponential-ish release over the whole length n."""
    t = np.arange(n) / SR
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    tail = np.clip((n / SR - t) / max(release, 1e-4), 0, 1)
    return (a * tail) ** curve


def adsr(n, a, d, s, r, gate=None):
    """ADSR; `gate` (seconds) is when the release starts (defaults to n - r)."""
    t = np.arange(n) / SR
    gate = (n / SR - r) if gate is None else gate
    e = np.where(t < a, t / max(a, 1e-4), s + (1 - s) * np.exp(-(t - a) / max(d, 1e-4)))
    rel = np.clip(1 - (t - gate) / max(r, 1e-4), 0, 1)
    e = np.where(t > gate, e * rel, e)
    return np.maximum(e, 0)


def fade(x, fin=0.004, fout=0.01):
    n = len(x)
    a = min(int(fin * SR), n // 2)
    b = min(int(fout * SR), n // 2)
    y = x.copy()
    if a > 0:
        y[:a] *= np.linspace(0, 1, a)[:, None] if y.ndim == 2 else np.linspace(0, 1, a)
    if b > 0:
        y[-b:] *= np.linspace(1, 0, b)[:, None] if y.ndim == 2 else np.linspace(1, 0, b)
    return y


def vibrato_phase(freq, n, rate=5.2, depth=0.006, delay=0.25, seed=0, drift=0.0015):
    """Integrated phase (radians) of a tone with delayed vibrato and slow random drift."""
    t = np.arange(n) / SR
    onset = np.clip((t - delay) / 0.35, 0, 1)
    r = rng(seed)
    ph0 = r.uniform(0, 2 * np.pi)
    wob = lp(r.standard_normal(n), 3.0, 1) * 30 * drift
    inst = freq * (1 + depth * onset * np.sin(2 * np.pi * rate * t + ph0) + wob)
    return 2 * np.pi * np.cumsum(inst) / SR


def additive(phase, amps, freq):
    """Sum of harmonics k*phase with amplitudes amps[k-1] (scalars or arrays), band-limited to Nyquist."""
    out = np.zeros(len(phase))
    for k, a in enumerate(amps, start=1):
        if k * freq > SR * 0.45:
            break
        out += a * np.sin(k * phase)
    return out


# ---------------------------------------------------------------------------------------------------- instruments


def ks_pluck(freq, dur, bright=0.5, t60=2.5, seed=0, pick_pos=0.18, damp_end=0.08):
    """Karplus-Strong plucked string. Rendered at an integer period then resampled to the exact pitch."""
    n_out = int(dur * SR)
    s = 0.5 * (0.3 + 0.7 * (1 - bright))  # loss-filter weight: 0.5 = darkest decay, smaller = brighter
    period = max(2, int(round(SR / freq - s)))
    real_f = SR / (period + s)  # the averaging filter adds s samples of delay to the loop
    ratio = freq / real_f
    n = int(n_out * ratio) + period + 2
    r = rng(seed)
    # Initial string shape: a triangle with its apex at the pick position (harmonics ~ sin(k*pi*p)/k^2, so the
    # fundamental is always strong), plus a little filtered noise for the pick's brightness.
    u = np.arange(period) / period
    p = min(max(pick_pos, 0.05), 0.95)
    shape = np.where(u < p, u / p, (1 - u) / (1 - p))
    nz = lp_zero(r.uniform(-1, 1, period), 600 + bright * 7000, 1)
    exc = shape - shape.mean() + (0.04 + 0.16 * bright) * nz / max(np.max(np.abs(nz)), 1e-9)
    # Velocity of a plucked string is the derivative of the displacement: KS works on it to keep the decay natural.
    exc = np.diff(np.concatenate([exc[-1:], exc]))
    exc -= exc.mean()
    exc /= max(np.max(np.abs(exc)), 1e-9)
    g = 10 ** (-3.0 / (t60 * real_f))  # loss per period for the wanted T60
    y = np.zeros(n)
    y[:period] = exc
    i = period
    prev = y[:period].copy()
    while i < n:
        m = min(period, n - i)
        shifted = np.concatenate(([y[i - period - 1] if i - period - 1 >= 0 else 0.0], prev[:-1]))
        blk = g * ((1 - s) * prev + s * shifted)
        y[i:i + m] = blk[:m]
        prev = blk
        i += period
    # Resample to the exact pitch.
    src_t = np.arange(n_out) * ratio
    out = np.interp(src_t, np.arange(n), y)
    # Short release at the end (finger damping).
    k = min(int(damp_end * SR), n_out)
    if k > 0:
        out[-k:] *= np.linspace(1, 0, k) ** 2
    head = out[:min(len(out), int(0.2 * SR))]
    return out * (0.3 / max(np.sqrt(np.mean(head ** 2)), 1e-9))  # consistent loudness for every pitch


def lute(freq, dur, vel=0.8, seed=0, bright=0.6):
    """Plucked lute: KS string + body resonances + a little pick noise."""
    x = ks_pluck(freq, dur, bright=bright * (0.7 + 0.5 * vel), t60=1.6 + 300 / freq, seed=seed, pick_pos=0.21)
    body = 0.55 * x + 0.25 * resonator(x, 115, 3) + 0.2 * resonator(x, 240, 4) + 0.12 * resonator(x, 470, 5)
    n = len(x)
    pick = noise(min(n, int(0.012 * SR)), seed + 7)
    pick = hp(pick, 2500) * np.linspace(1, 0, len(pick)) ** 2 * 0.08
    body[:len(pick)] += pick
    return lp(body, 9000, 1) * vel


def harp(freq, dur, vel=0.8, seed=0):
    x = ks_pluck(freq, dur, bright=0.35 + 0.3 * vel, t60=2.2 + 500 / freq, seed=seed, pick_pos=0.31, damp_end=0.2)
    x = 0.8 * x + 0.2 * resonator(x, 200, 2)
    return lp(x, 6000, 1) * vel


def flute(freq, dur, vel=0.7, seed=0, breath=0.05, recorder=False):
    """Soft flute/recorder: a few harmonics, chiff and breath noise, delayed vibrato."""
    n = int(dur * SR)
    ph = vibrato_phase(freq, n, rate=5.0 if not recorder else 4.6, depth=0.0055 if not recorder else 0.003,
                       delay=0.22, seed=seed)
    if recorder:
        amps = [1.0, 0.16, 0.22, 0.05, 0.05]
    else:
        amps = [1.0, 0.42, 0.14, 0.07, 0.03]
    x = additive(ph, amps, freq)
    e = adsr(n, 0.06, 0.25, 0.85, min(0.18, dur * 0.4))
    swell = 1 + 0.08 * np.sin(np.pi * np.clip(np.arange(n) / max(n, 1), 0, 1))
    x *= e * swell
    nz = bp(noise(n, seed + 3), freq * 0.9, min(freq * 4.5, 12000), 1)
    nz /= max(np.std(nz), 1e-9)
    x += nz * e * breath * 0.25
    ch = int(0.04 * SR)
    chiff = bp(noise(min(ch, n), seed + 5), freq * 1.5, min(freq * 6, 14000), 1) * np.linspace(1, 0, min(ch, n)) ** 2
    x[:len(chiff)] += chiff * 0.25
    return lp(x, 7000, 1) * vel


def saw_amps(n_harm, brightness=1.0):
    return [(1.0 / k) * math.exp(-(k - 1) * (0.035 / max(brightness, 0.05))) for k in range(1, n_harm + 1)]


def strings(freq, dur, vel=0.6, seed=0, attack=0.35, release=0.6, voices=3, detune=0.004, bright=0.8,
            vib=0.0045, cutoff=None):
    """Bowed string section: detuned band-limited saws with vibrato, slow attack, low-pass body."""
    n = int((dur + release) * SR)
    out = np.zeros(n)
    nh = int(min(40, (SR * 0.45) / freq))
    amps = saw_amps(nh, bright)
    for v in range(voices):
        f = freq * (1 + detune * (v - (voices - 1) / 2))
        ph = vibrato_phase(f, n, rate=5.3 + 0.4 * v, depth=vib, delay=0.15, seed=seed * 7 + v) + v * 1.3
        out += additive(ph, amps, f)
    out /= voices
    e = adsr(n, attack, 0.4, 0.9, release, gate=dur)
    out *= e
    c = cutoff if cutoff else min(1600 + freq * 6, 10000)
    out = lp(out, c, 2)
    out = out + 0.5 * resonator(out, 2800, 2.5)  # violin-family "bridge hill" presence
    bow = hp(noise(n, seed + 11), 3000) * e * 0.01
    return (out + bow) * vel


def low_strings_staccato(freq, dur, vel=0.8, seed=0):
    """Spiccato/marcato low strings for ostinatos."""
    n = int((dur + 0.15) * SR)
    nh = int(min(30, (SR * 0.45) / freq))
    out = np.zeros(n)
    for v in range(3):
        f = freq * (1 + 0.003 * (v - 1))
        ph = 2 * np.pi * f * np.arange(n) / SR + v
        out += additive(ph, saw_amps(nh, 0.9), f)
    out /= 3
    t = np.arange(n) / SR
    e = np.minimum(t / 0.012, 1) * np.exp(-t / max(dur * 0.55, 0.05))
    e *= np.clip((dur + 0.15 - t) / 0.08, 0, 1)
    cutoff = 400 + 2500 * vel * np.exp(-t / 0.12)
    out = tv_lowpass(out * e, cutoff)
    return out * vel * 1.6


def brass(freq, dur, vel=0.8, seed=0, attack=0.05, release=0.25, bright=1.0, voices=2):
    """Brass-like: saw harmonics whose brightness follows the envelope (the filter opens as it gets louder)."""
    n = int((dur + release) * SR)
    t = np.arange(n) / SR
    e = adsr(n, attack, 0.3, 0.75, release, gate=dur)
    # Small pitch scoop at the attack.
    nh = int(min(30, (SR * 0.45) / freq))
    out = np.zeros(n)
    b = (0.25 + 0.75 * e) * bright * (0.6 + 0.5 * vel)
    for v in range(voices):
        f = freq * (1 + 0.0035 * (v - (voices - 1) / 2))
        scoop = 1 - 0.012 * np.exp(-t / 0.04)
        ph = vibrato_phase(f, n, rate=5.0, depth=0.0025, delay=0.4, seed=seed + v) + 2 * np.pi * np.cumsum(f * (scoop - 1)) / SR
        for k in range(1, nh + 1):
            amp = (1.0 / k ** 0.75) * np.exp(-(k - 1) / (1.0 + 12.0 * b))
            out += amp * np.sin(k * ph)
    out /= voices
    out *= e
    out = lp(out, min(9000, 1500 + freq * 10), 2)
    return out * vel * 0.8


def choir(freq, dur, vel=0.5, seed=0, vowel="ah", attack=0.6, release=1.0, voices=4):
    """Soft synthetic choir pad: detuned saws through vowel formant resonators."""
    n = int((dur + release) * SR)
    nh = int(min(45, (SR * 0.45) / freq))
    src = np.zeros(n)
    for v in range(voices):
        f = freq * (1 + 0.006 * (v - (voices - 1) / 2))
        ph = vibrato_phase(f, n, rate=4.8 + 0.3 * v, depth=0.005, delay=0.3, seed=seed * 5 + v)
        src += additive(ph, saw_amps(nh, 1.2), f)
    src /= voices
    formants = {"ah": [(750, 8), (1150, 9), (2600, 12)], "oo": [(320, 7), (800, 8), (2400, 12)],
                "eh": [(500, 8), (1750, 10), (2500, 12)]}[vowel]
    out = sum(resonator(src, f, q) * g for (f, q), g in zip(formants, (1.0, 0.55, 0.25)))
    out += 0.08 * src
    out *= adsr(n, attack, 0.5, 0.95, release, gate=dur)
    breath = bp(noise(n, seed + 9), 1500, 6000, 1) * 0.015 * adsr(n, attack, 0.5, 0.95, release, gate=dur)
    return (lp(out, 5000, 2) * 3.0 + breath) * vel


def bell(freq, dur, vel=0.6, seed=0, decay=2.5):
    """Small bell/glockenspiel: inharmonic partials with individual decays."""
    n = int(dur * SR)
    t = np.arange(n) / SR
    parts = [(1.0, 1.0, 1.0), (2.756, 0.5, 0.55), (5.404, 0.25, 0.35), (8.933, 0.12, 0.2), (0.5, 0.18, 1.3)]
    x = np.zeros(n)
    for ratio, amp, dec in parts:
        f = freq * ratio
        if f > SR * 0.45:
            continue
        x += amp * np.sin(2 * np.pi * f * t + ratio) * np.exp(-t / (decay * dec))
    x *= np.minimum(t / 0.002, 1)
    return x * vel * 0.6


def membrane(f0, dur, vel=0.8, seed=0, decay=0.35, sweep=0.35, modes=(1.0, 1.59, 2.14, 2.3, 2.65),
             noise_amt=0.25, noise_lo=200, noise_hi=3000, noise_decay=0.03):
    """Drum membrane: pitched modes with a downward pitch sweep plus a noise slap."""
    n = int(dur * SR)
    t = np.arange(n) / SR
    bend = 1 + sweep * np.exp(-t / 0.04)
    x = np.zeros(n)
    for i, m in enumerate(modes):
        ph = 2 * np.pi * np.cumsum(f0 * m * bend) / SR
        x += (1.0 / (1 + 1.6 * i)) * np.sin(ph) * np.exp(-t / (decay / (1 + 0.6 * i)))
    nz = bp(noise(n, seed), noise_lo, noise_hi, 1) * np.exp(-t / noise_decay)
    nz /= max(np.max(np.abs(nz)), 1e-9)
    x = x / max(np.max(np.abs(x)), 1e-9) + noise_amt * nz
    x *= np.minimum(t / 0.0015, 1)
    return x * vel


def frame_drum(vel=0.8, seed=0, low=True):
    if low:
        return membrane(72, 1.0, vel, seed, decay=0.38, sweep=0.25, noise_amt=0.18, noise_lo=80, noise_hi=1200)
    return membrane(260, 0.4, vel, seed, decay=0.09, sweep=0.1, noise_amt=0.6, noise_lo=900, noise_hi=6000,
                    noise_decay=0.02)


def hand_drum(vel=0.8, seed=0, stroke="dum"):
    if stroke == "dum":
        return membrane(95, 0.8, vel, seed, decay=0.25, sweep=0.3, noise_amt=0.15, noise_lo=100, noise_hi=1500)
    return membrane(420, 0.25, vel, seed, decay=0.05, sweep=0.05, noise_amt=0.8, noise_lo=1500, noise_hi=8000,
                    noise_decay=0.015)


def taiko(vel=0.9, seed=0, f0=64):
    x = membrane(f0, 2.0, vel, seed, decay=0.6, sweep=0.5, noise_amt=0.3, noise_lo=60, noise_hi=900, noise_decay=0.05)
    return lp(x, 2500, 2)


def timpani(freq, vel=0.8, seed=0, dur=2.5):
    return membrane(freq, dur, vel, seed, decay=1.1, sweep=0.04, modes=(1.0, 1.5, 1.98, 2.44, 2.94),
                    noise_amt=0.12, noise_lo=80, noise_hi=1500)


def shaker(vel=0.4, seed=0, length=0.09):
    n = int(length * SR)
    t = np.arange(n) / SR
    e = np.minimum(t / 0.008, 1) * np.exp(-t / (length * 0.3))
    return hp(noise(n, seed), 5000, 2) * e * vel * 0.4


def tambourine(vel=0.5, seed=0):
    n = int(0.35 * SR)
    t = np.arange(n) / SR
    r = rng(seed)
    x = hp(noise(n, seed), 6000, 2) * np.exp(-t / 0.05) * 0.4
    for f in r.uniform(4500, 9500, 6):
        x += 0.08 * np.sin(2 * np.pi * f * t + r.uniform(0, 6)) * np.exp(-t / r.uniform(0.06, 0.14))
    return x * vel


def cymbal(vel=0.6, seed=0, dur=3.0, swell=False):
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = hp(noise(n, seed), 4000, 2) + 0.4 * bp(noise(n, seed + 1), 2500, 7000, 1)
    r = rng(seed)
    for f in r.uniform(3000, 9000, 10):
        x += 0.05 * np.sin(2 * np.pi * f * t + r.uniform(0, 6))
    if swell:
        e = (t / dur) ** 2.5 * np.clip((dur - t) / 0.05, 0, 1)
    else:
        e = np.minimum(t / 0.003, 1) * np.exp(-t / (dur * 0.3))
    return x * e * vel * 0.25


def boom(vel=0.9, seed=0, f0=42, dur=2.5):
    """Deep cinematic low hit."""
    n = int(dur * SR)
    t = np.arange(n) / SR
    ph = 2 * np.pi * np.cumsum(f0 * (1 + 0.8 * np.exp(-t / 0.05))) / SR
    x = np.sin(ph) * np.exp(-t / (dur * 0.3))
    x += 0.3 * lp(noise(n, seed), 300, 2) * np.exp(-t / 0.08)
    x *= np.minimum(t / 0.002, 1)
    return x * vel


def drone(freq, dur, vel=0.5, seed=0, bright=0.4):
    """Slowly beating low drone for dark moods."""
    n = int(dur * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for v, det in enumerate((-0.003, 0.0, 0.0025)):
        f = freq * (1 + det)
        ph = 2 * np.pi * f * t + v
        out += additive(ph, saw_amps(int(min(24, SR * 0.45 / f)), bright), f)
    out /= 3
    lfo = 0.5 + 0.5 * np.sin(2 * np.pi * t / max(dur, 1) - np.pi / 2)
    out = tv_lowpass(out, 150 + 500 * lfo * bright)
    return out * vel


# ---------------------------------------------------------------------------------------------------- sequencing


class Mix:
    """Stereo buffer with constant-power panning. Times in seconds."""

    def __init__(self, seconds):
        self.buf = np.zeros((int(math.ceil(seconds * SR)) + 1, 2))

    def add(self, x, at, pan=0.0, gain=1.0):
        if x.ndim == 1:
            p = (pan + 1) * np.pi / 4
            x = np.stack([x * math.cos(p), x * math.sin(p)], axis=1)
        i = int(round(at * SR))
        if i < 0:
            x = x[-i:]
            i = 0
        end = min(len(self.buf), i + len(x))
        if end > i:
            self.buf[i:end] += x[:end - i] * gain

    def bus(self):
        return self.buf


class Beat:
    """Beat <-> seconds with gentle seeded humanisation."""

    def __init__(self, bpm, seed=0, swing=0.0, jitter=0.006):
        self.spb = 60.0 / bpm
        self.r = rng(seed)
        self.swing = swing
        self.jitter = jitter

    def t(self, beat, human=True):
        frac = beat % 1.0
        s = beat
        if self.swing and abs(frac - 0.5) < 1e-6:
            s += self.swing
        sec = s * self.spb
        if human:
            sec += self.r.uniform(-self.jitter, self.jitter)
        return max(sec, 0.0)

    def d(self, beats):
        return beats * self.spb

    def vel(self, v, spread=0.08):
        return float(np.clip(v * (1 + self.r.uniform(-spread, spread)), 0.05, 1.2))


def play_line(mix, beat, line, start_beat, inst, pan=0.0, gain=1.0, legato=1.0, octave=0, seed=0, vel=0.75, **kw):
    """line: list of (note or None, beats). Plays it from start_beat; returns the beat after the line."""
    b = start_beat
    for i, (note, length) in enumerate(line):
        if note is not None:
            notes = note if isinstance(note, (list, tuple)) else [note]
            for j, nn in enumerate(notes):
                m = midi(nn) if isinstance(nn, str) else nn
                f = hz(m + 12 * octave)
                x = inst(f, beat.d(length * legato), beat.vel(vel), seed=seed + 31 * i + j, **kw)
                mix.add(x, beat.t(b), pan, gain)
        b += length
    return b


# --------------------------------------------------------------------------------------------------------- reverb


def make_ir(seconds=2.4, predelay=0.02, damping=0.5, seed=1, early=True, width=1.0):
    """Synthetic stereo hall IR: frequency-dependent exponential decay (high bands die faster) + early taps."""
    n = int(seconds * SR)
    t = np.arange(n) / SR
    bands = [(20, 300, 1.15), (300, 1500, 1.0), (1500, 5000, 0.75 - 0.25 * damping), (5000, 16000, 0.45 - 0.2 * damping)]
    ir = np.zeros((n, 2))
    for ch in range(2):
        acc = np.zeros(n)
        for bi, (lo, hi, k) in enumerate(bands):
            nz = bp(noise(n, seed * 10 + ch * 4 + bi), lo, hi, 2)
            t60 = seconds * 0.75 * k
            acc += nz * 10 ** (-3 * t / max(t60, 0.05))
        ir[:, ch] = acc
    side = (ir[:, 0] - ir[:, 1]) * 0.5 * width
    mid = (ir[:, 0] + ir[:, 1]) * 0.5
    ir[:, 0], ir[:, 1] = mid + side, mid - side
    ir *= np.minimum(t / 0.01, 1)[:, None]
    pd = int(predelay * SR)
    ir = np.concatenate([np.zeros((pd, 2)), ir])
    if early:
        r = rng(seed + 99)
        for _ in range(12):
            d = int(r.uniform(0.004, 0.06) * SR) + pd // 2
            g = r.uniform(0.15, 0.5) * (1 - d / (0.08 * SR))
            ir[d, r.integers(0, 2)] += g * 6
    ir /= np.sqrt(np.sum(ir ** 2) / 2)
    return ir


def reverb(x, ir, wet=0.25, dry=1.0):
    """Convolution reverb of a stereo signal (output is longer by the IR length)."""
    if x.ndim == 1:
        x = np.stack([x, x], axis=1)
    n = len(x) + len(ir) - 1
    out = np.zeros((n, 2))
    out[:len(x)] += x * dry
    for ch in range(2):
        out[:, ch] += signal.fftconvolve(x[:, ch], ir[:, ch]) * wet
    return out


def wrap_loop(x, loop_len):
    """Folds everything after loop_len back onto the start: a seamless loop of exactly loop_len samples."""
    y = x[:loop_len].copy()
    rest = x[loop_len:]
    while len(rest):
        m = min(len(rest), loop_len)
        y[:m] += rest[:m]
        rest = rest[m:]
    return y


def crossfade_loop(x, loop_len, xfade):
    """For noise beds: render loop_len + xfade, then equal-power crossfade the tail into the head."""
    y = x[:loop_len].copy()
    tail = x[loop_len:loop_len + xfade]
    k = len(tail)
    w = np.linspace(0, np.pi / 2, k)
    fi, fo = np.sin(w), np.cos(w)
    if y.ndim == 2:
        fi, fo = fi[:, None], fo[:, None]
    y[:k] = y[:k] * fi + tail * fo
    return y


# ------------------------------------------------------------------------------------------------------ mastering


def _k_weight_sos(fs):
    G, fc, Q = 3.999843853973347, 1681.974450955533, 0.7071752369554196
    K = math.tan(math.pi * fc / fs)
    Vh = 10 ** (G / 20)
    Vb = Vh ** 0.4996667741545416
    a0 = 1 + K / Q + K * K
    s1 = [(Vh + Vb * K / Q + K * K) / a0, 2 * (K * K - Vh) / a0, (Vh - Vb * K / Q + K * K) / a0,
          1.0, 2 * (K * K - 1) / a0, (1 - K / Q + K * K) / a0]
    fc2, Q2 = 38.13547087602444, 0.5003270373238773
    K = math.tan(math.pi * fc2 / fs)
    a0 = 1 + K / Q2 + K * K
    s2 = [1.0, -2.0, 1.0, 1.0, 2 * (K * K - 1) / a0, (1 - K / Q2 + K * K) / a0]
    return np.array([s1, s2])


def lufs(x, fs=SR):
    """Integrated loudness (ITU-R BS.1770-4, gated). Mono or stereo."""
    if x.ndim == 1:
        x = x[:, None]
    y = signal.sosfilt(_k_weight_sos(fs), x, axis=0)
    block = int(0.4 * fs)
    hop = int(0.1 * fs)
    if len(y) < block:
        z = np.mean(y ** 2, axis=0)
        return -0.691 + 10 * math.log10(max(np.sum(z), 1e-12))
    zs = []
    for s in range(0, len(y) - block + 1, hop):
        zs.append(np.mean(y[s:s + block] ** 2, axis=0))
    zs = np.array(zs)
    lk = -0.691 + 10 * np.log10(np.maximum(zs.sum(axis=1), 1e-12))
    keep = lk > -70
    if not np.any(keep):
        return -70.0
    rel = -0.691 + 10 * math.log10(zs[keep].sum(axis=1).mean()) - 10
    keep2 = keep & (lk > rel)
    return -0.691 + 10 * math.log10(zs[keep2].sum(axis=1).mean())


def true_peak(x):
    """4x oversampled peak (dBTP approximation)."""
    if x.ndim == 1:
        x = x[:, None]
    up = signal.resample_poly(x, 4, 1, axis=0)
    return db(np.max(np.abs(up)))


def limiter(x, ceiling_db=-1.5, lookahead=0.005, release=0.12, circular=False):
    """Look-ahead peak limiter. With circular=True the gain at the loop seam is continuous."""
    stereo = x.ndim == 2
    pad = int(2.0 * SR) if circular else 0
    if circular:
        xx = np.concatenate([x[-pad:], x, x[:pad]])
    else:
        xx = x
    # True-peak detection: 4x oversampled magnitude, folded back to one value per sample (inter-sample overs count).
    up = np.abs(signal.resample_poly(xx, 4, 1, axis=0))
    up = up[:len(xx) * 4].reshape(len(xx), 4, -1).max(axis=1) if stereo else up[:len(xx) * 4].reshape(len(xx), 4).max(axis=1)
    peak = np.max(up, axis=1) if stereo else up
    peak = np.maximum(peak, np.max(np.abs(xx), axis=1) if stereo else np.abs(xx))
    ceil = undb(ceiling_db)
    req = np.minimum(1.0, ceil / np.maximum(peak, 1e-9))
    la = max(1, int(lookahead * SR))
    from scipy.ndimage import minimum_filter1d, uniform_filter1d
    g = minimum_filter1d(req, size=2 * la + 1, mode="nearest")
    # Release: exponential recovery (vectorised via log-domain running max of the deficit is complex; chunked loop).
    rel = math.exp(-1.0 / (release * SR))
    out = np.empty_like(g)
    cur = 1.0
    gl = g.tolist()
    for i, v in enumerate(gl):
        cur = v if v < cur else v + (cur - v) * rel
        out[i] = cur
    # Box blur of half the hold window: every averaged value is <= the required gain (smooth attack, no overs).
    out = uniform_filter1d(out, size=la, mode="nearest")
    y = xx * (out[:, None] if stereo else out)
    if circular:
        y = y[pad:pad + len(x)]
    return np.clip(y, -ceil, ceil)


def shelf(x, f, gain_db):
    """Gentle high shelf: adds a high-passed copy (gain_db at high frequencies)."""
    return x + (undb(gain_db) - 1) * hp(x, f, 1)


def master(x, target_lufs=-16.0, ceiling_db=-1.5, circular=False, hp_hz=28, presence_db=0.0):
    """High-pass, optional presence shelf, loudness normalisation, then the limiter (loudness re-checked)."""
    pad = int(4.0 * SR) if circular else 0

    if circular:
        # Filters run over [tail of the loop, loop] so their state at the seam matches the end of the loop.
        z = np.concatenate([x[-pad:], x])
        z = hp(z, hp_hz, 2)
        if presence_db:
            z = shelf(z, 3500, presence_db)
        y = z[pad:]
    else:
        y = hp(x, hp_hz, 2)
        if presence_db:
            y = shelf(y, 3500, presence_db)
    for _ in range(3):
        cur = lufs(y)
        y = y * undb(target_lufs - cur)
        y = limiter(y, ceiling_db, circular=circular)
        if abs(lufs(y) - target_lufs) < 0.3:
            break
    return y


def normalize_peak(x, peak_db=-1.0):
    m = np.max(np.abs(x))
    return x * (undb(peak_db) / max(m, 1e-12))


# ------------------------------------------------------------------------------------------------------ analysis


def band_balance(x):
    """Share of energy per band (sub, low, low-mid, mid, high, air) in percent."""
    m = x.mean(axis=1) if x.ndim == 2 else x
    spec = np.abs(np.fft.rfft(m * np.hanning(len(m)))) ** 2
    f = np.fft.rfftfreq(len(m), 1 / SR)
    edges = [(0, 60), (60, 250), (250, 1000), (1000, 4000), (4000, 10000), (10000, SR / 2)]
    tot = spec.sum() + 1e-12
    return [round(100 * spec[(f >= a) & (f < b)].sum() / tot, 1) for a, b in edges]


def seam_report(x):
    """How continuous the loop seam is: jump at the seam vs typical sample steps, and RMS around the seam."""
    m = x.mean(axis=1) if x.ndim == 2 else x
    steps = np.abs(np.diff(m))
    typical = float(np.percentile(steps, 99)) + 1e-12
    jump = float(abs(m[0] - m[-1]))
    w = int(0.05 * SR)
    rms_end = db(np.sqrt(np.mean(m[-w:] ** 2)))
    rms_start = db(np.sqrt(np.mean(m[:w] ** 2)))
    return {"seam_jump_vs_p99_step": round(jump / typical, 3), "rms_end_db": round(float(rms_end), 1),
            "rms_start_db": round(float(rms_start), 1)}


def analyse(x, loop=False):
    rep = {
        "seconds": round(len(x) / SR, 3),
        "lufs": round(lufs(x), 2),
        "peak_dbfs": round(float(db(np.max(np.abs(x)))), 2),
        "true_peak_dbtp": round(float(true_peak(x)), 2),
        "clipped_samples": int(np.sum(np.abs(x) >= 0.9999)),
        "dc": round(float(np.mean(x)), 5),
        "bands_sub_low_lowmid_mid_high_air_pct": band_balance(x),
    }
    if x.ndim == 2:
        mid = x.mean(axis=1)
        side = (x[:, 0] - x[:, 1]) / 2
        rep["stereo_side_to_mid_db"] = round(float(db(np.std(side)) - db(np.std(mid))), 1)
    if loop:
        rep.update(seam_report(x))
    return rep


# ------------------------------------------------------------------------------------------------------------- io


def write_wav(path, x, bits=16):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    x = np.clip(x, -1, 1)
    ch = 1 if x.ndim == 1 else x.shape[1]
    r = rng(12345)
    if bits == 16:
        dither = (r.uniform(-0.5, 0.5, x.shape) + r.uniform(-0.5, 0.5, x.shape)) / 32768.0
        data = np.clip(np.round((x + dither) * 32767), -32768, 32767).astype("<i2")
    else:
        raise ValueError(bits)
    with wave.open(path, "wb") as w:
        w.setnchannels(ch)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())


def read_wav(path):
    with wave.open(path, "rb") as w:
        n = w.getnframes()
        ch = w.getnchannels()
        data = np.frombuffer(w.readframes(n), dtype="<i2").astype(np.float64) / 32768.0
    return data.reshape(-1, ch) if ch > 1 else data


def ffmpeg_path():
    return shutil.which("ffmpeg")


def write_ogg(path, x, quality=7):
    """Ogg Vorbis through a local ffmpeg (libvorbis). Falls back to WAV next to it when ffmpeg is missing."""
    exe = ffmpeg_path()
    if exe is None:
        alt = os.path.splitext(path)[0] + ".wav"
        write_wav(alt, x)
        return alt
    tmp = path + ".tmp.wav"
    write_wav(tmp, x)
    try:
        subprocess.run([exe, "-y", "-loglevel", "error", "-i", tmp, "-c:a", "libvorbis", "-q:a", str(quality),
                        "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:a", "+bitexact", path], check=True)
    finally:
        os.remove(tmp)
    return path


def decode(path):
    """Decodes any file with ffmpeg to float stereo/mono at SR (used to check encoded loops)."""
    exe = ffmpeg_path()
    if path.endswith(".wav") or exe is None:
        return read_wav(path)
    tmp = path + ".dec.wav"
    subprocess.run([exe, "-y", "-loglevel", "error", "-i", path, "-c:a", "pcm_s16le", tmp], check=True)
    try:
        return read_wav(tmp)
    finally:
        os.remove(tmp)


# ------------------------------------------------------------------------------------------------- song rendering


class Song:
    """Several stereo buses, each with its own reverb send, rendered into one seamless loop (or a one-shot)."""

    def __init__(self, seconds, sends):
        self.seconds = seconds
        self.buses = {name: Mix(seconds + 12.0) for name in sends}
        self.sends = dict(sends)

    def add(self, bus, x, at, pan=0.0, gain=1.0):
        self.buses[bus].add(x, at, pan, gain)

    def render(self, ir, loop=True, target_lufs=-16.0, ceiling_db=-2.2, tail=6.0, presence_db=3.0):
        n = max(len(m.buf) for m in self.buses.values())
        dry = np.zeros((n, 2))
        send = np.zeros((n, 2))
        levels = {}
        for name, m in self.buses.items():
            dry[:len(m.buf)] += m.buf
            send[:len(m.buf)] += m.buf * self.sends[name]
            active = m.buf[np.max(np.abs(m.buf), axis=1) > 1e-4]
            levels[name] = round(float(db(np.sqrt(np.mean(active ** 2)))), 1) if len(active) else None
        print("bus rms dB while active (pre-master):", levels)
        wet = np.zeros((n + len(ir) - 1, 2))
        for ch in range(2):
            wet[:, ch] = signal.fftconvolve(send[:, ch], ir[:, ch])
        wet[:n] += dry
        loop_len = int(round(self.seconds * SR))
        if loop:
            y = wrap_loop(wet, loop_len)
            return master(y, target_lufs, ceiling_db, circular=True, presence_db=presence_db)
        end = loop_len + int(tail * SR)
        y = wet[:end]
        y = fade(y, 0.0, 1.5)
        return master(y, target_lufs, ceiling_db, circular=False, presence_db=presence_db)


def spectrogram_png(x, path, height=256, width=1200, fmax=8000):
    """Log-magnitude spectrogram as a greyscale PNG (low frequencies at the bottom) for visual checks."""
    import struct
    import zlib
    m = x.mean(axis=1) if x.ndim == 2 else x
    hop = max(1, len(m) // width)
    win = 2048
    cols = []
    w = np.hanning(win)
    for i in range(width):
        s = i * hop
        seg = m[s:s + win]
        if len(seg) < win:
            seg = np.pad(seg, (0, win - len(seg)))
        sp = np.abs(np.fft.rfft(seg * w))
        cols.append(sp)
    S = np.array(cols).T
    f = np.fft.rfftfreq(win, 1 / SR)
    # log-frequency rows from 40 Hz to fmax
    rows = np.geomspace(40, fmax, height)
    idx = np.clip(np.searchsorted(f, rows), 0, len(f) - 1)
    S = S[idx][::-1]
    L = 20 * np.log10(S + 1e-9)
    L = np.clip((L - (L.max() - 80)) / 80, 0, 1)
    img = (255 * L).astype(np.uint8)
    raw = b"".join(b"\x00" + img[r].tobytes() for r in range(img.shape[0]))
    def chunk(t, d):
        c = struct.pack(">I", len(d)) + t + d
        return c + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", img.shape[1], img.shape[0], 8, 0, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as fh:
        fh.write(png)


def publish(x, out_path, loop, report_dir=None, quality=7):
    """Writes the clip (ogg for stereo music/ambience, wav otherwise), re-decodes it and returns the analysis."""
    import json
    if out_path.endswith(".ogg"):
        written = write_ogg(out_path, x, quality)
    else:
        write_wav(out_path, x)
        written = out_path
    dec = decode(written)
    rep = analyse(dec, loop=loop)
    rep["file"] = os.path.basename(written)
    rep["encoded_samples_match"] = len(dec) == len(x)
    if report_dir:
        name = os.path.splitext(os.path.basename(written))[0]
        spectrogram_png(dec, os.path.join(report_dir, name + "_spectrogram.png"))
        with open(os.path.join(report_dir, name + ".json"), "w", encoding="utf-8") as fh:
            json.dump(rep, fh, indent=1)
    print(json.dumps(rep))
    return rep


def add_line(song, bus, beat, bars, first_bar, beats_per_bar, inst, pan=0.0, gain=1.0, vel=0.7, legato=0.97,
             transpose=0, seed=0, **kw):
    """Plays a melody written per bar ([(note or None, beats), ...] for each bar) starting at first_bar."""
    for k, bar in enumerate(bars):
        pos = (first_bar + k) * beats_per_bar
        for i, (note, length) in enumerate(bar):
            if note is not None:
                notes = note if isinstance(note, (list, tuple)) else (note,)
                for j, nn in enumerate(notes):
                    m = (midi(nn) if isinstance(nn, str) else nn) + transpose
                    x = inst(hz(m), beat.d(length * legato), beat.vel(vel, 0.06),
                             seed=seed + (first_bar + k) * 37 + i * 5 + j, **kw)
                    song.add(bus, x, beat.t(pos), pan, gain)
            pos += length


def strum(song, bus, beat, at_beat, notes, inst, vel=0.6, spread=0.018, ring=1.5, pan=0.0, gain=1.0, seed=0, down=True):
    """Strummed chord: the strings sound one after another (spread seconds apart)."""
    order = notes if down else list(reversed(notes))
    t0 = beat.t(at_beat)
    for i, m in enumerate(order):
        x = inst(hz(m), beat.d(ring), beat.vel(vel * (0.85 + 0.15 * (i == 0)), 0.08), seed=seed + i)
        song.add(bus, x, t0 + i * spread, pan + 0.06 * (i - len(order) / 2) / max(len(order), 1), gain)

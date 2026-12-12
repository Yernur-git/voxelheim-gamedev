"""Animation & Combat Polish: procedurally synthesised combat sounds (original, no samples).

Every sound is generated from noise and oscillators with numpy, so there is no third-party licence:
the output is the project's own work (see LICENSE.md written next to the WAVs). Deterministic (fixed seeds).

Run: python Tools/Audio/artdir_sfx.py Assets/_Project/ArtDirection/Audio/SFX
"""
import os
import sys
import wave

import numpy as np

SR = 44100


def t_axis(dur):
    return np.arange(int(dur * SR)) / SR


def env(t, attack, decay, power=1.0):
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    d = np.exp(-np.clip(t - attack, 0, None) / decay) ** power
    return a * d


def lowpass(x, cutoff):
    """One-pole low-pass; cutoff may be an array (time-varying)."""
    cutoff = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    a = 1.0 - np.exp(-2 * np.pi * cutoff / SR)
    y = np.empty_like(x)
    s = 0.0
    for i in range(len(x)):
        s += a[i] * (x[i] - s)
        y[i] = s
    return y


def bandpass(x, lo, hi):
    return lowpass(x, hi) - lowpass(x, lo)


def noise(n, seed):
    return np.random.default_rng(seed).standard_normal(n)


def whoosh(dur, f_lo, f_hi, peak, seed, body=0.0):
    """Air swoosh: band-limited noise whose band sweeps up and back down around the fastest moment."""
    t = t_axis(dur)
    u = t / dur
    sweep = np.exp(-((u - peak) / 0.16) ** 2)
    hi = f_lo + (f_hi - f_lo) * sweep
    x = bandpass(noise(len(t), seed), hi * 0.35, hi)
    x *= np.exp(-((u - peak) / 0.2) ** 2)
    if body:
        x += body * np.sin(2 * np.pi * (70 + 60 * sweep) * t) * np.exp(-((u - peak) / 0.12) ** 2)
    return x


def thud(dur, f0, f1, decay, seed, click=0.4):
    t = t_axis(dur)
    f = f1 + (f0 - f1) * np.exp(-t / 0.03)
    phase = 2 * np.pi * np.cumsum(f) / SR
    x = np.sin(phase) * env(t, 0.002, decay)
    x += click * lowpass(noise(len(t), seed), 3500) * env(t, 0.0005, 0.012)
    return x


def crunch(dur, seed, bright=4000, decay=0.05):
    t = t_axis(dur)
    n = noise(len(t), seed)
    grains = (np.random.default_rng(seed + 1).random(len(t)) < 0.004).astype(float)
    grains = lowpass(grains * 8, 6000)
    x = (bandpass(n, 300, bright) + grains) * env(t, 0.001, decay)
    return x


def ring(dur, freqs, decay, seed):
    t = t_axis(dur)
    x = np.zeros_like(t)
    rng = np.random.default_rng(seed)
    for k, f in enumerate(freqs):
        x += np.sin(2 * np.pi * f * t + rng.random() * 6.28) * np.exp(-t / (decay / (1 + 0.6 * k))) / (1 + k)
    return x


def mix(*parts):
    n = max(len(p) for p in parts)
    out = np.zeros(n)
    for p in parts:
        out[:len(p)] += p
    return out


def finish(x, gain_db=-3.0, fade=0.01):
    x = x - np.mean(x)
    f = int(fade * SR)
    if f:
        x[-f:] *= np.linspace(1, 0, f)
    peak = np.max(np.abs(x)) or 1.0
    return x / peak * 10 ** (gain_db / 20)


def write(path, x):
    pcm = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


def sounds():
    s = {}
    s["SFX_Swing_Sword"] = finish(whoosh(0.30, 900, 6500, 0.38, 11), -4)
    s["SFX_Swing_Axe"] = finish(whoosh(0.46, 300, 2600, 0.5, 12, body=0.35), -3)
    s["SFX_Swing_Staff"] = finish(whoosh(0.36, 500, 3800, 0.42, 13, body=0.12), -4)
    # sword: a bright slice on top of a short meaty thump
    s["SFX_Hit_Sword"] = finish(mix(thud(0.22, 190, 80, 0.06, 21, 0.6), 0.7 * crunch(0.12, 22, 7000, 0.03),
                                    0.25 * ring(0.25, [2900, 4300], 0.05, 23)), -2)
    # axe: low heavy chop with a splintering crunch
    s["SFX_Hit_Axe"] = finish(mix(thud(0.34, 140, 48, 0.11, 31, 0.8), 0.9 * crunch(0.2, 32, 3000, 0.07)), -1)
    # staff: dull wooden knock
    s["SFX_Hit_Staff"] = finish(mix(thud(0.2, 260, 120, 0.05, 41, 0.3), 0.35 * ring(0.16, [620, 1310], 0.04, 42)), -3)
    # fireball: crackling rising roar on cast, burst on impact
    t = t_axis(0.42)
    crackle = (np.random.default_rng(51).random(len(t)) < 0.01).astype(float) * noise(len(t), 52)
    roar = bandpass(noise(len(t), 53), 150, 300 + 2600 * (t / 0.42))
    s["SFX_Fireball_Cast"] = finish((0.8 * roar + 0.6 * lowpass(crackle, 5000)) * env(t, 0.22, 0.09), -5)
    s["SFX_Fireball_Impact"] = finish(mix(thud(0.4, 120, 40, 0.12, 61, 0.2), 0.9 * crunch(0.35, 62, 2500, 0.12)), -3)
    # heal: soft rising chime cluster with shimmer
    t = t_axis(0.9)
    chime = np.zeros_like(t)
    for k, (f, st) in enumerate(((523.3, 0.0), (659.3, 0.08), (784.0, 0.16), (1046.5, 0.24))):
        tt = np.clip(t - st, 0, None)
        chime += (t >= st) * np.sin(2 * np.pi * f * tt) * np.exp(-tt / 0.35) * (1 - 0.15 * k)
    shimmer = bandpass(noise(len(t), 71), 4000, 9000) * env(t, 0.25, 0.25) * 0.15
    s["SFX_Heal_Cast"] = finish(chime * env(t, 0.01, 0.6) + shimmer, -6)
    s["SFX_Hero_Hurt"] = finish(mix(thud(0.2, 170, 70, 0.05, 81, 0.5), 0.4 * crunch(0.1, 82, 2500, 0.03)), -5)
    return s


LICENSE = """# Voxelheim AD combat sounds - licence

All WAV files in this folder were synthesised by `Tools/Audio/artdir_sfx.py` (noise, oscillators and
filters generated with numpy, fixed random seeds). No recordings, samples, sound libraries or third-party
assets were used, so the sounds are original work of the Voxelheim project and fall under the project's
own licence. They can be regenerated bit-for-bit with:

    python Tools/Audio/artdir_sfx.py Assets/_Project/ArtDirection/Audio/SFX
"""


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    for name, x in sounds().items():
        write(os.path.join(out, name + ".wav"), x)
        print(f"SFX {name} {len(x) / SR:.2f}s")
    with open(os.path.join(out, "LICENSE.md"), "w", encoding="utf-8") as f:
        f.write(LICENSE)


if __name__ == "__main__":
    main()

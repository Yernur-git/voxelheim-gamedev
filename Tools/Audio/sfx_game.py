"""Voxelheim gameplay and interface sound effects for every SoundCueIds cue (mono 44.1 kHz WAV, peaks <= -1 dBFS).

Footsteps (dirt and stone, 4 variations each), jump, land, roll, extra weapon swings, flesh/bone/heavy hits, spell
cast/impact, hero hurt, no-mana fizzle, pickup, coins, level-up jingle, quest update/complete, and the interface set
(click, hover, open, close, error, equip). The Art Direction combat clips (ArtDirection/Audio/SFX) are reused as
extra variations by the cue library; they are not regenerated here. Original synthesis, fixed seeds. Run:
    python Tools/Audio/sfx_game.py Assets/_Project/Audio/SFX [report_dir]
"""
import json
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_kit import (SR, analyse, bell, bp, brass, fade, harp, hp, hz, lp, make_ir, membrane, noise,  # noqa: E402
                       normalize_peak, resonator, reverb, rng, true_peak, undb, write_wav)


def t_of(n):
    return np.arange(n) / SR


def burst(dur, seed, lo, hi, decay, attack=0.001, order=2):
    n = int(dur * SR)
    t = t_of(n)
    x = bp(noise(n, seed), lo, hi, order)
    x /= max(np.max(np.abs(x)), 1e-9)
    return x * np.minimum(t / attack, 1) * np.exp(-t / decay)


def grains(dur, seed, count, lo, hi, gmin=0.002, gmax=0.008, shape=1.5):
    """Many tiny noise grains (gravel, grass, dirt scatter), denser and louder at the start."""
    r = rng(seed)
    n = int(dur * SR)
    out = np.zeros(n)
    for k in range(count):
        at = int((r.uniform(0, 1) ** shape) * n * 0.9)
        m = max(8, int(r.uniform(gmin, gmax) * SR))
        g = burst(m / SR, seed * 97 + k, lo * r.uniform(0.8, 1.2), hi, m / SR * 0.3)
        end = min(n, at + len(g))
        out[at:end] += g[:end - at] * r.uniform(0.2, 1.0) * (1 - at / n)
    return out


def sweep_noise(dur, seed, f_from, f_to, width=0.6, peak=0.5, order=2):
    """Whoosh: a noise band sweeping from f_from to f_to, loudest around `peak` (0..1)."""
    n = int(dur * SR)
    u = np.linspace(0, 1, n)
    out = np.zeros(n)
    src = noise(n, seed)
    steps = 24
    for i in range(steps):
        a, b = i * n // steps, (i + 1) * n // steps
        fc = f_from + (f_to - f_from) * (i + 0.5) / steps
        seg = bp(src[max(0, a - 512):b], fc * (1 - width / 2), fc * (1 + width / 2), order)
        out[a:b] = seg[-(b - a):]
    out /= max(np.std(out), 1e-9)
    env = np.exp(-((u - peak) / 0.22) ** 2)
    return out * env


def mix(*parts):
    n = max(len(p) for p in parts)
    out = np.zeros(n)
    for p in parts:
        out[:len(p)] += p
    return out


def tone(freq, dur, seed=0, harmonics=(1.0,), decay=None, attack=0.005, glide=1.0):
    n = int(dur * SR)
    t = t_of(n)
    f = freq * (1 + (glide - 1) * t / max(dur, 1e-6))
    ph = 2 * np.pi * np.cumsum(f) / SR
    x = sum(a * np.sin((k + 1) * ph) for k, a in enumerate(harmonics))
    e = np.minimum(t / attack, 1)
    if decay:
        e = e * np.exp(-t / decay)
    else:
        e = e * np.clip((dur - t) / 0.02, 0, 1)
    return x * e


def small_room(x, wet=0.12, seconds=0.5, seed=3):
    y = reverb(x, make_ir(seconds, predelay=0.005, damping=0.6, seed=seed, early=True), wet=wet)
    return y.mean(axis=1)


# ------------------------------------------------------------------------------------------------- movement


def footstep_dirt(i):
    r = rng(10 + i)
    thud = membrane(r.uniform(75, 105), 0.16, 0.8, 20 + i, decay=0.035, sweep=0.3, noise_amt=0.3, noise_lo=100,
                    noise_hi=800, noise_decay=0.015)
    crunch = grains(0.12, 30 + i, int(r.integers(30, 50)), 900, 5500) * 1.0
    grass = burst(0.1, 40 + i, 2500, 9000, 0.03) * 0.3
    x = mix(lp(thud, 1500) * 0.55, crunch, grass)
    return fade(x, 0.0005, 0.02)


def footstep_stone(i):
    r = rng(60 + i)
    click = burst(0.02, 70 + i, 1500, 9000, 0.004) * 0.6
    heel = membrane(r.uniform(140, 190), 0.12, 0.7, 80 + i, decay=0.025, sweep=0.15, noise_amt=0.5, noise_lo=400,
                    noise_hi=3000, noise_decay=0.008)
    ring = resonator(burst(0.08, 90 + i, 600, 4000, 0.02), r.uniform(1000, 1400), 8) * 1.6
    scuff = burst(0.09, 95 + i, 2000, 7000, 0.03, attack=0.02) * 0.25
    return fade(small_room(mix(click, heel, ring, scuff), wet=0.1, seed=4 + i), 0.0005, 0.03)


def jump(i):
    push = membrane(90, 0.15, 0.6, 200 + i, decay=0.03, noise_amt=0.4, noise_lo=150, noise_hi=1500)
    cloth = sweep_noise(0.28, 210 + i, 500, 2200, width=0.8, peak=0.35) * 0.35
    grit = grains(0.08, 220 + i, 15, 1500, 5000) * 0.25
    return fade(mix(push * 0.7, cloth, grit), 0.0005, 0.04)


def land(i):
    thud = membrane(62 + 8 * i, 0.35, 1.0, 230 + i, decay=0.07, sweep=0.4, noise_amt=0.35, noise_lo=80, noise_hi=900)
    dirt = grains(0.22, 240 + i, 60, 700, 5000, shape=2.0) * 0.9
    cloth = burst(0.12, 250 + i, 600, 3000, 0.04) * 0.2
    return fade(mix(lp(thud, 1800), dirt, cloth), 0.0005, 0.05)


def roll(i):
    dur = 0.5
    n = int(dur * SR)
    t = t_of(n)
    bumps = sum(np.exp(-((t - c) / 0.05) ** 2) for c in (0.08, 0.22, 0.36))
    body = bp(noise(n, 260 + i), 120, 700, 2)
    body = body / np.std(body) * bumps * 0.25
    cloth = sweep_noise(dur, 270 + i, 700, 1800, width=0.9, peak=0.45) * 0.3
    grit = grains(dur, 280 + i, 40, 1500, 6000, shape=1.0) * 0.25
    return fade(mix(body, cloth, grit), 0.002, 0.06)


# --------------------------------------------------------------------------------------------------- combat


def swing(kind, i):
    r = rng(300 + i + {"sword": 0, "axe": 10, "staff": 20}[kind])
    if kind == "sword":
        w = sweep_noise(0.26, 310 + i, 900, 4200 * r.uniform(0.9, 1.1), width=0.5, peak=0.45)
        ring = tone(r.uniform(2900, 3400), 0.25, harmonics=(1.0, 0.3), decay=0.08) * 0.04
        return fade(mix(w, ring), 0.01, 0.04)
    if kind == "axe":
        w = sweep_noise(0.34, 320 + i, 300, 1600 * r.uniform(0.9, 1.1), width=0.7, peak=0.5)
        hum = tone(r.uniform(85, 110), 0.34, harmonics=(1.0, 0.4)) * np.exp(-((t_of(int(0.34 * SR)) - 0.17) / 0.07) ** 2) * 0.25
        return fade(mix(w, hum), 0.01, 0.05)
    w = sweep_noise(0.3, 330 + i, 500, 2400 * r.uniform(0.9, 1.1), width=0.8, peak=0.5)
    hum = tone(r.uniform(150, 190), 0.3) * np.exp(-((t_of(int(0.3 * SR)) - 0.15) / 0.06) ** 2) * 0.12
    return fade(mix(w, hum), 0.01, 0.05)


def hit_flesh(i):
    r = rng(400 + i)
    thump = membrane(r.uniform(95, 125), 0.25, 1.0, 410 + i, decay=0.05, sweep=0.5, noise_amt=0.3, noise_lo=100, noise_hi=1000)
    slap = burst(0.12, 420 + i, 400, 3000, 0.03) * 1.2
    crack = burst(0.03, 430 + i, 2000, 8000, 0.005) * 0.25
    return fade(mix(lp(thump, 2000), slap, crack), 0.0003, 0.04)


def hit_bone(i):
    r = rng(450 + i)
    crack = burst(0.04, 460 + i, 1500, 9000, 0.006) * 0.7
    clack = mix(resonator(burst(0.1, 470 + i, 500, 5000, 0.02), r.uniform(900, 1200), 10),
                resonator(burst(0.1, 475 + i, 500, 5000, 0.02), r.uniform(1500, 1900), 12) * 0.7) * 2.5
    thud = membrane(130, 0.12, 0.5, 480 + i, decay=0.03, noise_amt=0.2) * 0.4
    return fade(small_room(mix(crack, clack, thud), wet=0.08, seed=7 + i), 0.0003, 0.04)


def hit_heavy(i):
    thump = membrane(78 + 8 * i, 0.5, 1.0, 500 + i, decay=0.1, sweep=0.6, noise_amt=0.5, noise_lo=80, noise_hi=1500)
    crunch = grains(0.2, 510 + i, 70, 500, 4000, shape=2.5) * 1.1
    clang = mix(bell(hz("F#5") * (1 + 0.03 * i), 0.4, 0.3, seed=520 + i, decay=0.15)) * 0.25
    return fade(mix(lp(thump, 2500), crunch, clang), 0.0003, 0.06)


def spell_cast(i):
    dur = 0.7
    n = int(dur * SR)
    t = t_of(n)
    rise = sweep_noise(dur, 600 + i, 500, 4500, width=0.5, peak=0.6) * 0.35
    f = 300 * 2 ** (2.0 * t / dur)
    tone_ = sum(np.sin(2 * np.pi * np.cumsum(f * (1 + d)) / SR) for d in (-0.01, 0.0, 0.012)) / 3
    tone_ *= np.sin(np.pi * t / dur) ** 1.5 * 0.3
    sparkle = np.zeros(n)
    r = rng(610 + i)
    for k in range(10):
        at = r.uniform(0.15, 0.55)
        b = bell(r.uniform(2500, 5000), 0.25, 0.25, seed=620 + k, decay=0.06)
        s = int(at * SR)
        sparkle[s:s + len(b)] += b[:len(sparkle[s:s + len(b)])]
    return fade(small_room(mix(rise, tone_, sparkle), wet=0.2, seed=11), 0.005, 0.08)


def spell_impact(i):
    dur = 0.9
    n = int(dur * SR)
    t = t_of(n)
    src = noise(n, 650 + i)
    cutoff = 300 + 5000 * np.exp(-t / 0.08)
    from audio_kit import tv_lowpass
    blast = tv_lowpass(src, cutoff) * np.exp(-t / 0.18)
    blast /= max(np.max(np.abs(blast)), 1e-9)
    boom_ = membrane(85, dur, 0.9, 660 + i, decay=0.15, sweep=0.8, noise_amt=0.1)
    crackles = grains(0.6, 670 + i, 50, 2000, 8000, shape=1.8) * 0.6
    return fade(mix(blast * 1.0, boom_ * 0.6, crackles), 0.0005, 0.1)


def hero_hurt(i):
    """Body impact plus a short, wordless effort grunt (glottal pulses through 'uh' formants)."""
    dur = 0.32
    n = int(dur * SR)
    t = t_of(n)
    f0 = (135 + 20 * i) * (1 - 0.25 * t / dur)
    ph = np.cumsum(f0) / SR
    pulses = (np.mod(ph, 1.0) < 0.08).astype(float) - 0.08
    voice = resonator(pulses, 620, 6) + 0.7 * resonator(pulses, 1100, 8) + 0.3 * resonator(pulses, 2500, 10)
    voice = lp(voice, 3500) * np.minimum(t / 0.015, 1) * np.exp(-t / 0.09)
    voice /= max(np.max(np.abs(voice)), 1e-9)
    breath = burst(dur, 700 + i, 800, 4000, 0.06, attack=0.01) * 0.2
    hit = membrane(95, 0.2, 0.8, 710 + i, decay=0.04, noise_amt=0.3) * 0.7
    return fade(mix(voice * 0.6, breath, hit), 0.0005, 0.05)


def no_mana(i):
    dur = 0.42
    n = int(dur * SR)
    t = t_of(n)
    f = 520 * 2 ** (-1.0 * t / dur)
    sq = np.sign(np.sin(2 * np.pi * np.cumsum(f) / SR)) * 0.5 + np.sin(2 * np.pi * np.cumsum(f * 1.5) / SR) * 0.3
    sq = lp(sq, 1800) * np.exp(-t / 0.18)
    fizz = grains(dur, 720 + i, 30, 2500, 8000, shape=1.0) * 0.25
    return fade(mix(sq * 0.5, fizz), 0.002, 0.06)


# --------------------------------------------------------------------------------------------- rewards & ui


def pickup(i):
    a, b = (hz("E6"), hz("B6")) if i == 0 else (hz("D6"), hz("A6"))
    x = mix(tone(a, 0.09, harmonics=(1.0, 0.2), decay=0.06, attack=0.003),
            np.concatenate([np.zeros(int(0.06 * SR)), tone(b, 0.2, harmonics=(1.0, 0.2), decay=0.08, attack=0.003)]))
    pop = burst(0.02, 740 + i, 500, 3000, 0.005) * 0.3
    return fade(small_room(mix(x * 0.6, pop), wet=0.15, seed=13), 0.0005, 0.05)


def coins(i):
    r = rng(760 + i)
    dur = 0.55
    n = int(dur * SR)
    out = np.zeros(n)
    for k in range(int(r.integers(4, 7))):
        at = int((r.uniform(0, 0.28) + 0.03 * k) * SR)
        f = r.uniform(2600, 4200)
        c = bell(f, 0.3, r.uniform(0.4, 0.9), seed=770 + i * 10 + k, decay=r.uniform(0.08, 0.15))
        c = mix(c, burst(0.006, 780 + k, 3000, 10000, 0.002) * 0.3)
        out[at:at + len(c)] += c[:len(out[at:at + len(c)])]
    return fade(small_room(out, wet=0.12, seed=17), 0.0005, 0.05)


def chime(notes, spacing, tail, seed, brass_under=None, bells=True):
    dur = spacing * len(notes) + tail
    n = int(dur * SR)
    out = np.zeros(n)
    for k, note in enumerate(notes):
        s = int(k * spacing * SR)
        h = harp(hz(note), tail + 0.3, 0.7, seed=seed + k)
        out[s:s + len(h)] += h[:len(out[s:s + len(h)])] * 0.8
        if bells:
            b = bell(hz(note) * 2, tail, 0.35, seed=seed + 20 + k, decay=0.6)
            out[s:s + len(b)] += b[:len(out[s:s + len(b)])]
    if brass_under:
        for k, note in enumerate(brass_under):
            s = int(spacing * (len(notes) - 1) * SR)
            b = brass(hz(note), tail * 0.6, 0.5, seed=seed + 40 + k, attack=0.08, release=0.4)
            out[s:s + len(b)] += b[:len(out[s:s + len(b)])] * 0.35
    return small_room(out, wet=0.3, seconds=1.2, seed=seed % 7)


def ui_click(i):
    x = mix(resonator(burst(0.03, 800 + i, 1000, 8000, 0.003), 1900 + 250 * i, 6) * 3,
            burst(0.008, 810 + i, 3000, 10000, 0.0015) * 0.3)
    return fade(x, 0.0002, 0.01)


def ui_hover():
    return fade(resonator(burst(0.02, 820, 2000, 9000, 0.002), 3200, 8) * 2, 0.0002, 0.008)


def ui_open():
    w = sweep_noise(0.22, 830, 700, 3200, width=0.7, peak=0.55) * 0.5
    tap = np.concatenate([np.zeros(int(0.15 * SR)), resonator(burst(0.05, 835, 300, 3000, 0.01), 520, 4) * 2.5])
    return fade(mix(w, tap), 0.005, 0.04)


def ui_close():
    w = sweep_noise(0.2, 840, 3000, 700, width=0.7, peak=0.4) * 0.5
    tap = resonator(burst(0.05, 845, 300, 3000, 0.01), 440, 4) * 2.2
    return fade(mix(tap, w), 0.001, 0.04)


def ui_error():
    out = []
    for k, f in enumerate((240, 200)):
        b = resonator(burst(0.12, 850 + k, 150, 2000, 0.02), f * 2, 5) * 2 + tone(f, 0.12, harmonics=(1.0, 0.5, 0.3), decay=0.04) * 0.4
        out.append(lp(b, 2500))
        out.append(np.zeros(int(0.035 * SR)))
    return fade(np.concatenate(out), 0.0005, 0.03)


def ui_equip():
    ring = mix(bell(hz("A5") * 1.07, 0.5, 0.5, seed=860, decay=0.12), bell(hz("E6") * 1.03, 0.4, 0.3, seed=861, decay=0.08))
    strap = burst(0.15, 862, 600, 4000, 0.04, attack=0.01) * 0.25
    clunk = membrane(180, 0.1, 0.5, 863, decay=0.02, noise_amt=0.6, noise_lo=500, noise_hi=4000) * 0.5
    return fade(small_room(mix(clunk, ring * 0.7, strap), wet=0.1, seed=19), 0.0005, 0.05)


def build_all():
    s = {}
    for i in range(4):
        s[f"SFX_Footstep_Dirt_0{i + 1}"] = (footstep_dirt(i), -1.0)
        s[f"SFX_Footstep_Stone_0{i + 1}"] = (footstep_stone(i), -1.0)
    for i in range(2):
        s[f"SFX_Jump_0{i + 1}"] = (jump(i), -1.0)
        s[f"SFX_Land_0{i + 1}"] = (land(i), -1.0)
        s[f"SFX_Roll_0{i + 1}"] = (roll(i), -1.0)
        for kind in ("Sword", "Axe", "Staff"):
            s[f"SFX_Swing_{kind}_Alt{i + 1}"] = (swing(kind.lower(), i), -1.0)
        s[f"SFX_Hit_Heavy_0{i + 1}"] = (hit_heavy(i), -1.0)
        s[f"SFX_Hero_Hurt_0{i + 1}"] = (hero_hurt(i), -1.0)
        s[f"SFX_Pickup_0{i + 1}"] = (pickup(i), -2.0)
        s[f"SFX_UI_Click_0{i + 1}"] = (ui_click(i), -3.0)
    for i in range(3):
        s[f"SFX_Hit_Flesh_0{i + 1}"] = (hit_flesh(i), -1.0)
        s[f"SFX_Hit_Bone_0{i + 1}"] = (hit_bone(i), -1.0)
        s[f"SFX_Coins_0{i + 1}"] = (coins(i), -2.0)
    s["SFX_Spell_Cast_01"] = (spell_cast(0), -1.0)
    s["SFX_Spell_Impact_01"] = (spell_impact(0), -1.0)
    s["SFX_NoMana_01"] = (no_mana(0), -2.0)
    s["SFX_LevelUp"] = (chime(["C5", "E5", "G5", "C6", "E6"], 0.075, 1.4, 900, brass_under=["C4", "G4", "E5"]), -1.0)
    s["SFX_Quest_Update"] = (chime(["G5", "C6"], 0.12, 0.9, 920, bells=True), -2.0)
    s["SFX_Quest_Complete"] = (chime(["C5", "E5", "G5", "C6"], 0.13, 1.3, 940, brass_under=["C4", "E4", "G4"]), -1.0)
    s["SFX_UI_Hover"] = (ui_hover(), -9.0)
    s["SFX_UI_Open"] = (ui_open(), -3.0)
    s["SFX_UI_Close"] = (ui_close(), -3.0)
    s["SFX_UI_Error"] = (ui_error(), -3.0)
    s["SFX_UI_Equip"] = (ui_equip(), -2.0)
    return s


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/SFX"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    results = {}
    for name, (x, peak) in build_all().items():
        x = hp(x - np.mean(x), 55, 2)  # phone speakers: nothing useful below ~60 Hz
        x = normalize_peak(fade(x, 0.0, 0.005), peak)
        x = x * undb(min(0.0, peak - true_peak(x)))  # true (inter-sample) peak at or below the target too
        write_wav(os.path.join(out_dir, name + ".wav"), x)
        rep = analyse(x)
        results[name] = {k: rep[k] for k in ("seconds", "lufs", "peak_dbfs", "true_peak_dbtp", "clipped_samples",
                                             "bands_sub_low_lowmid_mid_high_air_pct")}
        print(name, json.dumps(results[name]))
    if report:
        with open(os.path.join(report, "sfx_report.json"), "w", encoding="utf-8") as fh:
            json.dump(results, fh, indent=1)

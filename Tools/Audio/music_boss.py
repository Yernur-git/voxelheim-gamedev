"""Boss theme "Warchief's Fury": driving battle music (A minor, 4/4, 144 bpm, 40 bars, ~67 s seamless loop).

Relentless low-string ostinato and taiko drums, brass stabs and a brass battle tune, a high-string climax, then a
drums-and-choir breakdown that builds (timpani roll, cymbal swell) straight back into the top. Original composition
and synthesis. Run:
    python Tools/Audio/music_boss.py Assets/_Project/Audio/Music [report_dir]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_kit import (Beat, Song, add_line, bass_note, boom, brass, choir, cymbal, frame_drum, hz,  # noqa: E402
                       low_strings_staccato, make_ir, publish, shaker, strings, taiko, timpani, voicing)

BPM = 144
BEATS = 4
CHORDS = [
    "Am", "Am", "F", "G", "Am", "Am", "F", "E",
    "Dm", "Am", "F", "E", "Dm", "Am", "Bb", "E",
    "Am", "G", "F", "E", "Am", "G", "F", "E",
    "F", "G", "Am", "Am", "F", "G", "E", "E",
    "Am", "Am", "Am", "Am", "F", "G", "E", "E",
]
TUNE = [
    [("A4", 1.5), ("B4", 0.5), ("C5", 1), ("E5", 1)], [("D5", 2), ("B4", 1), ("G4", 1)],
    [("C5", 1.5), ("A4", 0.5), ("F4", 1), ("A4", 1)], [("B4", 2), ("G#4", 2)],
    [("A4", 1), ("C5", 1), ("E5", 1), ("A5", 1)], [("G5", 1.5), ("F5", 0.5), ("E5", 1), ("D5", 1)],
    [("C5", 1), ("D5", 1), ("E5", 1), ("F5", 1)], [("E5", 4)],
]
CLIMAX = [
    [("F5", 2), ("A5", 2)], [("G5", 2), ("B5", 2)], [("C6", 3), ("B5", 0.5), ("A5", 0.5)], [("E5", 4)],
    [("F5", 1), ("E5", 1), ("D5", 1), ("C5", 1)], [("D5", 1), ("C5", 1), ("B4", 1), ("D5", 1)], [("E5", 4)],
    [("G#5", 2), ("B5", 2)],
]
STABS = [(0, 1.0), (1.5, 0.7), (3.0, 0.8)]


def horn(freq, dur, vel=0.8, seed=0):
    return brass(freq, dur, vel, seed=seed, attack=0.04, release=0.25, bright=1.0, voices=3)


def stab(freq, dur, vel=0.8, seed=0):
    return brass(freq, min(dur, 0.22), vel, seed=seed, attack=0.015, release=0.12, bright=1.1, voices=3)


def violins(freq, dur, vel=0.6, seed=0):
    return strings(freq, dur, vel, seed=seed, attack=0.08, release=0.35, voices=5, bright=1.0, vib=0.006)


def build():
    beat = Beat(BPM, seed=51, jitter=0.004)
    seconds = beat.d(len(CHORDS) * BEATS)
    song = Song(seconds, {"ost": 0.12, "brass": 0.25, "lead": 0.28, "choir": 0.45, "perc": 0.12})

    for b, sym in enumerate(CHORDS):
        start = b * BEATS
        section = b // 8
        breakdown = section == 4 and b < 36
        root = bass_note(sym, 40)
        # Ostinato: low strings on every eighth (silent in the breakdown).
        if not breakdown:
            pattern = [0, 0, 12, 0, 0, 7, 0, 12] if section != 3 else [0, 12, 0, 7, 0, 12, 0, 3 if "m" in sym else 4]
            for e, iv in enumerate(pattern):
                vel = 0.8 if e in (0, 3, 6) else 0.5
                x = low_strings_staccato(hz(root + iv), beat.d(0.42), vel, seed=b * 8 + e)
                song.add("ost", x, beat.t(start + e * 0.5), pan=-0.15, gain=0.6)
            if section >= 1:
                for e in range(8):
                    m = voicing(sym, 57, 2)[e % 2]
                    x = low_strings_staccato(hz(m), beat.d(0.3), 0.32 + 0.1 * (e % 4 == 0), seed=b * 16 + e)
                    song.add("ost", x, beat.t(start + e * 0.5), pan=0.3, gain=0.4)
        # Drums: taiko 3+3+2, booms on the down beat of every second bar, frame hits on 2 and 4.
        for e in (0, 3, 6) + ((4,) if section in (1, 2, 3) else ()):
            song.add("perc", taiko(beat.vel(0.85 if e == 0 else 0.6), seed=b * 4 + e), beat.t(start + e * 0.5), -0.05, 0.65)
        if b % 2 == 0:
            song.add("perc", boom(0.6, seed=b, f0=48, dur=1.5), beat.t(start), 0.0, 0.3)
        if section >= 1 and not breakdown:
            for q in (1, 3):
                song.add("perc", frame_drum(beat.vel(0.55), seed=b * 7 + q, low=False), beat.t(start + q), 0.2, 0.6)
        if section in (2, 3):
            for e in range(8):
                song.add("perc", shaker(beat.vel(0.35 if e % 2 else 0.2), seed=b * 8 + e), beat.t(start + e * 0.5), 0.45, 0.55)
        if breakdown:
            for q in (2, 2.5):
                song.add("perc", taiko(beat.vel(0.45), seed=b * 9 + int(q * 2), f0=70), beat.t(start + q), 0.3, 0.5)
        # Brass stabs (sections 1 and 2, every other bar) and the choir pad.
        if section in (0, 1) and b % 2 == 1:
            for at, v in STABS:
                for k, m in enumerate(voicing(sym, 57, 3)):
                    song.add("brass", stab(hz(m), beat.d(0.5), v, seed=b * 11 + k), beat.t(start + at), -0.3 + 0.3 * k, 0.4)
        if section in (2, 3, 4):
            for k, m in enumerate(voicing(sym, 60, 3)):
                song.add("choir", choir(hz(m), beat.d(4.0), vel=0.11 if not breakdown else 0.18, seed=b * 3 + k, vowel="ah",
                                        attack=0.25, release=0.5), beat.t(start, False), pan=-0.5 + 0.5 * k)
        if section in (2, 3) or b >= 36:
            for k, m in enumerate(voicing(sym, 52, 3)):
                song.add("lead", strings(hz(m), beat.d(4.0), 0.09, seed=b * 5 + k, attack=0.2, release=0.4, voices=3),
                         beat.t(start, False), pan=0.4 - 0.4 * k)
        # Timpani on section starts.
        if b % 8 == 0:
            song.add("perc", timpani(hz(bass_note(sym, 40)), beat.vel(0.85), seed=b), beat.t(start), 0.0, 0.6)

    # Build-up into the loop: timpani roll and a cymbal swell over the last two bars, a crash at the top.
    last = (len(CHORDS) - 2) * BEATS
    for i in range(16):
        song.add("perc", timpani(hz("E2"), 0.25 + 0.035 * i, seed=200 + i, dur=0.6), beat.t(last + i * 0.5), 0.0, 0.55)
    song.add("perc", cymbal(0.8, seed=300, dur=beat.d(8), swell=True), beat.t(last, False), 0.0, 0.5)
    song.add("perc", cymbal(0.7, seed=301, dur=3.0), 0.0, 0.1, 0.4)
    song.add("perc", cymbal(0.55, seed=302, dur=2.5), beat.t(16 * BEATS), -0.1, 0.35)

    add_line(song, "brass", beat, TUNE, 16, BEATS, horn, pan=-0.1, gain=0.55, vel=0.8)
    add_line(song, "brass", beat, TUNE, 16, BEATS, horn, pan=0.15, gain=0.35, vel=0.6, transpose=-12)
    add_line(song, "lead", beat, CLIMAX, 24, BEATS, violins, pan=0.1, gain=0.6, vel=0.55)
    add_line(song, "brass", beat, [[(n, 0.5), (None, l - 0.5)] for bar in CLIMAX for (n, l) in bar[:1]], 24, BEATS, stab,
             pan=-0.25, gain=0.45, vel=0.8, transpose=-12)

    ir = make_ir(1.8, predelay=0.015, damping=0.45, seed=11)
    return song.render(ir, loop=True)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Music"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Music_Boss_Fury.ogg"), loop=True, report_dir=report)

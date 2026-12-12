"""Village theme "Hearth and Harvest": calm pastoral piece (F major, 4/4, 80 bpm, 24 bars, ~72 s seamless loop).

Harp arpeggios and a soft string bed; the flute sings the main tune, a solo fiddle takes the middle section, a hand
drum and a shaker keep a gentle pulse. Original composition and synthesis. Run:
    python Tools/Audio/music_village.py Assets/_Project/Audio/Music [report_dir]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_kit import (Beat, Song, add_line, bass_note, flute, hand_drum, harp, hz, make_ir, publish, shaker,  # noqa: E402
                       strings, voicing)

BPM = 80
BEATS = 4
CHORDS = [
    "F", "C/E", "Dm", "Bb", "F", "Gm", "C", "C",
    "Dm", "Am", "Bb", "F", "Gm", "Bb", "C", "C",
    "F", "C/E", "Dm", "Bb", "Gm", "C", "F", "C",
]
TUNE_A = [
    [("A4", 2), ("C5", 1), ("A4", 1)], [("G4", 3), ("E4", 1)], [("F4", 1), ("A4", 1), ("D5", 2)],
    [("D5", 1.5), ("C5", 0.5), ("Bb4", 2)], [("A4", 2), ("C5", 1), ("F5", 1)], [("D5", 2), ("Bb4", 1), ("G4", 1)],
    [("A4", 1), ("G4", 1), ("E4", 1), ("G4", 1)], [("C5", 3), (None, 1)],
]
TUNE_B = [
    [("F5", 2), ("E5", 1), ("D5", 1)], [("C5", 2), ("A4", 2)], [("Bb4", 1), ("C5", 1), ("D5", 1), ("F5", 1)],
    [("C5", 4)], [("Bb4", 1.5), ("A4", 0.5), ("G4", 1), ("Bb4", 1)], [("D5", 2), ("C5", 1), ("Bb4", 1)],
    [("A4", 1), ("Bb4", 1), ("C5", 1), ("E5", 1)], [("G5", 3), (None, 1)],
]
TUNE_A2 = TUNE_A[:4] + [
    [("D5", 2), ("Bb4", 1), ("G4", 1)], [("A4", 1), ("G4", 1), ("E4", 1), ("G4", 1)],
    [("C5", 1), ("A4", 1), ("G4", 1), ("F4", 1)], [("E4", 2), ("G4", 2)],
]


def fiddle(freq, dur, vel=0.6, seed=0):
    return strings(freq, dur, vel, seed=seed, attack=0.09, release=0.35, voices=1, vib=0.007, bright=1.0)


def build():
    beat = Beat(BPM, seed=21, jitter=0.006)
    seconds = beat.d(len(CHORDS) * BEATS)
    song = Song(seconds, {"harp": 0.28, "lead": 0.3, "bed": 0.4, "perc": 0.12})

    for b, sym in enumerate(CHORDS):
        start = b * BEATS
        bass = bass_note(sym, 41)
        v = voicing(sym, 64, 3)
        pattern = [bass, v[0], v[1], v[2], v[0] + 12, v[2], v[1], v[0]]
        if b % 4 == 3:
            pattern = [bass, v[0], v[1], v[2], v[0] + 12, v[1] + 12, v[2] + 12, v[0] + 24]
        for i, m in enumerate(pattern):
            vel = 0.75 if i == 0 else 0.42 + 0.08 * (i == 4)
            x = harp(hz(m), beat.d(4.0 if i == 0 else 2.2), beat.vel(vel, 0.1), seed=b * 19 + i)
            song.add("harp", x, beat.t(start + i * 0.5), pan=-0.3 + 0.08 * i, gain=1.2)

        # String bed: whole-bar chord, quiet.
        for k, m in enumerate(voicing(sym, 58, 3)):
            pad = strings(hz(m), beat.d(4.0), vel=0.06, seed=b * 3 + k, attack=0.9, release=1.1, voices=3, bright=0.7)
            song.add("bed", pad, beat.t(start, False), pan=0.4 - 0.4 * k)
        cello = strings(hz(bass_note(sym, 36)), beat.d(4.0), vel=0.25, seed=b + 400, attack=0.4, release=0.8,
                        voices=2, bright=0.6, cutoff=1300)
        song.add("bed", cello, beat.t(start, False), pan=-0.1)

        # Gentle percussion.
        song.add("perc", hand_drum(beat.vel(0.38), seed=b, stroke="dum"), beat.t(start), pan=0.15, gain=1.0)
        song.add("perc", hand_drum(beat.vel(0.2), seed=b + 60, stroke="tek"), beat.t(start + 2.5), pan=0.3, gain=0.7)
        if 8 <= b:
            for e in range(8):
                if e % 2 == 1:
                    song.add("perc", shaker(beat.vel(0.25 if e != 5 else 0.32), seed=b * 8 + e), beat.t(start + e * 0.5),
                             pan=0.45, gain=0.9)

    add_line(song, "lead", beat, TUNE_A, 0, BEATS, flute, pan=0.1, gain=0.3, vel=0.55)
    add_line(song, "lead", beat, TUNE_B, 8, BEATS, fiddle, pan=0.15, gain=0.6, vel=0.5)
    add_line(song, "lead", beat, TUNE_A2, 16, BEATS, flute, pan=0.1, gain=0.32, vel=0.58)

    ir = make_ir(2.2, predelay=0.022, damping=0.55, seed=5)
    return song.render(ir, loop=True)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Music"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Music_Village_Hearth.ogg"), loop=True, report_dir=report)

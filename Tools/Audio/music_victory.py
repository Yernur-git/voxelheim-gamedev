"""Victory fanfare "Dawn over Voxelheim" (C major, 100 bpm, ~9 s, plays once).

Triplet brass call, a rising horn line over C - F - G, then a full C major chord with timpani roll, harp sweep and a
cymbal crash ringing out. Original composition and synthesis. Run:
    python Tools/Audio/music_victory.py Assets/_Project/Audio/Music [report_dir]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_kit import (Beat, Song, brass, choir, cymbal, harp, hz, make_ir, midi, publish, strings, timpani,  # noqa: E402
                       voicing)

BPM = 100
LEAD = [  # (beat, beats, note)
    (0.0, 0.3, "G4"), (1 / 3, 0.3, "G4"), (2 / 3, 0.3, "G4"), (1.0, 1.4, "C5"), (2.5, 0.5, "D5"), (3.0, 1.0, "E5"),
    (4.0, 1.0, "G5"), (5.0, 2 / 3, "A5"), (5 + 2 / 3, 2 / 3, "G5"), (6 + 1 / 3, 2 / 3, "F5"), (7.0, 4.5, "G5"),
]
CHORDS = [(1.0, 3.0, "C"), (4.0, 1.0, "F"), (5.0, 2.0, "G"), (7.0, 4.5, "C")]


def build():
    beat = Beat(BPM, seed=61, jitter=0.003)
    total_beats = 11.5
    seconds = beat.d(total_beats)
    song = Song(seconds, {"brass": 0.3, "str": 0.4, "perc": 0.2, "harp": 0.35})

    for i, (at, length, note) in enumerate(LEAD):
        song.add("brass", brass(hz(note), beat.d(length), 0.85, seed=i, attack=0.03, release=0.5, bright=1.05, voices=3),
                 beat.t(at), -0.05, 0.6)
        song.add("brass", brass(hz(note) / 2, beat.d(length), 0.6, seed=i + 40, attack=0.04, release=0.5, voices=2),
                 beat.t(at), 0.2, 0.35)
    for i, (at, length, sym) in enumerate(CHORDS):
        for k, m in enumerate(voicing(sym, 55, 4)):
            song.add("brass", brass(hz(m), beat.d(length * 0.95), 0.55, seed=i * 7 + k, attack=0.05, release=0.8, voices=2),
                     beat.t(at), -0.4 + 0.27 * k, 0.28)
        for k, m in enumerate(voicing(sym, 67, 3)):
            song.add("str", strings(hz(m), beat.d(length), 0.16, seed=i * 5 + k, attack=0.15, release=1.2, voices=4),
                     beat.t(at, False), 0.4 - 0.4 * k)
        low = voicing(sym, 40, 1)[0]
        song.add("str", strings(hz(low), beat.d(length), 0.3, seed=i + 90, attack=0.08, release=1.2, voices=2, cutoff=1500),
                 beat.t(at, False), 0.0)
        song.add("perc", timpani(hz(low if low < midi("G2") + 1 else low - 12), 0.8, seed=i), beat.t(at), 0.0, 0.6)
    for k, m in enumerate(voicing("C", 64, 4)):
        song.add("str", choir(hz(m), beat.d(4.5), 0.3, seed=k, vowel="ah", attack=0.3, release=1.5), beat.t(7.0, False),
                 -0.4 + 0.27 * k, 0.6)

    # Timpani roll into the final chord, harp sweep, crash.
    for i in range(12):
        song.add("perc", timpani(hz("G2"), 0.2 + 0.05 * i, seed=100 + i, dur=0.5), beat.t(5.0 + i * 1 / 6), 0.0, 0.5)
    sweep = [m for m in range(midi("C4"), midi("C7") + 1) if m % 12 in (0, 4, 7)]
    for i, m in enumerate(sweep):
        song.add("harp", harp(hz(m), 2.5, 0.6, seed=200 + i), beat.t(6.0) + i * 0.035, -0.5 + i / len(sweep), 1.3)
    song.add("perc", cymbal(0.9, seed=7, dur=4.5), beat.t(7.0), 0.0, 0.55)
    song.add("perc", cymbal(0.4, seed=8, dur=beat.d(2), swell=True), beat.t(5.0, False), 0.0, 0.4)

    ir = make_ir(2.4, predelay=0.02, damping=0.5, seed=13)
    return song.render(ir, loop=False, tail=2.2)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Music"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Music_Victory_Fanfare.ogg"), loop=False, report_dir=report)

"""Dungeon theme "The Ruins Breathe": tense, sparse underground music (C minor/Phrygian, 60 bpm, 16 bars, 64 s loop).

Breathing low drones (C and G) swell and fade, dark string chords move by semitones (Cm - Db - Ab - G), a distant
"oo" choir rises twice, deep booms and a faint heartbeat mark time, and a lonely bell figure echoes in a long cave
reverb. Original composition and synthesis. Run:
    python Tools/Audio/music_dungeon.py Assets/_Project/Audio/Music [report_dir]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_kit import (Beat, Song, bell, boom, choir, drone, frame_drum, harp, hz, low_strings_staccato, make_ir,  # noqa: E402
                       publish, strings, voicing)

BPM = 60
BEATS = 4
BARS = 16
# One chord per two bars.
CHORDS = ["Cm", "Db", "Cm", "Ab", "Fm", "Db", "Cm", "G"]
BELL = [  # (bar, beat, note): a sparse, echoing figure
    (0, 1.0, "C5"), (0, 2.5, "Eb5"), (1, 0.5, "D5"), (1, 3.0, "G4"),
    (4, 2.0, "Ab4"), (4, 3.5, "G4"), (5, 1.0, "Db5"), (5, 3.0, "C5"),
    (8, 1.0, "C5"), (8, 2.5, "Eb5"), (9, 0.5, "F5"), (9, 2.0, "Db5"), (9, 3.5, "C5"),
    (12, 2.0, "G4"), (12, 3.0, "Ab4"), (13, 1.0, "B4"), (13, 3.5, "C5"),
]


def build():
    beat = Beat(BPM, seed=41, jitter=0.01)
    seconds = beat.d(BARS * BEATS)
    song = Song(seconds, {"drone": 0.35, "str": 0.45, "choir": 0.6, "perc": 0.3, "bell": 0.75})

    # Breathing drones: overlapping 12 s swells every 8 s on C2/G2, an octave C1 rumble under them.
    for k in range(8):
        at = k * 8.0
        note = "C2" if k % 2 == 0 else "G1"
        song.add("drone", drone(hz(note), 12.0, 0.5, seed=k, bright=0.45), at, pan=-0.2 + 0.4 * (k % 2), gain=0.9)
        song.add("drone", drone(hz("C1"), 12.0, 0.35, seed=k + 20, bright=0.2), at + 4.0, pan=0.0, gain=0.8)

    for c, sym in enumerate(CHORDS):
        start = c * 2 * BEATS
        for k, m in enumerate(voicing(sym, 55, 3)):
            x = strings(hz(m), beat.d(8.0), vel=0.12, seed=c * 3 + k, attack=2.5, release=2.5, voices=4, bright=0.5,
                        vib=0.003, cutoff=1800)
            song.add("str", x, beat.t(start, False), pan=-0.5 + 0.5 * k)
        low = voicing(sym, 40, 1)[0]
        song.add("str", strings(hz(low), beat.d(8.0), vel=0.22, seed=c + 50, attack=1.5, release=2.0, voices=2,
                                bright=0.5, cutoff=900), beat.t(start, False), pan=0.0)
        if c in (2, 6):
            for k, m in enumerate(voicing(sym, 62, 3)):
                song.add("choir", choir(hz(m), beat.d(7.0), vel=0.16, seed=c * 5 + k, vowel="oo", attack=2.5, release=2.5),
                         beat.t(start + 0.5, False), pan=-0.4 + 0.4 * k)

    # Deep booms every two bars, a heartbeat in the second half, a creeping low-string pulse before the turnaround.
    for b in range(0, BARS, 2):
        song.add("perc", boom(0.75, seed=b, f0=48), beat.t(b * BEATS), pan=0.0, gain=0.7)
    for b in range(8, 14):
        for q, v in ((0, 0.4), (0.35, 0.28)):
            song.add("perc", frame_drum(beat.vel(v), seed=b * 2 + int(q * 10)), beat.t(b * BEATS + 2 + q), 0.1, 0.55)
    for b in (6, 7, 14, 15):
        for e in range(8):
            vel = 0.25 + 0.04 * e
            note = "C2" if b in (6, 14) else "G1"
            x = low_strings_staccato(hz(note), beat.d(0.35), vel, seed=b * 8 + e)
            song.add("perc", x, beat.t(b * BEATS + e * 0.5), -0.15, 0.55)

    for i, (bar, at, note) in enumerate(BELL):
        song.add("bell", bell(hz(note), 4.0, 0.3, seed=i, decay=2.2), beat.t(bar * BEATS + at), pan=0.5 - (i % 3) * 0.4, gain=0.5)
        song.add("bell", harp(hz(note) / 2, 3.0, 0.3, seed=i + 100), beat.t(bar * BEATS + at), pan=-0.3, gain=0.35)

    ir = make_ir(4.2, predelay=0.04, damping=0.6, seed=9)
    return song.render(ir, loop=True, presence_db=1.5)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Music"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Music_Dungeon_Ruins.ogg"), loop=True, report_dir=report)

"""Overworld theme "Roads of Voxelheim": adventurous travelling music (D minor / F major, 4/4, 108 bpm, 32 bars,
~71 s seamless loop).

A galloping low-string ostinato (3+3+2) and frame drums drive it; horns state the heroic tune, flute and strings
answer, and the last section turns to F major before the A-major turnaround back to the start. Original composition
and synthesis. Run:
    python Tools/Audio/music_overworld.py Assets/_Project/Audio/Music [report_dir]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_kit import (Beat, Song, add_line, bass_note, brass, cymbal, flute, frame_drum, hand_drum, hz,  # noqa: E402
                       low_strings_staccato, lute, make_ir, publish, shaker, strings, strum, tambourine, timpani,
                       voicing)

BPM = 108
BEATS = 4
CHORDS = [
    "Dm", "Bb", "F", "C", "Dm", "Bb", "C", "A",
    "Bb", "C", "Dm", "F", "Gm", "Bb", "C", "C",
    "Dm", "Bb", "F", "C", "Dm", "Bb", "C", "A",
    "F", "C", "Dm", "Bb", "F", "C", "Bb", "A",
]
HORN = [
    [("D4", 1.5), ("A4", 0.5), ("A4", 2)], [("Bb4", 1), ("A4", 1), ("G4", 1), ("F4", 1)],
    [("A4", 1.5), ("F4", 0.5), ("C5", 2)], [("C5", 1), ("Bb4", 1), ("A4", 1), ("G4", 1)],
    [("D5", 1.5), ("C5", 0.5), ("A4", 2)], [("Bb4", 1), ("D5", 1), ("F5", 2)],
    [("E5", 1), ("D5", 1), ("C5", 1), ("E5", 1)], [("E5", 3), ("C#5", 1)],
]
FLUTE_B = [
    [("F5", 2), ("D5", 2)], [("E5", 2), ("C5", 2)], [("D5", 1), ("F5", 1), ("A5", 2)], [("G5", 1), ("F5", 1), ("C5", 2)],
    [("D5", 1), ("G5", 1), ("Bb5", 2)], [("A5", 1), ("G5", 1), ("F5", 2)], [("E5", 1), ("F5", 1), ("G5", 1), ("E5", 1)],
    [("C5", 3), (None, 1)],
]
FINALE = [
    [("C5", 2), ("F5", 2)], [("E5", 2), ("G5", 2)], [("F5", 1.5), ("E5", 0.5), ("D5", 2)], [("D5", 1), ("F5", 1), ("Bb5", 2)],
    [("A5", 2), ("F5", 1), ("C5", 1)], [("G5", 2), ("E5", 1), ("C5", 1)], [("D5", 1), ("F5", 1), ("D5", 1), ("Bb4", 1)],
    [("C#5", 2), ("E5", 2)],
]
GALLOP = [0, 3, 6]  # eighth positions of the 3+3+2 accents


def horn(freq, dur, vel=0.7, seed=0):
    return brass(freq, dur, vel, seed=seed, attack=0.06, release=0.3, bright=0.85)


def violins(freq, dur, vel=0.6, seed=0):
    return strings(freq, dur, vel, seed=seed, attack=0.12, release=0.4, voices=4, bright=0.95)


def build():
    beat = Beat(BPM, seed=31, jitter=0.005)
    seconds = beat.d(len(CHORDS) * BEATS)
    song = Song(seconds, {"ost": 0.15, "brass": 0.3, "lead": 0.3, "pad": 0.4, "perc": 0.1, "lute": 0.18})

    for b, sym in enumerate(CHORDS):
        start = b * BEATS
        section = b // 8
        root = bass_note(sym, 38)
        # Galloping ostinato: low strings on every eighth, accents 3+3+2.
        for e in range(8):
            m = root + (12 if e == 7 else 7 if e in (2, 5) else 0)
            vel = 0.75 if e in GALLOP else 0.42
            if section == 0 and b < 2:
                vel *= 0.75
            x = low_strings_staccato(hz(m), beat.d(0.45), vel, seed=b * 8 + e)
            song.add("ost", x, beat.t(start + e * 0.5), pan=-0.2, gain=0.55)
        # Frame drums.
        for e in GALLOP:
            song.add("perc", frame_drum(beat.vel(0.6 if e == 0 else 0.45), seed=b * 3 + e), beat.t(start + e * 0.5), 0.05, 0.6)
        if b >= 2:
            for q in (1, 3):
                song.add("perc", frame_drum(beat.vel(0.32), seed=b * 5 + q, low=False), beat.t(start + q), 0.25, 0.45)
        if section >= 1:
            for e in range(8):
                song.add("perc", shaker(beat.vel(0.3 if e % 2 else 0.18), seed=b * 8 + e), beat.t(start + e * 0.5), 0.5, 0.5)
        if section == 3:
            for q in (1, 3):
                song.add("perc", tambourine(beat.vel(0.35), seed=b * 2 + q), beat.t(start + q), -0.4, 0.45)
        # Lute strums on the off-beats for drive.
        notes = voicing(sym, 57, 4)
        for at, down in ((0, True), (1.5, False), (2.5, True)):
            strum(song, "lute", beat, start + at, notes, lute, vel=0.38, ring=1.0, pan=0.35, gain=0.55, seed=b * 9 + int(at * 2), down=down)
        # Pad.
        for k, m in enumerate(voicing(sym, 60, 3)):
            pad = strings(hz(m), beat.d(4.0), vel=0.07 if section != 3 else 0.09, seed=b * 4 + k, attack=0.5, release=0.8,
                          voices=3, bright=0.8)
            song.add("pad", pad, beat.t(start, False), pan=-0.45 + 0.45 * k)
        # Timpani on section starts and the turnaround.
        if b % 8 == 0:
            song.add("perc", timpani(hz(bass_note(sym, 38)), beat.vel(0.7), seed=b), beat.t(start), 0.0, 0.55)
        if b % 8 == 7:
            for k, q in enumerate((2, 2.5, 3, 3.5)):
                song.add("perc", timpani(hz("A2"), beat.vel(0.35 + 0.08 * k), seed=b * 4 + k, dur=0.8), beat.t(start + q), 0.0, 0.5)

    # Cymbal swells into the B section, the finale and back to the top.
    for bar in (8, 24, 32):
        song.add("perc", cymbal(0.6, seed=bar, dur=beat.d(4), swell=True), beat.t((bar - 1) * BEATS, False), 0.0, 0.5)
        if bar < 32:
            song.add("perc", cymbal(0.5, seed=bar + 1, dur=2.5), beat.t(bar * BEATS), 0.2, 0.35)

    add_line(song, "brass", beat, HORN, 0, BEATS, horn, pan=-0.15, gain=0.5, vel=0.62)
    add_line(song, "lead", beat, FLUTE_B, 8, BEATS, flute, pan=0.2, gain=0.42, vel=0.6)
    add_line(song, "lead", beat, FLUTE_B, 8, BEATS, violins, pan=-0.2, gain=0.45, vel=0.35, transpose=-12)
    add_line(song, "brass", beat, HORN, 16, BEATS, horn, pan=-0.15, gain=0.55, vel=0.7)
    add_line(song, "lead", beat, HORN, 16, BEATS, violins, pan=0.25, gain=0.4, vel=0.35, transpose=12)
    add_line(song, "brass", beat, FINALE, 24, BEATS, horn, pan=-0.1, gain=0.42, vel=0.7, transpose=-12)
    add_line(song, "lead", beat, FINALE, 24, BEATS, violins, pan=0.2, gain=0.5, vel=0.45)

    ir = make_ir(2.0, predelay=0.02, damping=0.5, seed=7)
    return song.render(ir, loop=True)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Music"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Music_Overworld_Roads.ogg"), loop=True, report_dir=report)

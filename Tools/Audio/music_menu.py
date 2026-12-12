"""Main menu theme "Embers of the Camp": cozy medieval waltz by the campfire (G major, 3/4, 88 bpm, 32 bars).

Lute (Karplus-Strong) arpeggios carry the harmony; a recorder answers in the first section, a soft flute sings the
tune, a cello and a quiet string pad join in the middle, a frame drum keeps a heartbeat. Seamless loop (~65 s).
Original composition and synthesis (no samples). Run:
    python Tools/Audio/music_menu.py Assets/_Project/Audio/Music [report_dir]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from audio_kit import (Beat, Song, bass_note, flute, frame_drum, hand_drum, hz, lute, make_ir, midi, publish,  # noqa: E402
                       strings, voicing)

BPM = 88
BEATS = 3
CHORDS = [
    # A: lute alone, recorder answers from bar 5
    "G", "D/F#", "Em", "C", "G", "Am", "D", "D7",
    # A': the tune
    "G", "D/F#", "Em", "C", "Am", "D", "G", "G",
    # B: the minor turn
    "Em", "C", "G", "D", "Am", "Em", "Am", "D",
    # A'': the tune again with cello and pad, back to the dominant for the loop
    "G", "D/F#", "Em", "C", "Am", "D", "G", "D",
]

COUNTER = [  # bars 5-8 (recorder, soft)
    [("B4", 3)], [("C5", 2), ("B4", 1)], [("A4", 2), ("F#4", 1)], [("F#4", 1), ("A4", 1), ("C5", 1)],
]
TUNE = [  # 8 bars
    [("D5", 2), ("B4", 1)], [("A4", 1.5), ("G4", 0.5), ("F#4", 1)], [("G4", 1), ("B4", 1), ("E5", 1)],
    [("E5", 2), ("D5", 0.5), ("C5", 0.5)], [("C5", 1), ("A4", 1), ("C5", 1)], [("D5", 1.5), ("E5", 0.5), ("F#5", 1)],
    [("G5", 2), ("D5", 1)], [("B4", 3)],
]
TUNE_END = [[("G5", 1), ("D5", 1), ("B4", 1)], [("A4", 2), ("D5", 1)]]
B_TUNE = [
    [("E5", 1), ("F#5", 1), ("G5", 1)], [("E5", 2), ("C5", 1)], [("D5", 1.5), ("B4", 0.5), ("G4", 1)],
    [("A4", 2), ("F#4", 1)], [("A4", 1), ("C5", 1), ("E5", 1)], [("G5", 1.5), ("F#5", 0.5), ("E5", 1)],
    [("C5", 1), ("E5", 1), ("A5", 1)], [("F#5", 2), ("A4", 1)],
]
HARMONY = {  # a third below the tune in A'' (bars 24-29)
    24: [("B4", 2), ("G4", 1)], 25: [("F#4", 1.5), ("E4", 0.5), ("D4", 1)], 26: [("E4", 1), ("G4", 1), ("B4", 1)],
    27: [("C5", 2), ("B4", 0.5), ("A4", 0.5)], 28: [("A4", 1), ("E4", 1), ("A4", 1)], 29: [("A4", 1.5), ("C5", 0.5), ("D5", 1)],
}


def build():
    beat = Beat(BPM, seed=11, jitter=0.007)
    bars = len(CHORDS)
    seconds = beat.d(bars * BEATS)
    song = Song(seconds, {"lute": 0.2, "wind": 0.32, "bow": 0.38, "perc": 0.1})

    for b, sym in enumerate(CHORDS):
        start = b * BEATS
        bass = bass_note(sym, 40)
        tones = voicing(sym, 59, 3)
        pattern = [bass, tones[0], tones[1], tones[2], tones[1], tones[0]]
        if b >= 24 and b % 2 == 1:
            pattern = [bass, tones[0], (tones[1], tones[2]), tones[0], tones[2], tones[1]]
        for i, m in enumerate(pattern):
            notes = m if isinstance(m, tuple) else (m,)
            for j, mm in enumerate(notes):
                ring = 3.0 if i == 0 else 1.6
                vel = (0.85 if i == 0 else 0.5 + 0.12 * (i == 3)) * (0.9 if b < 8 else 1.0)
                x = lute(hz(mm), beat.d(ring), beat.vel(vel, 0.1), seed=b * 17 + i * 3 + j)
                song.add("lute", x, beat.t(start + i * 0.5), pan=-0.25 + 0.1 * (i % 2), gain=1.5)

        # Frame drum heartbeat from the tune onwards.
        if b >= 8:
            song.add("perc", frame_drum(beat.vel(0.45), seed=b), beat.t(start), pan=0.1, gain=0.55)
            song.add("perc", hand_drum(beat.vel(0.22), seed=b + 50, stroke="tek"), beat.t(start + 2), pan=0.25, gain=0.4)
            if 16 <= b < 24:
                song.add("perc", hand_drum(beat.vel(0.18), seed=b + 90, stroke="tek"), beat.t(start + 1.5), pan=0.3, gain=0.35)

        # Cello and pad in B and A''.
        if b >= 16:
            cello = strings(hz(bass_note(sym, 36)), beat.d(3.0), vel=0.32, seed=b, attack=0.25, release=0.5, voices=2,
                            bright=0.6, cutoff=1400)
            song.add("bow", cello, beat.t(start, False), pan=-0.05)
            for k, m in enumerate(voicing(sym, 62, 3)):
                pad = strings(hz(m), beat.d(3.0), vel=0.09, seed=b * 5 + k, attack=0.7, release=0.9, voices=3)
                song.add("bow", pad, beat.t(start, False), pan=0.35 - 0.35 * k)

    def line(bars_lines, first_bar, inst_kw, pan, gain):
        for k, bar in enumerate(bars_lines):
            pos = (first_bar + k) * BEATS
            for i, (note, length) in enumerate(bar):
                x = flute(hz(note), beat.d(length * 0.97), beat.vel(inst_kw.get("vel", 0.6), 0.06),
                          seed=first_bar * 13 + k * 7 + i, recorder=inst_kw.get("recorder", False),
                          breath=inst_kw.get("breath", 0.05))
                song.add("wind", x, beat.t(pos), pan, gain)
                pos += length

    line(COUNTER, 4, {"recorder": True, "vel": 0.42}, 0.3, 0.55)
    line(TUNE, 8, {"vel": 0.55}, 0.15, 0.6)
    line(B_TUNE, 16, {"vel": 0.55}, 0.15, 0.6)
    line(TUNE[:6] + TUNE_END, 24, {"vel": 0.58}, 0.15, 0.62)
    for bar, notes in HARMONY.items():
        line([notes], bar, {"recorder": True, "vel": 0.35}, -0.35, 0.42)

    ir = make_ir(1.9, predelay=0.018, damping=0.65, seed=3)
    return song.render(ir, loop=True)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Project/Audio/Music"
    report = sys.argv[2] if len(sys.argv) > 2 else None
    publish(build(), os.path.join(out_dir, "Music_Menu_Campfire.ogg"), loop=True, report_dir=report)

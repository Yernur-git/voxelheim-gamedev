# Profiling — before and after the final polish stage

**Read this first.** All numbers below were measured in the **Unity Editor in batch mode** on a laptop
(AMD Ryzen 7 4800H, NVIDIA RTX 3050 Ti Laptop, Unity 6000.6.0f1). They are **not Android numbers** and say nothing
direct about FPS on a phone. They are useful for *comparing* the same scene before and after a change: triangles,
shadow casters, SetPass calls and managed allocations do not depend on the machine. Frame-time columns depend on the
laptop and the editor and are shown only for the same-machine comparison. FPS on physical Android phones has
**not been measured yet** — see `ANDROID_DEVICE_CHECKLIST.md`.

## How it was measured

- Tool: `Assets/_Project/Game/Tests/PlayMode/PerformanceProfileTests.cs` (runs only with `VOXELHEIM_PROFILE=<label>`),
  Unity Profiler API (`ProfilerRecorder`: Main Thread, GC Allocated In Frame, memory, render counters) and the editor
  profiler's hierarchy (`HierarchyFrameDataView`) for the per-frame GC finder.
- Game.unity is loaded, a human hero starts a new game, then 240 frames per scenario: main menu camp (after only),
  village, overworld combat with 6 goblins, dungeon floors 1–3 with their enemies. Each frame the game camera renders
  into a 1920×1080 target.
- "Before" = `main` at ff19bf5 (the approved content MVP) at its Android default level **Mobile**.
  "After" = `feature/final-game-polish` at its Android default level **Medium**, the game's own settings service
  applying the preset with the FPS cap removed for the measurement.
- `Batches` and `Draw Calls` counters read 0 through `ProfilerRecorder` in batch mode, so they are not reported;
  SetPass calls are.
- Static scene audit: `Voxelheim/Integration/Scene Stats Report` (`SceneStatsReport.cs`).

Raw outputs (not in Git, in the defense folder `Profiling/`): `before-v2.md/json`, `after-merge.md/json`,
`after-low.md`, `before-gc*.md`, `after-*-gc*.md`, `scene-stats-before.md`, `scene-stats.md`.

## Results: Android default quality level (before Mobile → after Medium)

| Scenario | Triangles before → after | Shadow casters | SetPass | Render CPU ms (median) | GC / frame |
|---|---|---|---|---|---|
| Main menu | (2D menu) → 352 283 | — → 57 | — → 30 | — → 2.67 | — → 0.66 KB* |
| Village | 587 614 → 451 152 (−23 %) | 278 → 159 | 33 → 32 | 3.28 → 2.96 | 0.73 → 0.62 KB* |
| Overworld combat, 6 goblins | 659 281 → 512 511 (−22 %) | 343 → 215 | 35 → 32 | 4.07 → 2.85 | 0.70 → 0.64 KB* |
| Dungeon floor 1 | 109 960 → 98 710 (−10 %) | 354 → 269 | 31 → 30 | 2.84 → 2.61 | 0.67 → 0.62 KB* |
| Dungeon floor 2 | 125 566 → 113 800 (−9 %) | 383 → 292 | 32 → 32 | 2.45 → 2.68 | 0.66 → 0.62 KB* |
| Dungeon floor 3 | 113 658 → 100 112 (−12 %) | 341 → 244 | 33 → 32 | 2.20 → 2.42 | 0.66 → 0.62 KB* |

\* The remaining ~0.6 KB per frame comes from the test runner and the Input System (see the GC finder below); the
game's own scripts allocate 0 B per frame in steady state after the stage.

Village triangle breakdown (one render incl. shadow pass): before 596 020 (main pass 422 330), after 451 152 (main
pass 388 202). The shadow pass went from ~174k to ~63k triangles: trees, houses and rocks cast their shadow from the
LOD1 mesh, and the Medium tier draws one shadow cascade.

## Low tier (new, for weak phones)

| Scenario | Triangles | Shadow casters | SetPass | Render CPU ms |
|---|---|---|---|---|
| Main menu | 243 917 | 0 | 13 | 1.64 |
| Village | 308 810 | 0 | 14 | 1.86 |
| Overworld combat | 339 353 | 0 | 14 | 2.17 |
| Floors 1–3 | 55 780 / 64 348 / 58 394 | 0 | 12–14 | 1.93–2.12 |

Low = no main-light shadows, no grass/flower detail meshes (−79k triangles in the village), render scale 0.75, LOD
bias 0.6, minimal post-processing.

## Managed allocations (GC) — per-frame finder, village with 4 goblins

| Source | Before | After |
|---|---|---|
| `CombatSlotView.Update` (HUD slots) | 40 B every frame | 0 |
| `SpellCaster.FindSpell` (boxed enumerator) | part of the above | 0 (indexed loop) |
| `EnemyAnimationPolish.OnEnable/OnDisable` per pooled spawn/despawn | 154 B + 63 B | 0 |
| Test runner coroutine, Input System | 17–133 B | same (not game code) |

## Object pooling vs Instantiate/Destroy (40 cycles of a goblin raider)

| | Before (ff19bf5) | After |
|---|---|---|
| Pooled spawn + despawn | 0.583 ms, 1.0 KB GC per cycle | 0.566 ms, 0.6 KB GC per cycle |
| Instantiate + Destroy | 0.752 ms (+ deferred destroy), 2.0 KB GC per cycle | 0.844 ms (+ deferred destroy), 1.8 KB GC per cycle |

The pool was already in place (Madiyar's `EncounterManager`); this stage removed the remaining allocations on
activation. Instantiate's cost does not include the deferred destroy at the end of the frame, so the real gap is larger.

## Static scene audit (Game.unity)

| | Before | After |
|---|---|---|
| Active renderers | 237 | 278 (+41 LOD1 shadow proxies) |
| Shadow-casting triangles | 328k (156 casters) | 170k (156 casters) |
| Realtime lights | directional (soft shadows) + 2 point | same; dungeon floors 4–6 unshadowed point lights (Medium: up to 4 per object) |

## What changed (optimisation list)

- LOD1 meshes as shadow-only proxies for trees, houses, rocks (`GameArtPass.ShadowProxy`).
- Quality tiers Low / Medium / High with per-tier shadows, cascades, render scale, MSAA, HDR, LOD bias, additional
  lights per object; FPS cap 30/60 (`vSyncCount = 0`).
- Grass/flower detail hidden on Low (`DetailDensityFollower`).
- Zero per-frame allocations in game scripts; pooled damage numbers, hit FX and staff bolts; allocation-free enemy
  enable/disable.
- Menu camp: one flickering fire light passed to shaders as globals instead of a realtime point light.

## Not done / open

- No measurement on physical Android phones (needs the team's devices; release gate).
- GPU frame time on a phone (Android GPU Inspector / `dumpsys gfxinfo`) — pending with the phone tests.
- Menu camp renderers are not batching-static; 30 SetPass is acceptable, revisit after phone tests.
- Editor "High" tier with GPU Resident Drawer off showed 18–37 KB GC per frame in one run that was not attributed to
  game scripts (the GC finder shows none); worth a check in a PC build profile.

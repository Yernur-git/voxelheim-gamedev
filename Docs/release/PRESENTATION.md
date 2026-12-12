# Voxelheim — defense presentation (9 slides)

Material for the 8–10 slide PDF. Screenshots and videos: `C:\UnityProjects\Voxelheim-defense` (outside Git).

## 1. Title
Voxelheim — a cozy voxel fantasy RPG for Android. Team: Baltash Daulet (lead), Bekbolat Yernur, Tokbergen Madiyar,
Kadirbek Tileuzhan. Unity 6000.6 · URP · IL2CPP ARM64. Visual: menu camp screenshot.

## 2. The game in one minute
Pick a race at the campfire (human / elf / orc), join the Iron Order or the Wildborn, quests in Oakhollow,
gather–trade–fight, three dungeon floors with a mini-boss and a final boss, victory. Visual: 4 screenshots.

## 3. What makes it an RPG
Races with real stat differences (elf magic +20 % / physical −20 %, orc the opposite), XP and levels, three weapons
that feel different (sword combo, heavy axe, staff bolts), spells with mana and cooldowns, inventory and vendor,
resource loss on death. Visual: Character + Progress tabs.

## 4. Built for phones
Floating joystick, thumb cluster (attack largest, magic, jump, roll, contextual interact), safe area, button size and
camera sensitivity settings, Low/Medium/High graphics, 30/60 FPS cap. Visual: phone-layout screenshot.

## 5. Architecture
Assemblies per system, all cross-system contracts in `Voxelheim.Core`; ownership per folder; one content build
regenerates scenes and prefabs; save = versioned JSON with backup and corrupt-file quarantine. Visual: diagram from
`Docs/ARCHITECTURE_AND_PLAN.md`.

## 6. Quality: tests
EditMode + PlayMode suites run twice on the final tree (numbers from `Docs/release/TEST_RESULTS.md`), including full
playthroughs for all three races and the elf mage run. Visual: test summary table.

## 7. Performance
Profiler before/after (editor measurements, labelled as such): triangles, shadow casters, GC per frame, pooling vs
Instantiate. Phone FPS: list what was measured on devices (or mark as not yet measured). Visual: table from
`Docs/release/PROFILING.md`.

## 8. Monetisation and privacy
Only voluntary rewarded ads (revive, gold, potion), Google test IDs, reward only on the SDK callback; no banners or
forced ads; local saves only; privacy policy draft. Visual: death screen with the revive offer.

## 9. AI in our workflow — honestly
What AI did, what the team decided and reviewed, real AI mistakes and fixes (from `Docs/DECISIONS.md`), what is still
open (phones, signing, AdMob plugin). Visual: 3–4 rows of the mistakes table.

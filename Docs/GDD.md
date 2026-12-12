# Voxelheim — Game Design Document

Status: design baseline, 8 December 2026. Numbers below are starting values, not tested balance. Scope is the exam release; future systems are not commitments.

## Concept
- Studio: Voxel Forge Studio (working name).
- Genre: single-player open-world voxel fantasy action RPG, third-person free camera.
- Audience: players who enjoy exploration, simple combat and character progression.
- Engine: Unity 6000.6.0f1, URP. Android is the release target; PC keyboard/mouse support is planned from the start; iOS release is deferred.
- Core loop: explore → fight or gather → earn XP and resources → trade and equip → complete quests → explore harder areas → defeat dungeon boss.

## World and story
A remote medieval settlement is threatened by creatures escaping from ancient ruins. The player arrives as a new adventurer, joins one of two factions, investigates the threat, prepares equipment and enters the ruins. Defeating the final guardian ends the main story. The player may continue exploring afterward.

One finite, continuous overworld: village, forest, plains, river, hills/mountains and ruins. Start with a compact playable area, then expand if it remains populated and fast. Earlier 1024×1024 m is an upper planning target, not a required size. The overworld is authored, not procedurally generated. Spawn points, landmarks and quest targets have stable IDs and are not tied to one terrain implementation. Future procedural generation can supply these same data.

One dungeon with three sequential floors (explicit level IDs and completion states): 1) ordinary enemies; 2) stronger enemies and a mini-boss; 3) final boss. Doors unlock when required enemies are defeated. Show floor number, victory and defeat. Confirm with instructor that floors satisfy the three-level requirement. Dungeon checkpoints allow retry; death returns the player to the village, with the latest cleared floor available again.

## Player and factions
Choose a race at new game. All races can use all supported weapons and spells. Choose a faction in the village; the choice is saved. Both paths lead to the same dungeon.

| Race | HP | MP | Physical power | Magic power | Move speed multiplier | Defense |
|---|---:|---:|---:|---:|---:|---:|
| Human | 100 | 100 | 15 | 15 | 1.00 | 10 |
| Elf | 80 | 150 | 12 | 25 | 1.20 | 5 |
| Orc | 130 | 60 | 20 | 8 | 0.85 | 15 |

Iron Order: +15% defense, knight-themed quest and reward. Wildborn: +15% damage, ranger-themed quest and reward. Shared main quest plus one distinct quest per faction; unique rewards can be variants of shared weapon assets. These names and values are provisional.

## Combat and magic
Free third-person camera; touch movement stick, right-side drag to look, attack, jump, dodge and interact. PC input uses WASD, mouse, keyboard buttons. Use one action layer, not two combat implementations. Basic melee with hit validation, cooldown, damage, death and readable hit feedback. Dodge has a short cooldown. A shared rig with different appearances is acceptable. The hero must be rigged and animated.

HP and MP bars. Fireball (20 MP, ranged damage) and Healing (30 MP, self-heal) are first-release spells. Each has a cooldown and only casts with sufficient mana. Mana regenerates outside combat. Ice Bolt and Lightning are optional. Sword, axe and staff are first-release weapons; share the attack framework. Bow and daggers are stretch goals; no separate class or combo system. Exact damage/cooldown values are tuned from data assets.

## Enemies and progression
At least two actual enemy archetypes with patrol, chase and attack states; third archetype if time permits. A mini-boss and final boss may reuse the AI with different stats, visuals and attacks. Overworld enemies respawn in authored spawn zones, with active enemy caps; dungeon enemies are tied to floor objectives. XP is granted once per enemy death or quest reward. Level-up improves stats; a small number of deterministic stat increases is sufficient. Target cap 10 (provisional), no skill tree. Optional allocation UI and five achievements after the complete loop works. Enemy stats, spawn counts, rewards and level thresholds are data-driven.

## Items, resources and trade
Collect wood, stone and ore at resource nodes via interaction; no block destruction. Inventory starts with 16 slots and stackable resources, one weapon slot and consumables. Initial item set: 3 resources, 3 weapons, health/mana potions, quest reward variants. Buy weapons/potions and sell or exchange resources via one vendor. Validate transactions and insufficient funds; full inventory must not silently delete items. No crafting in the exam build. Gold and inventory persist. On death lose 30% of gathered resource quantities (round down), not equipment, XP or quest progress. Apply loss once per death; show what was lost.

## Quests
Minimum complete path: talk to village NPC → gather or defeat mobs → choose faction and complete its task → enter dungeon → clear three floors → final victory. Use small explicit objectives and rewards rather than a dialogue tree. 3–6 total quest definitions including alternatives, one active main quest chain. Optional side quests only after the main chain works.

## UI and services
Main menu: New Game, Continue (when valid save exists), Settings, Quit where appropriate. Race selection and faction dialogue. HUD: HP, MP, XP, quest objective, mobile controls, minimap (static map texture and player/POI markers if available). Inventory, vendor, pause, settings, death/retry and victory screens. Use simple readable fantasy-inspired UI, no excessive overlays. Support English, Russian and Kazakh for all visible UI strings; music and sound effects with persistent volume settings. AdMob test IDs only; optional rewarded bonus after death or at vendor, granted only on successful reward callback; no ads required to finish. Handle unavailable ads and no internet; PC does not call mobile SDK. Save locally with versioned JSON, validation and safe fallback for malformed/missing files; settings, records, character and progress survive relaunch. No cloud sync or login.

## Art direction
Stylized voxel fantasy, readable block silhouettes, coherent pixel/flat-color material palette. Warm village, green forest, cool stone ruins and darker dungeon. Use a common voxel module (e.g. 0.125–0.25 Unity units for characters, larger modules for buildings), 1 Unity unit = 1 m, human ~1.7–2 m; consistent scale and pivots. Export FBX from Blender, keep source .blend outside Assets; prefer shared rig and reusable animation clips (idle, walk/run, attack, hit, death). Custom Blender assets plus licensed ready-made packs; record author/source/licence. Reuse materials, minimize meshes and textures, remove hidden voxel faces and prefer simple colliders. Avoid expensive real-time lights, dense effects, per-voxel GameObjects and unbounded spawns on Android. Benchmark actual phones before enlarging world. UI uses readable font with KZ/RU/EN glyph coverage.

## Exam release scope
P0: menu → race → village and faction/quest → gather/trade/combat/XP → 3 dungeon floors → win/lose; working save, rigged animated hero, 2 enemy types, mobile controls; localization, sound, rewarded test ads, pooling and Profiler evidence planned across team. P1: minimap, extra quest, third enemy, expanded world and more unique assets. P2: additional spells/weapons, achievements and additional polish. No procedural generation, multiplayer, large crafting system, complex factions or iOS publishing now.

Release gates: signed APK/AAB, live install and 30+ FPS evidence on 3 Android phones, store-page draft/privacy policy, README asset licences, DECISIONS.md (actual AI mistakes and fixes), individual commits/PRs, individual proof + 2–3 min English voice MP4, 8–10 slide PDF, Git link, peer review. No publishing. Team table/concept approval and exact defense/upload dates need confirmation. Requirements source: Final Exam Project — OR1, provided by instructor.

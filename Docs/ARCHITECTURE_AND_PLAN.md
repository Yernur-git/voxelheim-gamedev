# Voxelheim — Architecture & Development Plan

## Baseline and constraints
Reported by Claude Code (not independently verified): main at cf308b7e6e6435a08b26e14c31b19959ef7efefd; Unity 6000.6.0f1, URP, Input System, LFS, Android ARM64/IL2CPP, Blender FBX import and debug APK verified through direct Gradle workaround. Actual phone launch and normal Unity Android build remain unverified. Local free disk reported 26.65 GB. Do not change Unity version or packages without team approval. Do not repeat long builds merely to verify scripts. Everyone must confirm matching editor and Android module installation. Keep real signing keys and credentials outside Git.

## Team and ownership (as registered)
| Owner | Main responsibility | Branch | Owned source areas under Assets/_Project |
|---|---|---|---|
| Bekbolat Yernur (Lead) | UI, Inventory, Save & Monetization System | feature/ui-services | UI, Items, Persistence, Services, Audio |
| Baltash Daulet | World, Quests & Dungeon System | feature/world-quests | World, Quests, Dungeons |
| Tokbergen Madiyar | Enemy AI & RPG Progression System | feature/enemy-rpg | Enemies, Progression |
| Kadirbek Tileuzhan | Player & Combat System | feature/player-combat | Player, Combat, Input changes |

These roles combine the instructor's six example systems into four owners. Verify acceptance in the concept. All four must code their own system; the lead does not take over other owners' work. Shared Core folder, project settings, shared data schemas and release scene wiring are controlled by lead via reviewed PRs. Each owner creates their own test scene and prefab/data subfolders; no simultaneous edits to one scene, prefab or .inputactions asset. Use current folder conventions, inspect actual repository before changes. Do not introduce additional infrastructure simply because this document suggests a name.

## System boundaries and interactions
The following are proposed contracts to be agreed and implemented minimally, not existing APIs. Keep runtime dependencies explicit and small; no global event bus, DI framework, custom ECS or procedural generator now. Unity component references and ordinary C# events/interfaces are sufficient. Use ScriptableObjects for immutable definitions; runtime mutable state must never be written back to definition assets.

| System | Owns | Receives / exposes |
|---|---|---|
| Player & Combat | Movement, camera, touch/PC action consumption, animator, player HP/MP, spell casting, attacks, dodge, player death | Reads current race/stats and equipped weapon from owners; exposes HP/MP changes, damage receiver, death notification; requests use of items through inventory API |
| Enemy & Progression | Enemy AI and pooling, enemy HP/death, spawn actor activation, race stat definitions, XP/level, faction stat modifiers | Uses shared damage contract; emits enemy defeated with stable enemy type and unique encounter ID; exposes derived player stats, AddXP and progression snapshot; never edits player motor or inventory |
| World & Quests | Authored map, resource nodes, NPCs, quest/faction choice state, dungeon floors, checkpoint IDs and game win state | Requests enemy spawn/activation, adds resource/quest rewards through inventory/progression APIs; listens to enemy defeated and player death; exposes current objective and world/quest snapshots |
| UI & Services | Menu/HUD/inventory and equipment logic, vendor transactions, gold, localization, audio, save/load, test ads | Reads snapshots and subscribes to state changes; calls public commands, never writes gameplay internals; handles reward callback once, exposes inventory/weapon snapshot and item operations; save coordinator collects state from owners |

### Shared contracts (freeze before parallel implementation)
- Stable string IDs for races, factions, items, enemy types, quests, floors and spawn points. Define one shared ID convention; no references to scene instance IDs in saves.
- Damage: a receiver accepts a damage request with amount, physical/magic type and source; death event fires once. Defense and damage formula owned by Enemy/Progression and used consistently by Player/Combat. Start with simple capped percentage mitigation; balance in data.
- Player state: read-only current/max HP, current/max MP, alive state and notifications. Stats provider returns race + progression + faction-adjusted values. Only Player/Combat mutates current HP/MP; equipment changes notify it. Changing max HP/MP clamps current values; no accidental healing on every refresh.
- Items: inventory API for CanAdd/TryAdd/TryRemove, equip, consume and vendor transaction; no UI-only inventory. Transactions atomic; failed purchases preserve both gold and items. Resource penalty only removes resource stacks, never equipped items.
- World and quest events: stable enemy defeated event with reward and encounter ID, resource collected, quest completed, faction selected, floor cleared, player death and game completion. Exactly one owner handles each reward: progression grants XP, inventory grants items/gold when requested by relevant world or combat flow. No double counting via UI listeners.
- Save: one versioned save DTO with character race/faction, XP/level, HP/MP, inventory/equipment/gold, quest progress, cleared floor/checkpoint, position or safe spawn ID, achievement flags if implemented. Settings separate (language and volumes). Each owner exports/imports its own state through a defined adapter. Load order: validate data → character and progression → inventory/equipment → world/quest/checkpoint → player current state → UI refresh. Missing file creates new game; invalid file is preserved for recovery and falls back safely with a warning. Save at key events and on pause/quit where supported. Use application persistent data path, temp write then replace; never serialize scene references.
- UI calls commands and listens to notifications; mobile and PC input use the same gameplay actions. World owns floor transitions; Player owns death detection; lead owns death screen/save coordination. Death penalty triggered once through a single coordinator, retry restores player at safe village/checkpoint according to GDD.
- Ads: isolated adapter with test-only AdMob; reward on SDK reward callback, not close/failure; deduplicate each request. No desktop SDK invocation. Do not treat a fake adapter as actual ad proof.

### Cross-platform and asset pipeline
Android first. PC keyboard/mouse should share action maps and gameplay; iOS deferred until macOS/Xcode available. Avoid platform-specific code outside adapters. Blender CLI generates source .blend in Art/Source/Blender, exported FBX under owner's asset folder, scripts under Tools/Blender (owner-specific names). Preserve .meta/GUIDs, reuse shared rigs/materials, verify FBX scale, orientation and importer. LFS for configured binary types; no Library/Builds/Logs or signing secrets in commits. Track asset licence/source in README or an asset ledger. Use actual rig/animations, not a static cube hero as final character.

## Parallel work and deliverables
| Owner | P0 tasks | Independent proof / smoke tests |
|---|---|---|
| Yernur | Main/menu/HUD, inventory & vendor, save/settings, localization/audio, ads | Add/equip/sell/buy and full inventory cases; save/relaunch/corrupt file; three languages; ad reward callback and failure; phone UI |
| Daulet | Compact overworld, village NPCs/faction quests, resource nodes, three dungeon floors, win/lose routing, minimap if time | Test scene and route diagram; complete both faction paths; gate floors and victory; show level balance table; optional minimap |
| Madiyar | Two enemy types and state logic, mini/final boss variations, stat/XP data, pooling, balance | State diagram and clips; kill/reward once; XP threshold; pool reuse; Profiler before/after comparable scenario |
| Tileuzhan | Rigged hero, race appearance, mobile/PC controller, free camera, melee, dodge, Fireball/Healing, HP/MP/death | Touch and PC controls, collisions, animation, hit and cooldown, insufficient mana, heal cap, death/retry; clip and scripts |

High integration risk: lead services and Player/Combat; biggest content work: World/Dungeons; Enemy/Progression owns several shared inputs. Estimates are not measured. If behind, cut content count and optional systems, not proof or core exam release gates. Each owner keeps regular real commits, PRs and honest personal DECISIONS.md entries. Do not fabricate past history or AI mistakes.

## Schedule (relative, exact defense date unknown)
1. Shared contract stage now: review baseline, write minimal common types/interfaces and ownership notes, compile once, then review/merge. Invite collaborators and confirm editor; test APK on actual phone in parallel.
2. Day 1: four branches from same accepted main. Build a playable greybox loop (move → fight → reward → interact → dungeon floor → win), with separate test scenes and simple placeholder visuals. Blender assets produced in parallel only against agreed scale/rig. Merge compatible PRs as soon as tested; avoid waiting until day end.
3. Day 2: integrate full P0 loop, three floors, faction path, saves, shop, spells, mobile UI; verify clean checkout, actual phone build. Work on localization and test ads early in parallel; both can block release evidence. Stop adding optional content until end-to-end passes.
4. Remaining time before regular submission: bugfix, art polish, profiler on real phones, test 3 phones, release signing, store/Privacy Policy, slides, own proof and English videos; rehearse entire architecture. Reserve at least one working day before upload for build failures. Submit 2 days before actual defense (23:59); late day carries penalty. Do not assume a date not confirmed by team.

## Gate before feature branches
- Shared contracts and single ownership of states/rewards/death/save agreed; no contradictory APIs.
- Minimal compile verified on current Unity version; no new packages unless essential.
- Lead posts accepted commit and file boundaries; each developer branches from that SHA. No concurrent edits to shared contracts except reviewed changes.
- Ask instructor if four combined roles and three dungeon floors satisfy rubric; concept registration is overdue according to provided instructions.

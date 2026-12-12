# Voxelheim — Story and content (stage 4, `feature/game-content`)

Status: implemented on `feature/game-content`, for review, 10 December 2026. Numbers are starting values tuned in data assets. Source of IDs for every system; a key is still defined only in its owner's localization table ([SHARED_CONTRACTS.md](SHARED_CONTRACTS.md#localization-localizationkeys)).

## Story

Long ago the Old Kings sealed the **Hollow Ruins** north of the village of **Oakhollow** and set a stone-and-bone **Ruins Guardian** to watch the deep vault. This autumn the seal cracked: goblin bands crawl out of the ruins, a **Goblin Warchief** has rallied them on the second level, and the Guardian is waking.

The player arrives as a new adventurer (human, elf or orc). **Elder Maren** asks for help: gather wood for the palisade and drive off the goblin raiders at the forest edge. Having proven themselves, the player chooses whom to ride with:

- **Iron Order** — knights of **Captain Aldric**: discipline, steel, shields (+15 % defense). Their task: bring iron ore and stone to rebuild the watch post, and receive the **Knight's Blade**.
- **Wildborn** — rangers of **Sylva the Huntress**: forest, speed, the hunt (+15 % damage). Their task: hunt the goblin raiders and bring wood for snares, and receive the **Hunter's Axe**.

Both paths lead to **Scout Tamsin** at the ruins gate, who has watched the ruins and opens the way in. The player descends three levels: the **Flooded Halls** (goblins and skeletons), the **Warchief's Den** (shamans, guards and the Goblin Warchief), and the **Guardian's Vault** (the Ruins Guardian, who calls skeletons from the floor). When the Guardian falls the ruins go quiet, the village is safe and the victory screen is shown. The player may keep exploring.

## Main path (what the HUD objective says)

| # | Quest | Step | Objective |
|---|---|---|---|
| 1 | `quest.main_village_threat` | talk_elder | Talk to Elder Maren |
| 2 | | village_threat | Gather 3 wood · Defeat 3 goblin raiders |
| 3 | | return_elder | Return to Elder Maren |
| 4 | | choose_faction | Choose a faction (dialogue → faction screen) |
| 5a | `quest.iron_oath` (Iron Order) | talk_captain | Talk to Captain Aldric |
| 6a | | forge_materials | Gather 3 iron ore · Gather 2 stone |
| 7a | | return_captain | Return to Captain Aldric → **Knight's Blade** |
| 5b | `quest.wild_hunt` (Wildborn) | talk_ranger | Talk to Sylva the Huntress |
| 6b | | hunt | Defeat 3 goblin raiders · Gather 2 wood |
| 7b | | return_ranger | Return to Sylva → **Hunter's Axe** |
| 8 | `quest.main_ruins` | talk_scout | Talk to Scout Tamsin at the ruins gate (opens the ruins) |
| 9 | | clear_ruins_1 | Clear the Flooded Halls |
| 10 | | clear_ruins_2 | Defeat the Goblin Warchief |
| 11 | | clear_ruins_3 | Defeat the Ruins Guardian → **victory** |

The ruins entrance stays sealed until the faction quest is done. The faction quest starts automatically when the faction is chosen (World starts it; it is not a `nextQuestId`). The faction quest's `nextQuestId` is `quest.main_ruins`.

Rewards: main quest 100 XP + 50 gold; faction quest 120 XP + 60 gold + its weapon; ruins quest 300 XP + 150 gold. An item reward that does not fit in the inventory is kept (saved in `WorldSaveData.pendingRewards`) and delivered at the next NPC talk.

Conversations: every multi-line NPC line is a dialogue of `<lineKey>.1 … .N` (who speaks each line: `WorldDialogues`), shown by UI's `IDialogueScreen`; game time is paused while it is open. The elder's faction choice opens when his conversation closes.

## Map (overworld 60 × 60 m)

| Place | Position (x, z) |
|---|---|
| Village start | (30, 6) |
| Elder Maren / Borin (vendor) | (27.4, 27.2) / (37.1, 27) |
| Iron Order camp (Captain Aldric, tent, banner) | (39.6, 32.2) |
| Wildborn camp (Sylva, tent, banner, campfire) | (14.2, 31.2) |
| Forest edge (goblin raiders, wood) | (9, 48) |
| Stone / iron ore | (44–47.5, 36–39) / (45–50.5, 43.5–46.5) |
| East quarry (goblin shamans) | (55, 56) |
| Scout Tamsin's post, ruins entrance | (33.4, 50.6), (30, 53.6) |

Minimap: World's `WorldMap` (`IWorldMap`) gives the baked top-down picture (`World/Art/Minimap/overworld_minimap.png`, 512²), markers (NPCs, vendor, quest givers, ruins, available resources; in a floor: stairs and the living boss) and the current objective target; UI's `HudMinimap` draws them with the player arrow.

## IDs

| Kind | IDs |
|---|---|
| NPC | `npc.elder` (Elder Maren), `npc.blacksmith` (Borin, vendor), `npc.captain` (Captain Aldric, Iron Order), `npc.ranger` (Sylva, Wildborn), `npc.scout` (Scout Tamsin, ruins gate) |
| Quest | `quest.main_village_threat`, `quest.iron_oath`, `quest.wild_hunt`, `quest.main_ruins` |
| Faction | `faction.iron_order`, `faction.wildborn` |
| Floor | `floor.ruins_1` (Flooded Halls), `floor.ruins_2` (Warchief's Den), `floor.ruins_3` (Guardian's Vault) |
| Enemy | `enemy.goblin_raider`, `enemy.skeleton_guard`, `enemy.goblin_shaman` (ranged magic), `enemy.goblin_warchief` (mini-boss), `enemy.ruins_guardian` (final boss) |
| Item (new) | `item.knight_sword` (Iron Order reward), `item.hunter_axe` (Wildborn reward), `item.rune_staff` (floor 2 reward) |
| Spawn | `spawn.village_start`, `spawn.forest_edge` (goblin raiders), `spawn.east_quarry` (goblin shamans, optional fights), `spawn.ruins_entrance`, `checkpoint.ruins_entrance` |

## Dungeon

| Floor | Enemies (slot → type) | Reward on the first clear (World, once, live only) |
|---|---|---|
| `floor.ruins_1` | `raider_1`, `raider_2` → goblin raider; `guard_1`, `guard_2` → skeleton guard | 40 gold, 1 mana potion |
| `floor.ruins_2` | `guard_1`, `guard_2` → skeleton guard; `shaman_1`, `shaman_2` → goblin shaman; `warchief` → goblin warchief | 80 gold, `item.rune_staff` |
| `floor.ruins_3` | `shaman_1`, `shaman_2` → goblin shaman; `guardian` → ruins guardian (summons 1 skeleton add at 66 % and 1 more at 33 % HP) | quest reward of `quest.main_ruins`, victory |

Layout of every floor: entry room (z 0–12), a narrow corridor (z 12–20), the main hall (z 20–36), the gate and the far room with the stairs. Floor 2: the skeletons hold the corridor, the shamans cast from the start of the hall, the warchief waits by the gate (detect 7 m). Floor 3: the shamans stand at the start of the hall, the guardian by the gate (detect 8 m), so each boss is a separate fight.

Scenes: `Dungeons/Scenes/Ruins_Floor1..3.unity` (built by `WorldBuild.BuildRuinsFloor1..3`; same hall plan, own enemies, decor and light: water in the Flooded Halls, crates and a camp fire in the Den, arcane braziers and the throne in the Vault). The far stairs of floor 3 lead back up to the ruins entrance.

Reward weapons: Knight's Blade 16 physical / 0.6 s (sword 12 / 0.6 s), Hunter's Axe 26 physical / 1.0 s (axe 20 / 1.1 s), Rune Staff 20 magic / 0.9 s (staff 14 / 0.9 s).

Bosses (built by `EnemyContentBuilder`, balance pass after the full playthrough test): goblin warchief — level 5, 260 HP, physical power 11, defense 10, enrages below 50 % (attacks ×1.35, moves ×1.3, damage ×1.15) and leap-slams (2.6 m, 10 damage, every 7 s); ruins guardian — level 8, 520 HP, physical power 12, defense 18, attack every 2.4 s, ground slam (3.2 m, 12 damage), at most 2 adds, attacks ×1.4 below 33 %. Goblin shaman — level 2, 35 HP, magic bolts from 8 m, backs off when the hero closes in.

The gate of a floor opens when every required slot is defeated (summoned adds are not required). The ruins entrance takes the player to the first floor that is not cleared yet (all cleared → floor 3). Death inside the ruins: the death screen, the 30 % resource penalty, Retry at `checkpoint.ruins_entrance`; cleared floors stay cleared.

### Bosses

- **Goblin Warchief** (mini-boss): big goblin, heavy cleave. Below 50 % HP it **enrages** (faster, harder hits) and starts a **leap slam** (telegraphed ring on the ground, area damage).
- **Ruins Guardian** (final boss): huge skeleton knight. Phase 1: heavy slam. Phase 2 (≤ 66 %): **ground slam** with a telegraphed circle and **summons 2 skeleton guards**. Phase 3 (≤ 33 %): summons again, attacks faster.

## Races (balance)

| Race | HP | MP | Phys power | Magic power | Physical damage | Magic damage | Speed | Defense |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Human | 100 | 100 | 15 | 15 | ±0 % | ±0 % | 1.00 | 10 |
| Elf | 80 | 150 | 15 | 15 | **−20 %** | **+20 %** | 1.20 | 5 |
| Orc | 130 | 60 | 15 | 15 | **+20 %** | **−20 %** | 0.85 | 15 |

The race difference in damage is only the bonus (`CharacterStats.PhysicalDamageBonus/MagicDamageBonus`), applied once in `DamageFormula.ComputeOutgoing`. HP, MP, speed and defense stay as in the GDD table. Powers are equal so the bonus is not counted twice (earlier data gave the elf 25 magic power **and** would have added +20 %). Level gains and the faction "+15 % damage" scale powers, never the race bonus.

Looks (shared rig, same animations and weapon socket): human — tan skin, brown hair, blue tunic; elf — pale skin, long pointed ears, silver-blond hair, green tunic; orc — green skin, tusks, black topknot, red-brown leather, broader.

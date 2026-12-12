# Team responsibilities and individual demo plan

Status: 10 December 2026. Areas follow [OWNERSHIP.md](../OWNERSHIP.md). The "commits" column lists what Git actually
records; do not present work you did not do (OWNERSHIP rule 8, exam requirement "individual commits/PRs").

## Responsibilities

| Member | GitHub | Area (OWNERSHIP.md) | Own commits / PRs (stages 1–3) | Work in the area made in the lead's AI session (stages 4–5) |
|---|---|---|---|---|
| Baltash Daulet (lead) | Dazulet | Core contracts, World, Quests, Dungeons, Progression, Persistence, Game integration, scenes, project settings, docs | Project setup, Core, integration, stage 4 content (PRs #17–#22), final polish integration | — (all lead work; AI-assisted, see DECISIONS.md) |
| Bekbolat Yernur | Yernur-git | UI, Items, Services, Audio | `d6609cf` UI/Inventory/Save/Services system, `9d9b808` stage 3 adaptation, `e2572bc` HUD v2 + combat slots + inventory drag and drop | Final polish: design system, menus, HUD, inventory tabs, settings v2, graphics tiers (branch `polish/ui`); original soundtrack and SFX, rewarded ads adapter (`polish/services`) |
| Tokbergen Madiyar | AkamenYY | Enemies (AI, encounters, pooling) | `7daf4ba` Enemy AI & RPG progression system, `bd6c19b` test stabilisation, `1358b52` engagement ring + enemy level | Stage 4: shaman, chief, guardian boss, projectiles, boss phases; final polish: none in Enemies code |
| Kadirbek Tileuzhan | Tileuzhan99 | Player, Combat, Input, enemy art, character art and animation | `0f93a95` Player & Combat system, `4896866` stage 3 adaptation, `5c03157` combat slots, hero/goblin art, animation, camera | Stage 4: elf/orc models, camera near bosses; final polish: mobile controls, sword combo, axe/staff feel, damage numbers, hit reactions, menu sitting/talking animations (`polish/player`, `polish/menu`) |

## Individual demo plan (2–3 min each, English voice-over, MP4)

Each member records their own screen and voice. Suggested script:

**Daulet — architecture and integration (2–3 min)**
1. Folder/assembly structure and `Voxelheim.Core` contracts (IMenuStage, SoundCues, IRewardedAds) — why systems only talk through Core.
2. `GameContentBuild` → one command rebuilds every generated asset and Game.unity.
3. World: village, factions, quests, three dungeon floors and bosses (short play clip).
4. Save system: versioned JSON, backup, corrupt-file quarantine (show `.corrupt-` file after a damaged save).
5. Profiler evidence: before/after table and the pooling benchmark (`Docs/release/PROFILING.md`).

**Yernur — UI, inventory, services (2–3 min)**
1. Your own commits `d6609cf`, `9d9b808`, `e2572bc`: inventory model, save service, HUD v2, drag and drop.
2. Show in the game: HUD, inventory grid, combat slots, vendor.
3. Explain localisation EN/RU/KZ in your tables.
4. Say clearly which final-polish screens were produced in the lead's AI session and what you reviewed/changed.

**Madiyar — enemies (2–3 min)**
1. Your own commits `7daf4ba`, `bd6c19b`, `1358b52`: enemy state machine, encounter pool, progression, engagement ring.
2. Show in the game: goblins attacking from the ring, enemy level, XP on kill, pooling (no Instantiate during combat).
3. Explain the EnemiesTest scene and your PlayMode tests.

**Tileuzhan — player and combat (2–3 min)**
1. Your own commits `0f93a95`, `4896866`, `5c03157`: character controller, combat slots, camera, hero art and animation.
2. Show in the game: movement, camera, attacks, spells, combat slots.
3. Say clearly which final-polish parts (mobile controls, combos, damage numbers) were produced in the lead's AI session.

Before recording, every member should open their own PRs on GitHub and be ready to answer questions about their code.

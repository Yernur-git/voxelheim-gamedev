# Voxelheim — Shared Contracts (Core)

Status: accepted in `main` (PR #2), extended on branch `feature/integration-contracts` (8 December 2026) after stage 1. Interfaces only: no gameplay lives in Core.
Changes to this file or to `Assets/_Project/Core` go through a reviewed PR approved by the lead **and** by every owner whose system uses the changed type.

Source: [GDD.md](GDD.md), [ARCHITECTURE_AND_PLAN.md](ARCHITECTURE_AND_PLAN.md). Ownership of folders: [OWNERSHIP.md](OWNERSHIP.md).

## Assemblies

| Assembly | Folder | May reference |
|---|---|---|
| `Voxelheim.Core` | `Assets/_Project/Core` | UnityEngine only |
| `Voxelheim.Input` | `Assets/_Project/Input` | `Unity.InputSystem` |
| `Voxelheim.<Area>` (created by each owner) | `Assets/_Project/<Area>` | `Voxelheim.Core`, own areas, Unity packages; Player/Combat/UI also `Voxelheim.Input` |
| `Voxelheim.Core.Tests` | `Assets/_Project/Core/Tests/Editor` | Core + Test Framework (EditMode) |

Rule: **a system never references another owner's assembly.** Cross-system calls go only through interfaces in `Voxelheim.Core`. The compiler enforces this once each area has its asmdef.

## Wiring

No service locator, global event bus or DI framework. A system that needs another one declares an inspector field:

```csharp
[SerializeField] private InterfaceRef<IInventory> inventory;   // drag the inventory component here
private IInventory _inventory;
private void Awake() => _inventory = inventory.Value;
```

Events are ordinary C# events on these interfaces. Subscribe in `OnEnable`, unsubscribe in `OnDisable`. The lead wires the release scene; each owner wires their own test scene, using stub implementations of the interfaces they consume.

## IDs (`StableId`)

`<category>.<name>`, lowercase ASCII, digits, `_`, e.g. `race.human`, `faction.iron_order`, `item.sword`, `enemy.skeleton_guard`, `quest.main_village_threat`, `floor.ruins_1`, `spawn.forest_edge`, `checkpoint.ruins_entrance`, `npc.elder`, `spell.fireball`. Categories are constants in `StableId` (`Spell` was added after stage 1). Definitions are ScriptableObjects derived from `GameDefinition` and carry their ID. IDs never change after content ships.

### Encounter IDs (`EncounterIds`)

Format `<baseId>#<sequence>`: `spawn.forest_edge#17` for an overworld spawn, `floor.ruins_1.guard_2#18` for a floor slot (`EncounterIds.ForFloorSlot`). The sequence comes from `WorldSaveData.nextEncounterSequence`: World & Quests takes the next value for **every** overworld spawn and for **every** floor entry (one value per run, shared by the run's slots) and saves the counter. So IDs are never reused within a save, a repeated floor run gets new IDs, and Enemy & Progression keeps its rule "a defeated ID is never activated again". The fixed stage-1 IDs (`floor.ruins_1.guard_1`) are no longer valid encounter IDs.

## Localization (`LocalizationKeys`)

Each system ships its own table `Assets/_Project/<Area>/Resources/Localization/<area>.json` (`{"entries":[{"key","en","ru","kk"}]}`); UI & Services' localization service loads all of them. A key is defined in exactly one table, the owner's:

| Key prefix | Owner | Table |
|---|---|---|
| `race.*` | Enemy & Progression | **Progression** only (`progression.json`) |
| `faction.*` | World & Quests | **World** only (`world.json`) |
| `quest.*`, `npc.*`, `floor.*`, `spawn.*`, `checkpoint.*`, `ui.world.*` | World & Quests | World, Quests or Dungeons |
| `enemy.*`, `ui.progression.*`, `ui.enemy.*` | Enemy & Progression | Enemies or Progression |
| `spell.*`, `ui.player.*`, `ui.combat.*`, `ui.mobile_controls.*` | Player & Combat | Player or Combat |
| `item.*`, every other `ui.*` | UI & Services | UI, Items, Services… |

The current language comes from `ILanguageSource` (UI & Services); no system reads the OS language on its own. Content names are `<stableId>.name` and `<stableId>.desc` (`LocalizationKeys.NameOf/DescriptionOf`). `RaceInfo.NameKey` and `FactionInfo.NameKey` use them. The EditMode test `LocalizationTableRulesTests` fails on a duplicate key, a key in the wrong table or a missing language.

Text uses the shared font **Noto Sans** (`Assets/_Project/Shared/Fonts/NotoSans/`, SIL OFL 1.1, Regular and Bold, dynamic). It covers Latin, Russian and all Kazakh letters (Ә Ғ Қ Ң Ө Ұ Ү Һ І); `SharedFontTests` checks this and every character used in the tables.

## Interfaces and owners

| Interface / type | Implemented by | Used by |
|---|---|---|
| `IPlayerCharacter` (+ `VitalsSnapshot`, `Teleport`) | Player & Combat | UI (HUD), Enemies (target), World (player position, floor travel), death coordinator, save load |
| `IDamageable`, `DamageRequest`, `DamageResult`, `CombatTeam`, `Damageables` | Player & Combat (player), Enemy & Progression (enemies) | attackers on both sides |
| `IConsumableUser`, `ConsumableUseResult`, `Consumables` | Player & Combat | UI (inventory “Use”, quick slots) |
| `ILanguageSource`, `LanguageCodes` | UI & Services | Player & Combat (mobile labels), World & Quests (world labels, NPC lines) |
| `IVendorScreen` | UI & Services | World (blacksmith) |
| `IInteractable`, `IInteractionFocus` | World & Quests | UI (prompt), Player & Combat (mobile Interact button) |
| `IFactionChoice`, `FactionInfo` | World & Quests | UI (faction dialogue) |
| `IDialogueScreen`, `DialogueInfo`, `DialogueLine` | UI & Services | World (NPC conversations; the elder's faction choice opens on `DialogueClosed`) |
| `IWorldMap`, `MapMarker`, `MapMarkerKind` | World & Quests (`WorldMap`) | UI (HUD minimap) |
| `IBossTarget`, `BossTargets` | Enemy & Progression (warchief, guardian) | UI (boss bar; the small target frame skips bosses) |
| `IDamageFormula` | Enemy & Progression | Player & Combat, Enemies |
| `IPlayerStatsProvider`, `IProgression`, `RaceInfo`, `ProgressionSnapshot` | Enemy & Progression | Player & Combat (stats), UI (race select, XP bar), World (quest XP) |
| `IEnemyEncounters`, `EncounterRequest`, `EnemyDefeatedInfo`, `EncounterIds` | Enemy & Progression | World (spawn, quest kill counts, floor gates), UI |
| `XpGrantIds` | Core rule | Enemy & Progression (what to save) |
| `IInventory`, `ItemStack`, `WeaponInfo`, `ConsumableEffect`, `InventoryResult` | UI & Services | Player & Combat (weapon, potions), World (rewards, resources), UI |
| `IFactionState`, `IWorldProgress`, `ObjectiveInfo` | World & Quests | Progression (faction modifiers), UI (objective, floor, victory), death coordinator (respawn point) |
| `SaveData` (+ sections), `ISaveParticipant`, `SaveLoadPhase` | each owner: own section; UI & Services: coordinator | save coordinator |
| `GameDefinition`, `StableId`, `InterfaceRef<T>`, `LocalizationKeys`, `SystemOwner` | Core | everyone |

## Rules that prevent double counting

1. **Damage.** The attacker computes `IDamageFormula.ComputeOutgoing` (the race bonus `CharacterStats.PhysicalDamageBonus`/`MagicDamageBonus` is applied there once, as a multiplier; levels and factions never scale it); the receiver applies `Mitigate`, clamps HP at 0 and reports death once. Hits on dead targets and same-team hits are ignored.
   Targets are found only with `Damageables.Find`/`FindHostile(collider, team)`: the `IDamageable` sits on the character root (the player's is the object of `IPlayerCharacter.Root`), hit colliders are that object or its children.
2. **Player HP/MP.** Only Player & Combat changes current HP/MP. When `StatsChanged` changes max values, current values are clamped and never refilled. Potions: everyone except Player calls `IConsumableUser.TryUseConsumable`; Player calls `IInventory.TryConsume` and applies the effect (capped). The UI never calls `TryConsume` itself (that would remove the potion without healing). Before consuming, Player reads `IInventory.TryGetConsumableEffect` and refuses with `AlreadyFull` when `Consumables.WouldRestore` is false (a health potion with full HP is not spent, even if MP is missing). `ConsumableUsed` reports what was actually restored.
3. **XP.** Only Enemy & Progression grants XP, via `TryGrantXp(amount, grantId)`. It is idempotent per `grantId`. Enemy kills use the encounter ID; quests use the quest ID. `EnemyDefeated` is raised after XP is granted and carries `XpGranted` for display only. Grant IDs for which `XpGrantIds.IsPersistent` is true (quest IDs, any one-off reward) are written to `CharacterSaveData.grantedXpIds` and restored on load, so a quest reward is never granted again after loading. Encounter IDs are not stored: they are unique per save anyway.
4. **Items and gold.** Only `IInventory` changes items and gold, atomically. World grants quest rewards and gathered resources through it. A full inventory returns `InventoryFull` and never drops items silently. Vendor operations keep both gold and items unchanged on failure.
5. **Quests and floors.** World & Quests owns quest state, the faction choice, floors and the win state. It subscribes to `EnemyDefeated` and `IPlayerCharacter.Died`. Other systems only display these events. The faction is chosen through `IFactionChoice.TryChooseFaction` (UI dialogue opened on `FactionChoiceRequested`), not through gameplay key bindings. The blacksmith opens trade with `IVendorScreen.TryOpenVendor("npc.blacksmith")`. Interactables are triggered by World when `Player/Interact` fires; `IInteractionFocus` only tells UI and Player what is in range.
5a. **Moving the player.** Floor travel and save load use `IPlayerCharacter.Teleport` (keeps HP/MP, syncs the CharacterController). `Respawn` is only for the death coordinator.
6. **Death.** Player & Combat detects death (`Died`, once). A single death coordinator (UI & Services) does the rest: the 30 % resource penalty once, the death screen, the save, then `IWorldProgress.TryGetRespawnPoint` → `IPlayerCharacter.Respawn`.
7. **Save.** There is one versioned `SaveData` (current version **2**), written with `JsonUtility`, and each owner reads and writes only their section. The coordinator validates the file and calls `SaveData.TryUpgradeToCurrentVersion()` (fills missing sections/lists, upgrades v1 → v2), then calls `ReadFrom` in `SaveLoadPhase` order: character → inventory → world → player → UI. The enemy encounter manager is a participant in the first phase that writes nothing and, on new game and load, returns all enemies to the pool and forgets defeated IDs. A missing file means a new game (`ResetForNewGame`). An invalid file is kept for recovery and the game falls back to a safe start. The file is written to a temp file and then replaced. Settings are stored in a separate file.

## Not in Core on purpose

Ads, the localization service, audio, settings and UI screens are used by one owner only (UI & Services), so they stay in that owner's assembly; Core holds only the localization key rules. Enemy AI states, quest definitions, item definitions and spell logic are internal to their owners. If something becomes cross-system, propose it as a Core change in a PR.

## Change log

| Date | Branch | Change |
|---|---|---|
| 2026-12-08 | `feature/shared-core` | First version of the contracts. |
| 2026-12-08 | `integration/stage2` (local) | `ILanguageSource`/`LanguageCodes`; `IInventory.TryGetConsumableEffect`; `Consumables.WouldRestore` and the per-item meaning of `AlreadyFull`. |
| 2026-12-08 | `feature/integration-contracts` | After stage 1: `StableId.Spell`; `Damageables` and the root placement rule; `IPlayerCharacter.Teleport`; `IConsumableUser`; `IVendorScreen`; `IInteractable`/`IInteractionFocus`; `IFactionChoice`/`FactionInfo`; `EncounterIds` and `WorldSaveData.nextEncounterSequence`; `XpGrantIds` and `CharacterSaveData.grantedXpIds`; `SaveData` v2 with `TryUpgradeToCurrentVersion`; `LocalizationKeys` ownership rules; shared Noto Sans font. Adaptation steps per system: [INTEGRATION_PLAN.md](INTEGRATION_PLAN.md). |
| 2026-12-10 | `feature/game-content` | Stage 4: `CharacterStats` damage bonuses + `DamageMultiplier`; `IDialogueScreen`; `IWorldMap`; `IBossTarget`/`BossTargets`; `WorldSaveData.pendingRewards` (kept item rewards; filled with an empty list on upgrade). Content: [STORY_AND_CONTENT.md](STORY_AND_CONTENT.md). |

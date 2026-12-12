# Voxelheim — Integration plan after stage 1

Branch `feature/integration-contracts` (from `main` c2d9aa5) extends Core with what the four systems really needed in stage 1. This file lists what each owner changes to adopt it. Contract details: [SHARED_CONTRACTS.md](SHARED_CONTRACTS.md). Ownership: [OWNERSHIP.md](OWNERSHIP.md).

Nothing here adds a game mechanic: every step replaces a stage-1 workaround with the shared contract, or moves a file to its owner.

## Order

1. **Lead:** review and merge `feature/integration-contracts` into `main`.
2. **Each owner, in their worktree:**
   1. Commit the stage-1 work under **your own** Git identity, but leave out the two shared files that `main` now carries, byte-identical:
      - `ProjectSettings/QualitySettings.asset`: drop the local change with `git restore ProjectSettings/QualitySettings.asset`.
      - `Tools/Blender/voxel_kit.py`: delete the untracked copy.

      If either stays, `git merge` stops with "local changes would be overwritten".
   2. `git fetch origin` and `git merge origin/main`.
   3. Fix the compile break and do the adaptation steps below **in the same branch**.
   4. Run your EditMode and PlayMode tests, plus the Core tests.
   5. Open your PR.
3. **Merge feature PRs one at a time.** Suggested order: Enemy & Progression → UI & Services → World & Quests → Player & Combat. After each merge, the Core test `LocalizationTableRulesTests` must stay green.
4. **Lead:** wire the release scene with the new interfaces (see the end of this file).

## Compile break on merge (everyone)

`IPlayerCharacter` gained `Teleport(Vector3, Quaternion)`. Every implementer must add it, or the branch does not compile:

| Implementer | Owner | What to add |
|---|---|---|
| `Player/Runtime/PlayerVitals.cs` | Player & Combat | the real implementation (see P1) |
| `UI/Testing/StubPlayerCharacter.cs` | UI & Services | `transform.SetPositionAndRotation(...)` |
| `World/Testing/StubPlayerCharacter.cs` | World & Quests | `transform.SetPositionAndRotation(...)` + `Physics.SyncTransforms()` |
| `Enemies/Testing/StubPlayerCharacter.cs` | Enemy & Progression | `transform.SetPositionAndRotation(...)` |

No other existing signature changed. `SaveData.CurrentVersion` is now 2: tests that assert version 1 must use `SaveData.CurrentVersion`.

## Player & Combat (`feature/player-combat`)

| # | Change | Replaces |
|---|---|---|
| P1 | `PlayerVitals.Teleport`: ignore the call while dead. Otherwise set the pose, clear the motor velocity (`PlayerMotor`) and sync the CharacterController (`Physics.SyncTransforms()`, or disable and re-enable the controller). HP/MP stay unchanged and no `VitalsChanged` is raised. | World's static `FloorTravel.Teleport` |
| P2 | Implement `IConsumableUser` on the player (e.g. `PotionUser`): map `PotionUseResult` → `ConsumableUseResult` and raise `ConsumableUsed` with the restored HP/MP. The keyboard keys 3 and 4 use the same method. | UI's `UnityEvent<string>` + item-count guess |
| P3 | Melee (`MeleeAttacker`) and `FireballProjectile` use `Damageables.FindHostile(collider, Team)`. Keep `PlayerVitals` on the object of `Root`. | direct `GetComponentInParent<IDamageable>()` (same behaviour, one rule) |
| P4 | `SpellDefinition.IdCategory => StableId.Spell` | local `"spell"` constant |
| P5 | Show the mobile Interact button only while `IInteractionFocus.Current != null`. Decide with the team whether `Player/Interact` keeps the Hold interaction; a tap is friendlier on touch screens, and this is your input asset. | always-visible button |
| P6 | Mobile button labels: use the existing `ui.mobile_controls.*` keys and the shared Noto Sans font. | hard-coded labels |

Tests: Teleport keeps HP/MP and does nothing while dead; each `ConsumableUseResult` path; `ConsumableUsed` reports capped values.

## UI & Services (`feature/ui-services`)

| # | Change | Replaces |
|---|---|---|
| U1 | `StubPlayerCharacter.Teleport` (compile). | — |
| U2 | `GameUIController.RequestUseConsumable` calls `InterfaceRef<IConsumableUser>`. Build the message from `ConsumableUseResult` and `InventoryResult`, e.g. "already full" or "none left". The stub player implements `IConsumableUser`. | `useConsumableRequested` UnityEvent and the count comparison |
| U3 | Implement `IVendorScreen` (`TryOpenVendor` wraps `OpenVendor`; `VendorClosed` on close; `IsVendorOpen`). Return false when another overlay is open. | World's `Debug.Log` placeholder |
| U4 | Faction dialogue on `IFactionChoice`: open on `FactionChoiceRequested`; list `Factions` (`NameKey`/`DescriptionKey`); call `TryChooseFaction`. | World's 1/2 key bindings |
| U5 | Optional HUD interaction prompt from `IInteractionFocus` (agree with World which one shows on mobile). | — |
| U6 | `SaveCoordinator`: right after `JsonUtility.FromJson`, call `data.TryUpgradeToCurrentVersion()`. Treat `false` like an unknown version: keep the file and start safely. Add a v1 fixture test. | version check only |
| U7 | Remove the 10 keys `race.*.name/desc` and `faction.*.name/desc` from `ui.json`. Show races through `RaceInfo.NameKey` and factions through `FactionInfo.NameKey`. | duplicate keys (the Core test fails with them) |
| U8 | Switch UI `Text` components from `LegacyRuntime.ttf` to `Shared/Fonts/NotoSans` (Bold for titles) in `UIBuilder`, then rebuild `GameUI.prefab` with the builder. | Windows-only Cyrillic/Kazakh rendering |

Tests: the consumable message for each result; the vendor cannot open over the pause screen; the faction dialogue calls `TryChooseFaction` once; v1 → v2 load.

## World & Quests (`feature/world-quests`)

| # | Change | Replaces |
|---|---|---|
| W1 | `StubPlayerCharacter.Teleport`; `FloorTravel` and `StandaloneTestRig` call `world.Player.Teleport(pose.position, pose.rotation)`. Delete `FloorTravel.Teleport`. | static workaround |
| W2 | `WorldState` keeps `nextEncounterSequence` and saves/loads it in `WorldSaveData`. `EnemySpawnZone` uses `EncounterIds.Create(spawnId, state.TakeEncounterSequence())` instead of its per-zone `_counter`. `DungeonFloor.Begin` takes **one** sequence per entry and builds `EncounterIds.ForFloorSlot(floorId, slot, run)`. `FloorGate` gets the required IDs of that run. | fixed `floor.ruins_1.guard_1..3` (blocked on a second run) and per-session counters (reused after load) |
| W3 | `WorldProgress` implements `IFactionChoice`:<br>• `IsAwaitingFactionChoice` comes from the state;<br>• `Factions` are built with `FactionInfo.FromId`;<br>• `FactionChoiceRequested` is raised when the elder offers the choice;<br>• `TryChooseFaction` already exists.<br>Remove the Previous/Next keys from `NpcInteractable` once U4 is merged. | temporary key bindings |
| W4 | The `Interactable` base implements `IInteractable`. One `InteractionFocus` component implements `IInteractionFocus`: the nearest usable interactable in range, raising `CurrentChanged`. The Interact input stays in World. | per-object state only |
| W5 | The blacksmith calls `InterfaceRef<IVendorScreen>.TryOpenVendor(npcId)`. | `Debug.Log` placeholder |
| W6 | Keep `faction.*` in `world.json` (World owns it). `WorldLabel` uses the Noto Sans font. | — |

Tests: a second entry to `floor.ruins_1` activates 3 enemies with new IDs and clears again. The sequence survives save/load, so no ID repeats after load. `IFactionChoice` refuses a second choice.

## Enemy & Progression (`feature/enemy-rpg`)

| # | Change | Replaces |
|---|---|---|
| E1 | `StubPlayerCharacter.Teleport` (compile). | — |
| E2 | `ProgressionState.WriteTo` writes the grant IDs where `XpGrantIds.IsPersistent` is true to `character.grantedXpIds`; `ReadFrom` restores them. | "grant history restarts empty" |
| E3 | `EncounterManager` also implements `ISaveParticipant`:<br>• phase `CharacterAndProgression`;<br>• `WriteTo` does nothing;<br>• `ResetForNewGame` and `ReadFrom` call `DeactivateAll()` and clear the defeated set. | defeated IDs blocking spawns after an in-session load |
| E4 | `EnemyController` finds the player target with `Damageables.Find(root)`. Keep `EnemyHealth` on the enemy root in both prefabs. | same behaviour, one rule |
| E5 | Remove `faction.*.name/desc` (4 keys) from `progression.json`; keep `race.*`. | duplicate keys |
| E6 | Optional: log a warning in `TryActivate` for an ID where `EncounterIds.IsEncounterId` is false. | — |

Tests: a quest grant is refused after a save/load round trip, and an encounter grant is not written to the save. A defeated ID can be activated again after `ResetForNewGame`.

## Lead, after the feature merges

- Release scene wiring:

  | Interface | Implemented by | Wired into |
  |---|---|---|
  | `IConsumableUser` | Player | UI |
  | `IVendorScreen` | UI | World |
  | `IFactionChoice` | World | UI |
  | `IInteractionFocus` | World | UI and Player |

  Register `EncounterManager` with the save coordinator.
- Add `Overworld_Village`, `Ruins_Floor1` and the UI scene to Build Settings.
- Stage-1 items that are still open, but not part of this contract change:
  - a shared material library (World created its own 45 `VX_*.mat`; do not rework the existing ones yet);
  - the NavMesh agent radius;
  - consistent FBX root import settings;
  - `Time.timeScale = 0` in menus;
  - a test on a real Android phone.

## How the Core tests were checked against stage-1 content

With copies of the five stage-1 tables placed temporarily into this branch, `LocalizationTableRulesTests` reported exactly the expected problems, and every other key passed:
- 10 duplicate race/faction keys in `ui.json`;
- 4 faction keys in `progression.json`.

`SharedFontTests` found no missing glyph in any of them. The copies were removed afterwards.

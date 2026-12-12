# Test results — final polish (`feature/final-game-polish`)

All runs: Unity 6000.6.0f1, batch mode on the lead's laptop (Windows 11), full suites, no filter. GitHub has no CI for
this project, so these local runs are the only automated evidence. Raw NUnit XML: `Logs/` of the working copy
(not in Git; copied to `Voxelheim-defense/FinalPolish/Tests/`).

## Final tree (2026-12-11: AdMob SDK, release signing, menu / camera / label fixes)

Two full EditMode + PlayMode passes on the final code (commit 0682ecf plus documentation-only changes):

| Run | EditMode | PlayMode | XML |
|---|---|---|---|
| 1 | 619 / 619 passed | 60 total: 51 passed, 0 failed, 9 skipped | `final4-edit-1.xml`, `final4-play-1.xml` |
| 2 | 619 / 619 passed | 60 total: 51 passed, 0 failed, 9 skipped | `final4-edit-2.xml`, `final4-play-2.xml` |

New since 2026-12-10: 3 `WorldLabelTests` (EditMode) and `HeroCloseFadeTests.A_tree_crown_the_camera_has_entered_dissolves`
(PlayMode; it fails with the old fader, checked).

Previous final tree (2026-12-10, commit 4e0be60): EditMode 616/616 and PlayMode 50 passed, 9 skipped, in two runs
(`final3-*.xml`).

Baseline on `main` ff19bf5: EditMode 521, PlayMode 29 passed + 2 skipped.

The 9 skipped PlayMode tests are opt-in recorders, skipped by design unless an environment variable is set:
5 defense videos (`VOXELHEIM_GAME_VIDEO`), 2 profiling tests (`VOXELHEIM_PROFILE`), the menu-camp screenshots and the
combat-feel frame capture. Their recordings were made separately (see the defense folder).

The four `Full_game_loop_in_Game_unity` cases (orc/Iron Order, elf/Wildborn, human/Iron Order, elf mage with staff)
play the whole game in `Game.unity`: race select, village quests, gathering, trade, equipment, level-ups, faction quest,
three dungeon floors, both bosses, victory, save, reload and continue.

## Intermittent failure seen (not hidden)

The run just before the final one (`final2-play-2.xml`, tree 06656f4) had one failure:
`PlayerCombatSmokeTests.Hero_moves_fights_casts_and_respawns` — `"hero stands on the ground"` was false 0.3 s after
spawning. The same tree passed the other full run (`final2-play-1.xml`), 6 isolated runs of the Player PlayMode suite
and both final runs. A forced 4000 fps run (`Time.captureDeltaTime`) did not reproduce it. The cause is not known.
The assertion is unchanged; its message now prints position, raw `CharacterController.isGrounded`, time, deltaTime and
frame (commit 4e0be60) so the next failure shows the cause. Listed as a known issue.

## Existing tests changed in this stage, and why

| Test | Change | Reason |
|---|---|---|
| `HudV2Tests.Hud_layout_…_on_touch` (renamed `…keeps_the_slots_in_the_hotbar_and_display_only_on_touch`) | On touch the HUD slots stay in the bottom-centre hotbar, display-only | Agreed HUD layout: Attack / Magic are now buttons of the mobile controls in the right thumb cluster, so the HUD no longer moves its slots there as a second set of big buttons |
| `PlayerIntegrationTests.Mobile_prefab_labels_use_noto_sans_and_localized_keys` | Expects 1 text (Interact caption) instead of 3, and a pixel icon on Jump / Dodge / Attack / Magic | Requirement "icons without permanent text labels"; the contextual Interact button keeps its localized caption |
| `GameLoopPlayTests` (combat slots step) | Opens the Character page before reading the 3D hero preview | Inventory now has Items / Character / Progress tabs; the preview lives on Character |
| `AnimationShowcaseTests` (allowed behaviours list) | Adds the new polish components (staff bolts, movement FX, hit reaction, damage numbers) | New, agreed combat-feel components on the hero/enemies |
| `GameplayVideoTests`, `GameplayStoryVideoTests` | Rewritten as the 5 defense video recorders | Opt-in recorders, no assertions of other tests touched |
| `PlayerCombatSmokeTests` | Assertion message only | Diagnostics, see above |
| `MenuCampEditTests.Layout_seats_each_race_around_the_fire` | Facing check `Dot > 0.99` → `> 0.85` plus "turned towards the camera side" | Agreed menu fix (2026-12-11): the side heroes are turned ~26° towards the camera so their faces read in 3/4; they still face the fire side |

`HudV2Tests` also checks that the mobile controls cover at most 15 % of the screen; it failed at 15.34 % after the
merges. The buttons were made smaller (now 14.9 %), the test was not changed.

No test was disabled, ignored or loosened.

## New tests (summary)

Menu camp (scene, stage flow, race click, back), UI polish (design system, tabs, settings screen, toasts, level-up),
mobile controls (multitouch, joystick + camera + attack together, sensitivity, button scale, safe area, PC hidden),
settings v2 and save deletion with confirmation (incl. a corrupted settings / save file; the older
`SaveCoordinatorTests` corrupted-save tests still pass), audio (music director crossfades, cue players,
content), rewarded ads (single reward, close without reward, no network, no fill, double callbacks, revive / gold /
potion), death coordinator with rewarded revive, combat feel (hitstop, shake, damage numbers, roll direction, staff),
no-mana feedback. Camera near walls and bosses and staff reach are covered by tests from the previous stage.

## Not covered by automated tests

Real Android devices (touch, FPS, ads on device), the AdMob SDK itself (not installed — see
`Assets/_Project/Services/Ads/ADMOB_SETUP.md`), audio quality by ear. See `ANDROID_DEVICE_CHECKLIST.md`.

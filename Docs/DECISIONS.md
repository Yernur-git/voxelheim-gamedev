# DECISIONS.md — decisions, AI use, mistakes and fixes

Release gate from the GDD: "DECISIONS.md (actual AI mistakes and fixes)". Everything below happened and can be checked
in the Git history, the test result files or the build logs. Nothing is reconstructed or invented.

## 1. How AI was used

| Who | Tool | How |
|---|---|---|
| Daulet (lead) | Claude Code (Claude Opus, desktop app) | The lead gave stage tasks in Russian, reviewed the results and decided what to merge. Claude wrote most code, builders, tests, Blender/audio generator scripts and docs of stages 4–5 on the lead's instruction, ran Unity in batch mode, ran the tests and built the APK. For the final polish stage the lead's Claude session split the work into four parallel sub-agents, each in its own Git worktree and restricted to one ownership area (menu camp, UI, player/combat, audio/ads), and integrated their branches. |
| Yernur, Madiyar, Tileuzhan | — | **To be filled in by each member:** your own AI use, prompts that worked or failed, and your own mistakes. Do not copy the lead's entries. |

Authorship rule (OWNERSHIP.md, rule 8): commits record who actually made a change. Commits of stages 4–5 are
authored by the lead with a `Co-Authored-By: Claude` trailer. Where code in another member's area was written in the
lead's session, the commit message says so (e.g. "Player area (Tileuzhan); change made by the lead during
integration"). The members' own work is in their own commits and PRs from stages 1–3.

What AI was **not** allowed to do: push or merge without the lead's review, publish to Google Play, upload signing
keys or passwords, download third-party SDKs without the lead's explicit permission, invent FPS numbers, present
editor measurements as phone measurements, weaken or disable tests to get a green run.

## 2. Key technical decisions (final polish stage)

| Decision | Why | Alternatives considered |
|---|---|---|
| Main menu = a real additive 3D scene (`MenuCamp.unity`) loaded behind the menu, using the game's own camera | The brief forbids a static picture; one camera and one AudioListener avoid duplicate-listener and double-render bugs | A separate menu scene before Game.unity (longer loads, a second camera rig) |
| Menu/UI talk through a Core contract `IMenuStage` | UI (Yernur) and World (lead) stay independent; tests can drive either side | UI calling MenuCamp classes directly (cross-area coupling) |
| Sound through one static event hub `SoundCues` (Core) | Gameplay code raises cue IDs; the audio area decides clips, volumes, voice limits. Removed double playback from the old direct AudioSources | Each system owning AudioSources (duplicated sounds were already happening) |
| All music and SFX synthesised by our own Python scripts | No licence risk, reproducible from `Tools/Audio/` | Free asset packs (licence tracking, download needed) |
| Rewarded ads behind `IRewardedAds` + a real AdMob adapter compiled only with `VOXELHEIM_ADMOB` on Android, plus an editor-only test provider | PC and editor never call the mobile SDK (GDD rule); the test provider cannot ship in a device build | A fake that replaces the real adapter (forbidden by the brief) |
| Three quality tiers Low / Medium / High (Android default Medium, PC High) | Replaces Mobile/PC; settings menu maps 1:1 to quality levels | Only runtime tweaks of one asset |
| GPU Resident Drawer off on the High tier | Native editor crash (exit 139) in GRD's ObjectDispatcher when Game.unity loaded a second time in one session; with GRD off the full playthrough suite passes. Root cause inside Unity not found | Keeping GRD and skipping the test (forbidden) |
| LOD1 meshes as shadow proxies for trees, houses, rocks | Shadow pass of the village dropped by about 50k triangles with no visible change | Turning shadows off for props (visible loss) |
| Grass/flower detail hidden on the Low tier (`DetailDensityFollower`) | ~80k triangles in the village view on weak phones | Fewer grass chunks for all tiers |

## 3. AI mistakes and how they were found and fixed

| # | What went wrong | How it was found | Fix |
|---|---|---|---|
| 1 | Stage 4: the commit file list written by Python on Windows had CRLF line endings, so `git add` matched nothing and an **empty commit** was created | `git show --stat` of the new commit was empty | Converted the list to LF, reset the local (unpushed) ref; no published history rewritten |
| 2 | Stage 4: `gh release create --target <short sha>` failed ("target_commitish is invalid") | gh error | Used `--target main` after the merge |
| 3 | Unity's own Gradle step failed in the AI sandbox (`Unable to establish loopback connection`) | Build log | Documented workaround: run Unity's exported Gradle project directly with `JAVA_TOOL_OPTIONS` (Docs/android-build-troubleshooting.md) |
| 4 | Filtered PlayMode test runs hung: a test's scene cleanup unloaded Unity's `InitTestScene` | Run never finished; log analysis | Cleanup skips `InitTestScene*` |
| 5 | Final polish: the AI tried to start a sub-agent that would download the Google Mobile Ads SDK; the tool's safety check blocked it | Permission denial | Did not work around it. The adapter is written against the plugin API and compiled only with `VOXELHEIM_ADMOB`; installing the plugin is left to the lead (`ADMOB_SETUP.md`) |
| 6 | First "before" performance profile ran at the **PC** quality level instead of the Android default | The report header showed `PC_RPAsset` | Harness selects the level by name; the PC run is kept as `before-pc-quality.md` only for reference |
| 7 | The pooled-spawn benchmark looked 4× more expensive than Instantiate | The GC finder showed `LogStringToConsole` stack traces | The benchmark used non-standard encounter IDs, each activation logged a warning. IDs now use `EncounterIds.Create` |
| 8 | First "after" profile silently ran at **High** with a 60 FPS cap: the game re-applies its saved settings on load | Triangles doubled and main-thread median exactly 16.66 ms | Harness now sets the preset and removes the cap through `GameSettingsService`; each row records the active level. The invalid run was discarded |
| 9 | A test run in one worktree rewrote the **real** `voxelheim_settings.json` (shared persistentDataPath), failing another agent's "real files untouched" check | Failing assertion + file timestamp | Settings service writes to a temp folder in test runs (`DirectoryOverride` / test detection) |
| 10 | After merging UI and player work the touch HUD + controls covered 15.3 % of the screen (limit 15 %) | `HudV2Tests` failed on the merged tree | Test unchanged; thumb buttons made slightly smaller (attack 188→176 px, still the largest). Now 14.9 % |
| 11 | Scene rebuilds re-serialised unrelated assets (post-processing profile IDs, material floats) | `git diff` noise | Reverted unrelated noise before commits; regenerated content committed in one separate "rebuild" commit |
| 12 | `HudV2Tests`/`GameLoopPlayTests` expectations no longer matched the agreed new UI (slots display-only on touch; 3D preview on the Character tab) | Failing tests after the UI change | Tests updated with the reason written in the test and in the PR; no assertion removed |

## 4. Open decisions for the team

- Keep GPU Resident Drawer off on High (current) or investigate the Unity crash further.
- Install the Google Mobile Ads plugin and test rewarded ads on a phone (needs the lead's approval to download it).
- Release signing: create the upload keystore locally (never in Git) and build the signed AAB.
- FPS on three physical phones: not measured yet (`Docs/release/ANDROID_DEVICE_CHECKLIST.md`).

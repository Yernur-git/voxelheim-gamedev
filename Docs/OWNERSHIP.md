# Voxelheim — Ownership and File Boundaries

Status: accepted in `main` (PR #2); shared areas and localization ownership added 8 December 2026; responsibilities redistributed 9 December 2026 after the stage 3 integration and the Art Direction v2 / HUD v2 work. Confirm changes with the team and the instructor.

## Owners

| Owner | GitHub | Responsibility | Branch | Paths |
|---|---|---|---|---|
| Baltash Daulet (lead) | Dazulet | Game logic, integration, world and environment | `feature/world-quests` | `Assets/_Project/`: `World/`, `Quests/`, `Dungeons/`, `Progression/`, `Persistence/`, `Game/`; ArtDirection world and environment (see below); `Art/Source/Blender/World/`, `Art/Source/Blender/ArtDirection/AD_World*.blend`, `Tools/Blender/world_*.py`, `Tools/Blender/artdir_world*.py`, `artdir_game_terrain.py`, `artdir_voxel.py` |
| Bekbolat Yernur | Yernur-git | HUD, inventory and UI | `feature/ui-services` | `Assets/_Project/`: `UI/`, `Items/`, `Services/`, `Audio/` |
| Tokbergen Madiyar | AkamenYY | Enemy AI and behaviour | `feature/enemy-rpg` | `Assets/_Project/Enemies/` except `Enemies/Art/` |
| Kadirbek Tileuzhan | Tileuzhan99 | Characters, animations, camera and combat | `feature/player-combat` | `Assets/_Project/`: `Player/`, `Combat/`, `Input/`, `Enemies/Art/`; ArtDirection characters, animations, camera and combat effects (see below); `Art/Source/Blender/Player/`, `Art/Source/Blender/Enemies/`, `Art/Source/Blender/ArtDirection/AD_Hero*.blend` and `AD_Goblin*.blend`, `Tools/Blender/player_*.py`, `enemy_*.py`, `artdir_hero*.py`, `artdir_goblin*.py`, `artdir_rig.py`, `artdir_anim.py`, `artdir_weapons.py`, `Tools/Audio/artdir_sfx.py` |

Each owner keeps code, prefabs, data assets, materials and **their own test scene** inside their own paths, e.g. `Assets/_Project/Enemies/Scenes/EnemiesTest.unity`. Blender scripts go to `Tools/Blender/<area>_*.py`, and `.blend` sources to `Art/Source/Blender/<Area>/`. Enemy models and animations (`Enemies/Art/`, enemy Blender sources) belong to the characters and animations owner; enemy AI, data and prefabs stay with the enemy owner.

### `Assets/_Project/ArtDirection/` (one assembly, owners per path)

| Paths | Owner |
|---|---|
| `Models/AD_World*`, `Models/AD_GameTerrain.fbx`, `Models/AD_Stage.fbx`; `Shaders/AD_VoxelLit`, `AD_VoxelCommon`, `AD_VoxelWater`, `AD_SkyGradient`; `Materials/M_AD_Voxel`, `M_AD_Sky`, `M_AD_Water`; `Settings/`; `Runtime/ArtPreviewEnvironment.cs`; `Editor/GameArtPass.cs`, `Editor/ArtPreviewBuilder.cs`; `Scenes/ArtPreview.unity`; the three `.asmdef` files | Dazulet |
| `Models/AD_Hero.fbx`, `Models/AD_Goblin.fbx`, `Models/Rigged/`, `Models/Weapons/`; `Animation/`; `Prefabs/`; `Data/`; `Audio/`; `Runtime/Polish/`; `Shaders/AD_FxParticle`, `AD_WeaponTrail`; FX and trail materials; `Editor/AnimationPolishBuilder.cs`, `ArtDirectionRigPostprocessor.cs`, `ArtPlayableBuilder.cs`, `ArtPlayableCapture.cs`; `Scenes/ArtPlayable*` (test scene); `Tests/` | Tileuzhan99 |

Review videos and screenshots (`Art/Review/`) are not kept in Git; they are stored outside the repository.

## Shared areas (lead-controlled, reviewed PR only)

| Path | Rule |
|---|---|
| `Assets/_Project/Core/` | Shared contracts. Every change needs approval from the lead **and** from each affected owner. |
| `Assets/_Project/Shared/` | Shared assets used by several systems (now: the Noto Sans font, SIL OFL 1.1, with `OFL.txt`). Owners reference them, never copy or modify them. New third-party assets are added only after team approval and listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). |
| `Tools/Blender/voxel_kit.py`, `Tools/Blender/voxel_kit_selftest.py` | Shared voxel kit (palette `VX_<name>`, voxel meshes, rig helpers, FBX export). Lead only; ask for a new palette colour in a PR instead of a local copy. Area scripts stay `Tools/Blender/<area>_*.py`. |
| `Assets/_Project/Input/VoxelheimControls.inputactions` | Edited only by the characters, animations, camera and combat owner. Others ask for new actions in an issue or PR. One person edits the asset at a time. |
| `Assets/_Project/Scenes/` | Release scenes; scene wiring is done by the lead. The current `TestScene` is the lead's smoke scene. |
| `Assets/Settings/`, `ProjectSettings/`, `Packages/` | Lead only. No Unity upgrade and no new package without team approval. |
| `Assets/_Project/Editor/` | Lead only. Do **not** run `Voxelheim → Setup → Run All` on a working project: it recreates `TestScene` and resets Player Settings. |
| `.gitattributes`, `.gitignore`, `README.md`, `Docs/` | Lead; every owner keeps their own `Docs/DECISIONS-<name>.md` (or the format the course requires). |

## Localization ownership

Each owner keeps their own table in `Assets/_Project/<Area>/Resources/Localization/<area>.json`. A key is defined once, in its owner's table: **races (`race.*`) — Progression**, **factions (`faction.*`) — World**; the full prefix table is in [SHARED_CONTRACTS.md](SHARED_CONTRACTS.md#localization-localizationkeys). Other systems only read keys (for example the UI shows `race.human.name` from `RaceInfo.NameKey`). The Core test `LocalizationTableRulesTests` enforces this after merge.

## Rules

1. Never edit another owner's paths, scene, prefab or data asset. Ask the owner, or open an issue.
2. Never reference another owner's assembly. Use interfaces from `Voxelheim.Core` (see [SHARED_CONTRACTS.md](SHARED_CONTRACTS.md)). The ArtDirection assemblies are the lead's integration layer and may reference the system assemblies.
3. The first PR of each owner creates their folders with one asmdef per folder. Each asmdef references `Voxelheim.Core`, the owner's other areas, Unity packages (`Unity.InputSystem`, `Unity.AI.Navigation`, `UnityEngine.UI`/TextMeshPro…) and, only for Player/Combat/UI, `Voxelheim.Input`.
4. Branch from the accepted `main` SHA that contains Core. Open small PRs early. Merge only what compiles and passes the owner's smoke test.
5. Commit every asset **with** its `.meta`. Move and rename assets only inside Unity.
6. Test your system in your own scene with stub implementations of the interfaces you consume (e.g. a `StubInventory : MonoBehaviour, IInventory`). Do not wait for other owners.
7. No signing keys, passwords or ad unit IDs other than Google test IDs in Git.
8. Commits record who actually made the change (author and committer). Work done with Claude Code keeps the `Co-Authored-By: Claude …` trailer.

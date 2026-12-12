# Manual test checklist — three physical Android phones

Status: **not run.** No physical Android devices were available to the AI assistant; every row below is an *unconfirmed* criterion until a team member fills it in. Use the test APK from the defense folder (`Voxelheim-defense/APK/`), check its SHA-256 against `SHA256SUMS` first.

## Devices

| # | Phone model | Android version | SoC / RAM | Screen (px, aspect) | Tester | Date |
|---|---|---|---|---|---|---|
| 1 | | | | | | |
| 2 | | | | | | |
| 3 | | | | | | |

Pick, if possible: one low-end (2–3 GB RAM), one mid-range, one with a notch / punch hole or 20:9 screen.

## FPS evidence (release gate: stable 30+ FPS)

Measure with Android GPU Inspector, `adb shell dumpsys gfxinfo`, or the Unity Profiler attached to a Development build. Record the median and the worst 1 % for 60 s.

| Scene | Quality | Phone 1 | Phone 2 | Phone 3 |
|---|---|---|---|---|
| Main menu camp | Medium | | | |
| Village | Medium | | | |
| Overworld combat (5+ enemies) | Medium | | | |
| Dungeon floor 1 | Medium | | | |
| Dungeon floor 3 boss | Medium | | | |
| Village | Low | | | |

## Functional checks (✔ / ✘ / note per phone)

| Area | Check | 1 | 2 | 3 |
|---|---|---|---|---|
| Install | APK installs, icon and name correct, starts within 15 s | | | |
| Menu | Camp scene animates, music + fire sound, logo readable | | | |
| Menu | Continue hidden without a save, shown with one | | | |
| Race select | Tap on hero model selects it; tap on card selects it; Back reverses camera | | | |
| Start | Transition into the world, no black screen > 3 s | | | |
| Controls | Joystick + camera drag + attack at the same time (3 fingers) | | | |
| Controls | Jump and roll reachable with the right thumb; roll goes in move direction | | | |
| Controls | Interact button appears only near NPC / resource / door | | | |
| Controls | Nothing under the notch / rounded corners; landscape both ways | | | |
| HUD | HP/MP/XP readable, cooldown and "no mana" visible, minimap correct | | | |
| Combat | Sword fast chain, axe slow heavy, staff ranged; damage numbers; light shake | | | |
| Inventory | Tap item → details → assign to slot; comparison shown | | | |
| Character | 3D hero rotates with a finger; stats match race | | | |
| Trade | Buy/sell at the blacksmith, insufficient gold handled | | | |
| Dungeon | Floors 1–3, bosses, boss bar, victory screen | | | |
| Death | Death screen, resource loss shown once, retry works | | | |
| Settings | Low/Medium/High, FPS 30/60, volumes, sensitivity, button size apply and persist after restart | | | |
| Language | EN / RU / KZ: no missing glyphs, no cut text | | | |
| Save | Kill the app mid-game, reopen → Continue restores progress | | | |
| Save | Delete save asks for confirmation | | | |
| Ads | (AdMob build only) test rewarded ad: reward after full view only, close early → no reward, airplane mode → offer hidden | | | |
| Lifecycle | Home button / incoming call / screen off → resume without crash or lost input | | | |
| Thermal | 15 min play: no severe throttling (FPS after 15 min) | | | |

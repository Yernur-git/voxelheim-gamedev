# Voxelheim — Privacy Policy (draft)

Status: draft for the exam store-page package, updated 11 December 2026 (Google Mobile Ads SDK added). The app is not published.
Developer: the Voxelheim student team (see README). Contact: **[team contact e-mail — to be filled in before any publication]**.

This policy describes what the current build of Voxelheim actually does. It was written by checking the project settings and code, not copied from a template.

## Summary

- No account, no login, no cloud sync, no in-app purchases.
- The game's own code does not collect, send or sell personal data.
- Game progress and settings are stored **only on your device**.
- The Android build contains the **Google Mobile Ads SDK** for optional rewarded ads (Google's test ad IDs only in this build). The SDK talks to Google's servers; see section 3.

## 1. Data stored on your device

| File (in the app's private storage) | Contents | Why |
|---|---|---|
| `voxelheim_save.json` | Chosen race and faction, level, experience, health/mana, inventory, gold, equipped weapon, quest and dungeon progress, position | So you can continue your game |
| `voxelheim_settings.json` | Language, volume levels, graphics quality, FPS limit, camera sensitivity, button size | So your settings survive a restart |

These files never leave the device through the game. They are deleted when you uninstall the app, or when you use **Settings → Delete save** (the game always asks for confirmation first). The game also keeps the previous save as `voxelheim_save.json.bak`. A damaged save file is never deleted automatically: it is kept as `voxelheim_save.json.corrupt-<time>`, the backup is loaded if it is valid, otherwise a new game starts.

## 2. Permissions and services

- The build requests no dangerous Android permissions (nothing the user is asked for). Its manifest contains these
  normal permissions, checked in the 11 December 2026 APK: `INTERNET` and `ACCESS_NETWORK_STATE` (ads), `WAKE_LOCK`,
  `FOREGROUND_SERVICE`, and the advertising permissions the Google Mobile Ads SDK declares:
  `com.google.android.gms.permission.AD_ID`, `ACCESS_ADSERVICES_AD_ID`, `ACCESS_ADSERVICES_ATTRIBUTION`,
  `ACCESS_ADSERVICES_TOPICS`.
- The game's own code makes no network requests; only the Google Mobile Ads SDK does (section 3).
- Unity Analytics, Unity Cloud Diagnostics / crash reporting and other Unity online services are **disabled** in the project.
- The game does not use location, camera, microphone, contacts or files outside its own storage.

## 3. Optional rewarded ads (Google AdMob)

The game offers optional, voluntary rewarded ads: the player can choose to watch an ad to revive at the place of
death, receive bonus gold, or receive a health potion. Ads are never shown automatically, there are no banners or
interstitials, and the game can be finished without watching any ad. Without an internet connection the offers simply
do not appear.

The Android build contains the Google Mobile Ads SDK (Unity plugin 11.7.0, Android SDK `play-services-ads` 25.5.0).
When the game starts (already behind the main menu), the SDK is initialised and **one rewarded ad is requested in
the background** so it is
ready when the player wants it; this happens even if the player never watches an ad. This build uses only Google's
official **test** app and ad unit IDs, so no real advertising is shown and nobody is paid.

When the SDK is active, Google may collect device information — including the advertising ID, IP address (approximate
location), app and device diagnostics and ad interaction data — to deliver and measure ads, as described in
Google's policy https://policies.google.com/technologies/partner-sites and in Google's data disclosure for the SDK
https://developers.google.com/admob/android/privacy/play-data-disclosure. The game itself does not receive or store
this data. You can reset or delete the advertising ID in the Android settings.

Before publication with real ad IDs the team must add Google's consent flow (User Messaging Platform, already bundled
with the plugin but not yet used by the game) where it is legally required (EEA, UK, Switzerland), fill in the Play
Console data safety form from Google's disclosure above, and update this section.

## 4. Children

The game contains fantasy combat with no blood. It is not designed specifically for children under 13. A published version with ads would have to follow Google Play Families policies if it targeted children.

## 5. Changes

Any change to what the app collects will be reflected in this document before the corresponding build is distributed.

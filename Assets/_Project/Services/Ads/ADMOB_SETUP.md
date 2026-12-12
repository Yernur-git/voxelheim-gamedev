# AdMob rewarded ads — setup

The official **Google Mobile Ads Unity plugin 11.7.0** is installed (2026-12-11) and the Android build uses the real
SDK with Google's **test IDs**. Never commit real IDs.

| What | Value |
|---|---|
| Plugin | `Packages/com.google.ads.mobile-11.7.0.tgz` — Google's UPM release asset from `github.com/googleads/googleads-mobile-unity` (v11.7.0, Apache 2.0); depends on `com.unity.external-dependency-manager` 2.1.1 (Unity registry) |
| Android SDK | `play-services-ads` 25.5.0 and UMP 4.0.0, written by EDM into `Assets/Plugins/Android/mainTemplate.gradle`; Gradle downloads them from `maven.google.com` at build time (internet needed on the build machine) |
| Android app ID (test) | `ca-app-pub-3940256099942544~3347511713` (in `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset`, merged into the APK manifest) |
| Rewarded ad unit (test) | `ca-app-pub-3940256099942544/5224354917` (in code: `AdMobTestIds.AndroidRewardedUnitId`) |
| Scripting define | `VOXELHEIM_ADMOB` (Android only, in ProjectSettings) |
| Code | `AdMobRewardedBackend.cs` (compiled only with `VOXELHEIM_ADMOB && UNITY_ANDROID && !UNITY_EDITOR`) |
| Setup script | `Assets/_Project/Editor/AdMobProjectSetup.cs` — menu *Voxelheim → Build → Apply AdMob Setup (test IDs)*; idempotent |

Checked on 2026-12-11: the IL2CPP Android player compiles with the adapter, and the APK manifest contains
`com.google.android.gms.ads.AdActivity` and the test `APPLICATION_ID`. **Not yet checked on a phone** (no device
connected): loading, showing and rewarding a test ad on Android are still unconfirmed.

## Updating the plugin later

Download the new `com.google.ads.mobile-<version>.tgz` from Google's GitHub release, replace the file in `Packages/`,
update the `file:` entry in `Packages/manifest.json`, open Unity, run the setup menu item above (it re-runs the
resolver), check `mainTemplate.gradle`, and update `Docs/THIRD_PARTY_NOTICES.md`.

## Before real ads (not now)

Real app / unit IDs from the AdMob account, Google's consent flow (UMP, bundled with the plugin but not used by the game
yet) where legally required, the Play Console data safety form and the privacy policy update
(`Docs/release/PRIVACY_POLICY.md`, section 3).

## How to check on a device

- Die → the death screen shows *Revive* (only once the test ad is loaded). Tap it → Google's test rewarded ad
  ("Test Ad" label) → watch to the end → you stand at the death spot with full health and the resources lost on that
  death are back. Close the ad early → no revive, the button may be used again for this death.
- Vendor → *+50 gold* and *+1 health potion* buttons → after a reward each goes on a 3-minute cooldown.
- Airplane mode → the buttons disappear (load fails, retries 5 s, 10 s, 20 s … up to 2 min, and again on app resume).
- While the ad is open the game is paused (time scale 0, audio paused); after closing it resumes exactly as before
  (the death screen stays paused). Sending the app to the background during the ad and coming back keeps it paused.

## Behaviour guarantees (covered by EditMode tests in `Services/Ads/Tests/EditMode`)

- The reward is granted **only** from the SDK's user-earned-reward callback; closing early, failing to show or having no
  ad never grants anything.
- Exactly one result per show; duplicate or late callbacks are ignored; a reward that arrives up to 0.75 s after the
  close callback still counts.
- SDK callbacks are moved to the Unity main thread (`MainThreadQueue`), even if the SDK raises them on another thread.
- In the Editor a configurable **test provider** is used (`RewardedAdsBehaviour` → *Editor only*: outcome Reward /
  CloseEarly / FailToShow / Unavailable and the fake ad duration). It is compiled only in the Editor, so a device build
  can never use it. Desktop builds and Android builds without the define use `UnavailableAdBackend` (no offers).
- No banners, no interstitials, no forced ads; nothing in the main path needs an ad.

## Note for the UI death screen

After a successful *Revive* the player is already alive at the death spot (`IPlayerCharacter.Respawn` was called and
`VitalsChanged` fired). The death coordinator must treat that as the end of the pending death (hide the death screen and
clear its "awaiting retry" state) — see the services report for the exact change.

using System;

namespace Voxelheim.Core
{
    /// <summary>Where a voluntary rewarded ad is offered. Ads are never required to finish the game.</summary>
    public enum RewardedPlacement
    {
        /// <summary>After death: revive on the spot and keep the resources lost on death.</summary>
        Revive = 0,

        /// <summary>At the vendor: extra gold.</summary>
        BonusGold = 1,

        /// <summary>At the vendor: one health potion.</summary>
        HealthPotion = 2,
    }

    public enum RewardedAdResult
    {
        /// <summary>The ad SDK confirmed the reward (its reward callback fired).</summary>
        Rewarded = 0,

        /// <summary>The ad was closed before the reward was earned.</summary>
        Closed = 1,

        /// <summary>The ad failed to show.</summary>
        Failed = 2,

        /// <summary>No ad is loaded (no internet, no fill, unsupported platform).</summary>
        Unavailable = 3,
    }

    /// <summary>
    /// A rewarded ad provider (UI &amp; Services). Real AdMob on Android devices, a test provider in the editor and in
    /// tests. <see cref="Show"/> reports exactly one result per call; <see cref="RewardedAdResult.Rewarded"/> only after
    /// the SDK reward callback.
    /// </summary>
    public interface IRewardedAds
    {
        bool IsReady { get; }

        /// <summary>True while an ad is on screen (the game is paused).</summary>
        bool IsShowing { get; }

        event Action ReadyChanged;

        void Show(RewardedPlacement placement, Action<RewardedAdResult> onResult);
    }

    /// <summary>
    /// Rewarded offers shown by the UI (death screen, vendor). Grants each reward at most once per watched ad, through
    /// the owners' public APIs (inventory, gold, player revive).
    /// </summary>
    public interface IRewardedOffers
    {
        /// <summary>True when the offer may be shown now (an ad is ready and the offer is still allowed).</summary>
        bool CanOffer(RewardedPlacement placement);

        /// <summary>Short reward description key for the button (localization key).</summary>
        string RewardTextKey(RewardedPlacement placement);

        event Action Changed;

        /// <summary>Shows the ad; <paramref name="onDone"/> gets true when the reward was granted.</summary>
        void Claim(RewardedPlacement placement, Action<bool> onDone);
    }
}

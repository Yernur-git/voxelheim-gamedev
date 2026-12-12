// Real AdMob rewarded ads on Android devices. Compiled only when the official Google Mobile Ads Unity plugin is
// installed and the scripting define VOXELHEIM_ADMOB is set for Android (see ADMOB_SETUP.md). In the Editor, on
// desktop and in Android builds without the define, RewardedAdsBehaviour uses another backend and this file is empty.
#if VOXELHEIM_ADMOB && UNITY_ANDROID && !UNITY_EDITOR
using System;
using GoogleMobileAds.Api;

namespace Voxelheim.Services.Ads
{
    /// <summary>
    /// Google Mobile Ads (GoogleMobileAds.Api) rewarded ad: MobileAds.Initialize → RewardedAd.Load(unit, AdRequest) →
    /// RewardedAd.Show(onUserEarnedReward) with OnAdFullScreenContentClosed / OnAdFullScreenContentFailed. Each loaded
    /// ad is shown once and destroyed before the next load. The reward is reported only from the SDK reward callback.
    /// Callbacks are forwarded as they come; <see cref="RewardedAdsController"/> moves them to the main thread.
    /// </summary>
    public sealed class AdMobRewardedBackend : IRewardedAdBackend
    {
        private readonly string _unitId;
        private RewardedAd _ad;

        public AdMobRewardedBackend(string unitId)
        {
            _unitId = unitId;
        }

        public void Initialize(Action onInitialized)
        {
            // SDK callbacks may come on a Java thread; RewardedAdsController moves every result to the Unity main thread
            // (MainThreadQueue). MobileAds.RaiseAdEventsOnUnityMainThread is obsolete since plugin 11.x.
            MobileAds.Initialize(_ => onInitialized?.Invoke());
        }

        public void Load(Action onLoaded, Action<string> onFailed)
        {
            Discard();
            RewardedAd.Load(_unitId, new AdRequest(), (RewardedAd ad, LoadAdError error) =>
            {
                if (error != null || ad == null)
                {
                    onFailed?.Invoke(error != null ? error.GetMessage() : "no ad returned");
                    return;
                }

                _ad = ad;
                onLoaded?.Invoke();
            });
        }

        public bool CanShow => _ad != null && _ad.CanShowAd();

        public void Show(Action onReward, Action onClosed, Action<string> onFailed)
        {
            var ad = _ad;
            if (ad == null || !ad.CanShowAd())
            {
                onFailed?.Invoke("rewarded ad not ready");
                return;
            }

            _ad = null; // one show per loaded ad
            ad.OnAdFullScreenContentClosed += () =>
            {
                onClosed?.Invoke();
                ad.Destroy();
            };
            ad.OnAdFullScreenContentFailed += (AdError error) =>
            {
                onFailed?.Invoke(error != null ? error.GetMessage() : "failed to show");
                ad.Destroy();
            };
            ad.Show((Reward reward) => onReward?.Invoke());
        }

        public void Discard()
        {
            if (_ad == null) return;
            _ad.Destroy();
            _ad = null;
        }
    }
}
#endif

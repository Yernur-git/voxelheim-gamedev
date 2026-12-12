using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Services.Ads
{
    /// <summary>
    /// Scene adapter of <see cref="RewardedAdsController"/> implementing <see cref="IRewardedAds"/>. Picks the backend
    /// by platform at compile time: real AdMob on Android devices when the plugin and the VOXELHEIM_ADMOB define are
    /// present; the configurable test provider only in the Unity Editor; otherwise no ads (offers stay hidden). The
    /// Android path is never replaced by the test provider. Ticks with unscaled time (the game is paused during ads).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RewardedAdsBehaviour : MonoBehaviour, IRewardedAds
    {
#pragma warning disable 0414 // read only in the Editor
        [Header("Editor only (test provider)")]
        [SerializeField, Tooltip("What happens when an ad is shown in the Editor.")]
        private int editorOutcome; // TestAdOutcome: 0 Reward, 1 CloseEarly, 2 FailToShow, 3 Unavailable

        [SerializeField, Tooltip("Seconds the fake ad stays 'on screen' in the Editor.")]
        private float editorAdSeconds = 1.5f;
#pragma warning restore 0414

        private RewardedAdsController _controller;
        private IRewardedAdBackend _testOverride;

        public RewardedAdsController Controller
        {
            get
            {
                EnsureController();
                return _controller;
            }
        }

        /// <summary>Name of the backend in use (diagnostics, tests).</summary>
        public string BackendName { get; private set; }

        public bool IsReady => Controller.IsReady;
        public bool IsShowing => Controller.IsShowing;

        public event Action ReadyChanged
        {
            add => Controller.ReadyChanged += value;
            remove => Controller.ReadyChanged -= value;
        }

        public void Show(RewardedPlacement placement, Action<RewardedAdResult> onResult) => Controller.Show(placement, onResult);

        /// <summary>Tests: use this backend instead of the platform one (call before the first use).</summary>
        public void UseBackendForTests(IRewardedAdBackend backend)
        {
            _testOverride = backend;
            _controller?.Dispose();
            _controller = null;
            EnsureController();
        }

        private void Start() => Controller.Start();

        private void Update() => Controller.Tick(Time.unscaledDeltaTime);

        private void OnApplicationPause(bool paused) => _controller?.OnApplicationPause(paused);

        private void OnDestroy()
        {
            _controller?.Dispose();
            _controller = null;
        }

        private void EnsureController()
        {
            if (_controller != null) return;
            var backend = _testOverride ?? CreatePlatformBackend();
            BackendName = backend.GetType().Name;
            var pause = new AdPauseGuard(() => Time.timeScale, v => Time.timeScale = v, () => AudioListener.pause, v => AudioListener.pause = v);
            _controller = new RewardedAdsController(backend, pause, () => Time.realtimeSinceStartup);
        }

        private IRewardedAdBackend CreatePlatformBackend()
        {
#if VOXELHEIM_ADMOB && UNITY_ANDROID && !UNITY_EDITOR
            return new AdMobRewardedBackend(AdMobTestIds.AndroidRewardedUnitId);
#elif UNITY_EDITOR
            return new TestRewardedAdBackend { Outcome = (TestAdOutcome)Mathf.Clamp(editorOutcome, 0, 3), CallbackDelay = editorAdSeconds };
#else
            return new UnavailableAdBackend();
#endif
        }
    }
}

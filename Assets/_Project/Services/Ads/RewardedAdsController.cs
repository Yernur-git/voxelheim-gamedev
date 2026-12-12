using System;
using Voxelheim.Core;

namespace Voxelheim.Services.Ads
{
    /// <summary>
    /// An ad SDK wrapper. Callbacks may come from any thread, in any order and more than once; the controller marshals
    /// and de-duplicates them.
    /// </summary>
    public interface IRewardedAdBackend
    {
        void Initialize(Action onInitialized);

        void Load(Action onLoaded, Action<string> onFailed);

        /// <summary>A loaded ad that can be shown now.</summary>
        bool CanShow { get; }

        /// <summary>Shows the loaded ad. onReward = the SDK's user-earned-reward callback.</summary>
        void Show(Action onReward, Action onClosed, Action<string> onFailed);

        /// <summary>Releases the loaded ad (expired or the app is closing).</summary>
        void Discard();
    }

    /// <summary>A backend that needs a clock (the editor/test provider's delayed callbacks).</summary>
    public interface ITickableAdBackend
    {
        void Tick(float now);
    }

    /// <summary>No ads on this platform/build (desktop, Android without the plugin): never ready, offers stay hidden.</summary>
    public sealed class UnavailableAdBackend : IRewardedAdBackend
    {
        public void Initialize(Action onInitialized) => onInitialized?.Invoke();
        public void Load(Action onLoaded, Action<string> onFailed) => onFailed?.Invoke("rewarded ads are not available in this build");
        public bool CanShow => false;
        public void Show(Action onReward, Action onClosed, Action<string> onFailed) => onFailed?.Invoke("unavailable");
        public void Discard() { }
    }

    /// <summary>
    /// Plain C# rewarded-ad flow implementing <see cref="IRewardedAds"/>: initialize → load → (show → result) → load
    /// again; failed loads retry with <see cref="AdRetryBackoff"/>; loaded ads older than 55 minutes are replaced
    /// (AdMob ads expire after an hour). Every SDK callback goes through <see cref="MainThreadQueue"/> and is handled in
    /// <see cref="Tick"/>. One result per <see cref="Show"/> (<see cref="RewardedAdSession"/>); the game is paused while
    /// the ad is on screen (<see cref="AdPauseGuard"/>).
    /// </summary>
    public sealed class RewardedAdsController : IRewardedAds, IDisposable
    {
        private enum State
        {
            NotStarted,
            Initializing,
            Waiting,
            Loading,
            Ready,
            Showing,
        }

        public const float ExpirySeconds = 55f * 60f;

        private readonly IRewardedAdBackend _backend;
        private readonly AdPauseGuard _pause;
        private readonly Func<float> _clock;
        private readonly AdRetryBackoff _backoff;
        private readonly MainThreadQueue _queue = new MainThreadQueue();
        private readonly RewardedAdSession _session = new RewardedAdSession();
        private State _state = State.NotStarted;
        private float _nextLoadAt;
        private float _loadedAt;
        private int _generation;
        private Action<RewardedAdResult> _onResult;
        private bool _appPaused;
        private bool _lastReady;

        public RewardedAdsController(IRewardedAdBackend backend, AdPauseGuard pause, Func<float> clock, AdRetryBackoff backoff = null)
        {
            _backend = backend ?? new UnavailableAdBackend();
            _pause = pause;
            _clock = clock;
            _backoff = backoff ?? new AdRetryBackoff();
        }

        public bool IsReady => _state == State.Ready && _backend.CanShow;
        public bool IsShowing => _state == State.Showing;
        public int LoadAttempts { get; private set; }
        public float NextLoadAt => _nextLoadAt;
        public RewardedAdSession Session => _session;
        public MainThreadQueue Queue => _queue;

        public event Action ReadyChanged;

        public void Start()
        {
            if (_state != State.NotStarted) return;
            _state = State.Initializing;
            _backend.Initialize(() => _queue.Enqueue(OnInitialized));
        }

        public void Show(RewardedPlacement placement, Action<RewardedAdResult> onResult)
        {
            if (_state == State.Showing)
            {
                onResult?.Invoke(RewardedAdResult.Failed); // one ad at a time
                return;
            }

            if (!IsReady)
            {
                onResult?.Invoke(RewardedAdResult.Unavailable);
                return;
            }

            _state = State.Showing;
            _onResult = onResult;
            _session.Begin();
            _pause?.Pause();
            NotifyReady();
            var gen = ++_generation;
            try
            {
                _backend.Show(
                    () => _queue.Enqueue(() => { if (gen == _generation) _session.OnReward(_clock()); }),
                    () => _queue.Enqueue(() => { if (gen == _generation) _session.OnClosed(_clock()); }),
                    _ => _queue.Enqueue(() => { if (gen == _generation) _session.OnFailed(_clock()); }));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogException(e);
                _session.OnFailed(_clock());
            }
        }

        /// <summary>Runs queued SDK callbacks, finishes shows, retries loads. Call every frame (unscaled dt).</summary>
        public void Tick(float dt)
        {
            var now = _clock();
            if (_backend is ITickableAdBackend tickable) tickable.Tick(now);
            _queue.Drain();

            if (_state == State.Showing)
            {
                _session.Tick(now, _appPaused ? 0f : Math.Min(dt, 0.1f));
                if (_session.Result.HasValue) FinishShow(_session.Result.Value);
            }

            if (_state == State.Waiting && now >= _nextLoadAt && !_appPaused) Load();
            if (_state == State.Ready && now - _loadedAt > ExpirySeconds)
            {
                _backend.Discard();
                Load();
            }

            NotifyReady();
        }

        /// <summary>Unity's OnApplicationPause: keep the game paused if the ad is still open, retry loading on resume.</summary>
        public void OnApplicationPause(bool paused)
        {
            _appPaused = paused;
            if (paused) return;
            if (_state == State.Showing) _pause?.Reassert();
            if (_state == State.Waiting) _nextLoadAt = Math.Min(_nextLoadAt, _clock());
        }

        public void Dispose()
        {
            if (_state == State.Showing) FinishShow(RewardedAdResult.Closed);
            _pause?.Resume();
            _backend.Discard();
        }

        private void OnInitialized()
        {
            if (_state == State.Initializing) Load();
        }

        private void Load()
        {
            _state = State.Loading;
            LoadAttempts++;
            var gen = _generation;
            try
            {
                _backend.Load(() => _queue.Enqueue(() => OnLoaded(gen)), error => _queue.Enqueue(() => OnLoadFailed(gen, error)));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogException(e);
                OnLoadFailed(gen, e.Message);
            }
        }

        private void OnLoaded(int gen)
        {
            if (_state != State.Loading || gen != _generation) return;
            _state = State.Ready;
            _loadedAt = _clock();
            _backoff.Reset();
            NotifyReady();
        }

        private void OnLoadFailed(int gen, string error)
        {
            if (_state != State.Loading || gen != _generation) return;
            _state = State.Waiting;
            _nextLoadAt = _clock() + _backoff.NextDelay();
            NotifyReady();
        }

        private void FinishShow(RewardedAdResult result)
        {
            _generation++; // late callbacks of this ad are ignored from now on
            _pause?.Resume();
            _state = State.Waiting;
            _nextLoadAt = _clock(); // load the next ad right away
            var callback = _onResult;
            _onResult = null;
            NotifyReady();
            callback?.Invoke(result);
        }

        private void NotifyReady()
        {
            var ready = IsReady;
            if (ready == _lastReady) return;
            _lastReady = ready;
            ReadyChanged?.Invoke();
        }
    }
}

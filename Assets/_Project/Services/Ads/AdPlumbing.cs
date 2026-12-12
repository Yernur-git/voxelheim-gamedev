using System;
using System.Collections.Generic;

namespace Voxelheim.Services.Ads
{
    /// <summary>Google's official TEST IDs. Never put real ad unit IDs into the repository (OWNERSHIP rule 7).</summary>
    public static class AdMobTestIds
    {
        public const string AndroidAppId = "ca-app-pub-3940256099942544~3347511713";
        public const string AndroidRewardedUnitId = "ca-app-pub-3940256099942544/5224354917";
    }

    /// <summary>
    /// Thread-safe queue that moves ad SDK callbacks onto the Unity main thread: callbacks are enqueued from any
    /// thread and run in <see cref="Drain"/> (called from Update).
    /// </summary>
    public sealed class MainThreadQueue
    {
        private readonly object _lock = new object();
        private List<Action> _pending = new List<Action>();
        private List<Action> _running = new List<Action>();

        public int Count
        {
            get
            {
                lock (_lock) return _pending.Count;
            }
        }

        public void Enqueue(Action action)
        {
            if (action == null) return;
            lock (_lock) _pending.Add(action);
        }

        /// <summary>Runs everything queued so far (actions queued while draining run next time).</summary>
        public int Drain()
        {
            lock (_lock)
            {
                if (_pending.Count == 0) return 0;
                var t = _running;
                _running = _pending;
                _pending = t;
            }

            var n = _running.Count;
            for (var i = 0; i < n; i++)
            {
                try
                {
                    _running[i]();
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogException(e);
                }
            }

            _running.Clear();
            return n;
        }
    }

    /// <summary>Exponential retry delays for failed ad loads (no internet, no fill): 5, 10, 20, 40, 80, then 120 s.</summary>
    public sealed class AdRetryBackoff
    {
        private readonly float _first;
        private readonly float _max;
        private int _failures;

        public AdRetryBackoff(float first = 5f, float max = 120f)
        {
            _first = first;
            _max = max;
        }

        public int Failures => _failures;

        /// <summary>Delay before the next attempt after one more failure.</summary>
        public float NextDelay()
        {
            var d = _first * (float)Math.Pow(2, Math.Min(_failures, 10));
            _failures++;
            return d > _max ? _max : d;
        }

        public void Reset() => _failures = 0;
    }

    /// <summary>
    /// Pauses the game while an ad is on screen (time scale 0 and the AudioListener paused) and restores exactly the
    /// previous state afterwards — also when the death screen had already paused time. Re-applied after the app comes
    /// back from the background while the ad is still open.
    /// </summary>
    public sealed class AdPauseGuard
    {
        private readonly Func<float> _getTimeScale;
        private readonly Action<float> _setTimeScale;
        private readonly Func<bool> _getAudioPaused;
        private readonly Action<bool> _setAudioPaused;
        private float _savedTimeScale = 1f;
        private bool _savedAudioPaused;

        public AdPauseGuard(Func<float> getTimeScale, Action<float> setTimeScale, Func<bool> getAudioPaused, Action<bool> setAudioPaused)
        {
            _getTimeScale = getTimeScale;
            _setTimeScale = setTimeScale;
            _getAudioPaused = getAudioPaused;
            _setAudioPaused = setAudioPaused;
        }

        public bool IsPaused { get; private set; }

        public void Pause()
        {
            if (IsPaused) return;
            _savedTimeScale = _getTimeScale();
            _savedAudioPaused = _getAudioPaused();
            IsPaused = true;
            Apply();
        }

        /// <summary>After the app returned from the background with the ad still open.</summary>
        public void Reassert()
        {
            if (IsPaused) Apply();
        }

        public void Resume()
        {
            if (!IsPaused) return;
            IsPaused = false;
            _setTimeScale(_savedTimeScale);
            _setAudioPaused(_savedAudioPaused);
        }

        private void Apply()
        {
            _setTimeScale(0f);
            _setAudioPaused(true);
        }
    }

    /// <summary>
    /// The result of one Show request. SDK callbacks may arrive in any order and more than once; exactly one
    /// result is reported: <see cref="Voxelheim.Core.RewardedAdResult.Rewarded"/> only after the reward callback
    /// (also when it comes shortly after the close callback), <c>Closed</c> when the ad closed without a reward,
    /// <c>Failed</c> when it failed to show.
    /// </summary>
    public sealed class RewardedAdSession
    {
        private float _closedAt;
        private float _foreground;

        /// <summary>Seconds to wait after a close for a late reward callback.</summary>
        public float RewardGraceSeconds { get; set; } = 0.75f;

        /// <summary>Seconds of running (foreground) game time without any callback after which the show is a failure.</summary>
        public float WatchdogSeconds { get; set; } = 30f;

        public bool IsActive { get; private set; }
        public bool Rewarded { get; private set; }
        public bool Closed { get; private set; }

        /// <summary>The single result; set once.</summary>
        public Voxelheim.Core.RewardedAdResult? Result { get; private set; }

        public void Begin()
        {
            IsActive = true;
            Rewarded = false;
            Closed = false;
            Result = null;
            _foreground = 0f;
        }

        public void OnReward(float now)
        {
            if (!IsActive) return;
            Rewarded = true;
            _foreground = 0f;
            if (Closed) Finish(Voxelheim.Core.RewardedAdResult.Rewarded);
        }

        public void OnClosed(float now)
        {
            if (!IsActive || Closed) return;
            Closed = true;
            _closedAt = now;
            if (Rewarded) Finish(Voxelheim.Core.RewardedAdResult.Rewarded);
        }

        public void OnFailed(float now)
        {
            if (!IsActive) return;
            Finish(Rewarded ? Voxelheim.Core.RewardedAdResult.Rewarded : Voxelheim.Core.RewardedAdResult.Failed);
        }

        /// <summary>Advances the grace period and the watchdog (dt = running game time since the last tick).</summary>
        public void Tick(float now, float dt)
        {
            if (!IsActive) return;
            if (Closed)
            {
                if (now - _closedAt >= RewardGraceSeconds) Finish(Voxelheim.Core.RewardedAdResult.Closed);
                return;
            }

            _foreground += dt;
            if (_foreground >= WatchdogSeconds) Finish(Rewarded ? Voxelheim.Core.RewardedAdResult.Rewarded : Voxelheim.Core.RewardedAdResult.Failed);
        }

        private void Finish(Voxelheim.Core.RewardedAdResult result)
        {
            if (Result.HasValue) return;
            Result = result;
            IsActive = false;
        }
    }
}

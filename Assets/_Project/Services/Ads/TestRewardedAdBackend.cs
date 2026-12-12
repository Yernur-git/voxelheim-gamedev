#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading;

namespace Voxelheim.Services.Ads
{
    /// <summary>What the editor/test ad provider does when an ad is shown.</summary>
    public enum TestAdOutcome
    {
        /// <summary>The user watches to the end: reward callback, then close.</summary>
        Reward = 0,

        /// <summary>The user closes the ad early: close callback only.</summary>
        CloseEarly = 1,

        /// <summary>The ad fails to show.</summary>
        FailToShow = 2,

        /// <summary>No ad ever loads (no internet / no fill): offers stay hidden.</summary>
        Unavailable = 3,
    }

    /// <summary>
    /// Editor and test stand-in for the ad SDK (compiled only in the Editor: a player build can never select it).
    /// Configurable outcome, delayed callbacks, duplicated callbacks, reward-after-close ordering, failing loads and
    /// callbacks from a worker thread, to exercise the controller the way a real SDK can behave.
    /// </summary>
    public sealed class TestRewardedAdBackend : IRewardedAdBackend, ITickableAdBackend
    {
        private readonly List<(float Due, Action Action)> _scheduled = new List<(float, Action)>();
        private float _now;
        private bool _loaded;

        public TestAdOutcome Outcome = TestAdOutcome.Reward;

        /// <summary>Seconds between Show and the first callback (and between callbacks).</summary>
        public float CallbackDelay;

        /// <summary>Every callback fires twice.</summary>
        public bool DuplicateCallbacks;

        /// <summary>Close is reported before the reward (some SDK versions do this).</summary>
        public bool RewardAfterClose;

        /// <summary>The next N loads fail (then they succeed, unless Outcome is Unavailable).</summary>
        public int FailNextLoads;

        /// <summary>Callbacks are raised from a thread-pool thread (like an SDK without main-thread dispatch).</summary>
        public bool CallbacksFromWorkerThread;

        public int Loads { get; private set; }
        public int Shows { get; private set; }

        public bool CanShow => _loaded;

        public void Initialize(Action onInitialized) => Raise(onInitialized);

        public void Load(Action onLoaded, Action<string> onFailed)
        {
            Loads++;
            if (Outcome == TestAdOutcome.Unavailable || FailNextLoads > 0)
            {
                if (FailNextLoads > 0) FailNextLoads--;
                Raise(() => onFailed?.Invoke("test: no fill"));
                return;
            }

            _loaded = true;
            Raise(onLoaded);
        }

        public void Show(Action onReward, Action onClosed, Action<string> onFailed)
        {
            Shows++;
            if (!_loaded)
            {
                Schedule(0f, () => onFailed?.Invoke("test: not loaded"));
                return;
            }

            _loaded = false; // an ad is shown once
            var d = CallbackDelay;
            switch (Outcome)
            {
                case TestAdOutcome.Reward:
                    if (RewardAfterClose)
                    {
                        Schedule(d, onClosed);
                        Schedule(d * 1.5f + 0.1f, onReward);
                    }
                    else
                    {
                        Schedule(d, onReward);
                        Schedule(d * 1.5f + 0.05f, onClosed);
                    }

                    break;
                case TestAdOutcome.CloseEarly:
                    Schedule(d, onClosed);
                    break;
                default:
                    Schedule(d, () => onFailed?.Invoke("test: failed to show"));
                    break;
            }
        }

        public void Discard() => _loaded = false;

        public void Tick(float now)
        {
            _now = now;
            for (var i = 0; i < _scheduled.Count; i++)
            {
                if (_scheduled[i].Due > now) continue;
                var a = _scheduled[i].Action;
                _scheduled.RemoveAt(i--);
                Raise(a);
            }
        }

        private void Schedule(float delay, Action action)
        {
            if (action == null) return;
            _scheduled.Add((_now + delay, action));
            if (DuplicateCallbacks) _scheduled.Add((_now + delay + 0.01f, action));
        }

        private void Raise(Action action)
        {
            if (action == null) return;
            if (!CallbacksFromWorkerThread)
            {
                action();
                return;
            }

            using (var done = new ManualResetEventSlim(false))
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        action();
                    }
                    finally
                    {
                        done.Set();
                    }
                });
                done.Wait(2000);
            }
        }
    }
}
#endif

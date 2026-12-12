using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using Voxelheim.Core;

namespace Voxelheim.Services.Ads.Tests
{
    public class RewardedAdsControllerTests
    {
        private FakeClock _clock;
        private FakePauseTarget _pause;
        private TestRewardedAdBackend _backend;
        private RewardedAdsController _ads;
        private List<RewardedAdResult> _results;

        [SetUp]
        public void SetUp()
        {
            _clock = new FakeClock();
            _pause = new FakePauseTarget();
            _backend = new TestRewardedAdBackend();
            _ads = new RewardedAdsController(_backend, _pause.Guard(), _clock.Get);
            _results = new List<RewardedAdResult>();
        }

        private void Advance(float seconds, float step = 0.05f)
        {
            for (var t = 0f; t < seconds; t += step)
            {
                _clock.Now += step;
                _ads.Tick(step);
            }
        }

        private void StartReady()
        {
            _ads.Start();
            Advance(0.1f);
            Assert.IsTrue(_ads.IsReady, "ad should be loaded");
        }

        [Test]
        public void RewardCallback_GivesRewardedOnce()
        {
            StartReady();
            _ads.Show(RewardedPlacement.BonusGold, _results.Add);
            Advance(2f);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Rewarded }, _results);
        }

        [Test]
        public void CloseWithoutReward_GivesClosed()
        {
            _backend.Outcome = TestAdOutcome.CloseEarly;
            StartReady();
            _ads.Show(RewardedPlacement.BonusGold, _results.Add);
            Advance(2f);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Closed }, _results);
        }

        [Test]
        public void FailToShow_GivesFailed()
        {
            _backend.Outcome = TestAdOutcome.FailToShow;
            StartReady();
            _ads.Show(RewardedPlacement.Revive, _results.Add);
            Advance(1f);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Failed }, _results);
        }

        [Test]
        public void NoFill_IsNeverReady_AndShowIsUnavailable()
        {
            _backend.Outcome = TestAdOutcome.Unavailable;
            _ads.Start();
            Advance(1f);
            Assert.IsFalse(_ads.IsReady);
            _ads.Show(RewardedPlacement.HealthPotion, _results.Add);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Unavailable }, _results);
            Assert.AreEqual(0, _backend.Shows);
        }

        [Test]
        public void DuplicateCallbacks_StillOneResult()
        {
            _backend.DuplicateCallbacks = true;
            _backend.CallbackDelay = 0.3f;
            StartReady();
            _ads.Show(RewardedPlacement.BonusGold, _results.Add);
            Advance(3f);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Rewarded }, _results);
        }

        [Test]
        public void RewardArrivingAfterClose_StillCountsAsRewarded()
        {
            _backend.RewardAfterClose = true;
            _backend.CallbackDelay = 0.2f;
            StartReady();
            _ads.Show(RewardedPlacement.BonusGold, _results.Add);
            Advance(3f);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Rewarded }, _results);
        }

        [Test]
        public void CallbacksFromWorkerThread_AreDeliveredOnTheTickingThread()
        {
            _backend.CallbacksFromWorkerThread = true;
            var mainThread = Thread.CurrentThread.ManagedThreadId;
            var callbackThread = -1;
            StartReady();
            _ads.Show(RewardedPlacement.BonusGold, r =>
            {
                callbackThread = Thread.CurrentThread.ManagedThreadId;
                _results.Add(r);
            });
            Advance(2f);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Rewarded }, _results);
            Assert.AreEqual(mainThread, callbackThread);
        }

        [Test]
        public void GameIsPausedDuringTheAd_AndRestoredAfter()
        {
            _backend.CallbackDelay = 1f;
            StartReady();
            _pause.TimeScale = 0.5f; // something else (slow motion) had changed it
            _ads.Show(RewardedPlacement.BonusGold, _results.Add);
            Assert.AreEqual(0f, _pause.TimeScale);
            Assert.IsTrue(_pause.AudioPaused);
            Assert.IsTrue(_ads.IsShowing);
            Advance(3f);
            Assert.AreEqual(1, _results.Count);
            Assert.AreEqual(0.5f, _pause.TimeScale);
            Assert.IsFalse(_pause.AudioPaused);
        }

        [Test]
        public void DeathScreenPause_IsKeptAfterTheAd()
        {
            StartReady();
            _pause.TimeScale = 0f; // the death screen paused the game
            _ads.Show(RewardedPlacement.Revive, _results.Add);
            Advance(2f);
            Assert.AreEqual(0f, _pause.TimeScale);
            Assert.IsFalse(_pause.AudioPaused);
        }

        [Test]
        public void AppPauseResumeDuringAd_ReappliesThePause()
        {
            _backend.CallbackDelay = 2f;
            StartReady();
            _ads.Show(RewardedPlacement.BonusGold, _results.Add);
            _ads.OnApplicationPause(true);
            _pause.TimeScale = 1f; // the OS/engine resumed the game
            _pause.AudioPaused = false;
            _ads.OnApplicationPause(false);
            Assert.AreEqual(0f, _pause.TimeScale);
            Assert.IsTrue(_pause.AudioPaused);
            Advance(4f);
            Assert.AreEqual(1, _results.Count);
            Assert.AreEqual(1f, _pause.TimeScale);
            Assert.IsFalse(_pause.AudioPaused);
        }

        [Test]
        public void FailedLoads_RetryWithGrowingBackoff_ThenBecomeReady()
        {
            _backend.FailNextLoads = 2;
            _ads.Start();
            Advance(0.1f);
            Assert.IsFalse(_ads.IsReady);
            Assert.AreEqual(1, _backend.Loads);
            Advance(4.5f);
            Assert.AreEqual(1, _backend.Loads, "first retry waits 5 s");
            Advance(1f);
            Assert.AreEqual(2, _backend.Loads);
            Advance(9f);
            Assert.AreEqual(2, _backend.Loads, "second retry waits 10 s");
            Advance(1.5f);
            Assert.AreEqual(3, _backend.Loads);
            Assert.IsTrue(_ads.IsReady);
        }

        [Test]
        public void AfterAShow_NextAdIsLoaded_AndReadyChangedFires()
        {
            var changes = 0;
            _ads.ReadyChanged += () => changes++;
            StartReady();
            Assert.AreEqual(1, changes);
            _ads.Show(RewardedPlacement.BonusGold, _results.Add);
            Assert.IsFalse(_ads.IsReady);
            Advance(2f);
            Assert.IsTrue(_ads.IsReady);
            Assert.GreaterOrEqual(changes, 3);
            Assert.AreEqual(2, _backend.Loads);
        }

        [Test]
        public void ShowWhileShowing_IsRejected()
        {
            _backend.CallbackDelay = 1f;
            StartReady();
            _ads.Show(RewardedPlacement.BonusGold, _results.Add);
            var second = new List<RewardedAdResult>();
            _ads.Show(RewardedPlacement.HealthPotion, second.Add);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Failed }, second);
            Advance(3f);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Rewarded }, _results);
            Assert.AreEqual(1, _backend.Shows);
        }

        [Test]
        public void UnavailableBackend_NeverOffersAds()
        {
            var ads = new RewardedAdsController(new UnavailableAdBackend(), _pause.Guard(), _clock.Get);
            ads.Start();
            for (var i = 0; i < 20; i++)
            {
                _clock.Now += 1f;
                ads.Tick(1f);
            }

            Assert.IsFalse(ads.IsReady);
            ads.Show(RewardedPlacement.Revive, _results.Add);
            CollectionAssert.AreEqual(new[] { RewardedAdResult.Unavailable }, _results);
            Assert.AreEqual(1f, _pause.TimeScale);
        }

        [Test]
        public void Session_LateRewardOutsideGrace_IsClosed()
        {
            var s = new RewardedAdSession { RewardGraceSeconds = 0.5f };
            s.Begin();
            s.OnClosed(10f);
            s.Tick(10.6f, 0.6f);
            s.OnReward(10.7f);
            Assert.AreEqual(RewardedAdResult.Closed, s.Result);
        }

        [Test]
        public void Backoff_DoublesUpToTheCap()
        {
            var b = new AdRetryBackoff(5f, 120f);
            CollectionAssert.AreEqual(new[] { 5f, 10f, 20f, 40f, 80f, 120f, 120f }, new[] { b.NextDelay(), b.NextDelay(), b.NextDelay(), b.NextDelay(), b.NextDelay(), b.NextDelay(), b.NextDelay() });
            b.Reset();
            Assert.AreEqual(5f, b.NextDelay());
        }
    }
}

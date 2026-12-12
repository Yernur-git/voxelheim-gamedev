using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Services.Ads.Tests
{
    public class RewardedOffersTests
    {
        private const string Potion = "item.potion_health";
        private const string Wood = "item.resource_wood";
        private const string Ore = "item.resource_ore";

        private FakeClock _clock;
        private ScriptedAds _ads;
        private FakeInventory _inventory;
        private FakePlayer _player;
        private RewardedOffers _offers;
        private int _saves;

        [SetUp]
        public void SetUp()
        {
            _clock = new FakeClock { Now = 100f };
            _ads = new ScriptedAds();
            _inventory = new FakeInventory();
            _player = new FakePlayer();
            _saves = 0;
            _offers = new RewardedOffers(_ads, _inventory, _player, _clock.Get, new RewardedOfferSettings(), () =>
            {
                _saves++;
                return true;
            });
            _offers.Attach();
        }

        [TearDown]
        public void TearDown()
        {
            _offers.Detach();
            Object.DestroyImmediate(_player.Go);
        }

        private bool? Claim(RewardedPlacement placement, RewardedAdResult result, bool duplicate = false)
        {
            bool? done = null;
            _offers.Claim(placement, ok => done = ok);
            _ads.Finish(result, duplicate);
            return done;
        }

        /// <summary>The death coordinator's penalty: removes some resources after Died.</summary>
        private void DieAndLose(int wood, int ore)
        {
            _player.Kill();
            if (wood > 0) _inventory.TryRemove(Wood, wood);
            if (ore > 0) _inventory.TryRemove(Ore, ore);
        }

        [Test]
        public void BonusGold_OnlyOnRewardCallback()
        {
            Assert.IsTrue(_offers.CanOffer(RewardedPlacement.BonusGold));
            Assert.AreEqual(true, Claim(RewardedPlacement.BonusGold, RewardedAdResult.Rewarded));
            Assert.AreEqual(50, _inventory.Gold);
            Assert.AreEqual(1, _offers.GrantedCount);
        }

        [Test]
        public void Close_Failure_Unavailable_GiveNothing()
        {
            foreach (var r in new[] { RewardedAdResult.Closed, RewardedAdResult.Failed, RewardedAdResult.Unavailable })
            {
                Assert.AreEqual(false, Claim(RewardedPlacement.BonusGold, r), r.ToString());
                Assert.AreEqual(false, Claim(RewardedPlacement.HealthPotion, r), r.ToString());
            }

            Assert.AreEqual(0, _inventory.Gold);
            Assert.AreEqual(0, _inventory.GetCount(Potion));
            Assert.AreEqual(0, _offers.GrantedCount);
            Assert.IsTrue(_offers.CanOffer(RewardedPlacement.BonusGold), "no cooldown without a reward");
        }

        [Test]
        public void DuplicateResult_GrantsOnce()
        {
            Claim(RewardedPlacement.BonusGold, RewardedAdResult.Rewarded, duplicate: true);
            Assert.AreEqual(50, _inventory.Gold);
            Assert.AreEqual(1, _offers.GrantedCount);
        }

        [Test]
        public void BonusGold_HasCooldown()
        {
            Claim(RewardedPlacement.BonusGold, RewardedAdResult.Rewarded);
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.BonusGold));
            Assert.AreEqual(false, Claim(RewardedPlacement.BonusGold, RewardedAdResult.Rewarded), "claim during cooldown is refused");
            Assert.AreEqual(1, _ads.Shows, "no ad is shown during the cooldown");
            _clock.Now += 179f;
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.BonusGold));
            _clock.Now += 2f;
            Assert.IsTrue(_offers.CanOffer(RewardedPlacement.BonusGold));
            Assert.AreEqual(50, _inventory.Gold);
        }

        [Test]
        public void HealthPotion_AddsOne_HasCooldown_AndNeedsRoom()
        {
            Assert.AreEqual(true, Claim(RewardedPlacement.HealthPotion, RewardedAdResult.Rewarded));
            Assert.AreEqual(1, _inventory.GetCount(Potion));
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.HealthPotion));
            _clock.Now += 200f;
            _inventory.Capacity = 1;
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.HealthPotion), "hidden when the potion does not fit");
        }

        [Test]
        public void OffersHidden_WhenNoAdReady_OrShowing()
        {
            _ads.IsReady = false;
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.BonusGold));
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.HealthPotion));
            _player.Kill();
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.Revive));
            _ads.IsReady = true;
            Assert.IsTrue(_offers.CanOffer(RewardedPlacement.Revive));
            _offers.Claim(RewardedPlacement.BonusGold, _ => { });
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.Revive), "hidden while an ad is on screen");
            _ads.Finish(RewardedAdResult.Closed);
            Assert.IsTrue(_offers.CanOffer(RewardedPlacement.Revive));
        }

        [Test]
        public void Revive_NotOfferedWhileAlive()
        {
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.Revive));
            Assert.AreEqual(false, Claim(RewardedPlacement.Revive, RewardedAdResult.Rewarded));
            Assert.AreEqual(0, _player.Respawns);
        }

        [Test]
        public void Revive_AtDeathSpot_RestoresExactlyTheLostResources_Once()
        {
            _inventory.TryAdd(Wood, 10);
            _inventory.TryAdd(Ore, 4);
            _inventory.TryAdd(Potion, 2);
            _player.Go.transform.position = new Vector3(12f, 3f, -7f);
            DieAndLose(3, 1);
            Assert.AreEqual(7, _inventory.GetCount(Wood));
            Assert.IsTrue(_offers.CanOffer(RewardedPlacement.Revive));

            Assert.AreEqual(true, Claim(RewardedPlacement.Revive, RewardedAdResult.Rewarded));
            Assert.AreEqual(1, _player.Respawns);
            Assert.AreEqual(new Vector3(12f, 3f, -7f), _player.LastRespawnPosition);
            Assert.IsTrue(_player.Vitals.IsAlive);
            Assert.AreEqual(10, _inventory.GetCount(Wood));
            Assert.AreEqual(4, _inventory.GetCount(Ore));
            Assert.AreEqual(2, _inventory.GetCount(Potion));
            Assert.AreEqual(1, _saves);

            // Same death again (duplicate event) and a second claim: nothing more.
            _player.RaiseDiedAgain();
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.Revive));
            Assert.AreEqual(false, Claim(RewardedPlacement.Revive, RewardedAdResult.Rewarded));
            Assert.AreEqual(10, _inventory.GetCount(Wood));
            Assert.AreEqual(1, _player.Respawns);
        }

        [Test]
        public void Revive_ClosedEarly_KeepsTheOffer_ForThisDeath()
        {
            _inventory.TryAdd(Wood, 10);
            DieAndLose(3, 0);
            Assert.AreEqual(false, Claim(RewardedPlacement.Revive, RewardedAdResult.Closed));
            Assert.AreEqual(0, _player.Respawns);
            Assert.AreEqual(7, _inventory.GetCount(Wood));
            Assert.IsTrue(_offers.CanOffer(RewardedPlacement.Revive));
            Assert.AreEqual(true, Claim(RewardedPlacement.Revive, RewardedAdResult.Rewarded));
            Assert.AreEqual(10, _inventory.GetCount(Wood));
        }

        [Test]
        public void Revive_OfferEnds_WhenRespawnedByRetry()
        {
            _inventory.TryAdd(Wood, 10);
            DieAndLose(3, 0);
            _player.Respawn(Vector3.zero, Quaternion.identity); // the death screen's Retry
            Assert.IsFalse(_offers.CanOffer(RewardedPlacement.Revive));
            Assert.AreEqual(false, Claim(RewardedPlacement.Revive, RewardedAdResult.Rewarded));
            Assert.AreEqual(7, _inventory.GetCount(Wood));
        }

        [Test]
        public void Revive_SecondDeath_RestoresOnlyThatDeathsLosses()
        {
            _inventory.TryAdd(Wood, 10);
            DieAndLose(3, 0);
            Claim(RewardedPlacement.Revive, RewardedAdResult.Rewarded);
            Assert.AreEqual(10, _inventory.GetCount(Wood));

            _inventory.TryRemove(Wood, 4); // spent while alive (crafting, selling): not a death loss
            DieAndLose(2, 0);
            Assert.AreEqual(4, _inventory.GetCount(Wood));
            Assert.IsTrue(_offers.CanOffer(RewardedPlacement.Revive), "a new death gets a new offer");
            Claim(RewardedPlacement.Revive, RewardedAdResult.Rewarded);
            Assert.AreEqual(6, _inventory.GetCount(Wood));
            Assert.AreEqual(2, _player.Respawns);
        }

        [Test]
        public void Revive_ResultAfterGameReset_GrantsNothing()
        {
            _inventory.TryAdd(Wood, 10);
            DieAndLose(3, 0);
            bool? done = null;
            _offers.Claim(RewardedPlacement.Revive, ok => done = ok);
            _offers.OnGameReset(); // a save was loaded while the ad was open
            _ads.Finish(RewardedAdResult.Rewarded);
            Assert.AreEqual(false, done);
            Assert.AreEqual(0, _player.Respawns);
        }

        [Test]
        public void RewardTextKeys_AreDefined()
        {
            Assert.AreEqual(RewardedOfferKeys.Revive, _offers.RewardTextKey(RewardedPlacement.Revive));
            Assert.AreEqual(RewardedOfferKeys.BonusGold, _offers.RewardTextKey(RewardedPlacement.BonusGold));
            Assert.AreEqual(RewardedOfferKeys.HealthPotion, _offers.RewardTextKey(RewardedPlacement.HealthPotion));
        }

        [Test]
        public void Changed_FiresOnDeath_AndOnReadyChange()
        {
            var changes = 0;
            _offers.Changed += () => changes++;
            _player.Kill();
            Assert.GreaterOrEqual(changes, 1);
            var before = changes;
            _ads.IsReady = false;
            Assert.Greater(changes, before);
        }
    }
}

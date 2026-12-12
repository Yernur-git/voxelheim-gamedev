using System;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Persistence;

namespace Voxelheim.Services.Ads
{
    /// <summary>
    /// Scene adapter of <see cref="RewardedOffers"/> (the <see cref="IRewardedOffers"/> the UI shows on the death screen
    /// and at the vendor). Wired by GameSceneBuilder in Game.unity: the ad provider, the player, the inventory and the
    /// save coordinator (a revive is saved; a load or a new game drops a pending revive offer).
    /// UI usage: find it in the scene (it implements IRewardedOffers), show a button while <see cref="CanOffer"/> is
    /// true, refresh on <see cref="Changed"/>, call <see cref="Claim"/>; after a successful Revive the player is alive
    /// at the death spot, so close the death screen.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RewardedOffersService : MonoBehaviour, IRewardedOffers
    {
        [SerializeField, Tooltip("UI & Services: RewardedAdsBehaviour.")]
        private InterfaceRef<IRewardedAds> ads;
        [SerializeField, Tooltip("Player & Combat: PlayerVitals (death, revive).")]
        private InterfaceRef<IPlayerCharacter> player;
        [SerializeField, Tooltip("UI & Services: InventoryComponent (gold, potion, restored resources).")]
        private InterfaceRef<IInventory> inventory;
        [SerializeField] private SaveCoordinatorBehaviour saveCoordinator;
        [SerializeField] private RewardedOfferSettings settings = new RewardedOfferSettings();

        private RewardedOffers _offers;
        private float _lastPoll;
        private bool _subscribed;

        public RewardedOffers Offers
        {
            get
            {
                EnsureOffers();
                return _offers;
            }
        }

        public event Action Changed
        {
            add => Offers.Changed += value;
            remove => Offers.Changed -= value;
        }

        public bool CanOffer(RewardedPlacement placement) => Offers.CanOffer(placement);

        public string RewardTextKey(RewardedPlacement placement) => Offers.RewardTextKey(placement);

        public void Claim(RewardedPlacement placement, Action<bool> onDone) => Offers.Claim(placement, onDone);

        private void OnEnable()
        {
            EnsureOffers();
            _offers.Attach();
            if (!_subscribed && saveCoordinator != null)
            {
                saveCoordinator.GameLoaded += OnGameLoaded;
                saveCoordinator.NewGameStarted += OnNewGame;
                _subscribed = true;
            }

            _lastPoll = Time.realtimeSinceStartup;
        }

        private void OnDisable()
        {
            _offers?.Detach();
            if (_subscribed && saveCoordinator != null)
            {
                saveCoordinator.GameLoaded -= OnGameLoaded;
                saveCoordinator.NewGameStarted -= OnNewGame;
            }

            _subscribed = false;
        }

        private void Update()
        {
            var now = Time.realtimeSinceStartup;
            if (now - _lastPoll < 0.5f) return;
            _offers.Poll(_lastPoll, now);
            _lastPoll = now;
        }

        private void OnGameLoaded(SaveLoadResult _) => _offers.OnGameReset();

        private void OnNewGame() => _offers.OnGameReset();

        private void EnsureOffers()
        {
            if (_offers != null) return;
            var adProvider = ads.Value ?? GetComponent<IRewardedAds>();
            _offers = new RewardedOffers(adProvider, inventory.Value, player.Value, () => Time.realtimeSinceStartup, settings,
                saveCoordinator != null ? (Func<bool>)saveCoordinator.SaveGame : null);
        }
    }
}

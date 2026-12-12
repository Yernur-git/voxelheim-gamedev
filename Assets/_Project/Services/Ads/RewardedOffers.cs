using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Services.Ads
{
    /// <summary>Reward sizes and cooldowns (seconds of real time).</summary>
    [Serializable]
    public sealed class RewardedOfferSettings
    {
        public int bonusGold = 50;
        public float bonusGoldCooldown = 180f;
        public string healthPotionItemId = "item.potion_health";
        public float healthPotionCooldown = 180f;
    }

    /// <summary>Localization keys of the offer buttons (texts live in the UI table, see the services report).</summary>
    public static class RewardedOfferKeys
    {
        public const string Revive = "ui.ads.revive";
        public const string BonusGold = "ui.ads.bonus_gold";
        public const string HealthPotion = "ui.ads.health_potion";
    }

    /// <summary>
    /// Plain C# rules of the voluntary rewarded offers (<see cref="IRewardedOffers"/>):
    /// <list type="bullet">
    /// <item>Revive — after a death, once per death: revive at the death spot (<see cref="IPlayerCharacter.Respawn"/>,
    /// full HP/MP like the normal respawn) and give back exactly the resources the death penalty removed (the inventory
    /// counts of the living player before the death minus the counts after the penalty).</item>
    /// <item>BonusGold — +50 gold, then a cooldown. HealthPotion — +1 health potion (only offered when it fits), then a
    /// cooldown.</item>
    /// </list>
    /// A reward is granted only for <see cref="RewardedAdResult.Rewarded"/> (the SDK reward callback), at most once per
    /// watched ad, never on close/failure/unavailable. Offers are hidden while no ad is ready, while one is showing or
    /// being claimed. Nothing here is needed to finish the game.
    /// </summary>
    public sealed class RewardedOffers : IRewardedOffers
    {
        private readonly IRewardedAds _ads;
        private readonly IInventory _inventory;
        private readonly IPlayerCharacter _player;
        private readonly Func<float> _clock;
        private readonly Func<bool> _save;
        private readonly RewardedOfferSettings _settings;
        private readonly Dictionary<string, int> _aliveCounts = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _countsAtDeath = new Dictionary<string, int>();
        private readonly List<ItemStack> _lastRestored = new List<ItemStack>();

        private bool _attached;
        private bool _claiming;
        private bool _deathPending;
        private bool _reviveUsed;
        private int _deathSerial;
        private Vector3 _deathPosition;
        private Quaternion _deathRotation = Quaternion.identity;
        private float _goldReadyAt = float.NegativeInfinity;
        private float _potionReadyAt = float.NegativeInfinity;

        public RewardedOffers(IRewardedAds ads, IInventory inventory, IPlayerCharacter player, Func<float> clock,
            RewardedOfferSettings settings = null, Func<bool> save = null)
        {
            _ads = ads;
            _inventory = inventory;
            _player = player;
            _clock = clock;
            _settings = settings ?? new RewardedOfferSettings();
            _save = save;
        }

        public event Action Changed;

        /// <summary>Rewards actually granted (tests, diagnostics).</summary>
        public int GrantedCount { get; private set; }

        public bool IsDeathPending => _deathPending;

        /// <summary>What the latest revive gave back.</summary>
        public IReadOnlyList<ItemStack> LastRestored => _lastRestored;

        public float GoldReadyAt => _goldReadyAt;
        public float PotionReadyAt => _potionReadyAt;

        public void Attach()
        {
            if (_attached) return;
            _attached = true;
            if (_ads != null) _ads.ReadyChanged += RaiseChanged;
            if (_player != null)
            {
                _player.Died += OnPlayerDied;
                _player.VitalsChanged += OnVitalsChanged;
            }

            if (_inventory != null) _inventory.InventoryChanged += OnInventoryChanged;
            SnapshotIfAlive();
        }

        public void Detach()
        {
            if (!_attached) return;
            _attached = false;
            if (_ads != null) _ads.ReadyChanged -= RaiseChanged;
            if (_player != null)
            {
                _player.Died -= OnPlayerDied;
                _player.VitalsChanged -= OnVitalsChanged;
            }

            if (_inventory != null) _inventory.InventoryChanged -= OnInventoryChanged;
        }

        public bool CanOffer(RewardedPlacement placement)
        {
            if (_ads == null || !_ads.IsReady || _ads.IsShowing || _claiming) return false;
            var now = _clock();
            switch (placement)
            {
                case RewardedPlacement.Revive:
                    return _deathPending && !_reviveUsed && _player != null && !_player.Vitals.IsAlive;
                case RewardedPlacement.BonusGold:
                    return _inventory != null && now >= _goldReadyAt;
                case RewardedPlacement.HealthPotion:
                    return _inventory != null && now >= _potionReadyAt && _inventory.CanAdd(_settings.healthPotionItemId, 1);
                default:
                    return false;
            }
        }

        public string RewardTextKey(RewardedPlacement placement)
        {
            switch (placement)
            {
                case RewardedPlacement.Revive: return RewardedOfferKeys.Revive;
                case RewardedPlacement.BonusGold: return RewardedOfferKeys.BonusGold;
                case RewardedPlacement.HealthPotion: return RewardedOfferKeys.HealthPotion;
                default: return null;
            }
        }

        public void Claim(RewardedPlacement placement, Action<bool> onDone)
        {
            if (!CanOffer(placement))
            {
                onDone?.Invoke(false);
                return;
            }

            _claiming = true;
            var serial = _deathSerial;
            RaiseChanged();
            var answered = false;
            _ads.Show(placement, result =>
            {
                if (answered) return; // a provider that reports twice still grants once
                answered = true;
                _claiming = false;
                var granted = result == RewardedAdResult.Rewarded && Grant(placement, serial);
                RaiseChanged();
                onDone?.Invoke(granted);
            });
        }

        /// <summary>A save was loaded or a new game started: a death on screen belongs to the old state.</summary>
        public void OnGameReset()
        {
            _deathPending = false;
            _reviveUsed = false;
            _deathSerial++;
            SnapshotIfAlive();
            RaiseChanged();
        }

        /// <summary>Raises <see cref="Changed"/> when a cooldown has just ended (call a few times per second).</summary>
        public void Poll(float previousNow, float now)
        {
            if ((previousNow < _goldReadyAt && now >= _goldReadyAt) || (previousNow < _potionReadyAt && now >= _potionReadyAt)) RaiseChanged();
        }

        private bool Grant(RewardedPlacement placement, int serial)
        {
            switch (placement)
            {
                case RewardedPlacement.Revive:
                    return GrantRevive(serial);
                case RewardedPlacement.BonusGold:
                    _inventory.AddGold(_settings.bonusGold);
                    _goldReadyAt = _clock() + _settings.bonusGoldCooldown;
                    GrantedCount++;
                    return true;
                case RewardedPlacement.HealthPotion:
                    if (_inventory.TryAdd(_settings.healthPotionItemId, 1) != InventoryResult.Success) return false;
                    _potionReadyAt = _clock() + _settings.healthPotionCooldown;
                    GrantedCount++;
                    return true;
                default:
                    return false;
            }
        }

        private bool GrantRevive(int serial)
        {
            if (!_deathPending || _reviveUsed || serial != _deathSerial || _player == null || _player.Vitals.IsAlive) return false;
            _reviveUsed = true;

            // What the death took: living counts before the death minus the counts now (only losses, never gains).
            _lastRestored.Clear();
            foreach (var pair in _countsAtDeath)
            {
                var lost = pair.Value - (_inventory != null ? _inventory.GetCount(pair.Key) : pair.Value);
                if (lost > 0) _lastRestored.Add(new ItemStack(pair.Key, lost));
            }

            _player.Respawn(_deathPosition, _deathRotation);
            for (var i = 0; i < _lastRestored.Count; i++)
            {
                var r = _inventory.TryAdd(_lastRestored[i].ItemId, _lastRestored[i].Quantity);
                if (r != InventoryResult.Success) Debug.LogWarning($"RewardedOffers: could not give back {_lastRestored[i].Quantity} x {_lastRestored[i].ItemId}: {r}");
            }

            _deathPending = false;
            GrantedCount++;
            if (_save != null && !_save()) Debug.LogWarning("RewardedOffers: the game could not be saved after the revive.");
            return true;
        }

        private void OnPlayerDied()
        {
            if (_deathPending) return; // the same death reported twice
            _deathPending = true;
            _reviveUsed = false;
            _deathSerial++;
            var root = _player.Root;
            _deathPosition = root != null ? root.position : Vector3.zero;
            _deathRotation = root != null ? root.rotation : Quaternion.identity;
            _countsAtDeath.Clear();
            foreach (var pair in _aliveCounts) _countsAtDeath[pair.Key] = pair.Value;
            RaiseChanged();
        }

        private void OnVitalsChanged(VitalsSnapshot vitals)
        {
            if (!vitals.IsAlive) return;
            if (_deathPending)
            {
                // Respawned some other way (Retry at the village/checkpoint, load): the revive offer is gone.
                _deathPending = false;
                RaiseChanged();
            }

            SnapshotIfAlive();
        }

        private void OnInventoryChanged() => SnapshotIfAlive();

        /// <summary>Remembers the counts of a living player; changes while dead (the death penalty) are not recorded.</summary>
        private void SnapshotIfAlive()
        {
            if (_inventory == null) return;
            if (_player != null && !_player.Vitals.IsAlive) return;
            _aliveCounts.Clear();
            var items = _inventory.Items;
            for (var i = 0; i < items.Count; i++)
            {
                var s = items[i];
                if (string.IsNullOrEmpty(s.ItemId) || s.Quantity <= 0) continue;
                _aliveCounts.TryGetValue(s.ItemId, out var c);
                _aliveCounts[s.ItemId] = c + s.Quantity;
            }
        }

        private void RaiseChanged() => Changed?.Invoke();
    }
}

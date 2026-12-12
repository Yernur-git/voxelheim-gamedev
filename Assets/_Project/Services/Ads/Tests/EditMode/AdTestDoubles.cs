using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Services.Ads.Tests
{
    /// <summary>Manual clock for the controller and offers.</summary>
    public sealed class FakeClock
    {
        public float Now;
        public float Get() => Now;
    }

    /// <summary>Records pause state like Time.timeScale / AudioListener.pause.</summary>
    public sealed class FakePauseTarget
    {
        public float TimeScale = 1f;
        public bool AudioPaused;

        public AdPauseGuard Guard() => new AdPauseGuard(() => TimeScale, v => TimeScale = v, () => AudioPaused, v => AudioPaused = v);
    }

    /// <summary>Minimal inventory: items by id, gold, a capacity per id.</summary>
    public sealed class FakeInventory : IInventory
    {
        private readonly Dictionary<string, int> _items = new Dictionary<string, int>();
        public int Capacity = 99;
        public int Gold { get; private set; }

        public IReadOnlyList<ItemStack> Items => _items.Where(p => p.Value > 0).Select(p => new ItemStack(p.Key, p.Value)).ToList();
        public int GetCount(string itemId) => _items.TryGetValue(itemId, out var c) ? c : 0;
        public bool CanAdd(string itemId, int quantity) => GetCount(itemId) + quantity <= Capacity;

        public InventoryResult TryAdd(string itemId, int quantity)
        {
            if (!CanAdd(itemId, quantity)) return InventoryResult.InventoryFull;
            _items[itemId] = GetCount(itemId) + quantity;
            InventoryChanged?.Invoke();
            return InventoryResult.Success;
        }

        public InventoryResult TryRemove(string itemId, int quantity)
        {
            if (GetCount(itemId) < quantity) return InventoryResult.NotEnoughItems;
            _items[itemId] = GetCount(itemId) - quantity;
            InventoryChanged?.Invoke();
            return InventoryResult.Success;
        }

        public void AddGold(int amount)
        {
            Gold += amount;
            InventoryChanged?.Invoke();
        }

        public string EquippedWeaponId => null;
        public bool TryGetEquippedWeapon(out WeaponInfo weapon)
        {
            weapon = default;
            return false;
        }

        public InventoryResult TryEquipWeapon(string itemId) => InventoryResult.NotEquippable;
        public InventoryResult TryConsume(string itemId, out ConsumableEffect effect)
        {
            effect = default;
            return InventoryResult.NotConsumable;
        }

        public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect)
        {
            effect = default;
            return false;
        }

        public InventoryResult TryBuy(string itemId, int quantity) => InventoryResult.NotEnoughGold;
        public InventoryResult TrySell(string itemId, int quantity) => InventoryResult.NotSellable;
        public event Action InventoryChanged;
        public event Action EquipmentChanged { add { } remove { } }
    }

    /// <summary>Player with a transform; Kill raises VitalsChanged(dead) then Died; Respawn restores full health.</summary>
    public sealed class FakePlayer : IPlayerCharacter
    {
        public readonly GameObject Go = new GameObject("FakePlayer");
        public VitalsSnapshot Current = new VitalsSnapshot(100, 100, 50, 50);
        public int Respawns;
        public Vector3 LastRespawnPosition;

        public Transform Root => Go.transform;
        public VitalsSnapshot Vitals => Current;
        public event Action<VitalsSnapshot> VitalsChanged;
        public event Action Died;

        public void Kill()
        {
            Current = new VitalsSnapshot(0, 100, 0, 50);
            VitalsChanged?.Invoke(Current);
            Died?.Invoke();
        }

        public void RaiseDiedAgain() => Died?.Invoke();

        public void Respawn(Vector3 position, Quaternion rotation)
        {
            Respawns++;
            LastRespawnPosition = position;
            Go.transform.SetPositionAndRotation(position, rotation);
            Current = new VitalsSnapshot(100, 100, 50, 50);
            VitalsChanged?.Invoke(Current);
        }

        public void Teleport(Vector3 position, Quaternion rotation) => Go.transform.SetPositionAndRotation(position, rotation);
    }

    /// <summary>IRewardedAds whose result the test decides (to test the offers in isolation).</summary>
    public sealed class ScriptedAds : IRewardedAds
    {
        private bool _ready = true;
        public Action<RewardedAdResult> Pending;
        public int Shows;

        public bool IsReady
        {
            get => _ready && Pending == null;
            set
            {
                _ready = value;
                ReadyChanged?.Invoke();
            }
        }

        public bool IsShowing => Pending != null;
        public event Action ReadyChanged;

        public void Show(RewardedPlacement placement, Action<RewardedAdResult> onResult)
        {
            Shows++;
            Pending = onResult;
        }

        /// <summary>Delivers the result (twice when duplicate is set, like a buggy provider).</summary>
        public void Finish(RewardedAdResult result, bool duplicate = false)
        {
            var cb = Pending;
            Pending = null;
            cb?.Invoke(result);
            if (duplicate) cb?.Invoke(result);
        }
    }
}

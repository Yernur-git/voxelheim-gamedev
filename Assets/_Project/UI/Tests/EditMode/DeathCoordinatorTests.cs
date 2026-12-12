using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Object = UnityEngine.Object;

namespace Voxelheim.UI.Tests
{
    /// <summary>The death flow (SHARED_CONTRACTS rule 6, GDD: 30 % of resources, round down, once per death).</summary>
    public class DeathCoordinatorTests
    {
        private FakePlayer _player;
        private FakeInventory _inventory;
        private FakeWorld _world;
        private DeathCoordinator _death;
        private readonly List<string> _log = new List<string>();

        private static readonly HashSet<string> ResourceIds = new HashSet<string> { "item.wood", "item.stone", "item.iron_ore" };

        [SetUp]
        public void SetUp()
        {
            _log.Clear();
            _player = new FakePlayer(_log);
            _inventory = new FakeInventory(_log);
            _world = new FakeWorld { RespawnPosition = new Vector3(5f, 0f, -3f) };
            _death = new DeathCoordinator(_player, _inventory, _world, ResourceIds.Contains, () =>
            {
                _log.Add("save");
                return true;
            });
            _death.DeathHandled += losses => _log.Add("screen:" + string.Join(",", losses.Select(l => l.ItemId + "-" + l.Quantity)));
            _death.Respawned += () => _log.Add("hide");
            _death.Attach();
        }

        [TearDown]
        public void TearDown()
        {
            _death.Detach();
            _player.Dispose();
        }

        [Test]
        public void Penalty_is_30_percent_rounded_down_per_resource()
        {
            Assert.AreEqual(0, DeathPenalty.LossFor(0));
            Assert.AreEqual(0, DeathPenalty.LossFor(3));
            Assert.AreEqual(1, DeathPenalty.LossFor(4));
            Assert.AreEqual(3, DeathPenalty.LossFor(10));
            Assert.AreEqual(7, DeathPenalty.LossFor(24));
            Assert.AreEqual(29, DeathPenalty.LossFor(99));

            var items = new[]
            {
                new ItemStack("item.wood", 20), new ItemStack("item.sword", 1), new ItemStack("item.wood", 5),
                new ItemStack("item.potion_health", 10), new ItemStack("item.stone", 3), new ItemStack("item.iron_ore", 7),
            };
            var losses = DeathPenalty.Compute(items, ResourceIds.Contains);
            CollectionAssert.AreEqual(new[] { "item.wood:7", "item.iron_ore:2" }, losses.Select(l => l.ItemId + ":" + l.Quantity),
                "wood 25 -> 7 (stacks added up), stone 3 -> 0 (no entry), ore 7 -> 2; weapons and potions never");
        }

        [Test]
        public void Died_applies_the_penalty_once_shows_the_losses_then_saves()
        {
            _inventory.Set("item.wood", 10);
            _inventory.Set("item.stone", 24);
            _inventory.Set("item.potion_health", 5);
            _inventory.Set("item.axe", 1);
            _inventory.EquippedWeaponId = "item.sword";

            _player.Kill();

            Assert.IsTrue(_death.IsAwaitingRetry);
            Assert.AreEqual(7, _inventory.GetCount("item.wood"));
            Assert.AreEqual(17, _inventory.GetCount("item.stone"));
            Assert.AreEqual(5, _inventory.GetCount("item.potion_health"), "potions are not resources");
            Assert.AreEqual(1, _inventory.GetCount("item.axe"), "weapons are not resources");
            Assert.AreEqual("item.sword", _inventory.EquippedWeaponId, "equipment untouched");
            CollectionAssert.AreEqual(new[]
            {
                "TryRemove item.wood 3", "TryRemove item.stone 7", "screen:item.wood-3,item.stone-7", "save",
            }, _log, "penalty -> death screen -> save");
            Assert.AreEqual(0, _player.RespawnCalls, "no respawn before Retry");
        }

        [Test]
        public void Repeated_died_and_double_retry_never_double_the_penalty()
        {
            _inventory.Set("item.wood", 10);
            _player.Kill();
            _player.RaiseDiedAgain();
            _death.OnPlayerDied();
            Assert.AreEqual(7, _inventory.GetCount("item.wood"));
            Assert.AreEqual(1, _death.DeathsHandled);
            Assert.AreEqual(1, _log.Count(l => l == "save"));

            Assert.IsTrue(_death.Retry());
            Assert.IsFalse(_death.Retry(), "second Retry does nothing");
            Assert.AreEqual(1, _player.RespawnCalls);
            Assert.AreEqual(7, _inventory.GetCount("item.wood"));

            // The next life is a new death: the penalty applies again, once.
            _player.Kill();
            Assert.AreEqual(5, _inventory.GetCount("item.wood"), "7 -> floor(2.1) = 2 lost");
            Assert.AreEqual(2, _death.DeathsHandled);
        }

        [Test]
        public void Retry_respawns_at_the_world_respawn_point_with_full_vitals()
        {
            _player.Kill();
            Assert.IsFalse(_player.Vitals.IsAlive);
            Assert.IsTrue(_death.Retry());
            Assert.AreEqual(1, _world.RespawnQueries);
            Assert.AreEqual(new Vector3(5f, 0f, -3f), _player.Root.position);
            Assert.AreEqual(100f, _player.Vitals.Health);
            Assert.AreEqual(50f, _player.Vitals.Mana);
            Assert.IsFalse(_death.IsAwaitingRetry);
            Assert.AreEqual("hide", _log.Last());
        }

        [Test]
        public void No_resources_means_an_empty_loss_list()
        {
            _inventory.Set("item.potion_health", 2);
            _player.Kill();
            CollectionAssert.IsEmpty(_death.LastLosses);
            CollectionAssert.AreEqual(new[] { "screen:", "save" }, _log);
        }

        [Test]
        public void Rewarded_revive_ends_the_death_without_a_second_penalty_or_a_respawn()
        {
            _inventory.Set("item.wood", 10);
            _player.Kill();
            Assert.AreEqual(7, _inventory.GetCount("item.wood"));

            // The offer service revived the player in place before reporting the reward.
            _player.Respawn(_player.Root.position, Quaternion.identity);
            var respawns = _player.RespawnCalls;
            Assert.IsTrue(_death.Revived());
            Assert.IsFalse(_death.IsAwaitingRetry);
            Assert.AreEqual(respawns, _player.RespawnCalls, "a living player is not moved to the respawn point");
            Assert.AreEqual(0, _world.RespawnQueries);
            Assert.AreEqual("hide", _log.Last());
            Assert.AreEqual(7, _inventory.GetCount("item.wood"), "the penalty is not applied again");
            Assert.IsFalse(_death.Revived(), "nothing left to revive");
            Assert.IsFalse(_death.Retry(), "nothing left to retry");

            _player.Kill();
            Assert.IsTrue(_death.IsAwaitingRetry, "the next death is handled normally");
            Assert.AreEqual(5, _inventory.GetCount("item.wood"));
        }

        [Test]
        public void Rewarded_revive_of_a_player_still_dead_respawns_at_the_respawn_point()
        {
            _player.Kill();
            Assert.IsTrue(_death.Revived());
            Assert.AreEqual(1, _player.RespawnCalls);
            Assert.AreEqual(new Vector3(5f, 0f, -3f), _player.Root.position);
            Assert.IsTrue(_player.Vitals.IsAlive);
        }

        [Test]
        public void Player_coming_back_to_life_on_the_death_screen_ends_the_death()
        {
            _inventory.Set("item.wood", 10);
            _player.Kill();
            var position = _player.Root.position;
            _player.ReviveInPlace();
            Assert.IsFalse(_death.IsAwaitingRetry, "the revive closes the pending death by itself");
            Assert.AreEqual("hide", _log.Last(), "the death screen is closed");
            Assert.AreEqual(0, _player.RespawnCalls, "no second respawn at the checkpoint");
            Assert.AreEqual(position, _player.Root.position);
            Assert.AreEqual(0, _world.RespawnQueries);
            Assert.AreEqual(7, _inventory.GetCount("item.wood"));
            Assert.IsFalse(_death.Revived(), "the reward callback afterwards changes nothing");
            Assert.IsFalse(_death.Retry());
        }

        [Test]
        public void Retry_does_not_count_as_a_revive()
        {
            _player.RaiseVitalsOnRespawn = true;
            _player.Kill();
            Assert.IsTrue(_death.Retry());
            Assert.AreEqual(1, _log.Count(l => l == "hide"), "Respawned is raised once");
            Assert.AreEqual(1, _player.RespawnCalls);
            Assert.AreEqual(new Vector3(5f, 0f, -3f), _player.Root.position, "Retry still goes to the respawn point");
        }

        [Test]
        public void Revive_without_a_pending_death_does_nothing()
        {
            Assert.IsFalse(_death.Revived());
            Assert.AreEqual(0, _player.RespawnCalls);
            CollectionAssert.IsEmpty(_log);
        }

        [Test]
        public void Load_drops_a_pending_death_and_respawns_a_player_still_dead()
        {
            _inventory.Set("item.wood", 10);
            _player.Kill();
            _death.OnGameLoaded();
            Assert.IsFalse(_death.IsAwaitingRetry);
            Assert.AreEqual(1, _player.RespawnCalls, "the player was still dead: respawned at the respawn point");
            Assert.AreEqual(new Vector3(5f, 0f, -3f), _player.Root.position);
            Assert.IsFalse(_death.Retry(), "nothing left to retry");

            _death.OnGameLoaded();
            Assert.AreEqual(1, _player.RespawnCalls, "a living player is not respawned by a load");
            Assert.AreEqual(7, _inventory.GetCount("item.wood"), "a load never applies the penalty");
        }

        // ---- fakes ----------------------------------------------------------------------------

        private sealed class FakePlayer : IPlayerCharacter, IDisposable
        {
            private readonly List<string> _log;
            private readonly GameObject _go = new GameObject("FakePlayer");
            private float _health = 60f;
            private float _mana = 20f;

            public FakePlayer(List<string> log) => _log = log;

            public int RespawnCalls { get; private set; }
            public Transform Root => _go.transform;
            public VitalsSnapshot Vitals => new VitalsSnapshot(_health, 100f, _mana, 50f);
            public event Action<VitalsSnapshot> VitalsChanged;
            public event Action Died;

            public void Kill()
            {
                _health = 0f;
                VitalsChanged?.Invoke(Vitals);
                Died?.Invoke();
            }

            public void RaiseDiedAgain() => Died?.Invoke();

            /// <summary>What the rewarded revive does: back to life at the death spot (no Respawned from the coordinator yet).</summary>
            public void ReviveInPlace()
            {
                _health = 100f;
                VitalsChanged?.Invoke(Vitals);
            }

            public void Respawn(Vector3 position, Quaternion rotation)
            {
                RespawnCalls++;
                _go.transform.SetPositionAndRotation(position, rotation);
                _health = 100f;
                _mana = 50f;
                _log.Add("respawn");
                if (RaiseVitalsOnRespawn) VitalsChanged?.Invoke(Vitals);
            }

            /// <summary>Like PlayerVitals: Respawn also reports the new vitals.</summary>
            public bool RaiseVitalsOnRespawn { get; set; }

            public void Teleport(Vector3 position, Quaternion rotation)
            {
                if (_health > 0f) _go.transform.SetPositionAndRotation(position, rotation);
            }

            public void Dispose() => Object.DestroyImmediate(_go);
        }

        private sealed class FakeWorld : IWorldProgress
        {
            public Vector3 RespawnPosition;
            public int RespawnQueries;
            public string FactionId => null;
            public ObjectiveInfo CurrentObjective => default;
            public string CurrentFloorId => null;
            public bool IsGameCompleted => false;
            public event Action<string> FactionChanged { add { } remove { } }
            public event Action<ObjectiveInfo> ObjectiveChanged { add { } remove { } }
            public event Action<string> QuestCompleted { add { } remove { } }
            public event Action<string> FloorCleared { add { } remove { } }
            public event Action GameCompleted { add { } remove { } }
            public event Action<ItemStack> ResourceCollected { add { } remove { } }

            public bool TryGetRespawnPoint(out Vector3 position, out Quaternion rotation)
            {
                RespawnQueries++;
                position = RespawnPosition;
                rotation = Quaternion.identity;
                return true;
            }
        }

        private sealed class FakeInventory : IInventory
        {
            private readonly List<string> _log;
            private readonly List<string> _order = new List<string>();
            private readonly Dictionary<string, int> _counts = new Dictionary<string, int>();

            public FakeInventory(List<string> log) => _log = log;

            public void Set(string itemId, int quantity)
            {
                if (!_counts.ContainsKey(itemId)) _order.Add(itemId);
                _counts[itemId] = quantity;
            }

            public int Gold => 0;
            public IReadOnlyList<ItemStack> Items => _order.Where(id => _counts[id] > 0).Select(id => new ItemStack(id, _counts[id])).ToList();
            public int GetCount(string itemId) => itemId != null && _counts.TryGetValue(itemId, out var n) ? n : 0;
            public bool CanAdd(string itemId, int quantity) => true;
            public InventoryResult TryAdd(string itemId, int quantity) => InventoryResult.InvalidItem;

            public InventoryResult TryRemove(string itemId, int quantity)
            {
                _log.Add($"TryRemove {itemId} {quantity}");
                if (quantity <= 0) return InventoryResult.InvalidQuantity;
                if (GetCount(itemId) < quantity) return InventoryResult.NotEnoughItems;
                _counts[itemId] -= quantity;
                return InventoryResult.Success;
            }

            public void AddGold(int amount) { }
            public string EquippedWeaponId { get; set; }
            public bool TryGetEquippedWeapon(out WeaponInfo weapon) { weapon = default; return false; }
            public InventoryResult TryEquipWeapon(string itemId) => InventoryResult.NotEquippable;
            public InventoryResult TryConsume(string itemId, out ConsumableEffect effect) { effect = default; return InventoryResult.NotConsumable; }
            public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect) { effect = default; return false; }
            public InventoryResult TryBuy(string itemId, int quantity) => InventoryResult.NotEnoughGold;
            public InventoryResult TrySell(string itemId, int quantity) => InventoryResult.NotSellable;
            public event Action InventoryChanged { add { } remove { } }
            public event Action EquipmentChanged { add { } remove { } }
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.UI.Testing;

namespace Voxelheim.UI.Tests
{
    /// <summary>The UI stubs follow the Core contracts they stand in for (they are the other systems in UI tests).</summary>
    public class StubContractTests
    {
        private readonly List<Object> _objects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _objects) Object.DestroyImmediate(o);
            _objects.Clear();
        }

        private T New<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name);
            _objects.Add(go);
            return go.AddComponent<T>();
        }

        [Test]
        public void Teleport_moves_without_changing_vitals_and_is_ignored_while_dead()
        {
            var player = New<StubPlayerCharacter>();
            player.SetVitals(40f, 20f);
            var events = 0;
            player.VitalsChanged += _ => events++;

            player.Teleport(new Vector3(3f, 1f, -2f), Quaternion.Euler(0f, 90f, 0f));
            Assert.AreEqual(new Vector3(3f, 1f, -2f), player.Root.position);
            Assert.AreEqual(40f, player.Vitals.Health);
            Assert.AreEqual(20f, player.Vitals.Mana);
            Assert.AreEqual(0, events, "Teleport raises no VitalsChanged");

            player.SetVitals(0f, 20f);
            events = 0;
            player.Teleport(Vector3.zero, Quaternion.identity);
            Assert.AreEqual(new Vector3(3f, 1f, -2f), player.Root.position, "ignored while dead");

            player.Respawn(Vector3.one, Quaternion.identity);
            Assert.AreEqual(Vector3.one, player.Root.position);
            Assert.AreEqual(100f, player.Vitals.Health, "Respawn (death coordinator) refills");
            Assert.AreEqual(1, events);
        }

        [Test]
        public void Consumable_user_consumes_through_the_inventory_and_caps()
        {
            var player = New<StubPlayerCharacter>();
            var inventory = new FakeInventory { Potions = 1 };
            player.SetInventoryForTests(inventory);
            player.SetVitals(90f, 60f);
            ConsumableEffect? reported = null;
            player.ConsumableUsed += (id, effect) => reported = effect;

            Assert.AreEqual(ConsumableUseResult.Used, player.TryUseConsumable("item.potion_health", out var first));
            Assert.AreEqual(InventoryResult.Success, first);
            Assert.AreEqual(1, inventory.ConsumeCalls);
            Assert.AreEqual(100f, player.Vitals.Health);
            Assert.AreEqual(10f, reported.Value.RestoreHealth, "reports the capped amount");
            Assert.AreEqual(0f, reported.Value.RestoreMana);

            reported = null;
            player.SetVitals(50f, 60f);
            Assert.AreEqual(ConsumableUseResult.InventoryRefused, player.TryUseConsumable("item.potion_health", out var second));
            Assert.AreEqual(InventoryResult.NotEnoughItems, second);
            Assert.IsNull(reported, "never raised for a refused use");

            player.SetVitals(100f, 60f);
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, player.TryUseConsumable("item.potion_health", out var full));
            Assert.AreEqual(InventoryResult.InvalidItem, full, "the inventory was not asked");
            player.SetVitals(0f, 0f);
            Assert.AreEqual(ConsumableUseResult.Dead, player.TryUseConsumable("item.potion_health", out _));
            player.SetVitals(10f, 0f);
            player.SetInventoryForTests(null);
            Assert.AreEqual(ConsumableUseResult.NoInventory, player.TryUseConsumable("item.potion_health", out _));
            Assert.AreEqual(2, inventory.ConsumeCalls, "only the two real attempts reached the inventory");
        }

        [Test]
        public void Useless_potion_is_refused_as_already_full_and_never_consumed()
        {
            var player = New<StubPlayerCharacter>();
            var inventory = new FakeInventory { Potions = 3 };
            player.SetInventoryForTests(inventory);
            var used = 0;
            player.ConsumableUsed += (id, effect) => used++;

            // Health potion with full HP is useless even though MP is missing.
            player.SetVitals(100f, 10f);
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, player.TryUseConsumable("item.potion_health", out var health));
            Assert.AreEqual(InventoryResult.InvalidItem, health, "the inventory was not asked to consume");

            // Mana potion with full MP is useless even though HP is missing.
            player.SetVitals(10f, 60f);
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, player.TryUseConsumable("item.potion_mana", out var mana));
            Assert.AreEqual(InventoryResult.InvalidItem, mana);

            Assert.AreEqual(0, inventory.ConsumeCalls, "TryConsume never called");
            Assert.AreEqual(3, inventory.Potions, "inventory untouched");
            Assert.AreEqual(0, used);
            Assert.AreEqual(10f, player.Vitals.Health);

            // A non-consumable is refused with the inventory's reason without consuming anything.
            Assert.AreEqual(ConsumableUseResult.InventoryRefused, player.TryUseConsumable("item.no_such_item", out var unknown));
            Assert.AreEqual(InventoryResult.InvalidItem, unknown);
            Assert.AreEqual(0, inventory.ConsumeCalls);
        }

        [Test]
        public void Faction_choice_accepts_one_known_faction_once()
        {
            var choice = New<StubFactionChoice>();
            var world = New<StubWorldProgress>();
            UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(choice);
            so.FindProperty("world").objectReferenceValue = world;
            so.ApplyModifiedPropertiesWithoutUndo();

            var changes = new List<string>();
            var requests = 0;
            choice.FactionChanged += changes.Add;
            choice.FactionChoiceRequested += () => requests++;

            Assert.IsFalse(choice.TryChooseFaction("faction.iron_order"), "no choice pending");
            choice.OfferChoice();
            Assert.AreEqual(1, requests);
            Assert.IsTrue(choice.IsAwaitingFactionChoice);
            Assert.AreEqual(2, choice.Factions.Count);
            Assert.AreEqual("faction.iron_order.name", choice.Factions[0].NameKey);
            Assert.AreEqual("faction.wildborn.desc", choice.Factions[1].DescriptionKey);

            Assert.IsFalse(choice.TryChooseFaction("faction.unknown"));
            Assert.IsTrue(choice.TryChooseFaction("faction.iron_order"));
            Assert.IsFalse(choice.TryChooseFaction("faction.wildborn"), "already chosen");
            CollectionAssert.AreEqual(new[] { "faction.iron_order" }, changes);
            Assert.AreEqual("faction.iron_order", world.FactionId);
            Assert.IsFalse(choice.IsAwaitingFactionChoice);
        }

        private sealed class FakeInventory : IInventory
        {
            public int Potions;
            public int ConsumeCalls;
            public int Gold => 0;
            public IReadOnlyList<ItemStack> Items => new[] { new ItemStack("item.potion_health", Potions) };
            public int GetCount(string itemId) => itemId == "item.potion_health" ? Potions : 0;
            public bool CanAdd(string itemId, int quantity) => false;
            public InventoryResult TryAdd(string itemId, int quantity) => InventoryResult.InventoryFull;
            public InventoryResult TryRemove(string itemId, int quantity) => InventoryResult.NotEnoughItems;
            public void AddGold(int amount) { }
            public string EquippedWeaponId => null;
            public bool TryGetEquippedWeapon(out WeaponInfo weapon) { weapon = default; return false; }
            public InventoryResult TryEquipWeapon(string itemId) => InventoryResult.NotEquippable;
            public InventoryResult TryBuy(string itemId, int quantity) => InventoryResult.NotEnoughGold;
            public InventoryResult TrySell(string itemId, int quantity) => InventoryResult.NotSellable;
            public event System.Action InventoryChanged { add { } remove { } }
            public event System.Action EquipmentChanged { add { } remove { } }

            public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect)
            {
                effect = itemId == "item.potion_health" ? new ConsumableEffect(40f, 0f)
                    : itemId == "item.potion_mana" ? new ConsumableEffect(0f, 30f)
                    : default;
                return itemId == "item.potion_health" || itemId == "item.potion_mana";
            }

            public InventoryResult TryConsume(string itemId, out ConsumableEffect effect)
            {
                ConsumeCalls++;
                effect = default;
                if (Potions <= 0) return InventoryResult.NotEnoughItems;
                Potions--;
                effect = new ConsumableEffect(40f, 0f);
                return InventoryResult.Success;
            }
        }
    }
}

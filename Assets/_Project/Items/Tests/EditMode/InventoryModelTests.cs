using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using Voxelheim.Core;

namespace Voxelheim.Items.Tests
{
    public class InventoryModelTests
    {
        private const string Wood = "item.wood";
        private const string Ore = "item.iron_ore";
        private const string Sword = "item.sword";
        private const string Axe = "item.axe";
        private const string Staff = "item.staff";
        private const string HealthPotion = "item.potion_health";
        private const string ManaPotion = "item.potion_mana";

        private InventoryModel _inv;
        private int _changed;
        private int _equipmentChanged;

        private static ItemLookup Lookup()
        {
            return new ItemLookup(new[]
            {
                new ItemSpec(Wood, ItemCategory.Resource, 20, 0, 2),
                new ItemSpec(Ore, ItemCategory.Resource, 10, 0, 6),
                new ItemSpec(Sword, ItemCategory.Weapon, 1, 60, 25, new WeaponInfo(null, 12f, DamageType.Physical, 2f, 0.6f)),
                new ItemSpec(Axe, ItemCategory.Weapon, 1, 90, 35, new WeaponInfo(null, 20f, DamageType.Physical, 2.2f, 1.1f)),
                new ItemSpec(Staff, ItemCategory.Weapon, 1, 110, 45, new WeaponInfo(null, 14f, DamageType.Magic, 12f, 0.9f)),
                new ItemSpec(HealthPotion, ItemCategory.Consumable, 10, 15, 5, consumable: new ConsumableEffect(40f, 0f)),
                new ItemSpec(ManaPotion, ItemCategory.Consumable, 10, 15, 5, consumable: new ConsumableEffect(0f, 40f)),
            });
        }

        [SetUp]
        public void SetUp()
        {
            _inv = new InventoryModel(Lookup());
            _changed = 0;
            _equipmentChanged = 0;
            _inv.Changed += () => _changed++;
            _inv.EquipmentChanged += () => _equipmentChanged++;
        }

        private string Snapshot()
        {
            var slots = Enumerable.Range(0, _inv.SlotCount).Select(i => _inv.GetSlot(i)).Select(s => s.ItemId == null ? "-" : $"{s.ItemId}:{s.Quantity}");
            return $"gold={_inv.Gold} eq={_inv.EquippedWeaponId} [{string.Join(",", slots)}]";
        }

        /// <summary>Fills every slot with full stacks of ore (max 10).</summary>
        private void FillWithOre()
        {
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(Ore, 10 * _inv.SlotCount));
            _changed = 0;
        }

        // ---- add / stack / full / remove ----

        [Test]
        public void Has_16_slots_by_default()
        {
            Assert.AreEqual(16, _inv.SlotCount);
            Assert.AreEqual(0, _inv.UsedSlotCount);
        }

        [Test]
        public void Add_fills_existing_stack_before_new_slot()
        {
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(Wood, 15));
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(Wood, 10));
            Assert.AreEqual(25, _inv.GetCount(Wood));
            Assert.AreEqual(20, _inv.GetSlot(0).Quantity);
            Assert.AreEqual(5, _inv.GetSlot(1).Quantity);
            Assert.AreEqual(2, _inv.UsedSlotCount);
            Assert.AreEqual(2, _changed);
        }

        [Test]
        public void Weapons_never_stack()
        {
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(Sword, 3));
            Assert.AreEqual(3, _inv.UsedSlotCount);
            Assert.AreEqual(1, _inv.GetSlot(2).Quantity);
        }

        [Test]
        public void Full_inventory_rejects_everything_and_changes_nothing()
        {
            FillWithOre();
            var before = Snapshot();

            Assert.IsFalse(_inv.CanAdd(Wood, 1));
            Assert.AreEqual(InventoryResult.InventoryFull, _inv.TryAdd(Wood, 1));
            Assert.AreEqual(InventoryResult.InventoryFull, _inv.TryAdd(Ore, 1));
            Assert.AreEqual(before, Snapshot());
            Assert.AreEqual(0, _changed);
        }

        [Test]
        public void Add_that_only_partly_fits_adds_nothing()
        {
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(Ore, 10 * 15)); // 15 full slots
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(Wood, 5));      // last slot: 5/20 wood
            var before = Snapshot();

            Assert.IsTrue(_inv.CanAdd(Wood, 15));
            Assert.IsFalse(_inv.CanAdd(Wood, 16));
            Assert.AreEqual(InventoryResult.InventoryFull, _inv.TryAdd(Wood, 16));
            Assert.AreEqual(before, Snapshot());
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(Wood, 15));
            Assert.AreEqual(20, _inv.GetCount(Wood));
        }

        [Test]
        public void Invalid_item_or_quantity_is_rejected()
        {
            Assert.AreEqual(InventoryResult.InvalidItem, _inv.TryAdd("item.unknown", 1));
            Assert.AreEqual(InventoryResult.InvalidItem, _inv.TryAdd(null, 1));
            Assert.AreEqual(InventoryResult.InvalidQuantity, _inv.TryAdd(Wood, 0));
            Assert.AreEqual(InventoryResult.InvalidQuantity, _inv.TryAdd(Wood, -3));
            Assert.AreEqual(InventoryResult.InvalidQuantity, _inv.TryRemove(Wood, 0));
            Assert.AreEqual(0, _changed);
        }

        [Test]
        public void Remove_takes_from_last_stacks_and_checks_count()
        {
            _inv.TryAdd(Wood, 45); // 20, 20, 5
            Assert.AreEqual(InventoryResult.NotEnoughItems, _inv.TryRemove(Wood, 46));
            Assert.AreEqual(45, _inv.GetCount(Wood));

            Assert.AreEqual(InventoryResult.Success, _inv.TryRemove(Wood, 10));
            Assert.AreEqual(35, _inv.GetCount(Wood));
            Assert.AreEqual(20, _inv.GetSlot(0).Quantity);
            Assert.AreEqual(15, _inv.GetSlot(1).Quantity);
            Assert.IsNull(_inv.GetSlot(2).ItemId);
        }

        [Test]
        public void Items_returns_a_copy()
        {
            _inv.TryAdd(Wood, 3);
            var items = _inv.GetItems();
            items.Clear();
            Assert.AreEqual(1, _inv.GetItems().Count);
        }

        // ---- equip ----

        [Test]
        public void Equip_moves_weapon_from_bag_to_weapon_slot()
        {
            _inv.TryAdd(Sword, 1);
            Assert.AreEqual(InventoryResult.Success, _inv.TryEquipWeapon(Sword));
            Assert.AreEqual(Sword, _inv.EquippedWeaponId);
            Assert.AreEqual(0, _inv.GetCount(Sword));
            Assert.IsTrue(_inv.TryGetEquippedWeapon(out var weapon));
            Assert.AreEqual(Sword, weapon.ItemId);
            Assert.AreEqual(12f, weapon.BaseDamage);
            Assert.AreEqual(1, _equipmentChanged);
        }

        [Test]
        public void Equip_swaps_previous_weapon_back_into_the_bag_even_when_full()
        {
            _inv.TryAdd(Sword, 1);
            _inv.TryEquipWeapon(Sword);
            _inv.TryAdd(Axe, 1);
            _inv.TryAdd(Ore, 10 * 15); // bag is now full (axe + 15 ore stacks)
            Assert.AreEqual(_inv.SlotCount, _inv.UsedSlotCount);

            Assert.AreEqual(InventoryResult.Success, _inv.TryEquipWeapon(Axe));
            Assert.AreEqual(Axe, _inv.EquippedWeaponId);
            Assert.AreEqual(1, _inv.GetCount(Sword));
            Assert.AreEqual(0, _inv.GetCount(Axe));
        }

        [Test]
        public void Equip_rejects_non_weapons_missing_weapons_and_unknown_items()
        {
            _inv.TryAdd(HealthPotion, 1);
            var before = Snapshot();
            Assert.AreEqual(InventoryResult.NotEquippable, _inv.TryEquipWeapon(HealthPotion));
            Assert.AreEqual(InventoryResult.NotEnoughItems, _inv.TryEquipWeapon(Staff));
            Assert.AreEqual(InventoryResult.InvalidItem, _inv.TryEquipWeapon("item.nope"));
            Assert.AreEqual(before, Snapshot());
            Assert.AreEqual(0, _equipmentChanged);
            Assert.IsFalse(_inv.TryGetEquippedWeapon(out _));
        }

        // ---- consume ----

        [Test]
        public void Consume_removes_one_potion_and_returns_its_effect()
        {
            _inv.TryAdd(HealthPotion, 2);
            Assert.AreEqual(InventoryResult.Success, _inv.TryConsume(HealthPotion, out var effect));
            Assert.AreEqual(40f, effect.RestoreHealth);
            Assert.AreEqual(0f, effect.RestoreMana);
            Assert.AreEqual(1, _inv.GetCount(HealthPotion));

            _inv.TryAdd(ManaPotion, 1);
            Assert.AreEqual(InventoryResult.Success, _inv.TryConsume(ManaPotion, out effect));
            Assert.AreEqual(40f, effect.RestoreMana);
        }

        [Test]
        public void Consume_rejects_non_consumables_and_missing_potions()
        {
            _inv.TryAdd(Wood, 5);
            Assert.AreEqual(InventoryResult.NotConsumable, _inv.TryConsume(Wood, out var effect));
            Assert.AreEqual(0f, effect.RestoreHealth);
            Assert.AreEqual(InventoryResult.NotEnoughItems, _inv.TryConsume(ManaPotion, out _));
            Assert.AreEqual(5, _inv.GetCount(Wood));
        }

        [Test]
        public void Consumable_effect_is_read_without_consuming_or_counting()
        {
            // No potion in the bag: the effect still comes from the item definition (count is not checked).
            Assert.IsTrue(_inv.TryGetConsumableEffect(HealthPotion, out var health));
            Assert.AreEqual(40f, health.RestoreHealth);
            Assert.AreEqual(0f, health.RestoreMana);
            Assert.IsTrue(_inv.TryGetConsumableEffect(ManaPotion, out var mana));
            Assert.AreEqual(40f, mana.RestoreMana);

            _inv.TryAdd(HealthPotion, 2);
            _changed = 0;
            Assert.IsTrue(_inv.TryGetConsumableEffect(HealthPotion, out _));
            Assert.AreEqual(2, _inv.GetCount(HealthPotion), "nothing removed");
            Assert.AreEqual(0, _changed, "no event");

            Assert.IsFalse(_inv.TryGetConsumableEffect(Wood, out var none));
            Assert.AreEqual(0f, none.RestoreHealth);
            Assert.IsFalse(_inv.TryGetConsumableEffect(Sword, out _));
            Assert.IsFalse(_inv.TryGetConsumableEffect("item.unknown", out _));
            Assert.IsFalse(_inv.TryGetConsumableEffect(null, out _));
        }

        // ---- vendor ----

        [Test]
        public void Buy_success_takes_gold_and_adds_items()
        {
            _inv.TryAddGold(100);
            Assert.AreEqual(InventoryResult.Success, _inv.TryBuy(HealthPotion, 3));
            Assert.AreEqual(55, _inv.Gold);
            Assert.AreEqual(3, _inv.GetCount(HealthPotion));
        }

        [Test]
        public void Buy_with_insufficient_gold_changes_nothing()
        {
            _inv.TryAddGold(60);
            _inv.TryAdd(Wood, 4);
            var before = Snapshot();
            _changed = 0;

            Assert.AreEqual(InventoryResult.NotEnoughGold, _inv.TryBuy(Staff, 1));
            Assert.AreEqual(InventoryResult.NotEnoughGold, _inv.TryBuy(HealthPotion, 5)); // 75 > 60
            Assert.AreEqual(before, Snapshot());
            Assert.AreEqual(0, _changed);
        }

        [Test]
        public void Buy_with_full_inventory_keeps_gold_and_items()
        {
            _inv.TryAddGold(500);
            FillWithOre();
            var before = Snapshot();

            Assert.AreEqual(InventoryResult.InventoryFull, _inv.TryBuy(Sword, 1));
            Assert.AreEqual(before, Snapshot());
            Assert.AreEqual(500, _inv.Gold);
            Assert.AreEqual(0, _changed);
        }

        [Test]
        public void Buy_rejects_items_the_vendor_does_not_sell()
        {
            _inv.TryAddGold(500);
            Assert.AreEqual(InventoryResult.NotSellable, _inv.TryBuy(Wood, 1));
            Assert.AreEqual(InventoryResult.InvalidQuantity, _inv.TryBuy(HealthPotion, 0));
            Assert.AreEqual(500, _inv.Gold);
        }

        [Test]
        public void Sell_adds_gold_and_removes_items()
        {
            _inv.TryAdd(Ore, 7);
            Assert.AreEqual(InventoryResult.Success, _inv.TrySell(Ore, 5));
            Assert.AreEqual(30, _inv.Gold);
            Assert.AreEqual(2, _inv.GetCount(Ore));

            var before = Snapshot();
            Assert.AreEqual(InventoryResult.NotEnoughItems, _inv.TrySell(Ore, 3));
            Assert.AreEqual(before, Snapshot());
        }

        [Test]
        public void Equipped_weapon_cannot_be_sold()
        {
            _inv.TryAdd(Sword, 1);
            _inv.TryEquipWeapon(Sword);
            _changed = 0;

            Assert.AreEqual(InventoryResult.NotEnoughItems, _inv.TrySell(Sword, 1));
            Assert.AreEqual(Sword, _inv.EquippedWeaponId);
            Assert.AreEqual(0, _inv.Gold);
            Assert.AreEqual(InventoryResult.NotEnoughItems, _inv.TryRemove(Sword, 1));
            Assert.AreEqual(Sword, _inv.EquippedWeaponId);
            Assert.AreEqual(0, _changed);

            // A spare sword in the bag can be sold; the equipped one stays.
            _inv.TryAdd(Sword, 1);
            Assert.AreEqual(InventoryResult.Success, _inv.TrySell(Sword, 1));
            Assert.AreEqual(Sword, _inv.EquippedWeaponId);
            Assert.AreEqual(25, _inv.Gold);
        }

        [Test]
        public void Gold_is_capped_and_negative_amounts_are_rejected()
        {
            Assert.IsFalse(_inv.TryAddGold(-5));
            Assert.IsFalse(_inv.TryAddGold(0));
            Assert.IsTrue(_inv.TryAddGold(int.MaxValue));
            Assert.AreEqual(InventoryModel.MaxGold, _inv.Gold);
        }

        // ---- save ----

        [Test]
        public void Save_section_round_trips()
        {
            _inv.TryAddGold(77);
            _inv.TryAdd(Wood, 25);
            _inv.TryAdd(Sword, 1);
            _inv.TryAdd(Axe, 1);
            _inv.TryEquipWeapon(Axe);
            var data = new InventorySaveData();
            _inv.WriteTo(data);

            var copy = new InventoryModel(Lookup());
            copy.ReadFrom(data);
            Assert.AreEqual(77, copy.Gold);
            Assert.AreEqual(Axe, copy.EquippedWeaponId);
            Assert.AreEqual(25, copy.GetCount(Wood));
            Assert.AreEqual(1, copy.GetCount(Sword));
        }

        [Test]
        public void Loading_skips_unknown_items_and_bad_equipment()
        {
            var data = new InventorySaveData { gold = 10, equippedWeaponId = HealthPotion };
            data.items.Add(new ItemStackData { itemId = "item.removed_in_update", quantity = 3 });
            data.items.Add(new ItemStackData { itemId = Wood, quantity = 4 });
            var problems = new List<string>();

            _inv.ReadFrom(data, problems);
            Assert.AreEqual(4, _inv.GetCount(Wood));
            Assert.IsNull(_inv.EquippedWeaponId);
            Assert.AreEqual(2, problems.Count);
        }
    }

    public class ItemAssetTests
    {
        private const string CatalogPath = "Assets/_Project/Items/Data/ItemCatalog.asset";

        [Test]
        public void Catalog_contains_the_8_canonical_items_with_sensible_values()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(CatalogPath);
            Assert.IsNotNull(catalog, "Run Voxelheim > UI > Build UI Test Scene first (creates the item assets).");

            var lookup = catalog.CreateLookup();
            var ids = new[] { "item.wood", "item.stone", "item.iron_ore", "item.sword", "item.axe", "item.staff", "item.potion_health", "item.potion_mana" };
            foreach (var id in ids) Assert.IsTrue(lookup.TryGet(id, out _), id);
            // Stage 4 adds exactly three reward weapons (faction quests and floor 2); nothing else.
            var rewards = new[] { "item.knight_sword", "item.hunter_axe", "item.rune_staff" };
            foreach (var id in rewards) Assert.IsTrue(lookup.TryGet(id, out _), id);
            Assert.AreEqual(ids.Length + rewards.Length, lookup.All.Count());

            lookup.TryGet("item.sword", out var sword);
            lookup.TryGet("item.axe", out var axe);
            lookup.TryGet("item.staff", out var staff);
            lookup.TryGet("item.potion_health", out var hp);
            lookup.TryGet("item.potion_mana", out var mp);

            Assert.AreEqual(DamageType.Physical, sword.Weapon.DamageType);
            Assert.AreEqual(DamageType.Physical, axe.Weapon.DamageType);
            Assert.AreEqual(DamageType.Magic, staff.Weapon.DamageType);
            Assert.Greater(axe.Weapon.BaseDamage, sword.Weapon.BaseDamage, "axe hits harder");
            Assert.Greater(axe.Weapon.Cooldown, sword.Weapon.Cooldown, "axe is slower");
            Assert.AreEqual(40f, hp.Consumable.RestoreHealth);
            Assert.AreEqual(40f, mp.Consumable.RestoreMana);

            foreach (var spec in lookup.All)
            {
                Assert.AreEqual(spec.Id + ".name", spec.NameKey);
                if (spec.CanBuy && spec.CanSell) Assert.Less(spec.SellPrice, spec.BuyPrice, spec.Id);
                if (spec.IsResource) Assert.IsTrue(spec.CanSell && !spec.CanBuy, spec.Id);
            }
        }
    }
}

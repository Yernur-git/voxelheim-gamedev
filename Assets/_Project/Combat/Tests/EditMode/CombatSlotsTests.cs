using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat.Tests
{
    /// <summary>Two active combat slots: assignment rules, save section (v3) and migration of older saves.</summary>
    public class CombatSlotsTests
    {
        /// <summary>Only what the slots read: the equipped weapon, the owned weapons and EquipmentChanged.</summary>
        private sealed class EquipInventory : IInventory
        {
            private readonly System.Collections.Generic.List<string> _owned = new System.Collections.Generic.List<string>();
            public int Gold => 0;
            public System.Collections.Generic.IReadOnlyList<ItemStack> Items => System.Array.Empty<ItemStack>();
            public string EquippedWeaponId { get; private set; } = CombatIds.Sword;
            public void Give(string id) => _owned.Add(id);
            public int GetCount(string itemId) => _owned.FindAll(i => i == itemId).Count;
            public bool CanAdd(string itemId, int quantity) => true;
            public InventoryResult TryAdd(string itemId, int quantity) => InventoryResult.Success;
            public InventoryResult TryRemove(string itemId, int quantity) => InventoryResult.Success;
            public void AddGold(int amount) { }
            public bool TryGetEquippedWeapon(out WeaponInfo weapon) { weapon = default; return false; }

            public InventoryResult TryEquipWeapon(string itemId)
            {
                EquippedWeaponId = itemId;
                EquipmentChanged?.Invoke();
                return InventoryResult.Success;
            }

            public InventoryResult TryConsume(string itemId, out ConsumableEffect effect) { effect = default; return InventoryResult.InvalidItem; }
            public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect) { effect = default; return false; }
            public InventoryResult TryBuy(string itemId, int quantity) => InventoryResult.Success;
            public InventoryResult TrySell(string itemId, int quantity) => InventoryResult.Success;
#pragma warning disable 67
            public event System.Action InventoryChanged;
#pragma warning restore 67
            public event System.Action EquipmentChanged;
        }

        [Test]
        public void A_weapon_equipped_in_the_inventory_replaces_the_slotted_weapon()
        {
            var go = new GameObject("Hero");
            try
            {
                var inventory = new EquipInventory();
                var slots = go.AddComponent<CombatSlots>();
                slots.SetSources(inventory, null, null);
                slots.ResetForNewGame();
                Assert.AreEqual(CombatIds.Sword, slots[0]);
                var changed = 0;
                slots.SlotsChanged += () => changed++;

                inventory.Give(CombatIds.KnightSword);
                Assert.IsTrue(slots.CanAssign(CombatIds.KnightSword), "reward weapons can go into a slot");
                inventory.TryEquipWeapon(CombatIds.KnightSword); // the reward, equipped in the inventory screen
                Assert.AreEqual(CombatIds.KnightSword, slots[0], "the old sword would be re-equipped by the next press");
                Assert.AreEqual(CombatIds.Fireball, slots[1], "spells stay");
                Assert.AreEqual(1, changed);

                inventory.Give(CombatIds.Sword); // the old sword stays in the bag
                Assert.IsTrue(slots.TryAssign(1, CombatIds.Sword));
                inventory.TryEquipWeapon(CombatIds.Sword); // already in slot 2: nothing moves
                Assert.AreEqual(CombatIds.KnightSword, slots[0]);
                Assert.AreEqual(CombatIds.Sword, slots[1]);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Assign_puts_the_id_and_swaps_when_the_other_slot_holds_it()
        {
            var m = new CombatSlotsModel();
            m.Set(new[] { CombatIds.Sword, CombatIds.Fireball });
            Assert.IsTrue(m.Assign(1, CombatIds.Heal));
            Assert.AreEqual(CombatIds.Sword, m[0]);
            Assert.AreEqual(CombatIds.Heal, m[1]);

            Assert.IsTrue(m.Assign(0, CombatIds.Heal), "the same spell cannot sit in both slots: they swap");
            Assert.AreEqual(CombatIds.Heal, m[0]);
            Assert.AreEqual(CombatIds.Sword, m[1]);

            Assert.IsFalse(m.Assign(0, CombatIds.Heal), "no change");
            Assert.IsFalse(m.Assign(2, CombatIds.Axe), "only two slots");
            Assert.IsTrue(m.Assign(1, null));
            Assert.AreEqual(string.Empty, m[1], "a slot can be emptied");
            CollectionAssert.AreEqual(new[] { CombatIds.Heal, string.Empty }, m.ToList());
        }

        [Test]
        public void A_v2_save_has_an_empty_slot_section_after_the_upgrade()
        {
            var json = JsonUtility.ToJson(new SaveData()).Replace("\"version\":" + SaveData.CurrentVersion, "\"version\":2");
            json = System.Text.RegularExpressions.Regex.Replace(json, ",\"combat\":\\{[^}]*\\}", string.Empty);
            StringAssert.DoesNotContain("combat", json);
            var data = JsonUtility.FromJson<SaveData>(json);
            Assert.AreEqual(2, data.version);
            Assert.IsTrue(data.TryUpgradeToCurrentVersion());
            Assert.AreEqual(3, data.version);
            Assert.IsNotNull(data.combat);
            Assert.IsNotNull(data.combat.slots);
            Assert.IsEmpty(data.combat.slots);

            var missing = new SaveData { version = 2, combat = null };
            Assert.IsTrue(missing.TryUpgradeToCurrentVersion());
            Assert.IsNotNull(missing.combat?.slots, "null section replaced");
        }

        [Test]
        public void Old_or_new_saves_get_the_defaults_and_written_slots_come_back()
        {
            var go = new GameObject("Hero");
            try
            {
                var slots = go.AddComponent<CombatSlots>();
                slots.ReadFrom(new SaveData { version = 2 }); // nothing stored: weapon + Fireball, like the old buttons
                Assert.AreEqual(CombatIds.Sword, slots[0]);
                Assert.AreEqual(CombatIds.Fireball, slots[1]);
                Assert.AreEqual(CombatSlotKind.Weapon, slots.GetState(0).Kind);

                var stored = new SaveData();
                stored.combat.slots.Add(CombatIds.Axe);
                stored.combat.slots.Add(CombatIds.Staff);
                slots.ReadFrom(stored);
                Assert.AreEqual(CombatIds.Axe, slots[0]);
                Assert.AreEqual(CombatIds.Staff, slots[1]);

                var written = new SaveData();
                slots.WriteTo(written);
                var json = JsonUtility.ToJson(written);
                var back = JsonUtility.FromJson<SaveData>(json);
                Assert.IsTrue(back.TryUpgradeToCurrentVersion());
                CollectionAssert.AreEqual(new[] { CombatIds.Axe, CombatIds.Staff }, back.combat.slots);

                var unknown = new SaveData();
                unknown.combat.slots.Add("item.removed_weapon");
                unknown.combat.slots.Add(CombatIds.Sword);
                slots.ReadFrom(unknown);
                Assert.AreEqual(string.Empty, slots[0], "an id the game no longer knows becomes an empty slot");
                Assert.AreEqual(CombatIds.Sword, slots[1]);
                Assert.AreEqual(CombatSlotKind.Empty, slots.GetState(0).Kind);
                Assert.AreEqual(SaveLoadPhase.PlayerState, slots.Phase);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Spells_cannot_be_assigned_without_a_caster_and_weapons_need_the_item()
        {
            var go = new GameObject("Hero");
            try
            {
                var slots = go.AddComponent<CombatSlots>();
                Assert.IsFalse(slots.CanAssign(CombatIds.Heal), "no SpellCaster: no known spells");
                Assert.IsFalse(slots.CanAssign(CombatIds.Axe), "no inventory: the axe is not owned");
                Assert.IsFalse(slots.TryAssign(1, CombatIds.Axe));
                Assert.IsTrue(slots.CanAssign(string.Empty), "emptying a slot is always allowed");
                Assert.IsEmpty(slots.KnownSpellIds);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}

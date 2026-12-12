using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Voxelheim.Core.Tests
{
    public class SpellIdTests
    {
        [Test]
        public void Spell_category_is_a_stable_id_category()
        {
            Assert.AreEqual("spell", StableId.Spell);
            Assert.IsTrue(StableId.IsValid("spell.fireball", StableId.Spell));
            Assert.IsFalse(StableId.IsValid("item.fireball", StableId.Spell));
        }
    }

    public class FakeDamageable : MonoBehaviour, IDamageable
    {
        public CombatTeam team = CombatTeam.Enemy;
        public bool alive = true;
        public CombatTeam Team => team;
        public bool IsAlive => alive;
        public DamageResult ApplyDamage(in DamageRequest request) => DamageResult.Ignored;
    }

    public class DamageableLookupTests
    {
        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
        }

        [Test]
        public void Finds_the_damageable_on_the_root_from_a_child_collider()
        {
            _root = new GameObject("enemy root");
            var damageable = _root.AddComponent<FakeDamageable>();
            var child = new GameObject("hitbox");
            child.transform.SetParent(_root.transform);
            var collider = child.AddComponent<BoxCollider>();

            Assert.AreSame(damageable, Damageables.Find(collider));
            Assert.AreSame(damageable, Damageables.Find(_root.transform));
            Assert.IsNull(Damageables.Find(null));
        }

        [Test]
        public void Find_hostile_skips_own_team_and_dead_targets()
        {
            _root = new GameObject("enemy root");
            var damageable = _root.AddComponent<FakeDamageable>();

            Assert.AreSame(damageable, Damageables.FindHostile(_root.transform, CombatTeam.Player));
            Assert.IsNull(Damageables.FindHostile(_root.transform, CombatTeam.Enemy));

            damageable.alive = false;
            Assert.IsNull(Damageables.FindHostile(_root.transform, CombatTeam.Player));
        }
    }

    public class EncounterIdTests
    {
        [Test]
        public void Spawn_and_floor_ids_use_the_sequence_format()
        {
            Assert.AreEqual("spawn.forest_edge#17", EncounterIds.Create("spawn.forest_edge", 17));
            Assert.AreEqual("floor.ruins_1.guard_2#18", EncounterIds.ForFloorSlot("floor.ruins_1", "guard_2", 18));
        }

        [Test]
        public void Repeated_floor_runs_get_different_ids()
        {
            var first = EncounterIds.ForFloorSlot("floor.ruins_1", "guard_1", 3);
            var second = EncounterIds.ForFloorSlot("floor.ruins_1", "guard_1", 4);
            Assert.AreNotEqual(first, second);
        }

        [Test]
        public void Parse_returns_base_id_and_sequence()
        {
            Assert.IsTrue(EncounterIds.TryParse("floor.ruins_1.guard_2#18", out var baseId, out var sequence));
            Assert.AreEqual("floor.ruins_1.guard_2", baseId);
            Assert.AreEqual(18, sequence);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("spawn.forest_edge")]       // no sequence
        [TestCase("spawn.forest_edge#")]      // empty sequence
        [TestCase("spawn.forest_edge#0")]     // sequence starts at 1
        [TestCase("spawn.forest_edge#-1")]
        [TestCase("spawn.forest_edge#1a")]
        [TestCase("#5")]
        [TestCase("Spawn.Forest#5")]          // base is not a StableId
        [TestCase("floor.ruins_1.guard_1")]   // the old fixed stage-1 format
        public void Malformed_ids_are_rejected(string id)
        {
            Assert.IsFalse(EncounterIds.IsEncounterId(id));
        }

        [Test]
        public void Create_rejects_invalid_input()
        {
            Assert.Throws<ArgumentException>(() => EncounterIds.Create("not an id", 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => EncounterIds.Create("spawn.forest_edge", 0));
            Assert.Throws<ArgumentException>(() => EncounterIds.ForFloorSlot("spawn.forest_edge", "guard_1", 1));
            Assert.Throws<ArgumentException>(() => EncounterIds.ForFloorSlot("floor.ruins_1", "Guard 1", 1));
        }
    }

    public class XpGrantIdTests
    {
        [TestCase("quest.main_village_threat", true)]
        [TestCase("quest.main.find_ruins", true)]
        [TestCase("spawn.forest_edge#17", false)]
        [TestCase("floor.ruins_1.guard_2#18", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void Only_one_off_grants_are_persistent(string grantId, bool persistent)
        {
            Assert.AreEqual(persistent, XpGrantIds.IsPersistent(grantId));
        }
    }

    public class SaveDataV2Tests
    {
        [Test]
        public void New_save_starts_with_empty_history_and_first_sequence()
        {
            var data = new SaveData();
            Assert.AreEqual(3, SaveData.CurrentVersion);
            Assert.IsNotNull(data.character.grantedXpIds);
            Assert.AreEqual(0, data.character.grantedXpIds.Count);
            Assert.AreEqual(EncounterIds.FirstSequence, data.world.nextEncounterSequence);
        }

        [Test]
        public void Granted_ids_and_sequence_round_trip()
        {
            var data = new SaveData();
            data.character.grantedXpIds.Add("quest.main_village_threat");
            data.world.nextEncounterSequence = 42;

            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            Assert.IsTrue(copy.TryUpgradeToCurrentVersion());
            CollectionAssert.AreEqual(new[] { "quest.main_village_threat" }, copy.character.grantedXpIds);
            Assert.AreEqual(42, copy.world.nextEncounterSequence);
        }

        [Test]
        public void Version_1_file_is_upgraded_in_place()
        {
            // A stage-1 file: no grantedXpIds, no nextEncounterSequence.
            const string v1 = "{\"version\":1,\"savedAtUtc\":\"2026-12-08T10:00:00Z\"," +
                              "\"character\":{\"raceId\":\"race.orc\",\"level\":2,\"xp\":30}," +
                              "\"inventory\":{\"gold\":60,\"items\":[],\"equippedWeaponId\":\"item.axe\"}," +
                              "\"world\":{\"factionId\":\"faction.wildborn\",\"quests\":[],\"highestClearedFloorId\":\"\",\"checkpointId\":\"\",\"gameCompleted\":false}," +
                              "\"player\":{\"health\":80,\"mana\":20,\"spawnPointId\":\"spawn.village_start\",\"hasPosition\":false}," +
                              "\"flags\":[]}";

            var data = JsonUtility.FromJson<SaveData>(v1);
            Assert.AreEqual(1, data.version);
            Assert.IsTrue(data.TryUpgradeToCurrentVersion());

            Assert.AreEqual(SaveData.CurrentVersion, data.version);
            Assert.AreEqual("race.orc", data.character.raceId);
            Assert.AreEqual(60, data.inventory.gold);
            Assert.IsNotNull(data.character.grantedXpIds);
            Assert.AreEqual(0, data.character.grantedXpIds.Count);
            Assert.AreEqual(EncounterIds.FirstSequence, data.world.nextEncounterSequence);
        }

        [Test]
        public void Missing_sections_are_replaced_and_future_versions_refused()
        {
            var data = new SaveData { character = null, world = null, flags = null };
            Assert.IsTrue(data.TryUpgradeToCurrentVersion());
            Assert.IsNotNull(data.character.grantedXpIds);
            Assert.IsNotNull(data.world.quests);
            Assert.IsNotNull(data.flags);

            var future = new SaveData { version = SaveData.CurrentVersion + 1 };
            Assert.IsFalse(future.TryUpgradeToCurrentVersion());
            Assert.AreEqual(SaveData.CurrentVersion + 1, future.version);
        }
    }

    public class LocalizationKeyTests
    {
        [Test]
        public void Name_and_description_keys_follow_the_id()
        {
            Assert.AreEqual("race.human.name", LocalizationKeys.NameOf("race.human"));
            Assert.AreEqual("faction.wildborn.desc", LocalizationKeys.DescriptionOf("faction.wildborn"));

            var info = FactionInfo.FromId("faction.iron_order");
            Assert.AreEqual("faction.iron_order", info.FactionId);
            Assert.AreEqual("faction.iron_order.name", info.NameKey);
            Assert.AreEqual("faction.iron_order.desc", info.DescriptionKey);
        }

        [TestCase("race.human.name", SystemOwner.EnemyProgression)]
        [TestCase("enemy.goblin_raider.name", SystemOwner.EnemyProgression)]
        [TestCase("faction.iron_order.desc", SystemOwner.WorldQuests)]
        [TestCase("quest.main_village_threat.title", SystemOwner.WorldQuests)]
        [TestCase("npc.elder.line.greeting", SystemOwner.WorldQuests)]
        [TestCase("ui.world.prompt.talk", SystemOwner.WorldQuests)]
        [TestCase("spell.fireball.name", SystemOwner.PlayerCombat)]
        [TestCase("ui.mobile_controls.attack", SystemOwner.PlayerCombat)]
        [TestCase("item.sword.name", SystemOwner.UiServices)]
        [TestCase("ui.menu.new_game", SystemOwner.UiServices)]
        [TestCase("hello.world", SystemOwner.Unknown)]
        [TestCase("", SystemOwner.Unknown)]
        public void Owner_comes_from_the_key_prefix(string key, SystemOwner owner)
        {
            Assert.AreEqual(owner, LocalizationKeys.OwnerOf(key));
        }

        [Test]
        public void Races_belong_to_progression_and_factions_to_world()
        {
            Assert.IsTrue(LocalizationKeys.IsAllowedInArea("race.elf.name", "Progression"));
            Assert.IsFalse(LocalizationKeys.IsAllowedInArea("race.elf.name", "Enemies"));
            Assert.IsFalse(LocalizationKeys.IsAllowedInArea("race.elf.name", "UI"));

            Assert.IsTrue(LocalizationKeys.IsAllowedInArea("faction.wildborn.name", "World"));
            Assert.IsFalse(LocalizationKeys.IsAllowedInArea("faction.wildborn.name", "Quests"));
            Assert.IsFalse(LocalizationKeys.IsAllowedInArea("faction.wildborn.name", "Progression"));
            Assert.IsFalse(LocalizationKeys.IsAllowedInArea("faction.wildborn.name", "UI"));

            Assert.IsTrue(LocalizationKeys.IsAllowedInArea("item.sword.name", "UI"));
            Assert.IsTrue(LocalizationKeys.IsAllowedInArea("quest.main_village_threat.title", "Quests"));
            Assert.IsFalse(LocalizationKeys.IsAllowedInArea("ui.menu.title", "World"));
        }
    }

    /// <summary>
    /// Guards the merged project: every localization table under Assets/_Project/&lt;Area&gt;/Resources/Localization
    /// must hold only keys its owner may define, no key twice across tables, and all three languages.
    /// On this branch there are no tables yet, so it passes trivially until the systems are merged.
    /// </summary>
    public class LocalizationTableRulesTests
    {
        [Serializable]
        private sealed class Table
        {
            public List<Entry> entries = new List<Entry>();
        }

        [Serializable]
        private sealed class Entry
        {
            public string key;
            public string en;
            public string ru;
            public string kk;
        }

        internal static IEnumerable<(string area, string path)> FindTables()
        {
            var root = Path.Combine(Application.dataPath, "_Project");
            foreach (var areaDir in Directory.GetDirectories(root))
            {
                var locDir = Path.Combine(areaDir, "Resources", "Localization");
                if (!Directory.Exists(locDir)) continue;
                foreach (var file in Directory.GetFiles(locDir, "*.json"))
                {
                    yield return (Path.GetFileName(areaDir), file);
                }
            }
        }

        internal static IEnumerable<(string area, string file, string key, string en, string ru, string kk)> AllEntries()
        {
            foreach (var (area, path) in FindTables())
            {
                var table = JsonUtility.FromJson<Table>(File.ReadAllText(path));
                if (table?.entries == null) continue;
                foreach (var e in table.entries) yield return (area, Path.GetFileName(path), e.key, e.en, e.ru, e.kk);
            }
        }

        [Test]
        public void Keys_are_unique_owned_and_translated()
        {
            var seen = new Dictionary<string, string>(StringComparer.Ordinal);
            var problems = new List<string>();
            foreach (var (area, file, key, en, ru, kk) in AllEntries())
            {
                var where = area + "/" + file;
                if (string.IsNullOrEmpty(key))
                {
                    problems.Add($"{where}: entry without key");
                    continue;
                }

                if (seen.TryGetValue(key, out var first)) problems.Add($"{key}: defined in {first} and {where}");
                else seen[key] = where;

                if (!LocalizationKeys.IsAllowedInArea(key, area)) problems.Add($"{key}: not allowed in {where} (owner {LocalizationKeys.OwnerOf(key)})");
                if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(ru) || string.IsNullOrEmpty(kk)) problems.Add($"{key}: missing a language in {where}");
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }

    public class SharedFontTests
    {
        public const string RegularPath = "Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Regular.ttf";
        public const string BoldPath = "Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Bold.ttf";
        public const string LicensePath = "Assets/_Project/Shared/Fonts/NotoSans/OFL.txt";

        /// <summary>The Kazakh letters that are not in the Russian alphabet.</summary>
        public const string KazakhLetters = "ӘәҒғҚқҢңӨөҰұҮүҺһІі";

        private static string RussianLetters()
        {
            var chars = new List<char> { 'Ё', 'ё' };
            for (var c = 'А'; c <= 'я'; c++) chars.Add(c);
            return new string(chars.ToArray());
        }

        [TestCase(RegularPath)]
        [TestCase(BoldPath)]
        public void Font_covers_kazakh_and_russian(string path)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(path);
            Assert.IsNotNull(font, path + " is missing or not imported as a font");
            Assert.IsTrue(font.dynamic, "Noto Sans must be a dynamic font so it is not limited to a baked character set");

            var missing = new List<char>();
            foreach (var c in KazakhLetters + RussianLetters() + "«»—№")
            {
                if (!font.HasCharacter(c)) missing.Add(c);
            }

            Assert.IsEmpty(missing, "Missing glyphs: " + new string(missing.ToArray()));
        }

        [Test]
        public void Font_covers_every_character_used_in_localization_tables()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(RegularPath);
            Assert.IsNotNull(font);
            var missing = new SortedSet<char>();
            foreach (var entry in LocalizationTableRulesTests.AllEntries())
            {
                foreach (var text in new[] { entry.en, entry.ru, entry.kk })
                {
                    if (text == null) continue;
                    foreach (var c in text)
                    {
                        if (!char.IsControl(c) && !font.HasCharacter(c)) missing.Add(c);
                    }
                }
            }

            Assert.IsEmpty(missing, "Missing glyphs: " + string.Join(" ", missing));
        }

        [Test]
        public void Ofl_license_ships_next_to_the_font()
        {
            var license = AssetDatabase.LoadAssetAtPath<TextAsset>(LicensePath);
            Assert.IsNotNull(license);
            StringAssert.Contains("SIL Open Font License, Version 1.1", license.text);
        }
    }

    /// <summary>Shape checks of the new interfaces, so an accidental signature change fails here first.</summary>
    public class InterfaceShapeTests
    {
        [Test]
        public void Faction_choice_extends_faction_state()
        {
            Assert.IsTrue(typeof(IFactionState).IsAssignableFrom(typeof(IFactionChoice)));
        }

        [Test]
        public void Player_character_can_teleport_without_respawn()
        {
            var teleport = typeof(IPlayerCharacter).GetMethod(nameof(IPlayerCharacter.Teleport));
            Assert.IsNotNull(teleport);
            CollectionAssert.AreEqual(new[] { typeof(Vector3), typeof(Quaternion) },
                Array.ConvertAll(teleport.GetParameters(), p => p.ParameterType));
        }

        [Test]
        public void New_contracts_are_interfaces_in_core()
        {
            foreach (var type in new[] { typeof(IConsumableUser), typeof(IVendorScreen), typeof(IInteractable), typeof(IInteractionFocus), typeof(IFactionChoice) })
            {
                Assert.IsTrue(type.IsInterface, type.Name);
                Assert.AreEqual("Voxelheim.Core", type.Assembly.GetName().Name, type.Name);
            }
        }

        private sealed class FakeConsumableUser : IConsumableUser
        {
            private readonly IInventory _inventory;
            public float Health = 50f, MaxHealth = 100f;

            public FakeConsumableUser(IInventory inventory) => _inventory = inventory;
            public event Action<string, ConsumableEffect> ConsumableUsed;

            public ConsumableUseResult TryUseConsumable(string itemId, out InventoryResult inventoryResult)
            {
                inventoryResult = InventoryResult.InvalidItem;
                if (_inventory == null) return ConsumableUseResult.NoInventory;
                if (Health >= MaxHealth) return ConsumableUseResult.AlreadyFull;
                inventoryResult = _inventory.TryConsume(itemId, out var effect);
                if (inventoryResult != InventoryResult.Success) return ConsumableUseResult.InventoryRefused;
                var restored = Mathf.Min(MaxHealth - Health, effect.RestoreHealth);
                Health += restored;
                ConsumableUsed?.Invoke(itemId, new ConsumableEffect(restored, 0f));
                return ConsumableUseResult.Used;
            }
        }

        private sealed class OnePotionInventory : IInventory
        {
            public int Potions = 1;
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
            public event Action InventoryChanged { add { } remove { } }
            public event Action EquipmentChanged { add { } remove { } }

            public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect)
            {
                effect = itemId == "item.potion_health" ? new ConsumableEffect(80f, 0f) : default;
                return itemId == "item.potion_health";
            }

            public InventoryResult TryConsume(string itemId, out ConsumableEffect effect)
            {
                effect = default;
                if (itemId != "item.potion_health") return InventoryResult.NotConsumable;
                if (Potions <= 0) return InventoryResult.NotEnoughItems;
                Potions--;
                effect = new ConsumableEffect(80f, 0f);
                return InventoryResult.Success;
            }
        }

        [Test]
        public void Consumable_use_reports_capped_effect_and_inventory_reason()
        {
            var inventory = new OnePotionInventory();
            var user = new FakeConsumableUser(inventory);
            ConsumableEffect? used = null;
            user.ConsumableUsed += (id, effect) => used = effect;

            Assert.AreEqual(ConsumableUseResult.Used, user.TryUseConsumable("item.potion_health", out var first));
            Assert.AreEqual(InventoryResult.Success, first);
            Assert.AreEqual(50f, used.Value.RestoreHealth, "the event reports what was restored after capping");

            user.Health = 10f;
            Assert.AreEqual(ConsumableUseResult.InventoryRefused, user.TryUseConsumable("item.potion_health", out var second));
            Assert.AreEqual(InventoryResult.NotEnoughItems, second);
        }
    }
}

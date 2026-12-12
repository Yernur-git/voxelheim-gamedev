using System;
using NUnit.Framework;
using UnityEngine;

namespace Voxelheim.Core.Tests
{
    public class StableIdTests
    {
        [TestCase("race.human")]
        [TestCase("item.iron_sword")]
        [TestCase("floor.ruins_1")]
        [TestCase("quest.main.find_ruins")]
        public void Valid_ids_are_accepted(string id)
        {
            Assert.IsTrue(StableId.IsValid(id));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("human")]          // no category
        [TestCase("Race.Human")]     // uppercase
        [TestCase("race.")]          // empty name
        [TestCase(".human")]         // empty category
        [TestCase("race..human")]    // double dot
        [TestCase("race.dark elf")]  // space
        [TestCase("1race.human")]    // starts with digit
        public void Invalid_ids_are_rejected(string id)
        {
            Assert.IsFalse(StableId.IsValid(id));
        }

        [Test]
        public void Category_must_match()
        {
            Assert.IsTrue(StableId.IsValid("race.elf", StableId.Race));
            Assert.IsFalse(StableId.IsValid("item.elf", StableId.Race));
            Assert.IsFalse(StableId.IsValid("racer.elf", StableId.Race));
            Assert.AreEqual("enemy", StableId.CategoryOf("enemy.skeleton"));
            Assert.IsNull(StableId.CategoryOf("not an id"));
        }

        [Test]
        public void Too_long_id_is_rejected()
        {
            Assert.IsFalse(StableId.IsValid("item." + new string('a', StableId.MaxLength)));
        }
    }

    public class DamageContractTests
    {
        [Test]
        public void Damage_request_keeps_values()
        {
            var request = new DamageRequest(12.5f, DamageType.Magic, CombatTeam.Player, null);
            Assert.AreEqual(12.5f, request.Amount);
            Assert.AreEqual(DamageType.Magic, request.Type);
            Assert.AreEqual(CombatTeam.Player, request.SourceTeam);
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void Damage_request_rejects_invalid_amount(float amount)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageRequest(amount, DamageType.Physical, CombatTeam.Enemy, null));
        }

        [Test]
        public void Ignored_result_is_empty()
        {
            Assert.AreEqual(0f, DamageResult.Ignored.Applied);
            Assert.IsFalse(DamageResult.Ignored.Killed);
        }
    }

    public class SaveDataTests
    {
        [Test]
        public void Save_data_round_trips_through_JsonUtility()
        {
            var data = new SaveData { savedAtUtc = "2026-12-08T10:00:00Z" };
            data.character.raceId = "race.elf";
            data.character.level = 3;
            data.character.xp = 40;
            data.inventory.gold = 125;
            data.inventory.equippedWeaponId = "item.iron_sword";
            data.inventory.items.Add(new ItemStackData { itemId = "item.wood", quantity = 7 });
            data.world.factionId = "faction.iron_order";
            data.world.quests.Add(new QuestSaveData { questId = "quest.main_1", stage = 2, progress = 1 });
            data.world.highestClearedFloorId = "floor.ruins_1";
            data.player.health = 55f;
            data.player.hasPosition = true;
            data.player.position = new Vector3(1f, 2f, 3f);
            data.flags.Add("first_boss");

            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));

            Assert.AreEqual(SaveData.CurrentVersion, copy.version);
            Assert.IsTrue(copy.IsVersionSupported);
            Assert.AreEqual("race.elf", copy.character.raceId);
            Assert.AreEqual(3, copy.character.level);
            Assert.AreEqual(125, copy.inventory.gold);
            Assert.AreEqual("item.wood", copy.inventory.items[0].itemId);
            Assert.AreEqual(7, copy.inventory.items[0].quantity);
            Assert.AreEqual("faction.iron_order", copy.world.factionId);
            Assert.AreEqual(2, copy.world.quests[0].stage);
            Assert.AreEqual(55f, copy.player.health);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), copy.player.position);
            Assert.AreEqual("first_boss", copy.flags[0]);
        }

        [Test]
        public void Unknown_future_version_is_not_supported()
        {
            var data = new SaveData { version = SaveData.CurrentVersion + 1 };
            Assert.IsFalse(data.IsVersionSupported);
        }
    }

    public interface IProbe
    {
        int Value { get; }
    }

    public class ProbeComponent : MonoBehaviour, IProbe
    {
        public int Value => 42;
    }

    public class InterfaceRefTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
        }

        [Test]
        public void Resolves_component_and_game_object()
        {
            _go = new GameObject("probe");
            var component = _go.AddComponent<ProbeComponent>();

            Assert.AreEqual(42, new InterfaceRef<IProbe>(component).Value.Value);
            Assert.AreEqual(42, new InterfaceRef<IProbe>(_go).Value.Value);
        }

        [Test]
        public void Unassigned_wrong_type_and_destroyed_are_null()
        {
            Assert.IsNull(new InterfaceRef<IProbe>(null).Value);

            _go = new GameObject("no probe");
            Assert.IsNull(new InterfaceRef<IProbe>(_go).Value);

            var reference = new InterfaceRef<IProbe>(_go.AddComponent<ProbeComponent>());
            UnityEngine.Object.DestroyImmediate(_go);
            Assert.IsFalse(reference.IsAssigned);
            Assert.IsNull(reference.Value);
        }
    }
}

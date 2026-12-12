using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Persistence.Tests
{
    /// <summary>Records what each phase reads, and writes the v2 fields of its section on save.</summary>
    internal sealed class RecordingParticipant : ISaveParticipant
    {
        public RecordingParticipant(SaveLoadPhase phase) => Phase = phase;

        public SaveLoadPhase Phase { get; }
        public SaveData Read { get; private set; }
        public int Resets { get; private set; }
        public Action<SaveData> Write;

        public void ResetForNewGame()
        {
            Resets++;
            Read = null;
        }

        public void WriteTo(SaveData data) => Write?.Invoke(data);
        public void ReadFrom(SaveData data) => Read = data;
    }

    /// <summary>Save format v1 → v2 (<see cref="SaveData.TryUpgradeToCurrentVersion"/>) and unsupported versions.</summary>
    public class SaveVersionUpgradeTests
    {
        private const string V1FixturePath = "_Project/Persistence/Tests/EditMode/Fixtures/save_v1.json";

        private string _dir;
        private RecordingParticipant _character, _world;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "voxelheim-save-upgrade-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _character = new RecordingParticipant(SaveLoadPhase.CharacterAndProgression);
            _world = new RecordingParticipant(SaveLoadPhase.WorldAndQuests);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private SaveCoordinator Create()
        {
            return new SaveCoordinator(new PhysicalFileSystem(), _dir, new ISaveParticipant[] { _world, _character },
                utcNow: () => new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc));
        }

        private string SavePath => Path.Combine(_dir, SaveCoordinator.DefaultFileName);

        private static string V1Json() => File.ReadAllText(Path.Combine(Application.dataPath, V1FixturePath));

        [Test]
        public void Fixture_is_a_real_v1_file_without_the_v2_fields()
        {
            var json = V1Json();
            StringAssert.Contains("\"version\": 1", json);
            StringAssert.DoesNotContain("grantedXpIds", json);
            StringAssert.DoesNotContain("nextEncounterSequence", json);
        }

        [Test]
        public void V1_file_is_upgraded_before_any_participant_reads_it()
        {
            File.WriteAllText(SavePath, V1Json());
            var coordinator = Create();
            Assert.IsTrue(coordinator.HasValidSave());

            var result = coordinator.Load();
            Assert.AreEqual(SaveLoadOutcome.Loaded, result.Outcome);
            var data = _character.Read;
            Assert.IsNotNull(data);
            Assert.AreSame(data, _world.Read, "every phase reads the same upgraded data");
            Assert.AreEqual(SaveData.CurrentVersion, data.version);
            Assert.IsNotNull(data.character.grantedXpIds);
            Assert.IsEmpty(data.character.grantedXpIds, "v1 stored no XP grant history");
            Assert.AreEqual(EncounterIds.FirstSequence, data.world.nextEncounterSequence);

            // The v1 contents are kept.
            Assert.AreEqual("race.elf", data.character.raceId);
            Assert.AreEqual(3, data.character.level);
            Assert.AreEqual(70, data.character.xp);
            Assert.AreEqual(125, data.inventory.gold);
            Assert.AreEqual(2, data.inventory.items.Count);
            Assert.AreEqual("item.staff", data.inventory.equippedWeaponId);
            Assert.AreEqual("faction.wildborn", data.world.factionId);
            Assert.AreEqual(2, data.world.quests[0].progress);
            Assert.IsTrue(data.player.hasPosition);
            Assert.AreEqual(12.5f, data.player.position.x);
            Assert.AreEqual(0, _character.Resets);

            // The file itself is not rewritten by loading; the next save writes v2.
            StringAssert.Contains("\"version\": 1", File.ReadAllText(SavePath));
            Assert.IsTrue(coordinator.Save());
            Assert.AreEqual(SaveData.CurrentVersion, JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath)).version);
        }

        [Test]
        public void V2_file_keeps_grant_history_and_encounter_sequence()
        {
            _character.Write = d => d.character.grantedXpIds.Add("quest.main_village_threat");
            _world.Write = d => d.world.nextEncounterSequence = 18;
            Assert.IsTrue(Create().Save());
            var json = File.ReadAllText(SavePath);
            StringAssert.Contains("\"version\": " + SaveData.CurrentVersion, json);

            var result = Create().Load();
            Assert.AreEqual(SaveLoadOutcome.Loaded, result.Outcome);
            CollectionAssert.AreEqual(new[] { "quest.main_village_threat" }, _character.Read.character.grantedXpIds);
            Assert.AreEqual(18, _world.Read.world.nextEncounterSequence);
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(SaveData.CurrentVersion + 1)]
        public void Unsupported_version_is_kept_and_starts_safely(int version)
        {
            var json = V1Json().Replace("\"version\": 1", "\"version\": " + version);
            File.WriteAllText(SavePath, json);

            var coordinator = Create();
            Assert.IsFalse(coordinator.HasValidSave());
            var result = coordinator.Load();
            Assert.AreEqual(SaveLoadOutcome.NewGameUnsupportedVersion, result.Outcome);
            Assert.IsNull(_character.Read, "no participant reads an unsupported file");
            Assert.AreEqual(1, _character.Resets);
            Assert.AreEqual(1, _world.Resets);
            Assert.IsNotNull(result.QuarantinedPath);
            Assert.AreEqual(json, File.ReadAllText(result.QuarantinedPath), "the file is kept unchanged for recovery");
        }

        [Test]
        public void Validator_upgrades_and_refuses_like_the_core_rule()
        {
            Assert.AreEqual(SaveFileStatus.Valid, SaveValidator.TryParse(V1Json(), out var data, out _));
            Assert.AreEqual(SaveData.CurrentVersion, data.version);

            var future = V1Json().Replace("\"version\": 1", "\"version\": " + (SaveData.CurrentVersion + 1));
            Assert.AreEqual(SaveFileStatus.UnsupportedVersion, SaveValidator.TryParse(future, out var none, out var reason));
            Assert.IsNull(none);
            StringAssert.Contains("unsupported version", reason);
        }
    }
}

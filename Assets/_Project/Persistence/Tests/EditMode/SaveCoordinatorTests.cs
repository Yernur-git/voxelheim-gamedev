using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Persistence.Tests
{
    internal sealed class FakeParticipant : ISaveParticipant
    {
        private readonly List<string> _log;
        private readonly string _name;

        public FakeParticipant(string name, SaveLoadPhase phase, List<string> log)
        {
            _name = name;
            Phase = phase;
            _log = log;
        }

        public SaveLoadPhase Phase { get; }
        public int Value { get; set; }
        public int Resets { get; private set; }

        public void ResetForNewGame()
        {
            Resets++;
            Value = 0;
            _log.Add("reset:" + _name);
        }

        public void WriteTo(SaveData data)
        {
            _log.Add("write:" + _name);
            data.flags.Add($"{_name}={Value}");
        }

        public void ReadFrom(SaveData data)
        {
            _log.Add("read:" + _name);
            var entry = data.flags.First(f => f.StartsWith(_name + "=", StringComparison.Ordinal));
            Value = int.Parse(entry.Substring(_name.Length + 1));
        }
    }

    /// <summary>Simulates a platform where File.Replace is not supported (some Android runtimes).</summary>
    internal sealed class NoReplaceFileSystem : IFileSystem
    {
        private readonly PhysicalFileSystem _inner = new PhysicalFileSystem();
        public int ReplaceCalls;

        public bool FileExists(string path) => _inner.FileExists(path);
        public string ReadAllText(string path) => _inner.ReadAllText(path);
        public void WriteAllText(string path, string contents) => _inner.WriteAllText(path, contents);
        public void DeleteFile(string path) => _inner.DeleteFile(path);
        public void MoveFile(string sourcePath, string destinationPath) => _inner.MoveFile(sourcePath, destinationPath);
        public void CreateDirectory(string path) => _inner.CreateDirectory(path);

        public void ReplaceFile(string sourcePath, string destinationPath, string backupPath)
        {
            ReplaceCalls++;
            throw new PlatformNotSupportedException("File.Replace is not supported here.");
        }
    }

    public class SaveCoordinatorTests
    {
        private string _dir;
        private List<string> _log;
        private FakeParticipant _character, _inventory, _world, _player, _ui;
        private DateTime _now;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "voxelheim-save-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _log = new List<string>();
            _character = new FakeParticipant("character", SaveLoadPhase.CharacterAndProgression, _log);
            _inventory = new FakeParticipant("inventory", SaveLoadPhase.InventoryAndEquipment, _log);
            _world = new FakeParticipant("world", SaveLoadPhase.WorldAndQuests, _log);
            _player = new FakeParticipant("player", SaveLoadPhase.PlayerState, _log);
            _ui = new FakeParticipant("ui", SaveLoadPhase.Presentation, _log);
            _now = new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private SaveCoordinator Create(IFileSystem fs = null)
        {
            // Registered out of order on purpose.
            var participants = new ISaveParticipant[] { _ui, _player, _inventory, _world, _character };
            return new SaveCoordinator(fs ?? new PhysicalFileSystem(), _dir, participants, utcNow: () => _now);
        }

        private string SavePath => Path.Combine(_dir, SaveCoordinator.DefaultFileName);

        [Test]
        public void Participants_are_sorted_by_phase()
        {
            var order = Create().Participants.Select(p => p.Phase).ToArray();
            CollectionAssert.AreEqual(new[]
            {
                SaveLoadPhase.CharacterAndProgression, SaveLoadPhase.InventoryAndEquipment, SaveLoadPhase.WorldAndQuests,
                SaveLoadPhase.PlayerState, SaveLoadPhase.Presentation,
            }, order);
        }

        [Test]
        public void Round_trip_restores_every_section_in_load_order()
        {
            var coordinator = Create();
            _character.Value = 3;
            _inventory.Value = 125;
            _world.Value = 2;
            _player.Value = 55;
            _ui.Value = 1;
            Assert.IsTrue(coordinator.Save());
            Assert.IsTrue(File.Exists(SavePath));
            Assert.IsFalse(File.Exists(SavePath + SafeFileWriter.TempSuffix), "temp file must be gone");
            Assert.IsTrue(coordinator.HasValidSave());

            foreach (var p in new[] { _character, _inventory, _world, _player, _ui }) p.Value = -1;
            _log.Clear();

            var result = Create().Load();
            Assert.AreEqual(SaveLoadOutcome.Loaded, result.Outcome);
            Assert.IsFalse(result.IsNewGame);
            CollectionAssert.AreEqual(new[] { "read:character", "read:inventory", "read:world", "read:player", "read:ui" }, _log);
            Assert.AreEqual(3, _character.Value);
            Assert.AreEqual(125, _inventory.Value);
            Assert.AreEqual(2, _world.Value);
            Assert.AreEqual(55, _player.Value);
            Assert.AreEqual(1, _ui.Value);

            var json = File.ReadAllText(SavePath);
            var data = JsonUtility.FromJson<SaveData>(json);
            Assert.AreEqual(SaveData.CurrentVersion, data.version);
            Assert.IsFalse(string.IsNullOrEmpty(data.savedAtUtc));
        }

        [Test]
        public void Missing_file_starts_a_new_game()
        {
            var coordinator = Create();
            Assert.IsFalse(coordinator.HasValidSave());

            var result = coordinator.Load();
            Assert.AreEqual(SaveLoadOutcome.NewGameNoSave, result.Outcome);
            Assert.IsTrue(result.IsNewGame);
            Assert.AreEqual(1, _character.Resets);
            Assert.AreEqual(1, _ui.Resets);
            Assert.IsFalse(_log.Any(l => l.StartsWith("read:", StringComparison.Ordinal)));
        }

        [Test]
        public void Corrupt_file_is_kept_aside_and_a_new_game_starts()
        {
            File.WriteAllText(SavePath, "{ \"version\": 1, \"inventory\": { broken json");
            var coordinator = Create();
            Assert.IsFalse(coordinator.HasValidSave());

            var result = coordinator.Load();
            Assert.AreEqual(SaveLoadOutcome.NewGameCorruptSave, result.Outcome);
            Assert.IsNotNull(result.QuarantinedPath);
            StringAssert.Contains(".corrupt-20261208-103000", result.QuarantinedPath);
            Assert.IsTrue(File.Exists(result.QuarantinedPath), "the broken file is kept for recovery");
            Assert.AreEqual("{ \"version\": 1, \"inventory\": { broken json", File.ReadAllText(result.QuarantinedPath));
            Assert.IsFalse(File.Exists(SavePath));
            Assert.AreEqual(1, _inventory.Resets);

            // The next save works normally and does not touch the kept copy.
            Assert.IsTrue(coordinator.Save());
            Assert.IsTrue(File.Exists(result.QuarantinedPath));
            Assert.IsTrue(coordinator.HasValidSave());
        }

        [TestCase("")]
        [TestCase("not json at all")]
        [TestCase("{}")]
        [TestCase("{\"version\":1}")]
        [TestCase("{\"version\":1,\"savedAtUtc\":\"x\",\"inventory\":{\"gold\":-5}}")]
        public void Invalid_contents_are_treated_as_corrupt(string contents)
        {
            File.WriteAllText(SavePath, contents);
            var result = Create().Load();
            Assert.AreEqual(SaveLoadOutcome.NewGameCorruptSave, result.Outcome);
            Assert.IsTrue(File.Exists(result.QuarantinedPath));
        }

        [Test]
        public void Unsupported_version_is_kept_and_a_new_game_starts()
        {
            var future = new SaveData { version = SaveData.CurrentVersion + 1, savedAtUtc = "2030-01-01T00:00:00Z" };
            File.WriteAllText(SavePath, JsonUtility.ToJson(future));

            var coordinator = Create();
            Assert.IsFalse(coordinator.HasValidSave());
            var result = coordinator.Load();
            Assert.AreEqual(SaveLoadOutcome.NewGameUnsupportedVersion, result.Outcome);
            Assert.IsTrue(File.Exists(result.QuarantinedPath));
            Assert.AreEqual(1, _world.Resets);
        }

        [Test]
        public void Corrupt_file_with_valid_backup_loads_the_backup()
        {
            var coordinator = Create();
            _inventory.Value = 10;
            coordinator.Save();
            _inventory.Value = 20;
            coordinator.Save(); // .bak now holds the "10" save
            Assert.IsTrue(File.Exists(coordinator.BackupPath));
            File.WriteAllText(SavePath, "garbage");

            var result = coordinator.Load();
            Assert.AreEqual(SaveLoadOutcome.LoadedFromBackup, result.Outcome);
            Assert.AreEqual(10, _inventory.Value);
            Assert.IsTrue(File.Exists(result.QuarantinedPath));
        }

        [Test]
        public void Save_falls_back_to_delete_and_move_when_replace_is_unsupported()
        {
            var fs = new NoReplaceFileSystem();
            var coordinator = Create(fs);
            _inventory.Value = 1;
            Assert.IsTrue(coordinator.Save());
            _inventory.Value = 2;
            Assert.IsTrue(coordinator.Save());

            Assert.AreEqual(1, fs.ReplaceCalls);
            Assert.IsFalse(File.Exists(SavePath + SafeFileWriter.TempSuffix));
            StringAssert.Contains("inventory=2", File.ReadAllText(SavePath));
            StringAssert.Contains("inventory=1", File.ReadAllText(coordinator.BackupPath));

            _inventory.Value = 0;
            Assert.AreEqual(SaveLoadOutcome.Loaded, coordinator.Load().Outcome);
            Assert.AreEqual(2, _inventory.Value);
        }

        [Test]
        public void Reset_for_new_game_runs_in_phase_order()
        {
            Create().ResetForNewGame();
            CollectionAssert.AreEqual(new[] { "reset:character", "reset:inventory", "reset:world", "reset:player", "reset:ui" }, _log);
        }
    }

    public class SettingsStoreTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "voxelheim-settings-tests-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void Missing_file_gives_defaults()
        {
            var data = new SettingsStore(new PhysicalFileSystem(), _dir).Load("en");
            Assert.AreEqual("en", data.language);
            Assert.AreEqual(SettingsData.DefaultVolume, data.musicVolume);
            Assert.AreEqual(SettingsData.DefaultVolume, data.sfxVolume);
        }

        [Test]
        public void Settings_round_trip_in_their_own_file()
        {
            var store = new SettingsStore(new PhysicalFileSystem(), _dir);
            Assert.IsTrue(store.Save(new SettingsData { language = "kk", musicVolume = 0.3f, sfxVolume = 0.65f }));
            StringAssert.EndsWith(SettingsStore.DefaultFileName, store.FilePath);
            Assert.AreNotEqual(SaveCoordinator.DefaultFileName, Path.GetFileName(store.FilePath));

            var loaded = new SettingsStore(new PhysicalFileSystem(), _dir).Load("en");
            Assert.AreEqual("kk", loaded.language);
            Assert.AreEqual(0.3f, loaded.musicVolume, 0.0001f);
            Assert.AreEqual(0.65f, loaded.sfxVolume, 0.0001f);
        }

        [Test]
        public void Out_of_range_volumes_are_clamped()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, SettingsStore.DefaultFileName), "{\"version\":1,\"language\":\"ru\",\"musicVolume\":5,\"sfxVolume\":-2}");
            var loaded = new SettingsStore(new PhysicalFileSystem(), _dir).Load("en");
            Assert.AreEqual("ru", loaded.language);
            Assert.AreEqual(1f, loaded.musicVolume);
            Assert.AreEqual(0f, loaded.sfxVolume);
        }

        [Test]
        public void Corrupt_settings_give_defaults_and_are_kept()
        {
            Directory.CreateDirectory(_dir);
            var path = Path.Combine(_dir, SettingsStore.DefaultFileName);
            File.WriteAllText(path, "### not json");
            var loaded = new SettingsStore(new PhysicalFileSystem(), _dir).Load("ru");
            Assert.AreEqual("ru", loaded.language);
            Assert.AreEqual(SettingsData.DefaultVolume, loaded.musicVolume);
            Assert.IsFalse(File.Exists(path));
            Assert.AreEqual(1, Directory.GetFiles(_dir, SettingsStore.DefaultFileName + ".corrupt-*").Length);
        }
    }
}

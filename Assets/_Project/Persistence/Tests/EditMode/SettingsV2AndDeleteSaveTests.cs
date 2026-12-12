using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Voxelheim.Core;

namespace Voxelheim.Persistence.Tests
{
    /// <summary>Settings file v2 (graphics, FPS, controls, master volume) and its upgrade from v1.</summary>
    public class SettingsV2Tests
    {
        private string _dir;

        [SetUp]
        public void SetUp() => _dir = Path.Combine(Path.GetTempPath(), "voxelheim-settings-v2-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private SettingsData LoadFile(string json)
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, SettingsStore.DefaultFileName), json);
            return new SettingsStore(new PhysicalFileSystem(), _dir).Load("en");
        }

        [Test]
        public void V1_file_is_upgraded_and_keeps_language_and_volumes()
        {
            var data = LoadFile("{\"version\":1,\"language\":\"kk\",\"musicVolume\":0.4,\"sfxVolume\":0.55}");
            Assert.AreEqual(SettingsData.CurrentVersion, data.version);
            Assert.AreEqual("kk", data.language);
            Assert.AreEqual(0.4f, data.musicVolume, 0.0001f);
            Assert.AreEqual(0.55f, data.sfxVolume, 0.0001f);
            Assert.AreEqual(SettingsData.DefaultMasterVolume, data.masterVolume);
            Assert.AreEqual(SettingsData.PlatformDefault, data.graphicsPreset);
            Assert.AreEqual(SettingsData.PlatformDefault, data.fpsLimit);
            Assert.AreEqual(SettingsData.PlatformDefault, data.shadowQuality);
            Assert.AreEqual(SettingsData.PlatformDefault, data.effectsQuality);
            Assert.AreEqual(ControlSettings.DefaultCameraSensitivity, data.cameraSensitivity, 0.0001f);
            Assert.AreEqual(ControlSettings.DefaultButtonScale, data.buttonScale, 0.0001f);
        }

        [Test]
        public void V2_values_round_trip()
        {
            var store = new SettingsStore(new PhysicalFileSystem(), _dir);
            Assert.IsTrue(store.Save(new SettingsData
            {
                language = "ru", masterVolume = 0.5f, graphicsPreset = SettingsData.GraphicsLow, fpsLimit = SettingsData.Fps30,
                shadowQuality = SettingsData.ShadowsOff, effectsQuality = GraphicsQuality.EffectsMedium,
                cameraSensitivity = ControlSettings.MaxCameraSensitivity, buttonScale = ControlSettings.MinButtonScale,
            }));

            var loaded = new SettingsStore(new PhysicalFileSystem(), _dir).Load("en");
            Assert.AreEqual(SettingsData.CurrentVersion, loaded.version);
            Assert.AreEqual(0.5f, loaded.masterVolume, 0.0001f);
            Assert.AreEqual(SettingsData.GraphicsLow, loaded.graphicsPreset);
            Assert.AreEqual(SettingsData.Fps30, loaded.fpsLimit);
            Assert.AreEqual(SettingsData.ShadowsOff, loaded.shadowQuality);
            Assert.AreEqual(GraphicsQuality.EffectsMedium, loaded.effectsQuality);
            Assert.AreEqual(ControlSettings.MaxCameraSensitivity, loaded.cameraSensitivity, 0.0001f);
            Assert.AreEqual(ControlSettings.MinButtonScale, loaded.buttonScale, 0.0001f);
        }

        [Test]
        public void Out_of_range_v2_values_are_sanitized()
        {
            var data = LoadFile("{\"version\":2,\"language\":\"en\",\"masterVolume\":3,\"graphicsPreset\":9,\"fpsLimit\":45," +
                                "\"shadowQuality\":-7,\"effectsQuality\":5,\"cameraSensitivity\":1000,\"buttonScale\":0}");
            Assert.AreEqual(1f, data.masterVolume);
            Assert.AreEqual(SettingsData.GraphicsHigh, data.graphicsPreset);
            Assert.AreEqual(SettingsData.PlatformDefault, data.fpsLimit, "unknown FPS limits fall back to the platform default");
            Assert.AreEqual(0, data.shadowQuality);
            Assert.AreEqual(GraphicsQuality.EffectsHigh, data.effectsQuality);
            Assert.AreEqual(ControlSettings.MaxCameraSensitivity, data.cameraSensitivity, 0.0001f);
            Assert.AreEqual(ControlSettings.MinButtonScale, data.buttonScale, 0.0001f);
        }

        [Test]
        public void Platform_defaults_are_medium_and_60_fps_on_phones_and_high_on_pc()
        {
            var data = new SettingsData();
            Assert.AreEqual(SettingsData.GraphicsMedium, data.EffectiveGraphicsPreset(true));
            Assert.AreEqual(SettingsData.GraphicsHigh, data.EffectiveGraphicsPreset(false));
            Assert.AreEqual(SettingsData.Fps60, data.EffectiveFpsLimit(true));
            Assert.AreEqual(SettingsData.Fps60, data.EffectiveFpsLimit(false));
            Assert.AreEqual(SettingsData.GraphicsMedium, data.EffectiveShadowQuality(true), "shadows follow the preset");

            data.fpsLimit = SettingsData.FpsUnlimited;
            Assert.AreEqual(SettingsData.Fps60, data.EffectiveFpsLimit(true), "unlimited is a PC option");
            Assert.AreEqual(SettingsData.FpsUnlimited, data.EffectiveFpsLimit(false));
        }

        [Test]
        public void Graphics_tier_sets_the_detail_density()
        {
            Assert.AreEqual(0f, GraphicsQuality.DetailDensityForTier(SettingsData.GraphicsLow));
            Assert.AreEqual(1f, GraphicsQuality.DetailDensityForTier(SettingsData.GraphicsMedium));
            Assert.AreEqual(1f, GraphicsQuality.DetailDensityForTier(SettingsData.GraphicsHigh));

            var changes = 0;
            void OnChanged() => changes++;
            GraphicsQuality.Changed += OnChanged;
            try
            {
                GraphicsQuality.Apply(GraphicsQuality.EffectsLow, 0f);
                Assert.AreEqual(0f, GraphicsQuality.DetailDensity);
                Assert.AreEqual(GraphicsQuality.EffectsLow, GraphicsQuality.EffectsQuality);
                Assert.AreEqual(1, changes);
            }
            finally
            {
                GraphicsQuality.Changed -= OnChanged;
                GraphicsQuality.ResetToDefaults();
            }
        }
    }

    /// <summary>Settings → Save → Delete save, and broken save files never crash the game.</summary>
    public class SaveDeletionTests
    {
        private string _dir;
        private List<string> _log;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "voxelheim-save-delete-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _log = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private SaveCoordinator Create()
        {
            var participants = new ISaveParticipant[]
            {
                new FakeParticipant("inventory", SaveLoadPhase.InventoryAndEquipment, _log),
                new FakeParticipant("character", SaveLoadPhase.CharacterAndProgression, _log),
            };
            return new SaveCoordinator(new PhysicalFileSystem(), _dir, participants);
        }

        private string SavePath => Path.Combine(_dir, SaveCoordinator.DefaultFileName);

        [Test]
        public void Delete_removes_the_save_and_its_backup_but_keeps_quarantined_copies()
        {
            var coordinator = Create();
            Assert.IsFalse(coordinator.HasAnySaveFile());
            Assert.IsTrue(coordinator.Save());
            Assert.IsTrue(coordinator.Save(), "the second save leaves a backup");
            var quarantined = SavePath + ".corrupt-20260101-000000";
            File.WriteAllText(quarantined, "old broken file");
            Assert.IsTrue(coordinator.HasAnySaveFile());
            Assert.IsTrue(coordinator.HasValidSave());

            Assert.IsTrue(coordinator.DeleteSave());
            Assert.IsFalse(coordinator.HasAnySaveFile());
            Assert.IsFalse(coordinator.HasValidSave());
            Assert.IsTrue(File.Exists(quarantined), "quarantined copies are kept for recovery");
            Assert.AreEqual(SaveLoadOutcome.NewGameNoSave, coordinator.Load().Outcome);
        }

        [Test]
        public void Deleting_when_there_is_no_save_is_harmless()
        {
            var coordinator = Create();
            Assert.IsTrue(coordinator.DeleteSave());
            Assert.IsFalse(coordinator.HasAnySaveFile());
        }

        [Test]
        public void A_broken_file_counts_as_a_save_file_but_not_as_a_valid_save()
        {
            File.WriteAllText(SavePath, "{ broken");
            var coordinator = Create();
            Assert.IsTrue(coordinator.HasAnySaveFile(), "Delete save can still remove it");
            Assert.IsFalse(coordinator.HasValidSave(), "Continue stays hidden");
        }

        [Test]
        public void A_truncated_save_starts_a_new_game_and_is_kept_aside()
        {
            var coordinator = Create();
            Assert.IsTrue(coordinator.Save());
            var json = File.ReadAllText(SavePath);
            File.WriteAllText(SavePath, json.Substring(0, json.Length / 2)); // e.g. the app was killed while writing
            File.Delete(coordinator.BackupPath);

            var reloaded = Create();
            Assert.IsFalse(reloaded.HasValidSave());
            var result = reloaded.Load();
            Assert.AreEqual(SaveLoadOutcome.NewGameCorruptSave, result.Outcome);
            Assert.IsTrue(File.Exists(result.QuarantinedPath));
            Assert.IsTrue(_log.Contains("reset:inventory"));
            Assert.IsFalse(_log.Any(l => l.StartsWith("read:", StringComparison.Ordinal)));
        }
    }
}

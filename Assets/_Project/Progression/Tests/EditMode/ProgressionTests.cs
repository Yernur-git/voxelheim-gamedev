using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Voxelheim.Core;

namespace Voxelheim.Progression.Tests
{
    internal static class Fixtures
    {
        public static readonly int[] Thresholds = { 100, 150, 200, 250, 300, 350, 400, 450, 500 };
        public static readonly StatBlock Gain = new StatBlock(10f, 5f, 1f, 1f, 0f, 1f);

        public static List<RaceInfo> Races()
        {
            return new List<RaceInfo>
            {
                new RaceInfo("race.human", "race.human.name", new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f)),
                new RaceInfo("race.elf", "race.elf.name", new CharacterStats(80f, 150f, 12f, 25f, 1.2f, 5f)),
                new RaceInfo("race.orc", "race.orc.name", new CharacterStats(130f, 60f, 20f, 8f, 0.85f, 15f)),
            };
        }

        public static ProgressionState NewState()
        {
            return new ProgressionState(Races(), new LevelCurve(Thresholds, Gain), FactionModifiers.CreateDefault());
        }
    }

    internal sealed class FakeFactionState : IFactionState
    {
        private string _id;
        public string FactionId => _id;
        public event Action<string> FactionChanged;

        public void Set(string id)
        {
            _id = id;
            FactionChanged?.Invoke(id);
        }

        public int ListenerCount => FactionChanged?.GetInvocationList().Length ?? 0;
    }

    public class RaceDataTests
    {
        // Docs/STORY_AND_CONTENT.md "Races" (stage 4): equal powers, the race damage difference is only the bonus.
        private static readonly (string id, string file, float hp, float mp, float phys, float mag, float speed, float def, float physBonus, float magBonus)[] Gdd =
        {
            ("race.human", "race_human", 100f, 100f, 15f, 15f, 1.00f, 10f, 0f, 0f),
            ("race.elf", "race_elf", 80f, 150f, 15f, 15f, 1.20f, 5f, -0.2f, 0.2f),
            ("race.orc", "race_orc", 130f, 60f, 15f, 15f, 0.85f, 15f, 0.2f, -0.2f),
        };

        [Test]
        public void Race_assets_match_the_GDD_table()
        {
            foreach (var r in Gdd)
            {
                var asset = AssetDatabase.LoadAssetAtPath<RaceDefinition>($"Assets/_Project/Progression/Data/Races/{r.file}.asset");
                Assert.IsNotNull(asset, r.file);
                Assert.AreEqual(r.id, asset.Id);
                Assert.IsTrue(asset.HasValidId, r.id);
                Assert.AreEqual(r.id + ".name", asset.NameKey);
                Assert.AreEqual(r.id + ".desc", asset.DescriptionKey);
                var s = asset.BaseStats;
                Assert.AreEqual(r.hp, s.MaxHealth, 1e-4f, r.id + " HP");
                Assert.AreEqual(r.mp, s.MaxMana, 1e-4f, r.id + " MP");
                Assert.AreEqual(r.phys, s.PhysicalPower, 1e-4f, r.id + " physical");
                Assert.AreEqual(r.mag, s.MagicPower, 1e-4f, r.id + " magic");
                Assert.AreEqual(r.speed, s.MoveSpeedMultiplier, 1e-4f, r.id + " speed");
                Assert.AreEqual(r.def, s.Defense, 1e-4f, r.id + " defense");
                Assert.AreEqual(r.physBonus, s.PhysicalDamageBonus, 1e-4f, r.id + " physical damage bonus");
                Assert.AreEqual(r.magBonus, s.MagicDamageBonus, 1e-4f, r.id + " magic damage bonus");
            }
        }

        [Test]
        public void New_character_starts_at_level_1_with_race_base_stats()
        {
            var state = Fixtures.NewState();
            Assert.IsTrue(state.TryStartNewCharacter("race.orc"));
            var s = state.CurrentStats;
            Assert.AreEqual(130f, s.MaxHealth);
            Assert.AreEqual(60f, s.MaxMana);
            Assert.AreEqual(20f, s.PhysicalPower);
            Assert.AreEqual(8f, s.MagicPower);
            Assert.AreEqual(0.85f, s.MoveSpeedMultiplier, 1e-6f);
            Assert.AreEqual(15f, s.Defense);
            Assert.AreEqual(1, state.Snapshot.Level);
            Assert.AreEqual("race.orc", state.Snapshot.RaceId);
            Assert.AreEqual(3, state.Races.Count);
        }

        [Test]
        public void Unknown_race_is_rejected_and_changes_nothing()
        {
            var state = Fixtures.NewState();
            state.TryStartNewCharacter("race.elf");
            Assert.IsFalse(state.TryStartNewCharacter("race.dwarf"));
            Assert.IsFalse(state.TryStartNewCharacter(null));
            Assert.AreEqual("race.elf", state.RaceId);
        }
    }

    public class FactionModifierTests
    {
        [Test]
        public void Iron_order_adds_15_percent_defense_only()
        {
            var base_ = new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f);
            var s = FactionModifiers.CreateDefault().Apply(base_, "faction.iron_order");
            Assert.AreEqual(11.5f, s.Defense, 1e-4f);
            Assert.AreEqual(15f, s.PhysicalPower);
            Assert.AreEqual(15f, s.MagicPower);
            Assert.AreEqual(100f, s.MaxHealth);
            Assert.AreEqual(100f, s.MaxMana);
            Assert.AreEqual(1f, s.MoveSpeedMultiplier);
        }

        [Test]
        public void Wildborn_adds_15_percent_to_physical_and_magic_power_only()
        {
            var base_ = new CharacterStats(80f, 150f, 12f, 25f, 1.2f, 5f);
            var s = FactionModifiers.CreateDefault().Apply(base_, "faction.wildborn");
            Assert.AreEqual(13.8f, s.PhysicalPower, 1e-4f);
            Assert.AreEqual(28.75f, s.MagicPower, 1e-4f);
            Assert.AreEqual(5f, s.Defense);
            Assert.AreEqual(80f, s.MaxHealth);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("faction.unknown")]
        public void No_or_unknown_faction_changes_nothing(string factionId)
        {
            var base_ = new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f);
            var s = FactionModifiers.CreateDefault().Apply(base_, factionId);
            Assert.IsTrue(ProgressionState.SameStats(base_, s));
        }

        [Test]
        public void Faction_asset_has_the_two_factions()
        {
            var table = AssetDatabase.LoadAssetAtPath<FactionModifierTable>("Assets/_Project/Progression/Data/FactionModifiers.asset");
            Assert.IsNotNull(table);
            var lookup = table.CreateLookup();
            Assert.IsTrue(lookup.TryGet("faction.iron_order", out var iron));
            Assert.AreEqual(1.15f, iron.defenseMultiplier, 1e-5f);
            Assert.AreEqual(1f, iron.damageMultiplier, 1e-5f);
            Assert.IsTrue(lookup.TryGet("faction.wildborn", out var wild));
            Assert.AreEqual(1f, wild.defenseMultiplier, 1e-5f);
            Assert.AreEqual(1.15f, wild.damageMultiplier, 1e-5f);
        }
    }

    public class LevelAndXpTests
    {
        [Test]
        public void Level_table_asset_has_cap_10_and_increasing_thresholds()
        {
            var table = AssetDatabase.LoadAssetAtPath<LevelTable>("Assets/_Project/Progression/Data/LevelTable.asset");
            Assert.IsNotNull(table);
            var curve = table.CreateCurve();
            Assert.AreEqual(10, curve.MaxLevel);
            for (var level = 1; level < curve.MaxLevel; level++)
            {
                Assert.Greater(curve.XpToNext(level), 0);
                if (level > 1) Assert.Greater(curve.XpToNext(level), curve.XpToNext(level - 1));
            }

            Assert.AreEqual(0, curve.XpToNext(10));
            Assert.AreEqual(2700, curve.TotalXpForLevel(10));
        }

        [Test]
        public void Xp_below_threshold_stays_in_level()
        {
            var state = Fixtures.NewState();
            Assert.IsTrue(state.TryGrantXp(99, "quest.a"));
            Assert.AreEqual(1, state.Snapshot.Level);
            Assert.AreEqual(99, state.Snapshot.Xp);
            Assert.AreEqual(100, state.Snapshot.XpToNextLevel);
        }

        [Test]
        public void Exact_threshold_levels_up_with_zero_leftover()
        {
            var state = Fixtures.NewState();
            state.TryGrantXp(100, "a");
            Assert.AreEqual(2, state.Snapshot.Level);
            Assert.AreEqual(0, state.Snapshot.Xp);
            Assert.AreEqual(150, state.Snapshot.XpToNextLevel);
        }

        [Test]
        public void One_big_grant_gives_several_levels_in_order()
        {
            var state = Fixtures.NewState();
            var levels = new List<int>();
            var progressionEvents = 0;
            state.LeveledUp += l => levels.Add(l);
            state.ProgressionChanged += _ => progressionEvents++;

            Assert.IsTrue(state.TryGrantXp(100 + 150 + 200 + 30, "boss"));

            Assert.AreEqual(4, state.Snapshot.Level);
            Assert.AreEqual(30, state.Snapshot.Xp);
            Assert.AreEqual(250, state.Snapshot.XpToNextLevel);
            CollectionAssert.AreEqual(new[] { 2, 3, 4 }, levels);
            Assert.AreEqual(1, progressionEvents);
        }

        [Test]
        public void Level_cap_stops_at_10_and_discards_extra_xp()
        {
            var state = Fixtures.NewState();
            var levelUps = 0;
            state.LeveledUp += _ => levelUps++;
            Assert.IsTrue(state.TryGrantXp(1_000_000, "huge"));
            Assert.AreEqual(10, state.Snapshot.Level);
            Assert.AreEqual(0, state.Snapshot.Xp);
            Assert.AreEqual(0, state.Snapshot.XpToNextLevel);
            Assert.IsTrue(state.Snapshot.IsMaxLevel);
            Assert.AreEqual(9, levelUps);

            Assert.IsTrue(state.TryGrantXp(500, "after_cap"));
            Assert.AreEqual(10, state.Snapshot.Level);
            Assert.AreEqual(0, state.Snapshot.Xp);
            Assert.AreEqual(9, levelUps);
            Assert.IsFalse(state.TryGrantXp(int.MaxValue, "after_cap"), "the grant ID is still recorded at the cap");
        }

        [Test]
        public void Int_max_grant_does_not_overflow()
        {
            var state = Fixtures.NewState();
            state.TryGrantXp(50, "a");
            Assert.IsTrue(state.TryGrantXp(int.MaxValue, "b"));
            Assert.AreEqual(10, state.Snapshot.Level);
        }

        [Test]
        public void Stats_at_level_add_deterministic_gains()
        {
            var state = Fixtures.NewState();
            state.TryStartNewCharacter("race.human");
            state.TryGrantXp(100 + 150, "x"); // level 3
            var s = state.CurrentStats;
            Assert.AreEqual(120f, s.MaxHealth);
            Assert.AreEqual(110f, s.MaxMana);
            Assert.AreEqual(17f, s.PhysicalPower);
            Assert.AreEqual(17f, s.MagicPower);
            Assert.AreEqual(1f, s.MoveSpeedMultiplier);
            Assert.AreEqual(12f, s.Defense);
        }
    }

    public class IdempotentGrantTests
    {
        [Test]
        public void Same_grant_id_is_counted_once()
        {
            var state = Fixtures.NewState();
            Assert.IsTrue(state.TryGrantXp(40, "spawn.forest_edge#1"));
            Assert.IsFalse(state.TryGrantXp(40, "spawn.forest_edge#1"));
            Assert.IsFalse(state.TryGrantXp(999, "spawn.forest_edge#1"));
            Assert.AreEqual(40, state.Snapshot.Xp);
            Assert.IsTrue(state.HasGranted("spawn.forest_edge#1"));
            Assert.IsTrue(state.TryGrantXp(40, "spawn.forest_edge#2"));
            Assert.AreEqual(80, state.Snapshot.Xp);
        }

        [TestCase(0, "a")]
        [TestCase(-5, "a")]
        [TestCase(10, null)]
        [TestCase(10, "")]
        public void Invalid_grants_are_rejected_without_recording(int amount, string grantId)
        {
            var state = Fixtures.NewState();
            Assert.IsFalse(state.TryGrantXp(amount, grantId));
            Assert.AreEqual(0, state.Snapshot.Xp);
            if (!string.IsNullOrEmpty(grantId)) Assert.IsTrue(state.TryGrantXp(10, grantId), "a rejected grant must not burn its ID");
        }

        [Test]
        public void New_character_resets_level_and_grant_history()
        {
            var state = Fixtures.NewState();
            state.TryGrantXp(300, "q");
            state.TryStartNewCharacter("race.elf");
            Assert.AreEqual(1, state.Snapshot.Level);
            Assert.AreEqual(0, state.Snapshot.Xp);
            Assert.IsTrue(state.TryGrantXp(10, "q"));
        }
    }

    public class StatsRecomputeTests
    {
        [Test]
        public void Level_up_raises_StatsChanged_with_new_stats()
        {
            var state = Fixtures.NewState();
            var received = new List<CharacterStats>();
            state.StatsChanged += s => received.Add(s);
            state.TryGrantXp(50, "a");
            Assert.AreEqual(0, received.Count, "no level-up, no stat change");
            state.TryGrantXp(50, "b");
            Assert.AreEqual(1, received.Count);
            Assert.AreEqual(110f, received[0].MaxHealth);
            Assert.AreEqual(110f, state.CurrentStats.MaxHealth);
        }

        [Test]
        public void Faction_change_recomputes_stats_once_per_real_change()
        {
            var state = Fixtures.NewState();
            var faction = new FakeFactionState();
            var events = 0;
            state.StatsChanged += _ => events++;

            state.BindFactionSource(faction);
            Assert.AreEqual(0, events, "binding with no faction changes nothing");
            faction.Set("faction.iron_order");
            Assert.AreEqual(1, events);
            Assert.AreEqual(11.5f, state.CurrentStats.Defense, 1e-4f);
            faction.Set("faction.iron_order");
            Assert.AreEqual(1, events, "same faction again");
            faction.Set("faction.wildborn");
            Assert.AreEqual(2, events);
            Assert.AreEqual(10f, state.CurrentStats.Defense, 1e-4f);
            Assert.AreEqual(17.25f, state.CurrentStats.PhysicalPower, 1e-4f);

            state.UnbindFactionSource();
            Assert.AreEqual(0, faction.ListenerCount);
        }

        [Test]
        public void Binding_reads_an_already_chosen_faction()
        {
            var faction = new FakeFactionState();
            faction.Set("faction.iron_order");
            var state = Fixtures.NewState();
            state.BindFactionSource(faction);
            Assert.AreEqual("faction.iron_order", state.FactionId);
            Assert.AreEqual(11.5f, state.CurrentStats.Defense, 1e-4f);
        }

        [Test]
        public void Faction_bonus_applies_after_level_gains()
        {
            var state = Fixtures.NewState();
            state.SetFaction("faction.iron_order");
            state.TryGrantXp(100, "a"); // level 2: defense 10 + 1 = 11, × 1.15
            Assert.AreEqual(12.65f, state.CurrentStats.Defense, 1e-4f);
        }
    }

    public class ProgressionSaveTests
    {
        [Test]
        public void Character_section_round_trips_through_JsonUtility()
        {
            var a = Fixtures.NewState();
            a.TryStartNewCharacter("race.elf");
            a.TryGrantXp(100 + 150 + 200 + 30, "x"); // level 4, 30 xp
            var data = new SaveData();
            a.WriteTo(data);
            Assert.AreEqual("race.elf", data.character.raceId);
            Assert.AreEqual(4, data.character.level);
            Assert.AreEqual(30, data.character.xp);

            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            var b = Fixtures.NewState();
            var statsEvents = 0;
            b.StatsChanged += _ => statsEvents++;
            b.ReadFrom(copy);

            Assert.AreEqual(a.Snapshot.RaceId, b.Snapshot.RaceId);
            Assert.AreEqual(a.Snapshot.Level, b.Snapshot.Level);
            Assert.AreEqual(a.Snapshot.Xp, b.Snapshot.Xp);
            Assert.AreEqual(a.Snapshot.XpToNextLevel, b.Snapshot.XpToNextLevel);
            Assert.IsTrue(ProgressionState.SameStats(a.CurrentStats, b.CurrentStats));
            Assert.AreEqual(1, statsEvents);
            Assert.AreEqual(SaveLoadPhase.CharacterAndProgression, b.Phase);
        }

        [Test]
        public void Bad_save_values_fall_back_safely()
        {
            var data = new SaveData();
            data.character.raceId = "race.dragon";
            data.character.level = 99;
            data.character.xp = -50;
            var state = Fixtures.NewState();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("unknown race"));
            state.ReadFrom(data);
            Assert.AreEqual("race.human", state.Snapshot.RaceId);
            Assert.AreEqual(10, state.Snapshot.Level);
            Assert.AreEqual(0, state.Snapshot.Xp);

            data.character.raceId = "race.orc";
            data.character.level = 0;
            data.character.xp = 5000;
            state.ReadFrom(data);
            Assert.AreEqual(1, state.Snapshot.Level);
            Assert.AreEqual(99, state.Snapshot.Xp, "XP is kept inside the level");
        }

        private static SaveData RoundTrip(SaveData data)
        {
            return JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
        }

        [Test]
        public void Quest_grant_is_saved_and_refused_after_a_json_round_trip()
        {
            var a = Fixtures.NewState();
            Assert.IsTrue(a.TryGrantXp(120, "quest.clear_ruins"));
            var data = new SaveData();
            a.WriteTo(data);
            CollectionAssert.AreEqual(new[] { "quest.clear_ruins" }, data.character.grantedXpIds);
            Assert.AreEqual(SaveData.CurrentVersion, data.version);

            var loaded = RoundTrip(data);
            Assert.IsTrue(loaded.TryUpgradeToCurrentVersion());
            var b = Fixtures.NewState();
            b.ReadFrom(loaded);

            Assert.IsTrue(b.HasGranted("quest.clear_ruins"));
            Assert.IsFalse(b.TryGrantXp(120, "quest.clear_ruins"), "a quest reward is never granted twice, even after loading");
            Assert.AreEqual(2, b.Snapshot.Level);
            Assert.AreEqual(20, b.Snapshot.Xp, "the refused grant changed nothing");
            Assert.IsTrue(b.TryGrantXp(5, "quest.next"), "other grants still work");
        }

        [Test]
        public void Encounter_grants_are_not_written_to_the_save()
        {
            var a = Fixtures.NewState();
            Assert.IsTrue(a.TryGrantXp(25, "spawn.forest_edge#17"));
            Assert.IsTrue(a.TryGrantXp(45, "floor.ruins_1.guard_2#18"));
            Assert.IsTrue(a.TryGrantXp(10, "quest.wolves"));
            var data = new SaveData();
            a.WriteTo(data);

            CollectionAssert.AreEqual(new[] { "quest.wolves" }, data.character.grantedXpIds);
            Assert.AreEqual(80, data.character.xp, "their XP is kept, only the IDs are not stored");
            var json = JsonUtility.ToJson(data);
            StringAssert.DoesNotContain("spawn.forest_edge#17", json);
            StringAssert.DoesNotContain("floor.ruins_1.guard_2#18", json);
        }

        [Test]
        public void Granted_ids_are_written_sorted_and_the_file_is_stable()
        {
            var a = Fixtures.NewState();
            foreach (var id in new[] { "quest.wolves", "reward.chest_3", "quest.clear_ruins", "spawn.x#1", "quest.Apple" })
            {
                Assert.IsTrue(a.TryGrantXp(1, id));
            }

            var first = new SaveData { savedAtUtc = "t" };
            a.WriteTo(first);
            CollectionAssert.AreEqual(new[] { "quest.Apple", "quest.clear_ruins", "quest.wolves", "reward.chest_3" }, first.character.grantedXpIds);

            var b = Fixtures.NewState();
            b.ReadFrom(RoundTrip(first));
            var second = new SaveData { savedAtUtc = "t" };
            b.WriteTo(second);
            Assert.AreEqual(JsonUtility.ToJson(first), JsonUtility.ToJson(second), "save → load → save gives the same file");
        }

        [Test]
        public void Write_replaces_an_old_list_and_creates_a_missing_one()
        {
            var a = Fixtures.NewState();
            a.TryGrantXp(1, "quest.a");
            var data = new SaveData();
            data.character.grantedXpIds = new List<string> { "quest.stale", "quest.a" };
            a.WriteTo(data);
            CollectionAssert.AreEqual(new[] { "quest.a" }, data.character.grantedXpIds);

            data.character.grantedXpIds = null;
            a.WriteTo(data);
            CollectionAssert.AreEqual(new[] { "quest.a" }, data.character.grantedXpIds);
        }

        [Test]
        public void Read_is_null_safe_and_skips_encounter_and_empty_ids()
        {
            var data = new SaveData();
            data.character.raceId = "race.orc";
            data.character.level = 2;
            data.character.xp = 10;
            data.character.grantedXpIds = null;
            var state = Fixtures.NewState();
            state.TryGrantXp(1, "quest.before_load");
            Assert.DoesNotThrow(() => state.ReadFrom(data));
            Assert.AreEqual(2, state.Snapshot.Level);
            Assert.IsFalse(state.HasGranted("quest.before_load"), "history is replaced by the file");

            data.character.grantedXpIds = new List<string> { "quest.a", null, "", "spawn.forest_edge#3" };
            state.ReadFrom(data);
            Assert.IsTrue(state.HasGranted("quest.a"));
            Assert.IsFalse(state.HasGranted("spawn.forest_edge#3"));
            var again = new SaveData();
            state.WriteTo(again);
            CollectionAssert.AreEqual(new[] { "quest.a" }, again.character.grantedXpIds);
        }

        [Test]
        public void Grant_at_level_cap_is_recorded_saved_and_refused_after_load()
        {
            var a = Fixtures.NewState();
            Assert.IsTrue(a.TryGrantXp(1_000_000, "quest.legend"));
            Assert.IsTrue(a.Snapshot.IsMaxLevel);
            Assert.IsTrue(a.TryGrantXp(300, "quest.after_cap"), "accepted at the cap, XP discarded");
            Assert.AreEqual(0, a.Snapshot.Xp);
            var data = new SaveData();
            a.WriteTo(data);
            CollectionAssert.AreEqual(new[] { "quest.after_cap", "quest.legend" }, data.character.grantedXpIds);
            Assert.AreEqual(10, data.character.level);
            Assert.AreEqual(0, data.character.xp);

            var b = Fixtures.NewState();
            b.ReadFrom(RoundTrip(data));
            Assert.AreEqual(10, b.Snapshot.Level);
            Assert.IsFalse(b.TryGrantXp(300, "quest.after_cap"));
            Assert.IsFalse(b.TryGrantXp(300, "quest.legend"));
        }

        [Test]
        public void Multi_level_quest_grant_survives_save_and_load()
        {
            var a = Fixtures.NewState();
            a.TryStartNewCharacter("race.elf");
            var levels = new List<int>();
            a.LeveledUp += levels.Add;
            Assert.IsTrue(a.TryGrantXp(100 + 150 + 200 + 30, "quest.main_1"));
            CollectionAssert.AreEqual(new[] { 2, 3, 4 }, levels);

            var data = new SaveData();
            a.WriteTo(data);
            var b = Fixtures.NewState();
            var bLevelUps = 0;
            b.LeveledUp += _ => bLevelUps++;
            b.ReadFrom(RoundTrip(data));

            Assert.AreEqual(4, b.Snapshot.Level);
            Assert.AreEqual(30, b.Snapshot.Xp);
            Assert.AreEqual("race.elf", b.Snapshot.RaceId);
            Assert.AreEqual(0, bLevelUps, "loading is not a level-up");
            Assert.IsTrue(ProgressionState.SameStats(a.CurrentStats, b.CurrentStats));
            Assert.IsFalse(b.TryGrantXp(480, "quest.main_1"));
        }

        [Test]
        public void Version_1_file_is_upgraded_then_read()
        {
            // A v1 file: no grantedXpIds, no nextEncounterSequence.
            const string v1 = "{\"version\":1,\"savedAtUtc\":\"2026-11-30T10:00:00Z\"," +
                              "\"character\":{\"raceId\":\"race.elf\",\"level\":3,\"xp\":20}," +
                              "\"inventory\":{\"gold\":5,\"items\":[]},\"world\":{\"factionId\":\"faction.wildborn\",\"quests\":[]}," +
                              "\"player\":{\"health\":50,\"mana\":20},\"flags\":[]}";
            var data = JsonUtility.FromJson<SaveData>(v1);
            Assert.AreEqual(1, data.version);
            Assert.IsTrue(data.TryUpgradeToCurrentVersion());
            Assert.AreEqual(SaveData.CurrentVersion, data.version);
            Assert.IsNotNull(data.character.grantedXpIds);

            var state = Fixtures.NewState();
            state.ReadFrom(data);
            Assert.AreEqual("race.elf", state.Snapshot.RaceId);
            Assert.AreEqual(3, state.Snapshot.Level);
            Assert.AreEqual(20, state.Snapshot.Xp);
            Assert.IsTrue(state.TryGrantXp(10, "quest.first_after_upgrade"));

            var saved = new SaveData();
            state.WriteTo(saved);
            CollectionAssert.AreEqual(new[] { "quest.first_after_upgrade" }, saved.character.grantedXpIds);
        }

        [Test]
        public void Version_1_character_without_list_is_also_read_without_upgrade()
        {
            var data = JsonUtility.FromJson<SaveData>("{\"version\":1,\"character\":{\"raceId\":\"race.orc\",\"level\":2,\"xp\":5}}");
            data.character.grantedXpIds = null; // whatever JsonUtility did, a coordinator might skip the upgrade
            var state = Fixtures.NewState();
            Assert.DoesNotThrow(() => state.ReadFrom(data));
            Assert.AreEqual(2, state.Snapshot.Level);
            Assert.AreEqual(5, state.Snapshot.Xp);
        }

        [Test]
        public void Reset_for_new_game_clears_the_saved_history()
        {
            var state = Fixtures.NewState();
            state.TryGrantXp(10, "quest.a");
            state.ResetForNewGame();
            var data = new SaveData();
            state.WriteTo(data);
            Assert.AreEqual(0, data.character.grantedXpIds.Count);
            Assert.IsTrue(state.TryGrantXp(10, "quest.a"));
        }

        [Test]
        public void Missing_section_and_reset_give_a_new_game()
        {
            var state = Fixtures.NewState();
            state.TryStartNewCharacter("race.orc");
            state.TryGrantXp(500, "a");
            state.ReadFrom(new SaveData { character = null });
            Assert.AreEqual("race.human", state.Snapshot.RaceId);
            Assert.AreEqual(1, state.Snapshot.Level);

            state.TryGrantXp(500, "b");
            state.ResetForNewGame();
            Assert.AreEqual(1, state.Snapshot.Level);
            Assert.AreEqual(0, state.Snapshot.Xp);
        }
    }
}

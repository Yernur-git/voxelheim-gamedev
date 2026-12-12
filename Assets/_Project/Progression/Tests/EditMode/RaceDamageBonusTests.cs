using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using Voxelheim.Core;

namespace Voxelheim.Progression.Tests
{
    /// <summary>
    /// Stage 4 race balance (Docs/STORY_AND_CONTENT.md, "Races"): human standard damage; elf magic +20 % and physical
    /// -20 %; orc physical +20 % and magic -20 %. The bonus is applied exactly once (in DamageFormula.ComputeOutgoing),
    /// is carried unchanged through level-ups and faction modifiers, and races have equal powers, so the old
    /// "more magic power" advantage is not counted on top of the bonus.
    /// </summary>
    public class RaceDamageBonusTests
    {
        private const string Human = "race.human";
        private const string Elf = "race.elf";
        private const string Orc = "race.orc";

        private static ProgressionState RealState()
        {
            var races = new List<RaceInfo>();
            foreach (var file in new[] { "race_human", "race_elf", "race_orc" })
            {
                var asset = AssetDatabase.LoadAssetAtPath<RaceDefinition>($"Assets/_Project/Progression/Data/Races/{file}.asset");
                Assert.IsNotNull(asset, file);
                races.Add(asset.ToRaceInfo());
            }

            var table = AssetDatabase.LoadAssetAtPath<LevelTable>("Assets/_Project/Progression/Data/LevelTable.asset");
            Assert.IsNotNull(table);
            return new ProgressionState(races, table.CreateCurve(), FactionModifiers.CreateDefault());
        }

        private static float Out(ProgressionState state, string race, DamageType type, float baseDamage = 10f, int xp = 0, string faction = null)
        {
            Assert.IsTrue(state.TryStartNewCharacter(race));
            if (xp > 0) state.TryGrantXp(xp, "quest.test_" + xp);
            state.SetFaction(faction);
            return new DamageFormula().ComputeOutgoing(state.CurrentStats, baseDamage, type);
        }

        [TestCase(0, null)]
        [TestCase(0, "faction.wildborn")]
        [TestCase(0, "faction.iron_order")]
        [TestCase(600, null)]
        [TestCase(2700, "faction.wildborn")]
        public void Elf_and_orc_damage_is_exactly_plus_or_minus_20_percent_of_human(int xp, string faction)
        {
            var state = RealState();
            foreach (var baseDamage in new[] { 0f, 10f, 22f })
            {
                var humanPhys = Out(state, Human, DamageType.Physical, baseDamage, xp, faction);
                var humanMag = Out(state, Human, DamageType.Magic, baseDamage, xp, faction);
                Assert.Greater(humanPhys, 0f);
                Assert.AreEqual(humanPhys * 0.8f, Out(state, Elf, DamageType.Physical, baseDamage, xp, faction), 1e-3f, "elf physical -20 %");
                Assert.AreEqual(humanMag * 1.2f, Out(state, Elf, DamageType.Magic, baseDamage, xp, faction), 1e-3f, "elf magic +20 %");
                Assert.AreEqual(humanPhys * 1.2f, Out(state, Orc, DamageType.Physical, baseDamage, xp, faction), 1e-3f, "orc physical +20 %");
                Assert.AreEqual(humanMag * 0.8f, Out(state, Orc, DamageType.Magic, baseDamage, xp, faction), 1e-3f, "orc magic -20 %");
            }
        }

        [Test]
        public void Human_damage_equals_the_plain_formula()
        {
            var state = RealState();
            Assert.IsTrue(state.TryStartNewCharacter(Human));
            var s = state.CurrentStats;
            Assert.AreEqual(0f, s.PhysicalDamageBonus);
            Assert.AreEqual(0f, s.MagicDamageBonus);
            Assert.AreEqual(10f + 15f, new DamageFormula().ComputeOutgoing(s, 10f, DamageType.Physical), 1e-4f);
            Assert.AreEqual(10f + 15f, new DamageFormula().ComputeOutgoing(s, 10f, DamageType.Magic), 1e-4f);
        }

        [Test]
        public void Bonus_survives_level_ups_and_faction_without_being_scaled()
        {
            var state = RealState();
            Assert.IsTrue(state.TryStartNewCharacter(Elf));
            state.TryGrantXp(2700, "quest.cap");
            state.SetFaction("faction.wildborn");
            var s = state.CurrentStats;
            Assert.AreEqual(10, state.Snapshot.Level);
            Assert.AreEqual(-0.2f, s.PhysicalDamageBonus, 1e-6f, "level and faction do not change the race bonus");
            Assert.AreEqual(0.2f, s.MagicDamageBonus, 1e-6f);
            // Level 10: 15 + 9 power, Wildborn x1.15 on the power only; the race bonus once on top.
            var expected = (10f + (15f + 9f) * 1.15f) * 1.2f;
            Assert.AreEqual(expected, new DamageFormula().ComputeOutgoing(s, 10f, DamageType.Magic), 1e-3f);
        }

        [Test]
        public void Races_have_equal_powers_so_the_bonus_is_not_counted_twice()
        {
            var state = RealState();
            foreach (var race in state.Races)
            {
                Assert.AreEqual(15f, race.BaseStats.PhysicalPower, race.RaceId);
                Assert.AreEqual(15f, race.BaseStats.MagicPower, race.RaceId);
            }

            Assert.Greater(Find(state, Orc).BaseStats.MaxHealth, Find(state, Human).BaseStats.MaxHealth, "orc has more health");
            Assert.Greater(Find(state, Elf).BaseStats.MaxMana, Find(state, Human).BaseStats.MaxMana, "elf has more mana");
        }

        [Test]
        public void Mitigation_ignores_the_attackers_race_and_enemy_stats_have_no_bonus()
        {
            var formula = new DamageFormula();
            var enemy = new CharacterStats(90f, 0f, 10f, 0f, 1f, 20f);
            Assert.AreEqual(1f, enemy.DamageMultiplier(DamageType.Physical));
            Assert.AreEqual(1f, enemy.DamageMultiplier(DamageType.Magic));
            Assert.AreEqual(1f, default(CharacterStats).DamageMultiplier(DamageType.Magic), "default stats = no bonus");
            Assert.AreEqual(14f, formula.ComputeOutgoing(enemy, 4f, DamageType.Physical), 1e-4f);
            var orcDefender = new CharacterStats(130f, 60f, 15f, 15f, 0.85f, 15f, 0.2f, -0.2f);
            var humanDefender = new CharacterStats(130f, 60f, 15f, 15f, 0.85f, 15f);
            Assert.AreEqual(formula.Mitigate(20f, DamageType.Magic, humanDefender), formula.Mitigate(20f, DamageType.Magic, orcDefender), 1e-5f);
        }

        [Test]
        public void Invalid_bonuses_never_produce_negative_or_nan_damage()
        {
            var formula = new DamageFormula();
            var weird = new CharacterStats(1f, 1f, 15f, 15f, 1f, 0f, float.NaN, -5f);
            Assert.AreEqual(25f, formula.ComputeOutgoing(weird, 10f, DamageType.Physical), 1e-4f, "NaN bonus = no bonus");
            Assert.AreEqual(0f, formula.ComputeOutgoing(weird, 10f, DamageType.Magic), "-500 % clamps at 0");
        }

        private static RaceInfo Find(ProgressionState state, string id)
        {
            foreach (var r in state.Races) if (r.RaceId == id) return r;
            Assert.Fail(id);
            return default;
        }
    }
}

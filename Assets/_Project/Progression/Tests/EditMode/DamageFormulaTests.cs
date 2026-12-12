using NUnit.Framework;
using UnityEditor;
using Voxelheim.Core;

namespace Voxelheim.Progression.Tests
{
    public class DamageFormulaTests
    {
        private static readonly DamageFormula Formula = new DamageFormula();
        private static readonly CharacterStats Human = new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f);

        private static CharacterStats WithDefense(float defense) => new CharacterStats(100f, 0f, 0f, 0f, 1f, defense);

        [Test]
        public void Outgoing_adds_the_matching_power()
        {
            var elf = new CharacterStats(80f, 150f, 12f, 25f, 1.2f, 5f);
            Assert.AreEqual(22f, Formula.ComputeOutgoing(elf, 10f, DamageType.Physical), 1e-4f);
            Assert.AreEqual(45f, Formula.ComputeOutgoing(elf, 20f, DamageType.Magic), 1e-4f);
        }

        [Test]
        public void Outgoing_is_never_negative_or_NaN()
        {
            Assert.AreEqual(0f, Formula.ComputeOutgoing(new CharacterStats(1f, 0f, -50f, -50f, 1f, 0f), -10f, DamageType.Physical));
            Assert.AreEqual(15f, Formula.ComputeOutgoing(Human, float.NaN, DamageType.Physical), 1e-4f);
            Assert.AreEqual(0f, Formula.ComputeOutgoing(new CharacterStats(1f, 0f, float.NaN, 0f, 1f, 0f), float.PositiveInfinity, DamageType.Physical));
        }

        [Test]
        public void Mitigation_follows_defense_over_defense_plus_K()
        {
            // Human defense 10, K 50: blocks 10/60.
            Assert.AreEqual(10f * (1f - 10f / 60f), Formula.Mitigate(10f, DamageType.Physical, Human), 1e-4f);
            Assert.AreEqual(50f, Formula.Mitigate(100f, DamageType.Physical, WithDefense(50f)), 1e-4f);
        }

        [Test]
        public void Zero_or_negative_defense_does_not_amplify()
        {
            Assert.AreEqual(30f, Formula.Mitigate(30f, DamageType.Physical, WithDefense(0f)), 1e-5f);
            Assert.AreEqual(30f, Formula.Mitigate(30f, DamageType.Physical, WithDefense(-100f)), 1e-5f);
        }

        [Test]
        public void Mitigation_is_capped_at_75_percent()
        {
            Assert.AreEqual(25f, Formula.Mitigate(100f, DamageType.Physical, WithDefense(100000f)), 1e-3f);
            Assert.AreEqual(25f, Formula.Mitigate(100f, DamageType.Physical, WithDefense(float.MaxValue)), 1e-3f);
            Assert.AreEqual(0.75f, Formula.BlockedFraction(DamageType.Physical, WithDefense(1e9f)), 1e-6f);
        }

        [TestCase(-5f)]
        [TestCase(0f)]
        [TestCase(float.NaN)]
        [TestCase(float.NegativeInfinity)]
        public void Mitigated_damage_is_never_negative(float incoming)
        {
            Assert.AreEqual(0f, Formula.Mitigate(incoming, DamageType.Physical, Human));
            Assert.AreEqual(0f, Formula.Mitigate(incoming, DamageType.Magic, Human));
        }

        [Test]
        public void Magic_ignores_half_of_the_defense()
        {
            var armoured = WithDefense(40f);
            var physical = Formula.Mitigate(100f, DamageType.Physical, armoured);
            var magic = Formula.Mitigate(100f, DamageType.Magic, armoured);
            Assert.Greater(magic, physical);
            Assert.AreEqual(100f * (1f - 20f / 70f), magic, 1e-3f);
            Assert.AreEqual(100f * (1f - 40f / 90f), physical, 1e-3f);
        }

        [Test]
        public void More_defense_never_increases_damage()
        {
            var previous = float.MaxValue;
            for (var d = 0f; d <= 1000f; d += 25f)
            {
                var value = Formula.Mitigate(100f, DamageType.Physical, WithDefense(d));
                Assert.LessOrEqual(value, previous);
                Assert.GreaterOrEqual(value, 25f - 1e-4f);
                previous = value;
            }
        }

        [Test]
        public void Formula_asset_uses_the_documented_defaults()
        {
            var asset = AssetDatabase.LoadAssetAtPath<DamageFormulaAsset>("Assets/_Project/Progression/Data/DamageFormula.asset");
            Assert.IsNotNull(asset);
            IDamageFormula f = asset;
            Assert.AreEqual(25f, f.ComputeOutgoing(Human, 10f, DamageType.Physical), 1e-4f);
            Assert.AreEqual(25f, f.Mitigate(100f, DamageType.Physical, WithDefense(1e6f)), 1e-3f);
            Assert.AreEqual(50f, asset.Formula.Settings.defenseConstant);
        }
    }
}

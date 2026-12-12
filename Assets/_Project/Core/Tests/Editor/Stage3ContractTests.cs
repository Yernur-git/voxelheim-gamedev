using NUnit.Framework;

namespace Voxelheim.Core.Tests
{
    public class ConsumableUsefulnessTests
    {
        private static VitalsSnapshot Vitals(float hp, float mp) => new VitalsSnapshot(hp, 100f, mp, 50f);

        [Test]
        public void Health_potion_is_useless_with_full_hp_even_if_mana_is_missing()
        {
            Assert.IsFalse(Consumables.WouldRestore(new ConsumableEffect(40f, 0f), Vitals(100f, 10f)));
            Assert.IsTrue(Consumables.WouldRestore(new ConsumableEffect(40f, 0f), Vitals(99f, 50f)));
        }

        [Test]
        public void Mana_potion_is_useless_with_full_mp_even_if_health_is_missing()
        {
            Assert.IsFalse(Consumables.WouldRestore(new ConsumableEffect(0f, 30f), Vitals(10f, 50f)));
            Assert.IsTrue(Consumables.WouldRestore(new ConsumableEffect(0f, 30f), Vitals(100f, 49f)));
        }

        [Test]
        public void Mixed_effect_is_useful_while_either_part_restores_something()
        {
            var both = new ConsumableEffect(20f, 20f);
            Assert.IsTrue(Consumables.WouldRestore(both, Vitals(100f, 10f)));
            Assert.IsTrue(Consumables.WouldRestore(both, Vitals(10f, 50f)));
            Assert.IsFalse(Consumables.WouldRestore(both, Vitals(100f, 50f)));
            Assert.IsFalse(Consumables.WouldRestore(default, Vitals(10f, 10f)));
        }
    }

    public class LanguageCodeTests
    {
        [TestCase("en", true)]
        [TestCase("ru", true)]
        [TestCase("kk", true)]
        [TestCase("kz", false)]
        [TestCase("EN", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void Only_the_three_table_languages_are_supported(string code, bool supported)
        {
            Assert.AreEqual(supported, LanguageCodes.IsSupported(code));
        }

        [Test]
        public void Language_source_is_a_core_interface()
        {
            Assert.IsTrue(typeof(ILanguageSource).IsInterface);
            Assert.IsNotNull(typeof(ILanguageSource).GetEvent(nameof(ILanguageSource.LanguageChanged)));
            Assert.IsNotNull(typeof(IInventory).GetMethod(nameof(IInventory.TryGetConsumableEffect)));
        }
    }
}

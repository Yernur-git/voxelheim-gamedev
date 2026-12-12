using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Voxelheim.Core;
using Voxelheim.Enemies.Abilities;

namespace Voxelheim.Enemies.Tests
{
    /// <summary>
    /// Data made by <c>Voxelheim.Enemies.EditorTools.EnemyContentBuilder.BuildAll</c> (run it first) and the new
    /// localization keys.
    /// </summary>
    public class Stage4EnemyAssetTests
    {
        private const string Data = "Assets/_Project/Enemies/Data/";

        private static EnemyDefinition Load(string file)
        {
            var definition = AssetDatabase.LoadAssetAtPath<EnemyDefinition>(Data + file + ".asset");
            Assert.IsNotNull(definition, file + " (run EnemyContentBuilder.BuildAll)");
            return definition;
        }

        [TestCase("enemy_goblin_shaman", "enemy.goblin_shaman", 2, false)]
        [TestCase("enemy_goblin_warchief", "enemy.goblin_warchief", 5, true)]
        [TestCase("enemy_ruins_guardian", "enemy.ruins_guardian", 8, true)]
        public void Definition_prefab_and_boss_view_are_wired(string file, string id, int level, bool boss)
        {
            var definition = Load(file);
            Assert.AreEqual(id, definition.Id);
            Assert.IsTrue(definition.HasValidId);
            Assert.AreEqual(id + ".name", definition.NameKey);
            Assert.AreEqual(id + ".desc", definition.DescriptionKey);
            Assert.AreEqual(level, definition.Level);
            Assert.Greater(definition.XpReward, 0);
            Assert.Greater(definition.DetectRange, definition.AttackRange);

            var prefab = definition.Prefab;
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(prefab.GetComponent<NavMeshAgent>());
            Assert.IsNotNull(prefab.GetComponent<EnemyHealth>());
            var controller = prefab.GetComponent<EnemyController>();
            Assert.IsNotNull(controller);
            Assert.AreSame(definition, controller.Definition);
            Assert.IsNotNull(controller.Animator);
            Assert.IsNotNull(controller.Animator.runtimeAnimatorController);
            Assert.AreEqual(boss, prefab.GetComponent<IBossTarget>() != null, "only bosses implement IBossTarget");
            Assert.AreEqual(PrefabAssetType.Variant, PrefabUtility.GetPrefabAssetType(prefab), "variant of an existing enemy prefab");
            Assert.IsEmpty(prefab.GetComponentsInChildren<Light>(true), "no real-time lights");

            // Prefab assets are not active in a hierarchy (GetComponentInParent skips them): check a scene instance,
            // as EncounterTests.Enemy_health_is_on_the_prefab_root_and_found_from_every_collider does.
            Assert.AreEqual(1, prefab.GetComponentsInChildren<IDamageable>(true).Length, "exactly one damageable per enemy");
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var colliders = instance.GetComponentsInChildren<Collider>(true);
                Assert.Greater(colliders.Length, 0, "the enemy can be hit");
                foreach (var collider in colliders)
                {
                    Assert.AreSame(instance.GetComponent<EnemyHealth>(), Damageables.Find(collider), collider.name);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void Shaman_casts_magic_from_range_with_a_pooled_bolt()
        {
            var shaman = Load("enemy_goblin_shaman");
            var raider = AssetDatabase.LoadAssetAtPath<EnemyDefinition>(Data + "enemy_goblin_raider.asset");
            Assert.AreEqual(DamageType.Magic, shaman.AttackDamageType);
            Assert.That(shaman.AttackRange, Is.InRange(6f, 9f));
            Assert.AreEqual(35f, shaman.Stats.MaxHealth, 5f);
            var caster = shaman.Prefab.GetComponent<RangedCasterAbility>();
            Assert.IsNotNull(caster);
            Assert.IsNotNull(caster.BoltPrefab);
            Assert.IsEmpty(caster.BoltPrefab.GetComponentsInChildren<Collider>(true), "the bolt sphere-casts, it has no collider");
            Assert.IsNotNull(raider);
            Assert.AreNotEqual(raider.Prefab, shaman.Prefab);
        }

        [Test]
        public void Bosses_are_bigger_and_stronger_than_their_base_enemies()
        {
            var raider = AssetDatabase.LoadAssetAtPath<EnemyDefinition>(Data + "enemy_goblin_raider.asset");
            var skeleton = AssetDatabase.LoadAssetAtPath<EnemyDefinition>(Data + "enemy_skeleton_guard.asset");
            var warchief = Load("enemy_goblin_warchief");
            var guardian = Load("enemy_ruins_guardian");

            Assert.Greater(warchief.Stats.MaxHealth, raider.Stats.MaxHealth * 4f);
            Assert.Greater(guardian.Stats.MaxHealth, warchief.Stats.MaxHealth);
            Assert.Greater(guardian.XpReward, warchief.XpReward);
            Assert.Greater(warchief.Prefab.transform.localScale.y, 1.3f);
            Assert.Greater(guardian.Prefab.transform.localScale.y, 1.8f);

            var warchiefBoss = warchief.Prefab.GetComponent<BossAbility>();
            var guardianBoss = guardian.Prefab.GetComponent<BossAbility>();
            Assert.IsFalse(warchiefBoss.IsFinalBoss);
            Assert.IsTrue(guardianBoss.IsFinalBoss);
            Assert.IsTrue(warchiefBoss.Leaps);
            Assert.IsFalse(guardianBoss.Leaps);
            Assert.IsNotNull(warchiefBoss.Telegraph);
            Assert.IsNotNull(guardianBoss.Telegraph);
            Assert.AreEqual(skeleton.Id, guardianBoss.SummonTypeId);
            Assert.IsNull(warchiefBoss.SummonTypeId);
            // Lead balance pass (stage 4): one add per phase (66 % and 33 %), both may be alive at once.
            Assert.AreEqual(2, guardianBoss.MaxSummonsAlive);
        }

        [Test]
        public void New_enemy_and_boss_ui_keys_have_en_ru_kk()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Enemies/Resources/Localization/enemies.json");
            Assert.IsNotNull(text);
            var table = JsonUtility.FromJson<LocTable>(text.text);
            var byKey = new Dictionary<string, LocEntry>();
            foreach (var e in table.entries) byKey.Add(e.key, e);
            var expected = new[]
            {
                "enemy.goblin_shaman.name", "enemy.goblin_shaman.desc", "enemy.goblin_warchief.name", "enemy.goblin_warchief.desc",
                "enemy.ruins_guardian.name", "enemy.ruins_guardian.desc", "ui.enemy.mini_boss", "ui.enemy.final_boss",
                "ui.enemy.boss_phase", "ui.enemy.boss_enraged", "ui.enemy.boss_summons",
            };
            foreach (var key in expected)
            {
                Assert.IsTrue(byKey.TryGetValue(key, out var e), key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(e.en), key + " en");
                Assert.IsFalse(string.IsNullOrWhiteSpace(e.ru), key + " ru");
                Assert.IsFalse(string.IsNullOrWhiteSpace(e.kk), key + " kk");
                Assert.IsTrue(LocalizationKeys.IsAllowedInArea(key, "Enemies"), key + " belongs to the Enemies table");
            }

            Assert.AreEqual("Goblin Shaman", byKey["enemy.goblin_shaman.name"].en);
            Assert.AreEqual("Goblin Warchief", byKey["enemy.goblin_warchief.name"].en);
            Assert.AreEqual("Ruins Guardian", byKey["enemy.ruins_guardian.name"].en);
            StringAssert.Contains("{0}", byKey["ui.enemy.boss_phase"].kk);
        }

        [Serializable]
        private sealed class LocTable
        {
            public LocEntry[] entries;
        }

        [Serializable]
        private sealed class LocEntry
        {
            public string key;
            public string en;
            public string ru;
            public string kk;
        }
    }
}

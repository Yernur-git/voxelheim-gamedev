using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Voxelheim.Combat.Testing;
using Voxelheim.Core;

namespace Voxelheim.Combat.Tests
{
    public class TrainingDummyTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        [Test]
        public void Dummy_is_an_enemy_dies_once_and_resets()
        {
            _go = new GameObject("dummy");
            var dummy = _go.AddComponent<TrainingDummy>();
            Assert.AreEqual(CombatTeam.Enemy, dummy.Team);

            var ally = dummy.ApplyDamage(new DamageRequest(50f, DamageType.Physical, CombatTeam.Enemy, null));
            Assert.AreEqual(0f, ally.Applied);

            var kill = dummy.ApplyDamage(new DamageRequest(500f, DamageType.Physical, CombatTeam.Player, null));
            Assert.IsTrue(kill.Killed);
            Assert.IsFalse(dummy.IsAlive);
            var again = dummy.ApplyDamage(new DamageRequest(5f, DamageType.Physical, CombatTeam.Player, null));
            Assert.IsFalse(again.Killed);
            Assert.AreEqual(1, dummy.HitCount);

            dummy.ResetDummy();
            Assert.IsTrue(dummy.IsAlive);
            Assert.AreEqual(dummy.MaxHealth, dummy.Health);
        }

        [Test]
        public void Damageables_lookup_matches_the_old_melee_and_fireball_rule()
        {
            _go = new GameObject("dummy");
            var dummy = _go.AddComponent<TrainingDummy>();
            var hitbox = new GameObject("hitbox", typeof(BoxCollider));
            hitbox.transform.SetParent(_go.transform, false);
            var col = hitbox.GetComponent<BoxCollider>();

            Assert.AreSame(dummy, Damageables.Find(col), "child collider resolves to the root damageable");
            Assert.AreSame(dummy, Damageables.FindHostile(col, CombatTeam.Player));

            var teams = new[] { CombatTeam.Neutral, CombatTeam.Player, CombatTeam.Enemy };
            var so = new SerializedObject(dummy);
            foreach (var targetTeam in teams)
            {
                so.FindProperty("team").enumValueIndex = (int)targetTeam;
                so.ApplyModifiedPropertiesWithoutUndo();
                foreach (var alive in new[] { true, false })
                {
                    if (alive) dummy.ResetDummy();
                    else dummy.ApplyDamage(new DamageRequest(9999f, DamageType.Physical, targetTeam == CombatTeam.Player ? CombatTeam.Enemy : CombatTeam.Player, null));
                    Assert.AreEqual(alive, dummy.IsAlive);
                    foreach (var attacker in teams)
                    {
                        var oldRule = MeleeRules.CanTarget(dummy, attacker); // stage-1 melee/fireball rule
                        var found = Damageables.FindHostile(col, attacker) != null;
                        Assert.AreEqual(oldRule, found, $"attacker={attacker} target={targetTeam} alive={alive}");
                    }
                }
            }

            var wall = new GameObject("wall", typeof(BoxCollider));
            try
            {
                Assert.IsNull(Damageables.Find(wall.GetComponent<BoxCollider>()), "walls have no damageable");
            }
            finally
            {
                Object.DestroyImmediate(wall);
            }
        }
}
}

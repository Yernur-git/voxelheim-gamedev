using System.Collections.Generic;
using NUnit.Framework;
using Voxelheim.Enemies.AI;

namespace Voxelheim.Enemies.Tests
{
    public class EnemyBrainTests
    {
        // detect 8, lose 12, attack 1.5, leash 20, cooldown 1
        private static readonly EnemyBrainSettings Settings = new EnemyBrainSettings(8f, 12f, 1.5f, 20f, 1f);

        private static EnemyPerception See(float targetDistance, float homeDistance = 0f) => new EnemyPerception(true, targetDistance, homeDistance);

        [Test]
        public void Starts_in_patrol_and_ignores_far_targets()
        {
            var brain = new EnemyBrain(Settings);
            Assert.AreEqual(EnemyState.Patrol, brain.State);
            Assert.IsFalse(brain.Tick(See(20f), 0f));
            Assert.IsFalse(brain.Tick(EnemyPerception.NoTarget(0f), 0.1f));
            Assert.AreEqual(EnemyState.Patrol, brain.State);
        }

        [Test]
        public void Patrol_to_chase_to_attack()
        {
            var brain = new EnemyBrain(Settings);
            var changes = new List<(EnemyState, EnemyState)>();
            brain.StateChanged += (a, b) => changes.Add((a, b));

            brain.Tick(See(7.9f), 0f);
            Assert.AreEqual(EnemyState.Chase, brain.State);
            brain.Tick(See(4f), 0.1f);
            Assert.AreEqual(EnemyState.Chase, brain.State);
            var attacked = brain.Tick(See(1.4f), 0.2f);
            Assert.AreEqual(EnemyState.Attack, brain.State);
            Assert.IsTrue(attacked, "first attack is immediate");
            CollectionAssert.AreEqual(new[] { (EnemyState.Patrol, EnemyState.Chase), (EnemyState.Chase, EnemyState.Attack) }, changes);
        }

        [Test]
        public void Attack_respects_the_cooldown()
        {
            var brain = new EnemyBrain(Settings);
            brain.Tick(See(5f), 0f);
            Assert.IsTrue(brain.Tick(See(1f), 0.1f));
            Assert.IsFalse(brain.Tick(See(1f), 0.5f));
            Assert.IsFalse(brain.Tick(See(1f), 1.09f));
            Assert.IsTrue(brain.Tick(See(1f), 1.15f));
            Assert.IsFalse(brain.Tick(See(1f), 1.25f));
        }

        [Test]
        public void Attack_goes_back_to_chase_only_beyond_hysteresis()
        {
            var brain = new EnemyBrain(Settings);
            brain.Tick(See(5f), 0f);
            brain.Tick(See(1f), 0.1f);
            brain.Tick(See(1.8f), 0.2f); // 1.8 < 1.5 × 1.25
            Assert.AreEqual(EnemyState.Attack, brain.State);
            Assert.IsFalse(brain.Tick(See(1.9f), 0.3f));
            Assert.AreEqual(EnemyState.Chase, brain.State);
        }

        [Test]
        public void Chase_gives_up_beyond_lose_range_or_leash_or_without_target()
        {
            var lose = new EnemyBrain(Settings);
            lose.Tick(See(6f), 0f);
            lose.Tick(See(12.5f, 5f), 0.1f);
            Assert.AreEqual(EnemyState.Return, lose.State);

            var leash = new EnemyBrain(Settings);
            leash.Tick(See(6f), 0f);
            leash.Tick(See(3f, 20.5f), 0.1f);
            Assert.AreEqual(EnemyState.Return, leash.State);

            var gone = new EnemyBrain(Settings);
            gone.Tick(See(6f), 0f);
            gone.Tick(See(1f), 0.1f);
            Assert.AreEqual(EnemyState.Attack, gone.State);
            Assert.IsFalse(gone.Tick(EnemyPerception.NoTarget(2f), 0.2f), "dead/missing target: no attack");
            Assert.AreEqual(EnemyState.Return, gone.State);
        }

        [Test]
        public void Return_goes_home_then_patrols()
        {
            var brain = new EnemyBrain(Settings);
            brain.Tick(See(6f), 0f);
            brain.Tick(EnemyPerception.NoTarget(15f), 0.1f);
            Assert.AreEqual(EnemyState.Return, brain.State);
            brain.Tick(EnemyPerception.NoTarget(5f), 0.2f);
            Assert.AreEqual(EnemyState.Return, brain.State);
            brain.Tick(EnemyPerception.NoTarget(0.5f), 0.3f);
            Assert.AreEqual(EnemyState.Patrol, brain.State);
        }

        [Test]
        public void Return_reaggroes_only_near_home()
        {
            var brain = new EnemyBrain(Settings);
            brain.Tick(See(6f), 0f);
            brain.Tick(See(3f, 21f), 0.1f);
            Assert.AreEqual(EnemyState.Return, brain.State);
            brain.Tick(See(3f, 15f), 0.2f); // within leash but beyond leash × 0.5
            Assert.AreEqual(EnemyState.Return, brain.State);
            brain.Tick(See(3f, 9f), 0.3f);
            Assert.AreEqual(EnemyState.Chase, brain.State);
        }

        [Test]
        public void Patrol_does_not_engage_outside_the_leash()
        {
            var brain = new EnemyBrain(Settings);
            brain.Tick(See(3f, 25f), 0f);
            Assert.AreEqual(EnemyState.Patrol, brain.State);
        }

        [Test]
        public void Damage_makes_a_patrolling_enemy_chase()
        {
            var brain = new EnemyBrain(Settings);
            brain.NotifyDamaged(See(15f, 1f));
            Assert.AreEqual(EnemyState.Chase, brain.State);
        }

        [Test]
        public void Dead_is_terminal_until_reset()
        {
            var brain = new EnemyBrain(Settings);
            brain.Tick(See(5f), 0f);
            brain.Tick(See(1f), 0.1f);
            brain.Kill();
            Assert.AreEqual(EnemyState.Dead, brain.State);
            Assert.IsTrue(brain.IsDead);
            Assert.IsFalse(brain.Tick(See(1f), 5f));
            brain.NotifyDamaged(See(1f));
            Assert.AreEqual(EnemyState.Dead, brain.State);

            brain.Reset(Settings);
            Assert.AreEqual(EnemyState.Patrol, brain.State);
            brain.Tick(See(5f), 6f);
            Assert.IsTrue(brain.Tick(See(1f), 6.1f), "cooldown is reset with the brain");
        }
    }
}

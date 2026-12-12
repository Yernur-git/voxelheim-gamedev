#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Voxelheim.Combat;
using Voxelheim.Combat.Testing;
using Voxelheim.Core;
using Voxelheim.Player.Testing;

namespace Voxelheim.Player.PlayModeTests
{
    /// <summary>
    /// Runtime smoke test with the real prefabs: movement, physics melee on a training dummy, pooled
    /// fireball, heal spell, potion, dodge invulnerability, death/respawn and the animator states.
    /// </summary>
    public class PlayerCombatSmokeTests
    {
        private GameObject _ground, _services, _hero, _dummyGo;

        [TearDown]
        public void TearDown()
        {
            foreach (var go in new[] { _ground, _services, _hero, _dummyGo })
            {
                if (go != null) Object.Destroy(go);
            }
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, "missing " + path + " (run PlayerContentBuilder.BuildAll)");
            return asset;
        }

        [UnityTest]
        public IEnumerator Hero_moves_fights_casts_and_respawns()
        {
            _ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            _ground.transform.localScale = new Vector3(5f, 1f, 5f);
            _services = new GameObject("stubs");
            var progression = _services.AddComponent<StubProgression>();
            var formula = _services.AddComponent<StubDamageFormula>();
            var inventory = _services.AddComponent<StubInventory>();

            _hero = Object.Instantiate(Load<GameObject>("Assets/_Project/Player/Prefabs/PlayerHero.prefab"), Vector3.zero, Quaternion.identity);
            _hero.GetComponent<PlayerController>().enabled = false; // the test drives the components directly
            var vitals = _hero.GetComponent<PlayerVitals>();
            vitals.Initialize(progression, formula);
            var melee = _hero.GetComponent<MeleeAttacker>();
            melee.SetSources(inventory, formula);
            var caster = _hero.GetComponent<SpellCaster>();
            caster.SetSources(formula);
            var potions = _hero.GetComponent<PotionUser>();
            potions.SetSources(inventory);
            var weapons = _hero.GetComponent<WeaponAttachment>();
            weapons.SetSource(inventory);
            _hero.GetComponent<HeroAppearance>().SetSource(progression);
            var motor = _hero.GetComponent<PlayerMotor>();
            var animator = _hero.GetComponentInChildren<Animator>();

            _dummyGo = Object.Instantiate(Load<GameObject>("Assets/_Project/Combat/Prefabs/TrainingDummy.prefab"),
                new Vector3(0f, 0f, 1.6f), Quaternion.Euler(0f, 180f, 0f));
            var dummy = _dummyGo.GetComponent<TrainingDummy>();
            dummy.SetFormula(formula);

            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(CombatIds.Sword, weapons.CurrentItemId);
            Assert.IsNotNull(weapons.Socket.Find(CombatIds.Sword), "sword model attached to the hand socket");
            var cc = _hero.GetComponent<CharacterController>();
            Assert.IsTrue(motor.IsGrounded, $"hero stands on the ground (pos {_hero.transform.position:F3}, controller.isGrounded {cc.isGrounded}, " +
                                            $"time {Time.time:F3}, dt {Time.deltaTime:F4}, frame {Time.frameCount})");
            Debug.Log($"PLAYER_SMOKE grounded y={_hero.transform.position.y:F3}");

            // Melee: one swing = one hit; sword 20 * (1 + 15/100) = 23 physical.
            Assert.IsTrue(melee.TryAttack());
            Assert.IsFalse(melee.TryAttack(), "weapon cooldown");
            var sawAttack = false;
            var startTime = Time.time;
            var frames = 0;
            while (Time.time - startTime < 0.6f)
            {
                yield return null;
                frames++;
                sawAttack |= animator.GetCurrentAnimatorStateInfo(0).IsName("Attack") || animator.GetNextAnimatorStateInfo(0).IsName("Attack");
            }

            Debug.Log($"PLAYER_SMOKE attackFrames={frames} sawAttack={sawAttack} controller={animator.runtimeAnimatorController} " +
                      $"enabled={animator.isActiveAndEnabled} state={animator.GetCurrentAnimatorStateInfo(0).fullPathHash}");
            Assert.IsTrue(sawAttack, "animator played the Attack state");
            Assert.AreEqual(1, dummy.HitCount, "each target is hit once per swing");
            Assert.AreEqual(23f, dummy.TotalDamageTaken, 0.01f);
            Assert.IsTrue(vitals.IsInCombat);

            // Fireball: 20 MP, pooled projectile, 30 * (1 + 15/100) = 34.5 magic.
            Assert.AreEqual(CastResult.Success, caster.TryCastFireball(Vector3.forward));
            Assert.AreEqual(80f, vitals.Vitals.Mana, 0.01f);
            Assert.AreNotEqual(CastResult.Success, caster.TryCastFireball(Vector3.forward), "busy/cooldown");
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(2, dummy.HitCount, "fireball hit the dummy");
            Assert.AreEqual(23f + 34.5f, dummy.TotalDamageTaken, 0.01f);
            Assert.AreEqual(1, caster.PooledInactive, "projectile returned to the pool");
            yield return new WaitForSeconds(1.0f);
            Assert.AreEqual(CastResult.Success, caster.TryCastFireball(Vector3.forward));
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(1, caster.PooledInactive + caster.PooledActive, "the pool reuses one projectile");

            // Heal: 30 MP, 35 + 15 * 1 = 50, capped at max HP.
            vitals.ApplyDamage(new DamageRequest(40f, DamageType.Physical, CombatTeam.Enemy, null));
            var hpAfterHit = vitals.Vitals.Health;
            Assert.Less(hpAfterHit, 100f);
            Assert.AreEqual(CastResult.Success, caster.TryCastHeal());
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(100f, vitals.Vitals.Health, 0.01f, "heal capped at max");
            Assert.AreEqual(30f, vitals.Vitals.Mana, 0.01f);
            Assert.AreEqual(CastResult.OnCooldown, caster.TryCastHeal(), "heal cooldown");

            // Potion through the Core IConsumableUser (IInventory.TryConsume, capped): 30 -> 70 MP.
            vitals.ApplyDamage(new DamageRequest(30f, DamageType.Physical, CombatTeam.Enemy, null));
            IConsumableUser consumables = potions;
            ConsumableEffect? used = null;
            consumables.ConsumableUsed += (id, effect) => used = effect;
            Assert.AreEqual(ConsumableUseResult.Used, consumables.TryUseConsumable(CombatIds.ManaPotion, out var potionInventory));
            Assert.AreEqual(InventoryResult.Success, potionInventory);
            Assert.AreEqual(2, inventory.GetCount(CombatIds.ManaPotion));
            Assert.AreEqual(70f, vitals.Vitals.Mana, 0.01f);
            Assert.IsTrue(used.HasValue);
            Assert.AreEqual(40f, used.Value.RestoreMana, 0.01f);

            // Dodge: invulnerable shortly after the start.
            Assert.IsTrue(motor.TryDodge());
            yield return new WaitForSeconds(0.12f);
            Assert.IsTrue(motor.IsInvulnerable);
            var hp = vitals.Vitals.Health;
            var ignored = vitals.ApplyDamage(new DamageRequest(50f, DamageType.Physical, CombatTeam.Enemy, null));
            Assert.AreEqual(0f, ignored.Applied);
            Assert.AreEqual(hp, vitals.Vitals.Health);
            Assert.IsFalse(motor.TryDodge(), "dodge cooldown");
            yield return new WaitForSeconds(0.5f);

            // Movement: without a camera the input is world-relative; walk speed x MoveSpeedMultiplier.
            _dummyGo.transform.position = new Vector3(20f, 0f, 20f);
            Physics.SyncTransforms();
            motor.CameraTransform = null;
            var start = _hero.transform.position;
            var peakSpeed = 0f;
            motor.SetMoveInput(Vector2.right);
            startTime = Time.time;
            while (Time.time - startTime < 0.6f)
            {
                yield return null;
                peakSpeed = Mathf.Max(peakSpeed, motor.PlanarVelocity.magnitude);
            }
            motor.SetMoveInput(Vector2.zero);
            var moved = _hero.transform.position - start;
            Debug.Log($"PLAYER_SMOKE moved={moved.ToString("F2")} peakSpeed={peakSpeed:F2} walk={motor.WalkSpeed:F2}");
            Assert.Greater(peakSpeed, motor.WalkSpeed * 0.9f, "reached walk speed");
            Assert.Greater(moved.x, 1f, "hero walked along +X");
            // A little forward drift is left over from the dodge momentum decaying.
            Assert.Greater(moved.x, 3f * Mathf.Abs(moved.z), "hero kept the direction");

            // Teleport (floor travel): pose set at once, HP/MP kept, no VitalsChanged, no snap back while the motor runs.
            var vitalsBefore = vitals.Vitals;
            var vitalsEvents = 0;
            void CountVitals(VitalsSnapshot _) => vitalsEvents++;
            vitals.VitalsChanged += CountVitals;
            vitals.Teleport(new Vector3(-3f, 0.05f, -4f), Quaternion.Euler(0f, 90f, 0f));
            vitals.VitalsChanged -= CountVitals;
            Assert.AreEqual(0, vitalsEvents, "teleport raises no VitalsChanged");
            Assert.AreEqual(vitalsBefore.Health, vitals.Vitals.Health);
            Assert.AreEqual(vitalsBefore.Mana, vitals.Vitals.Mana);
            Assert.AreEqual(Vector3.zero, motor.PlanarVelocity);
            Assert.AreEqual(0f, motor.VerticalVelocity);
            for (var i = 0; i < 10; i++) yield return null;
            Debug.Log($"PLAYER_SMOKE teleported pos={_hero.transform.position.ToString("F3")}");
            Assert.AreEqual(-3f, _hero.transform.position.x, 0.05f, "no snap back");
            Assert.AreEqual(-4f, _hero.transform.position.z, 0.05f, "no snap back");
            Assert.AreEqual(90f, _hero.transform.eulerAngles.y, 0.5f);

            // Death once, respawn restores.
            var deaths = 0;
            vitals.Died += () => deaths++;
            vitals.ApplyDamage(new DamageRequest(999f, DamageType.Physical, CombatTeam.Enemy, null));
            vitals.ApplyDamage(new DamageRequest(999f, DamageType.Physical, CombatTeam.Enemy, null));
            var sawDeath = false;
            startTime = Time.time;
            while (Time.time - startTime < 0.4f)
            {
                yield return null;
                sawDeath |= animator.GetCurrentAnimatorStateInfo(0).IsName("Death") || animator.GetNextAnimatorStateInfo(0).IsName("Death");
            }

            Assert.AreEqual(1, deaths);
            Assert.IsTrue(sawDeath, "animator went to Death");
            Assert.IsFalse(melee.TryAttack(), "dead heroes do not attack");
            var deadPos = _hero.transform.position;
            vitals.Teleport(new Vector3(9f, 0.1f, 9f), Quaternion.identity);
            Assert.AreEqual(deadPos, _hero.transform.position, "teleport is ignored while dead");
            vitals.Respawn(new Vector3(2f, 0.1f, 2f), Quaternion.identity);
            yield return null;
            Assert.IsTrue(vitals.IsAlive);
            Assert.AreEqual(100f, vitals.Vitals.Health);
            Assert.AreEqual(100f, vitals.Vitals.Mana);
            Assert.AreEqual(2f, _hero.transform.position.x, 0.05f);

            // Race switch: elf stats (80 HP) clamp HP without refill, elf parts shown.
            progression.TryStartNewCharacter("race.elf");
            Assert.AreEqual(80f, vitals.Vitals.Health);
            Assert.AreEqual(100f, vitals.Vitals.Mana, "max MP grew to 150, current not refilled");
            Assert.AreEqual(150f, vitals.Vitals.MaxMana);
            var shownElf = 0;
            foreach (var r in _hero.GetComponentsInChildren<Renderer>(false))
            {
                if (r.name.StartsWith("elf_")) shownElf++;
                Assert.IsFalse(r.name.StartsWith("human_") || r.name.StartsWith("orc_"), "only elf parts visible: " + r.name);
            }

            Assert.AreEqual(7, shownElf);
        }
    }
}
#endif

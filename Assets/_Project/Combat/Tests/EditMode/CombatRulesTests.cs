using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat.Tests
{
    internal sealed class FakeTarget : IDamageable
    {
        public CombatTeam Team { get; set; } = CombatTeam.Enemy;
        public bool IsAlive { get; set; } = true;
        public int Calls;
        public float Total;

        public DamageResult ApplyDamage(in DamageRequest request)
        {
            Calls++;
            Total += request.Amount;
            return new DamageResult(request.Amount, false);
        }
    }

    internal sealed class HalfFormula : IDamageFormula
    {
        public float ComputeOutgoing(in CharacterStats attacker, float baseDamage, DamageType type) => baseDamage * 2f;
        public float Mitigate(float incomingDamage, DamageType type, in CharacterStats defender) => incomingDamage * 0.5f;
    }

    public class VitalsModelTests
    {
        [Test]
        public void Max_change_clamps_current_values_and_never_refills()
        {
            var v = new VitalsModel(100f, 100f);
            v.TakeDamage(40f);
            v.TrySpendMana(30f);

            v.SetMaximums(50f, 60f);
            Assert.AreEqual(50f, v.Health);
            Assert.AreEqual(60f, v.Mana);

            v.SetMaximums(150f, 200f);
            Assert.AreEqual(50f, v.Health, "raising max HP must not refill");
            Assert.AreEqual(60f, v.Mana, "raising max MP must not refill");
            Assert.AreEqual(150f, v.MaxHealth);
            Assert.AreEqual(200f, v.MaxMana);
        }

        [Test]
        public void Damage_kills_exactly_once_and_later_hits_are_ignored()
        {
            var v = new VitalsModel(100f, 50f);
            var deaths = 0;
            v.Died += () => deaths++;

            var first = v.TakeDamage(60f);
            Assert.AreEqual(60f, first.Applied);
            Assert.IsFalse(first.Killed);

            var killing = v.TakeDamage(500f);
            Assert.AreEqual(40f, killing.Applied, "health never goes below zero");
            Assert.IsTrue(killing.Killed);
            Assert.AreEqual(0f, v.Health);
            Assert.IsFalse(v.IsAlive);

            var after = v.TakeDamage(10f);
            Assert.AreEqual(0f, after.Applied);
            Assert.IsFalse(after.Killed);
            Assert.AreEqual(1, deaths);
            Assert.AreEqual(0f, v.Heal(50f), "no healing while dead");
            Assert.IsFalse(v.TrySpendMana(1f), "no casting while dead");
        }

        [Test]
        public void Heal_is_capped_at_max_health()
        {
            var v = new VitalsModel(100f, 0f);
            v.TakeDamage(30f);
            Assert.AreEqual(30f, v.Heal(50f));
            Assert.AreEqual(100f, v.Health);
            Assert.AreEqual(0f, v.Heal(10f));
        }

        [Test]
        public void Revive_restores_full_health_and_mana()
        {
            var v = new VitalsModel(80f, 150f);
            v.TrySpendMana(100f);
            v.TakeDamage(999f);
            v.Revive();
            Assert.IsTrue(v.IsAlive);
            Assert.AreEqual(80f, v.Health);
            Assert.AreEqual(150f, v.Mana);
        }

        [Test]
        public void Restore_clamps_and_treats_dead_save_as_safe_start()
        {
            var v = new VitalsModel(100f, 100f);
            v.Restore(250f, -5f);
            Assert.AreEqual(100f, v.Health);
            Assert.AreEqual(0f, v.Mana);
            v.Restore(0f, 10f);
            Assert.AreEqual(100f, v.Health);
            Assert.AreEqual(100f, v.Mana);
            v.Restore(float.NaN, 10f);
            Assert.AreEqual(100f, v.Health);
        }
    }

    public class DamageRulesTests
    {
        private static readonly CharacterStats Defender = new CharacterStats(100f, 0f, 0f, 0f, 1f, 10f);

        [Test]
        public void Same_team_hits_are_ignored()
        {
            var v = new VitalsModel(100f, 0f);
            var r = DamageRules.Apply(new DamageRequest(30f, DamageType.Physical, CombatTeam.Player, null), CombatTeam.Player, v, null, Defender);
            Assert.AreEqual(0f, r.Applied);
            Assert.AreEqual(100f, v.Health);

            var enemy = DamageRules.Apply(new DamageRequest(30f, DamageType.Physical, CombatTeam.Enemy, null), CombatTeam.Player, v, null, Defender);
            Assert.AreEqual(30f, enemy.Applied);
            Assert.AreEqual(70f, v.Health);
        }

        [Test]
        public void Neutral_sources_can_hit_neutral_targets()
        {
            Assert.IsFalse(DamageRules.IsSameTeam(CombatTeam.Neutral, CombatTeam.Neutral));
            Assert.IsTrue(DamageRules.IsSameTeam(CombatTeam.Enemy, CombatTeam.Enemy));
        }

        [Test]
        public void Receiver_applies_mitigation_and_attacker_computes_outgoing()
        {
            var formula = new HalfFormula();
            Assert.AreEqual(40f, DamageRules.Outgoing(formula, Defender, 20f, DamageType.Magic));
            var v = new VitalsModel(100f, 0f);
            var r = DamageRules.Apply(new DamageRequest(40f, DamageType.Magic, CombatTeam.Enemy, null), CombatTeam.Player, v, formula, Defender);
            Assert.AreEqual(20f, r.Applied);
        }

        [Test]
        public void Dead_target_ignores_damage()
        {
            var v = new VitalsModel(10f, 0f);
            v.TakeDamage(10f);
            var r = DamageRules.Apply(new DamageRequest(5f, DamageType.Physical, CombatTeam.Enemy, null), CombatTeam.Player, v, null, Defender);
            Assert.AreEqual(0f, r.Applied);
            Assert.IsFalse(r.Killed);
        }
    }

    public class SpellAndCooldownTests
    {
        [Test]
        public void Cooldown_blocks_until_it_expires()
        {
            var cd = new Cooldown();
            Assert.IsTrue(cd.TryUse(10f, 1.5f));
            Assert.IsFalse(cd.TryUse(10.5f, 1.5f));
            Assert.AreEqual(1f, cd.Remaining(10.5f), 1e-4f);
            Assert.IsFalse(cd.IsReady(11.49f));
            Assert.IsTrue(cd.TryUse(11.5f, 1.5f));
        }

        [Test]
        public void Spell_spends_mana_and_fails_without_enough_mana()
        {
            var v = new VitalsModel(100f, 30f);
            var cd = new Cooldown();
            Assert.AreEqual(CastResult.Success, SpellRules.TryBegin(20f, 1f, v, cd, 0f));
            Assert.AreEqual(10f, v.Mana);

            Assert.AreEqual(CastResult.NotEnoughMana, SpellRules.TryBegin(20f, 1f, v, cd, 5f));
            Assert.AreEqual(10f, v.Mana, "a failed cast spends nothing");
            Assert.IsTrue(cd.IsReady(5f), "a failed cast does not start the cooldown");
        }

        [Test]
        public void Spell_on_cooldown_spends_nothing()
        {
            var v = new VitalsModel(100f, 100f);
            var cd = new Cooldown();
            Assert.AreEqual(CastResult.Success, SpellRules.TryBegin(30f, 4f, v, cd, 0f));
            Assert.AreEqual(CastResult.OnCooldown, SpellRules.TryBegin(30f, 4f, v, cd, 2f));
            Assert.AreEqual(70f, v.Mana);
            Assert.AreEqual(CastResult.Success, SpellRules.TryBegin(30f, 4f, v, cd, 4f));
            Assert.AreEqual(40f, v.Mana);
        }

        [Test]
        public void Dead_caster_cannot_cast()
        {
            var v = new VitalsModel(10f, 100f);
            v.TakeDamage(10f);
            Assert.AreEqual(CastResult.Dead, SpellRules.TryBegin(20f, 1f, v, new Cooldown(), 0f));
        }

        [Test]
        public void Heal_spell_is_capped_at_max_health()
        {
            var v = new VitalsModel(100f, 100f);
            v.TakeDamage(20f);
            var stats = new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f);
            var amount = SpellRules.HealAmount(35f, 1f, stats);
            Assert.AreEqual(50f, amount);
            Assert.AreEqual(20f, v.Heal(amount));
            Assert.AreEqual(100f, v.Health);
        }

        [Test]
        public void Spell_assets_defaults_match_the_design()
        {
            var fireball = ScriptableObject.CreateInstance<SpellDefinition>();
            try
            {
                Assert.AreEqual(20f, fireball.ManaCost);
                Assert.AreEqual(SpellKind.Projectile, fireball.Kind);
                Assert.AreEqual(DamageType.Magic, fireball.DamageType);
                Assert.AreEqual(StableId.Spell, fireball.IdCategory);
                Assert.IsTrue(StableId.IsValid(CombatIds.Fireball, StableId.Spell));
                Assert.IsTrue(StableId.IsValid(CombatIds.Heal, StableId.Spell));
            }
            finally
            {
                Object.DestroyImmediate(fireball);
            }
        }
    }

    public class ManaRegenTests
    {
        [Test]
        public void Mana_regenerates_only_out_of_combat()
        {
            var v = new VitalsModel(100f, 100f);
            v.TrySpendMana(50f);
            var regen = new OutOfCombatRegen(5f, 10f);

            regen.MarkCombat(0f);
            Assert.IsTrue(regen.IsInCombat(4.9f));
            Assert.AreEqual(0f, regen.Tick(v, 4.9f, 1f));
            Assert.AreEqual(50f, v.Mana);

            Assert.IsFalse(regen.IsInCombat(5f));
            Assert.AreEqual(10f, regen.Tick(v, 5f, 1f), 1e-4f);
            Assert.AreEqual(60f, v.Mana, 1e-4f);

            regen.MarkCombat(6f); // a new hit resets the timer
            Assert.AreEqual(0f, regen.Tick(v, 7f, 1f));
            Assert.AreEqual(60f, v.Mana, 1e-4f);
        }

        [Test]
        public void Regen_is_capped_and_stops_when_dead()
        {
            var v = new VitalsModel(100f, 100f);
            v.TrySpendMana(5f);
            var regen = new OutOfCombatRegen(5f, 10f);
            Assert.AreEqual(5f, regen.Tick(v, 100f, 1f), 1e-4f);
            Assert.AreEqual(100f, v.Mana);

            v.TrySpendMana(50f);
            v.TakeDamage(1000f);
            Assert.AreEqual(0f, regen.Tick(v, 200f, 1f));
        }
    }

    public class MeleeAndPotionTests
    {
        [Test]
        public void Melee_hits_each_target_once_per_swing()
        {
            var a = new FakeTarget();
            var b = new FakeTarget();
            var ally = new FakeTarget { Team = CombatTeam.Player };
            var corpse = new FakeTarget { IsAlive = false };
            var targets = new List<IDamageable> { a, b, ally, corpse, a };
            var swing = new MeleeSwing();
            var request = new DamageRequest(10f, DamageType.Physical, CombatTeam.Player, null);

            Assert.IsFalse(swing.TryHit(a, CombatTeam.Player, request, out _), "inactive swing hits nothing");

            swing.Begin();
            for (var frame = 0; frame < 4; frame++) // the hit window spans several frames
            {
                foreach (var t in targets) swing.TryHit(t, CombatTeam.Player, request, out _);
            }

            Assert.AreEqual(1, a.Calls);
            Assert.AreEqual(1, b.Calls);
            Assert.AreEqual(0, ally.Calls, "same team is ignored");
            Assert.AreEqual(0, corpse.Calls, "dead targets are ignored");
            Assert.AreEqual(2, swing.HitCount);

            swing.End();
            swing.Begin();
            swing.TryHit(a, CombatTeam.Player, request, out _);
            Assert.AreEqual(2, a.Calls, "a new swing can hit again");
        }

        [Test]
        public void Melee_arc_accepts_front_and_rejects_back_and_far()
        {
            var origin = Vector3.zero;
            Assert.IsTrue(MeleeRules.IsInArc(origin, Vector3.forward, new Vector3(0.5f, 1f, 1.5f), 2f, 70f));
            Assert.IsFalse(MeleeRules.IsInArc(origin, Vector3.forward, new Vector3(0f, 0f, -1.5f), 2f, 70f));
            Assert.IsFalse(MeleeRules.IsInArc(origin, Vector3.forward, new Vector3(0f, 0f, 3f), 2f, 70f));
        }

        [Test]
        public void Potion_effect_is_capped()
        {
            var v = new VitalsModel(100f, 100f);
            v.TakeDamage(20f);
            v.TrySpendMana(70f);
            var restored = ConsumableRules.Apply(v, new ConsumableEffect(50f, 40f));
            Assert.AreEqual(20f, restored.x);
            Assert.AreEqual(40f, restored.y);
            Assert.AreEqual(100f, v.Health);
            Assert.AreEqual(70f, v.Mana);
        }
    }
}

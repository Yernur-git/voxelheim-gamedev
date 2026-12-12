using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Enemies.Abilities;
using Voxelheim.Enemies.AI;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Progression;

namespace Voxelheim.Enemies.Tests
{
    /// <summary>Keep-distance rule of the goblin shaman (plain C#).</summary>
    public class KeepDistanceTests
    {
        private static KeepDistance New() => new KeepDistance(retreatBelow: 5.5f, retreatUntil: 7f, castRange: 8f, maxRetreatSeconds: 2.5f, restSeconds: 2f);

        [Test]
        public void Retreats_when_the_player_is_too_close_and_holds_until_far_enough()
        {
            var k = New();
            Assert.AreEqual(RangedMove.Retreat, k.Decide(3f, 0f));
            Assert.IsTrue(k.IsRetreating);
            Assert.IsFalse(k.CanCast(3f), "no cast while backing off");
            Assert.AreEqual(RangedMove.Retreat, k.Decide(6f, 0.5f), "hysteresis: keeps backing off until retreatUntil");
            Assert.AreEqual(RangedMove.Hold, k.Decide(7.2f, 1f));
            Assert.IsFalse(k.IsRetreating);
        }

        [Test]
        public void Attacks_in_range_and_approaches_beyond_it()
        {
            var k = New();
            Assert.AreEqual(RangedMove.Hold, k.Decide(6.5f, 0f));
            Assert.IsTrue(k.CanCast(6.5f));
            Assert.AreEqual(RangedMove.Hold, k.Decide(8f, 0.1f));
            Assert.IsTrue(k.CanCast(8f));
            Assert.AreEqual(RangedMove.Approach, k.Decide(8.5f, 0.2f));
            Assert.IsFalse(k.CanCast(8.5f));
        }

        [Test]
        public void Cornered_caster_stands_and_casts_for_a_while_then_may_retreat_again()
        {
            var k = New();
            Assert.AreEqual(RangedMove.Retreat, k.Decide(3f, 0f));
            Assert.AreEqual(RangedMove.Hold, k.Decide(3f, 2.6f), "retreat timed out: cornered");
            Assert.IsTrue(k.CanCast(3f));
            Assert.AreEqual(RangedMove.Hold, k.Decide(3f, 4f), "resting");
            Assert.AreEqual(RangedMove.Retreat, k.Decide(3f, 4.7f), "rest over");

            k.GiveUp(5f); // no NavMesh behind
            Assert.AreEqual(RangedMove.Hold, k.Move);
            Assert.AreEqual(RangedMove.Hold, k.Decide(3f, 6f));
        }

        [Test]
        public void Reset_forgets_retreat_and_rest()
        {
            var k = New();
            k.Decide(3f, 0f);
            k.GiveUp(0f);
            k.Reset();
            Assert.AreEqual(RangedMove.Retreat, k.Decide(3f, 0.1f));
        }
    }

    /// <summary>Boss phase logic (plain C#): thresholds, enrage, summons, slam cooldown.</summary>
    public class BossFightTests
    {
        private static BossFight Guardian() => new BossFight(new[]
        {
            new BossPhase(0.66f, summonCount: 2, slamEnabled: true),
            new BossPhase(0.33f, summonCount: 2, slamEnabled: true, enraged: true, attackSpeedMultiplier: 1.4f, moveSpeedMultiplier: 1.15f, damageMultiplier: 1.15f),
        }, slamCooldown: 8f);

        private static BossFight Warchief() => new BossFight(new[]
        {
            new BossPhase(0.5f, slamEnabled: true, enraged: true, attackSpeedMultiplier: 1.35f, moveSpeedMultiplier: 1.3f, damageMultiplier: 1.3f),
        }, slamCooldown: 7f);

        [Test]
        public void Thresholds_fire_once_in_order_and_summon_once_per_phase()
        {
            var fight = Guardian();
            var entered = new List<int>();
            fight.PhaseEntered += entered.Add;

            fight.OnHealthChanged(500f, 650f);
            Assert.AreEqual(1, fight.Phase);
            Assert.AreEqual(0, fight.TakePendingSummons());

            fight.OnHealthChanged(420f, 650f); // 64.6 %
            Assert.AreEqual(2, fight.Phase);
            Assert.AreEqual(2, fight.TakePendingSummons());
            fight.OnHealthChanged(400f, 650f);
            fight.OnHealthChanged(300f, 650f);
            Assert.AreEqual(0, fight.TakePendingSummons(), "phase 2 summons only once");

            fight.OnHealthChanged(200f, 650f); // 30.8 %
            Assert.AreEqual(3, fight.Phase);
            Assert.AreEqual(2, fight.TakePendingSummons());
            fight.OnHealthChanged(10f, 650f);
            Assert.AreEqual(0, fight.TakePendingSummons());
            CollectionAssert.AreEqual(new[] { 2, 3 }, entered);
        }

        [Test]
        public void A_big_hit_enters_every_crossed_phase_in_order()
        {
            var fight = Guardian();
            var entered = new List<int>();
            fight.PhaseEntered += entered.Add;
            fight.OnHealthChanged(100f, 650f);
            CollectionAssert.AreEqual(new[] { 2, 3 }, entered);
            Assert.AreEqual(4, fight.TakePendingSummons());
            Assert.AreEqual(3, fight.Phase);
        }

        [Test]
        public void Phase_never_goes_backwards()
        {
            var fight = Guardian();
            fight.OnHealthChanged(300f, 650f);
            Assert.AreEqual(2, fight.Phase);
            fight.OnHealthChanged(650f, 650f); // healed
            Assert.AreEqual(2, fight.Phase);
            fight.OnHealthChanged(float.NaN, 650f);
            fight.OnHealthChanged(10f, 0f);
            Assert.AreEqual(2, fight.Phase);
        }

        [Test]
        public void Enrage_fires_once_with_faster_harder_attacks()
        {
            var fight = Warchief();
            var enraged = 0;
            fight.Enraged += () => enraged++;
            Assert.AreEqual(1f, fight.DamageMultiplier);
            Assert.AreEqual(1f, fight.AttackSpeedMultiplier);

            fight.OnHealthChanged(140f, 260f);
            Assert.AreEqual(0, enraged);
            fight.OnHealthChanged(129f, 260f);
            fight.OnHealthChanged(60f, 260f);
            fight.OnHealthChanged(1f, 260f);
            Assert.AreEqual(1, enraged);
            Assert.IsTrue(fight.IsEnraged);
            Assert.AreEqual(1.3f, fight.DamageMultiplier, 1e-5f);
            Assert.AreEqual(1.35f, fight.AttackSpeedMultiplier, 1e-5f);
            Assert.AreEqual(1.3f, fight.MoveSpeedMultiplier, 1e-5f);
        }

        [Test]
        public void No_summons_or_slams_after_death()
        {
            var fight = Guardian();
            fight.OnHealthChanged(300f, 650f);
            Assert.AreEqual(2, fight.PendingSummons);
            fight.Kill();
            Assert.AreEqual(0, fight.PendingSummons);
            Assert.AreEqual(0, fight.TakePendingSummons());
            fight.OnHealthChanged(10f, 650f);
            Assert.AreEqual(2, fight.Phase, "no phase change after death");
            Assert.AreEqual(0, fight.TakePendingSummons());
            Assert.IsFalse(fight.TryStartSlam(100f, 1f, 9f));
        }

        [Test]
        public void Slam_starts_in_the_slam_phase_right_away_then_on_cooldown_and_in_range_only()
        {
            var fight = Warchief();
            Assert.IsFalse(fight.TryStartSlam(0f, 3f, 9f), "phase 1: no slam");
            fight.OnHealthChanged(100f, 260f);
            Assert.IsFalse(fight.TryStartSlam(10f, 12f, 9f), "too far");
            Assert.IsTrue(fight.TryStartSlam(10f, 5f, 9f), "first slam right after the enrage");
            Assert.IsFalse(fight.TryStartSlam(16.9f, 5f, 9f), "cooldown");
            Assert.IsTrue(fight.TryStartSlam(17f, 5f, 9f));
        }

        [Test]
        public void Reset_starts_a_new_life_in_phase_one()
        {
            var fight = Guardian();
            fight.OnHealthChanged(100f, 650f);
            fight.Kill();
            fight.Reset();
            Assert.AreEqual(1, fight.Phase);
            Assert.IsFalse(fight.IsDead);
            Assert.IsFalse(fight.IsEnraged);
            Assert.IsFalse(fight.SlamEnabled);
            Assert.AreEqual(0, fight.PendingSummons);
            fight.OnHealthChanged(400f, 650f);
            Assert.AreEqual(2, fight.TakePendingSummons(), "phase 2 summons again in the new life");
        }

        [Test]
        public void Thresholds_must_be_descending()
        {
            Assert.Throws<ArgumentException>(() => new BossFight(new[] { new BossPhase(0.3f), new BossPhase(0.6f) }, 5f));
        }
    }

    /// <summary>Telegraph → impact → recover timing (plain C#).</summary>
    public class SlamSequenceTests
    {
        [Test]
        public void Impact_and_finish_are_raised_once_each()
        {
            var slam = new SlamSequence(0.8f, 0.5f);
            Assert.IsFalse(slam.IsBusy);
            slam.Begin(10f, Vector3.zero, new Vector3(3f, 0f, 0f));
            Assert.IsTrue(slam.IsBusy);
            Assert.AreEqual(SlamStage.Telegraph, slam.Stage);
            Assert.AreEqual(0.5f, slam.TelegraphProgress(10.4f), 1e-4f);
            Assert.AreEqual(SlamEvent.None, slam.Tick(10.79f));
            Assert.AreEqual(SlamEvent.Impact, slam.Tick(10.8f));
            Assert.AreEqual(SlamEvent.None, slam.Tick(10.9f));
            Assert.IsTrue(slam.IsBusy, "recovering");
            Assert.AreEqual(SlamEvent.Finished, slam.Tick(11.3f));
            Assert.AreEqual(SlamEvent.None, slam.Tick(12f));
            Assert.IsFalse(slam.IsBusy);
        }

        [Test]
        public void Cancel_skips_the_impact()
        {
            var slam = new SlamSequence(0.8f, 0.5f);
            slam.Begin(0f, Vector3.zero, Vector3.one);
            slam.Cancel();
            Assert.IsFalse(slam.IsBusy);
            Assert.AreEqual(SlamEvent.None, slam.Tick(5f));
        }
    }

    /// <summary>Boss adds through the encounter core: IDs, cap, XP once, dismissed without reward on boss death.</summary>
    public class BossAddTests
    {
        private const string Boss = "enemy.ruins_guardian";
        private const string Skeleton = "enemy.skeleton_guard";

        /// <summary>A boss stand-in that dismisses its adds from Despawn, like BossAbility.OnDespawned.</summary>
        private sealed class FakeBoss : IEncounterActor
        {
            public readonly EnemyHealthModel Health = new EnemyHealthModel(new CharacterStats(100f, 0f, 0f, 0f, 1f, 0f));
            public readonly BossAddRoster Roster = new BossAddRoster();
            public IEnemySummoner Summoner;
            public string EncounterId;

            public FakeBoss()
            {
                Health.Died += () =>
                {
                    Roster.DismissAll(Summoner);
                    Killed?.Invoke(this);
                };
            }

            public Vector3 Position => Vector3.zero;
            public event Action<IEncounterActor> Killed;
            public event Action<IEncounterActor> DeathSequenceFinished;

            public void Spawn(in EncounterRequest request)
            {
                EncounterId = request.EncounterId;
                Health.Reset(new CharacterStats(100f, 0f, 0f, 0f, 1f, 0f));
                Roster.Clear();
            }

            public void Despawn() => Roster.DismissAll(Summoner);

            public void Kill() => Health.Apply(new DamageRequest(1000f, DamageType.Physical, CombatTeam.Player, null), null);

            public void FinishDeath() => DeathSequenceFinished?.Invoke(this);
        }

        private EncounterCore _core;
        private ProgressionState _progression;
        private FakeBoss _boss;
        private List<FakeActor> _adds;
        private List<EnemyDefeatedInfo> _defeated;

        [SetUp]
        public void SetUp()
        {
            _progression = new ProgressionState(
                new List<RaceInfo> { new RaceInfo("race.human", "race.human.name", new CharacterStats(100f, 100f, 15f, 15f, 1f, 10f)) },
                new LevelCurve(new[] { 100000 }, new StatBlock(10f, 5f, 1f, 1f, 0f, 1f)),
                FactionModifiers.CreateDefault());
            _core = new EncounterCore(1) { Progression = _progression }; // cap 1: only the boss fits
            _adds = new List<FakeActor>();
            _defeated = new List<EnemyDefeatedInfo>();
            _core.EnemyDefeated += _defeated.Add;
            _core.RegisterType(Boss, 400, () => _boss = new FakeBoss { Summoner = _core });
            _core.RegisterType(Skeleton, 45, () =>
            {
                var a = new FakeActor();
                _adds.Add(a);
                return a;
            });
        }

        private string Summon()
        {
            var id = _boss.Roster.Next(_boss.EncounterId);
            Assert.IsTrue(_core.TrySummon(new EncounterRequest(id, Skeleton, Vector3.one, Quaternion.identity), out var actor), id);
            Assert.IsNotNull(actor);
            return id;
        }

        private int Xp => _progression.Snapshot.Xp;

        [Test]
        public void Add_ids_are_built_from_the_boss_encounter_id()
        {
            Assert.AreEqual("floor.ruins_3.guardian_add_1#12", BossAddRoster.AddId("floor.ruins_3.guardian#12", 1));
            Assert.AreEqual("floor.ruins_3.guardian_add_4#12", BossAddRoster.AddId("floor.ruins_3.guardian#12", 4));
            Assert.IsTrue(EncounterIds.IsEncounterId(BossAddRoster.AddId("floor.ruins_3.guardian#12", 2)));
            Assert.AreEqual(EncounterIds.Create("floor.ruins_3.guardian_add_3", 12), BossAddRoster.AddId("floor.ruins_3.guardian#12", 3));
            Assert.AreEqual("test_boss.add_1", BossAddRoster.AddId("test_boss", 1), "non-standard boss IDs still give unique add IDs");

            var roster = new BossAddRoster();
            Assert.AreEqual("floor.ruins_3.guardian_add_1#7", roster.Next("floor.ruins_3.guardian#7"));
            Assert.AreEqual("floor.ruins_3.guardian_add_2#7", roster.Next("floor.ruins_3.guardian#7"));
            Assert.AreEqual(2, roster.SummonedCount);
        }

        [Test]
        public void Summons_are_not_blocked_by_the_active_cap()
        {
            var bossId = EncounterIds.Create("floor.ruins_3.guardian", 12);
            Assert.IsTrue(_core.TryActivate(new EncounterRequest(bossId, Boss, Vector3.zero, Quaternion.identity)));
            Assert.IsFalse(_core.TryActivate(new EncounterRequest("spawn.forest_edge#1", Skeleton, Vector3.zero, Quaternion.identity)), "cap reached for World");
            for (var i = 0; i < 4; i++) Summon();
            Assert.AreEqual(5, _core.ActiveCount);
            CollectionAssert.AreEquivalent(new[]
            {
                bossId, "floor.ruins_3.guardian_add_1#12", "floor.ruins_3.guardian_add_2#12", "floor.ruins_3.guardian_add_3#12", "floor.ruins_3.guardian_add_4#12",
            }, _core.ActiveEncounterIds);
            Assert.AreEqual(4, _boss.Roster.CountActive(_core));
            Assert.IsTrue(_core.IsActive("floor.ruins_3.guardian_add_4#12"));
        }

        [Test]
        public void Killed_adds_give_xp_once_and_boss_death_dismisses_the_rest_without_reward()
        {
            var bossId = EncounterIds.Create("floor.ruins_3.guardian", 12);
            Assert.IsTrue(_core.TryActivate(new EncounterRequest(bossId, Boss, Vector3.zero, Quaternion.identity)));
            var a1 = Summon();
            var a2 = Summon();
            var a3 = Summon();

            _adds[0].Hit(1000f);
            _adds[0].RaiseKilledAgain();
            Assert.AreEqual(45, Xp, "one add killed: its XP once");
            Assert.AreEqual(1, _defeated.Count);
            Assert.AreEqual(a1, _defeated[0].EncounterId);

            _boss.Kill();
            Assert.AreEqual(45 + 400, Xp, "boss XP; the two living adds give nothing");
            Assert.AreEqual(2, _defeated.Count);
            Assert.AreEqual(bossId, _defeated[1].EncounterId);
            Assert.IsFalse(_core.IsActive(a2));
            Assert.IsFalse(_core.IsActive(a3));
            Assert.IsFalse(_core.WasDefeated(a2), "dismissed, not defeated");
            Assert.IsFalse(_adds[1].Visible);
            Assert.IsFalse(_adds[2].Visible);
            Assert.AreEqual(0, _boss.Roster.SummonedCount);
            CollectionAssert.IsEmpty(_core.ActiveEncounterIds, "nothing alive: dying bodies and dismissed adds are not active");

            // Late kill events of dismissed adds are ignored.
            _adds[1].Hit(1000f);
            Assert.AreEqual(45 + 400, Xp);
            Assert.AreEqual(2, _defeated.Count);
        }

        [Test]
        public void Deactivate_all_with_a_boss_that_dismisses_its_adds_on_despawn_is_safe()
        {
            Assert.IsTrue(_core.TryActivate(new EncounterRequest(EncounterIds.Create("floor.ruins_3.guardian", 3), Boss, Vector3.zero, Quaternion.identity)));
            Summon();
            Summon();
            Assert.AreEqual(3, _core.ActiveCount);
            Assert.DoesNotThrow(() => _core.ResetForNewGame());
            Assert.AreEqual(0, _core.ActiveCount);
            Assert.AreEqual(0, Xp);
            Assert.AreEqual(0, _defeated.Count);
            foreach (var add in _adds) Assert.IsFalse(add.Visible);
        }

        [Test]
        public void Boss_and_caster_abilities_expose_the_right_combat_views()
        {
            Assert.IsTrue(typeof(IBossTarget).IsAssignableFrom(typeof(BossAbility)));
            Assert.IsFalse(typeof(IBossTarget).IsAssignableFrom(typeof(EnemyController)), "regular enemies are not bosses");
            Assert.IsFalse(typeof(IBossTarget).IsAssignableFrom(typeof(RangedCasterAbility)));
            Assert.IsTrue(typeof(ICombatTarget).IsAssignableFrom(typeof(EnemyController)));
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.AI;
using Voxelheim.Core;
using Voxelheim.Enemies.AI;
using Voxelheim.Enemies.Encounters;

namespace Voxelheim.Enemies.Abilities
{
    /// <summary>
    /// Boss / mini-boss behaviour on top of the shared enemy AI (enemy.goblin_warchief, enemy.ruins_guardian):
    /// <list type="bullet">
    /// <item>Phases by health (<see cref="BossFight"/>): damage, move and attack speed multipliers, enrage (material
    /// swap + pulse), summons.</item>
    /// <item>A telegraphed slam (<see cref="SlamSequence"/>): a <see cref="GroundTelegraph"/> ring where it will land,
    /// then area damage to hostile <see cref="IDamageable"/>s inside the radius (<see cref="Damageables.FindHostile"/>).
    /// With <see cref="leap"/> the boss jumps onto the ring (warchief), otherwise it strikes the ground in front of
    /// itself (guardian).</item>
    /// <item>Adds through the encounter manager (<see cref="IEnemySummoner"/>): IDs from the boss's encounter ID
    /// (<see cref="BossAddRoster"/>), normal XP once each; when the boss dies or leaves, adds still alive are dismissed
    /// without reward.</item>
    /// </list>
    /// Registered in <see cref="CombatTargets"/> as <see cref="IBossTarget"/> (display only) instead of the controller.
    /// </summary>
    public sealed class BossAbility : EnemyAbility, IBossTarget
    {
        /// <summary>Renderer whose materials change when the boss enrages.</summary>
        [Serializable]
        public struct EnrageMaterials
        {
            public Renderer renderer;
            public Material[] normal;
            public Material[] enraged;
        }

        [Header("Boss")]
        [SerializeField, Tooltip("Final boss (true) or mini-boss (false); shown by the UI boss bar.")]
        private bool finalBoss;
        [SerializeField, Tooltip("Phases 2, 3… in order of descending health fraction.")]
        private BossPhase[] phases = Array.Empty<BossPhase>();

        [Header("Slam")]
        [SerializeField] private GroundTelegraph telegraph;
        [SerializeField, Tooltip("Leap onto the target (warchief) instead of striking the ground in front (guardian).")]
        private bool leap;
        [SerializeField, Min(0.1f)] private float telegraphSeconds = 0.8f;
        [SerializeField, Min(0f)] private float recoverSeconds = 0.6f;
        [SerializeField, Min(0.5f)] private float slamCooldown = 7f;
        [SerializeField, Min(0.5f), Tooltip("Slam is used when the target is this close (m).")]
        private float slamTriggerDistance = 9f;
        [SerializeField, Min(0f), Tooltip("Leap: farthest landing point. Ground slam: impact point distance in front.")]
        private float slamReach = 9f;
        [SerializeField, Min(0.5f)] private float slamRadius = 2.6f;
        [SerializeField, Min(0f)] private float slamBaseDamage = 12f;
        [SerializeField, Min(0.05f), Tooltip("Leap: seconds in the air before the impact.")]
        private float leapAirSeconds = 0.5f;
        [SerializeField, Min(0f)] private float leapHeight = 2.2f;
        [SerializeField, Tooltip("Layers the slam can hit.")]
        private LayerMask slamMask = ~0;

        [Header("Adds")]
        [SerializeField, Tooltip("Enemy type of the adds (empty: no summons).")]
        private string addEnemyTypeId;
        [SerializeField, Min(0), Tooltip("Most adds alive at once (prewarm).")]
        private int maxAddsAlive = 4;
        [SerializeField, Min(0.5f)] private float addSpawnRadius = 3f;

        [Header("Enrage visuals")]
        [SerializeField] private EnrageMaterials[] enrageMaterials = Array.Empty<EnrageMaterials>();
        [SerializeField, Min(0f)] private float enragePulseSeconds = 0.35f;
        [SerializeField, Min(0f)] private float enragePulseScale = 0.12f;

        private readonly Collider[] _overlap = new Collider[16];
        private readonly IDamageable[] _damaged = new IDamageable[4];
        private readonly BossAddRoster _roster = new BossAddRoster();
        private BossFight _fight;
        private SlamSequence _slam;
        private bool _attackPlayed;
        private bool _airborne;
        private Vector3 _leapGround;
        private float _pulseUntil = -1f;
        private Vector3 _baseScale = Vector3.one;

        public BossFight Fight => _fight;
        public SlamSequence Slam => _slam;
        public BossAddRoster Roster => _roster;
        public GroundTelegraph Telegraph => telegraph;
        public bool Leaps => leap;
        public float SlamRadius => slamRadius;

        /// <summary>Raised on every phase change (2, 3…); for UI callouts and effects.</summary>
        public event Action<int> PhaseChanged;

        /// <summary>Raised once per life when the boss enrages.</summary>
        public event Action BossEnraged;

        /// <summary>Raised after each telegraphed impact with the number of targets hit.</summary>
        public event Action<int> SlamLanded;

        public override bool IsBusy => _slam != null && _slam.IsBusy;
        public override ICombatTarget CombatTargetView => this;
        public override string SummonTypeId => string.IsNullOrEmpty(addEnemyTypeId) ? null : addEnemyTypeId;
        public override int MaxSummonsAlive => string.IsNullOrEmpty(addEnemyTypeId) ? 0 : maxAddsAlive;
        public override int PrewarmCount => 1;

        // ------------------------------------------------------------------ IBossTarget (display only)

        public bool IsFinalBoss => finalBoss;
        public int Phase => _fight != null ? _fight.Phase : 1;

        private ICombatTarget OwnerTarget => Owner;
        string ICombatTarget.NameKey => OwnerTarget?.NameKey;
        string ICombatTarget.DefaultName => OwnerTarget != null ? OwnerTarget.DefaultName : name;
        int ICombatTarget.Level => OwnerTarget?.Level ?? 1;
        float ICombatTarget.Health => OwnerTarget?.Health ?? 0f;
        float ICombatTarget.MaxHealth => OwnerTarget?.MaxHealth ?? 0f;
        bool ICombatTarget.IsAlive => OwnerTarget != null && OwnerTarget.IsAlive;
        bool ICombatTarget.IsEngaged => OwnerTarget != null && (OwnerTarget.IsEngaged || IsBusy);
        float ICombatTarget.LastDamagedTime => OwnerTarget?.LastDamagedTime ?? -1f;
        Vector3 ICombatTarget.LabelPosition => OwnerTarget?.LabelPosition ?? transform.position;

        /// <summary>Editor/test setup.</summary>
        public void Configure(bool isFinalBoss, BossPhase[] bossPhases, GroundTelegraph ring, bool leapSlam, string addTypeId)
        {
            finalBoss = isFinalBoss;
            phases = bossPhases ?? Array.Empty<BossPhase>();
            telegraph = ring;
            leap = leapSlam;
            addEnemyTypeId = addTypeId;
        }

        protected override void OnAttached()
        {
            _fight = new BossFight(phases, slamCooldown);
            _slam = new SlamSequence(telegraphSeconds, recoverSeconds);
            _fight.PhaseEntered += OnPhaseEntered;
            _fight.Enraged += OnEnraged;
            _baseScale = transform.localScale;
            if (telegraph != null) telegraph.EnsureBuilt();
        }

        public override void OnSpawned()
        {
            _fight.Reset();
            _slam.Cancel();
            _roster.Clear();
            _attackPlayed = false;
            EndAirborne(false);
            var agent = Owner.Agent;
            if (agent != null) agent.updatePosition = true;
            _pulseUntil = -1f;
            transform.localScale = _baseScale;
            ApplyMaterials(false);
            if (telegraph != null) telegraph.Hide();
        }

        public override void OnDespawned()
        {
            CancelSlam();
            _fight?.Kill();
            _roster.DismissAll(Owner.Summoner);
            transform.localScale = _baseScale;
        }

        public override void OnDied()
        {
            CancelSlam();
            _fight.Kill();
            _roster.DismissAll(Owner.Summoner); // adds still alive leave without reward
            transform.localScale = _baseScale;
        }

        public override void OnDamaged(in DamageResult result)
        {
            var target = OwnerTarget;
            if (target == null) return;
            _fight.OnHealthChanged(target.Health, target.MaxHealth);
        }

        public override void Tick(float now)
        {
            if (_fight == null || _fight.IsDead) return;
            UpdatePulse(now);

            var summons = _fight.TakePendingSummons();
            for (var i = 0; i < summons; i++) SummonAdd(i, summons);

            if (_slam.IsBusy)
            {
                UpdateSlam(now);
                return;
            }

            if (!_fight.SlamEnabled || !Owner.IsEngaged || !Owner.TryGetTargetPosition(out var target)) return;
            if (_fight.TryStartSlam(now, Owner.HorizontalDistanceTo(target), slamTriggerDistance)) BeginSlam(now, target);
        }

        // ------------------------------------------------------------------ phases

        private void OnPhaseEntered(int phase)
        {
            Owner.SetCombatModifiers(_fight.DamageMultiplier, _fight.MoveSpeedMultiplier, _fight.AttackSpeedMultiplier);
            PhaseChanged?.Invoke(phase);
        }

        private void OnEnraged()
        {
            ApplyMaterials(true);
            _pulseUntil = Time.time + enragePulseSeconds;
            BossEnraged?.Invoke();
        }

        private void UpdatePulse(float now)
        {
            if (_pulseUntil < 0f) return;
            if (now >= _pulseUntil)
            {
                _pulseUntil = -1f;
                transform.localScale = _baseScale;
                return;
            }

            var t = 1f - (_pulseUntil - now) / Mathf.Max(0.01f, enragePulseSeconds);
            transform.localScale = _baseScale * (1f + enragePulseScale * Mathf.Sin(t * Mathf.PI));
        }

        private void ApplyMaterials(bool enraged)
        {
            for (var i = 0; i < enrageMaterials.Length; i++)
            {
                var entry = enrageMaterials[i];
                var set = enraged ? entry.enraged : entry.normal;
                if (entry.renderer != null && set != null && set.Length > 0) entry.renderer.sharedMaterials = set;
            }
        }

        // ------------------------------------------------------------------ adds

        private void SummonAdd(int indexInWave, int waveSize)
        {
            var summoner = Owner.Summoner;
            if (summoner == null || string.IsNullOrEmpty(addEnemyTypeId) || string.IsNullOrEmpty(Owner.EncounterId)) return;
            var id = _roster.Next(Owner.EncounterId);

            var position = transform.position;
            // Wave 1 to the boss's sides, later waves turned by 45° so they do not stack on the first.
            var wave = (_roster.SummonedCount - 1) / Mathf.Max(1, waveSize);
            var angle = transform.eulerAngles.y + 90f + 360f * indexInWave / Mathf.Max(1, waveSize) + 45f * wave;
            var offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * addSpawnRadius;
            var spot = position + offset;
            var agent = Owner.Agent;
            var mask = agent != null ? agent.areaMask : NavMesh.AllAreas;
            if (NavMesh.SamplePosition(spot, out var hit, addSpawnRadius, mask)) spot = hit.position;
            else spot = position;

            var facing = Owner.TryGetTargetPosition(out var target) ? target - spot : transform.forward;
            facing.y = 0f;
            var rotation = facing.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(facing) : transform.rotation;
            if (summoner.TrySummon(new EncounterRequest(id, addEnemyTypeId, spot, rotation), out var actor) && actor is EnemyController add)
            {
                add.Alert();
            }
        }

        // ------------------------------------------------------------------ slam

        private void BeginSlam(float now, Vector3 target)
        {
            var origin = transform.position;
            var toTarget = target - origin;
            toTarget.y = 0f;
            var distance = toTarget.magnitude;
            var direction = distance > 0.01f ? toTarget / distance : transform.forward;
            var point = origin + direction * Mathf.Min(distance, slamReach);
            var agent = Owner.Agent;
            var mask = agent != null ? agent.areaMask : NavMesh.AllAreas;
            if (NavMesh.SamplePosition(point, out var hit, 2f, mask)) point = hit.position;
            else if (leap) point = origin; // nowhere to land: slam in place
            else point.y = origin.y;

            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            transform.rotation = Quaternion.LookRotation(direction);
            _slam.Begin(now, origin, point);
            _attackPlayed = false;
            if (telegraph != null) telegraph.Show(point, slamRadius, Owner.ActiveParent);
        }

        private void UpdateSlam(float now)
        {
            var ev = _slam.Tick(now);
            if (telegraph != null && telegraph.IsShown) telegraph.SetProgress(_slam.TelegraphProgress(now));

            if (_slam.Stage == SlamStage.Telegraph)
            {
                var hitDelay = Owner.Definition != null ? Owner.Definition.AttackHitDelay / Owner.AttackSpeedMultiplier : 0.4f;
                if (!_attackPlayed && now >= _slam.ImpactTime - hitDelay)
                {
                    _attackPlayed = true;
                    Owner.PlayAttackAnimation();
                }

                if (leap) UpdateLeap(now);
                else Owner.TurnTowards(_slam.Point, Time.deltaTime);
            }

            if (ev == SlamEvent.Impact)
            {
                if (leap) EndAirborne(true);
                var hits = DealSlamDamage(_slam.Point);
                if (telegraph != null) telegraph.Hide();
                SlamLanded?.Invoke(hits);
            }
            else if (ev == SlamEvent.Finished)
            {
                Owner.ResumeAi();
            }
        }

        private void UpdateLeap(float now)
        {
            var airStart = _slam.ImpactTime - leapAirSeconds;
            if (now < airStart) return;
            var agent = Owner.Agent;
            if (!_airborne)
            {
                _airborne = true;
                _leapGround = _slam.Origin;
                if (agent != null && agent.isActiveAndEnabled) agent.updatePosition = false;
            }

            var t = Mathf.Clamp01((now - airStart) / leapAirSeconds);
            _leapGround = Vector3.Lerp(_slam.Origin, _slam.Point, t);
            transform.position = _leapGround + Vector3.up * (leapHeight * 4f * t * (1f - t));
        }

        /// <summary>Lands: the agent continues from the landing point (or from the ground below when cancelled).</summary>
        private void EndAirborne(bool landed)
        {
            if (!_airborne) return;
            _airborne = false;
            var agent = Owner.Agent;
            var position = landed ? _slam.Point : _leapGround;
            transform.position = position;
            if (agent == null || !agent.isActiveAndEnabled) return;
            agent.Warp(position);
            agent.updatePosition = true;
        }

        private void CancelSlam()
        {
            if (_slam == null) return;
            if (_slam.IsBusy) EndAirborne(false);
            _slam.Cancel();
            if (telegraph != null) telegraph.Hide();
        }

        private int DealSlamDamage(Vector3 point)
        {
            var amount = Owner.ComputeOutgoingDamage(slamBaseDamage, DamageType.Physical);
            var top = point + Vector3.up * 2.2f;
            var count = Physics.OverlapCapsuleNonAlloc(point + Vector3.up * 0.2f, top, slamRadius, _overlap, slamMask, QueryTriggerInteraction.Ignore);
            var damaged = 0;
            for (var i = 0; i < count; i++)
            {
                var target = Damageables.FindHostile(_overlap[i], CombatTeam.Enemy);
                if (target == null || Contains(target, damaged)) continue;
                if (damaged < _damaged.Length) _damaged[damaged++] = target;
                if (amount > 0f) target.ApplyDamage(new DamageRequest(amount, DamageType.Physical, CombatTeam.Enemy, gameObject));
            }

            for (var i = 0; i < _damaged.Length; i++) _damaged[i] = null;
            for (var i = 0; i < count; i++) _overlap[i] = null;
            return damaged;
        }

        private bool Contains(IDamageable target, int count)
        {
            for (var i = 0; i < count; i++)
            {
                if (ReferenceEquals(_damaged[i], target)) return true;
            }

            return false;
        }
    }
}

using System;

namespace Voxelheim.Enemies.AI
{
    public enum EnemyState
    {
        Patrol = 0,
        Chase = 1,
        Attack = 2,
        Return = 3,
        Dead = 4,
    }

    /// <summary>Distances and timings of one enemy archetype (from <see cref="EnemyDefinition"/>).</summary>
    public readonly struct EnemyBrainSettings
    {
        public readonly float DetectRange;
        public readonly float LoseRange;
        public readonly float AttackRange;
        public readonly float LeashRange;
        public readonly float AttackCooldown;

        /// <summary>Close enough to the spawn point to patrol again.</summary>
        public readonly float HomeArriveDistance;

        /// <summary>Attack keeps going until the target is this many times the attack range away (no jitter).</summary>
        public const float AttackExitFactor = 1.25f;

        /// <summary>While returning, re-aggro only within this fraction of the leash (no ping-pong at the edge).</summary>
        public const float ReaggroLeashFactor = 0.5f;

        public EnemyBrainSettings(float detectRange, float loseRange, float attackRange, float leashRange,
            float attackCooldown, float homeArriveDistance = 1f)
        {
            DetectRange = detectRange;
            LoseRange = loseRange < detectRange ? detectRange : loseRange;
            AttackRange = attackRange;
            LeashRange = leashRange;
            AttackCooldown = attackCooldown;
            HomeArriveDistance = homeArriveDistance;
        }
    }

    /// <summary>What the enemy knows this frame (filled by the MonoBehaviour from the scene).</summary>
    public readonly struct EnemyPerception
    {
        /// <summary>A living, hostile target exists.</summary>
        public readonly bool HasTarget;

        public readonly float TargetDistance;

        /// <summary>Distance from the enemy to its spawn (home) point.</summary>
        public readonly float HomeDistance;

        public EnemyPerception(bool hasTarget, float targetDistance, float homeDistance)
        {
            HasTarget = hasTarget;
            TargetDistance = hasTarget ? targetDistance : float.PositiveInfinity;
            HomeDistance = homeDistance;
        }

        public static EnemyPerception NoTarget(float homeDistance) => new EnemyPerception(false, float.PositiveInfinity, homeDistance);
    }

    /// <summary>
    /// Plain C# enemy state machine (no Unity calls, fully unit-tested). The driver calls
    /// <see cref="Tick"/> every AI update with the current perception and time.
    /// <code>
    ///            target within detect (and home within leash) / took damage
    ///   Patrol ───────────────────────────────────────────────────────────► Chase
    ///     ▲                                                                 │  ▲
    ///     │ home reached                         target within attack range │  │ target beyond
    ///     │                                                                 ▼  │ attack × 1.25
    ///   Return ◄──── target lost / beyond lose range / beyond leash ──── Attack (hits on cooldown)
    ///     │  ▲                                                              │
    ///     │  └───────────── target lost / beyond leash ─────────────────────┘
    ///     └─ target within detect and home within leash × 0.5 ─► Chase
    ///   any state ── Kill() ──► Dead (terminal until Reset)
    /// </code>
    /// </summary>
    public sealed class EnemyBrain
    {
        private EnemyBrainSettings _settings;
        private float _nextAttackTime;

        public EnemyBrain(in EnemyBrainSettings settings)
        {
            _settings = settings;
            State = EnemyState.Patrol;
        }

        public EnemyState State { get; private set; }
        public EnemyBrainSettings Settings => _settings;
        public bool IsDead => State == EnemyState.Dead;

        /// <summary>Raised with (previous, next) on every state change.</summary>
        public event Action<EnemyState, EnemyState> StateChanged;

        /// <summary>Back to Patrol with a ready attack (spawn / reuse from the pool).</summary>
        public void Reset(in EnemyBrainSettings settings)
        {
            _settings = settings;
            _nextAttackTime = 0f;
            State = EnemyState.Patrol;
        }

        /// <summary>
        /// New distances/timings without leaving the current state (boss phases: faster attacks). The running
        /// attack cooldown is kept.
        /// </summary>
        public void ApplySettings(in EnemyBrainSettings settings)
        {
            _settings = settings;
        }

        public void Kill()
        {
            SetState(EnemyState.Dead);
        }

        /// <summary>Being hit makes a patrolling (or returning, if near home) enemy chase.</summary>
        public void NotifyDamaged(in EnemyPerception perception)
        {
            if (State == EnemyState.Patrol && perception.HomeDistance <= _settings.LeashRange
                || State == EnemyState.Return && perception.HomeDistance <= _settings.LeashRange * EnemyBrainSettings.ReaggroLeashFactor)
            {
                SetState(EnemyState.Chase);
            }
        }

        /// <summary>Updates the state. Returns true when an attack should start now (cooldown consumed).</summary>
        public bool Tick(in EnemyPerception p, float time)
        {
            switch (State)
            {
                case EnemyState.Dead:
                    return false;

                case EnemyState.Patrol:
                    if (CanEngage(p, _settings.LeashRange)) SetState(EnemyState.Chase);
                    break;

                case EnemyState.Return:
                    if (CanEngage(p, _settings.LeashRange * EnemyBrainSettings.ReaggroLeashFactor)) SetState(EnemyState.Chase);
                    else if (p.HomeDistance <= _settings.HomeArriveDistance) SetState(EnemyState.Patrol);
                    break;

                case EnemyState.Chase:
                    if (ShouldGiveUp(p)) SetState(EnemyState.Return);
                    else if (p.TargetDistance <= _settings.AttackRange) SetState(EnemyState.Attack);
                    break;

                case EnemyState.Attack:
                    if (ShouldGiveUp(p)) SetState(EnemyState.Return);
                    else if (p.TargetDistance > _settings.AttackRange * EnemyBrainSettings.AttackExitFactor) SetState(EnemyState.Chase);
                    break;
            }

            if (State != EnemyState.Attack || time < _nextAttackTime) return false;
            _nextAttackTime = time + _settings.AttackCooldown;
            return true;
        }

        private bool CanEngage(in EnemyPerception p, float maxHomeDistance)
        {
            return p.HasTarget && p.TargetDistance <= _settings.DetectRange && p.HomeDistance <= maxHomeDistance;
        }

        private bool ShouldGiveUp(in EnemyPerception p)
        {
            return !p.HasTarget || p.TargetDistance > _settings.LoseRange || p.HomeDistance > _settings.LeashRange;
        }

        private void SetState(EnemyState next)
        {
            if (State == next) return;
            var previous = State;
            State = next;
            StateChanged?.Invoke(previous, next);
        }
    }
}

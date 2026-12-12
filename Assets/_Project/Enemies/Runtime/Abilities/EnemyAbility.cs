using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Enemies.Abilities
{
    /// <summary>
    /// Optional extra behaviour of one enemy type, on the prefab root next to <see cref="EnemyController"/> (at most
    /// one per enemy). The controller keeps the shared AI (<see cref="AI.EnemyBrain"/>, NavMesh movement, pooling,
    /// health, reward) and calls these hooks; an ability can take over the attack (ranged cast), suppress attacks
    /// (retreat) or take over the whole body for a while (telegraphed slam). Hooks run on the main thread and must not
    /// allocate per frame.
    /// </summary>
    [RequireComponent(typeof(EnemyController))]
    [DisallowMultipleComponent]
    public abstract class EnemyAbility : MonoBehaviour
    {
        /// <summary>The controller on the same object (set by <see cref="Attach"/>, before any other hook).</summary>
        protected EnemyController Owner { get; private set; }

        /// <summary>
        /// True while the ability drives the body itself (slam, leap): the controller skips its AI decisions,
        /// movement and melee hits. The brain state is kept and resumes afterwards.
        /// </summary>
        public virtual bool IsBusy => false;

        /// <summary>
        /// True while the brain should keep running but no attack may start and the enemy should not turn to the
        /// target (a caster backing away).
        /// </summary>
        public virtual bool SuppressAttack => false;

        /// <summary>
        /// The object registered in <see cref="CombatTargets"/> instead of the controller (a boss registers itself as
        /// <see cref="IBossTarget"/>). Null: the controller registers itself.
        /// </summary>
        public virtual ICombatTarget CombatTargetView => null;

        /// <summary>Enemy type this ability summons (for pool prewarming), or null.</summary>
        public virtual string SummonTypeId => null;

        /// <summary>Largest number of adds that can be alive at once (for pool prewarming).</summary>
        public virtual int MaxSummonsAlive => 0;

        /// <summary>Parked instances to create up front for this type, or -1 for the encounter manager's default.</summary>
        public virtual int PrewarmCount => -1;

        /// <summary>Called once by the controller when it initializes (scene references are bound).</summary>
        internal void Attach(EnemyController owner)
        {
            Owner = owner;
            OnAttached();
        }

        protected virtual void OnAttached()
        {
        }

        /// <summary>After the controller has placed and reset the enemy for a new encounter.</summary>
        public virtual void OnSpawned()
        {
        }

        /// <summary>Before the enemy goes back to the pool (stop effects, release pooled objects).</summary>
        public virtual void OnDespawned()
        {
        }

        /// <summary>Every frame while alive, before the controller's own update.</summary>
        public virtual void Tick(float now)
        {
        }

        /// <summary>
        /// At the hit moment of an attack started by the brain. Return true when the ability handled it (no melee hit).
        /// </summary>
        public virtual bool HandleAttackHit() => false;

        /// <summary>After a hit that did not kill.</summary>
        public virtual void OnDamaged(in DamageResult result)
        {
        }

        /// <summary>On death, before the encounter reward is granted.</summary>
        public virtual void OnDied()
        {
        }
    }
}

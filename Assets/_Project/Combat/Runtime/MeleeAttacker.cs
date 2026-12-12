using System;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    /// <summary>
    /// Melee attack with the equipped weapon (<see cref="IInventory.TryGetEquippedWeapon"/>): cooldown,
    /// a short hit window, an overlap + arc check, and each target hit once per swing.
    /// The owner (an <see cref="ICombatant"/>) must be on the same GameObject.
    /// </summary>
    public sealed class MeleeAttacker : MonoBehaviour
    {
        [SerializeField] private CombatTuning tuning;
        [SerializeField] private InterfaceRef<IInventory> inventory;
        [SerializeField] private InterfaceRef<IDamageFormula> damageFormula;
        [SerializeField, Tooltip("Optional: per-weapon hit windows matched to the attack animations. Empty = the CombatTuning window.")]
        private MeleeTimingTable timing;

        // Grows when a sweep fills it: a long-range weapon (the staffs reach 12 m) in a walled dungeon room overlaps
        // dozens of wall and trigger colliders, and a full buffer silently dropped the enemy from the sweep.
        private Collider[] _overlaps = new Collider[32];
        private const int MaxOverlaps = 512;
        private readonly MeleeSwing _swing = new MeleeSwing();
        private readonly Cooldown _cooldown = new Cooldown();
        private ICombatant _owner;
        private IInventory _inventory;
        private IDamageFormula _formula;
        private WeaponInfo _weapon;
        private float _swingStart;
        private float _swingDamage;
        private float _hitStart;
        private float _hitEnd;

        /// <summary>Raised when a swing starts (animation, sound).</summary>
        public event Action<WeaponInfo> SwingStarted;

        /// <summary>Raised for every target hit by a swing.</summary>
        public event Action<IDamageable, DamageResult> TargetHit;

        public bool IsSwinging => _swing.Active;
        public float CooldownRemaining => _cooldown.Remaining(Time.time);

        /// <summary>The inventory the equipped weapon comes from (wired or set by <see cref="SetSources"/>).</summary>
        public IInventory Inventory
        {
            get
            {
                Ensure();
                return _inventory;
            }
        }

        /// <summary>Length of the cooldown the last swing started (0 before the first swing).</summary>
        public float CooldownDuration { get; private set; }
        public CombatTuning Tuning => tuning != null ? tuning : (tuning = CombatTuning.CreateDefault());

        /// <summary>Hit window (seconds after the swing start) a swing with this weapon uses.</summary>
        public void GetHitWindow(WeaponInfo weapon, out float start, out float end)
        {
            if (timing == null || !timing.TryGet(weapon.ItemId, out start, out end))
            {
                start = Tuning.HitWindowStart;
                end = Tuning.HitWindowEnd;
            }
        }

        /// <summary>The weapon a swing would use now (unarmed when nothing is equipped).</summary>
        public WeaponInfo CurrentWeapon
        {
            get
            {
                Ensure();
                return _inventory != null && _inventory.TryGetEquippedWeapon(out var weapon) ? weapon : Tuning.Unarmed;
            }
        }

        public void SetSources(IInventory inventorySource, IDamageFormula formula)
        {
            _inventory = inventorySource;
            _formula = formula;
        }

        private void Awake() => Ensure();

        private void Ensure()
        {
            _owner ??= GetComponent<ICombatant>();
            _inventory ??= inventory.Value;
            _formula ??= damageFormula.Value;
        }

        /// <summary>Starts a swing if alive and off cooldown.</summary>
        public bool TryAttack()
        {
            Ensure();
            if (_owner == null || !_owner.IsAlive) return false;

            var weapon = CurrentWeapon;
            var interval = Mathf.Max(weapon.Cooldown, Tuning.MinAttackInterval);
            if (!_cooldown.TryUse(Time.time, interval)) return false;
            CooldownDuration = interval;

            _weapon = weapon;
            _swingDamage = DamageRules.Outgoing(_formula, _owner.Stats, weapon.BaseDamage, weapon.DamageType);
            _swingStart = Time.time;
            GetHitWindow(weapon, out _hitStart, out _hitEnd);
            _swing.Begin();
            SwingStarted?.Invoke(weapon);
            return true;
        }

        public void CancelSwing() => _swing.End();

        private void Update()
        {
            if (!_swing.Active) return;
            if (_owner == null || !_owner.IsAlive)
            {
                _swing.End();
                return;
            }

            var t = Time.time - _swingStart;
            if (t >= _hitStart) Sweep();
            if (t > _hitEnd) _swing.End();
        }

        private void Sweep()
        {
            var origin = transform.position + Vector3.up * Tuning.HitHeight;
            var range = Mathf.Max(0.5f, _weapon.Range);
            var count = Physics.OverlapSphereNonAlloc(origin, range, _overlaps, ~0, QueryTriggerInteraction.Collide);
            while (count == _overlaps.Length && _overlaps.Length < MaxOverlaps)
            {
                _overlaps = new Collider[_overlaps.Length * 2];
                count = Physics.OverlapSphereNonAlloc(origin, range, _overlaps, ~0, QueryTriggerInteraction.Collide);
            }

            var request = new DamageRequest(_swingDamage, _weapon.DamageType, _owner.Team, gameObject);
            for (var i = 0; i < count; i++)
            {
                var col = _overlaps[i];
                _overlaps[i] = null;
                if (col == null || col.transform.IsChildOf(_owner.Root)) continue;

                var target = Damageables.FindHostile(col, _owner.Team); // null for walls, allies and corpses
                if (target == null) continue;
                if (!MeleeRules.IsInArc(origin, transform.forward, col.bounds.ClosestPoint(origin), range, Tuning.ArcHalfAngle)) continue;

                if (_swing.TryHit(target, _owner.Team, request, out var result))
                {
                    _owner.NotifyDamageDealt(result);
                    TargetHit?.Invoke(target, result);
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.5f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * Tuning.HitHeight, Application.isPlaying ? _weapon.Range : 2f);
        }
    }
}

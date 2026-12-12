using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    /// <summary>
    /// Casts Fireball (pooled projectile, magic damage) and Healing (capped self-heal). Each spell has a
    /// cooldown and only casts with enough mana; mana is spent when the cast starts.
    /// </summary>
    public sealed class SpellCaster : MonoBehaviour
    {
        [SerializeField] private SpellDefinition fireball;
        [SerializeField] private SpellDefinition heal;
        [SerializeField] private FireballProjectile projectilePrefab;
        [SerializeField, Tooltip("Spawn point of projectiles (in front of the chest).")]
        private Transform castOrigin;
        [SerializeField] private InterfaceRef<IDamageFormula> damageFormula;
        [SerializeField, Min(1)] private int poolMaxSize = 12;

        private readonly Cooldown _fireballCooldown = new Cooldown();
        private readonly Cooldown _healCooldown = new Cooldown();
        private ICombatant _owner;
        private IDamageFormula _formula;
        private ObjectPool<FireballProjectile> _pool;
        private Transform _poolRoot;
        private SpellDefinition _pending;
        private float _releaseAt;
        private Vector3 _aim;
        private Action<IDamageable, DamageResult> _onProjectileHit;
        private Action<FireballProjectile> _releaseToPool;

        public event Action<SpellDefinition> CastStarted;
        public event Action<SpellDefinition, CastResult> CastFailed;
        public event Action<SpellDefinition> CastReleased;

        /// <summary>A projectile of this caster damaged a target (presentation: damage numbers, impact sound).</summary>
        public event Action<IDamageable, DamageResult> ProjectileHit;

        public SpellDefinition Fireball => fireball;
        public SpellDefinition Heal => heal;

        /// <summary>Spells this caster knows, in display order (the combat slots offer these).</summary>
        public IReadOnlyList<SpellDefinition> KnownSpells
        {
            get
            {
                _known.Clear();
                if (fireball != null) _known.Add(fireball);
                if (heal != null) _known.Add(heal);
                return _known;
            }
        }

        private readonly List<SpellDefinition> _known = new List<SpellDefinition>(2);

        public SpellDefinition FindSpell(string spellId)
        {
            // Indexed loop: foreach over the IReadOnlyList interface boxes the enumerator (about 40 B per call; the
            // HUD slots call this every frame).
            var known = KnownSpells;
            for (var i = 0; i < known.Count; i++)
                if (known[i].Id == spellId) return known[i];
            return null;
        }

        public float CooldownRemaining(SpellDefinition spell)
        {
            if (spell == null) return 0f;
            if (spell == fireball) return FireballCooldownRemaining;
            if (spell == heal) return HealCooldownRemaining;
            return 0f;
        }

        /// <summary>Casts any known spell: projectiles fly along <paramref name="aimDirection"/>, heals ignore it.</summary>
        public CastResult TryCast(SpellDefinition spell, Vector3 aimDirection)
        {
            if (spell != null && spell == fireball) return TryCastFireball(aimDirection);
            if (spell != null && spell == heal) return TryCastHeal();
            CastFailed?.Invoke(spell, CastResult.InvalidSpell);
            return CastResult.InvalidSpell;
        }
        public bool IsCasting => _pending != null;
        public float FireballCooldownRemaining => _fireballCooldown.Remaining(Time.time);
        public float HealCooldownRemaining => _healCooldown.Remaining(Time.time);
        public int PooledInactive => _pool?.CountInactive ?? 0;
        public int PooledActive => _pool?.CountActive ?? 0;

        public void SetSources(IDamageFormula formula) => _formula = formula;

        private void Awake()
        {
            _owner = GetComponent<ICombatant>();
            _formula ??= damageFormula.Value;
            _onProjectileHit = OnProjectileHit;
            _releaseToPool = p => _pool.Release(p);
        }

        public CastResult TryCastFireball(Vector3 aimDirection)
        {
            aimDirection.y = 0f;
            if (aimDirection.sqrMagnitude < 1e-4f) aimDirection = transform.forward;
            return TryCast(fireball, _fireballCooldown, aimDirection.normalized);
        }

        public CastResult TryCastHeal() => TryCast(heal, _healCooldown, transform.forward);

        private CastResult TryCast(SpellDefinition spell, Cooldown cooldown, Vector3 aim)
        {
            CastResult result;
            if (spell == null || _owner == null) result = CastResult.InvalidSpell;
            else if (_pending != null) result = CastResult.Busy;
            else result = SpellRules.TryBegin(spell.ManaCost, spell.Cooldown, _owner.CombatVitals, cooldown, Time.time);

            if (result != CastResult.Success)
            {
                CastFailed?.Invoke(spell, result);
                return result;
            }

            _pending = spell;
            _aim = aim;
            _releaseAt = Time.time + spell.ReleaseDelay;
            CastStarted?.Invoke(spell);
            return result;
        }

        private void Update()
        {
            if (_pending == null) return;
            if (_owner == null || !_owner.IsAlive)
            {
                _pending = null; // died while casting: the mana stays spent
                return;
            }

            if (Time.time < _releaseAt) return;
            var spell = _pending;
            _pending = null;
            Release(spell);
        }

        private void Release(SpellDefinition spell)
        {
            switch (spell.Kind)
            {
                case SpellKind.SelfHeal:
                    _owner.CombatVitals.Heal(SpellRules.HealAmount(spell.Power, spell.MagicPowerScaling, _owner.Stats));
                    break;
                case SpellKind.Projectile:
                    LaunchProjectile(spell);
                    break;
            }

            CastReleased?.Invoke(spell);
        }

        private void LaunchProjectile(SpellDefinition spell)
        {
            if (projectilePrefab == null)
            {
                Debug.LogWarning($"{name}: SpellCaster has no projectile prefab.", this);
                return;
            }

            EnsurePool();
            var origin = castOrigin != null ? castOrigin.position : transform.position + Vector3.up * 1.2f + transform.forward * 0.6f;
            var amount = DamageRules.Outgoing(_formula, _owner.Stats, spell.Power, spell.DamageType);
            var request = new DamageRequest(amount, spell.DamageType, _owner.Team, gameObject);
            var projectile = _pool.Get();
            projectile.Launch(origin, _aim, spell.ProjectileSpeed, spell.ProjectileLifetime, spell.ProjectileRadius,
                request, _owner.Root, _onProjectileHit, _releaseToPool);
        }

        private void OnProjectileHit(IDamageable target, DamageResult result)
        {
            if (_owner != null) _owner.NotifyDamageDealt(result);
            ProjectileHit?.Invoke(target, result);
        }

        private void EnsurePool()
        {
            if (_pool != null) return;
            _poolRoot = new GameObject($"{name} Projectiles").transform;
            _pool = new ObjectPool<FireballProjectile>(
                () => Instantiate(projectilePrefab, _poolRoot),
                p => p.gameObject.SetActive(true),
                p => p.gameObject.SetActive(false),
                p => { if (p != null) Destroy(p.gameObject); },
                collectionCheck: true, defaultCapacity: 4, maxSize: poolMaxSize);
        }

        private void OnDestroy()
        {
            _pool?.Dispose();
            if (_poolRoot != null) Destroy(_poolRoot.gameObject);
        }
    }
}

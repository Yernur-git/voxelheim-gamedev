using System;
using UnityEngine;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Enemies;
using Voxelheim.Player;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Hit feedback of the hero (Animation &amp; Combat Polish): weapon swoosh trail timed to the strike,
    /// swing and impact sounds, impact particles at the contact point, a short local hitstop (hero and
    /// victim animators only), a light camera shake, spell cast/release sounds and the heal glow.
    /// Listens to MeleeAttacker / SpellCaster events only: damage, timing and rules are unchanged.
    /// Per-weapon strength: the sword is quick and light, the axe heavy, the staff a blunt thud.
    /// Final polish: heavy blows (axe, the sword's combo finisher, killing blows) hit harder on screen (longer hitstop,
    /// more shake, a bigger gold damage number); every hit of the hero shows a pooled pixel damage number
    /// (<see cref="DamageNumbers"/>) and makes the enemy flash and flinch (<see cref="EnemyHitReaction"/>); the axe kicks
    /// up dust where it lands; staff swings are drawn as bolts by <see cref="StaffMagicFx"/> (no blade trail).
    /// Sounds are only raised as <see cref="SoundCues"/>: the services' SoundCuePlayer maps the cue ids to clips and
    /// applies the SFX volume, so nothing plays twice. The clip fields below are kept as data for that mapping only.
    /// </summary>
    public sealed class CombatFeel : MonoBehaviour
    {
        [Serializable]
        public struct WeaponFeel
        {
            public string weaponId;
            public Color trailColor;
            [Tooltip("Trail starts this many seconds before the hit window opens (the fast part of the swing).")]
            public float trailLead;
            public float trailDuration;
            public float hitstop;
            public float shake;
            public AudioClip swing;
            public AudioClip impact;
            public float impactVolume;
        }

        [SerializeField] private Animator heroAnimator;
        [SerializeField] private WeaponAttachment weapons;
        [SerializeField] private WeaponTrail trail;
        [SerializeField] private WeaponFeel[] weaponFeel = Array.Empty<WeaponFeel>();
        [SerializeField] private GameObject hitParticles;
        [SerializeField] private GameObject healParticles;
        [SerializeField] private GameObject castFlash;
        [SerializeField] private Transform castHand;
        [SerializeField] private AudioClip fireballCast;
        [SerializeField] private AudioClip healCast;
        [SerializeField] private AudioClip playerHurt;
        [SerializeField, Tooltip("Hitstop multiplier for a killing blow.")] private float killBonus = 1.4f;
        [SerializeField, Tooltip("Hitstop and shake multiplier of a heavy blow (axe, sword finisher).")] private float heavyBonus = 1.3f;
        [SerializeField, Tooltip("Dust and chips where the axe lands.")] private GameObject slamDust;

        private MeleeAttacker _melee;
        private SpellCaster _caster;
        private PlayerVitals _health;
        private string _trailWeapon;
        private int _feel = -1;
        private float _trailAt = -1f;
        private float _swingSoundAt = -1f;
        private float _hitStart;
        private float _slamAt = -1f;
        private int _kind;
        private HeroAnimationPolish _anim;
        private Action<WeaponInfo> _onSwing;
        private Action<IDamageable, DamageResult> _onHit;
        private Action<IDamageable, DamageResult> _onSpellHit;
        private Action<SpellDefinition> _onCastStarted, _onCastReleased;
        private Action<SpellDefinition, CastResult> _onCastFailed;
        private Action<DamageRequest, DamageResult> _onHurt;

        /// <summary>Number of impacts shown (tests).</summary>
        public int ImpactCount { get; private set; }

        public void Configure(Animator animator, WeaponAttachment attachment, WeaponTrail weaponTrail, WeaponFeel[] feel,
            GameObject hit, GameObject heal, GameObject flash, Transform hand, AudioClip fire, AudioClip healClip, AudioClip hurt)
        {
            heroAnimator = animator;
            weapons = attachment;
            trail = weaponTrail;
            weaponFeel = feel;
            hitParticles = hit;
            healParticles = heal;
            castFlash = flash;
            castHand = hand;
            fireballCast = fire;
            healCast = healClip;
            playerHurt = hurt;
        }

        public void ConfigureFinal(GameObject slam)
        {
            slamDust = slam;
        }

        private void Awake()
        {
            _melee = GetComponent<MeleeAttacker>();
            _caster = GetComponent<SpellCaster>();
            _health = GetComponent<PlayerVitals>();
            _anim = GetComponent<HeroAnimationPolish>();
            // delegates made once: enabling / disabling the component allocates nothing
            _onSwing = OnSwing;
            _onHit = OnHit;
            _onSpellHit = OnSpellHit;
            _onCastStarted = OnCastStarted;
            _onCastReleased = OnCastReleased;
            _onCastFailed = OnCastFailed;
            _onHurt = OnHurt;
        }

        private void Start() => DamageNumbers.Warm();

        private void OnEnable()
        {
            if (_melee != null)
            {
                _melee.SwingStarted += _onSwing;
                _melee.TargetHit += _onHit;
            }

            if (_caster != null)
            {
                _caster.CastStarted += _onCastStarted;
                _caster.CastReleased += _onCastReleased;
                _caster.CastFailed += _onCastFailed;
                _caster.ProjectileHit += _onSpellHit;
            }

            if (_health != null) _health.Damaged += _onHurt;
        }

        private void OnDisable()
        {
            if (_melee != null)
            {
                _melee.SwingStarted -= _onSwing;
                _melee.TargetHit -= _onHit;
            }

            if (_caster != null)
            {
                _caster.CastStarted -= _onCastStarted;
                _caster.CastReleased -= _onCastReleased;
                _caster.CastFailed -= _onCastFailed;
                _caster.ProjectileHit -= _onSpellHit;
            }

            if (_health != null) _health.Damaged -= _onHurt;
        }

        private static readonly string[] SwingCues = { SoundCueIds.SwingSword, SoundCueIds.SwingAxe, SoundCueIds.SwingStaff };

        private int FeelIndex(string weaponId)
        {
            for (var i = 0; i < weaponFeel.Length; i++)
                if (weaponFeel[i].weaponId == weaponId) return i;
            return weaponFeel.Length > 0 ? 0 : -1;
        }

        private void OnSwing(WeaponInfo weapon)
        {
            _feel = FeelIndex(weapon.ItemId);
            _kind = HeroAnimationPolish.WeaponKind(weapon.ItemId);
            if (_feel < 0) return;
            _melee.GetHitWindow(weapon, out _hitStart, out _);
            var now = Time.time;
            _slamAt = _kind == 1 ? now + _hitStart : -1f;
            if (_kind == 2)
            {
                // staff: drawn as bolts (StaffMagicFx), which also raises the cast sound at the release
                _trailAt = _swingSoundAt = -1f;
                return;
            }

            var f = weaponFeel[_feel];
            _trailAt = now + Mathf.Max(0f, _hitStart - f.trailLead);
            _swingSoundAt = now + Mathf.Max(0f, _hitStart - f.trailLead - 0.03f);
        }

        private void Update()
        {
            if (_feel < 0) return;
            var now = Time.time;
            var f = weaponFeel[_feel];
            if (_swingSoundAt > 0f && now >= _swingSoundAt)
            {
                _swingSoundAt = -1f;
                var at = transform.position + Vector3.up;
                SoundCues.PlayAt(SwingCues[Mathf.Clamp(_kind, 0, 2)], at);
            }

            if (_slamAt > 0f && now >= _slamAt)
            {
                // the axe bites into the ground in front of the hero: dust ring and chips
                _slamAt = -1f;
                var p = transform.position + transform.forward * 1.5f;
                if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var ground, 2.5f, ~0, QueryTriggerInteraction.Ignore)) p = ground.point;
                FxPool.Play(slamDust, p + Vector3.up * 0.03f, transform.forward, 1.1f);
            }

            if (_trailAt > 0f && now >= _trailAt)
            {
                _trailAt = -1f;
                AttachTrail();
                if (trail != null) trail.Emit(f.trailDuration, f.trailColor);
            }
        }

        private void AttachTrail()
        {
            if (trail == null || weapons == null || weapons.Socket == null) return;
            if (weapons.CurrentItemId == _trailWeapon) return;
            _trailWeapon = weapons.CurrentItemId;
            var socket = weapons.Socket;
            // the blade is the part of the weapon farthest from the grip: measure it from the meshes
            var tip = WeaponTrail.MeasureTip(socket);
            trail.Attach(socket, tip * 0.42f, tip * 0.98f);
        }

        private void OnHit(IDamageable target, DamageResult result)
        {
            var f = _feel >= 0 ? weaponFeel[_feel] : default;
            var victim = target as Component;
            var center = victim != null ? victim.transform.position + Vector3.up * 0.8f : transform.position + transform.forward;
            var point = center;
            if (victim != null)
            {
                var col = victim.GetComponentInChildren<Collider>();
                var from = transform.position + Vector3.up * 1.0f;
                if (col != null) point = col.ClosestPoint(from);
                point.y = Mathf.Max(point.y, victim.transform.position.y + 0.45f);
            }

            var dir = victim != null ? (victim.transform.position - transform.position) : transform.forward;
            dir.y = 0f;
            var staff = _kind == 2;
            var heavy = _anim != null ? _anim.LastSwingHeavy : _kind == 1;
            if (!staff) FxPool.Play(hitParticles, point, dir.sqrMagnitude > 1e-4f ? dir.normalized : transform.forward, 1.2f);
            SoundCues.PlayAt(staff ? SoundCueIds.SpellImpact : heavy || result.Killed ? SoundCueIds.HitHeavy : SoundCueIds.HitFlesh, point);
            var bonus = (result.Killed ? killBonus : 1f) * (heavy ? heavyBonus : 1f);
            var stop = Mathf.Min(Hitstop.MaxDuration, f.hitstop * bonus);
            Hitstop.Freeze(heroAnimator, stop);
            var enemy = victim != null ? victim.GetComponentInParent<EnemyController>() : null;
            if (enemy != null)
            {
                Hitstop.Freeze(enemy.Animator, stop);
                var reaction = EnemyHitReaction.For(enemy);
                if (reaction != null) reaction.React(dir, result.Killed ? 2f : heavy ? 1.6f : 1f);
            }

            CameraShake.Add(f.shake * (result.Killed ? 1.3f : 1f) * (heavy ? heavyBonus : 1f), 0.16f + stop);
            DamageNumbers.Show(NumberPoint(victim, center), result.Applied,
                staff ? DamageNumberStyle.Magic : heavy || result.Killed ? DamageNumberStyle.Heavy : DamageNumberStyle.Normal);
            ImpactCount++;
        }

        /// <summary>Just above the target's head (collider top), where the number pops.</summary>
        private static Vector3 NumberPoint(Component victim, Vector3 fallback)
        {
            if (victim == null) return fallback + Vector3.up * 0.8f;
            var col = victim.GetComponentInChildren<Collider>();
            var top = col != null ? col.bounds.max.y : victim.transform.position.y + 1.8f;
            var p = victim.transform.position;
            p.y = top + 0.15f;
            return p;
        }

        private void OnSpellHit(IDamageable target, DamageResult result)
        {
            if (result.Applied <= 0f) return;
            var victim = target as Component;
            var center = victim != null ? victim.transform.position + Vector3.up * 0.8f : transform.position + transform.forward;
            // the impact sound is raised by FireballFx when the projectile leaves play (also on walls)
            var enemy = victim != null ? victim.GetComponentInParent<EnemyController>() : null;
            if (enemy != null)
            {
                var dir = enemy.transform.position - transform.position;
                EnemyHitReaction.For(enemy)?.React(dir, result.Killed ? 2f : 1.3f);
            }

            DamageNumbers.Show(NumberPoint(victim, center), result.Applied, result.Killed ? DamageNumberStyle.Heavy : DamageNumberStyle.Magic);
        }

        private void OnCastFailed(SpellDefinition spell, CastResult result)
        {
            if (result == CastResult.NotEnoughMana) SoundCues.Play(SoundCueIds.NoMana);
        }

        private void OnCastStarted(SpellDefinition spell)
        {
            var heal = spell != null && spell.Kind == SpellKind.SelfHeal;
            var at = transform.position + Vector3.up;
            SoundCues.PlayAt(SoundCueIds.SpellCast, at);
        }

        private void OnCastReleased(SpellDefinition spell)
        {
            if (spell != null && spell.Kind == SpellKind.SelfHeal)
            {
                FxPool.Play(healParticles, transform.position, Vector3.forward, 1.6f, transform);
            }
            else if (castHand != null)
            {
                FxPool.Play(castFlash, castHand.position, transform.forward, 0.6f);
                CameraShake.Add(0.012f, 0.12f);
            }
        }

        private void OnHurt(DamageRequest request, DamageResult result)
        {
            if (result.Applied <= 0f) return;
            var at = transform.position + Vector3.up;
            SoundCues.PlayAt(SoundCueIds.HeroHurt, at);
            CameraShake.Add(0.035f, 0.22f);
            DamageNumbers.Show(transform.position + Vector3.up * 2.1f, result.Applied, DamageNumberStyle.Hurt);
        }
    }
}

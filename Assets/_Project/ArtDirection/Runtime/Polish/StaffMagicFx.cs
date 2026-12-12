using System;
using UnityEngine;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Player;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Staff attacks as ranged magic (final polish), presentation only: when a staff swing starts, the hero plays the
    /// casting clip; at the release frame a glow flashes at the staff tip and one glowing bolt per target flies out and
    /// lands exactly when <see cref="MeleeAttacker"/>'s staff hit window opens, i.e. on the frame the damage is applied.
    /// Targets are predicted with the same rules the attack uses (overlap sphere of the weapon range at hit height,
    /// hostile damageables only, the attack arc), so a bolt goes to each enemy that is about to be hit; with nobody in
    /// reach one bolt flies ahead and fizzles. Damage, range, cooldown and hit rules stay MeleeAttacker's.
    /// No allocations per attack: bolts are pooled here, buffers are preallocated (grown only when full).
    /// </summary>
    public sealed class StaffMagicFx : MonoBehaviour
    {
        public const int MaxBolts = 5;

        [SerializeField] private MagicBolt boltPrefab;
        [SerializeField, Tooltip("Flash at the staff tip on release (pooled).")] private GameObject releaseFlash;
        [SerializeField] private WeaponAttachment weapons;
        [SerializeField, Tooltip("Seconds of flight before the damage moment (bolt released this much before the hit window).")]
        private float flightTime = 0.15f;

        private MeleeAttacker _melee;
        private ICombatant _owner;
        private Action<WeaponInfo> _onSwing;
        private MagicBolt[] _bolts = Array.Empty<MagicBolt>();
        private Collider[] _overlaps = new Collider[64];
        private readonly IDamageable[] _targets = new IDamageable[MaxBolts];
        private readonly Collider[] _targetColliders = new Collider[MaxBolts];
        private float _releaseAt = -1f;
        private float _hitAt;
        private float _range;
        private string _tipWeapon;
        private Vector3 _tipLocal;

        /// <summary>Bolts launched so far (tests).</summary>
        public int BoltsLaunched { get; private set; }

        /// <summary>Time (Time.time) the last bolt volley lands (tests).</summary>
        public float LastArrival { get; private set; } = -1f;

        public void Configure(MagicBolt bolt, GameObject flash, WeaponAttachment attachment)
        {
            boltPrefab = bolt;
            releaseFlash = flash;
            weapons = attachment;
        }

        private void Awake()
        {
            _melee = GetComponent<MeleeAttacker>();
            _owner = GetComponent<ICombatant>();
            if (weapons == null) weapons = GetComponent<WeaponAttachment>();
            _onSwing = OnSwing;
            if (boltPrefab == null) return;
            _bolts = new MagicBolt[MaxBolts];
            for (var i = 0; i < MaxBolts; i++)
            {
                _bolts[i] = Instantiate(boltPrefab);
                _bolts[i].name = "StaffBolt" + i;
                _bolts[i].gameObject.SetActive(false);
                DontDestroyWithScene(_bolts[i].gameObject);
            }
        }

        private void DontDestroyWithScene(GameObject go)
        {
            // bolts live next to the hero in its scene, not under it (they must not inherit its rotation)
            go.transform.SetParent(null, false);
            if (gameObject.scene.IsValid()) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        }

        private void OnEnable()
        {
            if (_melee != null) _melee.SwingStarted += _onSwing;
        }

        private void OnDisable()
        {
            if (_melee != null) _melee.SwingStarted -= _onSwing;
            _releaseAt = -1f;
            foreach (var b in _bolts)
                if (b != null) b.Kill();
        }

        private void OnDestroy()
        {
            foreach (var b in _bolts)
                if (b != null) Destroy(b.gameObject);
        }

        /// <summary>True for the staff family (item.staff, item.rune_staff, ...).</summary>
        public static bool IsStaff(string itemId) => HeroAnimationPolish.WeaponKind(itemId) == 2;

        private void OnSwing(WeaponInfo weapon)
        {
            if (!IsStaff(weapon.ItemId) || _bolts.Length == 0) return;
            _melee.GetHitWindow(weapon, out var hitStart, out _);
            var now = Time.time;
            _hitAt = now + hitStart;
            _releaseAt = now + Mathf.Max(0.04f, hitStart - flightTime);
            _range = Mathf.Max(0.5f, weapon.Range);
        }

        private void Update()
        {
            if (_releaseAt < 0f || Time.time < _releaseAt) return;
            _releaseAt = -1f;
            Release();
        }

        private void Release()
        {
            var tip = TipPosition();
            var forward = transform.forward;
            FxPool.Play(releaseFlash, tip, forward, 0.5f);
            SoundCues.PlayAt(SoundCueIds.SwingStaff, tip);
            CameraShake.Add(0.012f, 0.1f);

            var count = PredictTargets();
            var flight = Mathf.Max(0.03f, _hitAt - Time.time);
            if (count == 0)
            {
                var ahead = transform.position + Vector3.up * 1.0f + forward * Mathf.Min(_range, 7f);
                Launch(tip, null, ahead, flight, 0f);
            }

            for (var i = 0; i < count; i++)
            {
                var side = count == 1 ? 0.6f : Mathf.Lerp(-1f, 1f, i / (float)(count - 1));
                Launch(tip, _targetColliders[i], _targetColliders[i].bounds.center, flight, side);
                _targets[i] = null;
                _targetColliders[i] = null;
            }

            LastArrival = _hitAt;
        }

        private void Launch(Vector3 from, Collider target, Vector3 fallback, float flight, float side)
        {
            for (var i = 0; i < _bolts.Length; i++)
            {
                var b = _bolts[i];
                if (b.Busy) continue;
                b.Launch(from, target, fallback, flight, side);
                BoltsLaunched++;
                return;
            }
        }

        /// <summary>Same selection as MeleeAttacker's sweep; up to <see cref="MaxBolts"/> distinct targets.</summary>
        private int PredictTargets()
        {
            if (_owner == null) return 0;
            var tuning = _melee.Tuning;
            var origin = transform.position + Vector3.up * tuning.HitHeight;
            var n = Physics.OverlapSphereNonAlloc(origin, _range, _overlaps, ~0, QueryTriggerInteraction.Collide);
            while (n == _overlaps.Length && _overlaps.Length < 512)
            {
                _overlaps = new Collider[_overlaps.Length * 2];
                n = Physics.OverlapSphereNonAlloc(origin, _range, _overlaps, ~0, QueryTriggerInteraction.Collide);
            }

            var count = 0;
            for (var i = 0; i < n; i++)
            {
                var col = _overlaps[i];
                _overlaps[i] = null;
                if (count >= MaxBolts || col == null || col.transform.IsChildOf(_owner.Root)) continue;
                var target = Damageables.FindHostile(col, _owner.Team);
                if (target == null) continue;
                if (!MeleeRules.IsInArc(origin, transform.forward, col.bounds.ClosestPoint(origin), _range, tuning.ArcHalfAngle)) continue;
                var seen = false;
                for (var k = 0; k < count && !seen; k++) seen = ReferenceEquals(_targets[k], target);
                if (seen) continue;
                _targets[count] = target;
                _targetColliders[count] = col;
                count++;
            }

            return count;
        }

        private Vector3 TipPosition()
        {
            if (weapons == null || weapons.Socket == null) return transform.position + Vector3.up * 1.4f + transform.forward * 0.6f;
            if (weapons.CurrentItemId != _tipWeapon)
            {
                _tipWeapon = weapons.CurrentItemId;
                _tipLocal = WeaponTrail.MeasureTip(weapons.Socket);
            }

            return weapons.Socket.TransformPoint(_tipLocal * 0.95f);
        }
    }
}

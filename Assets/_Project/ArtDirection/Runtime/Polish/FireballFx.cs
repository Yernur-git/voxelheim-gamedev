using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Visuals of the AD fireball (prefab variant of the game's Fireball): a flickering core, an ember
    /// trail that is cleared when the pooled projectile is reused, and an impact puff + SpellImpact sound cue when it
    /// leaves play (hit, wall or lifetime end). The projectile logic is the game's FireballProjectile.
    /// </summary>
    public sealed class FireballFx : MonoBehaviour
    {
        [SerializeField] private TrailRenderer trail;
        [SerializeField] private ParticleSystem embers;
        [SerializeField] private Transform core;
        [SerializeField] private GameObject impact;
        [SerializeField] private AudioClip impactSound;

        private Vector3 _coreScale = Vector3.one;
        private float _activeSince = -1f;
        private float _phase;

        public void Configure(TrailRenderer trailRenderer, ParticleSystem emberSystem, Transform coreVisual, GameObject impactFx, AudioClip impactClip)
        {
            trail = trailRenderer;
            embers = emberSystem;
            core = coreVisual;
            impact = impactFx;
            impactSound = impactClip;
        }

        private void Awake()
        {
            if (core != null) _coreScale = core.localScale;
        }

        private void OnEnable()
        {
            _activeSince = Time.time;
            _phase = Random.value * 10f;
            if (trail != null) trail.Clear();
            if (embers != null)
            {
                embers.Clear(true);
                embers.Play(true);
            }
        }

        private void LateUpdate()
        {
            if (trail != null && Time.time - _activeSince < 0.02f) trail.Clear(); // no streak from the pool position
            if (core == null) return;
            var t = Time.time * 23f + _phase;
            var f = 1f + 0.13f * Mathf.Sin(t) + 0.07f * Mathf.Sin(t * 2.7f);
            core.localScale = _coreScale * f;
        }

        private void OnDisable()
        {
            if (_activeSince < 0f || Time.time - _activeSince < 0.03f || !Application.isPlaying || !gameObject.scene.isLoaded) return;
            _activeSince = -1f;
            FxPool.Play(impact, transform.position, -transform.forward, 1.2f);
            SoundCues.PlayAt(SoundCueIds.SpellImpact, transform.position); // the audio system plays it (single source)
            CameraShake.Add(0.02f, 0.15f);
        }
    }
}

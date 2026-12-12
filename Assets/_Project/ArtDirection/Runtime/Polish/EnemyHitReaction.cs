using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Enemies;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Hit reaction of any enemy struck by the hero (final polish), presentation only: a short bright flash and a
    /// knock-back flinch of the model (spring, ~0.25 s) away from the hit, stronger for heavy blows. Added to an enemy
    /// the first time the hero hits it (<see cref="For"/>), then reused while the pooled enemy lives. Enemies that already
    /// have <see cref="EnemyAnimationPolish"/> (AD goblin) keep its recoil and get only the flash here.
    /// Flash: AD voxel materials (<c>_Tint</c>) use their built-in flash colour (<c>_BaseColor</c> alpha); URP Lit
    /// materials get their own base colour brightened through a MaterialPropertyBlock (no material instances).
    /// </summary>
    public sealed class EnemyHitReaction : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly List<Renderer> s_renderers = new List<Renderer>(16);
        private static readonly List<Material> s_materials = new List<Material>(8);

        private struct Slot
        {
            public Renderer Renderer;
            public int Index;
            public bool Voxel;
            public Color Base;
        }

        private Slot[] _slots;
        private MaterialPropertyBlock _block;
        private Transform _model;
        private bool _recoil;
        private Vector3 _restPos;
        private Vector3 _offset, _offsetVel;
        private float _flash;
        private float _flashTime = 0.1f;
        private bool _flashing;

        public float FlashLevel => _flash;
        public Vector3 Offset => _offset;

        /// <summary>The reaction of `enemy`, added on first use.</summary>
        public static EnemyHitReaction For(EnemyController enemy)
        {
            if (enemy == null) return null;
            if (!enemy.TryGetComponent(out EnemyHitReaction reaction))
            {
                reaction = enemy.gameObject.AddComponent<EnemyHitReaction>();
                reaction.Init(enemy);
            }

            return reaction;
        }

        private void Init(EnemyController enemy)
        {
            _block = new MaterialPropertyBlock();
            _model = enemy.Animator != null ? enemy.Animator.transform : null;
            _recoil = _model != null && !enemy.TryGetComponent(out EnemyAnimationPolish _);
            if (_model != null) _restPos = _model.localPosition;

            GetComponentsInChildren(true, s_renderers);
            var slots = new List<Slot>(s_renderers.Count);
            foreach (var r in s_renderers)
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                r.GetSharedMaterials(s_materials);
                for (var i = 0; i < s_materials.Count; i++)
                {
                    var m = s_materials[i];
                    if (m == null || !m.HasProperty(BaseColorId)) continue;
                    var voxel = m.HasProperty(TintId);
                    slots.Add(new Slot { Renderer = r, Index = s_materials.Count == 1 ? -1 : i, Voxel = voxel, Base = voxel ? Color.white : m.GetColor(BaseColorId) });
                }
            }

            s_renderers.Clear();
            s_materials.Clear();
            _slots = slots.ToArray();
        }

        /// <param name="awayWorld">Direction the blow pushes (flat, from the hero to the enemy).</param>
        /// <param name="strength">1 = an ordinary hit, ~1.6 heavy, 2 killing blow.</param>
        public void React(Vector3 awayWorld, float strength)
        {
            _flash = 1f;
            _flashTime = Mathf.Lerp(0.08f, 0.13f, Mathf.InverseLerp(1f, 2f, strength));
            _flashing = true;
            if (!_recoil) return;
            awayWorld.y = 0f;
            if (awayWorld.sqrMagnitude < 1e-4f) awayWorld = -transform.forward;
            var local = _model.parent != null ? _model.parent.InverseTransformDirection(awayWorld.normalized) : awayWorld.normalized;
            _offsetVel += local * (0.14f * strength * 22f);
        }

        private void OnDisable()
        {
            _offset = _offsetVel = Vector3.zero;
            if (_recoil && _model != null) _model.localPosition = _restPos;
            if (_flashing) ApplyFlash(0f);
            _flashing = false;
            _flash = 0f;
        }

        private void LateUpdate()
        {
            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (_flashing)
            {
                _flash = Mathf.Max(0f, _flash - dt / _flashTime);
                ApplyFlash(_flash);
                if (_flash <= 0f) _flashing = false;
            }

            if (!_recoil || _model == null) return;
            if (_offset.sqrMagnitude < 1e-8f && _offsetVel.sqrMagnitude < 1e-8f) return;
            _offsetVel += (-_offset * 260f - _offsetVel * 17f) * dt;
            _offset += _offsetVel * dt;
            _model.localPosition = _restPos + _offset;
        }

        private void ApplyFlash(float level)
        {
            if (_slots == null) return;
            var eased = level * level;
            for (var i = 0; i < _slots.Length; i++)
            {
                var s = _slots[i];
                if (s.Renderer == null) continue;
                if (s.Index < 0) s.Renderer.GetPropertyBlock(_block);
                else s.Renderer.GetPropertyBlock(_block, s.Index);
                if (s.Voxel) _block.SetColor(BaseColorId, new Color(1f, 0.97f, 0.9f, eased));
                else
                {
                    var c = s.Base * (1f + 1.6f * eased);
                    c.a = s.Base.a;
                    _block.SetColor(BaseColorId, c);
                }

                if (s.Index < 0) s.Renderer.SetPropertyBlock(_block);
                else s.Renderer.SetPropertyBlock(_block, s.Index);
            }
        }
    }
}

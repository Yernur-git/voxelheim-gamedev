using UnityEngine;

namespace Voxelheim.Combat
{
    /// <summary>Readable hit feedback: briefly tints every renderer below this object (no material copies).</summary>
    public sealed class HitFlash : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private Color flashColor = new Color(1f, 0.95f, 0.9f, 1f);
        [SerializeField, Min(0.01f)] private float duration = 0.1f;

        private MaterialPropertyBlock _block;
        private Renderer[] _renderers;
        private float _until;
        private bool _on;

        public void Flash()
        {
            _block ??= new MaterialPropertyBlock();
            _renderers = GetComponentsInChildren<Renderer>(); // refreshed: weapons and race parts change
            _block.SetColor(BaseColorId, flashColor);
            _block.SetColor(ColorId, flashColor);
            foreach (var r in _renderers)
            {
                if (r != null) r.SetPropertyBlock(_block);
            }

            _until = Time.time + duration;
            _on = true;
        }

        private void Update()
        {
            if (_on && Time.time >= _until) Clear();
        }

        private void OnDisable()
        {
            if (_on) Clear();
        }

        private void Clear()
        {
            _on = false;
            if (_renderers == null) return;
            foreach (var r in _renderers)
            {
                if (r != null) r.SetPropertyBlock(null);
            }
        }
    }
}

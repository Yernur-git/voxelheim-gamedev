using UnityEngine;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>
    /// Small, short camera shake for hits (added on top of ThirdPersonCamera, which runs at order 100).
    /// Can be switched off by the player: <see cref="Enabled"/> is stored in PlayerPrefs
    /// (key <see cref="PrefsKey"/>); in the ArtPlayable demo the K key toggles it.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class CameraShake : MonoBehaviour
    {
        public const string PrefsKey = "voxelheim.camera_shake";

        [SerializeField, Tooltip("Noise frequency of the shake (Hz).")] private float frequency = 26f;
        [SerializeField, Tooltip("Roll in degrees per metre of positional amplitude.")] private float rollPerMetre = 9f;
        [SerializeField, Tooltip("Upper limit of the summed amplitude (m).")] private float maxAmplitude = 0.12f;

        private static CameraShake _instance;
        private float _amplitude;
        private float _decay;
        private float _seed;
        private Vector3 _appliedPos;
        private Quaternion _appliedRot = Quaternion.identity;

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(PrefsKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(PrefsKey, value ? 1 : 0);
                if (!value && _instance != null) _instance._amplitude = 0f;
            }
        }

        /// <summary>Current shake strength (m), for tests and debug overlays.</summary>
        public static float CurrentAmplitude => _instance != null ? _instance._amplitude : 0f;

        /// <summary>Adds a shake: amplitude in metres, fading out over `duration` seconds.</summary>
        public static void Add(float amplitude, float duration)
        {
            if (_instance == null || !Enabled || amplitude <= 0f) return;
            var i = _instance;
            i._amplitude = Mathf.Min(i.maxAmplitude, Mathf.Max(i._amplitude, amplitude) + amplitude * 0.25f);
            i._decay = Mathf.Max(i._decay, i._amplitude / Mathf.Max(0.02f, duration));
        }

        private void OnEnable()
        {
            _instance = this;
            _seed = Random.value * 100f;
        }

        private void OnDisable()
        {
            if (_instance == this) _instance = null;
        }

        private void Restore()
        {
            transform.position -= _appliedPos;
            transform.rotation = transform.rotation * Quaternion.Inverse(_appliedRot);
            _appliedPos = Vector3.zero;
            _appliedRot = Quaternion.identity;
        }

        private void LateUpdate()
        {
            Restore(); // (a no-op when Update already restored the camera's own pose this frame)
            if (_amplitude <= 0f) return;

            var t = Time.time * frequency + _seed;
            var offset = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (2f * _amplitude);
            _appliedPos = transform.rotation * offset;
            _appliedRot = Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(t, 5.1f) - 0.5f) * 2f * _amplitude * rollPerMetre);
            transform.position += _appliedPos;
            transform.rotation = transform.rotation * _appliedRot;
            _amplitude = Mathf.Max(0f, _amplitude - _decay * Time.deltaTime);
            if (_amplitude <= 0f) _decay = 0f;
        }

        private void Update()
        {
            // the offset is removed before ThirdPersonCamera (LateUpdate, order 100) reads its own pose
            Restore();
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.kKey.wasPressedThisFrame) Enabled = !Enabled;
#endif
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Audio;

namespace Voxelheim.ArtDirection.Polish
{
    /// <summary>Pools one-shot particle prefabs and plays pooled sound effects (no allocations per hit).</summary>
    public sealed class FxPool : MonoBehaviour
    {
        private sealed class Live
        {
            public GameObject Go;
            public ParticleSystem[] Systems;
            public float Until;
        }

        private static FxPool _instance;
        private readonly Dictionary<GameObject, Stack<Live>> _free = new Dictionary<GameObject, Stack<Live>>();
        private readonly List<(GameObject prefab, Live live)> _active = new List<(GameObject, Live)>();
        private readonly List<AudioSource> _sources = new List<AudioSource>();
        private int _next;

        private static FxPool Instance
        {
            get
            {
                if (_instance != null) return _instance;
                _instance = new GameObject("FxPool").AddComponent<FxPool>();
                return _instance;
            }
        }

        /// <summary>Plays a particle prefab at a position, facing `forward` (its +Z), for `life` seconds.</summary>
        public static GameObject Play(GameObject prefab, Vector3 position, Vector3 forward, float life = 1.5f, Transform follow = null)
        {
            if (prefab == null) return null;
            var pool = Instance;
            if (!pool._free.TryGetValue(prefab, out var stack)) pool._free[prefab] = stack = new Stack<Live>();
            var live = stack.Count > 0 ? stack.Pop() : null;
            if (live == null || live.Go == null)
            {
                var go = Instantiate(prefab, pool.transform);
                live = new Live { Go = go, Systems = go.GetComponentsInChildren<ParticleSystem>(true) };
            }

            var t = live.Go.transform;
            t.SetParent(follow != null ? follow : pool.transform, false);
            t.SetPositionAndRotation(position, Quaternion.LookRotation(forward.sqrMagnitude > 1e-6f ? forward : Vector3.forward));
            live.Go.SetActive(true);
            foreach (var ps in live.Systems)
            {
                ps.Clear(true);
                ps.Play(true);
            }

            live.Until = Time.time + life;
            pool._active.Add((prefab, live));
            return live.Go;
        }

        /// <summary>Plays a clip in 3D at a position (volume follows the SFX setting when an AudioSettingsService exists).</summary>
        public static void Sound(AudioClip clip, Vector3 position, float volume = 1f, float pitchJitter = 0.06f)
        {
            if (clip == null) return;
            var pool = Instance;
            if (pool._sources.Count == 0) pool.CreateSources(10);
            var src = pool._sources[pool._next];
            pool._next = (pool._next + 1) % pool._sources.Count;
            src.transform.position = position;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.PlayOneShot(clip, volume);
        }

        private void CreateSources(int count)
        {
            var settings = FindAnyObjectByType<AudioSettingsService>();
            for (var i = 0; i < count; i++)
            {
                var go = new GameObject("Sfx" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0.6f;
                src.minDistance = 4f;
                src.maxDistance = 40f;
                src.rolloffMode = AudioRolloffMode.Linear;
                if (settings != null) settings.RegisterSfxSource(src);
                _sources.Add(src);
            }
        }

        private void Update()
        {
            var now = Time.time;
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var (prefab, live) = _active[i];
                if (live.Go != null && now < live.Until) continue;
                _active.RemoveAt(i);
                if (live.Go == null) continue;
                live.Go.SetActive(false);
                live.Go.transform.SetParent(transform, false);
                _free[prefab].Push(live);
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
    }
}

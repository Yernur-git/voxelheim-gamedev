using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Voxelheim.Core;

namespace Voxelheim.World.Testing
{
    /// <summary>
    /// Test stand-in for Enemy &amp; Progression's encounters: spawns coloured capsules (no AI).
    /// Debug: <b>K</b> defeats the active enemy nearest to the player; optional auto-defeat timer.
    /// Follows the real rules (SHARED_CONTRACTS): EnemyDefeated is raised once per encounter ID, an ID that was
    /// defeated is never activated again in this session, and as a save participant of the first phase (writes
    /// nothing) a new game or a load returns every enemy to the pool and forgets the defeated IDs.
    /// </summary>
    public sealed class StubEnemyEncounters : MonoBehaviour, IEnemyEncounters, ISaveParticipant
    {
        private sealed class ActiveEnemy
        {
            public EncounterRequest Request;
            public GameObject Visual;
            public float SpawnedAt;
        }

        [SerializeField, Min(1)] private int activeCap = 8;
        [SerializeField, Tooltip("0 = off. Otherwise enemies 'die' by themselves after this many seconds.")]
        private float autoDefeatAfterSeconds;
        [SerializeField] private bool spawnVisuals = true;
        [SerializeField] private InterfaceRef<IPlayerCharacter> player;
        [SerializeField, Tooltip("Font of the debug labels (Noto Sans). Empty = built-in LegacyRuntime fallback.")]
        private Font labelFont;

        private readonly Dictionary<string, ActiveEnemy> _active = new Dictionary<string, ActiveEnemy>(StringComparer.Ordinal);
        private readonly List<string> _expired = new List<string>();
        private readonly HashSet<string> _defeated = new HashSet<string>(StringComparer.Ordinal);
        private Material _goblinMat;
        private Material _skeletonMat;

        public readonly List<string> ActivationLog = new List<string>();

        public event Action<EnemyDefeatedInfo> EnemyDefeated;

        public int ActiveCount => _active.Count;
        public int DefeatedCount => _defeated.Count;
        public bool WasDefeated(string encounterId) => encounterId != null && _defeated.Contains(encounterId);
        public bool SpawnVisuals { get => spawnVisuals; set => spawnVisuals = value; }

        public bool TryActivate(in EncounterRequest request)
        {
            var known = request.EnemyTypeId == "enemy.goblin_raider" || request.EnemyTypeId == "enemy.skeleton_guard";
            var ok = known && !string.IsNullOrEmpty(request.EncounterId) && _active.Count < activeCap &&
                     !_active.ContainsKey(request.EncounterId) && !_defeated.Contains(request.EncounterId);
            ActivationLog.Add($"{request.EncounterId} {request.EnemyTypeId} -> {(ok ? "active" : "refused")}");
            if (!ok) return false;
            _active[request.EncounterId] = new ActiveEnemy
            {
                Request = request,
                Visual = spawnVisuals ? CreateVisual(request) : null,
                SpawnedAt = Time.time,
            };
            return true;
        }

        public void Deactivate(string encounterId)
        {
            if (encounterId == null || !_active.TryGetValue(encounterId, out var e)) return;
            _active.Remove(encounterId);
            DestroyVisual(e);
        }

        public bool IsActive(string encounterId) => encounterId != null && _active.ContainsKey(encounterId);

        /// <summary>Kills an active enemy: removes it and raises EnemyDefeated once.</summary>
        public bool DebugDefeat(string encounterId)
        {
            if (encounterId == null || !_active.TryGetValue(encounterId, out var e)) return false;
            _active.Remove(encounterId);
            _defeated.Add(encounterId);
            var pos = e.Visual != null ? e.Visual.transform.position : e.Request.Position;
            DestroyVisual(e);
            Debug.Log($"[StubEnemies] defeated {encounterId}");
            EnemyDefeated?.Invoke(new EnemyDefeatedInfo(encounterId, e.Request.EnemyTypeId, pos, 0));
            return true;
        }

        // ------------------------------------------------------------------ ISaveParticipant (writes nothing)
        public SaveLoadPhase Phase => SaveLoadPhase.CharacterAndProgression;
        public void ResetForNewGame() => ReturnAllAndForget();
        public void WriteTo(SaveData data) { }
        public void ReadFrom(SaveData data) => ReturnAllAndForget();

        private void ReturnAllAndForget()
        {
            foreach (var e in _active.Values) DestroyVisual(e);
            _active.Clear();
            _defeated.Clear();
        }

        /// <summary>Tests only: raises EnemyDefeated without any checks (duplicates, unknown IDs).</summary>
        public void DebugRaiseDefeated(string encounterId, string enemyTypeId) =>
            EnemyDefeated?.Invoke(new EnemyDefeatedInfo(encounterId, enemyTypeId, Vector3.zero, 0));

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame) DefeatNearest();
            if (autoDefeatAfterSeconds <= 0f || _active.Count == 0) return;
            _expired.Clear();
            foreach (var pair in _active)
            {
                if (Time.time - pair.Value.SpawnedAt >= autoDefeatAfterSeconds) _expired.Add(pair.Key);
            }

            foreach (var id in _expired) DebugDefeat(id);
        }

        private void DefeatNearest()
        {
            var root = player.Value?.Root;
            string best = null;
            var bestSqr = float.MaxValue;
            foreach (var pair in _active)
            {
                var p = pair.Value.Visual != null ? pair.Value.Visual.transform.position : pair.Value.Request.Position;
                var sqr = root != null ? (p - root.position).sqrMagnitude : 0f;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = pair.Key;
                }
            }

            if (best != null) DebugDefeat(best);
        }

        private GameObject CreateVisual(in EncounterRequest r)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "StubEnemy " + r.EncounterId;
            var col = go.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
            go.transform.SetParent(transform, true);
            var goblin = r.EnemyTypeId == "enemy.goblin_raider";
            go.transform.SetPositionAndRotation(r.Position + Vector3.up * (goblin ? 0.7f : 1f), r.Rotation);
            go.transform.localScale = goblin ? new Vector3(0.6f, 0.7f, 0.6f) : new Vector3(0.8f, 1f, 0.8f);
            go.GetComponent<MeshRenderer>().sharedMaterial = goblin ? GoblinMat() : SkeletonMat();
            WorldLabel.Create(go.transform, new Vector3(0f, 1.6f, 0f), (goblin ? "Goblin" : "Skeleton") + " [K]", 28, new Color(1f, 0.6f, 0.5f), labelFont);
            return go;
        }

        private Material GoblinMat() => _goblinMat != null ? _goblinMat : _goblinMat = MakeMat(new Color32(0x8C, 0xBF, 0x3F, 0xFF));
        private Material SkeletonMat() => _skeletonMat != null ? _skeletonMat : _skeletonMat = MakeMat(new Color32(0xE8, 0xDF, 0xC6, 0xFF));

        private static Material MakeMat(Color c)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else m.color = c;
            return m;
        }

        private static void DestroyVisual(ActiveEnemy e)
        {
            if (e.Visual == null) return;
            if (Application.isPlaying) Destroy(e.Visual);
            else DestroyImmediate(e.Visual);
        }
    }
}

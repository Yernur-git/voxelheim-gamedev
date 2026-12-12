using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>
    /// Race look on the shared rig. Two kinds of hero model are supported:
    ///  - the old game model contains the voxel parts of every race (human_*, elf_*, orc_*): only the parts of
    ///    the current race are enabled (<see cref="ApplyTo"/>);
    ///  - the Art Direction model (ModelAD) has one set of parts (AD_Hero_head, ...) on the same bones for every
    ///    race: a race look swaps <see cref="MeshFilter.sharedMesh"/> per part name and scales the visual root
    ///    (<c>modelRoot</c>) uniformly. The human look is the model's own meshes; a race without a look (or an
    ///    unknown race) shows them too. Rig, animations, weapon socket and equipment stay shared.
    /// The race comes from <see cref="IProgression.Snapshot"/> when the stats provider is an
    /// <see cref="IProgression"/>, otherwise from the inspector value. Work is done only when the race changes.
    /// </summary>
    public sealed class HeroAppearance : MonoBehaviour
    {
        public const string Human = "race.human";
        public const string Elf = "race.elf";
        public const string Orc = "race.orc";

        private static readonly string[] Prefixes = { "human_", "elf_", "orc_" };

        [Serializable]
        public struct PartMesh
        {
            [Tooltip("Name of the part object below the model root (e.g. AD_Hero_head).")]
            public string part;
            public Mesh mesh;
        }

        [Serializable]
        public sealed class RaceLook
        {
            [Tooltip("Race id (race.elf, race.orc). The human look is the model's own meshes.")]
            public string raceId;
            [Tooltip("Uniform scale of the visual root (modelRoot only, never the character root). 0 = 1.")]
            public float scale = 1f;
            public List<PartMesh> parts = new List<PartMesh>();
        }

        [SerializeField] private InterfaceRef<IPlayerStatsProvider> statsProvider;
        [SerializeField] private string raceId = Human;
        [SerializeField, Tooltip("Root of the hero model (defaults to this object).")]
        private Transform modelRoot;
        [SerializeField, Tooltip("Per-race part meshes for a model whose parts are shared by every race (filled by the Art Direction builder).")]
        private List<RaceLook> raceLooks = new List<RaceLook>();

        private IProgression _progression;

        // Look cache: built once per model root (defaults = the model's own meshes and scale), look tables
        // rebuilt only when the looks change. Swapping a race then allocates nothing.
        private Transform _cachedRoot;
        private readonly Dictionary<MeshFilter, Mesh> _originals = new Dictionary<MeshFilter, Mesh>();
        private MeshFilter[] _filters;
        private Mesh[] _defaultMeshes;
        private Vector3 _baseScale = Vector3.one;
        private Mesh[][] _lookMeshes;
        private string _appliedRace;
        private bool _applied;

        public string RaceId => raceId;
        public IReadOnlyList<RaceLook> RaceLooks => raceLooks;

        /// <summary>Number of times the look was actually changed (repeated races are skipped).</summary>
        public int LookChanges { get; private set; }

        public static string PartPrefix(string race)
        {
            switch (race)
            {
                case Elf: return "elf_";
                case Orc: return "orc_";
                default: return "human_";
            }
        }

        public void SetSource(IPlayerStatsProvider provider)
        {
            Unsubscribe();
            _progression = provider as IProgression;
            Subscribe();
        }

        /// <summary>Visual root that race looks scale (tests and builders; the prefab sets it in the inspector).</summary>
        public void SetModelRoot(Transform root)
        {
            RestoreDefaults();
            modelRoot = root;
            _cachedRoot = null;
            _applied = false;
        }

        /// <summary>Replaces the race looks (tests and builders); the next <see cref="Apply"/> re-applies the race.</summary>
        public void SetRaceLooks(List<RaceLook> looks)
        {
            raceLooks = looks ?? new List<RaceLook>();
            _lookMeshes = null;
            _applied = false;
        }

        private void OnEnable()
        {
            _progression ??= statsProvider.Value as IProgression;
            Subscribe();
        }

        private void OnDisable() => Unsubscribe();

        private void Subscribe()
        {
            if (_progression == null)
            {
                Apply(raceId);
                return;
            }

            _progression.ProgressionChanged -= OnProgressionChanged;
            _progression.ProgressionChanged += OnProgressionChanged;
            Apply(_progression.Snapshot.RaceId);
        }

        private void Unsubscribe()
        {
            if (_progression != null) _progression.ProgressionChanged -= OnProgressionChanged;
        }

        private void OnProgressionChanged(ProgressionSnapshot snapshot) => Apply(snapshot.RaceId);

        public void Apply(string race)
        {
            raceId = string.IsNullOrEmpty(race) ? Human : race;
            var root = modelRoot != null ? modelRoot : transform;
            if (_applied && _appliedRace == raceId && _cachedRoot == root) return;
            ApplyTo(root, raceId);
            ApplyLook(root, raceId);
            _appliedRace = raceId;
            _applied = true;
            LookChanges++;
        }

        /// <summary>Enables the parts of one race below root (also used by editor previews).</summary>
        public static int ApplyTo(Transform root, string race)
        {
            var prefix = PartPrefix(race);
            var shown = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var partName = r.gameObject.name;
                if (!IsRacePart(partName)) continue;
                var show = partName.StartsWith(prefix, StringComparison.Ordinal);
                if (r.gameObject.activeSelf != show) r.gameObject.SetActive(show);
                if (show) shown++;
            }

            return shown;
        }

        private static bool IsRacePart(string partName)
        {
            foreach (var p in Prefixes)
            {
                if (partName.StartsWith(p, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ mesh looks

        private void ApplyLook(Transform root, string race)
        {
            var hasLooks = raceLooks != null && raceLooks.Count > 0;
            if (!hasLooks && _cachedRoot == null) return; // model without race meshes (old model): nothing to do

            EnsureCache(root);
            var look = IndexOfLook(race);
            var meshes = look >= 0 ? _lookMeshes[look] : null;
            for (var i = 0; i < _filters.Length; i++)
            {
                var filter = _filters[i];
                if (filter == null) continue;
                var mesh = meshes != null && meshes[i] != null ? meshes[i] : _defaultMeshes[i];
                if (filter.sharedMesh != mesh) filter.sharedMesh = mesh;
            }

            // Scale only a dedicated visual root, never the character itself (colliders, controller).
            if (modelRoot == null || modelRoot == transform) return;
            var scale = look >= 0 && raceLooks[look].scale > 0f ? raceLooks[look].scale : 1f;
            var target = _baseScale * scale;
            if (root.localScale != target) root.localScale = target;
        }

        private int IndexOfLook(string race)
        {
            if (raceLooks == null) return -1;
            for (var i = 0; i < raceLooks.Count; i++)
            {
                if (raceLooks[i] != null && raceLooks[i].raceId == race) return i;
            }

            return -1;
        }

        private void EnsureCache(Transform root)
        {
            if (_cachedRoot != root)
            {
                _cachedRoot = root;
                _baseScale = root.localScale;
                _originals.Clear();
                _lookMeshes = null;
            }

            if (_lookMeshes != null) return;

            // Parts named by any look, plus parts swapped before (so they can be restored). A part seen for the
            // first time still shows its own mesh: that is its default. Weapons in the hand socket are never named.
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (raceLooks != null)
            {
                foreach (var look in raceLooks)
                {
                    if (look?.parts == null) continue;
                    foreach (var p in look.parts)
                    {
                        if (!string.IsNullOrEmpty(p.part)) names.Add(p.part);
                    }
                }
            }

            var filters = new List<MeshFilter>();
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!names.Contains(f.gameObject.name) && !_originals.ContainsKey(f)) continue;
                if (!_originals.ContainsKey(f)) _originals[f] = f.sharedMesh;
                filters.Add(f);
            }

            _filters = filters.ToArray();
            _defaultMeshes = new Mesh[_filters.Length];
            for (var i = 0; i < _filters.Length; i++) _defaultMeshes[i] = _originals[_filters[i]];

            var count = raceLooks != null ? raceLooks.Count : 0;
            _lookMeshes = new Mesh[count][];
            for (var l = 0; l < count; l++)
            {
                var meshes = new Mesh[_filters.Length];
                var parts = raceLooks[l]?.parts;
                if (parts != null)
                {
                    for (var i = 0; i < _filters.Length; i++)
                    {
                        var partName = _filters[i].gameObject.name;
                        foreach (var p in parts)
                        {
                            if (p.part != partName) continue;
                            meshes[i] = p.mesh;
                            break;
                        }
                    }
                }

                _lookMeshes[l] = meshes;
            }
        }

        /// <summary>Puts the model's own meshes and scale back (before the model root changes).</summary>
        private void RestoreDefaults()
        {
            if (_cachedRoot == null) return;
            foreach (var pair in _originals)
            {
                if (pair.Key != null && pair.Key.sharedMesh != pair.Value) pair.Key.sharedMesh = pair.Value;
            }

            if (modelRoot != null && modelRoot != transform && _cachedRoot == modelRoot) _cachedRoot.localScale = _baseScale;
        }
    }
}

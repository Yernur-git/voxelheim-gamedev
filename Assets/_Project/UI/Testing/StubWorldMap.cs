using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.UI.Testing
{
    /// <summary>
    /// Test stand-in for World &amp; Quests' <see cref="IWorldMap"/>: an 80 x 80 m village around the origin (no picture,
    /// so the minimap draws its plain plate), four markers and the elder as the objective.
    /// </summary>
    public sealed class StubWorldMap : MonoBehaviour, IWorldMap
    {
        [SerializeField] private Rect bounds = new Rect(-40f, -40f, 80f, 80f);
        [SerializeField] private Texture mapTexture;
        [SerializeField] private string areaNameKey = "ui.debug.sample_area";

        private readonly List<MapMarker> _markers = new List<MapMarker>
        {
            new MapMarker("npc.elder", MapMarkerKind.QuestGiver, new Vector3(5f, 0f, 12f)),
            new MapMarker("npc.blacksmith", MapMarkerKind.Vendor, new Vector3(-12f, 0f, 6f)),
            new MapMarker("floor.ruins_1", MapMarkerKind.Dungeon, new Vector3(22f, 0f, 30f)),
            new MapMarker("item.wood", MapMarkerKind.Resource, new Vector3(-25f, 0f, -15f)),
        };

        private bool _hasObjective = true;
        private Vector3 _objective = new Vector3(5f, 0f, 12f);
        private Action _mapChanged;

        public Rect Bounds => bounds;
        public Texture MapTexture => mapTexture;
        public string AreaNameKey => areaNameKey;
        public IReadOnlyList<MapMarker> Markers => _markers;

        /// <summary>Number of current <see cref="MapChanged"/> subscribers (tests check unsubscription).</summary>
        public int SubscriberCount => _mapChanged == null ? 0 : _mapChanged.GetInvocationList().Length;

        public event Action MapChanged
        {
            add => _mapChanged += value;
            remove => _mapChanged -= value;
        }

        public bool TryGetObjectiveTarget(out Vector3 position)
        {
            position = _objective;
            return _hasObjective;
        }

        public void SetBounds(Rect value)
        {
            bounds = value;
            _mapChanged?.Invoke();
        }

        public void SetMarkers(IEnumerable<MapMarker> markers)
        {
            _markers.Clear();
            if (markers != null) _markers.AddRange(markers);
            _mapChanged?.Invoke();
        }

        public void SetObjective(Vector3? target)
        {
            _hasObjective = target.HasValue;
            if (target.HasValue) _objective = target.Value;
            _mapChanged?.Invoke();
        }

        public void SetArea(string nameKey)
        {
            areaNameKey = nameKey;
            _mapChanged?.Invoke();
        }
    }
}

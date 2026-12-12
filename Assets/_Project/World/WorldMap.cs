using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Dungeons;
using Voxelheim.Quests;

namespace Voxelheim.World
{
    /// <summary>
    /// <see cref="IWorldMap"/> of the game: the overworld (baked top-down picture, NPCs, ruins entrance, resource nodes)
    /// or, while the player is in a dungeon floor, that floor (stairs and boss markers from <see cref="DungeonFloor"/>).
    /// The objective target follows the current quest objective (NPC to talk to, nearest available resource, the hunting
    /// ground, the ruins entrance / the next enemy or stairs inside a floor).
    ///
    /// Choice: markers are collected once per area change from the scene's interactables and kept in one list, so the UI
    /// reads them every frame without allocation; only the resource markers' availability is refreshed (on gather/regrow
    /// a few times a minute, through <see cref="ResourceCollected"/> and a 1 s poll).
    /// </summary>
    public sealed class WorldMap : MonoBehaviour, IWorldMap
    {
        [SerializeField] private WorldProgress world;
        [SerializeField] private FloorTravel travel;
        [SerializeField, Tooltip("World XZ rectangle of the overworld picture (x = world x, y = world z).")]
        private Rect overworldBounds = new Rect(0f, 0f, 60f, 60f);
        [SerializeField, Tooltip("Baked top-down picture of the overworld (Editor: GameSceneBuilder). Empty = plain background.")]
        private Texture overworldTexture;
        [SerializeField] private string overworldAreaKey = "ui.world.map.village";
        [SerializeField, Tooltip("Hunting grounds of Defeat objectives: enemy.* type → zone centre.")]
        private List<HuntingGround> huntingGrounds = new List<HuntingGround>();

        [Serializable]
        public sealed class HuntingGround
        {
            public string enemyTypeId;
            public Transform point;
        }

        private readonly List<MapMarker> _markers = new List<MapMarker>(32);
        private readonly List<NpcInteractable> _npcs = new List<NpcInteractable>();
        private readonly List<ResourceNode> _nodes = new List<ResourceNode>();
        private readonly List<bool> _nodeAvailable = new List<bool>();
        private DungeonEntrance _entrance;
        private DungeonFloor _floor;
        private float _nextPoll;

        public Rect Bounds => _floor != null ? _floor.MapBounds : overworldBounds;
        public Texture MapTexture => _floor != null ? null : overworldTexture;
        public string AreaNameKey => _floor != null ? _floor.FloorId + ".name" : overworldAreaKey;
        public IReadOnlyList<MapMarker> Markers => _markers;
        public event Action MapChanged;

        private void Awake() => CollectOverworld();

        private void OnEnable()
        {
            if (travel != null) travel.FloorChanged += OnFloorChanged;
            if (world != null)
            {
                world.State.ObjectiveChanged += OnObjectiveChanged;
                world.State.FactionChanged += OnFactionChanged;
            }

            OnFloorChanged();
        }

        private void OnDisable()
        {
            if (travel != null) travel.FloorChanged -= OnFloorChanged;
            if (world != null)
            {
                world.State.ObjectiveChanged -= OnObjectiveChanged;
                world.State.FactionChanged -= OnFactionChanged;
            }

            AttachFloor(null);
        }

        private void Update()
        {
            if (_floor != null || Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 1f;
            var changed = false;
            for (var i = 0; i < _nodes.Count; i++)
            {
                var available = _nodes[i] != null && _nodes[i].Logic.IsAvailable;
                if (available == _nodeAvailable[i]) continue;
                _nodeAvailable[i] = available;
                changed = true;
            }

            if (changed) Rebuild();
        }

        private void OnObjectiveChanged(ObjectiveInfo _) => MapChanged?.Invoke();
        private void OnFactionChanged(string _) => Rebuild();

        private void OnFloorChanged()
        {
            AttachFloor(travel != null ? travel.ActiveFloor : null);
            Rebuild();
        }

        private void AttachFloor(DungeonFloor floor)
        {
            if (_floor == floor) return;
            if (_floor != null) _floor.MapChanged -= Rebuild;
            _floor = floor;
            if (_floor != null) _floor.MapChanged += Rebuild;
        }

        /// <summary>Finds the overworld NPCs, the ruins entrance and the resource nodes (also inactive ones) of this scene.</summary>
        public void CollectOverworld()
        {
            _npcs.Clear();
            _nodes.Clear();
            _nodeAvailable.Clear();
            _entrance = null;
            var scene = gameObject.scene;
            foreach (var root in scene.GetRootGameObjects())
            {
                _npcs.AddRange(root.GetComponentsInChildren<NpcInteractable>(true));
                foreach (var n in root.GetComponentsInChildren<ResourceNode>(true))
                {
                    _nodes.Add(n);
                    _nodeAvailable.Add(n.Logic.IsAvailable);
                }

                if (_entrance == null) _entrance = root.GetComponentInChildren<DungeonEntrance>(true);
            }
        }

        private void Rebuild()
        {
            _markers.Clear();
            if (_floor != null)
            {
                _floor.GetMapMarkers(_markers);
            }
            else
            {
                foreach (var npc in _npcs)
                {
                    if (npc == null) continue;
                    _markers.Add(new MapMarker(npc.NpcId, KindOf(npc), npc.transform.position));
                }

                if (_entrance != null) _markers.Add(new MapMarker(WorldIds.Floor1, MapMarkerKind.Dungeon, _entrance.transform.position));
                for (var i = 0; i < _nodes.Count; i++)
                {
                    var n = _nodes[i];
                    if (n == null || !_nodeAvailable[i]) continue;
                    _markers.Add(new MapMarker(n.Logic.ItemId, MapMarkerKind.Resource, n.transform.position));
                }
            }

            MapChanged?.Invoke();
        }

        private MapMarkerKind KindOf(NpcInteractable npc)
        {
            if (npc.IsVendor) return MapMarkerKind.Vendor;
            if (npc.OffersFactionChoice) return MapMarkerKind.QuestGiver;
            var faction = world != null ? world.State.FactionId : null;
            if (npc.NpcId == WorldIds.Scout) return MapMarkerKind.QuestGiver;
            if (faction == null && (npc.NpcId == WorldIds.Captain || npc.NpcId == WorldIds.Ranger)) return MapMarkerKind.QuestGiver;
            if (faction != null && npc.NpcId == WorldIds.FactionLeader(faction)) return MapMarkerKind.QuestGiver;
            return MapMarkerKind.Npc;
        }

        public bool TryGetObjectiveTarget(out Vector3 position)
        {
            position = default;
            if (world == null) return false;
            var player = world.Player;
            var from = player != null && player.Root != null ? player.Root.position : Vector3.zero;
            if (_floor != null) return _floor.TryGetObjectivePoint(from, out position);
            if (!world.State.TryGetCurrentObjectiveTarget(out var type, out var target)) return false;
            switch (type)
            {
                case ObjectiveType.TalkTo:
                    return TryFindNpc(target, out position);
                case ObjectiveType.ChooseFaction:
                    foreach (var npc in _npcs)
                    {
                        if (npc != null && npc.OffersFactionChoice)
                        {
                            position = npc.transform.position;
                            return true;
                        }
                    }

                    return false;
                case ObjectiveType.Gather:
                    return TryFindNearestNode(target, from, out position);
                case ObjectiveType.Defeat:
                    foreach (var g in huntingGrounds)
                    {
                        if (g != null && g.point != null && g.enemyTypeId == target)
                        {
                            position = g.point.position;
                            return true;
                        }
                    }

                    return false;
                case ObjectiveType.ClearFloor:
                    if (_entrance == null) return false;
                    position = _entrance.transform.position;
                    return true;
                default:
                    return false;
            }
        }

        private bool TryFindNpc(string npcId, out Vector3 position)
        {
            foreach (var npc in _npcs)
            {
                if (npc == null || npc.NpcId != npcId) continue;
                position = npc.transform.position;
                return true;
            }

            position = default;
            return false;
        }

        private bool TryFindNearestNode(string itemId, Vector3 from, out Vector3 position)
        {
            position = default;
            var best = float.MaxValue;
            for (var pass = 0; pass < 2 && best == float.MaxValue; pass++)
            {
                for (var i = 0; i < _nodes.Count; i++)
                {
                    var n = _nodes[i];
                    if (n == null || n.Logic.ItemId != itemId) continue;
                    if (pass == 0 && !n.Logic.IsAvailable) continue; // prefer nodes that can be gathered now
                    var d = (n.transform.position - from).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    position = n.transform.position;
                }
            }

            return best < float.MaxValue;
        }
    }
}

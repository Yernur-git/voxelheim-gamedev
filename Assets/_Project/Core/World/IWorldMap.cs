using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>What a minimap marker stands for (icon and colour are chosen by the UI).</summary>
    public enum MapMarkerKind
    {
        Npc = 0,
        Vendor = 1,
        QuestGiver = 2,
        Dungeon = 3,
        Resource = 4,
        Stairs = 5,
        Boss = 6,
    }

    /// <summary>A point of interest on the minimap.</summary>
    public readonly struct MapMarker
    {
        /// <summary>Stable ID of the object (npc.*, floor.*, item.* for resources...), for tests and tooltips.</summary>
        public readonly string Id;

        public readonly MapMarkerKind Kind;
        public readonly Vector3 Position;

        public MapMarker(string id, MapMarkerKind kind, Vector3 position)
        {
            Id = id;
            Kind = kind;
            Position = position;
        }
    }

    /// <summary>
    /// Minimap data of the area the player is in (the overworld or the current dungeon floor). Implemented by
    /// World &amp; Quests, drawn by UI &amp; Services together with <see cref="IPlayerCharacter.Root"/>. Display only.
    /// </summary>
    public interface IWorldMap
    {
        /// <summary>World XZ rectangle covered by <see cref="MapTexture"/> (x = world x, y = world z).</summary>
        Rect Bounds { get; }

        /// <summary>Top-down picture of the area (north = +z up), or null: the UI then draws a plain background.</summary>
        Texture MapTexture { get; }

        /// <summary>Localization key of the area name (e.g. <c>ui.world.map.village</c> or <c>floor.ruins_2.name</c>).</summary>
        string AreaNameKey { get; }

        IReadOnlyList<MapMarker> Markers { get; }

        /// <summary>Where the current objective points (NPC to talk to, resource area, ruins entrance, stairs).</summary>
        bool TryGetObjectiveTarget(out Vector3 position);

        /// <summary>Raised when the area, the markers or the objective target change.</summary>
        event Action MapChanged;
    }
}

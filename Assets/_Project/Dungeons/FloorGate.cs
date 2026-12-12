using System;
using System.Collections.Generic;

namespace Voxelheim.Dungeons
{
    /// <summary>
    /// Opens once every required encounter of ONE floor run has been defeated (the run's IDs
    /// "&lt;floorId&gt;.&lt;slot&gt;#&lt;run&gt;" from <see cref="Voxelheim.Core.EncounterIds.ForFloorSlot"/>; a new run gets a new gate).
    /// Unknown encounter IDs and duplicate defeat events are ignored. Plain C# (unit-tested).
    /// </summary>
    public sealed class FloorGate
    {
        private readonly HashSet<string> _required = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _defeated = new HashSet<string>(StringComparer.Ordinal);

        public FloorGate(string floorId, IEnumerable<string> requiredEncounterIds)
        {
            FloorId = floorId;
            if (requiredEncounterIds != null)
            {
                foreach (var id in requiredEncounterIds)
                {
                    if (!string.IsNullOrEmpty(id)) _required.Add(id);
                }
            }

            // A floor without required enemies is open from the start.
            IsOpen = _required.Count == 0;
        }

        public string FloorId { get; }
        public bool IsOpen { get; private set; }
        public int RequiredCount => _required.Count;
        public int DefeatedCount => _defeated.Count;
        public int Remaining => _required.Count - _defeated.Count;

        /// <summary>Raised exactly once, when the gate opens through defeats or <see cref="ForceOpen"/>.</summary>
        public event Action Opened;

        public bool IsRequired(string encounterId) => encounterId != null && _required.Contains(encounterId);

        /// <summary>Returns true only the first time a required encounter is reported.</summary>
        public bool NotifyDefeated(string encounterId)
        {
            if (IsOpen || !IsRequired(encounterId) || !_defeated.Add(encounterId)) return false;
            if (_defeated.Count == _required.Count) Open();
            return true;
        }

        /// <summary>Used when the floor was already cleared earlier (save) — no enemies are spawned again.</summary>
        public void ForceOpen()
        {
            if (!IsOpen) Open();
        }

        private void Open()
        {
            IsOpen = true;
            Opened?.Invoke();
        }
    }
}

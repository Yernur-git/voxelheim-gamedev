using System;
using System.Globalization;

namespace Voxelheim.Core
{
    /// <summary>
    /// Encounter ID format: <c>&lt;baseId&gt;#&lt;sequence&gt;</c>, where baseId is a <see cref="StableId"/> of the
    /// place and sequence is a positive number that World &amp; Quests takes from
    /// <see cref="WorldSaveData.nextEncounterSequence"/> and never reuses within a save.
    /// <list type="bullet">
    /// <item>Overworld spawn: <c>spawn.forest_edge#17</c> (one sequence value per spawned enemy).</item>
    /// <item>Dungeon floor run: <c>floor.ruins_1.guard_2#18</c> (one sequence value per floor entry, shared by its slots).</item>
    /// </list>
    /// Because the sequence is unique per save, every spawn and every repeated floor run gets new IDs:
    /// Enemy &amp; Progression can keep its "once per ID" rule and XP is granted once per kill.
    /// </summary>
    public static class EncounterIds
    {
        public const char SequenceSeparator = '#';

        /// <summary>First sequence value of a new save.</summary>
        public const int FirstSequence = 1;

        /// <summary>"spawn.forest_edge", 17 → "spawn.forest_edge#17". Throws for an invalid base ID or sequence &lt; 1.</summary>
        public static string Create(string baseId, int sequence)
        {
            if (!StableId.IsValid(baseId)) throw new ArgumentException($"'{baseId}' is not a valid StableId.", nameof(baseId));
            if (sequence < FirstSequence) throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Sequence starts at 1.");
            return baseId + SequenceSeparator + sequence.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>"floor.ruins_1", "guard_2", 18 → "floor.ruins_1.guard_2#18".</summary>
        public static string ForFloorSlot(string floorId, string slot, int runSequence)
        {
            if (!StableId.IsValid(floorId, StableId.Floor)) throw new ArgumentException($"'{floorId}' is not a floor ID.", nameof(floorId));
            return Create(floorId + "." + slot, runSequence);
        }

        public static bool TryParse(string encounterId, out string baseId, out int sequence)
        {
            baseId = null;
            sequence = 0;
            if (string.IsNullOrEmpty(encounterId)) return false;

            var hash = encounterId.LastIndexOf(SequenceSeparator);
            if (hash <= 0 || hash == encounterId.Length - 1) return false;

            var head = encounterId.Substring(0, hash);
            var tail = encounterId.Substring(hash + 1);
            for (var i = 0; i < tail.Length; i++)
            {
                if (tail[i] < '0' || tail[i] > '9') return false;
            }

            if (!StableId.IsValid(head)) return false;
            if (!int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < FirstSequence) return false;

            baseId = head;
            sequence = n;
            return true;
        }

        /// <summary>True for a well-formed "&lt;baseId&gt;#&lt;n&gt;" ID.</summary>
        public static bool IsEncounterId(string id) => TryParse(id, out _, out _);
    }
}

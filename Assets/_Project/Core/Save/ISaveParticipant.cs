namespace Voxelheim.Core
{
    /// <summary>
    /// Load order used by the save coordinator (lowest first). It matches the agreed order:
    /// validate data → character and progression → inventory/equipment → world/quests/checkpoint →
    /// player current state → UI refresh.
    /// </summary>
    public enum SaveLoadPhase
    {
        CharacterAndProgression = 10,
        InventoryAndEquipment = 20,
        WorldAndQuests = 30,
        PlayerState = 40,
        Presentation = 50,
    }

    /// <summary>
    /// Implemented by each owner's state holder and registered with the save coordinator (UI &amp; Services).
    /// A participant reads and writes only its own section of <see cref="SaveData"/>.
    /// </summary>
    public interface ISaveParticipant
    {
        SaveLoadPhase Phase { get; }

        /// <summary>Default state for a new game (also used when the save file is missing).</summary>
        void ResetForNewGame();

        void WriteTo(SaveData data);

        /// <summary>Called in <see cref="Phase"/> order with data the coordinator has already validated.</summary>
        void ReadFrom(SaveData data);
    }
}

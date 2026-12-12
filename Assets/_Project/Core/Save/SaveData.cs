using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>
    /// The single versioned save file (JsonUtility-friendly: public fields, lists, no dictionaries,
    /// no scene references). Each owner reads and writes only its own section.
    /// Settings (language, volumes) are a separate file owned by UI &amp; Services.
    /// </summary>
    [Serializable]
    public sealed class SaveData
    {
        /// <summary>
        /// Increase when the format changes and add the step to <see cref="TryUpgradeToCurrentVersion"/>.
        /// v2: <see cref="CharacterSaveData.grantedXpIds"/>, <see cref="WorldSaveData.nextEncounterSequence"/>.
        /// v3: <see cref="combat"/> (the two active combat slots).
        /// </summary>
        public const int CurrentVersion = 3;

        public int version = CurrentVersion;
        public string savedAtUtc;

        public CharacterSaveData character = new CharacterSaveData();      // Enemy & Progression
        public InventorySaveData inventory = new InventorySaveData();      // UI & Services
        public WorldSaveData world = new WorldSaveData();                  // World & Quests
        public PlayerStateSaveData player = new PlayerStateSaveData();     // Player & Combat
        public CombatSlotsSaveData combat = new CombatSlotsSaveData();     // Player & Combat (active slots)

        /// <summary>Optional achievement/one-off flags (UI &amp; Services).</summary>
        public List<string> flags = new List<string>();

        public bool IsVersionSupported => version >= 1 && version <= CurrentVersion;

        /// <summary>
        /// Called by the save coordinator after JsonUtility.FromJson and before any ReadFrom: replaces missing
        /// sections and lists with empty ones and upgrades an older supported version in place.
        /// Returns false (and changes nothing) for an unsupported version; the coordinator then keeps the file
        /// for recovery and starts safely.
        /// </summary>
        public bool TryUpgradeToCurrentVersion()
        {
            if (!IsVersionSupported) return false;

            character ??= new CharacterSaveData();
            inventory ??= new InventorySaveData();
            world ??= new WorldSaveData();
            player ??= new PlayerStateSaveData();
            combat ??= new CombatSlotsSaveData();
            combat.slots ??= new List<string>();
            flags ??= new List<string>();
            character.grantedXpIds ??= new List<string>();
            inventory.items ??= new List<ItemStackData>();
            world.quests ??= new List<QuestSaveData>();
            world.pendingRewards ??= new List<ItemStackData>();

            // v1 -> v2: no XP grant history was stored (starts empty); encounter numbering starts fresh.
            if (world.nextEncounterSequence < EncounterIds.FirstSequence) world.nextEncounterSequence = EncounterIds.FirstSequence;

            // v2 -> v3: no slots were stored (empty list); the combat slots fill their defaults on load:
            // slot 1 = the equipped weapon, slot 2 = Fireball, as the old Attack and Fireball buttons were.

            version = CurrentVersion;
            return true;
        }
    }

    [Serializable]
    public sealed class CharacterSaveData
    {
        public string raceId;
        public int level = 1;
        public int xp;

        /// <summary>
        /// Grant IDs already rewarded with XP that must survive save/load (quest IDs and other one-off rewards),
        /// so <see cref="IProgression.TryGrantXp"/> stays once-per-ID after loading. Encounter IDs are not stored:
        /// see <see cref="XpGrantIds.IsPersistent"/>.
        /// </summary>
        public List<string> grantedXpIds = new List<string>();
    }

    [Serializable]
    public sealed class InventorySaveData
    {
        public int gold;
        public List<ItemStackData> items = new List<ItemStackData>();
        public string equippedWeaponId;
    }

    [Serializable]
    public sealed class ItemStackData
    {
        public string itemId;
        public int quantity;
    }

    [Serializable]
    public sealed class WorldSaveData
    {
        public string factionId;
        public List<QuestSaveData> quests = new List<QuestSaveData>();
        public string highestClearedFloorId;
        public string checkpointId;
        public bool gameCompleted;

        /// <summary>
        /// Next free sequence for encounter IDs (<see cref="EncounterIds"/>). World &amp; Quests takes a value for every
        /// overworld spawn and every floor entry and saves the counter, so IDs are never reused within a save.
        /// </summary>
        public int nextEncounterSequence = EncounterIds.FirstSequence;

        /// <summary>
        /// Quest/floor item rewards the inventory could not take yet (it was full). World &amp; Quests delivers them as soon
        /// as there is room, so a reward is never lost and never given twice. Missing in older files = empty.
        /// </summary>
        public List<ItemStackData> pendingRewards = new List<ItemStackData>();
    }

    [Serializable]
    public sealed class QuestSaveData
    {
        public string questId;
        public int stage;
        public int progress;
        public bool completed;
    }

    /// <summary>
    /// The active combat slots in order: an item ID (weapon) or a spell ID per slot, empty string = empty slot.
    /// An empty list means "not stored yet" (new game or an older save): defaults are used.
    /// </summary>
    [Serializable]
    public sealed class CombatSlotsSaveData
    {
        public List<string> slots = new List<string>();
    }

    [Serializable]
    public sealed class PlayerStateSaveData
    {
        public float health;
        public float mana;

        /// <summary>Safe spawn point used when no exact position is stored (or it is invalid).</summary>
        public string spawnPointId;

        public bool hasPosition;
        public Vector3 position;
        public float yaw;
    }
}

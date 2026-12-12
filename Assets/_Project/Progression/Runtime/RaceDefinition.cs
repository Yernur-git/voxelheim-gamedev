using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Progression
{
    /// <summary>
    /// A playable race (race.human, race.elf, race.orc). Immutable design data: base stats from the GDD
    /// and localization keys. Never written at runtime.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Progression/Race Definition", fileName = "race_")]
    public sealed class RaceDefinition : GameDefinition
    {
        [SerializeField, Tooltip("Localization key of the display name, e.g. race.human.name")]
        private string nameKey;

        [SerializeField, Tooltip("Localization key of the description, e.g. race.human.desc")]
        private string descriptionKey;

        [SerializeField, Tooltip("English fallback when the localization service is missing.")]
        private string defaultName;

        [SerializeField, Tooltip("Level 1 stats before faction modifiers (GDD race table).")]
        private StatBlock baseStats;

        [SerializeField, Range(-0.5f, 0.5f), Tooltip("Race damage bonus of physical attacks: 0.2 = +20 %, -0.2 = -20 %. " +
                                                     "Applied once by the damage formula; never scaled by level or faction.")]
        private float physicalDamageBonus;

        [SerializeField, Range(-0.5f, 0.5f), Tooltip("Race damage bonus of magic attacks (same rules).")]
        private float magicDamageBonus;

        public override string IdCategory => StableId.Race;
        public string NameKey => nameKey;
        public string DescriptionKey => descriptionKey;
        public string DefaultName => defaultName;
        public float PhysicalDamageBonus => physicalDamageBonus;
        public float MagicDamageBonus => magicDamageBonus;
        public CharacterStats BaseStats => baseStats.ToCharacterStats().WithDamageBonuses(physicalDamageBonus, magicDamageBonus);

        public RaceInfo ToRaceInfo()
        {
            return new RaceInfo(Id, nameKey, BaseStats);
        }

#if UNITY_EDITOR
        /// <summary>Editor-only setup used by the data builder (assets are never changed at runtime).</summary>
        public void EditorSetup(string newNameKey, string newDescriptionKey, string newDefaultName, StatBlock newBaseStats,
            float newPhysicalDamageBonus = 0f, float newMagicDamageBonus = 0f)
        {
            physicalDamageBonus = newPhysicalDamageBonus;
            magicDamageBonus = newMagicDamageBonus;
            nameKey = newNameKey;
            descriptionKey = newDescriptionKey;
            defaultName = newDefaultName;
            baseStats = newBaseStats;
        }
#endif
    }
}

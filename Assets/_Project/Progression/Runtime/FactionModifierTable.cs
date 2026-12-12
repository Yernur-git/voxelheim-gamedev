using UnityEngine;

namespace Voxelheim.Progression
{
    /// <summary>
    /// Data asset with the stat modifiers of each faction. The faction itself (choice, quests, names)
    /// belongs to World &amp; Quests; progression only maps the chosen faction ID to stat multipliers.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Progression/Faction Modifier Table", fileName = "FactionModifiers")]
    public sealed class FactionModifierTable : ScriptableObject
    {
        [SerializeField] private FactionModifier[] modifiers = FactionModifiers.DefaultEntries();

        public FactionModifiers CreateLookup()
        {
            return new FactionModifiers(modifiers);
        }

#if UNITY_EDITOR
        public void EditorSetup(FactionModifier[] entries)
        {
            modifiers = (FactionModifier[])entries.Clone();
        }
#endif
    }
}

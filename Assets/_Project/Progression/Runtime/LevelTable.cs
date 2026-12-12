using UnityEngine;

namespace Voxelheim.Progression
{
    /// <summary>Level data asset: XP thresholds (cap = thresholds + 1) and the stat gain per level.</summary>
    [CreateAssetMenu(menuName = "Voxelheim/Progression/Level Table", fileName = "LevelTable")]
    public sealed class LevelTable : ScriptableObject
    {
        [SerializeField, Tooltip("XP needed inside level 1, 2, ... to reach the next level. Cap = length + 1.")]
        private int[] xpToNextLevel = { 100, 150, 200, 250, 300, 350, 400, 450, 500 };

        [SerializeField, Tooltip("Added to the race base stats for every level above 1.")]
        private StatBlock gainPerLevel = new StatBlock(10f, 5f, 1f, 1f, 0f, 1f);

        public int MaxLevel => (xpToNextLevel?.Length ?? 0) + 1;

        public LevelCurve CreateCurve()
        {
            return new LevelCurve(xpToNextLevel, gainPerLevel);
        }

#if UNITY_EDITOR
        public void EditorSetup(int[] thresholds, StatBlock gain)
        {
            xpToNextLevel = (int[])thresholds.Clone();
            gainPerLevel = gain;
        }
#endif
    }
}

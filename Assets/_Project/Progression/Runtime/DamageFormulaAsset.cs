using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Progression
{
    /// <summary>
    /// Data asset that exposes <see cref="DamageFormula"/> as <see cref="IDamageFormula"/>, so any system can
    /// wire it with an <c>InterfaceRef&lt;IDamageFormula&gt;</c> field (Player &amp; Combat, Enemies).
    /// Balance lives in this one asset. The asset is read-only at runtime.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Progression/Damage Formula", fileName = "DamageFormula")]
    public sealed class DamageFormulaAsset : ScriptableObject, IDamageFormula
    {
        [SerializeField] private DamageFormulaSettings settings = DamageFormulaSettings.Default;

        private DamageFormula _formula;

        public DamageFormula Formula => _formula ??= new DamageFormula(settings);

        public float ComputeOutgoing(in CharacterStats attacker, float baseDamage, DamageType type)
        {
            return Formula.ComputeOutgoing(attacker, baseDamage, type);
        }

        public float Mitigate(float incomingDamage, DamageType type, in CharacterStats defender)
        {
            return Formula.Mitigate(incomingDamage, type, defender);
        }

        private void OnValidate()
        {
            _formula = null; // pick up inspector edits
        }

#if UNITY_EDITOR
        public void EditorSetup(DamageFormulaSettings newSettings)
        {
            settings = newSettings;
            _formula = null;
        }
#endif
    }
}

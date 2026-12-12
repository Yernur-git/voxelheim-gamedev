using System;
using UnityEditor;
using UnityEngine;
using Voxelheim.Combat;
using Object = UnityEngine.Object;

namespace Voxelheim.Player.EditorTools
{
    /// <summary>
    /// Stage 4: two active combat slots. Applied in place to the existing assets (nothing else is rebuilt):
    /// <list type="bullet">
    /// <item>PlayerHero.prefab gets <see cref="CombatSlots"/> (melee + caster wired; the inventory comes from the melee attacker);</item>
    /// <item>MobileControls.prefab loses AttackButton, FireballButton and HealButton (the HUD's two slot buttons replace them);</item>
    /// <item>Spell_Fireball / Spell_Heal get their slot icons.</item>
    /// </list>
    /// <see cref="PlayerContentBuilder"/> produces the same result when the player content is rebuilt.
    /// Batch: -executeMethod Voxelheim.Player.EditorTools.CombatSlotsSetup.Apply
    /// </summary>
    public static class CombatSlotsSetup
    {
        public const string FireballIconPath = "Assets/_Project/UI/Art/Sprites/ui_icon_spell_fireball.png";
        public const string HealIconPath = "Assets/_Project/UI/Art/Sprites/ui_icon_spell_heal.png";
        public static readonly string[] RemovedMobileButtons = { "AttackButton", "FireballButton", "HealButton" };

        [MenuItem("Voxelheim/Player/Stage 4/Combat slots (hero, mobile controls, spell icons)")]
        public static void Apply()
        {
            SetSpellIcon(PlayerContentBuilder.FireballSpellPath, FireballIconPath);
            SetSpellIcon(PlayerContentBuilder.HealSpellPath, HealIconPath);
            EditPrefab(PlayerContentBuilder.HeroPrefabPath, ConfigureHero);
            EditPrefab(PlayerContentBuilder.MobilePrefabPath, RemoveOldCombatButtons);
            AssetDatabase.SaveAssets();
            Debug.Log("PLAYER_REPORT COMBAT_SLOTS applied: hero CombatSlots, mobile buttons removed, spell icons set");
        }

        public static void ConfigureHero(GameObject root)
        {
            var slots = root.GetComponent<CombatSlots>();
            if (slots == null) slots = root.AddComponent<CombatSlots>();
            var so = new SerializedObject(slots);
            so.FindProperty("melee").objectReferenceValue = root.GetComponent<MeleeAttacker>();
            so.FindProperty("caster").objectReferenceValue = root.GetComponent<SpellCaster>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void RemoveOldCombatButtons(GameObject root)
        {
            foreach (var name in RemovedMobileButtons)
            {
                var button = PlayerContentBuilder.FindDeep(root.transform, name);
                if (button != null) Object.DestroyImmediate(button.gameObject);
            }

            PlayerIntegrationSetup.ConfigureMobileControls(root); // label list without the removed buttons
        }

        private static void SetSpellIcon(string spellPath, string iconPath)
        {
            var spell = AssetDatabase.LoadAssetAtPath<SpellDefinition>(spellPath) ?? throw new InvalidOperationException("Missing " + spellPath);
            AssetDatabase.ImportAsset(iconPath, ImportAssetOptions.ForceUpdate);
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath) ?? throw new InvalidOperationException("Missing sprite " + iconPath);
            var so = new SerializedObject(spell);
            so.FindProperty("icon").objectReferenceValue = icon;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(spell);
        }

        private static void EditPrefab(string path, Action<GameObject> edit)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path, out var saved);
                if (!saved) throw new InvalidOperationException("Could not save " + path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}

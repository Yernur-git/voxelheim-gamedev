using System.IO;
using UnityEditor;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Progression.EditorTools
{
    /// <summary>
    /// Creates or updates the progression data assets (races, level table, faction modifiers, damage
    /// formula) from the GDD numbers. Re-running keeps asset GUIDs.
    /// Batch: called by Voxelheim.Enemies.EditorTools.EnemiesStageBuilder.BuildAll.
    /// </summary>
    public static class ProgressionDataBuilder
    {
        public const string DataFolder = "Assets/_Project/Progression/Data";
        public const string RacesFolder = DataFolder + "/Races";
        public const string LevelTablePath = DataFolder + "/LevelTable.asset";
        public const string FactionModifiersPath = DataFolder + "/FactionModifiers.asset";
        public const string DamageFormulaPath = DataFolder + "/DamageFormula.asset";

        /// <summary>
        /// Race table (Docs/STORY_AND_CONTENT.md, "Races"): HP, MP, speed and defense from the GDD; physical and magic
        /// power are equal for every race, and the race difference in damage is only the bonus (elf magic +20 % /
        /// physical -20 %, orc physical +20 % / magic -20 %), so it is never counted twice.
        /// </summary>
        public static readonly (string id, string name, StatBlock stats, float physicalBonus, float magicBonus)[] GddRaces =
        {
            ("race.human", "Human", new StatBlock(100f, 100f, 15f, 15f, 1.00f, 10f), 0f, 0f),
            ("race.elf", "Elf", new StatBlock(80f, 150f, 15f, 15f, 1.20f, 5f), -0.2f, 0.2f),
            ("race.orc", "Orc", new StatBlock(130f, 60f, 15f, 15f, 0.85f, 15f), 0.2f, -0.2f),
        };

        /// <summary>XP inside level 1..9 to reach the next level (cap 10, 2700 XP in total).</summary>
        public static readonly int[] XpThresholds = { 100, 150, 200, 250, 300, 350, 400, 450, 500 };

        /// <summary>Per level above 1: +10 HP, +5 MP, +1 physical, +1 magic, +1 defense, speed unchanged.</summary>
        public static readonly StatBlock GainPerLevel = new StatBlock(10f, 5f, 1f, 1f, 0f, 1f);

        [MenuItem("Voxelheim/Enemies & Progression/Build Progression Data")]
        public static void BuildAll()
        {
            EnsureFolder(RacesFolder);
            foreach (var (id, displayName, stats, physicalBonus, magicBonus) in GddRaces)
            {
                var file = id.Substring(id.IndexOf('.') + 1);
                var race = LoadOrCreate<RaceDefinition>($"{RacesFolder}/race_{file}.asset");
                SetDefinitionId(race, id);
                race.EditorSetup(id + ".name", id + ".desc", displayName, stats, physicalBonus, magicBonus);
                EditorUtility.SetDirty(race);
            }

            var table = LoadOrCreate<LevelTable>(LevelTablePath);
            table.EditorSetup(XpThresholds, GainPerLevel);
            EditorUtility.SetDirty(table);

            var factions = LoadOrCreate<FactionModifierTable>(FactionModifiersPath);
            factions.EditorSetup(FactionModifiers.DefaultEntries());
            EditorUtility.SetDirty(factions);

            var formula = LoadOrCreate<DamageFormulaAsset>(DamageFormulaPath);
            formula.EditorSetup(DamageFormulaSettings.Default);
            EditorUtility.SetDirty(formula);

            AssetDatabase.SaveAssets();
            Debug.Log($"PROGRESSION_REPORT data races={GddRaces.Length} cap={table.MaxLevel} " +
                      $"totalXpToCap={table.CreateCurve().TotalXpForLevel(table.MaxLevel)}");
        }

        public static RaceDefinition[] LoadRaces()
        {
            var result = new RaceDefinition[GddRaces.Length];
            for (var i = 0; i < GddRaces.Length; i++)
            {
                var file = GddRaces[i].id.Substring(GddRaces[i].id.IndexOf('.') + 1);
                result[i] = AssetDatabase.LoadAssetAtPath<RaceDefinition>($"{RacesFolder}/race_{file}.asset");
            }

            return result;
        }

        /// <summary>Writes the private serialized <c>id</c> of a <see cref="GameDefinition"/>.</summary>
        public static void SetDefinitionId(GameDefinition definition, string id)
        {
            var so = new SerializedObject(definition);
            so.FindProperty("id").stringValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        public static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}

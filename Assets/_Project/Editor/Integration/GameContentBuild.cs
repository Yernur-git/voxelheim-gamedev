using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Voxelheim.Integration.EditorTools
{
    /// <summary>
    /// Lead tool (stage 4, game content): runs every owner's content builder in dependency order, then rebuilds Game.unity.
    /// <list type="number">
    /// <item>Progression: race data (equal powers, ±20 % damage bonuses).</item>
    /// <item>Enemies: goblin shaman, goblin warchief, ruins guardian (definitions, prefab variants, FX).</item>
    /// <item>Art direction: race looks of the AD hero and the reward weapon visuals; Player's weapon library.</item>
    /// <item>UI: dialogue and victory screens, minimap, boss bar, reward weapon items (migration of GameUI.prefab).</item>
    /// <item>World: materials, models, quests, Ruins_Floor1..3, Overworld_Village, minimap picture, screenshots.</item>
    /// <item>Menu: the main menu camp scene MenuCamp.unity (World/MenuCamp).</item>
    /// <item><see cref="GameSceneBuilder.Build"/>.</item>
    /// </list>
    /// Builders live in editor assemblies this one does not reference, so they are called by name (each must exist).
    /// Batch: <c>-executeMethod Voxelheim.Integration.EditorTools.GameContentBuild.BuildAllBatch</c> (exit code 1 on failure).
    /// </summary>
    public static class GameContentBuild
    {
        public static readonly string[] Steps =
        {
            "Voxelheim.Progression.EditorTools.ProgressionDataBuilder.BuildAll",
            "Voxelheim.Enemies.EditorTools.EnemyContentBuilder.BuildAll",
            "Voxelheim.ArtDirection.EditorTools.ArtPlayableBuilder.BuildRaceLooksAndWeapons",
            "Voxelheim.Player.EditorTools.PlayerContentBuilder.UpdateWeaponLibrary",
            // final polish (player): attack combo / staff cast clips, staff bolt timing, hit / dust FX on PlayerHero_AD
            "Voxelheim.ArtDirection.EditorTools.AnimationPolishBuilder.ApplyFinalPolish",
            // final polish (player): pixel mobile controls (floating stick, attack / magic / jump / roll / use), in place
            "Voxelheim.Player.EditorTools.MobileControlsStyle.ApplyToPrefab",
            "Voxelheim.UI.EditorTools.UIPolishBuild.BuildAll", // UI polish: regenerates UI sprites, items, GameUI.prefab, UITest.unity and the Low/Medium/High quality tiers
            "Voxelheim.World.EditorTools.WorldBuild.BuildAll",
            // Services (audio): music/ambience/SFX import settings + MusicLibrary and SoundCueLibrary assets (before Game.unity).
            "Voxelheim.Audio.EditorTools.AudioContentBuilder.BuildAll",
            // Menu: the main menu camp (materials, AC_HeroMenu, MenuCamp.unity + Build Settings entry).
            "Voxelheim.MenuCamp.EditorTools.MenuCampBuilder.BuildAll",
        };

        [MenuItem("Voxelheim/Integration/Build Game Content (all builders + Game scene)")]
        public static void BuildAll()
        {
            foreach (var step in Steps)
            {
                Debug.Log("GAME_CONTENT step " + step);
                Invoke(step);
                AssetDatabase.SaveAssets();
            }

            Debug.Log("GAME_CONTENT step GameSceneBuilder.Build");
            GameSceneBuilder.Build();
            Debug.Log("GAME_CONTENT_DONE");
        }

        public static void BuildAllBatch()
        {
            try
            {
                BuildAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("GAME_CONTENT_FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Only World's content and Game.unity (after a World change). Batch, exit code 1 on failure.</summary>
        public static void BuildWorldAndGameSceneBatch()
        {
            try
            {
                Invoke("Voxelheim.World.EditorTools.WorldBuild.BuildAll");
                AssetDatabase.SaveAssets();
                GameSceneBuilder.Build();
                Debug.Log("GAME_CONTENT_DONE");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("GAME_CONTENT_FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        private static void Invoke(string fullMethod)
        {
            var dot = fullMethod.LastIndexOf('.');
            var typeName = fullMethod.Substring(0, dot);
            var methodName = fullMethod.Substring(dot + 1);
            // Editor assembly of an owner = its runtime namespace root + ".Editor" (asmdef names, e.g. Voxelheim.World.Editor).
            var parts = typeName.Split('.');
            var assembly = parts[0] + "." + parts[1] + ".Editor";
            var type = Type.GetType(typeName + ", " + assembly)
                       ?? throw new InvalidOperationException($"builder type not found: {typeName} in {assembly}");
            var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null)
                         ?? throw new InvalidOperationException("builder method not found: " + fullMethod);
            try
            {
                method.Invoke(null, null);
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                throw new InvalidOperationException(fullMethod + " failed: " + e.InnerException.Message, e.InnerException);
            }
        }
    }
}

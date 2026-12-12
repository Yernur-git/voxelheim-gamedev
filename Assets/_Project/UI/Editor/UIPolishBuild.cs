using System;
using UnityEditor;
using UnityEngine;

namespace Voxelheim.UI.EditorTools
{
    /// <summary>
    /// Final polish: regenerates the whole UI from code — the design-system sprites and icons
    /// (<see cref="UIArtGenerator"/>), the Low / Medium / High quality tiers (<see cref="GraphicsTiersBuilder"/>), the item assets, GameUI.prefab and UITest.unity (<see cref="UITestSceneBuilder.BuildScene"/>).
    /// Only the GameUIController root is referenced from the game scene, so the prefab is rebuilt from scratch every run.
    /// Step of <c>GameContentBuild</c>. Batch: -executeMethod Voxelheim.UI.EditorTools.UIPolishBuild.BuildAllBatch
    /// </summary>
    public static class UIPolishBuild
    {
        [MenuItem("Voxelheim/UI/Polish/Rebuild the whole UI (sprites, items, GameUI.prefab, UITest.unity)")]
        public static void BuildAll()
        {
            GraphicsTiersBuilder.Apply(); // Low / Medium / High quality levels (idempotent)
            UITestSceneBuilder.BuildScene();
            Debug.Log("[UI polish] BUILD_DONE");
        }

        public static void BuildAllBatch() => Batch(BuildAll);

        /// <summary>Rebuild, then the review screenshots (Logs/polish).</summary>
        public static void BuildAndCaptureBatch() => Batch(() =>
        {
            BuildAll();
            UIScreenshots.CaptureAll();
        });

        public static void CaptureBatch() => Batch(UIScreenshots.CaptureAll);

        /// <summary>Only the sprites (and Logs/polish/ui_sprite_sheet.png).</summary>
        public static void GenerateArtBatch() => Batch(() => UIArtGenerator.GenerateAll());

        private static void Batch(Action action)
        {
            try
            {
                action();
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[UI polish] FAILED " + e);
                EditorApplication.Exit(1);
            }
        }
    }
}

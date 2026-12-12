using System;
using UnityEditor;

namespace Voxelheim.Player.EditorTools
{
    /// <summary>
    /// Import settings for Player models (only files under Assets/_Project/Player/Art/Models/):
    /// scale 1, materials from the FBX material description, hero as Generic rig with named clips
    /// (Idle/Run looping), weapons as static meshes.
    /// </summary>
    public sealed class PlayerModelPostprocessor : AssetPostprocessor
    {
        public const string ModelsFolder = "Assets/_Project/Player/Art/Models/";

        public static readonly string[] HeroClips = { "Idle", "Run", "Jump", "Attack", "Dodge", "Cast", "Hit", "Death" };
        public static readonly string[] LoopingClips = { "Idle", "Run" };

        public override uint GetVersion() => 3;

        private static bool IsPlayerModel(string path) =>
            path.StartsWith(ModelsFolder, StringComparison.Ordinal) && path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        private static bool IsWeapon(string path) => path.IndexOf("/Weapons/", StringComparison.Ordinal) >= 0;

        private void OnPreprocessModel()
        {
            if (!IsPlayerModel(assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importBlendShapes = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

            if (IsWeapon(assetPath))
            {
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
            }
            else
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.optimizeGameObjects = false; // bones stay visible: Hand.R hosts the weapon socket
                importer.importAnimation = true;
                importer.animationCompression = ModelImporterAnimationCompression.Off;
                importer.resampleCurves = true;
            }
        }

        private void OnPreprocessAnimation()
        {
            if (!IsPlayerModel(assetPath) || IsWeapon(assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            var clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            foreach (var clip in clips)
            {
                var shortName = ShortName(clip.takeName);
                clip.name = shortName;
                clip.loopTime = Array.IndexOf(LoopingClips, shortName) >= 0;
                clip.loopPose = false;
            }

            importer.clipAnimations = clips;
        }

        /// <summary>"HeroRig|Attack" -> "Attack".</summary>
        public static string ShortName(string takeName)
        {
            if (string.IsNullOrEmpty(takeName)) return takeName;
            var i = takeName.LastIndexOf('|');
            return i >= 0 ? takeName.Substring(i + 1) : takeName;
        }
    }
}

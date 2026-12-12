using System;
using UnityEditor;

namespace Voxelheim.ArtDirection.EditorTools
{
    /// <summary>
    /// Art Direction v2: import settings for the rigged samples in ArtDirection/Models/Rigged/ (AD_HeroRig,
    /// AD_GoblinRig). Same contract as the game's PlayerModelPostprocessor / EnemyModelPostprocessor:
    /// Generic rig built from the model, bones kept as transforms (weapon socket on Hand.R), clips renamed
    /// "Rig|Attack" -> "Attack", locomotion clips looping. Only this folder is touched.
    /// Race mesh sources (AD_HeroRace_*.fbx, Tools/Blender/artdir_hero_races.py) hold the hero rig at rest and no
    /// clips: only their meshes are used (HeroAppearance race looks), so they import without animation or avatar.
    /// </summary>
    public sealed class ArtDirectionRigPostprocessor : AssetPostprocessor
    {
        public const string RiggedFolder = "Assets/_Project/ArtDirection/Models/Rigged/";
        public const string RaceMeshPrefix = RiggedFolder + "AD_HeroRace_";
        private static readonly string[] LoopingClips = { "Idle", "Run", "Walk", "Sprint", "Air_Rise", "Air_Apex", "Air_Fall" };

        public override uint GetVersion() => 1;

        private bool IsRigged => assetPath.StartsWith(RiggedFolder, StringComparison.Ordinal)
                                 && assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        private bool IsRaceMeshes => IsRigged && assetPath.StartsWith(RaceMeshPrefix, StringComparison.Ordinal);

        private void OnPreprocessModel()
        {
            if (!IsRigged) return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.preserveHierarchy = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.motionNodeName = string.Empty;
            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.resampleCurves = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            if (IsRaceMeshes)
            {
                importer.animationType = ModelImporterAnimationType.None;
                importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                importer.importAnimation = false;
            }
        }

        private void OnPreprocessAnimation()
        {
            if (!IsRigged || IsRaceMeshes) return;
            var importer = (ModelImporter)assetImporter;
            var clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            foreach (var clip in clips)
            {
                var name = clip.takeName ?? clip.name;
                var bar = name.LastIndexOf('|');
                if (bar >= 0) name = name.Substring(bar + 1);
                clip.name = name;
                clip.loopTime = Array.IndexOf(LoopingClips, name) >= 0;
                clip.loopPose = false;
                clip.lockRootRotation = false;
                clip.lockRootHeightY = false;
                clip.lockRootPositionXZ = false;
            }

            importer.clipAnimations = clips;
        }
    }
}

using System;
using System.Linq;
using UnityEditor;

namespace Voxelheim.Enemies.EditorTools
{
    /// <summary>
    /// Import settings for enemy FBX files (only under Assets/_Project/Enemies/Art/Models/): scale 1, preserved
    /// hierarchy (identity root, then "Rig"), Generic rig built from the model, no root motion node, materials from the FBX material description,
    /// clips renamed from "Rig|Idle" to "Idle"; Idle and Walk loop.
    /// </summary>
    public sealed class EnemyModelPostprocessor : AssetPostprocessor
    {
        public const string ModelsFolder = "Assets/_Project/Enemies/Art/Models/";
        private static readonly string[] LoopingClips = { "Idle", "Walk" };

        public override uint GetVersion() => 4;

        private bool IsEnemyModel => assetPath.StartsWith(ModelsFolder, StringComparison.Ordinal)
                                     && assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        private void OnPreprocessModel()
        {
            if (!IsEnemyModel) return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.preserveHierarchy = true; // keep a clean identity root above the "Rig" node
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
            importer.animationCompression = ModelImporterAnimationCompression.Optimal;
        }

        private void OnPreprocessAnimation()
        {
            if (!IsEnemyModel) return;
            var importer = (ModelImporter)assetImporter;
            var clips = importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                var name = clip.name;
                var bar = name.LastIndexOf('|');
                if (bar >= 0) name = name.Substring(bar + 1);
                clip.name = name;
                clip.loopTime = LoopingClips.Contains(name);
                clip.loopPose = false;
                clip.lockRootRotation = false;
                clip.lockRootHeightY = false;
                clip.lockRootPositionXZ = false;
            }

            importer.clipAnimations = clips;
        }
    }
}

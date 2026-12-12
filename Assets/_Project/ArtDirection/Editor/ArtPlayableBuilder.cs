using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Voxelheim.Combat;
using Voxelheim.Enemies;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Enemies.Testing;
using Voxelheim.Player;
using Voxelheim.Player.EditorTools;
using Voxelheim.Player.Testing;
using Voxelheim.Progression;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.EditorTools
{
    /// <summary>
    /// Art Direction v2: a separate playable scene (ArtPlayable) with the new visuals on top of the EXISTING
    /// gameplay: the PlayerHero prefab (movement, combat, spells, animator), the goblin raider prefab and
    /// EnemyDefinition data, EncounterManager pooling and the NavMesh AI. Nothing outside
    /// Assets/_Project/ArtDirection is written: the game's prefabs, controllers and Game.unity stay as they are.
    ///
    /// How the new art plugs in without touching game assets:
    ///  - AD_HeroRig / AD_GoblinRig use the game's bone names and clip key tables (Tools/Blender/artdir_rig.py);
    ///  - AnimatorOverrideControllers of PlayerHero.controller / AC_enemy_goblin_raider.controller swap only the clips;
    ///  - prefab VARIANTS of PlayerHero / enemy_goblin_raider hide the old "Model" child and add "ModelAD";
    ///  - a clone of the goblin EnemyDefinition (same id and stats) points at the AD prefab variant;
    ///  - an AD WeaponVisualLibrary maps the same item ids to the AD weapon models.
    /// Batch: -executeMethod Voxelheim.ArtDirection.EditorTools.ArtPlayableBuilder.BuildAll
    /// </summary>
    public static class ArtPlayableBuilder
    {
        private const string Root = "Assets/_Project/ArtDirection";
        private const string Models = Root + "/Models";
        private const string Rigged = Models + "/Rigged";
        private const string WeaponsDir = Models + "/Weapons";
        private const string MaterialsDir = Root + "/Materials";
        private const string AnimationDir = Root + "/Animation";
        private const string PrefabsDir = Root + "/Prefabs";
        private const string DataDir = Root + "/Data";
        private const string SettingsDir = Root + "/Settings";
        public const string ScenePath = Root + "/Scenes/ArtPlayable.unity";
        private const string NavMeshPath = Root + "/Scenes/ArtPlayable_NavMesh.asset";
        public const string ReviewDir = "Art/Review/ArtDirection_v2";
        public const string WorldFbx = Models + "/AD_World2.fbx";

        public const string HeroVariantPath = PrefabsDir + "/PlayerHero_AD.prefab";
        public const string GoblinVariantPath = PrefabsDir + "/enemy_goblin_raider_AD.prefab";
        public const string GoblinDefinitionPath = DataDir + "/enemy_goblin_raider_AD.asset";
        public const string WeaponLibraryPath = DataDir + "/AD_WeaponVisualLibrary.asset";
        public const string RuneStaffMaterialPath = DataDir + "/M_AD_Weapon_RuneStaff.mat";

        /// <summary>Race looks of the AD hero: per-part meshes (same part names and bones as AD_HeroAnim) and the
        /// uniform scale of ModelAD. The human look is AD_HeroAnim's own meshes. Source: Tools/Blender/artdir_hero_races.py.</summary>
        public static readonly (string race, string fbx, float scale)[] RaceLookSources =
        {
            (HeroAppearance.Elf, Rigged + "/AD_HeroRace_Elf.fbx", 1.03f),
            (HeroAppearance.Orc, Rigged + "/AD_HeroRace_Orc.fbx", 1.06f),
        };

        private const string GameHeroPrefab = "Assets/_Project/Player/Prefabs/PlayerHero.prefab";
        private const string GameHeroController = "Assets/_Project/Player/Art/Animation/PlayerHero.controller";
        private const string GameGoblinPrefab = "Assets/_Project/Enemies/Prefabs/enemy_goblin_raider.prefab";
        private const string GameGoblinController = "Assets/_Project/Enemies/Art/Animators/AC_enemy_goblin_raider.controller";
        private const string GameGoblinDefinition = "Assets/_Project/Enemies/Data/enemy_goblin_raider.asset";
        private const string DamageFormulaPath = "Assets/_Project/Progression/Data/DamageFormula.asset";

        // Camera for the playable scene (instance overrides; the PlayerCamera prefab keeps 4.6 / 1.45 / 16).
        public const float CameraDistance = 6.3f;
        public const float CameraPivotHeight = 1.85f;
        public const float CameraStartPitch = 22f;

        private static void Log(string message) => Debug.Log("ARTDIR2 " + message);

        // Blender (x, y, z), Z up, front -Y  ->  Unity (-x, z, -y), Y up, front +Z.
        public static Vector3 B2U(float x, float y, float z) => new Vector3(-x, z, -y);

        [Serializable]
        private sealed class Points
        {
            public float[] hero_spawn;
            public float[] hero_yaw_target;
            public float[][] goblin_spawns;
            public float[] camp;
            public float bounds;
        }

        [MenuItem("Voxelheim/Art Direction/Build ArtPlayable (v2)")]
        public static void BuildAll()
        {
            foreach (var dir in new[] { AnimationDir, PrefabsDir, DataDir, SettingsDir, Root + "/Scenes" }) Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();

            var voxel = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_AD_Voxel.mat");
            var water = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_AD_Water.mat");
            var sky = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_AD_Sky.mat");
            if (voxel == null || water == null || sky == null) throw new InvalidOperationException("Run the v1 ArtPreviewBuilder first (M_AD_* materials)");

            ConfigureStatic(WorldFbx, voxel, water);
            foreach (var w in new[] { "AD_Sword", "AD_Axe", "AD_Staff" }) ConfigureStatic($"{WeaponsDir}/{w}.fbx", voxel, water);
            ConfigureRigged($"{Rigged}/AD_HeroRig.fbx", voxel);
            ConfigureRigged($"{Rigged}/AD_GoblinRig.fbx", voxel);
            // Animation & Combat Polish: extended rigs with the new clips, own controllers, combat feel
            ConfigureRigged(AnimationPolishBuilder.HeroFbx, voxel);
            ConfigureRigged(AnimationPolishBuilder.GoblinFbx, voxel);
            foreach (var look in RaceLookSources) ConfigureRigged(look.fbx, voxel);
            var heroController = AnimationPolishBuilder.BuildHeroController();
            var goblinController = AnimationPolishBuilder.BuildGoblinController();
            var timing = AnimationPolishBuilder.BuildTimingTable();
            var fx = AnimationPolishBuilder.BuildFx();

            var library = BuildWeaponLibrary();
            BuildHeroVariant(heroController, library, fx, timing);
            var goblinPrefab = BuildGoblinVariant(goblinController);
            var definition = BuildGoblinDefinition(goblinPrefab);
            BuildScene(definition, sky);
            AssetDatabase.SaveAssets();
            Log("BUILD_DONE");
        }

        /// <summary>
        /// Race looks and weapon variants only, without rebuilding the scene: imports the race meshes, rewrites
        /// AD_WeaponVisualLibrary and fills HeroAppearance's race looks on PlayerHero_AD.prefab. Idempotent.
        /// Batch: -executeMethod Voxelheim.ArtDirection.EditorTools.ArtPlayableBuilder.BuildRaceLooksAndWeapons
        /// </summary>
        [MenuItem("Voxelheim/Art Direction/Update Hero Race Looks + Weapon Variants")]
        public static void BuildRaceLooksAndWeapons()
        {
            var voxel = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_AD_Voxel.mat");
            if (voxel == null) throw new InvalidOperationException("Run the v1 ArtPreviewBuilder first (M_AD_* materials)");
            foreach (var look in RaceLookSources) ConfigureRigged(look.fbx, voxel);
            BuildWeaponLibrary();
            AnimationPolishBuilder.BuildTimingTable(); // hit windows of the item variants

            var contents = PrefabUtility.LoadPrefabContents(HeroVariantPath);
            try
            {
                var model = contents.transform.Find("ModelPivot/ModelAD") ?? throw new InvalidOperationException(HeroVariantPath + " has no ModelPivot/ModelAD");
                FillRaceLooks(contents.GetComponent<HeroAppearance>(), model.gameObject);
                AddVariantFeel(contents.GetComponent<Voxelheim.ArtDirection.Polish.CombatFeel>());
                PrefabUtility.SaveAsPrefabAsset(contents, HeroVariantPath, out var ok);
                if (!ok) throw new InvalidOperationException("Could not save " + HeroVariantPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }

            AssetDatabase.SaveAssets();
            Log("RACE_LOOKS_DONE");
        }

        public static void BuildAllAndCapture()
        {
            BuildAll();
            ArtPlayableCapture.CaptureEditorShots();
        }

        // ------------------------------------------------------------------ import

        private static ModelImporter Importer(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) throw new InvalidOperationException("Missing model " + path);
            return importer;
        }

        internal static void ConfigureStatic(string path, Material voxel, Material water)
        {
            var importer = Importer(path);
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "AD_Voxel"), voxel);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "AD_Water"), water);
            importer.SaveAndReimport();
        }

        private static void ConfigureRigged(string path, Material voxel)
        {
            var importer = Importer(path);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "AD_Voxel"), voxel);
            importer.SaveAndReimport();
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
            Log($"RIG {path} clips={string.Join(",", clips.Select(c => $"{c.name}:{c.length:F2}s{(c.isLooping ? "(loop)" : "")}"))}");
        }

        // ------------------------------------------------------------------ animation

        /// <summary>Override controller of the game's controller: same states, parameters and transitions, AD clips.</summary>
        private static AnimatorOverrideController BuildOverride(string baseControllerPath, string fbx, string path)
        {
            var baseController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(baseControllerPath);
            if (baseController == null) throw new InvalidOperationException("Missing " + baseControllerPath);
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToDictionary(c => c.name, c => c);

            var aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
            if (aoc == null)
            {
                aoc = new AnimatorOverrideController(baseController);
                AssetDatabase.CreateAsset(aoc, path);
            }

            aoc.runtimeAnimatorController = baseController;
            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>(aoc.overridesCount);
            aoc.GetOverrides(pairs);
            var mapped = new List<string>();
            for (var i = 0; i < pairs.Count; i++)
            {
                var original = pairs[i].Key;
                if (!clips.TryGetValue(original.name, out var replacement)) throw new InvalidOperationException($"{fbx} has no clip '{original.name}' for {baseControllerPath}");
                pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(original, replacement);
                mapped.Add($"{original.name}({original.length:F2}s->{replacement.length:F2}s)");
            }

            aoc.ApplyOverrides(pairs);
            EditorUtility.SetDirty(aoc);
            Log($"OVERRIDE {path} base={baseControllerPath} {string.Join(" ", mapped)}");
            return aoc;
        }

        // ------------------------------------------------------------------ data

        private static WeaponVisualLibrary BuildWeaponLibrary()
        {
            var library = AssetDatabase.LoadAssetAtPath<WeaponVisualLibrary>(WeaponLibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<WeaponVisualLibrary>();
                AssetDatabase.CreateAsset(library, WeaponLibraryPath);
            }

            var so = new SerializedObject(library);
            var entries = so.FindProperty("entries");
            entries.ClearArray();
            // Same item ids and socket poses as the game's library (Player/Data/WeaponVisualLibrary.asset).
            var models = new Dictionary<string, (GameObject model, Vector3 euler)>();
            foreach (var (id, file, euler) in new[]
                     {
                         (CombatIds.Sword, "AD_Sword", Vector3.zero),
                         (CombatIds.Axe, "AD_Axe", Vector3.zero),
                         (CombatIds.Staff, "AD_Staff", new Vector3(0f, 0f, -90f)),
                     })
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{WeaponsDir}/{file}.fbx");
                if (model == null) throw new InvalidOperationException("Missing weapon " + file);
                models[id] = (model, euler);
                PlayerContentBuilder.WriteWeaponEntry(entries, id, model, euler, string.Empty, 1f, null);
            }

            // Item variants (knight sword, hunter axe, rune staff) reuse the base model, a little bigger or tinted.
            foreach (var v in PlayerContentBuilder.WeaponVariants)
            {
                var (model, euler) = models[v.BaseId];
                var material = v.Tinted ? TintedVoxelMaterial(RuneStaffMaterialPath, v.Tint) : null;
                PlayerContentBuilder.WriteWeaponEntry(entries, v.ItemId, model, euler, v.BaseId, v.Scale, material);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(library);
            return library;
        }

        /// <summary>Item variants get the trail, hitstop and sounds of their base weapon (what BuildFx writes on a full build).</summary>
        private static void AddVariantFeel(Voxelheim.ArtDirection.Polish.CombatFeel feel)
        {
            if (feel == null) throw new InvalidOperationException("Hero has no CombatFeel (run BuildAll first)");
            var so = new SerializedObject(feel);
            var list = so.FindProperty("weaponFeel") ?? throw new InvalidOperationException("CombatFeel.weaponFeel not found");
            int IndexOf(string id)
            {
                for (var i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("weaponId").stringValue == id) return i;
                return -1;
            }

            foreach (var v in PlayerContentBuilder.WeaponVariants)
            {
                var old = IndexOf(v.ItemId);
                if (old >= 0) list.DeleteArrayElementAtIndex(old);
                var b = IndexOf(v.BaseId);
                if (b < 0) throw new InvalidOperationException("CombatFeel has no entry for " + v.BaseId);
                list.InsertArrayElementAtIndex(b); // duplicates the base entry at b + 1
                list.MoveArrayElement(b + 1, list.arraySize - 1);
                list.GetArrayElementAtIndex(list.arraySize - 1).FindPropertyRelative("weaponId").stringValue = v.ItemId;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Copy of M_AD_Voxel with another _Tint (same shader and settings), refreshed on every build.</summary>
        private static Material TintedVoxelMaterial(string path, Color tint)
        {
            var voxel = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_AD_Voxel.mat");
            if (voxel == null) throw new InvalidOperationException("Missing M_AD_Voxel.mat");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(voxel) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = voxel.shader;
            material.CopyPropertiesFromMaterial(voxel);
            material.SetColor("_Tint", tint);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Fills HeroAppearance's race looks from the race FBX files: for every part (MeshFilter) of the hero model
        /// the mesh of the part with the same name. Fails when a race file misses a part or has an extra one.
        /// </summary>
        internal static void FillRaceLooks(HeroAppearance appearance, GameObject model)
        {
            if (appearance == null) throw new InvalidOperationException("Hero has no HeroAppearance");
            var partNames = model.GetComponentsInChildren<MeshFilter>(true).Select(f => f.gameObject.name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            if (partNames.Distinct().Count() != partNames.Length) throw new InvalidOperationException("Hero model has duplicate part names");
            var so = new SerializedObject(appearance);
            var looks = so.FindProperty("raceLooks") ?? throw new InvalidOperationException("HeroAppearance.raceLooks not found");
            looks.ClearArray();
            var report = new List<string>();
            foreach (var (race, fbx, scale) in RaceLookSources)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx) ?? throw new InvalidOperationException("Missing race model " + fbx + " (Tools/Blender/artdir_hero_races.py)");
                var meshes = asset.GetComponentsInChildren<MeshFilter>(true).ToDictionary(f => f.gameObject.name, f => f.sharedMesh);
                var missing = partNames.Where(n => !meshes.TryGetValue(n, out var m) || m == null).ToArray();
                var extra = meshes.Keys.Where(n => Array.IndexOf(partNames, n) < 0).ToArray();
                if (missing.Length > 0 || extra.Length > 0)
                {
                    throw new InvalidOperationException($"{fbx} does not match the hero parts: missing [{string.Join(",", missing)}] extra [{string.Join(",", extra)}]");
                }

                looks.InsertArrayElementAtIndex(looks.arraySize);
                var look = looks.GetArrayElementAtIndex(looks.arraySize - 1);
                look.FindPropertyRelative("raceId").stringValue = race;
                look.FindPropertyRelative("scale").floatValue = scale;
                var parts = look.FindPropertyRelative("parts");
                parts.ClearArray();
                foreach (var name in partNames)
                {
                    parts.InsertArrayElementAtIndex(parts.arraySize);
                    var part = parts.GetArrayElementAtIndex(parts.arraySize - 1);
                    part.FindPropertyRelative("part").stringValue = name;
                    part.FindPropertyRelative("mesh").objectReferenceValue = meshes[name];
                }

                report.Add($"{race} x{scale:F2} parts={partNames.Length} tris={meshes.Values.Sum(m => m.triangles.Length / 3)}");
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            Log($"RACE_LOOKS {string.Join("; ", report)}");
        }

        private static GameObject AddVisual(GameObject root, string fbx, RuntimeAnimatorController controller, AnimatorCullingMode culling)
        {
            var oldModel = root.transform.Find("Model");
            if (oldModel == null) throw new InvalidOperationException(root.name + " has no Model child");
            oldModel.gameObject.SetActive(false); // the game's model stays in the prefab, hidden in the variant

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
            model.name = "ModelAD";
            model.transform.localPosition = Vector3.zero; // keep the FBX root rotation (axis conversion, animated by the clips)
            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = culling;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }

            return model;
        }

        private static void Set(Object target, string property, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property);
            if (p == null) throw new InvalidOperationException($"{target.GetType().Name}.{property} not found");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetRef(Object target, string property, Object value) => Set(target, property + ".target", value);

        /// <summary>Fails the build if a root component still points into the hidden game model.</summary>
        private static void CheckNoReferencesInto(GameObject root, Transform hidden)
        {
            var bad = new List<string>();
            foreach (var c in root.GetComponents<Component>())
            {
                if (c == null || c is Transform) continue;
                var so = new SerializedObject(c);
                var it = so.GetIterator();
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null) continue;
                    var t = it.objectReferenceValue is Component comp ? comp.transform : (it.objectReferenceValue as GameObject)?.transform;
                    if (t != null && t.IsChildOf(hidden)) bad.Add($"{c.GetType().Name}.{it.propertyPath}");
                }
            }

            if (bad.Count > 0) throw new InvalidOperationException("Still wired to the hidden Model: " + string.Join(", ", bad));
        }

        private static void BuildHeroVariant(RuntimeAnimatorController controller, WeaponVisualLibrary library, AnimationPolishBuilder.FxAssets fx, MeleeTimingTable timing)
        {
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameHeroPrefab);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                var model = AddVisual(root, AnimationPolishBuilder.HeroFbx, controller, AnimatorCullingMode.AlwaysAnimate);
                var hand = PlayerContentBuilder.FindDeep(model.transform, "Hand.R");
                if (hand == null) throw new InvalidOperationException("Hand.R not found in AD_HeroAnim");
                var socket = new GameObject("WeaponSocket").transform;
                socket.SetParent(hand, false);
                // AD_HeroAnim.fbx stores a posed default frame, so the socket is set in the hand's own space:
                // every AD bone has the same rest axes (artdir_rig.py), which put the blade along the
                // hand's forward with the edge down - the same local pose the v2 rig produced (0, 90, 90).
                socket.localPosition = Vector3.zero;
                socket.localRotation = Quaternion.Euler(0f, 90f, 90f);

                Set(root.GetComponent<PlayerAnimationDriver>(), "animator", model.GetComponent<Animator>());
                Set(root.GetComponent<HeroAppearance>(), "modelRoot", model.transform);
                FillRaceLooks(root.GetComponent<HeroAppearance>(), model);
                Set(root.GetComponent<WeaponAttachment>(), "socket", socket);
                Set(root.GetComponent<WeaponAttachment>(), "library", library);
                AnimationPolishBuilder.WireHero(root, model, socket, fx, timing);
                CheckNoReferencesInto(root, root.transform.Find("Model"));

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, HeroVariantPath, out var ok);
                if (!ok) throw new InvalidOperationException("Could not save " + HeroVariantPath);
                var tris = model.GetComponentsInChildren<MeshFilter>().Sum(mf => mf.sharedMesh.triangles.Length / 3);
                Log($"PREFAB {HeroVariantPath} variantOf={GameHeroPrefab} isVariant={PrefabUtility.GetPrefabAssetType(prefab) == PrefabAssetType.Variant} " +
                    $"handR={hand.position:F3} socketLocal={socket.localPosition:F3}/{socket.localEulerAngles:F0} tris={tris} parts={model.GetComponentsInChildren<Renderer>().Length}");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildGoblinVariant(RuntimeAnimatorController controller)
        {
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameGoblinPrefab);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                var model = AddVisual(root, AnimationPolishBuilder.GoblinFbx, controller, AnimatorCullingMode.CullUpdateTransforms);
                Set(root.GetComponent<EnemyController>(), "animator", model.GetComponent<Animator>());
                AnimationPolishBuilder.WireGoblin(root, model);
                var eso = new SerializedObject(root.GetComponent<EnemyController>());
                eso.FindProperty("spreadAroundTarget").boolValue = true; // surround the hero instead of piling up
                eso.ApplyModifiedPropertiesWithoutUndo();
                CheckNoReferencesInto(root, root.transform.Find("Model"));
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, GoblinVariantPath, out var ok);
                if (!ok) throw new InvalidOperationException("Could not save " + GoblinVariantPath);
                var tris = model.GetComponentsInChildren<MeshFilter>().Sum(mf => mf.sharedMesh.triangles.Length / 3);
                Log($"PREFAB {GoblinVariantPath} variantOf={GameGoblinPrefab} isVariant={PrefabUtility.GetPrefabAssetType(prefab) == PrefabAssetType.Variant} tris={tris}");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Same id and stats as the game's goblin raider; only the prefab differs.</summary>
        private static EnemyDefinition BuildGoblinDefinition(GameObject prefab)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(GoblinDefinitionPath) == null && !AssetDatabase.CopyAsset(GameGoblinDefinition, GoblinDefinitionPath))
            {
                throw new InvalidOperationException("Could not copy " + GameGoblinDefinition);
            }

            var def = AssetDatabase.LoadAssetAtPath<EnemyDefinition>(GoblinDefinitionPath);
            var src = new SerializedObject(AssetDatabase.LoadAssetAtPath<EnemyDefinition>(GameGoblinDefinition));
            var dst = new SerializedObject(def);
            var it = src.GetIterator();
            it.Next(true);
            while (it.Next(false))
            {
                if (it.propertyPath == "m_Script" || it.propertyPath == "m_Name") continue;
                dst.CopyFromSerializedProperty(it);
            }

            dst.FindProperty("prefab").objectReferenceValue = prefab;
            dst.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
            Log($"DEFINITION {GoblinDefinitionPath} id={def.Id} prefab={AssetDatabase.GetAssetPath(def.Prefab)}");
            return def;
        }

        // ------------------------------------------------------------------ scene

        private static Points LoadPoints()
        {
            var json = File.ReadAllText(Path.ChangeExtension(WorldFbx, null) + ".points.json");
            // JsonUtility cannot read jagged arrays: parse goblin_spawns by hand.
            var p = JsonUtility.FromJson<Points>(json);
            var start = json.IndexOf("\"goblin_spawns\"", StringComparison.Ordinal);
            var open = json.IndexOf('[', start);
            var depth = 0;
            var end = open;
            for (; end < json.Length; end++)
            {
                if (json[end] == '[') depth++;
                else if (json[end] == ']' && --depth == 0) break;
            }

            var inner = json.Substring(open + 1, end - open - 1);
            p.goblin_spawns = inner.Split(new[] { "]," }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Replace("[", "").Replace("]", "").Split(',').Select(v => float.Parse(v.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray())
                .ToArray();
            return p;
        }

        internal static VolumeProfile EnsurePostProfile()
        {
            var path = $"{SettingsDir}/AD_PostProfile_v2.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null)
            {
                foreach (var c in profile.components.ToArray()) Object.DestroyImmediate(c, true);
                profile.components.Clear();
            }
            else
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            T Add<T>() where T : VolumeComponent
            {
                var c = profile.Add<T>(true);
                c.name = typeof(T).Name;
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, profile);
                return c;
            }

            Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            var bloom = Add<Bloom>();
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.25f);
            bloom.scatter.Override(0.6f);
            var colour = Add<ColorAdjustments>();
            colour.postExposure.Override(0.12f);
            colour.contrast.Override(10f);
            colour.saturation.Override(4f); // natural palette: no extra push towards acid green
            var smh = Add<ShadowsMidtonesHighlights>();
            smh.shadows.Override(new Vector4(0.93f, 0.97f, 1.1f, 0f));
            smh.highlights.Override(new Vector4(1.05f, 1.01f, 0.94f, 0f));
            var vignette = Add<Vignette>();
            vignette.intensity.Override(0.16f);
            vignette.smoothness.Override(0.45f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static void BuildScene(EnemyDefinition goblinDefinition, Material sky)
        {
            var points = LoadPoints();
            var profile = EnsurePostProfile();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // --- light, ambient, sky, haze, post -----------------------------------------------------------
            var env = new GameObject("ArtPreviewEnvironment").AddComponent<ArtPreviewEnvironment>();
            env.Configure(new Color(0.58f, 0.72f, 0.92f), new Color(0.80f, 0.78f, 0.72f), new Color(0.42f, 0.48f, 0.36f), 0.6f);
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.94f, 0.84f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.25f;
            sunGo.transform.rotation = Quaternion.Euler(46f, 118f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.72f, 0.92f) * 0.6f;
            RenderSettings.ambientEquatorColor = new Color(0.80f, 0.78f, 0.72f) * 0.6f;
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.48f, 0.36f) * 0.6f;
            // Atmospheric haze: exponential fog. ~2% on the hero, ~20% on the rim hills, ~70% on the mountains.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0042f;
            RenderSettings.fogColor = new Color(0.72f, 0.83f, 0.93f);
            var volume = new GameObject("PostVolume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            // --- world: static, colliders, LODs, NavMesh ---------------------------------------------------
            var environment = new GameObject("Environment");
            var world = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(WorldFbx));
            world.name = "AD_World2";
            world.transform.SetParent(environment.transform, false);
            var lodGroups = SetupWorld(world);
            var colliders = new GameObject("WorldColliders").transform;
            colliders.SetParent(environment.transform, false);
            AddTreeColliders(world, colliders);
            var b = points.bounds;
            foreach (var (name, centre, size) in new[]
                     {
                         ("Bound_N", new Vector3(0f, 8f, b + 0.5f), new Vector3(2 * b + 2, 20f, 1f)),
                         ("Bound_S", new Vector3(0f, 8f, -b - 0.5f), new Vector3(2 * b + 2, 20f, 1f)),
                         ("Bound_E", new Vector3(b + 0.5f, 8f, 0f), new Vector3(1f, 20f, 2 * b + 2)),
                         ("Bound_W", new Vector3(-b - 0.5f, 8f, 0f), new Vector3(1f, 20f, 2 * b + 2)),
                     })
            {
                var wall = new GameObject(name).AddComponent<BoxCollider>();
                wall.transform.SetParent(colliders, false);
                wall.transform.position = centre;
                wall.size = size;
            }

            Physics.SyncTransforms();
            var surface = environment.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath) != null) AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(surface.navMeshData, NavMeshPath);
            var tri = NavMesh.CalculateTriangulation();
            Log($"NAVMESH {NavMeshPath} vertices={tri.vertices.Length} triangles={tri.indices.Length / 3} lodGroups={lodGroups}");

            // --- services (test stubs + the real damage formula asset) --------------------------------------
            var services = new GameObject(PlayerIntegrationSetup.ServicesName);
            var progression = services.AddComponent<StubProgression>();
            var inventory = services.AddComponent<StubInventory>();
            var debugKeys = services.AddComponent<PlayerTestDebugKeys>();
            var formula = AssetDatabase.LoadAssetAtPath<DamageFormulaAsset>(DamageFormulaPath);
            if (formula == null) throw new InvalidOperationException("Missing " + DamageFormulaPath);

            // --- hero (AD variant of the game prefab), camera, mobile controls ------------------------------
            var spawn = Ground(B2U(points.hero_spawn[0], points.hero_spawn[1], 0f));
            var look = B2U(points.hero_yaw_target[0], points.hero_yaw_target[1], 0f);
            var hero = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HeroVariantPath));
            hero.transform.SetPositionAndRotation(spawn + Vector3.up * 0.05f, Quaternion.LookRotation(Flat(look - spawn)));

            var camGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerContentBuilder.CameraPrefabPath));
            var orbit = camGo.GetComponent<ThirdPersonCamera>();
            var cso = new SerializedObject(orbit);
            cso.FindProperty("distance").floatValue = CameraDistance;
            cso.FindProperty("pivotOffset").vector3Value = new Vector3(0f, CameraPivotHeight, 0f);
            cso.FindProperty("startPitch").floatValue = CameraStartPitch;
            cso.FindProperty("smoothObstacles").boolValue = true; // final polish: smooth pull-in, thin trunks faded instead
            cso.FindProperty("pullInTime").floatValue = 0.1f;
            cso.FindProperty("pushOutTime").floatValue = 0.45f;
            cso.FindProperty("pushOutDelay").floatValue = 0.6f;
            cso.FindProperty("thinObstacleRadius").floatValue = 0.5f;
            cso.FindProperty("anticipationRadius").floatValue = 1.3f;
            cso.FindProperty("pushOutSpeed").floatValue = 2f;
            cso.FindProperty("maxObstacleLag").floatValue = 5f;
            cso.ApplyModifiedPropertiesWithoutUndo();
            var cam = camGo.GetComponent<Camera>();
            cam.farClipPlane = 1300f;
            var camData = camGo.GetComponent<UniversalAdditionalCameraData>() ?? camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            camGo.tag = "MainCamera";
            camGo.AddComponent<Voxelheim.ArtDirection.Polish.CameraShake>();
            camGo.AddComponent<Voxelheim.ArtDirection.Polish.CameraOcclusionFader>().Configure(orbit);

            var mobile = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerContentBuilder.MobilePrefabPath));
            var lookArea = mobile.GetComponentInChildren<TouchLookArea>(true);
            var events = new GameObject("EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<InputSystemUIInputModule>();

            SetRef(hero.GetComponent<PlayerVitals>(), "statsProvider", progression);
            SetRef(hero.GetComponent<PlayerVitals>(), "damageFormula", formula);
            SetRef(hero.GetComponent<MeleeAttacker>(), "inventory", inventory);
            SetRef(hero.GetComponent<MeleeAttacker>(), "damageFormula", formula);
            SetRef(hero.GetComponent<SpellCaster>(), "damageFormula", formula);
            SetRef(hero.GetComponent<PotionUser>(), "inventory", inventory);
            SetRef(hero.GetComponent<HeroAppearance>(), "statsProvider", progression);
            SetRef(hero.GetComponent<WeaponAttachment>(), "inventory", inventory);
            Set(hero.GetComponent<PlayerMotor>(), "cameraTransform", camGo.transform);
            Set(hero.GetComponent<PlayerController>(), "cameraRig", orbit);
            Set(orbit, "target", hero.transform);
            Set(orbit, "touchLookArea", lookArea);
            Set(debugKeys, "progression", progression);
            Set(debugKeys, "inventory", inventory);
            Set(debugKeys, "player", hero.GetComponent<PlayerVitals>());
            var dso = new SerializedObject(debugKeys);
            dso.FindProperty("respawnPosition").vector3Value = hero.transform.position;
            dso.ApplyModifiedPropertiesWithoutUndo();
            PlayerIntegrationSetup.WireTestScene(services, mobile.GetComponent<InteractButtonVisibility>(), debugKeys);
            foreach (var c in new Object[] { hero.GetComponent<PlayerVitals>(), hero.GetComponent<MeleeAttacker>(), hero.GetComponent<SpellCaster>(),
                         hero.GetComponent<PotionUser>(), hero.GetComponent<HeroAppearance>(), hero.GetComponent<WeaponAttachment>(),
                         hero.GetComponent<PlayerMotor>(), hero.GetComponent<PlayerController>(), orbit, cam, camData })
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }

            // --- encounters: the goblin camp ---------------------------------------------------------------
            var systems = new GameObject("Systems");
            var manager = new GameObject("EncounterManager").AddComponent<EncounterManager>();
            manager.transform.SetParent(systems.transform, false);
            var mso = new SerializedObject(manager);
            var types = mso.FindProperty("enemyTypes");
            types.arraySize = 1;
            types.GetArrayElementAtIndex(0).objectReferenceValue = goblinDefinition;
            mso.FindProperty("maxActiveEnemies").intValue = 4;
            mso.FindProperty("progression.target").objectReferenceValue = progression;
            mso.FindProperty("damageFormula.target").objectReferenceValue = formula;
            mso.FindProperty("player.target").objectReferenceValue = hero.GetComponent<PlayerVitals>();
            mso.ApplyModifiedPropertiesWithoutUndo();

            var spawner = new GameObject("TestEncounterSpawner").AddComponent<TestEncounterSpawner>();
            spawner.transform.SetParent(systems.transform, false);
            var spawnRoot = new GameObject("SpawnPoints").transform;
            spawnRoot.SetParent(systems.transform, false);
            var camp = B2U(points.camp[0], points.camp[1], 0f);
            var spso = new SerializedObject(spawner);
            spso.FindProperty("encounters.target").objectReferenceValue = manager;
            spso.FindProperty("respawnDelay").floatValue = 8f;
            var sp = spso.FindProperty("spawnPoints");
            var used = points.goblin_spawns.Take(3).ToArray();
            sp.arraySize = used.Length;
            for (var i = 0; i < used.Length; i++)
            {
                var pos = Ground(B2U(used[i][0], used[i][1], 0f));
                var point = new GameObject($"spawn.goblin_camp_{i}").transform;
                point.SetParent(spawnRoot, false);
                point.SetPositionAndRotation(pos, Quaternion.LookRotation(Flat(spawn - pos)));
                var element = sp.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("spawnId").stringValue = "spawn.goblin_camp";
                element.FindPropertyRelative("enemyTypeId").stringValue = goblinDefinition.Id;
                element.FindPropertyRelative("point").objectReferenceValue = point;
                var onMesh = NavMesh.SamplePosition(pos, out var hit, 0.6f, NavMesh.AllAreas);
                Log($"SPAWN {point.name} at {pos:F2} onNavMesh={onMesh} {(onMesh ? hit.position.ToString("F2") : "")}");
            }

            spso.ApplyModifiedPropertiesWithoutUndo();

            Physics.SyncTransforms();
            orbit.SnapBehindTarget();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save " + ScenePath);
            Log($"SCENE {ScenePath} roots={string.Join(",", scene.GetRootGameObjects().Select(g => g.name))} heroSpawn={spawn:F2} camp={camp:F2}");
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        public static Vector3 Ground(Vector3 p)
        {
            return Physics.Raycast(new Vector3(p.x, 80f, p.z), Vector3.down, out var hit, 160f, ~0, QueryTriggerInteraction.Ignore)
                ? hit.point
                : new Vector3(p.x, 0f, p.z);
        }

        private static bool Starts(string name, string prefix) => name.StartsWith(prefix, StringComparison.Ordinal);

        /// <summary>Static flags, shadows, mesh colliders and one LODGroup per instanced tree/building/boulder.</summary>
        private static int SetupWorld(GameObject world)
        {
            foreach (var g in world.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(g); // importer-made groups, if any
            var groups = 0;
            foreach (var t in world.GetComponentsInChildren<Transform>(true))
            {
                if (t == world.transform) continue;
                var go = t.gameObject;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                var n = go.name;
                var r = go.GetComponent<MeshRenderer>();
                if (r != null)
                {
                    var far = Starts(n, "AD_FarHills") || Starts(n, "AD_Mountains");
                    // Terrain does not cast: it is the biggest shadow-pass cost (~90k tris); trees, buildings and characters still shadow it.
                    var small = Starts(n, "AD_Detail") || Starts(n, "AD_Water") || Starts(n, "AD_Terrain");
                    r.shadowCastingMode = far || small ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    if (far) GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                    var collide = Starts(n, "AD_Terrain") || Starts(n, "AD_Rock") || Starts(n, "AD_Well") || Starts(n, "AD_Fence")
                                  || Starts(n, "AD_Tent") || Starts(n, "AD_Log") || ((Starts(n, "AD_House") || Starts(n, "AD_Boulder")) && n.EndsWith("_LOD0", StringComparison.Ordinal));
                    if (collide) go.AddComponent<MeshCollider>();
                }

                if (!n.EndsWith("_LOD0", StringComparison.Ordinal) || t.parent == null) continue;
                var lod1 = t.parent.Find(n.Substring(0, n.Length - 1) + "1");
                if (lod1 == null) continue;
                var group = t.parent.gameObject.AddComponent<LODGroup>();
                var house = Starts(n, "AD_House");
                // Screen-relative heights: trees switch to LOD1 at ~25-35 m, houses at ~40 m.
                group.SetLODs(new[]
                {
                    new LOD(house ? 0.16f : 0.2f, new Renderer[] { t.GetComponent<Renderer>() }),
                    new LOD(0.006f, new Renderer[] { lod1.GetComponent<Renderer>() }),
                });
                group.fadeMode = LODFadeMode.None;
                group.RecalculateBounds();
                groups++;
            }

            return groups;
        }

        /// <summary>Trunks block the hero and the NavMesh (canopies do not).</summary>
        private static void AddTreeColliders(GameObject world, Transform parent)
        {
            var count = 0;
            foreach (var g in world.GetComponentsInChildren<LODGroup>(true))
            {
                if (!Starts(g.name, "AD_Tree")) continue;
                var c = new GameObject("Trunk_" + g.name).AddComponent<CapsuleCollider>();
                c.transform.SetParent(parent, false);
                c.transform.position = g.transform.position;
                var pine = g.name.Contains("Pine");
                c.radius = pine ? 0.3f : 0.38f;
                c.height = 3.2f;
                c.center = new Vector3(0f, 1.6f, 0f);
                count++;
            }

            Log($"TREE_COLLIDERS {count}");
        }

        // ------------------------------------------------------------------ stats

        /// <summary>Triangles per mesh asset in the scene (LOD0 only for LOD groups) and material count.</summary>
        public static string SceneStats()
        {
            var sb = new StringBuilder();
            var perMesh = new Dictionary<string, (long tris, int instances, long lod1)>();
            var materials = new HashSet<Material>();
            long lod0Total = 0, lod1Total = 0;
            var world = GameObject.Find("AD_World2");
            foreach (var mf in world.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                long tris = 0;
                for (var s = 0; s < mesh.subMeshCount; s++) tris += mesh.GetIndexCount(s) / 3;
                var n = mf.name;
                var isLod1 = n.EndsWith("_LOD1", StringComparison.Ordinal);
                if (isLod1) lod1Total += tris; else lod0Total += tris;
                string key;
                if (Starts(n, "AD_Terrain")) key = "AD_Terrain (16 chunks, 64x64 m)";
                else if (Starts(n, "AD_Detail")) key = "AD_Detail grass+flowers (chunks)";
                else if (Starts(n, "AD_FarHills")) key = "AD_FarHills (2 m voxels, to 160 m)";
                else if (Starts(n, "AD_Mountains")) key = "AD_Mountains (12 m voxels, to 1 km)";
                else
                {
                    // FBX instances share one mesh named after the first object ("AD_TreeOak_A_018_LOD0"): drop the suffixes.
                    key = System.Text.RegularExpressions.Regex.Replace(mesh.name, @"(_\d{3})?(_LOD[01])?$", "");
                }

                perMesh.TryGetValue(key, out var e);
                var chunked = key.Contains("(");
                if (isLod1) e.lod1 = tris;
                else
                {
                    e.tris = chunked ? e.tris + tris : tris;
                    e.instances++;
                }

                perMesh[key] = e;
                var r = mf.GetComponent<Renderer>();
                if (r != null) materials.UnionWith(r.sharedMaterials.Where(m => m != null));
            }

            sb.AppendLine($"AD_World2: {lod0Total:N0} triangles at LOD0 (all objects), LOD1 meshes {lod1Total:N0}; materials: {materials.Count} ({string.Join(", ", materials.Select(m => m.name).OrderBy(x => x))})");
            sb.AppendLine("mesh | triangles LOD0 | LOD1 | instances");
            foreach (var kv in perMesh.OrderByDescending(k => k.Value.tris * (k.Key.Contains("(") ? 1 : k.Value.instances)))
            {
                sb.AppendLine($"{kv.Key} | {kv.Value.tris:N0} | {(kv.Value.lod1 > 0 ? kv.Value.lod1.ToString("N0") : "-")} | {kv.Value.instances}");
            }

            return sb.ToString();
        }
    }
}

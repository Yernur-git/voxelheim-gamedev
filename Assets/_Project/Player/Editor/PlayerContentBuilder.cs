using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Voxelheim.Combat;
using Voxelheim.Combat.Testing;
using Voxelheim.Player.Testing;
using Object = UnityEngine.Object;

namespace Voxelheim.Player.EditorTools
{
    /// <summary>
    /// Builds all Player &amp; Combat assets reproducibly: materials, data assets, animator controller,
    /// prefabs (hero, camera, mobile controls, fireball, training dummy), the PlayerTest scene, an import
    /// report and screenshots. Batch: -executeMethod Voxelheim.Player.EditorTools.PlayerContentBuilder.BuildAll
    /// </summary>
    public static class PlayerContentBuilder
    {
        public const string PlayerRoot = "Assets/_Project/Player";
        public const string CombatRoot = "Assets/_Project/Combat";
        public const string HeroFbx = PlayerRoot + "/Art/Models/player_hero.fbx";
        public const string SwordFbx = PlayerRoot + "/Art/Models/Weapons/player_sword.fbx";
        public const string AxeFbx = PlayerRoot + "/Art/Models/Weapons/player_axe.fbx";
        public const string StaffFbx = PlayerRoot + "/Art/Models/Weapons/player_staff.fbx";
        public const string ControllerPath = PlayerRoot + "/Art/Animation/PlayerHero.controller";
        public const string PlayerMaterials = PlayerRoot + "/Art/Materials";
        public const string CombatMaterials = CombatRoot + "/Art/Materials";
        public const string TuningPath = CombatRoot + "/Data/CombatTuning.asset";
        public const string FireballSpellPath = CombatRoot + "/Data/Spell_Fireball.asset";
        public const string HealSpellPath = CombatRoot + "/Data/Spell_Heal.asset";
        public const string WeaponLibraryPath = PlayerRoot + "/Data/WeaponVisualLibrary.asset";
        public const string FireballPrefabPath = CombatRoot + "/Prefabs/Fireball.prefab";
        public const string DummyPrefabPath = CombatRoot + "/Prefabs/TrainingDummy.prefab";
        public const string HeroPrefabPath = PlayerRoot + "/Prefabs/PlayerHero.prefab";
        public const string CameraPrefabPath = PlayerRoot + "/Prefabs/PlayerCamera.prefab";
        public const string MobilePrefabPath = PlayerRoot + "/Prefabs/MobileControls.prefab";
        public const string ScenePath = PlayerRoot + "/Scenes/PlayerTest.unity";

        /// <summary>Weapon item reusing the model, attack clips and timing of a base weapon (ids are defined by Items).</summary>
        public readonly struct WeaponVariant
        {
            public readonly string ItemId;
            public readonly string BaseId;
            public readonly float Scale;
            /// <summary>Multiplier of the voxel colours (Art Direction material _Tint); white = untinted.</summary>
            public readonly Color Tint;

            public WeaponVariant(string itemId, string baseId, float scale, Color tint)
            {
                ItemId = itemId;
                BaseId = baseId;
                Scale = scale;
                Tint = tint;
            }

            public bool Tinted => Tint != Color.white;
        }

        public static readonly WeaponVariant[] WeaponVariants =
        {
            new WeaponVariant("item.knight_sword", CombatIds.Sword, 1.15f, Color.white),
            new WeaponVariant("item.hunter_axe", CombatIds.Axe, 1.06f, Color.white),
            new WeaponVariant("item.rune_staff", CombatIds.Staff, 1.05f, new Color(0.72f, 0.86f, 1.35f, 1f)),
        };

        // voxel_kit.PALETTE (sRGB hex), only the colours used here.
        private static readonly Dictionary<string, string> Palette = new Dictionary<string, string>
        {
            { "grass", "5FB83A" }, { "grass_dark", "3E8A2C" }, { "dirt", "8A5A33" }, { "stone", "8E8E99" },
            { "stone_dark", "5F5F6B" }, { "wood", "9A6332" }, { "wood_dark", "6B4224" }, { "sand", "E3C88A" },
            { "flower_red", "E2483D" }, { "black", "26262B" }, { "magic_fire", "FF7A1A" }, { "flower_yellow", "F5D547" },
            { "white", "F4F4F0" }, { "magic_heal", "6BE38C" }, { "cloth_blue", "2F6FC0" }, { "cloth_red", "C8382E" },
            { "gold", "F2C230" },
        };

        private static void Log(string message) => Debug.Log("PLAYER_REPORT " + message);

        [MenuItem("Voxelheim/Player/Build Player Content")]
        public static void BuildAll()
        {
            BuildAssetsAndScene();
            PlayerScreenshots.CaptureAll();
            Log("BUILD_ALL_DONE");
        }

        [MenuItem("Voxelheim/Player/Build Assets And Scene (no screenshots)")]
        public static void BuildAssetsAndScene()
        {
            AssetDatabase.ImportAsset(HeroFbx, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(SwordFbx, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(AxeFbx, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(StaffFbx, ImportAssetOptions.ForceUpdate);

            foreach (var folder in new[]
                     {
                         PlayerMaterials, PlayerRoot + "/Art/Animation", PlayerRoot + "/Data", PlayerRoot + "/Prefabs",
                         PlayerRoot + "/Scenes", CombatMaterials, CombatRoot + "/Data", CombatRoot + "/Prefabs",
                     })
            {
                EnsureFolder(folder);
            }

            var clips = LoadClips();
            var controller = BuildAnimatorController(clips);
            var data = BuildData();
            var fireball = BuildFireballPrefab();
            var dummy = BuildDummyPrefab();
            var hero = BuildHeroPrefab(controller, data, fireball);
            var cameraPrefab = BuildCameraPrefab();
            var mobile = BuildMobileControlsPrefab();
            AssetDatabase.SaveAssets();

            BuildScene(hero, cameraPrefab, mobile, dummy);
            ReportModel(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        // ------------------------------------------------------------------ clips & animator

        public static Dictionary<string, AnimationClip> LoadClips()
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(HeroFbx).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal))
                .ToDictionary(c => c.name, c => c);
            var missing = PlayerModelPostprocessor.HeroClips.Where(n => !clips.ContainsKey(n)).ToArray();
            if (missing.Length > 0)
            {
                throw new InvalidOperationException($"Hero FBX is missing clips: {string.Join(",", missing)}; found: {string.Join(",", clips.Keys)}");
            }

            return clips;
        }

        private static AnimatorController BuildAnimatorController(Dictionary<string, AnimationClip> clips)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MoveAnimSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            foreach (var t in new[] { "Jump", "Attack", "Dodge", "Cast", "Hit" }) ctrl.AddParameter(t, AnimatorControllerParameterType.Trigger);
            var parameters = ctrl.parameters;
            foreach (var p in parameters)
            {
                if (p.name == "MoveAnimSpeed") p.defaultFloat = 1f;
                if (p.name == "Grounded") p.defaultBool = true;
            }

            ctrl.parameters = parameters;

            var sm = ctrl.layers[0].stateMachine;
            var loco = ctrl.CreateBlendTreeInController(PlayerAnimationDriver.LocomotionState, out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(clips["Idle"], 0f);
            tree.AddChild(clips["Run"], 1f);
            loco.speedParameter = "MoveAnimSpeed";
            loco.speedParameterActive = true;
            sm.defaultState = loco;

            var air = sm.AddState("Airborne");
            air.motion = clips["Jump"];
            var attack = sm.AddState("Attack");
            attack.motion = clips["Attack"];
            var cast = sm.AddState("Cast");
            cast.motion = clips["Cast"];
            var dodge = sm.AddState("Dodge");
            dodge.motion = clips["Dodge"];
            var hit = sm.AddState("Hit");
            hit.motion = clips["Hit"];
            var death = sm.AddState("Death");
            death.motion = clips["Death"];

            var toAir = loco.AddTransition(air);
            Setup(toAir, false, 0f, 0.1f);
            toAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
            var jumpNow = loco.AddTransition(air);
            Setup(jumpNow, false, 0f, 0.05f);
            jumpNow.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
            var land = air.AddTransition(loco);
            Setup(land, false, 0f, 0.12f);
            land.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");

            var die = sm.AddAnyStateTransition(death);
            Setup(die, false, 0f, 0.1f);
            die.canTransitionToSelf = false;
            die.AddCondition(AnimatorConditionMode.If, 0f, "Dead");

            AnyState(sm, dodge, "Dodge", false);
            AnyState(sm, attack, "Attack", true);
            AnyState(sm, cast, "Cast", false);
            AnyState(sm, hit, "Hit", true);

            foreach (var (state, exit) in new[] { (attack, 0.85f), (cast, 0.85f), (dodge, 0.92f), (hit, 0.8f) })
            {
                var back = state.AddTransition(loco);
                Setup(back, true, exit, 0.12f);
            }

            EditorUtility.SetDirty(ctrl);
            Log($"ANIMATOR path={ControllerPath} states={string.Join(",", sm.states.Select(s => s.state.name))} " +
                $"params={string.Join(",", ctrl.parameters.Select(p => p.name))}");
            return ctrl;
        }

        private static void AnyState(AnimatorStateMachine sm, AnimatorState state, string trigger, bool toSelf)
        {
            var t = sm.AddAnyStateTransition(state);
            Setup(t, false, 0f, 0.06f);
            t.canTransitionToSelf = toSelf;
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            t.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
        }

        private static void Setup(AnimatorStateTransition t, bool exitTime, float exit, float duration)
        {
            t.hasExitTime = exitTime;
            t.exitTime = exit;
            t.hasFixedDuration = true;
            t.duration = duration;
        }

        // ------------------------------------------------------------------ materials & data

        private sealed class BuiltData
        {
            public CombatTuning Tuning;
            public SpellDefinition Fireball;
            public SpellDefinition Heal;
            public WeaponVisualLibrary Weapons;
        }

        public static Color Hex(string paletteName)
        {
            ColorUtility.TryParseHtmlString("#" + Palette[paletteName], out var c);
            return c;
        }

        public static Material Mat(string folder, string matName, string paletteName, bool unlit = false)
        {
            var path = $"{folder}/{matName}.mat";
            var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP shaders not found");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = matName };
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.shader = shader;
            mat.SetColor("_BaseColor", Hex(paletteName));
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static BuiltData BuildData()
        {
            var data = new BuiltData
            {
                Tuning = LoadOrCreate<CombatTuning>(TuningPath),
                Fireball = LoadOrCreate<SpellDefinition>(FireballSpellPath),
                Heal = LoadOrCreate<SpellDefinition>(HealSpellPath),
                Weapons = LoadOrCreate<WeaponVisualLibrary>(WeaponLibraryPath),
            };

            ConfigureSpell(data.Fireball, CombatIds.Fireball, SpellKind.Projectile, 20f, 1.2f, 30f, 0f, 0.25f);
            ConfigureSpell(data.Heal, CombatIds.Heal, SpellKind.SelfHeal, 30f, 4f, 35f, 1f, 0.3f);

            FillWeaponLibrary(data.Weapons);

            EditorUtility.SetDirty(data.Tuning);
            Log($"DATA tuning={TuningPath} spells={FireballSpellPath},{HealSpellPath} weapons={WeaponLibraryPath} entries={data.Weapons.Entries.Count}");
            return data;
        }

        /// <summary>
        /// Rewrites only the game weapon library (base weapons + item variants), without rebuilding prefabs or the scene.
        /// Batch: -executeMethod Voxelheim.Player.EditorTools.PlayerContentBuilder.UpdateWeaponLibrary
        /// </summary>
        [MenuItem("Voxelheim/Player/Update Weapon Visual Library")]
        public static void UpdateWeaponLibrary()
        {
            var library = LoadOrCreate<WeaponVisualLibrary>(WeaponLibraryPath);
            FillWeaponLibrary(library);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Log($"WEAPONS {WeaponLibraryPath} entries={library.Entries.Count}");
        }

        private static void FillWeaponLibrary(WeaponVisualLibrary library)
        {
            var so = new SerializedObject(library);
            var entries = so.FindProperty("entries");
            entries.ClearArray();
            AddWeapon(entries, CombatIds.Sword, SwordFbx, Vector3.zero);
            AddWeapon(entries, CombatIds.Axe, AxeFbx, Vector3.zero);
            AddWeapon(entries, CombatIds.Staff, StaffFbx, new Vector3(0f, 0f, -90f)); // staff upright
            foreach (var v in WeaponVariants)
            {
                var fbx = v.BaseId == CombatIds.Axe ? AxeFbx : v.BaseId == CombatIds.Staff ? StaffFbx : SwordFbx;
                var euler = v.BaseId == CombatIds.Staff ? new Vector3(0f, 0f, -90f) : Vector3.zero;
                WriteWeaponEntry(entries, v.ItemId, AssetDatabase.LoadAssetAtPath<GameObject>(fbx), euler, v.BaseId, v.Scale, null);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureSpell(SpellDefinition spell, string id, SpellKind kind, float mana, float cooldown,
            float power, float scaling, float release)
        {
            var so = new SerializedObject(spell);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("nameKey").stringValue = id + ".name";
            so.FindProperty("kind").enumValueIndex = (int)kind;
            so.FindProperty("manaCost").floatValue = mana;
            so.FindProperty("cooldown").floatValue = cooldown;
            so.FindProperty("power").floatValue = power;
            so.FindProperty("magicPowerScaling").floatValue = scaling;
            so.FindProperty("damageType").enumValueIndex = (int)Core.DamageType.Magic;
            so.FindProperty("releaseDelay").floatValue = release;
            so.FindProperty("projectileSpeed").floatValue = 16f;
            so.FindProperty("projectileLifetime").floatValue = 2f;
            so.FindProperty("projectileRadius").floatValue = 0.3f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddWeapon(SerializedProperty entries, string itemId, string fbx, Vector3 euler)
        {
            WriteWeaponEntry(entries, itemId, AssetDatabase.LoadAssetAtPath<GameObject>(fbx), euler, string.Empty, 1f, null);
        }

        /// <summary>Appends one <see cref="WeaponVisualLibrary.Entry"/> (also used by the Art Direction library builder).</summary>
        public static void WriteWeaponEntry(SerializedProperty entries, string itemId, GameObject model, Vector3 euler, string family, float scale, Material material)
        {
            if (model == null) throw new InvalidOperationException("Weapon model missing for " + itemId);
            entries.InsertArrayElementAtIndex(entries.arraySize);
            var e = entries.GetArrayElementAtIndex(entries.arraySize - 1);
            e.FindPropertyRelative("itemId").stringValue = itemId;
            e.FindPropertyRelative("prefab").objectReferenceValue = model;
            e.FindPropertyRelative("localPosition").vector3Value = Vector3.zero;
            e.FindPropertyRelative("localEulerAngles").vector3Value = euler;
            e.FindPropertyRelative("family").stringValue = family ?? string.Empty;
            e.FindPropertyRelative("scale").floatValue = scale;
            e.FindPropertyRelative("material").objectReferenceValue = material;
        }

        // ------------------------------------------------------------------ prefabs

        private static GameObject Cube(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static FireballProjectile BuildFireballPrefab()
        {
            var shell = Mat(CombatMaterials, "M_Fireball", "magic_fire", true);
            var core = Mat(CombatMaterials, "M_FireballCore", "flower_yellow", true);
            var root = new GameObject("Fireball");
            var projectile = root.AddComponent<FireballProjectile>();
            var outer = Cube("Shell", root.transform, Vector3.zero, Vector3.one * 0.34f, shell);
            outer.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            Cube("Core", root.transform, Vector3.zero, Vector3.one * 0.24f, core);
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, FireballPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<FireballProjectile>();
        }

        private static GameObject BuildDummyPrefab()
        {
            var wood = Mat(CombatMaterials, "M_DummyWood", "wood");
            var woodDark = Mat(CombatMaterials, "M_DummyWoodDark", "wood_dark");
            var straw = Mat(CombatMaterials, "M_DummyStraw", "sand");
            var red = Mat(CombatMaterials, "M_DummyTarget", "flower_red");
            var barBack = Mat(CombatMaterials, "M_DummyBarBack", "black", true);
            var barFill = Mat(CombatMaterials, "M_DummyBarFill", "flower_red", true);

            var root = new GameObject("TrainingDummy");
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.95f, 0f);
            box.size = new Vector3(0.7f, 1.9f, 0.6f);
            root.AddComponent<HitFlash>();
            var dummy = root.AddComponent<TrainingDummy>();

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            Cube("Base", visual, new Vector3(0f, 0.06f, 0f), new Vector3(0.62f, 0.12f, 0.62f), woodDark);
            Cube("Post", visual, new Vector3(0f, 0.6f, 0f), new Vector3(0.18f, 1.1f, 0.18f), wood);
            Cube("Body", visual, new Vector3(0f, 1.25f, 0f), new Vector3(0.56f, 0.7f, 0.38f), straw);
            Cube("Arms", visual, new Vector3(0f, 1.42f, 0f), new Vector3(1.1f, 0.14f, 0.14f), wood);
            Cube("Head", visual, new Vector3(0f, 1.82f, 0f), new Vector3(0.42f, 0.42f, 0.42f), straw);
            Cube("Target", visual, new Vector3(0f, 1.28f, 0.2f), new Vector3(0.26f, 0.26f, 0.04f), red);

            var bar = new GameObject("HealthBar").transform;
            bar.SetParent(root.transform, false);
            bar.localPosition = new Vector3(0f, 2.3f, 0f);
            Cube("Back", bar, Vector3.zero, new Vector3(0.84f, 0.1f, 0.06f), barBack);
            var pivot = new GameObject("FillPivot").transform;
            pivot.SetParent(bar, false);
            pivot.localPosition = new Vector3(-0.4f, 0f, 0f);
            Cube("Fill", pivot, new Vector3(0.4f, 0f, 0f), new Vector3(0.8f, 0.07f, 0.08f), barFill);
            foreach (var r in bar.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off;

            var so = new SerializedObject(dummy);
            so.FindProperty("visual").objectReferenceValue = visual;
            so.FindProperty("healthFill").objectReferenceValue = pivot;
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, DummyPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var found = FindDeep(child, name);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>Socket pose in the rest pose: weapon +Y points forward, weapon -X (edge) points down.</summary>
        public static Quaternion SocketRotation(Transform heroRoot) =>
            heroRoot.rotation * Quaternion.LookRotation(Vector3.right, Vector3.forward);

        private static GameObject BuildHeroPrefab(AnimatorController controller, BuiltData data, FireballProjectile fireball)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(HeroFbx);
            var root = new GameObject("PlayerHero");
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.7f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.85f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;

            var vitals = root.AddComponent<PlayerVitals>();
            root.AddComponent<PlayerMotor>();
            var melee = root.AddComponent<MeleeAttacker>();
            var caster = root.AddComponent<SpellCaster>();
            root.AddComponent<PotionUser>();
            var controllerComp = root.AddComponent<PlayerController>();
            var appearance = root.AddComponent<HeroAppearance>();
            var weapons = root.AddComponent<WeaponAttachment>();
            var driver = root.AddComponent<PlayerAnimationDriver>();
            root.AddComponent<HitFlash>();
            var feedback = root.AddComponent<PlayerHitFeedback>();

            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            model.name = "Model";
            // Keep the FBX root rotation (Blender axis conversion, -90 X): the clips animate it too.
            model.transform.localPosition = Vector3.zero;
            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            HeroAppearance.ApplyTo(model.transform, HeroAppearance.Human);

            var hand = FindDeep(model.transform, "Hand.R");
            if (hand == null) throw new InvalidOperationException("Hand.R bone not found in " + HeroFbx);
            var socket = new GameObject("WeaponSocket").transform;
            socket.SetParent(hand, false);
            socket.position = hand.position;
            socket.rotation = SocketRotation(root.transform);

            var castOrigin = new GameObject("CastOrigin").transform;
            castOrigin.SetParent(root.transform, false);
            castOrigin.localPosition = new Vector3(0f, 1.15f, 0.75f);

            Set(vitals, "tuning", data.Tuning);
            Set(melee, "tuning", data.Tuning);
            Set(controllerComp, "tuning", data.Tuning);
            Set(feedback, "tuning", data.Tuning);
            Set(caster, "fireball", data.Fireball);
            Set(caster, "heal", data.Heal);
            Set(caster, "projectilePrefab", fireball);
            Set(caster, "castOrigin", castOrigin);
            Set(appearance, "modelRoot", model.transform);
            Set(weapons, "library", data.Weapons);
            Set(weapons, "socket", socket);
            Set(driver, "animator", animator);
            CombatSlotsSetup.ConfigureHero(root);

            var socketInfo = $"handR={hand.name} socketLocalEuler={socket.localEulerAngles} socketLocalPos={socket.localPosition.ToString("F3")}";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, HeroPrefabPath);
            Object.DestroyImmediate(root);
            Log($"PREFAB hero={HeroPrefabPath} {socketInfo}");
            return prefab;
        }

        private static GameObject BuildCameraPrefab()
        {
            var go = new GameObject("PlayerCamera") { tag = "MainCamera" };
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.Skybox;
            go.AddComponent<AudioListener>();
            go.AddComponent<ThirdPersonCamera>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, CameraPrefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ------------------------------------------------------------------ mobile controls

        private static GameObject BuildMobileControlsPrefab()
        {
            var knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            var font = PlayerIntegrationSetup.LabelFont(); // shared Noto Sans (Bold)

            var root = new GameObject("MobileControls", typeof(RectTransform));
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f; // landscape: scale with height
            root.AddComponent<GraphicRaycaster>();
            var visibility = root.AddComponent<MobileControlsVisibility>();

            var controls = new GameObject("Controls", typeof(RectTransform)).GetComponent<RectTransform>();
            controls.SetParent(root.transform, false);
            Stretch(controls, Vector2.zero, Vector2.one);
            Set(visibility, "controlsRoot", controls.gameObject);

            // Right-half look area, below the top 20 % kept free for the HUD (UI & Services).
            var look = new GameObject("LookArea", typeof(RectTransform)).GetComponent<RectTransform>();
            look.SetParent(controls, false);
            Stretch(look, new Vector2(0.5f, 0f), new Vector2(1f, 0.8f));
            var lookImage = look.gameObject.AddComponent<Image>();
            lookImage.color = new Color(1f, 1f, 1f, 0f);
            look.gameObject.AddComponent<TouchLookArea>();

            var stickBase = Circle("MoveStick", controls, knob, new Vector2(0f, 0f), new Vector2(260f, 250f), 300f, new Color(1f, 1f, 1f, 0.22f));
            var stickKnob = Circle("Knob", stickBase, knob, new Vector2(0.5f, 0.5f), Vector2.zero, 140f, new Color(1f, 1f, 1f, 0.6f));
            var stick = stickKnob.gameObject.AddComponent<OnScreenStick>();
            stick.controlPath = "<Gamepad>/leftStick";
            stick.movementRange = 110f;

            AddButton(controls, knob, font, "JumpButton", "Jump", "<Gamepad>/buttonSouth", new Vector2(-520f, 150f), 150f, Hex("cloth_blue"));
            AddButton(controls, knob, font, "DodgeButton", "Dodge", "<Gamepad>/buttonEast", new Vector2(-490f, 390f), 140f, Hex("stone"));
            // No Attack / Fire / Heal buttons: the HUD's two combat slot buttons (GameUI) act on touch (stage 4).
            AddButton(controls, knob, font, "InteractButton", "Use", "<Gamepad>/buttonNorth", new Vector2(-110f, 720f), 130f, Hex("gold"));

            PlayerIntegrationSetup.ConfigureMobileControls(root); // label keys, Noto Sans, Interact visibility
            MobileControlsStyle.Apply(root); // final polish: floating stick + pixel icon buttons (attack, magic, jump, roll, use)

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, MobilePrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static RectTransform Circle(string name, Transform parent, Sprite sprite, Vector2 anchor, Vector2 pos, float size, Color color)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(size, size);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            return rt;
        }

        private static void AddButton(Transform parent, Sprite sprite, Font font, string name, string label, string controlPath,
            Vector2 pos, float size, Color tint)
        {
            tint.a = 0.6f;
            var rt = Circle(name, parent, sprite, new Vector2(1f, 0f), pos, size, tint);
            rt.gameObject.AddComponent<OnScreenButton>().controlPath = controlPath;
            var text = new GameObject("Label", typeof(RectTransform)).GetComponent<RectTransform>();
            text.SetParent(rt, false);
            Stretch(text, Vector2.zero, Vector2.one);
            var t = text.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = label; // English fallback; MobileControlLabels sets ui.mobile_controls.* from Resources/Localization/player.json
            t.fontSize = Mathf.RoundToInt(size * 0.2f);
            t.fontStyle = FontStyle.Normal; // the Noto Sans Bold file is already bold
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.raycastTarget = false;
            text.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.6f);
        }

        // ------------------------------------------------------------------ scene

        private static void BuildScene(GameObject heroPrefab, GameObject cameraPrefab, GameObject mobilePrefab, GameObject dummyPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupLighting();

            var grass = Mat(PlayerMaterials, "M_PlayerGround", "grass");
            var dirt = Mat(PlayerMaterials, "M_PlayerPath", "dirt");
            var stone = Mat(PlayerMaterials, "M_PlayerStone", "stone");
            var stoneDark = Mat(PlayerMaterials, "M_PlayerStoneDark", "stone_dark");
            var hedge = Mat(PlayerMaterials, "M_PlayerHedge", "grass_dark");

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(6f, 1f, 6f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = grass;

            var env = new GameObject("TrainingGround").transform;
            Cube("Path", env, new Vector3(0f, 0.01f, 4f), new Vector3(2.5f, 0.02f, 12f), dirt);
            Cube("Wall", env, new Vector3(-7f, 1.5f, 3f), new Vector3(1f, 3f, 8f), stone, true);
            Cube("Pillar_A", env, new Vector3(6f, 1.5f, -2f), new Vector3(1f, 3f, 1f), stoneDark, true);
            Cube("Pillar_B", env, new Vector3(6f, 1.5f, 3f), new Vector3(1f, 3f, 1f), stoneDark, true);
            Cube("Step_1", env, new Vector3(-3.5f, 0.2f, -4f), new Vector3(2f, 0.4f, 2f), stone, true);
            Cube("Step_2", env, new Vector3(-5.5f, 0.45f, -4f), new Vector3(2f, 0.9f, 2f), stone, true);
            Cube("Step_3", env, new Vector3(-7.5f, 0.75f, -4f), new Vector3(2f, 1.5f, 2f), stone, true);
            var ramp = Cube("Ramp", env, new Vector3(4f, 0.45f, -6f), new Vector3(2.5f, 0.3f, 4f), stone, true);
            ramp.transform.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            for (var i = 0; i < 9; i++)
            {
                Cube("Hedge_" + i, env, new Vector3(-8f + i * 2f, 0.5f, 12f), new Vector3(2f, 1f, 1f), hedge, true);
            }

            var services = new GameObject("TestServices (stubs)");
            var progression = services.AddComponent<StubProgression>();
            var formula = services.AddComponent<StubDamageFormula>();
            var inventory = services.AddComponent<StubInventory>();
            var debugKeys = services.AddComponent<PlayerTestDebugKeys>();

            var hero = (GameObject)PrefabUtility.InstantiatePrefab(heroPrefab);
            hero.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var camGo = (GameObject)PrefabUtility.InstantiatePrefab(cameraPrefab);
            var orbit = camGo.GetComponent<ThirdPersonCamera>();
            var mobile = (GameObject)PrefabUtility.InstantiatePrefab(mobilePrefab);
            var lookArea = mobile.GetComponentInChildren<TouchLookArea>(true);

            var events = new GameObject("EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<InputSystemUIInputModule>();

            var dummies = new List<TrainingDummy>();
            foreach (var pos in new[] { new Vector3(-3f, 0f, 5f), new Vector3(0f, 0f, 6.5f), new Vector3(3f, 0f, 5f) })
            {
                var d = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab);
                d.name = "TrainingDummy_" + dummies.Count;
                d.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(new Vector3(-pos.x, 0f, -pos.z)));
                var dummy = d.GetComponent<TrainingDummy>();
                SetRef(dummy, "damageFormula", formula);
                dummies.Add(dummy);
            }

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
            PlayerIntegrationSetup.WireTestScene(services, mobile.GetComponent<InteractButtonVisibility>(), debugKeys);

            Physics.SyncTransforms();
            orbit.SnapBehindTarget();

            EditorSceneManager.SaveScene(scene, ScenePath);
            Log($"SCENE path={ScenePath} roots={string.Join(",", scene.GetRootGameObjects().Select(g => g.name))} dummies={dummies.Count}");
        }

        public static void SetupLighting()
        {
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.intensity = 1.35f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.88f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.6f, 0.55f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.28f, 0.22f);
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.sun = light;
        }

        private static void Set(Object target, string property, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property);
            if (p == null) throw new InvalidOperationException($"{target.GetType().Name}.{property} not found");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Wires an InterfaceRef&lt;T&gt; field (its private 'target' object).</summary>
        private static void SetRef(Object target, string property, Object value) => Set(target, property + ".target", value);

        // ------------------------------------------------------------------ report

        private static void ReportModel(Dictionary<string, AnimationClip> clips)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(HeroFbx);
            var inst = Object.Instantiate(fbx);
            try
            {
                var sb = new StringBuilder();
                var root = inst.transform.Find("HeroRig");
                sb.Append($"MODEL path={HeroFbx} rootRot={inst.transform.eulerAngles} rigLocalRot={(root ? root.localEulerAngles.ToString() : "-")} ");
                foreach (var race in new[] { HeroAppearance.Human, HeroAppearance.Elf, HeroAppearance.Orc })
                {
                    var parts = HeroAppearance.ApplyTo(inst.transform, race);
                    var renderers = inst.GetComponentsInChildren<Renderer>(false);
                    var b = renderers[0].bounds;
                    foreach (var r in renderers) b.Encapsulate(r.bounds);
                    var tris = renderers.OfType<MeshRenderer>().Sum(r => Tris(r.GetComponent<MeshFilter>().sharedMesh));
                    var verts = renderers.OfType<MeshRenderer>().Sum(r => r.GetComponent<MeshFilter>().sharedMesh.vertexCount);
                    var facing = FacingOfEyes(inst.transform, HeroAppearance.PartPrefix(race) + "head");
                    sb.Append($"| {race}: parts={parts} size={b.size.ToString("F3")} minY={b.min.y:F3} maxY={b.max.y:F3} verts={verts} tris={tris} eyesFacing={facing} ");
                }

                Log(sb.ToString());

                var arm = FindDeep(inst.transform, "Arm.R");
                foreach (var name in PlayerModelPostprocessor.HeroClips)
                {
                    var clip = clips[name];
                    clip.SampleAnimation(inst, 0f);
                    var a0 = arm.rotation;
                    clip.SampleAnimation(inst, clip.length * 0.4f);
                    var a1 = arm.rotation;
                    Log($"CLIP {name} length={clip.length:F3}s frames={Mathf.RoundToInt(clip.length * clip.frameRate)} fps={clip.frameRate} " +
                        $"loop={clip.isLooping} curves={AnimationUtility.GetCurveBindings(clip).Length} armRDeltaAt40%={Quaternion.Angle(a0, a1):F1}deg");
                }
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }

            foreach (var w in new[] { SwordFbx, AxeFbx, StaffFbx })
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(w);
                var r = go.GetComponentInChildren<MeshRenderer>();
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                Log($"WEAPON {w} meshBounds={mesh.bounds.size.ToString("F3")} center={mesh.bounds.center.ToString("F3")} " +
                    $"childRot={r.transform.localEulerAngles} tris={Tris(mesh)} materials={r.sharedMaterials.Length}");
            }
        }

        private static int Tris(Mesh mesh)
        {
            if (mesh == null) return 0;
            long n = 0;
            for (var i = 0; i < mesh.subMeshCount; i++) n += mesh.GetIndexCount(i);
            return (int)(n / 3);
        }

        /// <summary>"+Z" when the eye voxels of the head are on the +Z side of the head (hero faces +Z).</summary>
        private static string FacingOfEyes(Transform root, string headName)
        {
            var head = FindDeep(root, headName);
            var r = head != null ? head.GetComponent<MeshRenderer>() : null;
            if (r == null) return "no-head";
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            var mats = r.sharedMaterials;
            for (var i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
            {
                if (mats[i] == null || !mats[i].name.StartsWith("VX_eye", StringComparison.Ordinal)) continue;
                var eye = r.localToWorldMatrix.MultiplyPoint3x4(mesh.GetSubMesh(i).bounds.center);
                var d = eye - r.bounds.center;
                var axis = Mathf.Abs(d.z) >= Mathf.Abs(d.x) ? (d.z >= 0 ? "+Z" : "-Z") : (d.x >= 0 ? "+X" : "-X");
                return $"{axis}(eyeOffset={d.ToString("F3")})";
            }

            return "no-eye-material";
        }

        public static void EnsureFolder(string path)
        {
            var parts = path.Split('/');
            var current = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
    }
}
